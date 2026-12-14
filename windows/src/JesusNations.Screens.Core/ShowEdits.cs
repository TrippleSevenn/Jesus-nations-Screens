using System.Globalization;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// Making and changing the show's timers, macros, messages, overlays and looks. New ones carry every field the Mac
/// requires of them: the Mac drops a timer, macro, message or look it can't read whole.
public static class ShowEdits
{
    public const string Timers = "timers", Macros = "macros", Messages = "messages", Props = "props", Looks = "looks";

    private static JsonArray List(ShowConfig show, string key) =>
        show.Json[key] as JsonArray ?? (JsonArray)(show.Json[key] = new JsonArray());

    public static JsonObject? Find(ShowConfig show, string key, Guid id) =>
        List(show, key).OfType<JsonObject>().FirstOrDefault(o => o.Id("id") == id);

    public static JsonObject Add(ShowConfig show, string key, JsonObject item)
    {
        List(show, key).Add(item);
        return item;
    }

    public static bool Remove(ShowConfig show, string key, Guid id)
    {
        var list = List(show, key);
        var item = list.OfType<JsonObject>().FirstOrDefault(o => o.Id("id") == id);
        return item is not null && list.Remove(item);
    }

    /// Moves an item up (-1) or down (+1). Whether it moved.
    public static bool Move(ShowConfig show, string key, Guid id, int delta)
    {
        var list = List(show, key);
        var i = list.ToList().FindIndex(n => n is JsonObject o && o.Id("id") == id);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= list.Count) return false;
        var item = list[i]!;
        list.RemoveAt(i);
        list.Insert(j, item);
        return true;
    }

    /// The next free name: "Timer", then "Timer 2", "Timer 3".
    public static string FreeName(ShowConfig show, string key, string stem)
    {
        var used = List(show, key).OfType<JsonObject>().Select(o => o.Str("name", "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(stem)) return stem;
        for (var n = 2; ; n++) if (!used.Contains($"{stem} {n}")) return $"{stem} {n}";
    }

    public static JsonObject NewTimer(string name) => new()
    {
        ["id"] = Json.IdString(Guid.NewGuid()),
        ["name"] = name,
        ["kind"] = "countdown",
        ["duration"] = 300.0,
        ["target"] = Iso8601(DateTime.Today.AddHours(10).AddMinutes(30)),
        ["allowsOverrun"] = true,
        ["cues"] = new JsonArray(),
    };

    /// A local time of day as the Mac writes a date: ISO 8601 in UTC, to the second.
    public static string Iso8601(DateTime local) =>
        local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static JsonObject NewMacro(string name) => new()
    {
        ["id"] = Json.IdString(Guid.NewGuid()),
        ["name"] = name,
        ["color"] = new Rgba(202 / 255.0, 231 / 255.0, 249 / 255.0).ToJson(),
        ["actions"] = new JsonArray(),
        ["moment"] = false,
        ["stepsBy"] = "you",
    };

    public static JsonObject NewMessage(string name, string template) => new()
    {
        ["id"] = Json.IdString(Guid.NewGuid()),
        ["name"] = name,
        ["template"] = template,
        ["style"] = new JsonObject
        {
            ["font"] = "Figtree", ["weight"] = 700, ["italic"] = false, ["size"] = 56.0, ["color"] = Rgba.White.ToJson(),
            ["hAlign"] = "center", ["vAlign"] = "middle", ["lineSpacing"] = 8.0, ["uppercase"] = false, ["shadow"] = true,
            ["outline"] = 0.0, ["outlineColor"] = new Rgba(0, 0, 0).ToJson(), ["shrinkToFit"] = true, ["tracking"] = 0.0,
        },
        ["box"] = new Box(0, 960, 1920, 120).ToJson(),
        ["fill"] = new Rgba(0, 0, 0, 0.75).ToJson(),
    };

    /// An overlay of one line of words in the lower third.
    public static JsonObject NewProp(string name, string words)
    {
        var text = SlideElement.MakeText(words).Json;
        text["box"] = new Box(160, 820, 1600, 180).ToJson();
        return new JsonObject
        {
            ["id"] = Json.IdString(Guid.NewGuid()),
            ["name"] = name,
            ["elements"] = new JsonArray(text),
        };
    }

    /// A look where every screen shows everything, until changed.
    public static JsonObject NewLook(string name) => new()
    {
        ["id"] = Json.IdString(Guid.NewGuid()),
        ["name"] = name,
        ["screens"] = new JsonArray(),
    };

    /// Sets which layers a screen shows in a look, keeping the rest of what the look says about it. Swift writes the
    /// screens as a flat [id, look, id, look] array; an object keyed by id (older files) is turned into one.
    public static void SetLayers(JsonObject look, Guid screen, IEnumerable<Layer> layers)
    {
        var pairs = look["screens"] is JsonObject keyed
            ? keyed.Where(kv => Guid.TryParse(kv.Key, out _)).Select(kv => (Key: Guid.Parse(kv.Key), Value: kv.Value)).ToList()
            : Json.UuidDictionary(look["screens"]).ToList();
        var flat = new JsonArray();
        var found = false;
        foreach (var (k, v) in pairs)
        {
            var o = (v as JsonObject)?.DeepClone() as JsonObject ?? new JsonObject();
            if (k == screen) { Apply(o); found = true; }
            flat.Add(Json.IdString(k));
            flat.Add(o);
        }
        if (!found)
        {
            var o = new JsonObject();
            Apply(o);
            flat.Add(Json.IdString(screen));
            flat.Add(o);
        }
        look["screens"] = flat;

        void Apply(JsonObject o)
        {
            o["layers"] = new JsonArray(layers.Distinct().OrderBy(l => l).Select(l => (JsonNode?)LayerName(l)).ToArray());
            if (o["songsWordsOnly"] is null) o["songsWordsOnly"] = false;
        }
    }

    public static string LayerName(Layer l) => l switch
    {
        Layer.Media => "media", Layer.Slide => "slide", Layer.Announcements => "announcements", Layer.Props => "props", _ => "messages",
    };

    /// A step as the operator reads it, with the names of what it acts on.
    public static string Title(LiveAction a, Library lib)
    {
        var v = a.Values;
        var show = lib.Show;
        string Name<T>(IEnumerable<T> all, Func<T, Guid> id, Func<T, string> name, Guid? want, string none) =>
            all.FirstOrDefault(x => id(x) == want) is { } hit ? name(hit) : none;
        return a.Case switch
        {
            "next" => "Next slide",
            "previous" => "Previous slide",
            "nextItem" => "Next playlist item",
            "previousItem" => "Previous playlist item",
            "triggerSlide" => $"{lib.Presentation(v.Id("presentation"))?.Name ?? "Slide"}, slide {v.Num("index", 0) + 1}",
            "triggerPlaylistItem" => $"{lib.Playlist(v.Id("playlist"))?.Name ?? "Playlist"}: item {v.Num("item", 0) + 1}, slide {v.Num("slide", 0) + 1}",
            "triggerGroup" => $"Go to {v.Str("name", "")}",
            "clearAll" => "Clear all",
            "clear" => $"Clear {(a.Str0 == "props" ? "overlays" : a.Str0 ?? "slide")}",
            "clearToLogo" => "Clear to logo",
            "setLook" => "Look: " + Name(Core.Looks.All(show), l => l.Id, l => l.Name, a.Id0, "(missing)"),
            "setStageLayout" => "Stage: " + Name(StageLayouts.All(show), l => l.Id, l => l.Name, v.Id("layout"), "layout"),
            "macro" => "Macro: " + Name(Macro.All(show), m => m.Id, m => m.Name, a.Id0, "(missing)"),
            "toggleProp" => "Overlay: " + Name(Prop.All(show), p => p.Id, p => p.Name, a.Id0, "(missing)"),
            "showMessage" => "Message: " + Name(MessageDef.All(show), m => m.Id, m => m.Name, a.Id0, "(missing)"),
            "hideMessage" => "Hide message",
            "stageMessage" => $"Stage message: {a.Str0}",
            "hideStageMessage" => "Hide stage message",
            "startTimer" or "stopTimer" or "resetTimer" =>
                $"{a.Case[..^5].Replace("start", "Start").Replace("stop", "Stop").Replace("reset", "Reset")} timer: "
                + Name(Core.Timers.All(show), t => t.Id, t => t.Name, a.Id0, "(missing)"),
            "playMedia" => $"Play {MediaRef.From(v["_0"])?.Name ?? "media"}",
            "playAudioPlaylist" => "Music: " + Name(show.AudioPlaylists, p => p.Id, p => p.Name, a.Id0, "(missing)"),
            "nextTrack" => "Next track",
            "stopAudio" => "Stop music",
            "pauseMedia" => "Pause media",
            "resumeMedia" => "Resume media",
            "wait" => $"Wait {Json.Num(v["_0"]) ?? 0:0.##} s",
            "showMode" => "Show mode",
            "canvasMedia" or "spanCanvas" => "Canvas step (runs on the Mac)",
            "sendMIDI" => $"MIDI {v.Str("kind", "noteOn")} ch {v.Num("channel", 1)} {v.Num("number", 0)} {v.Num("value", 0)}"
                          + (v.Str("port", "") is { Length: > 0 } p ? $" to {p}" : ""),
            "sendTCP" => $"TCP {v.Str("host", "")}:{v.Num("port", 0)} {v.Str("text", "")}",
            "sendUDP" => $"UDP {v.Str("host", "")}:{v.Num("port", 0)} {v.Str("text", "")}",
            "sendOSC" => $"OSC {v.Str("host", "")}:{v.Num("port", 0)} {v.Str("address", "")}",
            "sendRossTalk" => $"RossTalk {v.Str("host", "")} {v.Str("command", "")}",
            "http" => $"{v.Str("method", "GET")} {v.Str("url", "")}",
            _ => a.Case,
        };
    }

    /// A step typed as the operator would say it: "wait 5", or any command the network and Claude take ("clear",
    /// "look Stream", "timer Countdown start", "stage Wrap up"). Null when it isn't understood.
    public static IReadOnlyList<LiveAction>? ParseSteps(string text, Library lib, Live live)
    {
        var t = text.Trim();
        var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 2 && words[0].Equals("wait", StringComparison.OrdinalIgnoreCase)
            && double.TryParse(words[1].TrimEnd('s'), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s >= 0)
            return new[] { LiveAction.Make("wait", s) };
        var parsed = CommandParser.Parse(t, lib, live);
        return parsed.Count > 0 ? parsed : null;
    }

    /// A step as stored: the Mac's {"case": {values}}.
    public static JsonObject Store(LiveAction a) => new() { [a.Case] = a.Values.DeepClone() };
}
