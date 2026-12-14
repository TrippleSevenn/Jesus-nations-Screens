using System.Net;
using System.Net.Sockets;
using System.Text;

namespace JesusNations.Screens.Core;

/// A listener on one port. It checks who is connecting before reading a byte (NetAccess), and runs what comes in on
/// the app's own thread, one thing at a time, as a button press would.
public abstract class NetServer
{
    public string Name { get; }
    protected readonly NetAccess Access;
    protected readonly Func<Func<object?>, object?> OnMain;
    /// "Listening on 57133", "Off", or what went wrong.
    public string Status { get; protected set; } = "Off";
    public int Port { get; private set; }
    protected CancellationTokenSource? Running;

    protected NetServer(string name, NetAccess access, Func<Func<object?>, object?> onMain)
    {
        Name = name;
        Access = access;
        OnMain = onMain;
    }

    public void Start(int port)
    {
        Stop();
        Port = port;
        Running = new CancellationTokenSource();
        try
        {
            Listen(port, Running.Token);
            Status = $"Listening on {port}";
        }
        catch (SocketException e)
        {
            Status = e.SocketErrorCode == SocketError.AddressAlreadyInUse ? $"Port {port} is in use by another app" : e.Message;
            Running.Cancel();
            Running = null;
        }
    }

    public virtual void Stop()
    {
        Running?.Cancel();
        Running = null;
        Status = "Off";
    }

    protected abstract void Listen(int port, CancellationToken stop);

    /// Listens on IPv4 and IPv6 together, or IPv4 alone on a computer without IPv6.
    protected static TcpListener Listener(int port)
    {
        if (Socket.OSSupportsIPv6)
        {
            try
            {
                var l = new TcpListener(IPAddress.IPv6Any, port);
                l.Server.DualMode = true;
                l.Start();
                return l;
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.AddressFamilyNotSupported or SocketError.ProtocolNotSupported) { }
        }
        var v4 = new TcpListener(IPAddress.Any, port);
        v4.Start();
        return v4;
    }

    protected T Main<T>(Func<T> work) => (T)OnMain(() => work())!;
}

/// Lines of text over TCP: each line is handled, and its reply (if any) sent back.
public sealed class TcpLineServer : NetServer
{
    private readonly Func<string, string?> onLine;
    private TcpListener? listener;

    public TcpLineServer(string name, NetAccess access, Func<Func<object?>, object?> onMain, Func<string, string?> onLine)
        : base(name, access, onMain) => this.onLine = onLine;

    protected override void Listen(int port, CancellationToken stop)
    {
        var l = Listener(port);
        listener = l;
        _ = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient c;
                try { c = await l.AcceptTcpClientAsync(stop); }
                catch (Exception) { break; }
                if (c.Client.RemoteEndPoint is not IPEndPoint ep || !Access.Allows(ep.Address)) { c.Close(); continue; }
                _ = Task.Run(() => Serve(c, ep.Address, stop), stop);
            }
        }, stop);
    }

    private async Task Serve(TcpClient c, IPAddress peer, CancellationToken stop)
    {
        using var _ = c;
        var stream = c.GetStream();
        var buffer = new List<byte>();
        var chunk = new byte[4096];
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var n = await stream.ReadAsync(chunk, stop);
                if (n <= 0) break;
                buffer.AddRange(chunk.AsSpan(0, n).ToArray());
                if (buffer.Count > NetAccess.MaxMessageBytes) break;
                int at;
                while ((at = buffer.FindIndex(b => b is (byte)'\n' or (byte)'\r')) >= 0)
                {
                    var line = Encoding.UTF8.GetString(buffer.GetRange(0, at).ToArray()).Trim();
                    buffer.RemoveRange(0, at + 1);
                    if (line.Length == 0) continue;
                    // Who may connect can narrow while a session is open: it ends then.
                    if (!Access.Allows(peer)) return;
                    var reply = Main(() => onLine(line));
                    if (reply is not null) await stream.WriteAsync(Encoding.UTF8.GetBytes(reply), stop);
                }
            }
        }
        catch (Exception) { }
    }

    public override void Stop()
    {
        base.Stop();
        try { listener?.Stop(); } catch (SocketException) { }
        listener = null;
    }
}

/// Datagrams over UDP: each is handed over whole.
public sealed class UdpServer : NetServer
{
    private readonly Action<byte[]> onData;
    private UdpClient? client;

    public UdpServer(string name, NetAccess access, Func<Func<object?>, object?> onMain, Action<byte[]> onData)
        : base(name, access, onMain) => this.onData = onData;

    protected override void Listen(int port, CancellationToken stop)
    {
        UdpClient u;
        if (Socket.OSSupportsIPv6)
        {
            u = new UdpClient(AddressFamily.InterNetworkV6);
            u.Client.DualMode = true;
            u.Client.Bind(new IPEndPoint(IPAddress.IPv6Any, port));
        }
        else u = new UdpClient(new IPEndPoint(IPAddress.Any, port));
        client = u;
        _ = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                UdpReceiveResult r;
                try { r = await u.ReceiveAsync(stop); }
                catch (OperationCanceledException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { continue; }
                if (!Access.Allows(r.RemoteEndPoint.Address)) continue;
                var data = r.Buffer;
                Main<object?>(() => { onData(data); return null; });
            }
        }, stop);
    }

    public override void Stop()
    {
        base.Stop();
        client?.Dispose();
        client = null;
    }
}

/// A small HTTP/1.1 server: one request a connection, then close.
public sealed class HttpServer : NetServer
{
    private readonly Func<HttpRequest, HttpResponse> respond;
    private TcpListener? listener;

    public HttpServer(string name, NetAccess access, Func<Func<object?>, object?> onMain, Func<HttpRequest, HttpResponse> respond)
        : base(name, access, onMain) => this.respond = respond;

    protected override void Listen(int port, CancellationToken stop)
    {
        var l = Listener(port);
        listener = l;
        _ = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient c;
                try { c = await l.AcceptTcpClientAsync(stop); }
                catch (Exception) { break; }
                if (c.Client.RemoteEndPoint is not IPEndPoint ep || !Access.Allows(ep.Address)) { c.Close(); continue; }
                _ = Task.Run(() => Serve(c, ep, stop), stop);
            }
        }, stop);
    }

    private async Task Serve(TcpClient c, IPEndPoint ep, CancellationToken stop)
    {
        using var _ = c;
        // Slow or idle clients are dropped.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var stream = c.GetStream();
        var buf = new byte[65536];
        var count = 0;
        try
        {
            while (true)
            {
                if (count == buf.Length)
                {
                    if (buf.Length >= HttpRequest.MaxRequest + 65536) { await Send(stream, HttpResponse.Error(413, "request too large"), timeout.Token); return; }
                    Array.Resize(ref buf, buf.Length * 2);
                }
                var n = await stream.ReadAsync(buf.AsMemory(count), timeout.Token);
                if (n <= 0) return;
                count += n;
                var (state, req) = HttpRequest.Read(buf, count);
                if (state == HttpRequest.Parse.Bad) { await Send(stream, HttpResponse.Error(400, "bad request"), timeout.Token); return; }
                if (state == HttpRequest.Parse.Incomplete) continue;
                var withPeer = req! with { Peer = ep.Address.ToString() };
                var resp = Main(() => respond(withPeer));
                await Send(stream, resp, timeout.Token);
                return;
            }
        }
        catch (Exception) { }
    }

    private static async Task Send(NetworkStream s, HttpResponse r, CancellationToken t) => await s.WriteAsync(r.Encoded(), t);

    public override void Stop()
    {
        base.Stop();
        try { listener?.Stop(); } catch (SocketException) { }
        listener = null;
    }
}

/// Starts and restarts every way in from the network (RossTalk, TCP, UDP, OSC and the web remote) as the show's
/// control settings say. All are off in a new library.
public sealed class ControlServices
{
    private readonly Library lib;
    public ControlHub Hub { get; }
    public RemoteApi Api { get; }
    private readonly NetServer rossTalk, tcp, udp, osc, http;
    private readonly Dictionary<string, string> running = new();

    public ControlServices(Library library, Live live, Func<Func<object?>, object?> onMain)
    {
        lib = library;
        Hub = new ControlHub(library, live);
        Api = new RemoteApi(library, live, Hub);
        rossTalk = new TcpLineServer("RossTalk", Hub.Access, onMain, line => { Hub.HandleRossTalk(line); return null; });
        tcp = new TcpLineServer("TCP", Hub.Access, onMain, line => Hub.RunText(line, "TCP") ? "OK\r\n" : "ERR unknown command\r\n");
        udp = new UdpServer("UDP", Hub.Access, onMain, data => { foreach (var l in ControlHub.Lines(Encoding.UTF8.GetString(data))) Hub.RunText(l, "UDP"); });
        osc = new UdpServer("OSC", Hub.Access, onMain, data => { foreach (var m in OscMessage.Decode(data)) Hub.HandleOsc(m); });
        http = new HttpServer("HTTP", Hub.Access, onMain, Api.Respond);
    }

    public IReadOnlyList<NetServer> Servers => new[] { rossTalk, tcp, udp, osc, http };

    /// Starts what is on and stops what is off, restarting only what changed. Safe to call after every edit.
    public void Apply()
    {
        var c = lib.Show.Control;
        Hub.Access.Update(c);
        Toggle(rossTalk, c.RossTalkEnabled, c.RossTalkPort);
        Toggle(tcp, c.TcpEnabled, c.TcpPort);
        Toggle(udp, c.UdpEnabled, c.UdpPort);
        Toggle(osc, c.OscEnabled, c.OscPort);
        Toggle(http, c.HttpEnabled, c.HttpPort);
    }

    private void Toggle(NetServer s, bool on, int port)
    {
        var want = on ? port.ToString() : "off";
        if (running.TryGetValue(s.Name, out var was) && was == want) return;
        running[s.Name] = want;
        if (on) s.Start(port); else s.Stop();
    }

    public void StopAll()
    {
        foreach (var s in Servers) s.Stop();
        running.Clear();
    }

    /// The web remote's address on this network, for the operator to open on a phone.
    public string? RemoteUrl => lib.Show.Control.HttpEnabled ? $"http://{Environment.MachineName.ToLowerInvariant()}:{lib.Show.Control.HttpPort}/" : null;
}
