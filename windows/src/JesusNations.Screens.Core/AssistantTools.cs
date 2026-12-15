using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// A tool's answer to Claude: text (JSON for anything structured), and whether it failed.
public sealed record ToolResult(string Text, bool IsError = false);

/// A tool call Claude can put right: the message tells it what to change.
public sealed class ToolException(string message) : Exception(message);

/// What the tools need from the app around them. Everything else they do through the Library and Live.
public interface IToolHost
{
    /// Asks the operator a yes or no question before something that can't be undone. Blocks until answered.
    bool Confirm(string question);
    /// Shows a presentation or playlist on the operator's screen (what is live doesn't change).
    void Show(Presentation? presentation, Playlist? playlist);
    Guid? OpenPresentationId { get; }
    Guid? OpenPlaylistId { get; }
    /// The switch that takes every output down at once.
    bool OutputsOn { get; set; }
    /// A tool changed the library or a playlist: redraw what the operator sees.
    void LibraryChanged();
}

/// What Claude can do in the Windows app, through the Claude connector. The tools, their names and their inputs match
/// the Mac app's where the Windows app can do the same, so one chat can set up a service on either computer.
/// Every call runs on the app's UI thread (the bridge hands it over), so it sees and changes what the buttons do.
public sealed class AssistantTools(Library lib, Live live, IToolHost host)
{
    private static readonly string[] Reads = ["get_show", "get_now", "get_presentation", "search_library", "live", "open"];

    /// The tools as MCP lists them: name, description, inputSchema.
    public static JsonArray Definitions() => (JsonArray)JsonNode.Parse(DefinitionsJson)!;

    public ToolResult Run(string name, JsonObject? input)
    {
        input ??= new JsonObject();
        var writes = !Reads.Contains(name) && !(name == "bible" && input.Str("action") != "slides");
        if (writes && lib.ReadOnly)
            return new("This library was opened without saving on this PC (it is open on another computer), so nothing can be " +
                       "changed here. Live commands still work.", true);
        try
        {
            var result = name switch
            {
                "get_show" => new ToolResult(Text(ShowView(input))),
                "get_now" => new ToolResult(Text(Now())),
                "get_presentation" => new ToolResult(Text(Detail(FindPresentation(input["presentation"]), input.Bool("detail", false)))),
                "search_library" => SearchLibrary(input),
                "create_presentation" => CreatePresentation(input),
                "update_presentation" => UpdatePresentation(input),
                "delete_presentation" => DeletePresentation(input),
                "create_playlist" => CreatePlaylist(input),
                "edit_playlist" => EditPlaylist(input),
                "update_playlist" => UpdatePlaylist(input),
                "set_slide_media" => SetSlideMedia(input),
                "live" => LiveCommand(input.Str("command", "")),
                "open" => Open(input),
                "bible" => BibleTool(input),
                _ => new ToolResult($"The Windows app has no tool called {name}.", true),
            };
            if (writes && !result.IsError) host.LibraryChanged();
            return result;
        }
        catch (ToolException e) { return new(e.Message, true); }
        catch (Exception e) { return new("The app could not do that: " + e.Message, true); }
    }

    // MARK: Scripture

    private ToolResult BibleTool(JsonObject input)
    {
        IReadOnlyList<Bible.Passage> passages;
        try { passages = Bible.Kjv.Passages(input.Str("reference", "")); }
        catch (ImportException e) { throw new ToolException(e.Message); }
        if (input.Str("action") == "slides")
        {
            var p = Bible.Kjv.Presentation(passages, input.Str("name") is { Length: > 0 } n ? n : null,
                (int)input.Num("max_chars", 220), input.Bool("verse_numbers", false));
            // The upcoming service: the one open in the operator window, else the one live, else the newest.
            var service = input.Bool("add_to_service", false)
                ? lib.Playlist(host.OpenPlaylistId) ?? live.Playlist ?? lib.Show.Playlists.LastOrDefault()
                : null;
            var saved = Bible.Save(lib, p, service);
            if (input.Bool("show", false)) live.Fire(saved, 0);
            var count = saved.Groups.Sum(g => g.Slides.Count);
            return new ToolResult($"Made {saved.Name}, {count} slides." + (service is null ? "" : $" Added to {service.Name}."));
        }
        return new ToolResult(string.Join("\n\n", passages.Select(p =>
            p.Reference + " (KJV)\n" + string.Join(" ", p.Verses.Select(v => $"{v.Number} {v.Text}")))));
    }

    // MARK: Reading

    private ToolResult SearchLibrary(JsonObject input)
    {
        var q = input.Str("query", "");
        var hits = new JsonArray();
        foreach (var p in lib.Search(q)) hits.Add(Brief(p));
        return new(Text(hits));
    }

    private static JsonObject Brief(Presentation p) => new()
    {
        ["id"] = Json.IdString(p.Id), ["name"] = p.Name, ["kind"] = KindName(p.Kind),
    };

    private JsonObject ShowView(JsonObject input)
    {
        var section = input.Str("section", "summary");
        var query = input.Str("query", "").Trim();
        bool Matches(string s) => query.Length == 0 || s.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        var all = section == "all";
        var o = new JsonObject();

        if (section == "summary" || all)
        {
            var current = lib.Playlist(live.PlaylistId) ?? lib.Playlist(host.OpenPlaylistId) ?? lib.Show.Playlists.FirstOrDefault();
            if (current is not null) o["current_playlist"] = PlaylistView(current);
            o["other_playlists"] = new JsonArray(lib.Show.Playlists.Where(p => p.Id != current?.Id)
                .Select(p => (JsonNode?)new JsonObject { ["id"] = Json.IdString(p.Id), ["name"] = p.Name, ["items"] = p.Items.Count }).ToArray());
            o["presentation_count"] = lib.Presentations.Count;
            o["themes"] = new JsonArray(lib.Show.Themes.Select(t => (JsonNode?)t.Name).ToArray());
            o["screens"] = new JsonArray(lib.Show.Screens.Select(s => (JsonNode?)s.Name).ToArray());
            o["media_bin_count"] = lib.Show.MediaBin.Count;
            o["timers"] = new JsonArray(Timers.All(lib.Show).Select(t => (JsonNode?)t.Name).ToArray());
            o["macros"] = new JsonArray(Macro.All(lib.Show).Select(m => (JsonNode?)m.Name).ToArray());
            o["overlays"] = new JsonArray(Prop.All(lib.Show).Select(m => (JsonNode?)m.Name).ToArray());
            o["messages"] = new JsonArray(MessageDef.All(lib.Show).Select(m => (JsonNode?)new JsonObject
            {
                ["name"] = m.Name, ["fields"] = new JsonArray(m.Fields.Select(f => (JsonNode?)f.Name).ToArray()),
            }).ToArray());
            o["looks"] = new JsonArray(Looks.All(lib.Show).Select(m => (JsonNode?)m.Name).ToArray());
            o["live"] = LiveState();
            o["computer"] = "Windows PC";
        }
        if (section == "presentations" || all)
            o["presentations"] = new JsonArray(lib.Presentations.Where(p => Matches(p.Name)).Select(p => (JsonNode?)Brief(p)).ToArray());
        if (section == "playlists" || all)
            o["playlists"] = new JsonArray(lib.Show.Playlists.Select(p => (JsonNode?)PlaylistView(p)).ToArray());
        if (section == "screens" || all)
            o["screens"] = new JsonArray(lib.Show.Screens.Select(s => (JsonNode?)new JsonObject
            {
                ["name"] = s.Name, ["role"] = s.Role == ScreenRole.Stage ? "stage" : "audience", ["enabled"] = s.Enabled,
                ["width"] = s.Width, ["height"] = s.Height,
            }).ToArray());
        if (section == "media" || all)
            o["media"] = new JsonArray(lib.Show.MediaBin.Where(m => Matches(m.Name)).Select(m => (JsonNode?)new JsonObject
            {
                ["name"] = m.Name, ["path"] = m.Path, ["kind"] = m.Kind.ToString().ToLowerInvariant(),
            }).ToArray());
        if (section == "activity")
            o["note"] = "The Windows app keeps no activity log. get_now says what is on the screens.";
        if (o.Count == 0) throw new ToolException("section is summary, presentations, playlists, screens, media or all.");
        return o;
    }

    private JsonObject PlaylistView(Playlist pl)
    {
        var items = new JsonArray();
        var list = pl.Items;
        for (var i = 0; i < list.Count; i++)
        {
            var it = list[i];
            var row = new JsonObject { ["n"] = i + 1, ["type"] = it.Kind.ToString().ToLowerInvariant(), ["name"] = ItemName(it) };
            if (it.PresentationId is { } pid) row["presentation_id"] = Json.IdString(pid);
            if (live.PlaylistId == pl.Id && live.ItemIndex == i) row["live"] = true;
            items.Add(row);
        }
        var o = new JsonObject { ["id"] = Json.IdString(pl.Id), ["name"] = pl.Name, ["items"] = items };
        if (pl.Json.Str("date") is { } d) o["date"] = d.Length >= 10 ? d[..10] : d;
        return o;
    }

    private string ItemName(PlaylistItem it) => it.Kind switch
    {
        PlaylistItemKind.Header or PlaylistItemKind.Placeholder => it.Text ?? "",
        PlaylistItemKind.Presentation => it.Label ?? lib.Presentation(it.PresentationId)?.Name ?? "(missing presentation)",
        PlaylistItemKind.Media => it.Media?.Name ?? "",
        _ => "(an item only the Mac app shows)",
    };

    private JsonObject Detail(Presentation p, bool full)
    {
        var o = new JsonObject
        {
            ["id"] = Json.IdString(p.Id), ["name"] = p.Name, ["kind"] = KindName(p.Kind), ["theme"] = lib.ThemeFor(p).Name,
            ["loops"] = p.Loops,
        };
        var arrangements = p.Arrangements;
        if (arrangements.Count > 0)
        {
            var groups = p.Groups;
            o["arrangements"] = new JsonArray(arrangements.Select(a => (JsonNode?)new JsonObject
            {
                ["name"] = a.Name,
                ["chosen"] = a.Id == p.ArrangementId,
                ["groups"] = new JsonArray(a.GroupIds.Select(id => (JsonNode?)(groups.FirstOrDefault(g => g.Id == id)?.Name ?? "?")).ToArray()),
            }).ToArray());
        }
        // The groups as written, once each: what update_presentation takes back.
        o["groups"] = new JsonArray(p.Groups.Select(g =>
        {
            var go = new JsonObject { ["id"] = Json.IdString(g.Id), ["name"] = g.Name };
            go["slides"] = new JsonArray(g.Slides.Select(s => (JsonNode?)s.PlainText).ToArray());
            return (JsonNode?)go;
        }).ToArray());
        // Play order: what the screens show, one slide after another.
        o["play_order"] = new JsonArray(p.Ordered().Select(ps =>
        {
            var so = new JsonObject { ["n"] = ps.Index + 1, ["group"] = ps.Group.Name, ["text"] = ps.Slide.PlainText };
            if (ps.Slide.Label.Length > 0) so["label"] = ps.Slide.Label;
            if (ps.Slide.Notes.Length > 0) so["notes"] = ps.Slide.Notes;
            if (ps.Slide.Media is { } m) so["media"] = m.Name;
            if (!ps.Slide.Enabled) so["skipped"] = true;
            if (ps.Slide.AutoAdvance is { } a) so["auto_advance_seconds"] = a;
            if (full) { so["id"] = Json.IdString(ps.Slide.Id); so["group_id"] = Json.IdString(ps.Group.Id); }
            return (JsonNode?)so;
        }).ToArray());
        return o;
    }

    private JsonObject Now()
    {
        var o = new JsonObject { ["live"] = LiveState() };
        if (lib.Presentation(host.OpenPresentationId) is { } p) o["open_presentation"] = Brief(p);
        if (lib.Playlist(host.OpenPlaylistId) is { } pl) o["open_playlist"] = PlaylistView(pl);
        return o;
    }

    private JsonObject LiveState()
    {
        var o = new JsonObject { ["outputs"] = host.OutputsOn ? "on" : "off" };
        if (live.Slide is { } s)
        {
            o["slide_text"] = s.PlainText;
            if (live.Presentation is { } p)
            {
                o["presentation"] = p.Name;
                o["slide"] = live.Index + 1;
                o["of"] = live.Order.Count;
                if (live.Index >= 0 && live.Index < live.Order.Count) o["group"] = live.Order[live.Index].Group.Name;
            }
        }
        else o["slide_text"] = null;
        if (live.Playlist is { } pl)
        {
            o["playlist"] = pl.Name;
            if (live.ItemIndex >= 0) o["item"] = live.ItemIndex + 1;
        }
        if (live.ShownMedia is { } m) o["media"] = m.Name;
        if (live.Logo) o["logo"] = true;
        if (live.Next is { } next) o["next_text"] = next.Slide.PlainText;
        if (live.StageMessage is { } sm) o["stage_message"] = sm;
        if (Looks.Current(lib.Show) is { } look) o["look"] = look.Name;
        if (live.Message is { } msg) o["message"] = msg.Text;
        if (live.PropsShown.Count > 0) o["overlays"] = new JsonArray(live.PropsShown.Select(p => (JsonNode?)p.Name).ToArray());
        if (live.MediaPaused) o["media_paused"] = true;
        if (live.Audio.Playing is { } music) o["music"] = music.Name;
        // Timers that are running or have run, in seconds as their readout shows them (left, or elapsed).
        var now = DateTime.Now;
        var timers = Timers.All(lib.Show)
            .Where(t => live.TimerRunFor(t.Id) is { } r && (r.Running || r.Banked != 0))
            .Select(t => (JsonNode?)new JsonObject
            {
                ["name"] = t.Name, ["running"] = live.TimerRunFor(t.Id)!.Running, ["seconds"] = (int)Math.Round(live.TimerValue(t, now)),
            }).ToArray();
        if (timers.Length > 0) o["timers"] = new JsonArray(timers);
        return o;
    }

    // MARK: Presentations

    private ToolResult CreatePresentation(JsonObject input)
    {
        var kind = ParseKind(input.Str("kind")) ?? PresentationKind.Other;
        var p = Presentation.Make(input.Str("name", "Untitled").Trim() is { Length: > 0 } n ? n : "Untitled", kind);
        var notes = new List<string>();
        if (input.Str("theme") is { Length: > 0 } t)
        {
            if (FindTheme(t) is { } th) p.Json["themeID"] = Json.IdString(th.Id);
            else notes.Add($"No theme called {t}; it uses the theme for its kind.");
        }
        p.Json["groups"] = BuildGroups(input["groups"], []);
        if (StringList(input["arrangement"]) is { } arr) SetArrangement(p, arr);
        p.Json["loops"] = input["loop"] is JsonValue lv && lv.TryGetValue<bool>(out var loops) ? loops : kind == PresentationKind.Announcement;
        if (p.Json["ccli"] is JsonObject ccli)
        {
            if (input.Str("ccli_song_number") is { } num) ccli["songNumber"] = num;
            if (input.Str("author") is { } author) ccli["author"] = author;
        }
        TimeLoop(p);
        lib.Add(p);
        host.Show(p, null);
        var o = new JsonObject { ["id"] = Json.IdString(p.Id), ["slides"] = p.Ordered().Count };
        if (notes.Count > 0) o["notes"] = Strings(notes);
        return new(Text(o));
    }

    private ToolResult UpdatePresentation(JsonObject input)
    {
        var p = FindPresentation(input["presentation"]);
        var notes = new List<string>();
        if (input.Str("name") is { Length: > 0 } name) p.Name = name.Trim();
        if (input.Str("kind") is { } k)
        {
            if (ParseKind(k) is { } kind) p.Json["kind"] = KindName(kind);
            else notes.Add($"{k} isn't a kind; kept {KindName(p.Kind)}.");
        }
        if (input.Str("theme") is { Length: > 0 } t)
        {
            if (FindTheme(t) is { } th) p.Json["themeID"] = Json.IdString(th.Id);
            else notes.Add($"No theme called {t}; kept {lib.ThemeFor(p).Name}.");
        }
        if (input["groups"] is JsonArray)
        {
            var before = p.Groups;
            p.Json["groups"] = BuildGroups(input["groups"], before);
            notes.AddRange(KeepArrangements(p, before, placing: input["arrangement"] is JsonArray));
        }
        if (input.Bool("clear_arrangements", false))
        {
            var had = p.Arrangements;
            if (had.Count > 0)
                notes.Add($"Deleted every arrangement ({string.Join(", ", had.Select(a => a.Name))}); the groups play as written.");
            p.Json["arrangements"] = new JsonArray();
            p.Json.Remove("arrangementID");
        }
        if (StringList(input["arrangement"]) is { } arr) SetArrangement(p, arr);
        if (input["loop"] is JsonValue lv && lv.TryGetValue<bool>(out var loops)) p.Json["loops"] = loops;
        foreach (var macOnly in new[] { "stream_theme", "intro" })
            if (input.ContainsKey(macOnly)) notes.Add($"{macOnly} is set in the Mac app; the Windows app left it as it was.");
        TimeLoop(p);
        lib.MarkChanged(p);
        notes.AddRange(DropStalePlaylistArrangements(p));
        live.Refresh();
        var o = new JsonObject { ["id"] = Json.IdString(p.Id), ["slides"] = p.Ordered().Count };
        if (notes.Count > 0) o["notes"] = Strings(notes);
        return new(Text(o));
    }

    private ToolResult DeletePresentation(JsonObject input)
    {
        var p = FindPresentation(input["presentation"]);
        if (!host.Confirm($"Claude wants to move \"{p.Name}\" to the library's Trash folder. It is also taken out of every service.\n\nMove it?"))
            return new("The operator chose to keep it.");
        lib.Delete(p);
        live.Refresh();
        live.PlaylistEdited();
        return new("Moved to the library's Trash folder.");
    }

    /// The groups Claude sent, matched to the presentation's own by id, by name and position, or renamed in place.
    /// A matched slide keeps everything else on it (its id, design, media, actions and the Mac app's formatting);
    /// only its words, label, notes and timing change, and only when given.
    internal static JsonArray BuildGroups(JsonNode? v, IReadOnlyList<SlideGroup> old)
    {
        var list = (v as JsonArray)?.OfType<JsonObject>().ToList() ?? new List<JsonObject>();
        var used = new HashSet<Guid>();
        var newNames = list.Select(g => g.Str("name", "Group")).ToHashSet();
        var result = new JsonArray();
        for (var gi = 0; gi < list.Count; gi++)
        {
            var g = list[gi];
            var name = g.Str("name", "Group");
            var given = g.Id("id") is { } gid ? old.FirstOrDefault(o => o.Id == gid && !used.Contains(gid)) : null;
            var sameSpot = gi < old.Count && old[gi].Name == name && !used.Contains(old[gi].Id) ? old[gi] : null;
            var renamed = gi < old.Count && !used.Contains(old[gi].Id) && !newNames.Contains(old[gi].Name) ? old[gi] : null;
            var prior = given ?? sameSpot ?? old.FirstOrDefault(o => o.Name == name && !used.Contains(o.Id)) ?? renamed;
            if (prior is not null) used.Add(prior.Id);

            // A slide is {"text": ...}; a plain string is taken as its text.
            var slideInput = (g["slides"] as JsonArray ?? new JsonArray()).Select(n => n switch
            {
                JsonObject o => o,
                JsonValue sv when sv.TryGetValue<string>(out var text) => new JsonObject { ["text"] = text },
                _ => null,
            }).OfType<JsonObject>().ToList();
            var priorSlides = prior?.Slides ?? Array.Empty<Slide>();
            var slides = new JsonArray();
            for (var i = 0; i < slideInput.Count; i++)
            {
                var s = slideInput[i];
                var words = s.Str("text", "");
                Slide slide;
                if (i < priorSlides.Count)
                {
                    slide = new Slide((JsonObject)priorSlides[i].Json.DeepClone());
                    var elements = slide.Json.ArrMake("elements");
                    var textElement = elements.OfType<JsonObject>().FirstOrDefault(e => e.Str("kind", "text") == "text");
                    if (textElement is not null)
                    {
                        if (textElement.Str("text", "") != words)
                        {
                            var el = new SlideElement(textElement);
                            if (words.Length == 0 && el.Box == Box.Safe && textElement["style"] is null) elements.Remove(textElement);
                            else textElement["text"] = words;
                        }
                    }
                    else if (words.Length > 0) elements.Insert(0, SlideElement.MakeText(words).Json);
                    if (s.Str("label") is { } l) slide.Label = l;
                }
                else slide = Slide.MakeText(words, s.Str("label") ?? "");
                if (s.Str("notes") is { } notes) slide.Notes = notes;
                if (s.Num("auto_advance_seconds") is { } a) slide.Json["autoAdvance"] = a;
                slides.Add(slide.Json);
            }

            JsonObject group;
            if (prior is not null)
            {
                group = (JsonObject)prior.Json.DeepClone();
                // A renamed group takes its new name's colour, unless the operator had chosen one.
                var chosen = prior.Color.Hex != SlideGroup.DefaultColor(prior.Name).Hex;
                if (prior.Name != name && !chosen) group["color"] = SlideGroup.DefaultColor(name).ToJson();
                group["name"] = name;
            }
            else group = SlideGroup.Make(name).Json;
            group["slides"] = slides;
            result.Add(group);
        }
        return result;
    }

    /// After the groups change: every arrangement keeps its order, less the groups that are gone; one left empty is
    /// deleted. Says what changed, and which new groups no arrangement plays yet.
    internal static List<string> KeepArrangements(Presentation p, IReadOnlyList<SlideGroup> before, bool placing)
    {
        var ids = p.Groups.Select(g => g.Id).ToHashSet();
        var oldIds = before.Select(g => g.Id).ToHashSet();
        var notes = new List<string>();
        var arrangements = p.Json.Arr("arrangements");
        foreach (var a in arrangements.Objects().Reverse().ToList())
        {
            var gids = (a.Arr("groupIDs") ?? new JsonArray()).Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) && Guid.TryParse(s, out var g) ? g : Guid.Empty).ToList();
            var kept = gids.Where(ids.Contains).ToList();
            if (kept.Count == gids.Count) continue;
            var lost = before.Where(g => !ids.Contains(g.Id) && gids.Contains(g.Id)).Select(g => g.Name).ToList();
            var name = a.Str("name", "");
            if (kept.Count == 0)
            {
                notes.Add($"Arrangement {name} had only removed groups and was deleted.");
                arrangements!.Remove(a);
            }
            else
            {
                notes.Add(lost.Count > 0 ? $"Arrangement {name} no longer plays {string.Join(", ", lost)}." : $"Arrangement {name} lost groups that are gone.");
                a["groupIDs"] = new JsonArray(kept.Select(g => (JsonNode?)Json.IdString(g)).ToArray());
            }
        }
        if (p.ArrangementId is { } chosen && !p.Arrangements.Any(a => a.Id == chosen)) p.Json.Remove("arrangementID");
        var added = p.Groups.Where(g => !oldIds.Contains(g.Id)).Select(g => g.Name).ToList();
        if (added.Count > 0 && !placing && p.Arrangements.Count > 0)
            notes.Add($"New groups {string.Join(", ", added)} are in no arrangement yet; send arrangement to place them in the chosen one.");
        return notes;
    }

    /// Group names in the order they are sung, saved as the "Assistant" arrangement and chosen. Other saved
    /// arrangements stay.
    internal static void SetArrangement(Presentation p, IReadOnlyList<string> names)
    {
        var groups = p.Groups;
        var ids = names.Select(n => groups.FirstOrDefault(g => string.Equals(g.Name, n.Trim(), StringComparison.OrdinalIgnoreCase))?.Id)
            .OfType<Guid>().ToList();
        if (ids.Count == 0) return;
        var idArray = new JsonArray(ids.Select(g => (JsonNode?)Json.IdString(g)).ToArray());
        var arrangements = p.Json.ArrMake("arrangements");
        var mine = arrangements.Objects().FirstOrDefault(a => a.Str("name") == "Assistant");
        if (mine is null)
        {
            mine = new JsonObject { ["id"] = Json.IdString(Guid.NewGuid()), ["name"] = "Assistant" };
            arrangements.Add(mine);
        }
        mine["groupIDs"] = idArray;
        p.Json["arrangementID"] = mine["id"]!.DeepClone();
    }

    /// An announcement loop steps on its own: a slide with no time of its own gets 8 seconds, as the Mac app does.
    internal static void TimeLoop(Presentation p)
    {
        if (p.Kind != PresentationKind.Announcement || !p.Loops) return;
        foreach (var g in p.Groups)
            foreach (var s in g.Slides)
                if (s.AutoAdvance is null) s.Json["autoAdvance"] = 8.0;
    }

    /// Playlist items that chose an arrangement this presentation no longer has play its own order.
    private List<string> DropStalePlaylistArrangements(Presentation p)
    {
        var have = p.Arrangements.Select(a => a.Id).ToHashSet();
        var count = 0;
        foreach (var pl in lib.Show.Playlists)
            foreach (var it in pl.Items)
                if (it.PresentationId == p.Id && it.ArrangementId is { } a && !have.Contains(a))
                {
                    it.Json.Remove("arrangementID");
                    count++;
                }
        if (count == 0) return [];
        lib.MarkShowChanged();
        return [count == 1 ? "1 playlist item chose a deleted arrangement and now plays the song's own order."
                           : $"{count} playlist items chose a deleted arrangement and now play the song's own order."];
    }

    // MARK: Playlists

    private ToolResult CreatePlaylist(JsonObject input)
    {
        var pl = Playlist.Make(input.Str("name", "Service").Trim() is { Length: > 0 } n ? n : "Service");
        if (input.Str("date") is { Length: > 0 } d)
        {
            if (!DateTime.TryParseExact(d.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                throw new ToolException($"{d} isn't a date; give YYYY-MM-DD.");
            pl.Json["date"] = Json.DateString(new DateTimeOffset(day, TimeZoneInfo.Local.GetUtcOffset(day)));
        }
        pl.Json["items"] = new JsonArray(BuildItems(input["items"]).Select(i => (JsonNode?)i.Json).ToArray());
        lib.Show.AddPlaylist(pl);
        lib.MarkShowChanged();
        host.Show(null, pl);
        return new(Text(new JsonObject { ["id"] = Json.IdString(pl.Id), ["items"] = pl.Items.Count }));
    }

    private ToolResult UpdatePlaylist(JsonObject input)
    {
        var pl = FindPlaylist(input["playlist"]);
        if (input.Str("name") is { Length: > 0 } name) pl.Name = name.Trim();
        if (input["items"] is JsonArray)
        {
            var items = KeepIds(BuildItems(input["items"]), pl.Items);
            pl.Json["items"] = new JsonArray(items.Select(i => (JsonNode?)i.Json).ToArray());
            live.PlaylistEdited();
        }
        lib.MarkShowChanged();
        return new("Saved.");
    }

    /// New items take the ids of old items of the same kind, in order, so the live item and the operator's place
    /// follow them.
    internal static List<PlaylistItem> KeepIds(List<PlaylistItem> fresh, IReadOnlyList<PlaylistItem> old)
    {
        var pool = old.ToList();
        foreach (var n in fresh)
        {
            var j = pool.FindIndex(o => JsonNode.DeepEquals(o.Json["kind"], n.Json["kind"]));
            if (j < 0) continue;
            n.Json["id"] = Json.IdString(pool[j].Id);
            if (n.ArrangementId is null && pool[j].ArrangementId is { } a) n.Json["arrangementID"] = Json.IdString(a);
            pool.RemoveAt(j);
        }
        return fresh;
    }

    private ToolResult EditPlaylist(JsonObject input)
    {
        Playlist pl;
        if (input.ContainsKey("playlist") && input["playlist"] is not null) pl = FindPlaylist(input["playlist"]);
        else pl = lib.Playlist(live.PlaylistId) ?? lib.Playlist(host.OpenPlaylistId) ?? throw new ToolException("Say which playlist.");
        var items = pl.Json.ArrMake("items");
        var list = pl.Items.ToList();

        int Find(string reference)
        {
            var r = reference.Trim();
            if (r.Equals("live", StringComparison.OrdinalIgnoreCase))
            {
                if (live.PlaylistId == pl.Id && live.ItemIndex >= 0 && live.ItemIndex < list.Count) return live.ItemIndex;
                throw new ToolException($"Nothing from {pl.Name} is on screen now.");
            }
            if (int.TryParse(r, out var n))
            {
                if (n < 1 || n > list.Count) throw new ToolException($"{pl.Name} has {list.Count} items.");
                return n - 1;
            }
            var hits = Enumerable.Range(0, list.Count).Where(i => string.Equals(ItemName(list[i]), r, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 1) return hits[0];
            if (hits.Count > 1)
                throw new ToolException($"{r} is in {pl.Name} {hits.Count} times (items {string.Join(", ", hits.Select(h => h + 1))}). Say which by number.");
            throw new ToolException($"No item called {r} in {pl.Name}.");
        }
        int Target(int count) =>
            input.Str("after") is { } a ? Find(a) + 1 : input.Str("before") is { } b ? Find(b) : count;

        if (input["insert"] is JsonObject ins)
        {
            var it = BuildItems(new JsonArray(ins.DeepClone()))[0];
            if (input.Str("label") is { Length: > 0 } label) it.Json["label"] = label;
            var at = Math.Min(Target(list.Count), list.Count);
            items.Insert(at, it.Json);
        }
        else if (input.Str("move") is { } m)
        {
            var from = Find(m);
            var at = Target(list.Count);
            var node = items[from]!;
            items.RemoveAt(from);
            if (at > from) at--;
            items.Insert(Math.Min(at, items.Count), node);
        }
        else if (input.Str("remove") is { } r)
        {
            var i = Find(r);
            if (live.PlaylistId == pl.Id && live.ItemIndex == i && (live.Slide is not null || live.Media is not null))
                throw new ToolException($"{ItemName(list[i])} is on screen now. Clear it or move on first.");
            items.RemoveAt(i);
        }
        else throw new ToolException("Give insert, move or remove.");

        lib.MarkShowChanged();
        live.PlaylistEdited();
        var names = pl.Items.Select((it, i) => (JsonNode?)$"{i + 1}. {ItemName(it)}").ToArray();
        return new(Text(new JsonObject { ["items"] = new JsonArray(names) }));
    }

    private List<PlaylistItem> BuildItems(JsonNode? v)
    {
        var result = new List<PlaylistItem>();
        foreach (var i in (v as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            if (i.Str("header") is { } h)
            {
                var item = new PlaylistItem(new JsonObject { ["id"] = Json.IdString(Guid.NewGuid()), ["kind"] = Json.SwiftCase("header", h) });
                if (i.Str("color") is { } c)
                {
                    if (Rgba.FromHex(c) is { } rgba) item.Json["color"] = rgba.ToJson();
                    else throw new ToolException($"{c} isn't a colour; give #RRGGBB.");
                }
                result.Add(item);
            }
            else if (i.Str("placeholder") is { } n)
                result.Add(new PlaylistItem(new JsonObject { ["id"] = Json.IdString(Guid.NewGuid()), ["kind"] = Json.SwiftCase("placeholder", n) }));
            else if (i["presentation"] is not null)
                result.Add(PlaylistItem.ForPresentation(FindPresentation(i["presentation"]).Id));
            else if (i.Str("media") is { } m)
                result.Add(PlaylistItem.ForMedia(MediaFor(m)));
            else throw new ToolException("Each item needs a header, placeholder, presentation or media.");
        }
        return result;
    }

    // MARK: Media

    private ToolResult SetSlideMedia(JsonObject input)
    {
        var p = FindPresentation(input["presentation"]);
        var path = input.Str("media", "").Trim();
        var media = path.Length == 0 ? null : MediaFor(path);
        if (media?.Kind == MediaKind.Audio) throw new ToolException("Sounds don't go on slides in the Windows app; give a picture or video.");
        var order = p.Ordered();
        var wanted = input["slides"] is JsonArray nums
            ? nums.Select(n => Json.Num(n)).OfType<double>().Select(d => (int)d).ToList()
            : Enumerable.Range(1, order.Count).ToList();
        var bad = wanted.Where(n => n < 1 || n > order.Count).ToList();
        if (bad.Count > 0) throw new ToolException($"{p.Name} has {order.Count} slides; there is no slide {string.Join(", ", bad)}.");
        var targets = wanted.Select(n => order[n - 1].Slide.Id).ToHashSet();
        foreach (var g in p.Groups)
            foreach (var s in g.Slides)
                if (targets.Contains(s.Id)) s.Json.SetOrRemove("media", media?.Json.DeepClone());
        lib.MarkChanged(p);
        live.Refresh();
        return new("Saved.");
    }

    /// A media bin item by path or name, or a picture, video or sound file on this PC: copied into the library's
    /// Media folder and added to the media bin, so the library carries it to the next computer.
    private MediaRef MediaFor(string pathOrName)
    {
        var s = pathOrName.Trim();
        var bin = lib.Show.MediaBin;
        var hit = bin.FirstOrDefault(m => string.Equals(m.Path, s, StringComparison.OrdinalIgnoreCase))
                  ?? bin.FirstOrDefault(m => string.Equals(m.Name, s, StringComparison.OrdinalIgnoreCase));
        if (hit is not null) return new MediaRef((JsonObject)hit.Json.DeepClone());
        if (!File.Exists(s)) throw new ToolException($"No media called {s} in the media bin, and no file at that path on this PC.");
        var kind = MediaRef.KindForFile(s);
        if (kind is not (MediaKind.Image or MediaKind.Video or MediaKind.Audio))
            throw new ToolException($"{Path.GetFileName(s)} isn't a picture, video or sound the app can play.");
        var copy = lib.CopyIntoMedia(s);
        var made = MediaRef.Make(copy, kind, loop: kind == MediaKind.Video);
        if (!bin.Any(m => string.Equals(m.Path, made.Path, StringComparison.OrdinalIgnoreCase))) lib.Show.AddMedia(made);
        lib.MarkShowChanged();
        return new MediaRef((JsonObject)made.Json.DeepClone());
    }

    // MARK: Live

    private ToolResult LiveCommand(string command)
    {
        var cmd = command.Trim();
        var lower = cmd.ToLowerInvariant();
        var words = lower.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string Rest(int from) => string.Join(' ', cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(from));

        switch (lower)
        {
            case "next" or "next slide" or "go": live.GoNext(); return Done();
            case "previous" or "prev" or "previous slide" or "back": live.GoPrevious(); return Done();
            case "next item": live.NextItem(); return Done();
            case "previous item": live.PreviousItem(); return Done();
            case "clear all" or "clear": live.ClearAll(); return Done();
            case "clear slide" or "clear text" or "clear words": live.ClearSlide(); return Done();
            case "clear media" or "clear background": live.ClearMedia(); return Done();
            case "logo" or "clear to logo": live.ClearToLogo(); return Done();
            case "stage" or "hide stage" or "hide stage message" or "clear stage" or "clear stage message": live.SetStageMessage(null); return Done();
            case "clear props" or "clear prop" or "clear overlays" or "clear overlay": live.ClearProps(); return Done();
            case "clear messages" or "clear message" or "hide message" or "hide messages" or "message hide" or "message clear": live.HideMessage(); return Done();
            case "pause media" or "pause": live.Perform(LiveAction.Make("pauseMedia")); return Done();
            case "resume media" or "resume" or "play": live.Perform(LiveAction.Make("resumeMedia")); return Done();
            case "stop music" or "stop the music" or "fade music" or "fade out music" or "fade the music" or "clear audio" or "clear music":
                live.Audio.Stop(); return Done();
            case "next track" or "skip track": live.Audio.Next(); return Done();
        }
        if (words.Length >= 2 && words[0] is "music" or "audio")
        {
            switch (Rest(1).ToLowerInvariant())
            {
                case "next" or "skip": live.Audio.Next(); return Done();
                case "stop" or "off" or "fade" or "fade out": live.Audio.Stop(); return Done();
            }
            var all = lib.Show.AudioPlaylists;
            var want = Rest(1);
            var pl = all.FirstOrDefault(x => string.Equals(x.Name, want, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(x => x.Name.Contains(want, StringComparison.OrdinalIgnoreCase))
                ?? throw new ToolException(NotFound("music playlist", want, all.Select(x => x.Name)));
            live.Audio.PlayPlaylist(pl.Id);
            return Done();
        }
        if (words.Length >= 2 && words[0] == "macro")
        {
            var m = Macro.Find(lib.Show, Rest(1)) ?? throw new ToolException(NotFound("macro", Rest(1), Macro.All(lib.Show).Select(x => x.Name)));
            live.RunMacro(m);
            return Done();
        }
        if (words.Length >= 2 && words[0] is "prop" or "overlay")
        {
            var p = Prop.Find(lib.Show, Rest(1)) ?? throw new ToolException(NotFound("overlay", Rest(1), Prop.All(lib.Show).Select(x => x.Name)));
            live.ToggleProp(p.Id);
            return Done();
        }
        if (words.Length >= 2 && words[0] is "look" or "mode")
        {
            var l = Looks.Find(lib.Show, Rest(1)) ?? throw new ToolException(NotFound("look", Rest(1), Looks.All(lib.Show).Select(x => x.Name)));
            live.SetLook(l.Id);
            return Done();
        }
        if (words.Length >= 2 && words[0] == "message")
        {
            var (def, values) = ParseMessage(Rest(1));
            live.ShowMessage(def.Id, values);
            return Done();
        }
        if (words.Length >= 2 && words[0] == "stage" && words[1] != "layout")
        {
            live.SetStageMessage(Rest(1));
            return Done();
        }
        if (words.Length >= 2 && words[0] == "timer")
        {
            // timer add|subtract <minutes> [name]: more or less time left on a countdown, more or less counted on an elapsed timer.
            if (words.Length >= 3 && words[1] is "add" or "subtract" or "remove" && double.TryParse(words[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var minutes))
            {
                var name = Rest(3);
                var t = Timers.Find(lib.Show, name) ?? throw new ToolException(name.Length == 0 ? "Say which timer." : $"No timer called {name}.");
                if (t.Kind == TimerKind.CountdownToTime) throw new ToolException($"{t.Name} counts to a time of day; change its target in the Mac app.");
                live.AdjustTimer(t, minutes * 60 * (words[1] == "add" ? 1 : -1));
                return Done();
            }
            var timer = Timers.Find(lib.Show, Rest(2));
            if (timer is null)
            {
                var names = Timers.All(lib.Show).Select(x => x.Name).ToList();
                throw new ToolException(names.Count == 0 ? "This library has no timers. They are made in the Mac app."
                    : Rest(2).Length == 0 ? $"Say which timer: {string.Join(", ", names)}." : $"No timer called {Rest(2)}. There are {string.Join(", ", names)}.");
            }
            switch (words[1])
            {
                case "start": live.StartTimer(timer.Id); return Done();
                case "stop" or "pause": live.StopTimer(timer.Id); return Done();
                case "reset": live.ResetTimer(timer.Id); return Done();
                case "restart": live.ResetTimer(timer.Id); live.StartTimer(timer.Id); return Done();
            }
        }
        if (words.Length == 2 && words[0] is "outputs" or "screens")
        {
            switch (words[1])
            {
                case "on" or "show": host.OutputsOn = true; return Done();
                case "off" or "hide": host.OutputsOn = false; return Done();
                case "toggle": host.OutputsOn = !host.OutputsOn; return Done();
            }
        }
        if (words.Length == 2 && words[0] == "slide" && int.TryParse(words[1], out var slideNumber))
        {
            var p = live.Presentation ?? lib.Presentation(host.OpenPresentationId) ?? throw new ToolException("No presentation is live or open.");
            var fromPlaylist = live.Presentation is not null ? live.PlaylistId : null;
            FireSlide(p, slideNumber, fromPlaylist, fromPlaylist is null ? -1 : live.ItemIndex);
            return Done();
        }
        if (words.Length >= 2 && words[0] == "item" && int.TryParse(words[1], out var itemNumber))
        {
            var pl = live.Playlist ?? lib.Playlist(host.OpenPlaylistId) ?? throw new ToolException("No playlist is live or open.");
            FireItem(pl, itemNumber, SlideAfter(words, 2));
            return Done();
        }
        if (words.Length >= 4 && words[0] == "playlist")
        {
            var at = Array.LastIndexOf(words, "item");
            if (at > 1 && at + 1 < words.Length && int.TryParse(words[at + 1], out var n))
            {
                var pl = FindPlaylist(JsonValue.Create(string.Join(' ', cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1..at])));
                FireItem(pl, n, SlideAfter(words, at + 2));
                return Done();
            }
        }
        if (words.Length >= 2 && words[0] == "presentation")
        {
            var rest = Rest(1);
            var number = 1;
            var parts = rest.Split(' ');
            if (parts.Length > 1 && int.TryParse(parts[^1], out var last)) { number = last; rest = string.Join(' ', parts[..^1]); }
            FireSlide(FindPresentation(JsonValue.Create(rest)), number, null, -1);
            return Done();
        }
        if (words.Length >= 2 && (words[0] == "group" || (words[0] == "go" && words.Length >= 3 && words[1] == "to")))
        {
            var name = words[0] == "group" ? Rest(1) : Rest(2);
            var p = live.Presentation ?? lib.Presentation(host.OpenPresentationId) ?? throw new ToolException("No presentation is live or open.");
            var order = live.Presentation is not null ? live.Order : p.Ordered();
            var hit = order.FirstOrDefault(s => string.Equals(s.Group.Name, name, StringComparison.OrdinalIgnoreCase))
                      ?? order.FirstOrDefault(s => s.Group.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                      ?? throw new ToolException($"{p.Name} has no group called {name}. It has {string.Join(", ", order.Select(s => s.Group.Name).Distinct())}.");
            var fromPlaylist = live.Presentation is not null ? live.PlaylistId : null;
            live.Fire(p, hit.Index, fromPlaylist, fromPlaylist is null ? -1 : live.ItemIndex);
            return Done();
        }
        if (words.Length >= 2 && words[0] == "media")
        {
            var m = MediaFor(Rest(1));
            if (m.Kind == MediaKind.Audio) throw new ToolException("The Windows app plays pictures and videos on the screens, not sounds.");
            live.PlayMedia(m);
            return Done();
        }
        return new($"The Windows app does not understand \"{cmd}\". It knows: next, previous, next item, previous item, clear all, " +
                   "clear slide, clear media, logo, outputs on|off|toggle, slide <n>, item <n> [slide <m>], " +
                   "playlist <name> item <n> [slide <m>], presentation <name> [<n>], group <name>, go to <group>, media <name>, " +
                   "stage <message>, hide stage, timer start|stop|reset|restart [<name>], timer add|subtract <minutes> [<name>], " +
                   "macro <name>, overlay <name>, clear overlays, message <name> [<words> | field=value; ...], hide message, look <name>, " +
                   "pause media, resume media, music <music playlist>|next|stop, stop music, next track.", true);

        ToolResult Done() => new(Text(LiveState()));
    }

    private static string NotFound(string kind, string name, IEnumerable<string> names)
    {
        var all = names.ToList();
        return all.Count == 0 ? $"This library has no {kind}s. They are made in the Mac app."
            : $"No {kind} called {name}. There are {string.Join(", ", all)}.";
    }

    /// message <name> [<words> | field=value; field=value], as the Mac reads it: the longest message name the words
    /// start with, then either the value of its only field, or field=value pairs.
    private (MessageDef Def, JsonObject Values) ParseMessage(string rest)
    {
        var defs = MessageDef.All(lib.Show);
        MessageDef? def = null;
        foreach (var d in defs)
        {
            var n = d.Name.ToLowerInvariant();
            var lower = rest.ToLowerInvariant();
            if (n.Length == 0 || !(lower == n || lower.StartsWith(n + " ", StringComparison.Ordinal))) continue;
            if (def is null || n.Length > def.Name.Length) def = d;
        }
        var args = "";
        if (def is not null) args = rest[def.Name.Length..];
        else if (rest.IndexOf('=') is var eq and >= 0)
        {
            var before = rest[..eq];
            var cut = Math.Max(0, before.LastIndexOfAny([' ', '\t']));
            def = MessageDef.Find(lib.Show, rest[..cut]);
            args = rest[cut..];
        }
        else def = MessageDef.Find(lib.Show, rest);
        if (def is null) throw new ToolException(NotFound("message", rest, defs.Select(x => x.Name)));
        var values = new JsonObject();
        var fields = def.Fields.Select(f => f.Name).ToList();
        args = args.Trim();
        if (args.Length > 0)
        {
            if (args.Contains('='))
                foreach (var pair in args.Split([';', '|', '&']))
                {
                    var kv = pair.Split('=', 2).Select(x => x.Trim()).ToArray();
                    if (kv.Length != 2 || kv[0].Length == 0) continue;
                    var key = fields.FirstOrDefault(f => string.Equals(f, kv[0], StringComparison.OrdinalIgnoreCase)) ?? kv[0];
                    values[key] = kv[1];
                }
            else if (fields.Count > 0) values[fields[0]] = args;
        }
        return (def, values);
    }

    private static int SlideAfter(string[] words, int at) =>
        at + 1 < words.Length && words[at] == "slide" && int.TryParse(words[at + 1], out var s) ? s : 1;

    private void FireSlide(Presentation p, int number, Guid? playlist, int item)
    {
        var count = playlist is not null && lib.Playlist(playlist) is { } pl && item >= 0 && item < pl.Items.Count
            ? p.Ordered(pl.Items[item].ArrangementId ?? p.ArrangementId).Count : p.Ordered().Count;
        if (number < 1 || number > count) throw new ToolException($"{p.Name} has {count} slides.");
        live.Fire(p, number - 1, playlist, item);
    }

    private void FireItem(Playlist pl, int number, int slide)
    {
        var items = pl.Items;
        if (number < 1 || number > items.Count) throw new ToolException($"{pl.Name} has {items.Count} items.");
        var it = items[number - 1];
        switch (it.Kind)
        {
            case PlaylistItemKind.Presentation when lib.Presentation(it.PresentationId) is { } p:
                if (slide == 1) live.FireItem(pl, number - 1);
                else FireSlide(p, slide, pl.Id, number - 1);
                break;
            case PlaylistItemKind.Media:
                live.FireItem(pl, number - 1);
                break;
            default:
                throw new ToolException($"Item {number} of {pl.Name} ({ItemName(it)}) has nothing to show.");
        }
    }

    private ToolResult Open(JsonObject input)
    {
        Presentation? p = input["presentation"] is not null ? FindPresentation(input["presentation"]) : null;
        Playlist? pl = input["playlist"] is not null ? FindPlaylist(input["playlist"]) : null;
        if (p is null && pl is null) throw new ToolException("Give a presentation or a playlist.");
        host.Show(p, pl);
        return new("Shown.");
    }

    // MARK: Lookups

    private Presentation FindPresentation(JsonNode? v)
    {
        var s = AsString(v).Trim();
        if (Guid.TryParse(s, out var id) && lib.Presentation(id) is { } byId) return byId;
        return lib.Presentations.FirstOrDefault(p => string.Equals(p.Name, s, StringComparison.OrdinalIgnoreCase))
               ?? (s.Length > 0 ? lib.Presentations.FirstOrDefault(p => p.Name.StartsWith(s, StringComparison.OrdinalIgnoreCase)) : null)
               ?? throw new ToolException($"No presentation called {s}. Use search_library or get_show for the list.");
    }

    private Playlist FindPlaylist(JsonNode? v)
    {
        var s = AsString(v).Trim();
        var all = lib.Show.Playlists;
        if (Guid.TryParse(s, out var id) && all.FirstOrDefault(p => p.Id == id) is { } byId) return byId;
        return all.FirstOrDefault(p => string.Equals(p.Name, s, StringComparison.OrdinalIgnoreCase))
               ?? throw new ToolException($"No playlist called {s}.");
    }

    private Theme? FindTheme(string s)
    {
        var all = lib.Show.Themes;
        if (Guid.TryParse(s, out var id)) return all.FirstOrDefault(t => t.Id == id);
        return all.FirstOrDefault(t => string.Equals(t.Name, s.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static string AsString(JsonNode? v) =>
        v is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : v?.ToJsonString() ?? "";

    private static List<string>? StringList(JsonNode? v) =>
        v is JsonArray a ? a.Select(n => n is JsonValue sv && sv.TryGetValue<string>(out var s) ? s : null).OfType<string>().ToList() : null;

    private static JsonArray Strings(IEnumerable<string> list) => new(list.Select(s => (JsonNode?)s).ToArray());

    internal static PresentationKind? ParseKind(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "song" => PresentationKind.Song, "message" => PresentationKind.Message, "announcement" => PresentationKind.Announcement,
        "scripture" => PresentationKind.Scripture, "other" => PresentationKind.Other, _ => null,
    };

    internal static string KindName(PresentationKind k) => k.ToString().ToLowerInvariant();

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string Text(JsonNode node) => node.ToJsonString(Indented);

    // MARK: What Claude reads

    public const string Instructions = """
        These tools run Jesus Nations Screens, a church presentation app open on this Windows PC. Act as its producer: church staff and volunteers talk to you instead of clicking through menus. You set up Sunday (songs, sermon slides, announcements and the service order) and, during a service, run the screens when asked.

        How the app works: the library holds presentations (songs, sermons, announcement loops, scripture), each made of groups (Verse 1, Chorus, Bridge, Point 1 ...) of slides. A playlist is a service order of headers, placeholders, presentations and media. The screens show two layers: media (a picture or video) under the slide's words. The same library opens in the Mac app, which has more (streaming, Blackmagic outputs, canvases); on this PC only the tools listed here work.

        Working well:
        - Start with get_show (or get_now during a service) to see what is there; use ids from it.
        - Lyric slides: two to four short lines each, no group headings in the words. Give each section once in groups and the sung order in arrangement (repeats allowed).
        - Changing a song: get_presentation first, then send update_presentation the groups with the same names or ids, so saved arrangements and everything set on the slides stay. Only send groups when the words change.
        - During a service, change a playlist with edit_playlist (one item at a time; what is on screen stays put), never by resending every item.
        - Never put real song lyrics you remember into a presentation; use words the operator gives you or a document they point to, and leave a placeholder otherwise.
        - Deleting asks the operator first. If the operator says no, leave it.
        - Say in a sentence or two what you did, in plain words a volunteer understands.
        """;

    private const string ItemSchema = """
        {"type":"object","properties":{
          "header":{"type":"string","description":"A section header such as Worship or Message"},
          "color":{"type":"string","description":"With header: its color, #RRGGBB"},
          "placeholder":{"type":"string","description":"A slot to fill later, such as Song Placeholder"},
          "presentation":{"type":"string","description":"Presentation id or exact name"},
          "media":{"type":"string","description":"A media bin item's name or path, or the full path of a picture or video on this PC (copied into the library)"}}}
        """;

    private const string GroupsSchema = """
        {"type":"array","items":{"type":"object","properties":{
          "name":{"type":"string","description":"Verse 1, Chorus, Bridge, Title, Scripture, Point 1 ..."},
          "id":{"type":"string","description":"Updating: the group's id from get_presentation, so a renamed group keeps its place in every arrangement"},
          "slides":{"type":"array","items":{"type":"object","properties":{
            "text":{"type":"string","description":"The words on the slide. Use \\n between lines."},
            "label":{"type":"string"},
            "notes":{"type":"string","description":"Notes for the stage display"},
            "auto_advance_seconds":{"type":"number"}},"required":["text"]}}},
          "required":["name","slides"]}}
        """;

    private const string KindSchema = """{"type":"string","enum":["song","message","announcement","scripture","other"]}""";

    private static readonly string DefinitionsJson = $$$"""
        [
        {"name":"get_show","description":"What is set up, short: the current playlist with its items, other playlists, counts, names of themes and screens, and what is live. section gives one part in full: presentations, playlists, screens, media, or all; query filters presentations and media by name. For what the operator has open, get_now is smaller.",
         "inputSchema":{"type":"object","properties":{
           "section":{"type":"string","enum":["summary","presentations","playlists","screens","media","activity","all"]},
           "query":{"type":"string","description":"With presentations or media: only names containing this"}},"required":[]}},
        {"name":"get_now","description":"What is on the screens now (slide, presentation, playlist item, media, next slide) and what the operator has open.",
         "inputSchema":{"type":"object","properties":{},"required":[]}},
        {"name":"get_presentation","description":"The full slides of one presentation: its groups as written (with ids, for update_presentation), its arrangements, and every slide in play order with group names, labels, notes and media. detail: true adds each slide's id.",
         "inputSchema":{"type":"object","properties":{"presentation":{"type":"string","description":"Id or name"},"detail":{"type":"boolean"}},"required":["presentation"]}},
        {"name":"search_library","description":"Find presentations whose name or slide text contains the query.",
         "inputSchema":{"type":"object","properties":{"query":{"type":"string"}},"required":["query"]}},
        {"name":"create_presentation","description":"Make a new song, sermon, announcement loop or scripture presentation. Keep lyric slides to two to four short lines. Returns its id.",
         "inputSchema":{"type":"object","properties":{
           "name":{"type":"string"},
           "kind":{{{KindSchema}}},
           "theme":{"type":"string","description":"Theme id or name; the default fits the kind"},
           "groups":{{{GroupsSchema}}},
           "arrangement":{"type":"array","items":{"type":"string"},"description":"Group names in the order they are sung, repeats allowed"},
           "loop":{"type":"boolean","description":"Loop back to the start (announcements)"},
           "ccli_song_number":{"type":"string"},"author":{"type":"string"}},"required":["name","kind","groups"]}},
        {"name":"update_presentation","description":"Change a presentation. Any field given replaces the old one. Groups are the song's sections as written, once each (get_presentation lists them); a group keeps its identity when its name or id is unchanged, so fixing words keeps every saved arrangement. A removed group leaves the arrangements; a new one is in none until an arrangement places it.",
         "inputSchema":{"type":"object","properties":{
           "presentation":{"type":"string"},"name":{"type":"string"},
           "kind":{{{KindSchema}}},
           "theme":{"type":"string"},
           "groups":{{{GroupsSchema}}},
           "arrangement":{"type":"array","items":{"type":"string"},"description":"Group names in the order they are sung, repeats allowed. Saved as the Assistant arrangement and chosen; other saved arrangements stay"},
           "clear_arrangements":{"type":"boolean","description":"Delete every saved arrangement so the groups play as written. Only when the operator asks for it"},
           "loop":{"type":"boolean"}},"required":["presentation"]}},
        {"name":"delete_presentation","description":"Move a presentation to the library's Trash folder. The operator is asked to confirm.",
         "inputSchema":{"type":"object","properties":{"presentation":{"type":"string"}},"required":["presentation"]}},
        {"name":"create_playlist","description":"Make a service order (playlist) from headers (with an optional color), placeholders, presentations and media.",
         "inputSchema":{"type":"object","properties":{
           "name":{"type":"string"},"date":{"type":"string","description":"YYYY-MM-DD"},
           "items":{"type":"array","items":{{{ItemSchema}}}}},"required":["name","items"]}},
        {"name":"edit_playlist","description":"Change one item of a playlist without resending the rest, safe during a service (what is on screen stays put). insert puts item at a position; move and remove take an item. Positions and items: a 1 based number as get_show lists items, \"live\" (the item on screen now), or an item's name. Example, a song added to sing next: {\"playlist\": \"Sunday\", \"insert\": {\"presentation\": \"Amazing Grace\"}, \"after\": \"live\"}.",
         "inputSchema":{"type":"object","properties":{
           "playlist":{"type":"string","description":"Id or name; default the playlist on screen or open"},
           "insert":{{{ItemSchema}}},
           "move":{"type":"string","description":"The item to move"},
           "remove":{"type":"string","description":"The item to take out"},
           "after":{"type":"string","description":"For insert or move: put it after this item (\"live\" for next)"},
           "before":{"type":"string","description":"For insert or move: put it before this item"},
           "label":{"type":"string","description":"For insert: a title shown in the playlist instead of the presentation's"}},"required":[]}},
        {"name":"update_playlist","description":"Replace a playlist's name or items. Items that stay keep their place on screen; for one change during a service use edit_playlist.",
         "inputSchema":{"type":"object","properties":{
           "playlist":{"type":"string","description":"Id or name"},"name":{"type":"string"},
           "items":{"type":"array","items":{{{ItemSchema}}}}},"required":["playlist"]}},
        {"name":"set_slide_media","description":"Put a picture or video on slides of a presentation (it plays on the media layer when the slide goes live). media is a media bin item, or the full path of a file on this PC, which is copied into the library. Empty media removes it.",
         "inputSchema":{"type":"object","properties":{
           "presentation":{"type":"string"},"media":{"type":"string"},
           "slides":{"type":"array","items":{"type":"integer"},"description":"1 based, play order; omit for every slide"}},"required":["presentation","media"]}},
        {"name":"live","description":"Control the screens right now. One command per call: next, previous, next item, previous item, clear all, clear slide, clear media, logo, outputs on|off|toggle, slide <n>, item <n> [slide <m>], playlist <name> item <n> [slide <m>], presentation <name> [<n>], group <name>, go to <group>, media <media bin item>, stage <message> (words for the stage screens only), hide stage, timer start|stop|reset|restart [<name>], timer add|subtract <minutes> [<name>], macro <name>, overlay <name> (puts it up or takes it down), clear overlays, message <name> [<words> | field=value; field=value], hide message, look <name>, pause media, resume media, music <music playlist>|next|stop, stop music, next track. Returns what is on the screens after it.",
         "inputSchema":{"type":"object","properties":{"command":{"type":"string"}},"required":["command"]}},
        {"name":"open","description":"Show a presentation or playlist on the operator's screen (does not change what is live).",
         "inputSchema":{"type":"object","properties":{"presentation":{"type":"string"},"playlist":{"type":"string"}},"required":[]}},
        {"name":"bible","description":"The King James Version is built in (public domain in most countries). lookup returns the verses for a reference (\"John 3:16\", \"Psalm 23\", \"1 Cor 13:4-7; Matthew 11:28-30\"). slides makes a scripture presentation (a slide per screenful, the reference on each), optionally added to the upcoming service or shown now. For other translations the church provides the text.",
         "inputSchema":{"type":"object","properties":{"action":{"type":"string","enum":["lookup","slides"]},"reference":{"type":"string"},"name":{"type":"string","description":"Presentation name; defaults to the reference"},"verse_numbers":{"type":"boolean"},"max_chars":{"type":"integer","description":"About how many characters a slide holds; 220 by default"},"add_to_service":{"type":"boolean"},"show":{"type":"boolean"}},"required":["action","reference"]}}
        ]
        """;
}
