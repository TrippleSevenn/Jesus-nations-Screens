using System.Net.Sockets;
using System.Text;

namespace JesusNations.Screens.Core;

/// MIDI ports on this PC, for sending. The Windows app gives it the system's; tests give it a listener.
public interface IMidiOut
{
    IReadOnlyList<string> Destinations { get; }
    void Send(string destination, byte status, byte data1, byte data2);
}

/// Sends the outbound steps of slides and macros, as the Mac does: MIDI, TCP, UDP, OSC, RossTalk and HTTP. Every send
/// is fire and forget; a failure goes to the log.
public sealed class Outbound
{
    public IMidiOut? Midi { get; set; }
    /// Called from any thread.
    public Action<string>? Log { get; set; }
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static bool Sends(string kind) => kind is "sendMIDI" or "sendTCP" or "sendUDP" or "sendOSC" or "sendRossTalk" or "http";

    /// Starts the send. The task finishes when it has gone (or failed); callers needn't wait for it.
    public Task Send(LiveAction a)
    {
        var v = a.Values;
        switch (a.Case)
        {
            case "sendMIDI":
                SendMidi(v.Str("port", ""), v.Str("kind", "noteOn"), (int)v.Num("channel", 1), (int)v.Num("number", 0), (int)v.Num("value", 0));
                return Task.CompletedTask;
            case "sendTCP":
                return Stream(v.Str("host", ""), (int)v.Num("port", 0), Encoding.UTF8.GetBytes(v.Str("text", "") + "\r\n"), "TCP");
            case "sendUDP":
                return Datagram(v.Str("host", ""), (int)v.Num("port", 0), Encoding.UTF8.GetBytes(v.Str("text", "")), "UDP");
            case "sendOSC":
                var args = v.Arr("args")?.Select(n => n is System.Text.Json.Nodes.JsonValue jv && jv.TryGetValue<string>(out var t) ? t : n?.ToString() ?? "").ToList() ?? new List<string>();
                return Datagram(v.Str("host", ""), (int)v.Num("port", 0), OscMessage.Encode(v.Str("address", "/"), args), "OSC");
            case "sendRossTalk":
                var rp = (int)v.Num("port", 7788);
                return Stream(v.Str("host", ""), rp > 0 ? rp : 7788, Encoding.UTF8.GetBytes(v.Str("command", "") + "\r\n"), "RossTalk");
            case "http":
                return Request(v.Str("method", "GET"), v.Str("url", ""), v.Str("body", ""));
            default:
                return Task.CompletedTask;
        }
    }

    // MIDI

    /// A MIDI 1.0 channel message: status, then its two data bytes (the second is zero for a program change).
    public static (byte Status, byte Data1, byte Data2) MidiBytes(string kind, int channel, int number, int value)
    {
        var ch = Math.Clamp(channel, 1, 16) - 1;
        var d1 = (byte)Math.Clamp(number, 0, 127);
        var d2 = (byte)Math.Clamp(value, 0, 127);
        var status = kind switch { "noteOff" => 0x80, "controlChange" => 0xB0, "programChange" => 0xC0, _ => 0x90 };
        return ((byte)(status | ch), d1, kind == "programChange" ? (byte)0 : d2);
    }

    private void SendMidi(string port, string kind, int channel, int number, int value)
    {
        if (Midi is not { } midi) { Log?.Invoke("MIDI out: MIDI is not available"); return; }
        var all = midi.Destinations;
        if (all.Count == 0) { Log?.Invoke("MIDI out: no MIDI destinations on this PC"); return; }
        var wanted = port.Trim();
        var targets = wanted.Length == 0 ? all : all.Where(d => d.Equals(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        // Never guess: sending to every port could fire unrelated gear.
        if (targets.Count == 0) { Log?.Invoke($"MIDI out: no destination named \"{wanted}\", nothing sent"); return; }
        var (s, d1, d2) = MidiBytes(kind, channel, number, value);
        foreach (var d in targets)
        {
            try { midi.Send(d, s, d1, d2); }
            catch (Exception e) { Log?.Invoke($"MIDI out: send to {d} failed, {e.Message}"); }
        }
    }

    // Network

    private static bool Valid(string host, int port) => host.Trim().Length > 0 && port is > 0 and < 65536;

    /// Connects, sends, closes. Gives up after five seconds.
    private async Task Stream(string host, int port, byte[] data, string label)
    {
        var h = host.Trim();
        if (!Valid(h, port)) { Log?.Invoke($"{label}: {host}:{port} is not a valid address"); return; }
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var c = new TcpClient();
            await c.ConnectAsync(h, port, cts.Token);
            await c.GetStream().WriteAsync(data, cts.Token);
        }
        catch (OperationCanceledException) { Log?.Invoke($"{label} {h}:{port}: timed out"); }
        catch (Exception e) { Log?.Invoke($"{label} {h}:{port}: could not connect, {e.Message}"); }
    }

    private async Task Datagram(string host, int port, byte[] data, string label)
    {
        var h = host.Trim();
        if (!Valid(h, port)) { Log?.Invoke($"{label}: {host}:{port} is not a valid address"); return; }
        try
        {
            using var u = new UdpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await u.SendAsync(data, h, port, cts.Token);
        }
        catch (Exception e) { Log?.Invoke($"{label} {h}:{port}: {e.Message}"); }
    }

    private async Task Request(string method, string url, string body)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https"))
        {
            Log?.Invoke($"HTTP: \"{url}\" is not a valid address");
            return;
        }
        var m = method.Trim().ToUpperInvariant();
        if (m.Length == 0) m = "GET";
        var req = new HttpRequestMessage(new HttpMethod(m), u);
        if (body.Length > 0 && m is not ("GET" or "HEAD"))
        {
            var t = body.Trim();
            req.Content = new StringContent(body, Encoding.UTF8, t.StartsWith('{') || t.StartsWith('[') ? "application/json" : "text/plain");
        }
        var label = $"{m} {u.AbsoluteUri}";
        try
        {
            using var r = await Http.SendAsync(req);
            if ((int)r.StatusCode is < 200 or >= 300) Log?.Invoke($"HTTP {label}: status {(int)r.StatusCode}");
        }
        catch (Exception e) { Log?.Invoke($"HTTP {label}: {e.Message}"); }
    }
}
