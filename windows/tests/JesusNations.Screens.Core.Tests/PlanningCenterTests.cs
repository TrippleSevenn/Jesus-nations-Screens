using System.Net;
using System.Text;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Planning Center answered by a stand-in that serves the documented JSON:API shapes, with invented songs.
public class PlanningCenterTests
{
    private sealed class Fake(Dictionary<string, string> routes) : HttpMessageHandler
    {
        public List<string> Asked { get; } = new();
        public string? Auth { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Asked.Add(r.RequestUri!.PathAndQuery);
            Auth = r.Headers.Authorization?.ToString();
            var hit = routes.FirstOrDefault(x => r.RequestUri.PathAndQuery.StartsWith(x.Key));
            return Task.FromResult(hit.Key is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(hit.Value, Encoding.UTF8, "application/json") });
        }
    }

    private const string Types = """{"data":[{"type":"ServiceType","id":"77","attributes":{"name":"Sunday Morning"}}]}""";
    private const string Plans = """{"data":[{"type":"Plan","id":"901","attributes":{"title":"","dates":"December 20, 2026","sort_date":"2026-12-20T10:00:00Z"}}]}""";
    private const string Items = """
        {"data":[
          {"type":"Item","id":"1","attributes":{"title":"Worship","item_type":"header","sequence":1}},
          {"type":"Item","id":"2","attributes":{"title":"Morning Light","item_type":"song","sequence":2},
           "relationships":{"song":{"data":{"type":"Song","id":"s1"}},"arrangement":{"data":{"type":"Arrangement","id":"a1"}},"key":{"data":{"type":"Key","id":"k1"}}}},
          {"type":"Item","id":"3","attributes":{"title":"Unknown Tune","item_type":"song","sequence":3},
           "relationships":{"song":{"data":{"type":"Song","id":"s2"}}}},
          {"type":"Item","id":"4","attributes":{"title":"Test Hymn","item_type":"item","sequence":4}}
        ],
        "included":[
          {"type":"Song","id":"s1","attributes":{"title":"Morning Light","author":"A. Writer","ccli_number":1234567}},
          {"type":"Arrangement","id":"a1","attributes":{"name":"Short","sequence":["Chorus","Verse 1","Chorus"],
            "lyrics":"Verse 1\nThe sun comes up on the hill\nAnd the birds begin to sing\n\nChorus\nMorning light, morning light\nShine on everything",
            "chord_chart":"{key: D}\n[D]Morning light, [G]morning light"}},
          {"type":"Key","id":"k1","attributes":{"name":"E"}},
          {"type":"Song","id":"s2","attributes":{"title":"Unknown Tune"}}
        ]}
        """;

    private static Fake Server() => new(new()
    {
        ["/services/v2/service_types?"] = Types,
        ["/services/v2/service_types/77/plans?"] = Plans,
        ["/services/v2/service_types/77/plans/901/items"] = Items,
    });

    [Fact]
    public async Task ThePlanBecomesAPlaylist()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var server = Server();
        var pco = new PlanningCenter("app", "secret", server, "https://pco.test");
        var r = await pco.ImportPlan(lib, null, null);

        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("app:secret")), server.Auth);
        Assert.Equal("Sunday Morning · December 20, 2026", r.Playlist.Name);
        var items = r.Playlist.Items;
        Assert.Equal(3, items.Count);   // the song with no lyrics is left out and reported
        Assert.Equal("Worship", items[0].Text);
        Assert.Contains(r.Lines, l => l.StartsWith("Unknown Tune: not in the library"));

        var song = lib.Presentation(items[1].PresentationId)!;
        Assert.Equal("Morning Light", song.Name);
        Assert.Equal("E", song.Json.Str("playKey"));
        Assert.Equal("1234567", song.Json["ccli"]!["songNumber"]!.GetValue<string>());
        Assert.Equal(song.ArrangementId, items[1].ArrangementId);
        var arr = song.Json.Arr("arrangements").Objects().Single(a => a.Str("name") == "Short");
        Assert.Equal(3, arr.Arr("groupIDs")!.Count);
        Assert.Contains(song.Groups.SelectMany(g => g.Slides), s => s.Json.Str("chords") is not null);

        // "Test Hymn" is in the fixture library, so it's used as it is.
        Assert.Equal("Test Hymn", lib.Presentation(items[2].PresentationId)!.Name);

        // Pulling again replaces the playlist and reuses the song.
        var count = lib.Presentations.Count;
        await pco.ImportPlan(lib, "sunday", "901");
        Assert.Single(lib.Show.Playlists, p => p.Name == r.Playlist.Name);
        Assert.Equal(count, lib.Presentations.Count);
    }

    [Fact]
    public async Task ProblemsSaySo()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var pco = new PlanningCenter("app", "secret", Server(), "https://pco.test");
        var e = await Assert.ThrowsAsync<ImportException>(() => pco.ImportPlan(lib, "Youth", null));
        Assert.Equal("No service type called Youth. There are: Sunday Morning.", e.Message);
        Assert.Throws<ImportException>(() => new PlanningCenter("", "x"));
        Assert.Equal("amazinggrace", PlanningCenter.Loose("Amazing Grace (My Chains) [Live]"));
    }
}
