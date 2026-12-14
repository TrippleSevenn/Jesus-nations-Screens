using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// Every way in from other apps and computers meets here: a text command (TCP, UDP, RossTalk, OSC, the web remote),
/// an OSC address, a RossTalk GPI or custom control, or a MIDI message. A mapping set up on the Mac wins; then the
/// command words. Recent commands are kept for the operator to see.
public sealed class ControlHub
{
    private readonly Library lib;
    private readonly Live live;
    public NetAccess Access { get; } = new();

    public ControlHub(Library library, Live live)
    {
        lib = library;
        this.live = live;
        MidiMap = new MidiMapRunner(library, live);
    }

    public MidiMapRunner MidiMap { get; }

    /// The last MIDI messages received, newest last, for a monitor.
    public IReadOnlyList<string> RecentMidi { get { lock (recentMidi) return recentMidi.ToList(); } }
    private readonly List<string> recentMidi = new();

    /// When set, the next MIDI message is handed here instead of acting on it (learning a mapping's trigger).
    public Action<ControlTrigger>? Learn { get; set; }

    /// A MIDI message from one of this PC's inputs: the note map first, then the mappings.
    public void HandleMidi(MidiMessage m, string source)
    {
        lock (recentMidi)
        {
            recentMidi.Add($"{m.Text}  ({source})");
            if (recentMidi.Count > 20) recentMidi.RemoveRange(0, recentMidi.Count - 20);
        }
        if (Learn is null && MidiMap.Handle(m, source)) { Note(m.Text, "MIDI map, " + source, true); return; }
        if (m.Trigger is not { } trigger) { Noted?.Invoke(); return; }
        if (Learn is { } learn)
        {
            if (trigger.Case == "midiCC" && trigger.Values.Num("value") == 0) return;   // a button's release
            Learn = null;
            learn(trigger);
            return;
        }
        Note(trigger.Title, "MIDI " + source, Handle(trigger, "MIDI " + source));
    }

    public sealed record Command(DateTime At, string Source, string Text, bool Ok);
    private readonly List<Command> recent = new();
    public IReadOnlyList<Command> Recent { get { lock (recent) return recent.ToList(); } }
    /// A command came in (or was refused); the operator window shows the latest.
    public event Action? Noted;

    private void Note(string text, string source, bool ok)
    {
        lock (recent)
        {
            recent.Add(new Command(DateTime.Now, source, text, ok));
            if (recent.Count > 60) recent.RemoveRange(0, recent.Count - 60);
        }
        Noted?.Invoke();
    }

    /// Lines of text, any line ending.
    public static IReadOnlyList<string> Lines(string text) =>
        text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    public void Perform(LiveAction a, string source) => live.Perform(a);

    /// Every enabled mapping whose trigger matches runs its action. Whether anything matched.
    public bool Handle(ControlTrigger trigger, string source)
    {
        var hits = ControlMapping.All(lib.Show).Where(m => m.Enabled && m.Trigger is { } t && t.Matches(trigger)).ToList();
        foreach (var m in hits) if (m.Action is { } a) Perform(a, source);
        return hits.Count > 0;
    }

    private bool TextMapped(string s) =>
        ControlMapping.All(lib.Show).Any(m => m.Enabled && m.Trigger is { } t && t.Matches(ControlTrigger.Text(s)));

    /// A line of text: a text mapping first, then the command words. Whether it did anything.
    public bool RunText(string line, string source)
    {
        var t = line.Trim();
        if (t.Length == 0) return false;
        if (Handle(ControlTrigger.Text(t), source)) { Note(t, source, true); return true; }
        var actions = CommandParser.Parse(t, lib, live);
        Note(t, source, actions.Count > 0);
        foreach (var a in actions) Perform(a, source);
        return actions.Count > 0;
    }

    /// An OSC message: a mapping on its exact address, then its address as words (`/look/Worship` is "look
    /// Worship"). Button surfaces send 1 on press and 0 on release; the release is ignored.
    public void HandleOsc(OscMessage m)
    {
        if (m.Args.Count > 0 && m.Args.All(a => a is double d && d == 0)) return;
        if (Handle(ControlTrigger.Osc(m.Address), "OSC")) { Note(m.Address, "OSC", true); return; }
        foreach (var command in m.Commands())
        {
            if (CommandParser.Parse(command, lib, live).Count > 0 || TextMapped(command))
            {
                RunText(command, "OSC");
                return;
            }
        }
        Note(m.Address, "OSC", false);
    }

    /// RossTalk: `GPI <n>` and `CC <bank>:<number>` go to the mappings; any other line is a text command.
    public void HandleRossTalk(string line)
    {
        if (RossTrigger(line) is { } trigger)
        {
            Note(line.Trim(), "RossTalk", Handle(trigger, "RossTalk"));
            return;
        }
        RunText(line, "RossTalk");
    }

    /// `GPI 3`, `CC 2:14` (also `CC 2 14`, `CC 2,14`).
    public static ControlTrigger? RossTrigger(string line)
    {
        var parts = line.Trim().Split(new[] { ' ', ':', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.ToUpperInvariant()).ToArray();
        if (parts.Length == 2 && parts[0] == "GPI" && int.TryParse(parts[1], out var n)) return ControlTrigger.RossGpi(n);
        if (parts.Length == 3 && parts[0] == "CC" && int.TryParse(parts[1], out var b) && int.TryParse(parts[2], out var c)) return ControlTrigger.RossCc(b, c);
        return null;
    }
}
