using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

// Views over the library's JSON, with the same defaults the Mac app's decoders use for a missing key.
// Setting a property writes straight into the tree; everything a view does not cover stays as it was read.

/// The size every slide is laid out at, in points. Screens of other sizes scale it to fit.
public static class Canvas
{
    public const double Width = 1920;
    public const double Height = 1080;
}

public readonly record struct Rgba(double R, double G, double B, double A = 1)
{
    public static readonly Rgba White = new(1, 1, 1);
    public static readonly Rgba Black = new(0, 0, 0);
    public static readonly Rgba Clear = new(0, 0, 0, 0);

    public static Rgba? From(JsonNode? n) => n is JsonObject o
        ? new Rgba(o.Num("r", 0), o.Num("g", 0), o.Num("b", 0), o.Num("a", 1))
        : null;

    public JsonObject ToJson() => new() { ["r"] = R, ["g"] = G, ["b"] = B, ["a"] = A };

    /// "#RRGGBB" or "#RRGGBBAA".
    public static Rgba? FromHex(string? hex)
    {
        var s = (hex ?? "").Trim().TrimStart('#');
        if ((s.Length != 6 && s.Length != 8) || !ulong.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v)) return null;
        return s.Length == 6
            ? new Rgba(((v >> 16) & 0xff) / 255.0, ((v >> 8) & 0xff) / 255.0, (v & 0xff) / 255.0)
            : new Rgba(((v >> 24) & 0xff) / 255.0, ((v >> 16) & 0xff) / 255.0, ((v >> 8) & 0xff) / 255.0, (v & 0xff) / 255.0);
    }

    public string Hex => $"#{(int)Math.Round(R * 255):X2}{(int)Math.Round(G * 255):X2}{(int)Math.Round(B * 255):X2}";
}

/// A rectangle in canvas points.
public readonly record struct Box(double X, double Y, double W, double H)
{
    public static readonly Box Full = new(0, 0, Canvas.Width, Canvas.Height);
    public static readonly Box Safe = new(120, 90, 1680, 900);

    public static Box? From(JsonNode? n) => n is JsonObject o
        ? new Box(o.Num("x", 0), o.Num("y", 0), o.Num("w", Canvas.Width), o.Num("h", Canvas.Height))
        : null;

    public JsonObject ToJson() => new() { ["x"] = X, ["y"] = Y, ["w"] = W, ["h"] = H };
}

public enum HAlign { Leading, Center, Trailing }
public enum VAlign { Top, Middle, Bottom }

/// How words look. Read only: the Windows app draws styles the Mac app made.
public sealed class TextStyle
{
    public string Font { get; init; } = "Figtree";
    public int Weight { get; init; } = 700;
    public bool Italic { get; init; }
    public double Size { get; init; } = 88;
    public Rgba Color { get; init; } = Rgba.White;
    public HAlign HAlign { get; init; } = HAlign.Center;
    public VAlign VAlign { get; init; } = VAlign.Middle;
    public double LineSpacing { get; init; } = 8;
    public bool Uppercase { get; init; }
    public bool Shadow { get; init; } = true;
    public double Outline { get; init; }
    public Rgba OutlineColor { get; init; } = Rgba.Black;
    public bool ShrinkToFit { get; init; } = true;
    public double Tracking { get; init; }
    public string Capitalization { get; init; } = "asTyped";
    /// The shadow's look when Shadow is on; the classic soft one when the Mac app hasn't set one.
    public TextShadow ShadowStyle { get; init; } = new();
    public TextGlow? Glow { get; init; }
    public TextGradient? Gradient { get; init; }
    public LineBox? LineBox { get; init; }
    /// How the words build on when their slide goes live; null shows them at once.
    public TextAnimation? Animation { get; init; }

    /// The same style with another build.
    public TextStyle WithAnimation(TextAnimation? a) => new()
    {
        Font = Font, Weight = Weight, Italic = Italic, Size = Size, Color = Color, HAlign = HAlign,
        VAlign = VAlign, LineSpacing = LineSpacing, Uppercase = Uppercase, Shadow = Shadow, Outline = Outline,
        OutlineColor = OutlineColor, ShrinkToFit = ShrinkToFit, Tracking = Tracking, Capitalization = Capitalization,
        ShadowStyle = ShadowStyle, Glow = Glow, Gradient = Gradient, LineBox = LineBox, Animation = a,
    };

    public static TextStyle From(JsonNode? n)
    {
        if (n is not JsonObject o) return new TextStyle();
        return new TextStyle
        {
            Font = o.Str("font", "Figtree"),
            Weight = (int)o.Num("weight", 700),
            Italic = o.Bool("italic", false),
            Size = o.Num("size", 88),
            Color = Rgba.From(o["color"]) ?? Rgba.White,
            HAlign = o.Str("hAlign") switch { "leading" => HAlign.Leading, "trailing" => HAlign.Trailing, _ => HAlign.Center },
            VAlign = o.Str("vAlign") switch { "top" => VAlign.Top, "bottom" => VAlign.Bottom, _ => VAlign.Middle },
            LineSpacing = o.Num("lineSpacing", 8),
            Uppercase = o.Bool("uppercase", false),
            Shadow = o.Bool("shadow", true),
            Outline = o.Num("outline", 0),
            OutlineColor = Rgba.From(o["outlineColor"]) ?? Rgba.Black,
            ShrinkToFit = o.Bool("shrinkToFit", true),
            Tracking = o.Num("tracking", 0),
            Capitalization = o.Str("capitalization", "asTyped"),
            ShadowStyle = o["shadowStyle"] is JsonObject sh
                ? new TextShadow(Rgba.From(sh["color"]) ?? new TextShadow().Color, sh.Num("blur", 10), sh.Num("x", 0), sh.Num("y", 4))
                : new TextShadow(),
            Glow = o["glow"] is JsonObject g ? new TextGlow(Rgba.From(g["color"]) ?? new TextGlow().Color, g.Num("radius", 18)) : null,
            Gradient = o["gradient"] is JsonObject gr ? new TextGradient(Rgba.From(gr["color"]) ?? new TextGradient().Color, gr.Num("angle", 90)) : null,
            LineBox = o["lineBox"] is JsonObject lb ? new LineBox(Rgba.From(lb["color"]) ?? new LineBox().Color, lb.Num("padding", 18), lb.Num("radius", 8)) : null,
            Animation = TextAnimation.From(o["animation"]),
        };
    }

    /// The words with this style's capitals.
    public string Cased(string s)
    {
        if (Uppercase) return s.ToUpperInvariant();
        return Capitalization switch
        {
            "lower" => s.ToLowerInvariant(),
            "title" => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant()),
            "sentence" => string.Join("\n", s.Split('\n').Select(l => l.Length == 0 ? l : char.ToUpperInvariant(l[0]) + l[1..].ToLowerInvariant())),
            _ => s,
        };
    }
}

/// The Mac app's text effects, with its defaults for anything a library leaves out.
public sealed record TextShadow(Rgba Color, double Blur = 10, double X = 0, double Y = 4)
{
    public TextShadow() : this(new Rgba(0, 0, 0, 0.65)) { }
}

public sealed record TextGlow(Rgba Color, double Radius = 18)
{
    public TextGlow() : this(new Rgba(202 / 255.0, 231 / 255.0, 249 / 255.0, 0.9)) { }
}

/// The text colour fading to Color across the words; Angle 90 is top to bottom, 0 left to right.
public sealed record TextGradient(Rgba Color, double Angle = 90)
{
    public TextGradient() : this(new Rgba(202 / 255.0, 231 / 255.0, 249 / 255.0)) { }
}

/// A box behind each line of words, as captions and lower thirds have.
public sealed record LineBox(Rgba Color, double Padding = 18, double Radius = 8)
{
    public LineBox() : this(new Rgba(0, 0, 0, 0.7)) { }
}

public enum MediaKind { Image, Video, Audio, Color, Camera, Ndi, Window, Unknown }

/// A picture, video, sound or colour. `Path` is absolute, or "#RRGGBB" for a colour.
public sealed class MediaRef
{
    public JsonObject Json { get; }
    public MediaRef(JsonObject json) => Json = json;

    public static MediaRef? From(JsonNode? n) =>
        n is JsonObject o && o.Str("path") is not null && o.Str("kind") is not null ? new MediaRef(o) : null;

    public static MediaRef Make(string path, MediaKind kind, bool loop = true) => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["path"] = path.Replace('\\', '/'),     // forward slashes: Windows reads them, and the Mac can match them
        ["kind"] = kind.ToString().ToLowerInvariant(),
        ["loop"] = loop,
        ["muted"] = false,
    });

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Path => Json.Str("path", "");
    public MediaKind Kind => Json.Str("kind") switch
    {
        "image" => MediaKind.Image, "video" => MediaKind.Video, "audio" => MediaKind.Audio, "color" => MediaKind.Color,
        "camera" => MediaKind.Camera, "ndi" => MediaKind.Ndi, "window" => MediaKind.Window, _ => MediaKind.Unknown,
    };
    public bool Loop => Json.Bool("loop", true);
    public bool Muted => Json.Bool("muted", false);
    public string Name => Kind == MediaKind.Color ? Path
        : Kind == MediaKind.Camera ? Json.Str("name") ?? "Camera"     // the Mac keeps only the device id
        : Kind == MediaKind.Ndi ? NdiNames.Short(NdiNames.Source(this))
        : System.IO.Path.GetFileName(Path.Replace('\\', '/').Split('/').Last());

    public static MediaKind KindForFile(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".tif" or ".tiff" or ".heic" or ".webp" => MediaKind.Image,
        ".mp4" or ".m4v" or ".mov" or ".wmv" or ".avi" or ".mkv" or ".webm" => MediaKind.Video,
        ".mp3" or ".m4a" or ".wav" or ".aac" or ".wma" or ".flac" => MediaKind.Audio,
        _ => MediaKind.Unknown,
    };
}

public enum ElementKind { Text, Image, Shape, Media }

public sealed class SlideElement
{
    public JsonObject Json { get; }
    public SlideElement(JsonObject json) => Json = json;

    public static SlideElement MakeText(string text) => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["kind"] = "text",
        ["text"] = text,
        ["box"] = Box.Safe.ToJson(),
    });

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public ElementKind Kind => Json.Str("kind") switch
    {
        "image" => ElementKind.Image, "shape" => ElementKind.Shape, "media" => ElementKind.Media, _ => ElementKind.Text,
    };
    public string Text { get => Json.Str("text", ""); set => Json["text"] = value; }
    public Box Box => Box.From(Json["box"]) ?? Box.Safe;
    /// Its own style, or null to follow the theme.
    public TextStyle? OwnStyle => Json["style"] is JsonObject s ? TextStyle.From(s) : null;
    /// Its style as drawn: its own or the theme's, with its build: an element that names one (the theme's, none or
    /// its own) takes that; older libraries keep the build in the style itself.
    public TextStyle StyleWith(Theme theme)
    {
        var themeText = theme.Text;
        var s = OwnStyle ?? themeText;
        return TextAnimation.Choice(Json["build"]) switch
        {
            ("theme", _) => s.WithAnimation(themeText.Animation),
            ("off", _) => s.WithAnimation(null),
            ("own", var a) => s.WithAnimation(a),
            _ => s,
        };
    }
    public string? ImagePath => Json.Str("imagePath");
    public Rgba? Fill => Rgba.From(Json["fill"]);
    public double CornerRadius => Json.Num("cornerRadius", 0);
    public MediaRef? Media => MediaRef.From(Json["media"]);
    public string Shape => Json.Str("shape", "rectangle");
    public Rgba? Stroke => Rgba.From(Json["stroke"]);
    public double StrokeWidth => Json.Num("strokeWidth", 0);
    public double Rotation => Json.Num("rotation", 0);
    public double Opacity => Json.Num("opacity", 1);
}

public sealed class Slide
{
    public JsonObject Json { get; }
    public Slide(JsonObject json) => Json = json;

    public static Slide MakeText(string text, string label = "") => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["label"] = label,
        ["elements"] = new JsonArray(SlideElement.MakeText(text).Json),
        ["notes"] = "",
        ["actions"] = new JsonArray(),
        ["enabled"] = true,
    });

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Label { get => Json.Str("label", ""); set => Json["label"] = value; }
    public IReadOnlyList<SlideElement> Elements => Json.Arr("elements").Objects().Select(o => new SlideElement(o)).ToList();
    public string Notes { get => Json.Str("notes", ""); set => Json["notes"] = value; }
    public MediaRef? Media => MediaRef.From(Json["media"]);
    /// Played with the slide on the music player, on its own (a walk-in track, a sound cue).
    public MediaRef? Audio => MediaRef.From(Json["audio"]);
    public bool Enabled => Json.Bool("enabled", true);
    /// The slide's words alone, in one box styled by the theme, with no background: how a look's theme (a stream's
    /// lower third) shows a slide, as on the Mac.
    public Slide Flattened()
    {
        var words = string.Join("\n", Elements.Where(e => e.Kind == ElementKind.Text && e.Text.Trim().Length > 0).Select(e => e.Text));
        var s = MakeText(words);
        if (words.Length == 0) s.Json["elements"] = new JsonArray();
        return s;
    }
    /// What runs when the slide goes live (start a timer, a stage message, a macro ...).
    public IReadOnlyList<LiveAction> Actions => LiveAction.List(Json["actions"]);
    public double? AutoAdvance => Json.Num("autoAdvance");
    /// How the slide's words come in; null is the presentation's.
    public Transition? Transition => Core.Transition.From(Json["transition"]);
    /// How the media this slide fires comes in; null is the presentation's.
    public Transition? MediaTransition => Core.Transition.From(Json["mediaTransition"]);
    public Rgba? Background => Rgba.From(Json["background"]);
    public string? Chords => Json.Str("chords");

    /// Every text element's words, as a stage display or remote shows them.
    public string PlainText => string.Join("\n", Elements.Where(e => e.Kind == ElementKind.Text).Select(e => e.Text));

    /// Puts new words in: into the first text element, made when there is none.
    public void SetText(string text)
    {
        var first = Json.Arr("elements").Objects().FirstOrDefault(o => o.Str("kind", "text") == "text");
        if (first is null) Json.ArrMake("elements").Add(SlideElement.MakeText(text).Json);
        else first["text"] = text;
    }
}

public sealed class SlideGroup
{
    public JsonObject Json { get; }
    public SlideGroup(JsonObject json) => Json = json;

    public static SlideGroup Make(string name) => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["name"] = name,
        ["color"] = DefaultColor(name).ToJson(),
        ["slides"] = new JsonArray(),
    });

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name { get => Json.Str("name", "Group"); set => Json["name"] = value; }
    public Rgba Color => Rgba.From(Json["color"]) ?? DefaultColor(Name);
    public IReadOnlyList<Slide> Slides => Json.Arr("slides").Objects().Select(o => new Slide(o)).ToList();
    public void Add(Slide s) => Json.ArrMake("slides").Add(s.Json);

    /// Group colours by the start of the group's name, muted so the slides read first. The same table as the Mac app.
    public static Rgba DefaultColor(string name)
    {
        var n = name.ToLowerInvariant();
        (string, string)[] table =
        [
            ("verse", "#7D93AB"), ("chorus", "#B68E8C"), ("pre", "#BBA67F"), ("bridge", "#9D90B3"), ("tag", "#88A59B"),
            ("intro", "#7E868F"), ("outro", "#7E868F"), ("ending", "#7E868F"), ("interlude", "#8CA7B5"),
            ("instrumental", "#8CA7B5"), ("vamp", "#AA8FA2"), ("title", "#A9C6D8"), ("scripture", "#91A98C"), ("point", "#B7AA84"),
        ];
        foreach (var (k, hex) in table) if (n.StartsWith(k, StringComparison.Ordinal)) return Rgba.FromHex(hex)!.Value;
        return Rgba.FromHex("#8B939C")!.Value;
    }
}

public enum PresentationKind { Song, Message, Announcement, Scripture, Other }

/// One slide in play order, with where it came from.
public sealed record PlaySlide(int Index, SlideGroup Group, Slide Slide);

public sealed class Presentation
{
    public JsonObject Json { get; }
    public Presentation(JsonObject json) => Json = json;

    public static Presentation Make(string name, PresentationKind kind = PresentationKind.Song) => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["name"] = name,
        ["kind"] = kind.ToString().ToLowerInvariant(),
        ["groups"] = new JsonArray(),
        ["arrangements"] = new JsonArray(),
        ["ccli"] = new JsonObject { ["songNumber"] = "", ["author"] = "", ["publisher"] = "", ["copyrightYear"] = "" },
        ["loops"] = kind == PresentationKind.Announcement,
        ["modified"] = Core.Json.DateString(DateTimeOffset.UtcNow),
        ["timeline"] = new JsonArray(),
        ["timelineFromMap"] = false,
        ["otherTimings"] = new JsonObject(),
    });

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name { get => Json.Str("name", "Untitled"); set => Json["name"] = value; }
    public PresentationKind Kind => Json.Str("kind") switch
    {
        "message" => PresentationKind.Message, "announcement" => PresentationKind.Announcement,
        "scripture" => PresentationKind.Scripture, "other" => PresentationKind.Other, _ => PresentationKind.Song,
    };
    public IReadOnlyList<SlideGroup> Groups => Json.Arr("groups").Objects().Select(o => new SlideGroup(o)).ToList();
    public void Add(SlideGroup g) => Json.ArrMake("groups").Add(g.Json);
    public Guid? ArrangementId { get => Json.Id("arrangementID"); }
    public Guid? ThemeId => Json.Id("themeID");
    public bool Loops => Json.Bool("loops", false);
    /// How this presentation's slides and the media they fire come in; null is the show's.
    public Transition? SlideTransition => Transition.From(Json["slideTransition"]);
    public Transition? MediaTransition => Transition.From(Json["mediaTransition"]);
    public string? Key => Json.Str("key");

    public IReadOnlyList<(Guid Id, string Name, IReadOnlyList<Guid> GroupIds)> Arrangements =>
        Json.Arr("arrangements").Objects().Select(o => (o.Id("id") ?? Guid.Empty, o.Str("name", ""),
            (IReadOnlyList<Guid>)(o.Arr("groupIDs")?.Select(n => Guid.TryParse(n?.GetValue<string>(), out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty).ToList() ?? new List<Guid>()))).ToList();

    public void Touch() => Json["modified"] = Core.Json.DateString(DateTimeOffset.UtcNow);

    /// Slides in play order: the chosen arrangement, or groups as written.
    public IReadOnlyList<PlaySlide> Ordered(Guid? arrangement = null)
    {
        var groups = Groups;
        var aid = arrangement ?? ArrangementId;
        IEnumerable<SlideGroup> order = groups;
        if (aid is { } a && Arrangements.FirstOrDefault(x => x.Id == a) is { Id: var found } arr && found != Guid.Empty)
            order = arr.GroupIds.Select(id => groups.FirstOrDefault(g => g.Id == id)).Where(g => g is not null)!;
        var list = new List<PlaySlide>();
        foreach (var g in order)
            foreach (var s in g.Slides)
                list.Add(new PlaySlide(list.Count, g, s));
        return list;
    }
}

public sealed class Theme
{
    public JsonObject Json { get; }
    public Theme(JsonObject json) => Json = json;

    public static Theme Make(string name) => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["name"] = name,
        ["text"] = new JsonObject { ["font"] = "Figtree", ["weight"] = 700, ["size"] = 88, ["color"] = Rgba.White.ToJson() },
        ["textBox"] = Box.Safe.ToJson(),
        ["background"] = Rgba.Black.ToJson(),
    });

    public static readonly Theme Fallback = new(new JsonObject { ["name"] = "Default" });

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name => Json.Str("name", "Theme");
    public TextStyle Text => overridesBuild ? TextStyle.From(Json["text"]).WithAnimation(buildOverride) : TextStyle.From(Json["text"]);
    // A presentation's own build for every slide, in place of the theme's (none, or its own).
    private bool overridesBuild;
    private TextAnimation? buildOverride;

    /// This theme as a presentation sees it: its build (`{"off":{}}`, `{"own":{"_0":...}}`) replaces the theme's.
    public Theme ForPresentation(Presentation p) => TextAnimation.Choice(p.Json["build"]) switch
    {
        ("off", _) => new Theme(Json) { overridesBuild = true },
        ("own", var a) => new Theme(Json) { overridesBuild = true, buildOverride = a },
        _ => this,
    };
    public Box TextBox => Box.From(Json["textBox"]) ?? Box.Safe;
    public Rgba Background => Rgba.From(Json["background"]) ?? Rgba.Black;
    public MediaRef? Media => MediaRef.From(Json["media"]);
}

public enum PlaylistItemKind { Presentation, Header, Media, Placeholder, Unknown }

public sealed class PlaylistItem
{
    public JsonObject Json { get; }
    public PlaylistItem(JsonObject json) => Json = json;

    public static PlaylistItem ForPresentation(Guid id) => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["kind"] = Core.Json.SwiftCase("presentation", Core.Json.IdString(id)),
    });

    public static PlaylistItem ForMedia(MediaRef m) => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["kind"] = Core.Json.SwiftCase("media", m.Json.DeepClone()),
    });

    public Guid Id => Json.Id("id") ?? Guid.Empty;

    public PlaylistItemKind Kind => Core.Json.SwiftCase(Json["kind"])?.Case switch
    {
        "presentation" => PlaylistItemKind.Presentation, "header" => PlaylistItemKind.Header,
        "media" => PlaylistItemKind.Media, "placeholder" => PlaylistItemKind.Placeholder, _ => PlaylistItemKind.Unknown,
    };

    private JsonNode? Value => Core.Json.SwiftCase(Json["kind"])?.Values["_0"];
    public Guid? PresentationId => Kind == PlaylistItemKind.Presentation && Guid.TryParse(Value?.GetValue<string>(), out var g) ? g : null;
    public string? Text => Kind is PlaylistItemKind.Header or PlaylistItemKind.Placeholder ? Value?.GetValue<string>() : null;
    public MediaRef? Media => Kind == PlaylistItemKind.Media ? MediaRef.From(Value) : null;
    public Guid? ArrangementId => Json.Id("arrangementID");
    public string? Label => Json.Str("label");
    public Rgba? Color => Rgba.From(Json["color"]);
}

public sealed class Playlist
{
    public JsonObject Json { get; }
    public Playlist(JsonObject json) => Json = json;

    public static Playlist Make(string name) => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["name"] = name,
        ["items"] = new JsonArray(),
    });

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name { get => Json.Str("name", "Playlist"); set => Json["name"] = value; }
    public IReadOnlyList<PlaylistItem> Items => Json.Arr("items").Objects().Select(o => new PlaylistItem(o)).ToList();
    public void Add(PlaylistItem i) => Json.ArrMake("items").Add(i.Json);
    public void RemoveAt(int index) { var a = Json.Arr("items"); if (a is not null && index >= 0 && index < a.Count) a.RemoveAt(index); }
    public void Move(int from, int to)
    {
        var a = Json.Arr("items");
        if (a is null || from < 0 || from >= a.Count || to < 0 || to >= a.Count || from == to) return;
        var n = a[from];
        a.RemoveAt(from);
        a.Insert(to, n);
    }
}

public enum ScreenRole { Audience, Stage }

/// Where a screen's picture goes, as the Mac app stores it. On Windows the display is chosen per PC
/// (LocalSettings), because a Mac's display names mean nothing here; the rest are read to describe it.
public sealed class ScreenConfig
{
    public JsonObject Json { get; }
    public ScreenConfig(JsonObject json) => Json = json;

    public static ScreenConfig Make(string name, ScreenRole role) => new(new JsonObject
    {
        ["id"] = Core.Json.IdString(Guid.NewGuid()),
        ["name"] = name,
        ["role"] = role == ScreenRole.Stage ? "stage" : "audience",
        ["output"] = Core.Json.SwiftCase("none"),
        ["width"] = 1920,
        ["height"] = 1080,
        ["enabled"] = true,
    });

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name { get => Json.Str("name", "Screen"); set => Json["name"] = value; }
    public ScreenRole Role => Json.Str("role") == "stage" ? ScreenRole.Stage : ScreenRole.Audience;
    public bool Enabled => Json.Bool("enabled", true);
    public int Width => (int)Json.Num("width", 1920);
    public int Height => (int)Json.Num("height", 1080);
    /// A stage screen's layout (show.json "stageLayouts"); null uses the first.
    public Guid? StageLayoutId => Json.Id("stageLayoutID");
    /// This screen's own words transition, which wins over the show's, presentation's and slide's; null follows them.
    public Transition? SlideTransition => Transition.From(Json["slideTransition"]);
    /// This screen's own media transition; null follows the show, presentation and slide.
    public Transition? MediaTransition => Transition.From(Json["mediaTransition"]);

    /// The Mac's output for it, in words: "Display DELL U2720Q", "NDI Stage", "None".
    public string MacOutput
    {
        get
        {
            var c = Core.Json.SwiftCase(Json["output"]);
            return c?.Case switch
            {
                "display" => "Display " + c.Value.Values.Str("_0", ""),
                "window" => "Window",
                "ndi" => "NDI " + c.Value.Values.Str("name", ""),
                "decklink" or "decklinkFillKey" or "decklinkGroup" => "DeckLink",
                _ => "None",
            };
        }
    }
}

/// Everything but the presentations: show.json.
public sealed class ShowConfig
{
    public JsonObject Json { get; }
    public ShowConfig(JsonObject json) => Json = json;

    public IReadOnlyList<Theme> Themes => Json.Arr("themes").Objects().Select(o => new Theme(o)).ToList();
    public IReadOnlyList<Playlist> Playlists => Json.Arr("playlists").Objects().Select(o => new Playlist(o)).ToList();
    public IReadOnlyList<ScreenConfig> Screens => Json.Arr("screens").Objects().Select(o => new ScreenConfig(o)).ToList();
    /// How other apps and computers may control the screens (made when first changed).
    public ControlSettings Control => new(Json["control"] as JsonObject ?? (JsonObject)(Json["control"] = new JsonObject()));
    public IReadOnlyList<AudioPlaylist> AudioPlaylists => Json.Arr("audioPlaylists").Objects().Select(o => new AudioPlaylist(o)).ToList();
    public AudioPlaylist? AudioPlaylist(Guid? id) => AudioPlaylists.FirstOrDefault(p => p.Id == id);
    public IReadOnlyList<MediaRef> MediaBin => Json.Arr("media").Objects().Select(MediaRef.From).OfType<MediaRef>().ToList();
    public MediaRef? Logo => MediaRef.From(Json["logo"]);

    public void AddPlaylist(Playlist p) => Json.ArrMake("playlists").Add(p.Json);
    public void AddScreen(ScreenConfig s) => Json.ArrMake("screens").Add(s.Json);
    public void AddMedia(MediaRef m) => Json.ArrMake("media").Add(m.Json);
    public void AddTheme(Theme t) => Json.ArrMake("themes").Add(t.Json);

    public void RemovePlaylist(Guid id)
    {
        var a = Json.Arr("playlists");
        var hit = a.Objects().FirstOrDefault(o => o.Id("id") == id);
        if (hit is not null) a!.Remove(hit);
    }

    /// The theme each presentation type is drawn with unless it picks its own.
    public Guid? TypeThemeId(PresentationKind kind) =>
        Json["typeThemes"] is JsonObject m && Guid.TryParse(m.Str(kind.ToString().ToLowerInvariant()), out var g) ? g : null;

    /// How the slide layer (the words) and the media layer change, unless a presentation or slide sets its own.
    public Transition SlideTransition => Transition.From(Json["slideTransition"]) ?? new Transition(TransitionKind.Dissolve, Json.Num("transition", 0.4));
    public Transition MediaTransition => Transition.From(Json["mediaTransition"]) ?? new Transition(TransitionKind.Dissolve, Math.Max(Json.Num("transition", 0.4), 0.6));
    /// Clearing media always fades it out: a dissolve, as long as the media transition, at least half a second.
    public Transition ClearFade
    {
        get
        {
            var t = MediaTransition;
            return new Transition(TransitionKind.Dissolve, Math.Max(0.5, t.Kind == TransitionKind.Cut ? 0.6 : t.Seconds));
        }
    }
}

/// Music played as a set, one track after another, with a crossfade between them.
public sealed class AudioPlaylist
{
    public JsonObject Json { get; }
    public AudioPlaylist(JsonObject json) => Json = json;

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name => Json.Str("name", "Music");
    public IReadOnlyList<MediaRef> Tracks => Json.Arr("tracks").Objects().Select(MediaRef.From).OfType<MediaRef>().ToList();
    public bool Shuffle => Json.Bool("shuffle", false);
    public bool Loop => Json.Bool("loop", true);
    public double Crossfade => Json.Num("crossfade", 3);
}
