using System.Runtime.InteropServices;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// This PC's MIDI ports, through the Windows multimedia MIDI API (winmm): every input the settings allow is opened and
/// its messages handed on, and outputs are opened when a slide or macro first sends to them.
public sealed class WinMidi : IMidiOut, IDisposable
{
    private const uint CallbackFunction = 0x30000;
    private const uint MimData = 0x3C3;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MidiInCaps
    {
        public ushort Mid, Pid;
        public uint DriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint Support;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MidiOutCaps
    {
        public ushort Mid, Pid;
        public uint DriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public ushort Technology, Voices, Notes, ChannelMask;
        public uint Support;
    }

    private delegate void MidiInProc(IntPtr handle, uint msg, IntPtr instance, IntPtr param1, IntPtr param2);

    [DllImport("winmm.dll")] private static extern uint midiInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint midiInGetDevCapsW(UIntPtr id, out MidiInCaps caps, uint size);
    [DllImport("winmm.dll")] private static extern uint midiInOpen(out IntPtr handle, uint id, MidiInProc callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint midiInStart(IntPtr handle);
    [DllImport("winmm.dll")] private static extern uint midiInStop(IntPtr handle);
    [DllImport("winmm.dll")] private static extern uint midiInReset(IntPtr handle);
    [DllImport("winmm.dll")] private static extern uint midiInClose(IntPtr handle);
    [DllImport("winmm.dll")] private static extern uint midiOutGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint midiOutGetDevCapsW(UIntPtr id, out MidiOutCaps caps, uint size);
    [DllImport("winmm.dll")] private static extern uint midiOutOpen(out IntPtr handle, uint id, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint midiOutShortMsg(IntPtr handle, uint msg);
    [DllImport("winmm.dll")] private static extern uint midiOutClose(IntPtr handle);

    // Kept alive while any input is open: winmm calls it from its own thread.
    private readonly MidiInProc callback;
    private readonly List<(IntPtr Handle, string Name)> inputs = new();
    private readonly Dictionary<string, IntPtr> outputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Action<MidiMessage, string> received;

    /// `received` is called on winmm's thread; it must hand the message on, not work on it.
    public WinMidi(Action<MidiMessage, string> received)
    {
        this.received = received;
        callback = OnMessage;
    }

    public string Status { get; private set; } = "Off";

    public static IReadOnlyList<string> Sources()
    {
        try
        {
            var n = midiInGetNumDevs();
            return Enumerable.Range(0, (int)n).Select(i =>
                midiInGetDevCapsW((UIntPtr)i, out var c, (uint)Marshal.SizeOf<MidiInCaps>()) == 0 ? c.Name : $"MIDI in {i + 1}").ToList();
        }
        catch (Exception) { return Array.Empty<string>(); }
    }

    public IReadOnlyList<string> Destinations
    {
        get
        {
            try
            {
                var n = midiOutGetNumDevs();
                return Enumerable.Range(0, (int)n).Select(i =>
                    midiOutGetDevCapsW((UIntPtr)i, out var c, (uint)Marshal.SizeOf<MidiOutCaps>()) == 0 ? c.Name : $"MIDI out {i + 1}").ToList();
            }
            catch (Exception) { return Array.Empty<string>(); }
        }
    }

    /// Opens the inputs the settings allow (all of them when none are named), or closes them all.
    public void Start(bool enabled, IReadOnlyList<string> wanted)
    {
        StopInputs();
        if (!enabled) { Status = "Off"; return; }
        var names = new List<string>();
        var sources = Sources();
        var filter = wanted.Select(w => w.Trim()).Where(w => w.Length > 0).ToList();
        for (var i = 0; i < sources.Count; i++)
        {
            if (filter.Count > 0 && !filter.Any(f => f.Equals(sources[i], StringComparison.OrdinalIgnoreCase))) continue;
            // Each input is told its number, so a message says which one it came from.
            if (midiInOpen(out var h, (uint)i, callback, (IntPtr)i, CallbackFunction) != 0) continue;
            lock (inputs) inputs.Add((h, sources[i]));
            midiInStart(h);
            names.Add(sources[i]);
        }
        Status = names.Count > 0 ? "Listening to " + string.Join(", ", names)
            : sources.Count == 0 ? "No MIDI inputs on this PC" : "None of the chosen MIDI inputs is connected";
    }

    private void OnMessage(IntPtr handle, uint msg, IntPtr instance, IntPtr param1, IntPtr param2)
    {
        if (msg != MimData) return;
        var word = (uint)param1.ToInt64();
        if (MidiMessage.From((byte)word, (byte)(word >> 8), (byte)(word >> 16)) is not { } m) return;
        string name;
        lock (inputs) name = inputs.FirstOrDefault(x => x.Handle == handle).Name ?? "MIDI";
        received(m, name);
    }

    public void Send(string destination, byte status, byte data1, byte data2)
    {
        if (!outputs.TryGetValue(destination, out var h))
        {
            var index = Destinations.ToList().FindIndex(d => d.Equals(destination, StringComparison.OrdinalIgnoreCase));
            if (index < 0) throw new InvalidOperationException("it isn't connected");
            var err = midiOutOpen(out h, (uint)index, IntPtr.Zero, IntPtr.Zero, 0);
            // MMSYSERR_ALLOCATED (4) is the port held by another app; anything else is the port or its sound device failing.
            if (err != 0) throw new InvalidOperationException(err == 4
                ? "it could not be opened: another app is using it"
                : $"it could not be opened (error {err}; check that it's connected and its sound device works)");
            outputs[destination] = h;
        }
        if (midiOutShortMsg(h, status | (uint)data1 << 8 | (uint)data2 << 16) is var e and not 0)
        {
            // A port unplugged since: open it afresh next time.
            midiOutClose(h);
            outputs.Remove(destination);
            throw new InvalidOperationException($"error {e}");
        }
    }

    private void StopInputs()
    {
        List<(IntPtr Handle, string Name)> open;
        lock (inputs) { open = inputs.ToList(); inputs.Clear(); }
        foreach (var (h, _) in open)
        {
            midiInStop(h);
            midiInReset(h);
            midiInClose(h);
        }
    }

    public void Dispose()
    {
        StopInputs();
        foreach (var h in outputs.Values) midiOutClose(h);
        outputs.Clear();
    }
}
