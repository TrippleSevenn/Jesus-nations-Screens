using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

// Looks as the Mac app stores them in show.json ("looks", "lookID"): for each screen, which layers it shows, a theme
// that overrides the presentation's, and the stage layout. A screen a look doesn't mention shows everything.

public enum Layer { Media, Slide, Announcements, Props, Messages }

public sealed class ScreenLook
{
    public JsonObject Json { get; }
    public ScreenLook(JsonObject json) => Json = json;
    public static readonly ScreenLook Everything = new(new JsonObject());

    /// The layers this screen shows; all of them when the look doesn't say.
    public IReadOnlySet<Layer> Layers => Json.Arr("layers") is { } a
        ? a.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) && Enum.TryParse<Layer>(s, true, out var l) ? (Layer?)l : null)
            .OfType<Layer>().ToHashSet()
        : Enum.GetValues<Layer>().ToHashSet();
    public bool Shows(Layer l) => Layers.Contains(l);
    public Guid? ThemeId => Json.Id("themeID");
    public Guid? StageLayoutId => Json.Id("stageLayoutID");
    /// While a song is live, the media layer is left out (a key shows the lyrics alone).
    public bool SongsWordsOnly => Json.Bool("songsWordsOnly", false);
}

public sealed class Look
{
    public JsonObject Json { get; }
    public Look(JsonObject json) => Json = json;

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name => Json.Str("name", "Look");

    /// Swift writes a dictionary keyed by UUID as a flat key, value array; an object keyed by the id is read too.
    public ScreenLook For(Guid screen)
    {
        switch (Json["screens"])
        {
            case JsonArray:
                foreach (var (k, v) in Core.Json.UuidDictionary(Json["screens"]))
                    if (k == screen && v is JsonObject o) return new ScreenLook(o);
                break;
            case JsonObject obj:
                foreach (var (k, v) in obj)
                    if (Guid.TryParse(k, out var g) && g == screen && v is JsonObject o) return new ScreenLook(o);
                break;
        }
        return ScreenLook.Everything;
    }
}

public static class Looks
{
    public static IReadOnlyList<Look> All(ShowConfig show) => show.Json.Arr("looks").Objects().Select(o => new Look(o)).ToList();

    /// The look in use: the library's pick, else its first; null in a library with none (every screen shows everything).
    public static Look? Current(ShowConfig show)
    {
        var all = All(show);
        var id = show.Json.Id("lookID");
        return all.FirstOrDefault(l => id is not null && l.Id == id) ?? all.FirstOrDefault();
    }

    public static ScreenLook For(ShowConfig show, Guid screen) => Current(show)?.For(screen) ?? ScreenLook.Everything;

    public static Look? Find(ShowConfig show, string name) => Prop.FindByName(All(show), name, l => l.Id, l => l.Name);
}
