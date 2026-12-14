using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace JesusNations.Screens.Core;

/// Planning Center Services, through its published API (developer.planning.center), ported from the Mac app: the
/// church's plan becomes a playlist. Headers stay headers, songs match the library (or are built from Planning
/// Center's lyrics and chord chart when the library lacks them), the plan's key becomes the song's playing key, and
/// the arrangement's sequence becomes its arrangement. Signs in with a Personal Access Token (an application ID and
/// secret the church makes at api.planningcenteronline.com); the app keeps it, never this class.
public sealed class PlanningCenter
{
    public const string LiveBase = "https://api.planningcenteronline.com";

    private readonly HttpClient http;
    private readonly string baseUrl;

    /// `handler` and `baseUrl` are for tests; the app always talks to Planning Center itself.
    public PlanningCenter(string appId, string secret, HttpMessageHandler? handler = null, string baseUrl = LiveBase)
    {
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(secret))
            throw new ImportException("Planning Center isn't connected. Add a Personal Access Token in Planning Center's settings here.");
        http = handler is null ? new HttpClient() : new HttpClient(handler);
        http.Timeout = TimeSpan.FromSeconds(15);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(appId.Trim() + ":" + secret.Trim())));
        http.DefaultRequestHeaders.UserAgent.ParseAdd("JesusNationsScreens");
        this.baseUrl = baseUrl;
    }

    private async Task<JsonObject> Get(string path)
    {
        HttpResponseMessage resp;
        try { resp = await http.GetAsync(path.StartsWith("http") ? path : baseUrl + path); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { throw new ImportException("Couldn't reach Planning Center. Check the internet connection."); }
        using (resp)
        {
            if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new ImportException("Planning Center didn't accept the token. Check the application ID and secret.");
            if (resp.StatusCode == HttpStatusCode.Forbidden) throw new ImportException("This Planning Center token can't see Services. Give it access to Services.");
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode || JsonNode.Parse(body) is not JsonObject o) throw new ImportException($"Planning Center answered {(int)resp.StatusCode}.");
            return o;
        }
    }

    private static IEnumerable<JsonObject> Rows(JsonObject o) => o.Arr("data").Objects();
    private static JsonObject Attrs(JsonObject r) => r["attributes"] as JsonObject ?? new JsonObject();
    private static string? RelId(JsonObject r, string name) => ((r["relationships"] as JsonObject)?[name] as JsonObject)?["data"] is JsonObject d ? d.Str("id") : null;

    public sealed record ServiceType(string Id, string Name);
    public sealed record Plan(string Id, string Title, string Dates, DateTimeOffset? Date);

    public async Task<List<ServiceType>> ServiceTypes() =>
        Rows(await Get("/services/v2/service_types?per_page=50")).Select(r => new ServiceType(r.Str("id", ""), Attrs(r).Str("name", "Service"))).ToList();

    public async Task<List<Plan>> Plans(string serviceType) =>
        Rows(await Get($"/services/v2/service_types/{Uri.EscapeDataString(serviceType)}/plans?filter=future&order=sort_date&per_page=10")).Select(r =>
        {
            var a = Attrs(r);
            return new Plan(r.Str("id", ""), a.Str("title", ""), a.Str("dates", ""),
                DateTimeOffset.TryParse(a.Str("sort_date"), out var d) ? d : null);
        }).ToList();

    /// A service type by id or name, the first when none is given.
    public async Task<ServiceType> FindServiceType(string? v)
    {
        var all = await ServiceTypes();
        if (all.Count == 0) throw new ImportException("This Planning Center account has no service types.");
        if (string.IsNullOrWhiteSpace(v)) return all[0];
        return all.FirstOrDefault(t => t.Id == v || t.Name.Equals(v, StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(t => t.Name.Contains(v, StringComparison.OrdinalIgnoreCase))
            ?? throw new ImportException($"No service type called {v}. There are: {string.Join(", ", all.Select(t => t.Name))}.");
    }

    public sealed record Result(Playlist Playlist, IReadOnlyList<string> Lines);

    /// The plan (by id, or the next one) as a playlist in the library. A playlist already made from this plan is
    /// replaced, so pulling again after the worship leader edits the plan keeps one copy.
    public async Task<Result> ImportPlan(Library lib, string? serviceType, string? planId)
    {
        var type = await FindServiceType(serviceType);
        var plans = await Plans(type.Id);
        var plan = (planId is null ? null : plans.FirstOrDefault(p => p.Id == planId)) ?? plans.FirstOrDefault()
            ?? throw new ImportException($"{type.Name} has no upcoming plans.");
        var o = await Get($"/services/v2/service_types/{Uri.EscapeDataString(type.Id)}/plans/{Uri.EscapeDataString(plan.Id)}/items?include=song,arrangement,key&per_page=100");
        var included = new Dictionary<string, JsonObject>();
        foreach (var inc in o.Arr("included").Objects())
            if (inc.Str("type") is { } t && inc.Str("id") is { } id) included[t + "/" + id] = Attrs(inc);
        JsonObject Included(JsonObject item, string rel, string type) =>
            RelId(item, rel) is { } id && included.TryGetValue(type + "/" + id, out var a) ? a : new JsonObject();

        var pl = Playlist.Make(type.Name + " · " + (plan.Dates.Length == 0 ? plan.Title : plan.Dates));
        if (plan.Date is { } date) pl.Json["date"] = Json.DateString(date);
        var lines = new List<string>();
        foreach (var item in Rows(o).OrderBy(r => Attrs(r).Num("sequence", 0)))
        {
            var a = Attrs(item);
            var title = a.Str("title", "").Trim();
            switch (a.Str("item_type", "item"))
            {
                case "header":
                    pl.Add(Header(title));
                    break;
                case "song":
                    var song = Included(item, "song", "Song");
                    var arr = Included(item, "arrangement", "Arrangement");
                    var key = Included(item, "key", "Key");
                    var name = song.Str("title") ?? title;
                    var (p, how) = SongPresentation(lib, name, song, arr, key.Str("name") ?? key.Str("starting_key") ?? a.Str("key_name"));
                    if (p is not null)
                    {
                        var it = PlaylistItem.ForPresentation(p.Id);
                        if (p.ArrangementId is { } aid) it.Json["arrangementID"] = Json.IdString(aid);
                        pl.Add(it);
                    }
                    lines.Add($"{name}: {how}");
                    break;
                default:
                    // Announcements, the message, the offering: the library's copy when there is one.
                    var want = Loose(title);
                    if (lib.Presentations.FirstOrDefault(x => Loose(x.Name) == want && want.Length > 0) is { } found) pl.Add(PlaylistItem.ForPresentation(found.Id));
                    else if (title.Length > 0) pl.Add(Header(title));
                    break;
            }
        }
        foreach (var old in lib.Show.Playlists.Where(x => x.Name == pl.Name).ToList()) lib.Show.RemovePlaylist(old.Id);
        lib.Show.AddPlaylist(pl);
        lib.MarkShowChanged();
        return new Result(pl, lines);
    }

    private static PlaylistItem Header(string text) =>
        new(new JsonObject { ["id"] = Json.IdString(Guid.NewGuid()), ["kind"] = Json.SwiftCase("header", text) });

    /// The library's copy of a song, or one built from Planning Center's lyrics. Either way the plan's key and the
    /// arrangement's order apply.
    private static (Presentation?, string) SongPresentation(Library lib, string name, JsonObject song, JsonObject arrangement, string? key)
    {
        var want = Loose(name);
        var notes = new List<string>();
        Presentation p;
        var isNew = false;
        if (lib.Presentations.FirstOrDefault(x => Loose(x.Name) == want) is { } found)
        {
            p = found;
            notes.Add("in the library");
        }
        else if (arrangement.Str("lyrics") is { } lyrics && lyrics.Trim().Length > 0)
        {
            p = TextImport.Lyrics(name, lyrics);
            p.Json.Remove("themeID");   // follows its type's theme
            if (p.Json["ccli"] is not JsonObject ccli) p.Json["ccli"] = ccli = new JsonObject();
            if (song.Str("author") is { } author) ccli["author"] = author;
            if (song["ccli_number"] is JsonValue n) ccli["songNumber"] = n.ToString();
            notes.Add("built from Planning Center's lyrics");
            isNew = true;
        }
        else return (null, "not in the library, and Planning Center has no lyrics for it");

        // Chords: Planning Center's chart, when the song has none yet.
        var hasChords = p.Groups.Any(g => g.Slides.Any(s => s.Json.Str("chords") is not null));
        if (!hasChords && arrangement.Str("chord_chart") is { } chart && chart.Contains('['))
        {
            var (chartKey, chartLines) = TextImport.ParseChart(chart);
            var (matched, total) = TextImport.Attach(p, chartKey ?? arrangement.Str("chord_chart_key"), chartLines);
            if (matched > 0) notes.Add($"chords on {matched} of {total} lines");
        }
        if (key?.Trim() is { Length: > 0 } k && Regex.IsMatch(k.Replace("m", ""), "^[A-G][#b]?$"))
        {
            p.Json["playKey"] = k;
            notes.Add("plays in " + k);
        }
        // The arrangement's sequence: ["Verse 1", "Chorus", "Verse 2", "Chorus"].
        var seq = arrangement.Arr("sequence")?.Select(x => x?.ToString() ?? "").Where(x => x.Length > 0).ToList() ?? new List<string>();
        if (seq.Count > 0)
        {
            var groups = p.Groups;
            var ids = seq.Select(s => groups.FirstOrDefault(g => g.Name.Equals(s, StringComparison.OrdinalIgnoreCase))?.Id
                                      ?? groups.FirstOrDefault(g => Loose(g.Name) == Loose(s))?.Id)
                .OfType<Guid>().ToList();
            if (ids.Count >= Math.Max(1, seq.Count / 2))
            {
                var arrName = arrangement.Str("name") ?? "Planning Center";
                var list = p.Json["arrangements"] as JsonArray ?? (JsonArray)(p.Json["arrangements"] = new JsonArray());
                foreach (var old in list.Objects().Where(x => x.Str("name") == arrName).ToList()) list.Remove(old);
                var aid = Guid.NewGuid();
                list.Add(new JsonObject
                {
                    ["id"] = Json.IdString(aid), ["name"] = arrName,
                    ["groupIDs"] = new JsonArray(ids.Select(i => (JsonNode?)Json.IdString(i)).ToArray()),
                });
                p.Json["arrangementID"] = Json.IdString(aid);
                notes.Add("arrangement " + arrName);
            }
        }
        if (isNew) lib.Add(p);
        else lib.MarkChanged(p);
        return (p, string.Join(", ", notes));
    }

    /// A name for matching: brackets dropped, then only letters and digits, in lower case.
    public static string Loose(string s)
    {
        var t = s;
        foreach (var (open, close) in new[] { ('(', ')'), ('[', ']') })
            for (var a = t.IndexOf(open); a >= 0; a = t.IndexOf(open))
            {
                var b = t.IndexOf(close, a + 1);
                t = b < 0 ? t[..a] : t[..a] + t[(b + 1)..];
            }
        return string.Concat(t.ToLowerInvariant().Where(char.IsLetterOrDigit));
    }
}
