using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

// Stage layouts as the Mac app stores them in show.json ("stageLayouts"), read with the same defaults its decoder
// uses for a missing key. Read only: layouts are designed on the Mac.

public enum StageItemKind
{
    CurrentSlide, NextSlide, CurrentText, NextText, Notes, Clock, Timer,
    StageMessage, GroupName, NextGroup, PlaylistItem, VideoCountdown, Playback, Screen,
}

public sealed class StageItem
{
    public JsonObject Json { get; }
    public StageItem(JsonObject json) => Json = json;

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    /// An unknown kind reads as a clock, as on the Mac.
    public StageItemKind Kind => Enum.TryParse<StageItemKind>(Json.Str("kind"), ignoreCase: true, out var k) ? k : StageItemKind.Clock;
    public Box Box => Box.From(Json["box"]) ?? new Box(100, 100, 600, 140);
    public double Size => Json.Num("size", 60);
    public Rgba Color => Rgba.From(Json["color"]) ?? Rgba.White;
    public Guid? TimerId => Json.Id("timerID");
    public bool ShowChords => Json.Bool("showChords", true);
    /// Nashville numbers in place of chord letters.
    public bool Numbers => Json.Bool("numbers", false);
    /// The chords' own colour; null is the usual light blue.
    public Rgba? ChordColor => Rgba.From(Json["chordColor"]);
    /// Chord size against the words.
    public double ChordScale => Json.Num("chordScale", 0.7);
    public string? Font => Json.Str("font");
    public int? Weight => Json.Num("weight") is { } w ? (int)w : null;
    public HAlign? HAlign => Json.Str("hAlign") switch { "leading" => Core.HAlign.Leading, "center" => Core.HAlign.Center, "trailing" => Core.HAlign.Trailing, _ => null };
    public VAlign? VAlign => Json.Str("vAlign") switch { "top" => Core.VAlign.Top, "middle" => Core.VAlign.Middle, "bottom" => Core.VAlign.Bottom, _ => null };
    public bool Uppercase => Json.Bool("uppercase", false);
    public Rgba? Fill => Rgba.From(Json["fill"]);
    public double? CornerRadius => Json.Num("cornerRadius");
    public Rgba? BorderColor => Rgba.From(Json["borderColor"]);
    public double? BorderWidth => Json.Num("borderWidth");
    public double Padding => Json.Num("padding", 8);
    public string? Prefix => Json.Str("prefix");
    public bool ShowKey => Json.Bool("showKey", true);
    public string ClockFormat => Json.Str("clockFormat") ?? "h:mm:ss";
    /// The timer's name above it; grey when not set.
    public Rgba LabelColor => Rgba.From(Json["labelColor"]) ?? new Rgba(0.557, 0.557, 0.576);
    public bool ShowLabel => Json.Bool("showLabel", true);
    /// A timer past zero; red when not set.
    public Rgba OverrunColor => Rgba.From(Json["overrunColor"]) ?? new Rgba(1, 0.23, 0.19);

    /// Clocks, timers and messages sit centred; everything else reads from the top left, unless the item says.
    public bool CentredKind => Kind is StageItemKind.Clock or StageItemKind.Timer or StageItemKind.StageMessage
        or StageItemKind.VideoCountdown or StageItemKind.Screen;
    public HAlign ShownHAlign => HAlign ?? (CentredKind ? Core.HAlign.Center : Core.HAlign.Leading);
    public VAlign ShownVAlign => VAlign ?? (CentredKind ? Core.VAlign.Middle : Core.VAlign.Top);
    public string FontFamily => Font ?? "Figtree";
    public int ShownWeight => Weight ?? 700;

    /// The words a text item shows now; null for the kinds that draw a picture or that this app doesn't run
    /// (timers, stage messages, video countdown, playback sync, another screen's output).
    public string? Text(Live live, DateTime now)
    {
        var cur = live.Slide is not null && live.Index >= 0 && live.Index < live.Order.Count ? live.Order[live.Index] : null;
        var next = live.Next;
        string? s = Kind switch
        {
            StageItemKind.CurrentText => cur?.Slide.PlainText ?? live.Slide?.PlainText ?? "",
            StageItemKind.NextText => next?.Slide.PlainText ?? "",
            StageItemKind.Notes => cur?.Slide.Notes ?? live.Slide?.Notes ?? "",
            StageItemKind.Clock => Clock(ClockFormat, now),
            StageItemKind.GroupName => (Prefix ?? "") + (cur?.Group.Name ?? "") + GroupKey(live, cur),
            StageItemKind.NextGroup => next is not null && next.Group.Id != cur?.Group.Id ? (Prefix ?? "Next: ") + next.Group.Name : "",
            StageItemKind.PlaylistItem => (Prefix ?? "") + (live.Slide is not null ? live.Presentation?.Name ?? "" : ""),
            StageItemKind.StageMessage => live.StageMessage ?? "",
            // A timer's readout is never cased; its name is drawn above it in capitals.
            StageItemKind.Timer => Timers.Format(live.TimerValue(TimerId, now)),
            // Time left in the video playing on the media layer; nothing when none plays.
            StageItemKind.VideoCountdown => live.VideoRemaining is { } left ? Timers.Format(left) : null,
            _ => null,
        };
        return s is not null && Uppercase && Kind != StageItemKind.Timer ? s.ToUpper(CultureInfo.CurrentCulture) : s;
    }

    /// The current or next slide's chord chart, moved to the key the band plays in (or as numbers), when the item shows
    /// chords and the slide has a chart; null otherwise, and the item shows the words alone.
    public string? ChordChart(Live live)
    {
        if (!ShowChords || Kind is not (StageItemKind.CurrentText or StageItemKind.NextText)) return null;
        var cur = live.Slide is not null && live.Index >= 0 && live.Index < live.Order.Count ? live.Order[live.Index] : null;
        var slide = Kind == StageItemKind.CurrentText ? cur?.Slide ?? live.Slide : live.Next?.Slide;
        if (slide?.Chords is not { } chords || chords.Trim().Length == 0) return null;
        var shown = Chords.ForStage(live.Presentation, chords, Numbers);
        return Uppercase ? shown.ToUpper(CultureInfo.CurrentCulture) : shown;
    }

    /// The song's key rides with the section when the slide has a chord chart.
    private string GroupKey(Live live, PlaySlide? cur)
    {
        if (!ShowKey || cur?.Slide.Chords is null || live.Presentation is not { } p) return "";
        var key = Chords.PlayKey(p);
        return key is null ? "" : "  ·  Key " + key;
    }

    /// The time in a Mac date pattern ("h:mm:ss", "HH:mm", "h:mm a"), turned into the .NET one.
    public static string Clock(string pattern, DateTime now)
    {
        try { return now.ToString(DotNetDatePattern(pattern), CultureInfo.CurrentCulture); }
        catch (FormatException) { return now.ToString("h:mm:ss", CultureInfo.CurrentCulture); }
    }

    /// Unicode date pattern letters to .NET custom format letters. Quoted text stays as it is; letters .NET reads
    /// differently are mapped (a → tt, E → ddd, EEEE → dddd, S → f); anything else unknown is quoted so it shows as typed.
    public static string DotNetDatePattern(string pattern)
    {
        var sb = new StringBuilder();
        var i = 0;
        while (i < pattern.Length)
        {
            var c = pattern[i];
            if (c == '\'')
            {
                var end = pattern.IndexOf('\'', i + 1);
                if (end < 0) end = pattern.Length;
                var lit = pattern.Substring(i + 1, Math.Max(0, end - i - 1));
                sb.Append(lit.Length == 0 ? "\\'" : "'" + lit + "'");
                i = end + 1;
                continue;
            }
            if (!char.IsAsciiLetter(c))
            {
                sb.Append(c is '%' or '\\' or '"' ? "\\" + c : c.ToString());
                i++;
                continue;
            }
            var run = 1;
            while (i + run < pattern.Length && pattern[i + run] == c) run++;
            sb.Append(c switch
            {
                'h' or 'H' or 'm' or 's' or 'd' => new string(c, Math.Min(run, 2)),
                'M' => new string('M', Math.Min(run, 4)),
                'y' => run == 2 ? "yy" : "yyyy",
                'a' => "tt",
                'E' or 'e' or 'c' => run >= 4 ? "dddd" : "ddd",
                'S' => new string('f', Math.Min(run, 7)),
                'k' => "HH",
                'K' => "hh",
                _ => "'" + new string(c, run) + "'",
            });
            i += run;
        }
        // A single letter alone means a standard format in .NET; "%" makes it a custom one.
        return sb.Length == 1 && char.IsAsciiLetter(sb[0]) ? "%" + sb : sb.ToString();
    }
}

public sealed class StageLayout
{
    public JsonObject Json { get; }
    public StageLayout(JsonObject json) => Json = json;

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name => Json.Str("name", "Stage");
    public Rgba Background => Rgba.From(Json["background"]) ?? Rgba.Black;
    public IReadOnlyList<StageItem> Items => Json.Arr("items").Objects().Select(o => new StageItem(o)).ToList();

    /// The Mac app's built-in "Band" layout, for a library that has none yet. Not saved.
    public static StageLayout Band()
    {
        var refresh = new Rgba(202 / 255.0, 231 / 255.0, 249 / 255.0);
        var grey = new Rgba(230 / 255.0, 231 / 255.0, 232 / 255.0);
        JsonObject Item(string kind, Box box, double size, Rgba color) => new()
        {
            ["id"] = Core.Json.IdString(Guid.NewGuid()), ["kind"] = kind, ["box"] = box.ToJson(), ["size"] = size, ["color"] = color.ToJson(),
        };
        return new StageLayout(new JsonObject
        {
            ["id"] = Core.Json.IdString(Guid.NewGuid()),
            ["name"] = "Band",
            ["background"] = Rgba.Black.ToJson(),
            ["items"] = new JsonArray(
                Item("currentText", new Box(40, 40, 1180, 640), 72, Rgba.White),
                Item("nextText", new Box(40, 700, 1180, 340), 48, refresh),
                Item("groupName", new Box(1260, 40, 620, 100), 54, refresh),
                Item("nextGroup", new Box(1260, 150, 620, 80), 38, grey),
                Item("clock", new Box(1260, 260, 620, 140), 96, Rgba.White),
                Item("timer", new Box(1260, 420, 620, 140), 96, refresh),
                Item("stageMessage", new Box(1260, 600, 620, 440), 54, refresh)),
        });
    }
}

public static class StageLayouts
{
    /// The built-in layout, made once so a stage screen showing it isn't rebuilt on every change.
    public static readonly StageLayout BuiltIn = StageLayout.Band();

    public static IReadOnlyList<StageLayout> All(ShowConfig show) =>
        show.Json.Arr("stageLayouts").Objects().Select(o => new StageLayout(o)).ToList();

    /// The layout a stage screen shows, chosen as the Mac app does: one an action put up, then the current look's pick
    /// for the screen, then the screen's own, then the library's first layout, then the built-in one.
    public static StageLayout For(ShowConfig show, ScreenConfig screen, Live? live = null)
    {
        var layouts = All(show);
        Guid? id = live is not null && live.StageLayoutOverrides.TryGetValue(screen.Id, out var o) ? o : null;
        id ??= Looks.For(show, screen.Id).StageLayoutId ?? screen.StageLayoutId;
        return layouts.FirstOrDefault(l => id is not null && l.Id == id) ?? layouts.FirstOrDefault() ?? BuiltIn;
    }
}
