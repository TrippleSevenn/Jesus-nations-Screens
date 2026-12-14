using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace JesusNations.Screens.Core;

/// Text commands, the same words the Mac app takes from TCP, UDP, RossTalk, OSC and the web remote, so a controller
/// set up for one (Companion, a Stream Deck, a vision mixer) drives the other:
///
///     next | prev | previous | back                 go to <command or group>
///     next item | prev item                         clear [all] | clear slide|media|music|props|messages|logo|stage
///     logo                                          look <name> | macro <name> | overlay <name> (toggles)
///     message <name> key=value;key=value            hide message | hide stage | stage <text>
///     stage layout <name> [on <screen>]             timer start|stop|reset|restart <name>
///     group <name> | slide <n> | item <n> [slide <m>] | playlist <name> item <n> [slide <m>]
///     media <name> | presentation <name> [<n>]      pause | play | resume
///     music <playlist>|next|stop | stop music | next track
///
/// Case insensitive. Names match by id, then exactly, then by how they start. What only the Mac has (Bible slides,
/// canvases, cameras, other apps' windows, its operator window's modes) parses to nothing here.
public static class CommandParser
{
    public static IReadOnlyList<LiveAction> Parse(string text, Library lib, Live live)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "stop music" or "stop the music" or "fade music" or "fade out music" or "fade the music": return One("stopAudio");
            case "next track" or "next song in the music" or "skip track": return One("nextTrack");
        }
        var line = text.Trim();
        var firstEnd = line.IndexOfAny(new[] { ' ', '\t' });
        var first = firstEnd < 0 ? line : line[..firstEnd];
        if (first.Length == 0) return None;
        var head = first.ToLowerInvariant();
        var rest = line[first.Length..].Trim();
        var lower = rest.ToLowerInvariant();
        var words = lower.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var show = lib.Show;

        switch (head)
        {
            case "next" or "go":
                if (head == "go" && lower.StartsWith("to "))
                {
                    var target = rest[3..].Trim();
                    if (target.StartsWith("the ", StringComparison.OrdinalIgnoreCase)) target = target[4..];
                    var inner = Parse(target, lib, live);
                    return inner.Count == 0 && target.Length > 0 ? Group(target) : inner;
                }
                return lower switch { "" or "slide" => One("next"), "item" or "song" => One("nextItem"), _ => None };
            case "prev" or "previous" or "back":
                return lower switch { "" or "slide" => One("previous"), "item" or "song" => One("previousItem"), _ => None };
            case "clear":
                return lower switch
                {
                    "" or "all" or "everything" => One("clearAll"),
                    "slide" or "slides" or "text" or "lyrics" => Clear("slide"),
                    "media" or "video" or "background" => Clear("media"),
                    "audio" or "music" => One("stopAudio"),
                    "props" or "prop" or "overlays" or "overlay" => Clear("props"),
                    "messages" or "message" => Clear("messages"),
                    "announcements" or "announcement" => Clear("announcements"),
                    "logo" or "to logo" => One("clearToLogo"),
                    "stage" or "stage message" => One("hideStageMessage"),
                    _ => None,
                };
            case "logo":
                return rest.Length == 0 ? One("clearToLogo") : None;
            case "music" or "audio":
                switch (lower)
                {
                    case "next" or "skip": return One("nextTrack");
                    case "stop" or "off" or "fade" or "fade out": return One("stopAudio");
                }
                return Find(show.AudioPlaylists, rest, p => p.Name, p => p.Id) is { } apl ? One("playAudioPlaylist", Json.IdString(apl.Id)) : None;
            case "media":
                var bin = show.MediaBin;
                var m = bin.FirstOrDefault(x => string.Equals(x.Name, rest, StringComparison.OrdinalIgnoreCase)) ?? Find(bin, rest, x => x.Name, x => x.Id);
                return m is null ? None : One("playMedia", m.Json.DeepClone());
            case "playlist":
            {
                var match = Regex.Match(rest, @"^(.+?)\s+item\s+(\d+)(?:\s+slide\s+(\d+))?$", RegexOptions.IgnoreCase);
                if (!match.Success) return None;
                var n = int.Parse(match.Groups[2].Value);
                var slide = match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 1;
                if (n < 1 || slide < 1 || Find(show.Playlists, match.Groups[1].Value, p => p.Name, p => p.Id) is not { } pl || n > pl.Items.Count) return None;
                return PlaylistItem(pl.Id, n - 1, slide - 1);
            }
            case "look" or "mode":
                return Find(Looks.All(show), rest, l => l.Name, l => l.Id) is { } look ? One("setLook", Json.IdString(look.Id)) : None;
            case "macro":
                return Find(Macro.All(show), rest, x => x.Name, x => x.Id) is { } macro ? One("macro", Json.IdString(macro.Id)) : None;
            case "prop" or "overlay":
                return Find(Prop.All(show), rest, x => x.Name, x => x.Id) is { } prop ? One("toggleProp", Json.IdString(prop.Id)) : None;
            case "message":
                if (lower is "hide" or "clear") return One("hideMessage");
                return Message(rest, show);
            case "hide":
                return lower switch
                {
                    "message" or "messages" => One("hideMessage"),
                    "stage" or "stage message" => One("hideStageMessage"),
                    _ => None,
                };
            case "stage":
                if (words.FirstOrDefault() == "layout")
                {
                    var name = string.Join(' ', rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Skip(1));
                    Guid? screen = null;
                    var on = name.LastIndexOf(" on ", StringComparison.OrdinalIgnoreCase);
                    if (on >= 0)
                    {
                        var sname = name[(on + 4)..];
                        if (show.Screens.FirstOrDefault(s => string.Equals(s.Name, sname, StringComparison.OrdinalIgnoreCase)) is { } sc)
                        {
                            screen = sc.Id;
                            name = name[..on];
                        }
                    }
                    if (Find(StageLayouts.All(show), name, x => x.Name, x => x.Id) is not { } layout) return None;
                    var o = new JsonObject { ["layout"] = Json.IdString(layout.Id) };
                    if (screen is { } sid) o["screen"] = Json.IdString(sid);
                    return new[] { new LiveAction("setStageLayout", o) };
                }
                return rest.Length == 0 ? One("hideStageMessage") : One("stageMessage", rest);
            case "timer":
            {
                if (words.Length == 0) return None;
                var verb = words[0];
                var name = rest[verb.Length..].Trim();
                var timers = Timers.All(show);
                var t = name.Length == 0 ? (timers.Count == 1 ? timers[0] : null) : Find(timers, name, x => x.Name, x => x.Id);
                if (t is null) return None;
                var id = Json.IdString(t.Id);
                return verb switch
                {
                    "start" => One("startTimer", id),
                    "stop" or "pause" => One("stopTimer", id),
                    "reset" => One("resetTimer", id),
                    "restart" => new[] { LiveAction.Make("resetTimer", id), LiveAction.Make("startTimer", id) },
                    _ => None,
                };
            }
            case "group":
                if (rest.Length == 0) return None;
                var groupName = live.Presentation is { } gp ? Find(gp.Groups, rest, g => g.Name, g => g.Id)?.Name : null;
                return Group(groupName ?? rest);
            case "slide":
            {
                if (words.Length != 1 || !int.TryParse(words[0], out var n) || n < 1) return None;
                if (live.Presentation is not { } p || n > live.Order.Count) return None;
                return new[] { new LiveAction("triggerSlide", new JsonObject { ["presentation"] = Json.IdString(p.Id), ["index"] = n - 1 }) };
            }
            case "item":
            {
                if (words.Length == 0 || !int.TryParse(words[0], out var n) || n < 1) return None;
                var slide = 1;
                if (words.Length == 3 && words[1] == "slide" && int.TryParse(words[2], out var s3) && s3 >= 1) slide = s3;
                else if (words.Length == 2 && int.TryParse(words[1], out var s2) && s2 >= 1) slide = s2;
                else if (words.Length != 1) return None;
                // The live service, else the newest one (the Mac numbers services newest first).
                var pl = live.Playlist ?? show.Playlists.LastOrDefault();
                if (pl is null || n > pl.Items.Count) return None;
                return PlaylistItem(pl.Id, n - 1, slide - 1);
            }
            case "presentation" or "song":
                return PresentationCommand(rest, lib);
            case "pause":
                return rest.Length == 0 || lower == "media" ? One("pauseMedia") : None;
            case "play" or "resume":
                return rest.Length == 0 || lower == "media" ? One("resumeMedia") : None;
            default:
                return None;
        }
    }

    private static readonly IReadOnlyList<LiveAction> None = Array.Empty<LiveAction>();
    private static IReadOnlyList<LiveAction> One(string name, params JsonNode?[] values) => new[] { LiveAction.Make(name, values) };
    private static IReadOnlyList<LiveAction> Clear(string layer) => One("clear", layer);
    private static IReadOnlyList<LiveAction> Group(string name) => new[] { new LiveAction("triggerGroup", new JsonObject { ["name"] = name }) };
    private static IReadOnlyList<LiveAction> PlaylistItem(Guid pl, int item, int slide) =>
        new[] { new LiveAction("triggerPlaylistItem", new JsonObject { ["playlist"] = Json.IdString(pl), ["item"] = item, ["slide"] = slide }) };

    /// Id first, then the exact name, then the start of a name. Case insensitive.
    public static T? Find<T>(IEnumerable<T> items, string query, Func<T, string> name, Func<T, Guid> id) where T : class
    {
        var q = query.Trim().ToLowerInvariant();
        if (q.Length == 0) return null;
        var list = items.ToList();
        if (Guid.TryParse(q, out var g) && list.FirstOrDefault(x => id(x) == g) is { } byId) return byId;
        return list.FirstOrDefault(x => name(x).Trim().ToLowerInvariant() == q)
               ?? list.FirstOrDefault(x => name(x).ToLowerInvariant().StartsWith(q, StringComparison.Ordinal));
    }

    private static IReadOnlyList<LiveAction> PresentationCommand(string rest, Library lib)
    {
        var all = lib.Presentations;
        var words = rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return None;
        int? number = null;
        var trimmed = rest;
        if (words.Length > 1 && int.TryParse(words[^1], out var n) && n >= 1)
        {
            number = n;
            trimmed = string.Join(' ', words[..^1]);
        }
        Presentation? Exact(string q) => all.FirstOrDefault(p => string.Equals(p.Name, q, StringComparison.OrdinalIgnoreCase));
        var hit = Exact(rest);
        var slide = 1;
        if (hit is null && number is { } a && Exact(trimmed) is { } h1) { hit = h1; slide = a; }
        hit ??= Find(all, rest, p => p.Name, p => p.Id);
        if (hit is null && number is { } b && Find(all, trimmed, p => p.Name, p => p.Id) is { } h2) { hit = h2; slide = b; }
        if (hit is null || slide > Math.Max(1, hit.Ordered(hit.ArrangementId).Count)) return None;
        return new[] { new LiveAction("triggerSlide", new JsonObject { ["presentation"] = Json.IdString(hit.Id), ["index"] = slide - 1 }) };
    }

    /// message <name> key=value;key=value, or message <name> <words> for a message with one field.
    private static IReadOnlyList<LiveAction> Message(string rest, ShowConfig show)
    {
        var defs = MessageDef.All(show);
        var lower = rest.ToLowerInvariant();
        MessageDef? def = null;
        foreach (var d in defs)
        {
            var n = d.Name.ToLowerInvariant();
            if (n.Length == 0 || !(lower == n || lower.StartsWith(n + " ", StringComparison.Ordinal))) continue;
            if (def is null || n.Length > def.Name.Length) def = d;
        }
        var argText = "";
        if (def is not null) argText = rest[def.Name.Length..];
        else if (rest.IndexOf('=') is var eq && eq >= 0)
        {
            var before = rest[..eq];
            var cut = Math.Max(0, before.LastIndexOfAny(new[] { ' ', '\t' }));
            def = Find(defs, rest[..cut], x => x.Name, x => x.Id);
            argText = rest[cut..];
        }
        else def = Find(defs, rest, x => x.Name, x => x.Id);
        if (def is null) return None;
        var values = new JsonObject();
        var tokens = def.Fields.Select(f => f.Name).ToList();
        var args = argText.Trim();
        if (args.Length > 0)
        {
            if (args.Contains('='))
            {
                foreach (var pair in args.Split(new[] { ';', '|', '&' }))
                {
                    var kv = pair.Split('=', 2).Select(x => x.Trim()).ToArray();
                    if (kv.Length != 2 || kv[0].Length == 0) continue;
                    var key = tokens.FirstOrDefault(t => string.Equals(t, kv[0], StringComparison.OrdinalIgnoreCase)) ?? kv[0];
                    values[key] = kv[1];
                }
            }
            else if (tokens.FirstOrDefault() is { } only) values[only] = args;
        }
        return new[] { new LiveAction("showMessage", new JsonObject { ["_0"] = Json.IdString(def.Id), ["_1"] = values }) };
    }
}
