using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Control from other apps and computers: the Mac's command words, its mappings, OSC, RossTalk, and the web remote.
public class ControlTests
{
    static readonly Guid Hymn = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001");

    static (Library, Live, ControlHub) Open(TempLibrary t)
    {
        var lib = Library.Open(t.Root);
        var live = new Live(lib) { Delay = _ => Task.FromCanceled(new CancellationToken(true)) };
        return (lib, live, new ControlHub(lib, live));
    }

    static string Cases(IReadOnlyList<LiveAction> a) => string.Join(",", a.Select(x => x.Case));

    [Fact]
    public void CommandWordsParseAsOnTheMac()
    {
        using var t = new TempLibrary();
        var (lib, live, _) = Open(t);
        string P(string s) => Cases(CommandParser.Parse(s, lib, live));
        Assert.Equal("next", P("next"));
        Assert.Equal("next", P("  NEXT slide "));
        Assert.Equal("previousItem", P("prev item"));
        Assert.Equal("clearAll", P("clear"));
        Assert.Equal("clear", P("clear lyrics"));
        Assert.Equal("stopAudio", P("clear music"));
        Assert.Equal("stopAudio", P("stop the music"));
        Assert.Equal("nextTrack", P("music next"));
        Assert.Equal("playAudioPlaylist", P("music walk"));                 // a playlist by the start of its name
        Assert.Equal("clearToLogo", P("logo"));
        Assert.Equal("stageMessage", P("stage Wrap it up"));
        Assert.Equal("hideStageMessage", P("hide stage"));
        Assert.Equal("setLook", P("look room"));
        Assert.Equal("triggerGroup", P("go to the bridge"));                // not a command: a group
        Assert.Equal("next", P("go to next"));
        Assert.Equal("triggerSlide", P("presentation test hymn 2"));
        Assert.Equal("triggerSlide", P("song Test Hymn"));
        Assert.Equal("", P("presentation nothing like it"));
        Assert.Equal("triggerPlaylistItem", P("playlist sunday item 2 slide 1"));
        Assert.Equal("", P("playlist sunday item 99"));
        Assert.Equal("", P("bible John 3:16"));                              // the Mac's alone
        Assert.Equal("pauseMedia", P("pause"));
        Assert.Equal("", P("pause everything"));
        Assert.Equal("", P(""));

        var group = CommandParser.Parse("go to the bridge", lib, live)[0];
        Assert.Equal("bridge", group.Values.Str("name"));
        var item = CommandParser.Parse("playlist Sunday item 2 slide 3", lib, live)[0];
        Assert.Equal(1, item.Values.Num("item", -1));
        Assert.Equal(2, item.Values.Num("slide", -1));
        var song = CommandParser.Parse("presentation Test Hymn 2", lib, live)[0];
        Assert.Equal(Hymn, song.Values.Id("presentation"));
        Assert.Equal(1, song.Values.Num("index", -1));
        // slide <n> needs a live presentation.
        Assert.Equal("", P("slide 2"));
        live.Fire(lib.Presentation(Hymn)!, 0);
        Assert.Equal("triggerSlide", P("slide 2"));
        Assert.Equal("triggerGroup", P("group chor"));
        Assert.Equal("Chorus", CommandParser.Parse("group chor", lib, live)[0].Values.Str("name"));   // the song's own spelling
    }

    [Fact]
    public void MappingsFromTheMacWinAndRunTheirAction()
    {
        using var t = new TempLibrary();
        var (lib, live, hub) = Open(t);
        Assert.Equal(3, ControlMapping.All(lib.Show).Count);
        live.Fire(lib.Presentation(Hymn)!, 0);
        Assert.True(hub.RunText("big red button", "TCP"));                  // text mappings ignore case
        Assert.Null(live.Slide);

        live.Fire(lib.Presentation(Hymn)!, 0);
        hub.HandleRossTalk("GPI 4");
        Assert.NotEqual(0, live.Index);                                      // GPI 4 is Next
        hub.HandleRossTalk("CC 1:2");                                        // no mapping: noted, nothing done
        Assert.False(hub.Recent[^1].Ok);
        hub.HandleRossTalk("CLEAR ALL");                                     // any other line is a command
        Assert.Null(live.Slide);

        live.Fire(lib.Presentation(Hymn)!, 0);
        hub.HandleOsc(new OscMessage("/off/switch", Array.Empty<object>())); // a mapping that is turned off does nothing
        Assert.NotNull(live.Slide);
        Assert.False(hub.RunText("not a command", "UDP"));
        Assert.Equal(("UDP", "not a command", false), (hub.Recent[^1].Source, hub.Recent[^1].Text, hub.Recent[^1].Ok));
    }

    [Fact]
    public void OscAddressesBecomeCommandWords()
    {
        // A message as a control surface sends it: /cuescreens/look/Stream with an int 1 (pressed).
        var bytes = new List<byte>();
        void Str(string s) { var b = Encoding.UTF8.GetBytes(s); bytes.AddRange(b); bytes.AddRange(new byte[4 - b.Length % 4]); }
        Str("/cuescreens/look");
        Str(",si");
        Str("Stream");
        bytes.AddRange(new byte[] { 0, 0, 0, 1 });
        var m = Assert.Single(OscMessage.Decode(bytes.ToArray()));
        Assert.Equal("/cuescreens/look", m.Address);
        Assert.Equal(new object[] { "Stream", 1.0 }, m.Args);
        Assert.Equal(new[] { "look Stream 1", "look" }, m.Commands());
        Assert.Equal(new[] { "next_item", "next item" }, new OscMessage("/next_item", Array.Empty<object>()).Commands());

        using var t = new TempLibrary();
        var (lib, live, hub) = Open(t);
        live.Fire(lib.Presentation(Hymn)!, 0);
        hub.HandleOsc(new OscMessage("/clear", new object[] { 0.0 }));       // a button's release: ignored
        Assert.NotNull(live.Slide);
        hub.HandleOsc(new OscMessage("/clear", new object[] { 1.0 }));       // "clear 1" isn't a command; "clear" is
        Assert.Null(live.Slide);
        Assert.Empty(OscMessage.Decode(new byte[] { 1, 2, 3 }));               // junk is dropped, not thrown
    }

    [Fact]
    public void OnlyThisComputerUnlessOthersAreLetIn()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var access = new NetAccess();
        access.Update(lib.Show.Control);
        Assert.True(access.Allows("127.0.0.1"));
        Assert.True(access.Allows("::1"));
        Assert.True(access.Allows("::ffff:127.0.0.1"));
        Assert.False(access.Allows("192.0.2.10"));
        lib.Show.Control.AllowRemoteControl = true;
        access.Update(lib.Show.Control);
        Assert.True(access.Allows("192.0.2.10"));                           // none listed: any address
        lib.Show.Control.AllowedHosts = new[] { " 192.0.2.20 " };
        access.Update(lib.Show.Control);
        Assert.False(access.Allows("192.0.2.10"));
        Assert.True(access.Allows("::ffff:192.0.2.20"));
        Assert.Equal("fe80::1", NetAccess.Normal("[FE80::1%12]"));
    }

    static HttpRequest Req(string method, string target, string peer = "127.0.0.1", params (string, string)[] headers)
    {
        var text = $"{method} {target} HTTP/1.1\r\n" + string.Concat(headers.Select(h => $"{h.Item1}: {h.Item2}\r\n")) + "\r\n";
        var (state, r) = HttpRequest.Read(Encoding.UTF8.GetBytes(text), Encoding.UTF8.GetByteCount(text));
        Assert.Equal(HttpRequest.Parse.Complete, state);
        return r! with { Peer = peer };
    }

    [Fact]
    public void TheRemoteRefusesOtherSitesAndAsksOtherComputersForThePassword()
    {
        using var t = new TempLibrary();
        var (lib, live, hub) = Open(t);
        var api = new RemoteApi(lib, live, hub) { MachineName = "Front PC" };

        var page = api.Respond(Req("GET", "/"));
        Assert.Equal(200, page.Status);
        Assert.Contains("Jesus Nations Screens Remote", Encoding.UTF8.GetString(page.Body));
        Assert.Equal(200, api.Respond(Req("GET", "/api/status", headers: ("Host", "localhost:57133"))).Status);
        Assert.Equal(200, api.Respond(Req("GET", "/api/status", headers: ("Host", "front-pc.local:57133"))).Status);
        Assert.Equal(403, api.Respond(Req("GET", "/api/status", headers: ("Host", "evil.example:57133"))).Status);
        Assert.Equal(403, api.Respond(Req("GET", "/api/status", headers: new[] { ("Host", "localhost:57133"), ("Origin", "https://evil.example") })).Status);
        Assert.Equal(403, api.Respond(Req("GET", "/api/status", headers: ("Sec-Fetch-Site", "cross-site"))).Status);
        Assert.Equal(200, api.Respond(Req("GET", "/api/status", headers: new[] { ("Host", "localhost:57133"), ("Origin", "http://localhost:57133") })).Status);

        // Another computer: refused until a password is set, then only with it; five wrong ones lock it out.
        Assert.Equal(401, api.Respond(Req("GET", "/api/status", "192.0.2.10")).Status);
        lib.Show.Control.RemotePassword = "amen";
        Assert.Equal(401, api.Respond(Req("GET", "/api/status", "192.0.2.10")).Status);
        Assert.Equal(200, api.Respond(Req("GET", "/api/status", "192.0.2.10", ("X-Password", "amen"))).Status);
        for (var i = 0; i < PasswordGuard.Limit; i++) api.Respond(Req("GET", "/api/status", "192.0.2.11", ("X-Password", "wrong")));
        Assert.Equal(429, api.Respond(Req("GET", "/api/status", "192.0.2.11", ("X-Password", "amen"))).Status);
        Assert.Equal(200, api.Respond(Req("GET", "/api/status", "192.0.2.10", ("X-Password", "amen"))).Status);
        Assert.Equal(401, api.Respond(Req("GET", "/api/status")).Status);    // once set, this PC needs it too
    }

    [Fact]
    public void TheRemoteReportsAndDrivesTheScreens()
    {
        using var t = new TempLibrary();
        var (lib, live, hub) = Open(t);
        var api = new RemoteApi(lib, live, hub);
        JsonNode Get(string target) => JsonNode.Parse(api.Respond(Req("GET", target)).Body)!;

        Assert.Equal(200, api.Respond(Req("GET", $"/api/trigger?presentation={Hymn}&slide=1")).Status);
        Assert.Equal(400, api.Respond(Req("GET", $"/api/trigger?presentation={Hymn}&slide=99")).Status);
        var status = Get("/api/status");
        Assert.Equal("Test Hymn", status["presentation"]!.GetValue<string>());
        Assert.Equal(1, status["slideNumber"]!.GetValue<int>());
        Assert.Equal("Verse 1", status["group"]!.GetValue<string>());
        Assert.StartsWith("#", status["groupColor"]!.GetValue<string>());

        Assert.Equal(200, api.Respond(Req("GET", "/api/command?c=next")).Status);
        Assert.NotEqual(1, Get("/api/status")["slideNumber"]!.GetValue<int>());
        Assert.Equal(400, api.Respond(Req("GET", "/api/command?c=fly+away")).Status);
        var presentation = Get($"/api/presentation?id={Hymn}");
        Assert.Equal("Test Hymn", presentation["name"]!.GetValue<string>());
        Assert.True(presentation["slides"]!.AsArray().Count >= 2);
        Assert.Equal(1, Get("/api/playlists")[0]!["number"]!.GetValue<int>());
        Assert.Equal("Walk-in", Get("/api/catalog")["audioPlaylists"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(2, Get("/api/looks").AsArray().Count + 1);
        Assert.Equal(404, api.Respond(Req("GET", "/api/nothing")).Status);
        Assert.Equal(405, api.Respond(Req("POST", "/")).Status);
    }

    [Fact]
    public async Task TcpAndHttpAnswerOnTheirPorts()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var live = new Live(lib) { Delay = _ => Task.FromCanceled(new CancellationToken(true)) };
        var gate = new object();
        var services = new ControlServices(lib, live, f => { lock (gate) return f(); });
        var c = lib.Show.Control;
        c.TcpEnabled = true; c.TcpPort = FreePort();
        c.HttpEnabled = true; c.HttpPort = FreePort();
        services.Apply();
        try
        {
            Assert.All(services.Servers.Where(s => s.Name is "TCP" or "HTTP"), s => Assert.StartsWith("Listening", s.Status));
            Assert.Equal("Off", services.Servers.Single(s => s.Name == "UDP").Status);

            using (var tcp = new TcpClient())
            {
                await tcp.ConnectAsync("127.0.0.1", c.TcpPort);
                var s = tcp.GetStream();
                await s.WriteAsync(Encoding.UTF8.GetBytes("presentation Test Hymn\nfly away\n"));
                var reader = new StreamReader(s);
                Assert.Equal("OK", await reader.ReadLineAsync());
                Assert.Equal("ERR unknown command", await reader.ReadLineAsync());
            }
            lock (gate) Assert.Equal("Test Hymn", live.Presentation?.Name);

            using var http = new HttpClient();
            var body = await http.GetStringAsync($"http://127.0.0.1:{c.HttpPort}/api/status");
            Assert.Equal("Test Hymn", JsonNode.Parse(body)!["presentation"]!.GetValue<string>());

            // Turned off, the port closes.
            c.TcpEnabled = false;
            services.Apply();
            using var again = new TcpClient();
            await Assert.ThrowsAnyAsync<SocketException>(() => again.ConnectAsync("127.0.0.1", c.TcpPort));
        }
        finally { services.StopAll(); }
    }

    static int FreePort()
    {
        var l = new TcpListener(System.Net.IPAddress.Loopback, 0);
        l.Start();
        var port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
