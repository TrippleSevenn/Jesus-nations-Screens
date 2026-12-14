using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// Where the running app says how to reach it: {port, token, pid} in %APPDATA%\Jesus Nations Screens\bridge.json.
/// Only this Windows user can read their own AppData, so only their programs learn the token.
public static class BridgeInfo
{
    /// Plain JSON for the wire: quotes and accented letters as they are, not as \u escapes.
    internal static readonly System.Text.Json.JsonSerializerOptions Wire =
        new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string DefaultFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LocalSettings.AppFolderName, "bridge.json");
}

/// The app's end of the Claude connector: a loopback-only TCP listener. Each connection carries one JSON line each
/// way, the same messages the Mac app's bridge takes:
///   {"token","op":"list"}                          -> {"tools":[...],"instructions":"..."}
///   {"token","op":"call","name","input":{...}}     -> {"text":"...","isError":false}
/// A wrong token gets {"error":"not authorized"}. `call` runs on whatever thread the app hands it to.
public sealed class BridgeServer : IDisposable
{
    private readonly Func<string, JsonObject, ToolResult> call;
    private readonly string infoFile;
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private const int MaxRequest = 16 * 1024 * 1024;

    public int Port { get; private set; }
    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    public BridgeServer(Func<string, JsonObject, ToolResult> call, string? infoFile = null)
    {
        this.call = call;
        this.infoFile = infoFile ?? BridgeInfo.DefaultFile;
    }

    public void Start()
    {
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var info = new JsonObject { ["port"] = Port, ["token"] = Token, ["pid"] = Environment.ProcessId };
        Directory.CreateDirectory(Path.GetDirectoryName(infoFile)!);
        var tmp = infoFile + ".tmp";
        File.WriteAllText(tmp, info.ToJsonString());
        File.Move(tmp, infoFile, overwrite: true);
        _ = Task.Run(AcceptLoop);
    }

    private async Task AcceptLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(stop.Token); }
            catch { return; }
            _ = Task.Run(() => Serve(client));
        }
    }

    private async Task Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var line = await ReadLine(stream, MaxRequest, stop.Token);
                if (line is null) return;
                var reply = Handle(line);
                var bytes = Encoding.UTF8.GetBytes(reply.ToJsonString(BridgeInfo.Wire) + "\n");
                await stream.WriteAsync(bytes, stop.Token);
            }
            catch { /* a client that went away mid-call */ }
        }
    }

    /// One request, answered. Public so tests can drive it without a socket.
    public JsonObject Handle(string line)
    {
        JsonObject msg;
        try { msg = Json.ParseObject(line); }
        catch { return new JsonObject { ["error"] = "bad request" }; }
        var given = Encoding.UTF8.GetBytes(msg.Str("token", ""));
        if (!CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes(Token)))
            return new JsonObject { ["error"] = "not authorized" };
        switch (msg.Str("op"))
        {
            case "list":
                return new JsonObject { ["tools"] = AssistantTools.Definitions(), ["instructions"] = AssistantTools.Instructions };
            case "call":
                var input = msg["input"] as JsonObject ?? new JsonObject();
                var r = call(msg.Str("name", ""), (JsonObject)input.DeepClone());
                return new JsonObject { ["text"] = r.Text, ["isError"] = r.IsError };
            default:
                return new JsonObject { ["error"] = "unknown op" };
        }
    }

    internal static async Task<string?> ReadLine(Stream stream, int max, CancellationToken cancel)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[65536];
        while (true)
        {
            var n = await stream.ReadAsync(chunk, cancel);
            if (n <= 0) break;
            var nl = Array.IndexOf(chunk, (byte)'\n', 0, n);
            buffer.Write(chunk, 0, nl >= 0 ? nl : n);
            if (nl >= 0) break;
            if (buffer.Length > max) return null;
        }
        return buffer.Length == 0 ? null : Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    public void Dispose()
    {
        stop.Cancel();
        try { listener.Stop(); } catch { }
        // Only this app's own file: another copy may have started since and written its own.
        try
        {
            if (File.Exists(infoFile) && Json.ParseObject(File.ReadAllText(infoFile)).Num("pid") == Environment.ProcessId)
                File.Delete(infoFile);
        }
        catch { }
    }
}

/// The connector's end: finds the running app from bridge.json and sends it one request per connection.
public sealed class BridgeClient(string infoFile)
{
    public int Port { get; private set; }
    private string token = "";

    /// Reads bridge.json; false when it is missing or left over from an app that has quit.
    public bool Read()
    {
        try
        {
            var o = Json.ParseObject(File.ReadAllText(infoFile));
            if (o.Num("pid") is { } pid && !Alive((int)pid)) return false;
            Port = (int)(o.Num("port") ?? 0);
            token = o.Str("token", "");
            return Port > 0 && token.Length > 0;
        }
        catch { return false; }
    }

    private static bool Alive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }

    public bool Ping()
    {
        try { return Request(new JsonObject { ["op"] = "list" }, TimeSpan.FromSeconds(5))["tools"] is JsonArray; }
        catch { return false; }
    }

    /// One request and its reply. Tool calls can wait on the operator (a yes or no), so the default wait is long.
    public JsonObject Request(JsonObject body, TimeSpan? timeout = null)
    {
        var msg = (JsonObject)body.DeepClone();
        msg["token"] = token;
        using var client = new TcpClient();
        var wait = timeout ?? TimeSpan.FromMinutes(10);
        client.ReceiveTimeout = (int)wait.TotalMilliseconds;
        client.SendTimeout = 10_000;
        client.Connect(IPAddress.Loopback, Port);
        var stream = client.GetStream();
        stream.Write(Encoding.UTF8.GetBytes(msg.ToJsonString(BridgeInfo.Wire) + "\n"));
        using var cancel = new CancellationTokenSource(wait);
        var line = BridgeServer.ReadLine(stream, int.MaxValue, cancel.Token).GetAwaiter().GetResult()
                   ?? throw new IOException("The app closed the connection without answering.");
        var reply = Json.ParseObject(line);
        if (reply.Str("error") is { } e) throw new IOException(e);
        return reply;
    }
}

/// The Claude connector itself: MCP over stdio (newline-delimited JSON-RPC 2.0), forwarding the tools to the running
/// app. It holds no state of its own, so Claude can start and stop it whenever it likes.
public sealed class McpServer(Func<BridgeClient?> connect)
{
    public static readonly string[] SupportedVersions = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"];
    public const string ServerName = "jesus-nations-screens";
    /// The release version (windows/Directory.Build.props), as "0.2.0".
    public static readonly string AppVersion = typeof(McpServer).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";
    public const string Unavailable =
        "Jesus Nations Screens is not running and could not be opened on this PC. Open Jesus Nations Screens, then try again.";

    private BridgeClient? bridge;

    private BridgeClient? Live()
    {
        if (bridge is not null && bridge.Ping()) return bridge;
        bridge = connect();
        return bridge;
    }

    public void Run(TextReader input, TextWriter output)
    {
        while (input.ReadLine() is { } line)
        {
            var reply = Handle(line);
            if (reply is null) continue;
            output.Write(reply.ToJsonString(BridgeInfo.Wire) + "\n");
            output.Flush();
        }
    }

    /// The reply to one message, or null for a notification (or a line that isn't JSON-RPC).
    public JsonObject? Handle(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        JsonObject msg;
        try { msg = Json.ParseObject(line); }
        catch { return null; }
        if (!msg.ContainsKey("id") || msg["id"] is null) return null;   // notifications need no reply
        var id = msg["id"]!.DeepClone();
        var method = msg.Str("method", "");
        var p = msg["params"] as JsonObject ?? new JsonObject();

        JsonObject Reply(JsonObject result) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        JsonObject Text(string text, bool isError) => Reply(new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = isError,
        });

        switch (method)
        {
            case "initialize":
                var asked = p.Str("protocolVersion") ?? SupportedVersions[1];
                var result = new JsonObject
                {
                    ["protocolVersion"] = SupportedVersions.Contains(asked) ? asked : SupportedVersions[1],
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
                    ["serverInfo"] = new JsonObject { ["name"] = ServerName, ["version"] = AppVersion },
                };
                try
                {
                    if (Live() is { } b && b.Request(new JsonObject { ["op"] = "list" }, TimeSpan.FromSeconds(10)).Str("instructions") is { } ins)
                        result["instructions"] = ins;
                }
                catch { }
                return Reply(result);
            case "ping":
                return Reply(new JsonObject());
            case "tools/list":
                try
                {
                    if (Live() is { } b && b.Request(new JsonObject { ["op"] = "list" }, TimeSpan.FromSeconds(10))["tools"] is JsonArray tools)
                        return Reply(new JsonObject { ["tools"] = tools.DeepClone() });
                }
                catch { }
                return Reply(new JsonObject { ["tools"] = new JsonArray() });
            case "tools/call":
                var name = p.Str("name", "");
                var args = p["arguments"] as JsonObject ?? new JsonObject();
                if (Live() is not { } bridgeNow) return Text(Unavailable, true);
                try
                {
                    var r = bridgeNow.Request(new JsonObject { ["op"] = "call", ["name"] = name, ["input"] = args.DeepClone() });
                    return Text(r.Str("text", ""), r.Bool("isError", false));
                }
                catch (Exception e) { return Text("Jesus Nations Screens did not answer: " + e.Message, true); }
            case "resources/list":
                return Reply(new JsonObject { ["resources"] = new JsonArray() });
            case "prompts/list":
                return Reply(new JsonObject { ["prompts"] = new JsonArray() });
            default:
                return new JsonObject
                {
                    ["jsonrpc"] = "2.0", ["id"] = id,
                    ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found: " + method },
                };
        }
    }
}

/// Adds the connector to the Claude desktop app's settings file (claude_desktop_config.json, as Claude's MCP
/// documentation describes), keeping every other setting and server in it.
public static class ClaudeDesktopConfig
{
    /// The settings files of the Claude desktop app on this PC: the usual one, and the Microsoft Store install's.
    public static IEnumerable<string> Files()
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Path.Combine(roaming, "Claude", "claude_desktop_config.json");
        var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
        string[] store = [];
        try { if (Directory.Exists(packages)) store = Directory.GetDirectories(packages, "Claude_*"); } catch { }
        foreach (var d in store) yield return Path.Combine(d, "LocalCache", "Roaming", "Claude", "claude_desktop_config.json");
    }

    /// Adds or updates the connector's entry. Returns false, leaving the file alone, when the file is there but isn't
    /// JSON the app can safely change.
    public static bool AddServer(string file, string command)
    {
        JsonObject root;
        if (File.Exists(file))
        {
            var text = File.ReadAllText(file);
            if (string.IsNullOrWhiteSpace(text)) root = new JsonObject();
            else
            {
                try { root = Json.ParseObject(text); }
                catch { return false; }
            }
        }
        else root = new JsonObject();
        if (root["mcpServers"] is not JsonObject servers)
        {
            if (root.ContainsKey("mcpServers") && root["mcpServers"] is not null) return false;
            servers = new JsonObject();
            root["mcpServers"] = servers;
        }
        servers[McpServer.ServerName] = new JsonObject { ["command"] = command, ["args"] = new JsonArray() };
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        if (File.Exists(file)) File.Copy(file, file + ".bak", overwrite: true);
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new System.Text.Json.JsonSerializerOptions(BridgeInfo.Wire) { WriteIndented = true }));
        File.Move(tmp, file, overwrite: true);
        return true;
    }
}
