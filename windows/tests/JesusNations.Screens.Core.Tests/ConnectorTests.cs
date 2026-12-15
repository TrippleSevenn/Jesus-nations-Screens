using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// The app's side of the operator window, for tools run in tests.
sealed class FakeHost : IToolHost
{
    public bool Answer = true;
    public List<string> Asked = new();
    public Guid? OpenPresentationId { get; set; }
    public Guid? OpenPlaylistId { get; set; }
    public bool OutputsOn { get; set; } = true;
    public int Changes;
    public bool Confirm(string question) { Asked.Add(question); return Answer; }
    public void Show(Presentation? presentation, Playlist? playlist)
    {
        if (presentation is not null) OpenPresentationId = presentation.Id;
        if (playlist is not null) OpenPlaylistId = playlist.Id;
    }
    public void LibraryChanged() => Changes++;
}

public class AssistantToolsTests
{
    const string Hymn = "BBBBBBBB-0000-4000-8000-000000000001";
    // Made-up words: tests never carry real song lyrics.
    static readonly JsonArray SongGroups = (JsonArray)JsonNode.Parse("""
        [{"name":"Verse 1","slides":[{"text":"Morning light upon the hill\nEvery field is calm and still"},{"text":"Second line of the first verse"}]},
         {"name":"Chorus","slides":[{"text":"Sing it out, sing it loud"}]}]
        """)!;

    static (Library lib, Live live, FakeHost host, AssistantTools tools) Open(TempLibrary t)
    {
        var lib = Library.Open(t.Root);
        var live = new Live(lib);
        var host = new FakeHost();
        return (lib, live, host, new AssistantTools(lib, live, host));
    }

    static JsonObject Call(AssistantTools tools, string name, string input)
    {
        var r = tools.Run(name, (JsonObject)JsonNode.Parse(input)!);
        Assert.False(r.IsError, r.Text);
        try { if (JsonNode.Parse(r.Text) is JsonObject o) return o; } catch (System.Text.Json.JsonException) { }
        return new JsonObject { ["text"] = r.Text };
    }

    static string Err(AssistantTools tools, string name, string input)
    {
        var r = tools.Run(name, (JsonObject)JsonNode.Parse(input)!);
        Assert.True(r.IsError, r.Text);
        return r.Text;
    }

    [Fact]
    public void TheToolsAreWellFormedAndNamedAsOnTheMac()
    {
        var defs = AssistantTools.Definitions();
        var names = defs.Select(d => d!["name"]!.GetValue<string>()).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        // Every name here is one the Mac app's connector has too, so a chat works the same on either computer.
        var assistant = Path.Combine(FindRepoRoot(), "Sources", "CueScreens", "Assistant");
        var mac = File.ReadAllText(Path.Combine(assistant, "AssistantTools.swift")) + File.ReadAllText(Path.Combine(assistant, "ConnectorTools.swift"))
            + File.ReadAllText(Path.Combine(FindRepoRoot(), "Sources", "CueScreens", "UI", "BibleSheet.swift"));   // the Mac's bible tool
        foreach (var n in names)
            Assert.True(mac.Contains($"tool(\"{n}\"", StringComparison.Ordinal) || mac.Contains($"\"name\": \"{n}\"", StringComparison.Ordinal), $"{n} isn't a Mac tool");
        foreach (var d in defs.OfType<JsonObject>())
        {
            Assert.False(string.IsNullOrWhiteSpace(d["description"]!.GetValue<string>()));
            var schema = (JsonObject)d["inputSchema"]!;
            Assert.Equal("object", schema["type"]!.GetValue<string>());
            var props = (JsonObject)schema["properties"]!;
            foreach (var r in (JsonArray)schema["required"]!) Assert.True(props.ContainsKey(r!.GetValue<string>()), $"{d["name"]} requires {r}");
        }
        Assert.Contains("Windows", AssistantTools.Instructions);
    }

    [Fact]
    public void ClaudeMakesScriptureSlides()
    {
        using var t = new TempLibrary();
        var (lib, live, _, tools) = Open(t);
        var look = tools.Run("bible", JsonNode.Parse("""{"action":"lookup","reference":"John 11:35"}""") as JsonObject);
        Assert.False(look.IsError);
        Assert.Equal("John 11:35 (KJV)\n35 Jesus wept.", look.Text);
        var bad = tools.Run("bible", JsonNode.Parse("""{"action":"lookup","reference":"Hezekiah 1"}""") as JsonObject);
        Assert.True(bad.IsError);

        var made = tools.Run("bible", JsonNode.Parse("""{"action":"slides","reference":"Psalm 23","add_to_service":true,"show":true}""") as JsonObject);
        Assert.False(made.IsError, made.Text);
        var p = lib.Presentations.Single(x => x.Name == "Psalm 23 (KJV)");
        Assert.Equal(p.Id, live.Presentation?.Id);
        Assert.Contains(lib.Show.Playlists.SelectMany(pl => pl.Items), i => i.PresentationId == p.Id);
    }

    static string FindRepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Package.swift"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("No Package.swift above the test folder");
    }

    [Fact]
    public void CreatesASongInPlayOrderAndSavesItForTheMac()
    {
        using var t = new TempLibrary(withFixture: false);
        var (lib, _, host, tools) = Open(t);
        var input = new JsonObject
        {
            ["name"] = "Morning Song", ["kind"] = "song", ["groups"] = SongGroups.DeepClone(),
            ["arrangement"] = new JsonArray("Verse 1", "Chorus", "Chorus"), ["ccli_song_number"] = "123",
        };
        var r = tools.Run("create_presentation", input);
        Assert.False(r.IsError, r.Text);
        var made = JsonNode.Parse(r.Text)!.AsObject();
        Assert.Equal(4, made["slides"]!.GetValue<int>());
        Assert.Equal(made["id"]!.GetValue<string>(), Json.IdString(host.OpenPresentationId!.Value));
        Assert.Equal(1, host.Changes);
        lib.Save();

        var again = Library.Open(t.Root).Presentations.Single(p => p.Name == "Morning Song");
        Assert.Equal(["Verse 1", "Verse 1", "Chorus", "Chorus"], again.Ordered().Select(s => s.Group.Name));
        Assert.Equal("Assistant", again.Arrangements.Single().Name);
        Assert.Equal("123", again.Json.Obj("ccli")!.Str("songNumber"));
        Assert.Equal(PresentationKind.Song, again.Kind);
        Assert.Contains("\"name\" : \"Morning Song\"", File.ReadAllText(Path.Combine(t.Root, "Presentations", "Morning Song.json")));
    }

    [Fact]
    public void AnAnnouncementLoopStepsOnItsOwn()
    {
        using var t = new TempLibrary(withFixture: false);
        var (lib, _, _, tools) = Open(t);
        Call(tools, "create_presentation", """{"name":"Notices","kind":"announcement","groups":[{"name":"Notices","slides":["One","Two"]}]}""");
        var p = lib.Presentations.Single(x => x.Name == "Notices");
        Assert.True(p.Loops);
        Assert.All(p.Ordered(), s => Assert.Equal(8, s.Slide.AutoAdvance));
    }

    [Fact]
    public void FixingWordsKeepsEverySlideAndArrangement()
    {
        using var t = new TempLibrary();
        var (lib, _, _, tools) = Open(t);
        var hymn = lib.Presentation(Guid.Parse(Hymn))!;
        var slideIds = hymn.Groups.SelectMany(g => g.Slides).Select(s => s.Id).ToList();
        var arrangementsBefore = hymn.Json["arrangements"]!.ToJsonString();
        var detail = Call(tools, "get_presentation", $$"""{"presentation":"{{Hymn}}"}""");
        var groups = (JsonArray)detail["groups"]!.DeepClone();
        groups[0]!["slides"]![0] = "New words for the first slide";

        Call(tools, "update_presentation", new JsonObject { ["presentation"] = "Test Hymn", ["groups"] = groups }.ToJsonString());
        hymn = lib.Presentation(Guid.Parse(Hymn))!;
        Assert.Equal("New words for the first slide", hymn.Groups[0].Slides[0].PlainText);
        Assert.Equal(slideIds, hymn.Groups.SelectMany(g => g.Slides).Select(s => s.Id));
        Assert.Equal(arrangementsBefore, hymn.Json["arrangements"]!.ToJsonString());
    }

    [Fact]
    public void ARenamedGroupKeepsItsPlaceAndARemovedOneLeavesTheArrangements()
    {
        using var t = new TempLibrary();
        var (lib, _, _, tools) = Open(t);
        var hymn = lib.Presentation(Guid.Parse(Hymn))!;
        var verseId = hymn.Groups[0].Id;
        // Verse 1 renamed in place; Chorus gone.
        var r = Call(tools, "update_presentation", $$"""
            {"presentation":"Test Hymn","groups":[{"name":"Verse","slides":["a","b"]}]}
            """);
        hymn = lib.Presentation(Guid.Parse(Hymn))!;
        Assert.Equal(verseId, hymn.Groups.Single().Id);
        Assert.Equal("Verse", hymn.Groups[0].Name);
        var notes = r["notes"]!.AsArray().Select(n => n!.GetValue<string>()).ToList();
        Assert.Contains(notes, n => n.Contains("Chorus only") && n.Contains("deleted"));
        Assert.Contains(notes, n => n.Contains("Default") && n.Contains("Chorus"));
        Assert.Equal([verseId, verseId], hymn.Arrangements.Single().GroupIds);
        // The playlist item that chose the deleted arrangement plays the song's own order now.
        Assert.Null(lib.Show.Playlists[0].Items[1].ArrangementId);
        Assert.Contains(notes, n => n.Contains("playlist item"));
    }

    [Fact]
    public void ServiceOrdersAreBuiltAndEditedAroundWhatIsLive()
    {
        using var t = new TempLibrary();
        var (lib, live, host, tools) = Open(t);
        var pl = lib.Show.Playlists[0];
        live.FireItem(pl, 1);   // Test Hymn is on screen

        // Insert after live: the live item stays where it is on screen, and Next goes to the new one.
        Call(tools, "create_presentation", """{"name":"Offering","kind":"other","groups":[{"name":"Slides","slides":["Give"]}]}""");
        Call(tools, "edit_playlist", """{"playlist":"Sunday","insert":{"presentation":"Offering"},"after":"live"}""");
        Assert.Equal(1, live.ItemIndex);
        Assert.Equal("Offering", lib.Presentation(lib.Show.Playlists[0].Items[2].PresentationId)!.Name);

        // Moving an item above the live one: Live follows its item.
        Call(tools, "edit_playlist", """{"playlist":"Sunday","move":"4","before":"1"}""");
        Assert.Equal(2, live.ItemIndex);
        Assert.Equal(Guid.Parse(Hymn), lib.Show.Playlists[0].Items[live.ItemIndex].PresentationId);

        // The live item can't be taken out from under the screens.
        Assert.Contains("on screen now", Err(tools, "edit_playlist", """{"remove":"live"}"""));

        // A new service, opened for the operator, with a header colour and a placeholder.
        var made = Call(tools, "create_playlist", """
            {"name":"Christmas Eve","date":"2026-12-24","items":[{"header":"Worship","color":"#FF0000"},{"presentation":"Test Hymn"},{"placeholder":"Song Placeholder"}]}
            """);
        var christmas = lib.Show.Playlists.Single(p => p.Name == "Christmas Eve");
        Assert.Equal(christmas.Id, host.OpenPlaylistId);
        Assert.Equal([PlaylistItemKind.Header, PlaylistItemKind.Presentation, PlaylistItemKind.Placeholder], christmas.Items.Select(i => i.Kind));
        Assert.Equal("#FF0000", christmas.Items[0].Color!.Value.Hex);
        Assert.StartsWith("2026-12-2", christmas.Json.Str("date"));
        Assert.Equal(3, made["items"]!.GetValue<int>());
        Assert.Contains("isn't a date", Err(tools, "create_playlist", """{"name":"x","date":"Sunday","items":[]}"""));
    }

    [Fact]
    public void ReplacingAPlaylistsItemsKeepsTheirIds()
    {
        using var t = new TempLibrary();
        var (lib, live, _, tools) = Open(t);
        var pl = lib.Show.Playlists[0];
        var hymnItem = pl.Items[1].Id;
        live.FireItem(pl, 1);
        Call(tools, "update_playlist", $$"""{"playlist":"Sunday","items":[{"presentation":"{{Hymn}}"},{"header":"Worship"}]}""");
        pl = lib.Show.Playlists[0];
        Assert.Equal(hymnItem, pl.Items[0].Id);
        Assert.Equal(Guid.Parse("CCCCCCCC-0000-4000-8000-000000000002"), pl.Items[0].ArrangementId);
        Assert.Equal(0, live.ItemIndex);
    }

    [Fact]
    public void DeletingAsksTheOperatorFirst()
    {
        using var t = new TempLibrary();
        var (lib, _, host, tools) = Open(t);
        host.Answer = false;
        Assert.Contains("keep", Call(tools, "delete_presentation", """{"presentation":"Test Hymn"}""")["text"]!.GetValue<string>());
        Assert.NotNull(lib.Presentation(Guid.Parse(Hymn)));
        Assert.Contains("Test Hymn", host.Asked.Single());

        host.Answer = true;
        Call(tools, "delete_presentation", """{"presentation":"Test Hymn"}""");
        Assert.Null(lib.Presentation(Guid.Parse(Hymn)));
        Assert.True(File.Exists(Path.Combine(t.Root, "Trash", "Test Hymn.json")));
    }

    [Fact]
    public void LiveCommandsRunTheScreens()
    {
        using var t = new TempLibrary();
        var (_, live, host, tools) = Open(t);
        var now = Call(tools, "live", """{"command":"presentation Test Hymn 2"}""");
        Assert.Equal(2, now["slide"]!.GetValue<int>());
        Call(tools, "live", """{"command":"group chorus"}""");
        Assert.Equal("Chorus", live.Order[live.Index].Group.Name);
        Call(tools, "live", """{"command":"playlist Sunday item 4"}""");
        Assert.Equal(3, live.ItemIndex);
        Call(tools, "live", """{"command":"item 2 slide 1"}""");
        Assert.Equal(1, live.ItemIndex);
        Call(tools, "live", """{"command":"next"}""");
        Assert.Equal(2, live.ItemIndex);   // the chorus-only item runs on into the video
        Call(tools, "live", """{"command":"clear all"}""");
        Assert.Null(live.Slide);
        Call(tools, "live", """{"command":"outputs off"}""");
        Assert.False(host.OutputsOn);
        Assert.Contains("does not understand", Err(tools, "live", """{"command":"make coffee"}"""));
        Assert.Contains("has 5 slides", Err(tools, "live", """{"command":"presentation Test Hymn 9"}"""));
    }

    [Fact]
    public void SlideMediaComesFromThisPCIntoTheLibrary()
    {
        using var t = new TempLibrary(withFixture: false);
        var (lib, _, _, tools) = Open(t);
        var picture = Path.Combine(t.Root, "..", Path.GetFileName(t.Root) + "-sky.png");
        File.WriteAllBytes(picture, [0x89, 0x50, 0x4E, 0x47]);
        try
        {
            Call(tools, "set_slide_media", new JsonObject { ["presentation"] = "Amazing Grace", ["media"] = picture, ["slides"] = new JsonArray(1) }.ToJsonString());
            var p = lib.Presentations.Single(x => x.Name == "Amazing Grace");
            var order = p.Ordered();
            Assert.Equal(MediaKind.Image, order[0].Slide.Media!.Kind);
            // Stored with forward slashes, as the Mac reads paths.
            Assert.StartsWith(lib.MediaDir.Replace('\\', '/'), order[0].Slide.Media!.Path.Replace('\\', '/'));
            Assert.Null(order[1].Slide.Media);
            Assert.Single(lib.Show.MediaBin);
            Call(tools, "set_slide_media", """{"presentation":"Amazing Grace","media":""}""");
            Assert.All(p.Ordered(), s => Assert.Null(s.Slide.Media));
            Assert.Contains("no slide 7", Err(tools, "set_slide_media", """{"presentation":"Amazing Grace","media":"","slides":[7]}"""));
        }
        finally { File.Delete(picture); }
    }

    [Fact]
    public void ALibraryOpenElsewhereIsOnlyRead()
    {
        using var t = new TempLibrary();
        var (lib, _, _, tools) = Open(t);
        lib.ReadOnly = true;
        Assert.Contains("without saving", Err(tools, "create_playlist", """{"name":"x","items":[]}"""));
        Call(tools, "get_show", """{"section":"all"}""");
        Call(tools, "live", """{"command":"next"}""");
    }

    [Fact]
    public void LookupsSayWhatIsWrong()
    {
        using var t = new TempLibrary();
        var (_, _, _, tools) = Open(t);
        Assert.Contains("No presentation called Nope", Err(tools, "get_presentation", """{"presentation":"Nope"}"""));
        Assert.Contains("no tool called", Err(tools, "set_look", "{}"));
        var show = Call(tools, "get_show", "{}");
        Assert.Equal("Sunday", show["current_playlist"]!["name"]!.GetValue<string>());
        var hits = JsonNode.Parse(tools.Run("search_library", (JsonObject)JsonNode.Parse("""{"query":"hymn"}""")!).Text)!.AsArray();
        Assert.Contains(hits, h => h!["name"]!.GetValue<string>() == "Test Hymn");
    }
}

public class BridgeTests
{
    [Fact]
    public void TheConnectorReachesTheAppOnlyWithItsToken()
    {
        var dir = Directory.CreateTempSubdirectory("jns-bridge-").FullName;
        try
        {
            var info = Path.Combine(dir, "bridge.json");
            using (var server = new BridgeServer((name, input) => new ToolResult($"ran {name} with {input["x"]}", name == "bad"), info))
            {
                server.Start();
                var client = new BridgeClient(info);
                Assert.True(client.Read());
                Assert.True(client.Ping());
                var list = client.Request(new JsonObject { ["op"] = "list" });
                Assert.Contains(list["tools"]!.AsArray(), t => t!["name"]!.GetValue<string>() == "edit_playlist");
                Assert.Contains("Windows", list.Str("instructions"));
                var r = client.Request(new JsonObject { ["op"] = "call", ["name"] = "get_show", ["input"] = new JsonObject { ["x"] = 5 } });
                Assert.Equal("ran get_show with 5", r.Str("text"));
                Assert.False(r.Bool("isError", true));

                Assert.Equal("not authorized", server.Handle("""{"token":"guess","op":"list"}""").Str("error"));
                Assert.Equal("bad request", server.Handle("not json").Str("error"));
            }
            Assert.False(File.Exists(info));   // cleaned up on quitting
            Assert.False(new BridgeClient(info).Read());
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void TheMcpServerSpeaksToClaudeAndForwardsTools()
    {
        var dir = Directory.CreateTempSubdirectory("jns-mcp-").FullName;
        try
        {
            var info = Path.Combine(dir, "bridge.json");
            using var server = new BridgeServer((name, _) => new ToolResult("done " + name), info);
            server.Start();
            var mcp = new McpServer(() => { var c = new BridgeClient(info); return c.Read() ? c : null; });

            var init = mcp.Handle("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""")!;
            Assert.Equal("2025-06-18", init["result"]!["protocolVersion"]!.GetValue<string>());
            Assert.Equal("jesus-nations-screens", init["result"]!["serverInfo"]!["name"]!.GetValue<string>());
            Assert.Contains("Windows", init["result"]!["instructions"]!.GetValue<string>());
            var odd = mcp.Handle("""{"jsonrpc":"2.0","id":"a","method":"initialize","params":{"protocolVersion":"1999-01-01"}}""")!;
            Assert.Equal("2025-06-18", odd["result"]!["protocolVersion"]!.GetValue<string>());
            Assert.Equal("a", odd["id"]!.GetValue<string>());

            Assert.Null(mcp.Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
            Assert.NotEmpty(mcp.Handle("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""")!["result"]!["tools"]!.AsArray());
            var call = mcp.Handle("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_now","arguments":{}}}""")!;
            Assert.Equal("done get_now", call["result"]!["content"]![0]!["text"]!.GetValue<string>());
            Assert.False(call["result"]!["isError"]!.GetValue<bool>());
            Assert.Equal(-32601, mcp.Handle("""{"jsonrpc":"2.0","id":4,"method":"sampling/x"}""")!["error"]!["code"]!.GetValue<int>());

            // The stdio loop: one JSON line in, one out, nothing else on stdout.
            var output = new StringWriter();
            mcp.Run(new StringReader("{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"ping\"}\n\n"), output);
            Assert.Equal("{\"jsonrpc\":\"2.0\",\"id\":9,\"result\":{}}\n", output.ToString());
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void WithoutTheAppClaudeIsToldToOpenIt()
    {
        var mcp = new McpServer(() => null);
        var call = mcp.Handle("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"get_now"}}""")!;
        Assert.True(call["result"]!["isError"]!.GetValue<bool>());
        Assert.Equal(McpServer.Unavailable, call["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Empty(mcp.Handle("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""")!["result"]!["tools"]!.AsArray());
    }

    [Fact]
    public void ClaudesSettingsKeepEverythingElse()
    {
        var dir = Directory.CreateTempSubdirectory("jns-claude-").FullName;
        try
        {
            var file = Path.Combine(dir, "Claude", "claude_desktop_config.json");
            Assert.True(ClaudeDesktopConfig.AddServer(file, @"C:\Apps\JesusNationsScreensConnector.exe"));
            var o = Json.ParseObject(File.ReadAllText(file));
            Assert.Equal(@"C:\Apps\JesusNationsScreensConnector.exe", o["mcpServers"]!["jesus-nations-screens"]!["command"]!.GetValue<string>());

            File.WriteAllText(file, """{"globalShortcut":"Ctrl+Space","mcpServers":{"other":{"command":"x.exe","args":["-a"]}}}""");
            Assert.True(ClaudeDesktopConfig.AddServer(file, @"D:\JNS\JesusNationsScreensConnector.exe"));
            o = Json.ParseObject(File.ReadAllText(file));
            Assert.Equal("Ctrl+Space", o.Str("globalShortcut"));
            Assert.Equal("x.exe", o["mcpServers"]!["other"]!["command"]!.GetValue<string>());
            Assert.Equal(@"D:\JNS\JesusNationsScreensConnector.exe", o["mcpServers"]!["jesus-nations-screens"]!["command"]!.GetValue<string>());
            Assert.True(File.Exists(file + ".bak"));

            File.WriteAllText(file, "{ not json");
            Assert.False(ClaudeDesktopConfig.AddServer(file, "y.exe"));
            Assert.Equal("{ not json", File.ReadAllText(file));
        }
        finally { Directory.Delete(dir, true); }
    }
}
