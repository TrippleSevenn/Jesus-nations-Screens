using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

// Actions as the Mac app stores them on slides, macros and timer cues: a Swift enum, {"case": {values}}, with unnamed
// values as "_0", "_1". The Windows app runs the ones it can (see Live.Perform); the rest (music, canvases, MIDI and
// network sends, Show mode) are kept in the library and skipped here.

public sealed record LiveAction(string Case, JsonObject Values)
{
    public static LiveAction? From(JsonNode? n) => Json.SwiftCase(n) is { } c ? new LiveAction(c.Case, c.Values) : null;

    public static IReadOnlyList<LiveAction> List(JsonNode? n) =>
        n is JsonArray a ? a.Select(From).OfType<LiveAction>().ToList() : Array.Empty<LiveAction>();

    public Guid? Id0 => Values.Id("_0");
    public string? Str0 => Values.Str("_0");

    public static LiveAction Make(string name, params JsonNode?[] unlabelled)
    {
        var o = Json.SwiftCase(name, unlabelled);
        return new LiveAction(name, (JsonObject)o[name]!);
    }
}

public sealed class Macro
{
    public JsonObject Json { get; }
    public Macro(JsonObject json) => Json = json;

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name => Json.Str("name", "Macro");
    public Rgba Color => Rgba.From(Json["color"]) ?? new Rgba(202 / 255.0, 231 / 255.0, 249 / 255.0);
    public IReadOnlyList<LiveAction> Actions => LiveAction.List(Json["actions"]);
    /// A moment of the service (Worship, Sermon): its button stays lit until another moment runs.
    public bool Moment => Json.Bool("moment", false);

    public static IReadOnlyList<Macro> All(ShowConfig show) => show.Json.Arr("macros").Objects().Select(o => new Macro(o)).ToList();

    public static Macro? Find(ShowConfig show, string name)
    {
        var all = All(show);
        name = name.Trim();
        if (Guid.TryParse(name, out var id)) return all.FirstOrDefault(m => m.Id == id);
        return all.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(m => m.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
    }
}

/// A point a running timer passes, with the actions it runs then: seconds left for a countdown, counted for an elapsed timer.
public sealed record TimerCue(double At, IReadOnlyList<LiveAction> Actions)
{
    public static IReadOnlyList<TimerCue> All(TimerDef def) =>
        def.Json.Arr("cues").Objects().Select(o => new TimerCue(o.Num("at", 0), LiveAction.List(o["actions"]))).ToList();
}
