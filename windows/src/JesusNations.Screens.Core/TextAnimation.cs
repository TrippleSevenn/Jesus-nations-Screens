using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

public enum BuildStart { WithSlide, OnClick }
public enum BuildUnit { Character, Word, Line, All }
public enum BuildEffect { Fade, Rise, Drop, SlideLeft, SlideRight, Zoom, Pop, Blur, Typewriter, MaskReveal, ZoomBlur }
public enum BuildOrder { Forward, Reverse, Center, Random }
public enum BuildMotion { None, Float, Wave, Pulse, Shimmer, Drift, Shrink, Up, Down }

/// Where a unit of words is drawn while it builds: offsets and blur in font sizes, a scale, an opacity, and how much
/// of it shows from its left edge (Wipe on).
public readonly record struct BuildPose(double Dx = 0, double Dy = 0, double Scale = 1, double Opacity = 1, double Blur = 0, double Reveal = 1)
{
    public static readonly BuildPose Rest = new(0, 0, 1, 1, 0, 1);
}

/// How words build onto the screen when their slide goes live, and how they keep moving after: the same model and
/// the same timing as the Mac app, so a library looks the same on both. Fields the Mac app leaves out take its
/// defaults.
public sealed record TextAnimation
{
    public BuildStart Start { get; init; } = BuildStart.WithSlide;
    public bool BuildOut { get; init; }
    public BuildUnit Unit { get; init; } = BuildUnit.Word;
    public BuildEffect Effect { get; init; } = BuildEffect.Rise;
    public BuildOrder Order { get; init; } = BuildOrder.Forward;
    public double Duration { get; init; } = 0.6;
    public double Stagger { get; init; } = 0.06;
    public double Delay { get; init; }
    public BuildMotion Motion { get; init; } = BuildMotion.None;
    public double MotionStrength { get; init; } = 1;
    public double MotionSpeed { get; init; } = 1;

    private static T Pick<T>(JsonObject o, string key, T fallback) where T : struct, Enum =>
        o.Str(key) is { } s && Enum.TryParse<T>(s, ignoreCase: true, out var v) ? v : fallback;

    public static TextAnimation? From(JsonNode? n)
    {
        if (n is not JsonObject o) return null;
        var d = new TextAnimation();
        return new TextAnimation
        {
            Start = Pick(o, "start", d.Start),
            BuildOut = o.Bool("buildOut", d.BuildOut),
            Unit = Pick(o, "unit", d.Unit),
            Effect = Pick(o, "effect", d.Effect),
            Order = Pick(o, "order", d.Order),
            Duration = o.Num("duration", d.Duration),
            Stagger = o.Num("stagger", d.Stagger),
            Delay = o.Num("delay", d.Delay),
            Motion = Pick(o, "motion", d.Motion),
            MotionStrength = o.Num("motionStrength", d.MotionStrength),
            MotionSpeed = o.Num("motionSpeed", d.MotionSpeed),
        };
    }

    /// An element's build as the Mac stores it (`{"theme":{}}`, `{"off":{}}` or `{"own":{"_0":{...}}}`): null when
    /// there is none (older libraries keep the build in the style), else the kind and, for its own, the build.
    public static (string Kind, TextAnimation? Own)? Choice(JsonNode? n)
    {
        if (n is not JsonObject o) return null;
        if (o.ContainsKey("theme")) return ("theme", null);
        if (o.ContainsKey("off")) return ("off", null);
        if (o["own"] is JsonObject own) return ("own", From(own["_0"]));
        return null;
    }

    // MARK: Timing

    /// The order a unit arrives in, 0 first, out of `count`.
    public int Rank(int index, int count)
    {
        if (count <= 1) return 0;
        switch (Order)
        {
            case BuildOrder.Reverse: return count - 1 - index;
            case BuildOrder.Center:
                // Distance from the middle: the middle arrives first, both ends last.
                var mid = (count - 1) / 2.0;
                return (int)Math.Ceiling(Math.Abs(index - mid));
            case BuildOrder.Random: return Shuffled(count)[index];
            default: return index;
        }
    }

    /// A fixed shuffle for each count, so every screen, on either computer, agrees on "random".
    public static int[] Shuffled(int count)
    {
        var ranks = Enumerable.Range(0, count).ToArray();
        unchecked
        {
            var seed = 0x9E3779B97F4A7C15UL * (ulong)(count + 1);
            for (var i = count - 1; i > 0; i--)
            {
                seed = seed * 6364136223846793005UL + 1442695040888963407UL;
                var j = (int)((seed >> 33) % (ulong)(i + 1));
                (ranks[i], ranks[j]) = (ranks[j], ranks[i]);
            }
        }
        return ranks;
    }

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// How many Next presses an On Each Next build takes for `text`: one per letter, word, paragraph, or one.
    public int Steps(string text) => Unit switch
    {
        BuildUnit.Character => new System.Globalization.StringInfo(text).LengthInTextElements,
        BuildUnit.Word => Words(text).Length,
        BuildUnit.Line => text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length,
        _ => 1,
    };

    /// A count of units good enough to know when the build ends (lines wrap, so a few spare).
    public int EstimatedUnits(string text) => Unit switch
    {
        BuildUnit.Character => text.Length,
        BuildUnit.Word => Words(text).Length,
        BuildUnit.Line => text.Split('\n').Length + 3,
        _ => 1,
    };

    /// How far the unit at `rank` has arrived, 0 to 1, `t` seconds after the slide went live.
    public double Progress(int rank, double t)
    {
        var start = Delay + rank * Math.Max(0, Stagger);
        if (Effect == BuildEffect.Typewriter) return t >= start ? 1 : 0;
        return Math.Clamp((t - start) / Math.Max(0.01, Duration), 0, 1);
    }

    /// How far the unit at `rank` has arrived on an On Each Next build: each step starts at its own click.
    public double Progress(int rank, double t, IReadOnlyList<double> clicks)
    {
        if (rank >= clicks.Count) return 0;
        if (Effect == BuildEffect.Typewriter) return t >= clicks[rank] ? 1 : 0;
        return Math.Clamp((t - clicks[rank]) / Math.Max(0.01, Duration), 0, 1);
    }

    /// How far the unit at `rank` has gone on its way out, `t` seconds after the slide left (build out).
    public double OutProgress(int rank, double t)
    {
        var start = rank * Math.Max(0, Stagger) * 0.5;
        return Math.Clamp((t - start) / Math.Max(0.01, Duration * 0.7), 0, 1);
    }

    public double OutLength(int units) => Math.Max(0, units - 1) * Math.Max(0, Stagger) * 0.5 + Math.Max(0.01, Duration * 0.7);

    /// Seconds until every unit has arrived.
    public double BuildLength(int units) =>
        Delay + Math.Max(0, units - 1) * Math.Max(0, Stagger) + (Effect == BuildEffect.Typewriter ? 0 : Math.Max(0.01, Duration));

    /// Still moving at `t`: building, or a continued motion.
    public bool IsMoving(int units, double t) => Motion != BuildMotion.None || t < BuildLength(units);

    public static double EaseOut(double p) => 1 - Math.Pow(1 - Math.Clamp(p, 0, 1), 3);
    public static double EaseOutBack(double p)
    {
        double x = Math.Clamp(p, 0, 1), c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(x - 1, 3) + c1 * Math.Pow(x - 1, 2);
    }

    /// The pose of a unit that has arrived `p` of the way (0 to 1), plus the continued motion, eased in as the unit
    /// arrives so nothing jumps.
    public BuildPose Pose(double p, int rank, double t)
    {
        double dx = 0, dy = 0, scale = 1, opacity = 1, blur = 0, reveal = 1;
        var e = EaseOut(p);
        switch (Effect)
        {
            case BuildEffect.Fade: opacity = e; break;
            case BuildEffect.Rise: opacity = e; dy = (1 - e) * 0.55; break;
            case BuildEffect.Drop: opacity = e; dy = -(1 - e) * 0.55; break;
            case BuildEffect.SlideLeft: opacity = e; dx = (1 - e) * 1.2; break;
            case BuildEffect.SlideRight: opacity = e; dx = -(1 - e) * 1.2; break;
            case BuildEffect.Zoom: opacity = e; scale = 0.35 + 0.65 * e; break;
            case BuildEffect.Pop: opacity = Math.Min(1, p * 3); scale = EaseOutBack(p); break;
            case BuildEffect.Blur: opacity = e; blur = (1 - e) * 0.25; break;
            case BuildEffect.Typewriter: opacity = p > 0 ? 1 : 0; break;
            case BuildEffect.MaskReveal: reveal = e; break;
            case BuildEffect.ZoomBlur: opacity = e; scale = 1.6 - 0.6 * e; blur = (1 - e) * 0.18; break;
        }
        var k = MotionStrength * e;
        var w = 2 * Math.PI * MotionSpeed;
        switch (Motion)
        {
            case BuildMotion.Float: dy += Math.Sin(t * w * 0.25) * 0.06 * k; break;
            case BuildMotion.Wave: dy += Math.Sin(t * w * 0.5 - rank * 0.45) * 0.08 * k; break;
            case BuildMotion.Pulse: scale *= 1 + Math.Sin(t * w * 0.35) * 0.035 * k; break;
            case BuildMotion.Shimmer: opacity *= 1 - (0.5 + 0.5 * Math.Sin(t * w * 0.6 - rank * 0.35)) * 0.4 * Math.Min(1, k); break;
            case BuildMotion.Drift or BuildMotion.Shrink or BuildMotion.Up or BuildMotion.Down:
                // A slow push over twenty seconds (at speed 1).
                var along = Math.Min(1, Math.Max(0, t) / (20 / Math.Max(0.1, MotionSpeed))) * k;
                switch (Motion)
                {
                    case BuildMotion.Drift: scale *= 1 + along * 0.06; break;
                    case BuildMotion.Shrink: scale *= 1 - along * 0.05; break;
                    case BuildMotion.Up: dy -= along * 0.25; break;
                    default: dy += along * 0.25; break;
                }
                break;
        }
        return new BuildPose(dx, dy, scale, opacity, blur, reveal);
    }
}

/// Where a live slide's builds are: when it went live, each Next press on it since (On Each Next builds), and when it
/// left (build out). Every screen draws from the same clock, so they agree.
public sealed class BuildClock
{
    public DateTime Start { get; } 
    public List<DateTime> Clicks { get; } = new();
    public DateTime? End { get; set; }
    public BuildClock(DateTime start) => Start = start;

    /// The progress of the unit at `rank` at `now`, taking clicks and build out into account.
    public double Progress(TextAnimation a, int rank, DateTime now)
    {
        var t = (now - Start).TotalSeconds;
        var p = a.Start == BuildStart.OnClick
            ? a.Progress(rank, t, Clicks.Select(c => (c - Start).TotalSeconds).ToList())
            : a.Progress(rank, t);
        if (End is { } end && a.BuildOut) p = Math.Min(p, 1 - a.OutProgress(rank, (now - end).TotalSeconds));
        return p;
    }

    public double Seconds(DateTime now) => (now - Start).TotalSeconds;

    /// When the words stop moving, so drawing can rest; null keeps drawing (a continued motion).
    public DateTime? Rests(TextAnimation a, string text)
    {
        if (a.Motion != BuildMotion.None) return null;
        var units = a.EstimatedUnits(text);
        if (End is { } end) return end.AddSeconds(a.OutLength(units) + 0.1);
        if (a.Start == BuildStart.OnClick) return (Clicks.Count > 0 ? Clicks[^1] : Start).AddSeconds(a.Duration + 0.1);
        return Start.AddSeconds(a.BuildLength(units) + 0.1);
    }
}

/// Words laid out in lines, each letter numbered with the unit it builds with: its letter, word, line (or typed
/// paragraph, for On Each Next lines, so each Next brings one typed line however it wraps) or the whole block.
public static class BuildUnits
{
    public readonly record struct Letter(string Text, int Unit);

    public static (List<List<Letter>> Lines, int Count) Assign(IReadOnlyList<(string Text, int Paragraph)> lines, TextAnimation? a)
    {
        var unit = a?.Unit ?? BuildUnit.All;
        var byPara = a is { Start: BuildStart.OnClick, Unit: BuildUnit.Line };
        var outLines = new List<List<Letter>>();
        int letter = 0, word = -1, max = 0;
        // Typed lines with words in them, numbered from 0, as the Mac counts On Each Next steps.
        var paraNumber = new Dictionary<int, int>();
        foreach (var (text, para) in lines)
            if (!string.IsNullOrWhiteSpace(text) && !paraNumber.ContainsKey(para)) paraNumber[para] = paraNumber.Count;
        for (var li = 0; li < lines.Count; li++)
        {
            var (text, para) = lines[li];
            var row = new List<Letter>();
            var inWord = false;
            var e = System.Globalization.StringInfo.GetTextElementEnumerator(text);
            while (e.MoveNext())
            {
                var s = (string)e.Current;
                var space = string.IsNullOrWhiteSpace(s);
                if (!space && !inWord) word++;
                inWord = !space;
                var u = unit switch
                {
                    BuildUnit.Character => letter,
                    BuildUnit.Word => Math.Max(0, word),
                    BuildUnit.Line => byPara ? paraNumber.GetValueOrDefault(para) : li,
                    _ => 0,
                };
                row.Add(new Letter(s, u));
                max = Math.Max(max, u);
                letter++;
            }
            outLines.Add(row);
        }
        return (outLines, max + 1);
    }
}
