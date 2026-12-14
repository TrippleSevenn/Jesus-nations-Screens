using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

public enum TransitionKind { Cut, Dissolve, Dip, Push, Cover, Wipe, Zoom }

/// The way the new picture travels: Left comes in from the right and moves left.
public enum TransitionDirection { Left, Right, Up, Down }

/// How a layer changes from one thing to the next, stored as the Mac stores it:
/// `{"direction" : "left", "duration" : 0.5, "kind" : "push"}`. A missing or unknown field takes the Mac's default.
public sealed record Transition(TransitionKind Kind = TransitionKind.Dissolve, double Duration = 0.5, TransitionDirection Direction = TransitionDirection.Left)
{
    public static readonly Transition Cut = new(TransitionKind.Cut, 0);

    /// Seconds it takes; a cut takes none.
    public double Seconds => Kind == TransitionKind.Cut ? 0 : Math.Max(0, Duration);

    public bool HasDirection => Kind is TransitionKind.Push or TransitionKind.Cover or TransitionKind.Wipe;

    /// The unit vector the new picture moves along, y down.
    public (double X, double Y) Vector => Direction switch
    {
        TransitionDirection.Right => (1, 0),
        TransitionDirection.Up => (0, -1),
        TransitionDirection.Down => (0, 1),
        _ => (-1, 0),
    };

    public static Transition? From(JsonNode? n)
    {
        if (n is not JsonObject o) return null;
        var kind = Enum.TryParse<TransitionKind>(o.Str("kind") ?? "", ignoreCase: true, out var k) ? k : TransitionKind.Dissolve;
        var dir = Enum.TryParse<TransitionDirection>(o.Str("direction") ?? "", ignoreCase: true, out var d) ? d : TransitionDirection.Left;
        return new Transition(kind, o.Num("duration", 0.5), dir);
    }

    /// "Dissolve 0.5 s", "Push left 0.8 s", "Cut".
    public string Summary
    {
        get
        {
            if (Kind == TransitionKind.Cut || Seconds < 0.01) return "Cut";
            var secs = Duration % 1 == 0 ? $"{Duration:0} s" : $"{Duration:0.0} s";
            var name = Kind switch { TransitionKind.Dip => "Dip to black", TransitionKind.Cover => "Slide over", _ => Kind.ToString() };
            return HasDirection ? $"{name} {Direction.ToString().ToLowerInvariant()} {secs}" : $"{name} {secs}";
        }
    }

    /// Eased progress, so moves start and land gently.
    public static double Ease(double t)
    {
        var x = Math.Clamp(t, 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// What one picture looks like part way through a change, as the Mac draws it: how opaque, how far moved (in units
    /// of the screen's size), how large, and which part shows (in units of the screen, null for all of it). `enter` is
    /// how far this picture has come in with its own transition; `exit` how far the next one has come in over it, with
    /// `next`'s transition, or null when nothing has replaced it. Opaque layers (media) keep the old picture whole
    /// underneath while the new one comes in, so there is no dip; see-through layers (words) fade the old one out.
    public static TransitionLook LookAt(Transition own, double enter, Transition? next, double? exit, bool nextIsEmpty, bool opaque)
    {
        double opacity = 1, dx = 0, dy = 0, scale = 1;
        Rect01? reveal = null;
        var p = own.Seconds < 0.01 ? 1 : Ease(enter);
        if (p < 1)
        {
            switch (own.Kind)
            {
                case TransitionKind.Dissolve: opacity = p; break;
                case TransitionKind.Dip: opacity = Math.Max(0, 2 * p - 1); break;
                case TransitionKind.Push or TransitionKind.Cover:
                    var v = own.Vector;
                    dx = -v.X * (1 - p); dy = -v.Y * (1 - p);
                    break;
                case TransitionKind.Wipe: reveal = WipeRect(own.Direction, p, entering: true); break;
                case TransitionKind.Zoom: opacity = p; scale = 1.12 - 0.12 * p; break;
            }
        }
        if (next is not null && exit is { } e)
        {
            var q = next.Seconds < 0.01 ? 1 : Ease(e);
            var keep = opaque && !nextIsEmpty;
            switch (next.Kind)
            {
                case TransitionKind.Cut: opacity = 0; break;
                case TransitionKind.Dissolve or TransitionKind.Zoom or TransitionKind.Cover: if (!keep) opacity *= 1 - q; break;
                case TransitionKind.Dip: opacity *= Math.Max(0, 1 - 2 * q); break;
                case TransitionKind.Push:
                    var v = next.Vector;
                    dx += v.X * q; dy += v.Y * q;
                    break;
                case TransitionKind.Wipe:
                    if (!keep || q >= 1)
                    {
                        var r = WipeRect(next.Direction, q, entering: false);
                        reveal = reveal is { } had ? had.Intersect(r) : r;
                    }
                    break;
            }
            if (q >= 1) opacity = 0;
        }
        return new TransitionLook(opacity, dx, dy, scale, reveal);
    }

    /// The part of the screen a wipe has uncovered (entering) or not yet reached (leaving), in units of the screen.
    public static Rect01 WipeRect(TransitionDirection d, double p, bool entering)
    {
        var a = entering ? p : 1 - p;
        return (d, entering) switch
        {
            (TransitionDirection.Left, true) or (TransitionDirection.Right, false) => new Rect01(1 - a, 0, a, 1),
            (TransitionDirection.Right, true) or (TransitionDirection.Left, false) => new Rect01(0, 0, a, 1),
            (TransitionDirection.Up, true) or (TransitionDirection.Down, false) => new Rect01(0, 1 - a, 1, a),
            _ => new Rect01(0, 0, 1, a),
        };
    }
}

/// A rectangle in units of the screen (0...1).
public readonly record struct Rect01(double X, double Y, double Width, double Height)
{
    public Rect01 Intersect(Rect01 o)
    {
        var x = Math.Max(X, o.X);
        var y = Math.Max(Y, o.Y);
        var r = Math.Min(X + Width, o.X + o.Width);
        var b = Math.Min(Y + Height, o.Y + o.Height);
        return new Rect01(x, y, Math.Max(0, r - x), Math.Max(0, b - y));
    }
}

/// One picture part way through a change.
public readonly record struct TransitionLook(double Opacity, double OffsetX, double OffsetY, double Scale, Rect01? Reveal)
{
    public bool Visible => Opacity > 0.001 && (Reveal is not { } r || (r.Width > 0.0005 && r.Height > 0.0005));
}
