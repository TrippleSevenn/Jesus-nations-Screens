using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// How other apps and computers may control the screens, as the Mac stores it in the show (`control`). Every way in
/// is off in a new library; a library a Mac set up keeps its choices.
public sealed class ControlSettings
{
    public JsonObject Json { get; }
    public ControlSettings(JsonObject json) => Json = json;

    public bool RossTalkEnabled { get => Json.Bool("rossTalkEnabled", false); set => Json["rossTalkEnabled"] = value; }
    public int RossTalkPort { get => (int)Json.Num("rossTalkPort", 7788); set => Json["rossTalkPort"] = value; }
    public bool TcpEnabled { get => Json.Bool("tcpEnabled", false); set => Json["tcpEnabled"] = value; }
    public int TcpPort { get => (int)Json.Num("tcpPort", 57130); set => Json["tcpPort"] = value; }
    public bool UdpEnabled { get => Json.Bool("udpEnabled", false); set => Json["udpEnabled"] = value; }
    public int UdpPort { get => (int)Json.Num("udpPort", 57131); set => Json["udpPort"] = value; }
    public bool OscEnabled { get => Json.Bool("oscEnabled", false); set => Json["oscEnabled"] = value; }
    public int OscPort { get => (int)Json.Num("oscPort", 57132); set => Json["oscPort"] = value; }
    public bool HttpEnabled { get => Json.Bool("httpEnabled", false); set => Json["httpEnabled"] = value; }
    public int HttpPort { get => (int)Json.Num("httpPort", 57133); set => Json["httpPort"] = value; }
    /// The web remote's password; another computer can't use it without one.
    public string RemotePassword { get => Json.Str("remotePassword", ""); set => Json["remotePassword"] = value; }
    /// Control from another computer. Off: only this PC.
    public bool AllowRemoteControl { get => Json.Bool("allowRemoteControl", false); set => Json["allowRemoteControl"] = value; }
    /// With AllowRemoteControl, only these addresses (none listed is any address on the network).
    public IReadOnlyList<string> AllowedHosts
    {
        get => Strings("allowedHosts");
        set => Json["allowedHosts"] = new JsonArray(value.Select(s => (JsonNode?)s).ToArray());
    }
    public bool MidiEnabled { get => Json.Bool("midiEnabled", true); set => Json["midiEnabled"] = value; }
    public IReadOnlyList<string> MidiSources
    {
        get => Strings("midiSources");
        set => Json["midiSources"] = new JsonArray(value.Select(s => (JsonNode?)s).ToArray());
    }
    /// The MIDI note map, made when first changed.
    public MidiMap MidiMap => new(Json["midiMap"] as JsonObject ?? (JsonObject)(Json["midiMap"] = new JsonObject()));

    private List<string> Strings(string key) => (Json[key] as JsonArray ?? new JsonArray())
        .Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "").Where(s => s.Length > 0).ToList();

    /// The same settings, compared to know what to restart.
    public string Signature(string what) => what switch
    {
        "RossTalk" => $"{RossTalkEnabled}:{RossTalkPort}",
        "TCP" => $"{TcpEnabled}:{TcpPort}",
        "UDP" => $"{UdpEnabled}:{UdpPort}",
        "OSC" => $"{OscEnabled}:{OscPort}",
        "HTTP" => $"{HttpEnabled}:{HttpPort}",
        _ => "",
    };
}

/// What sets a mapping off: a MIDI note, controller or program change, a RossTalk GPI or custom control, a line of
/// text, or an OSC address. Stored as the Mac stores its Swift enum.
public sealed record ControlTrigger(string Case, JsonObject Values)
{
    public static ControlTrigger? From(JsonNode? n) => Json.SwiftCase(n) is { } c ? new ControlTrigger(c.Case, c.Values) : null;

    public static ControlTrigger Text(string s) => new("text", new JsonObject { ["_0"] = s });
    public static ControlTrigger Osc(string address) => new("osc", new JsonObject { ["_0"] = address });
    public static ControlTrigger RossGpi(int n) => new("rossGPI", new JsonObject { ["_0"] = n });
    public static ControlTrigger RossCc(int bank, int number) => new("rossCC", new JsonObject { ["bank"] = bank, ["number"] = number });
    public static ControlTrigger MidiNote(int channel, int note) => new("midiNote", new JsonObject { ["channel"] = channel, ["note"] = note });
    public static ControlTrigger MidiCc(int channel, int cc, int value) => new("midiCC", new JsonObject { ["channel"] = channel, ["cc"] = cc, ["value"] = value });
    public static ControlTrigger MidiProgram(int channel, int program) => new("midiProgram", new JsonObject { ["channel"] = channel, ["program"] = program });

    private int? Int(string key) => Values.Num(key) is { } d ? (int)d : null;

    public string Title => Case switch
    {
        "midiNote" => $"MIDI note {Int("note")}" + (Int("channel") is { } c ? $" ch {c}" : ""),
        "midiCC" => $"MIDI CC {Int("cc")}" + (Int("value") is { } v ? $"={v}" : "") + (Int("channel") is { } c ? $" ch {c}" : ""),
        "midiProgram" => $"MIDI program {Int("program")}" + (Int("channel") is { } c ? $" ch {c}" : ""),
        "rossGPI" => $"GPI {Int("_0")}",
        "rossCC" => $"CC {Int("bank")}:{Int("number")}",
        "text" => Values.Str("_0", ""),
        "osc" => Values.Str("_0", ""),
        _ => Case,
    };

    /// Whether this (a mapping's trigger) accepts `incoming`. A missing channel is any channel; a controller mapping
    /// with no value accepts any value above zero.
    public bool Matches(ControlTrigger incoming)
    {
        if (Case != incoming.Case) return false;
        bool Channel() => Int("channel") is not { } mc || mc == incoming.Int("channel");
        switch (Case)
        {
            case "midiNote": return Int("note") == incoming.Int("note") && Channel();
            case "midiCC":
                if (Int("cc") != incoming.Int("cc") || !Channel()) return false;
                return Int("value") is { } mv ? mv == incoming.Int("value") : (incoming.Int("value") ?? 1) > 0;
            case "midiProgram": return Int("program") == incoming.Int("program") && Channel();
            case "rossGPI": return Int("_0") == incoming.Int("_0");
            case "rossCC": return Int("bank") == incoming.Int("bank") && Int("number") == incoming.Int("number");
            case "text":
                var a = Values.Str("_0", "").Trim().ToLowerInvariant();
                return a.Length > 0 && a == incoming.Values.Str("_0", "").Trim().ToLowerInvariant();
            case "osc": return Values.Str("_0", "") == incoming.Values.Str("_0", "");
            default: return false;
        }
    }
}

/// A trigger and the action it runs, set up on the Mac's Control page.
public sealed class ControlMapping
{
    public JsonObject Json { get; }
    public ControlMapping(JsonObject json) => Json = json;
    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public ControlTrigger? Trigger => ControlTrigger.From(Json["trigger"]);
    public LiveAction? Action => LiveAction.From(Json["action"]);
    public bool Enabled => Json.Bool("enabled", true);

    public static IReadOnlyList<ControlMapping> All(ShowConfig show) => show.Json.Arr("mappings").Objects().Select(o => new ControlMapping(o)).ToList();
}

/// Who may control the screens over the network. This PC (loopback, or one of its own addresses) always may, so
/// Companion or a Stream Deck on the same PC keeps working. Other computers are refused unless "Accept control from
/// other computers" is on, and then only the addresses listed (none listed is any). Listeners ask before they read a
/// byte, so a refused computer never reaches a command.
public sealed class NetAccess
{
    private readonly object gate = new();
    private bool remoteAllowed;
    private HashSet<string> hosts = new();
    private (DateTime At, HashSet<string> Set) local = (DateTime.MinValue, new());

    /// The longest line any reader keeps collecting before it drops the connection.
    public const int MaxMessageBytes = 4 << 20;

    public void Update(ControlSettings c)
    {
        var list = c.AllowedHosts.Select(Normal).Where(h => h.Length > 0).ToHashSet();
        lock (gate) { remoteAllowed = c.AllowRemoteControl; hosts = list; }
    }

    public bool Allows(IPAddress address) => Allows(address.ToString());

    public bool Allows(string raw)
    {
        var h = Normal(raw);
        if (IsLoopback(h) || IsThisComputer(h)) return true;
        lock (gate) return remoteAllowed && (hosts.Count == 0 || hosts.Contains(h));
    }

    public bool IsThisComputer(string raw)
    {
        var h = Normal(raw);
        if (h.Length == 0) return false;
        lock (gate)
        {
            if ((DateTime.UtcNow - local.At).TotalSeconds < 10) return local.Set.Contains(h);
        }
        var found = new HashSet<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    found.Add(Normal(ua.Address.ToString()));
        }
        catch (NetworkInformationException) { }
        lock (gate) local = (DateTime.UtcNow, found);
        return found.Contains(h);
    }

    public static bool IsLoopback(string raw)
    {
        var h = Normal(raw);
        return h == "::1" || h.StartsWith("127.", StringComparison.Ordinal) || h == "localhost";
    }

    /// "::ffff:192.168.1.20%3" and " 192.168.1.20 " are both 192.168.1.20.
    public static string Normal(string raw)
    {
        var h = raw.Trim().ToLowerInvariant();
        if (h.StartsWith('[') && h.EndsWith(']')) h = h[1..^1];
        var pct = h.IndexOf('%');
        if (pct >= 0) h = h[..pct];
        if (h.StartsWith("::ffff:", StringComparison.Ordinal) && h[7..].Contains('.')) h = h[7..];
        return h;
    }
}

/// One OSC message: its address and its arguments (numbers and text).
public sealed record OscMessage(string Address, IReadOnlyList<object> Args)
{
    public static IReadOnlyList<OscMessage> Decode(byte[] data) => Decode(data, 0, data.Length, 0);

    /// A message as the Mac sends one: each text argument goes as an int32 when it reads as a whole number, a float32
    /// when it reads as a decimal, and text otherwise.
    public static byte[] Encode(string address, IReadOnlyList<string> args)
    {
        var o = new List<byte>();
        void Str(string s)
        {
            o.AddRange(System.Text.Encoding.UTF8.GetBytes(s));
            o.Add(0);
            while (o.Count % 4 != 0) o.Add(0);
        }
        void Be(uint v) { o.Add((byte)(v >> 24)); o.Add((byte)(v >> 16)); o.Add((byte)(v >> 8)); o.Add((byte)v); }
        Str(address.StartsWith('/') ? address : "/" + address);
        var typed = args.Select(Argument).ToList();
        Str("," + string.Concat(typed.Select(a => a switch { int => "i", float => "f", _ => "s" })));
        foreach (var a in typed)
            switch (a)
            {
                case int i: Be(unchecked((uint)i)); break;
                case float f: Be(BitConverter.SingleToUInt32Bits(f)); break;
                default: Str((string)a); break;
            }
        return o.ToArray();
    }

    private static object Argument(string s)
    {
        var t = s.Trim();
        var ic = System.Globalization.CultureInfo.InvariantCulture;
        if (int.TryParse(t, System.Globalization.NumberStyles.AllowLeadingSign, ic, out var i)) return i;
        if (t.Length > 0 && (char.IsDigit(t[0]) || t[0] is '-' or '+' or '.')
            && double.TryParse(t, System.Globalization.NumberStyles.Float, ic, out var d) && double.IsFinite(d)) return (float)d;
        return s;
    }

    private static IReadOnlyList<OscMessage> Decode(byte[] d, int start, int end, int depth)
    {
        var out_ = new List<OscMessage>();
        if (end - start < 4 || depth > 4) return out_;
        try
        {
            var at = start;
            var address = ReadString(d, ref at, end);
            if (address == "#bundle")
            {
                at += 8;   // the time tag
                while (at + 4 <= end)
                {
                    var size = ReadInt(d, ref at);
                    if (size <= 0 || at + size > end) break;
                    out_.AddRange(Decode(d, at, at + size, depth + 1));
                    at += size;
                }
                return out_;
            }
            if (!address.StartsWith('/')) return out_;
            var args = new List<object>();
            if (at < end && d[at] == (byte)',')
            {
                var tags = ReadString(d, ref at, end);
                foreach (var tag in tags.Skip(1))
                {
                    switch (tag)
                    {
                        case 'i': args.Add((double)ReadInt(d, ref at)); break;
                        case 'f':
                            var bits = ReadInt(d, ref at);
                            args.Add((double)BitConverter.Int32BitsToSingle(bits));
                            break;
                        case 'h':
                            long hi = (uint)ReadInt(d, ref at), lo = (uint)ReadInt(d, ref at);
                            args.Add((double)((hi << 32) | lo));
                            break;
                        case 'd':
                            long dh = (uint)ReadInt(d, ref at), dl = (uint)ReadInt(d, ref at);
                            args.Add(BitConverter.Int64BitsToDouble((dh << 32) | dl));
                            break;
                        case 's' or 'S': args.Add(ReadString(d, ref at, end)); break;
                        case 'T': args.Add(1.0); break;
                        case 'F': args.Add(0.0); break;
                        case 'b':
                            var n = ReadInt(d, ref at);
                            at += (n + 3) & ~3;
                            break;
                        default: break;   // N, I and unknown tags carry no data we use
                    }
                }
            }
            out_.Add(new OscMessage(address, args));
        }
        catch (IndexOutOfRangeException) { }
        catch (ArgumentException) { }
        return out_;
    }

    private static string ReadString(byte[] d, ref int at, int end)
    {
        var s = at;
        while (at < end && d[at] != 0) at++;
        var text = System.Text.Encoding.UTF8.GetString(d, s, at - s);
        at = s + ((at - s) / 4 + 1) * 4;
        return text;
    }

    private static int ReadInt(byte[] d, ref int at)
    {
        var v = (d[at] << 24) | (d[at + 1] << 16) | (d[at + 2] << 8) | d[at + 3];
        at += 4;
        return v;
    }

    /// An argument as text: numbers without a needless ".0".
    public static string Text(object arg) => arg switch
    {
        double n when n == Math.Floor(n) && Math.Abs(n) < 1e15 => ((long)n).ToString(System.Globalization.CultureInfo.InvariantCulture),
        double n => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => arg.ToString() ?? "",
    };

    /// Text commands to try for this message, best first: `/look/Worship` is "look Worship", `/slide 3` is
    /// "slide 3"; a leading /cuescreens, /screen or /presenter is ignored, and underscores may stand for spaces.
    public IReadOnlyList<string> Commands()
    {
        var parts = Address.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(p => Uri.UnescapeDataString(p)).ToList();
        if (parts.Count > 0 && parts[0].ToLowerInvariant() is "cuescreens" or "cuescreen" or "screen" or "presenter") parts.RemoveAt(0);
        if (parts.Count == 0) return Array.Empty<string>();
        var b = string.Join(' ', parts);
        var args = string.Join(' ', Args.Select(Text).Where(s => s.Length > 0));
        var out_ = new List<string>();
        if (args.Length > 0) out_.Add(b + " " + args);
        out_.Add(b);
        if (b.Contains('_'))
        {
            var spaced = b.Replace('_', ' ');
            if (args.Length > 0) out_.Add(spaced + " " + args);
            out_.Add(spaced);
        }
        return out_;
    }
}
