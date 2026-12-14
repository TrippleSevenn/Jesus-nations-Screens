using System.Windows;
using System.Windows.Media;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// Words that build on letter by letter, word by word or line by line, as the Mac app plays a text build: each
/// letter is drawn in its unit's pose (moved, scaled, faded, blurred or wiped on) from the live slide's clock, and
/// redrawn every frame while anything moves. Also draws a style's box behind each line, arriving with the line's
/// first unit, when asked for boxes instead of letters.
public sealed class BuildText : FrameworkElement
{
    private readonly string text;
    private readonly Typeface typeface;
    private readonly double size;
    private readonly double tracking;
    private readonly double lineHeight;
    private readonly double boxWidth;
    private readonly TextAlignment alignment;
    private readonly Brush brush;
    private readonly TextAnimation animation;
    private readonly BuildClock clock;
    private readonly LineBox? boxes;
    private readonly Dictionary<string, FormattedText> letters = new();
    private List<List<BuildUnits.Letter>> lines = new();
    private int units = 1;
    private bool resting;
    private int shownClicks = -1;
    private DateTime? shownEnd;

    /// `boxes` set draws only the box behind each line, in its colour; otherwise the letters in `brush`.
    public BuildText(string text, Typeface typeface, double size, double tracking, double lineHeight, double boxWidth,
        TextAlignment alignment, Brush brush, TextAnimation animation, BuildClock clock, LineBox? boxes = null)
    {
        this.text = text;
        this.typeface = typeface;
        this.size = size;
        this.tracking = tracking;
        this.lineHeight = lineHeight;
        this.boxWidth = boxWidth;
        this.alignment = alignment;
        this.brush = brush;
        this.animation = animation;
        this.clock = clock;
        this.boxes = boxes;
        Loaded += (_, _) => CompositionTarget.Rendering += Frame;
        Unloaded += (_, _) => CompositionTarget.Rendering -= Frame;
    }

    private FormattedText Letter(string s)
    {
        if (letters.TryGetValue(s, out var f)) return f;
        f = new FormattedText(s, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            typeface, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        letters[s] = f;
        return f;
    }

    private double Advance(string s) => Letter(s).WidthIncludingTrailingWhitespace;

    private double RunWidth(string s)
    {
        if (s.Length == 0) return 0;
        double w = 0;
        var n = 0;
        var e = System.Globalization.StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext()) { w += Advance((string)e.Current); n++; }
        return w + tracking * (n - 1);
    }

    private double LineWidth(List<BuildUnits.Letter> row) =>
        row.Count == 0 ? 0 : row.Sum(l => Advance(l.Text)) + tracking * (row.Count - 1);

    protected override Size MeasureOverride(Size available)
    {
        (lines, units) = BuildUnits.Assign(TextLayout.WrapTyped(text, boxWidth, RunWidth), animation);
        return new Size(boxWidth, lines.Count * lineHeight);
    }

    /// Redraws while the words move, or when a Next press or the slide leaving starts them moving again.
    private void Frame(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        var changed = clock.Clicks.Count != shownClicks || clock.End != shownEnd;
        if (!changed && resting) return;
        shownClicks = clock.Clicks.Count;
        shownEnd = clock.End;
        resting = clock.Rests(animation, text) is { } rest && now > rest;
        InvalidateVisual();
    }

    private BuildPose Pose(int unit, DateTime now)
    {
        var rank = animation.Start == BuildStart.OnClick ? unit : animation.Rank(unit, units);
        return animation.Pose(clock.Progress(animation, rank, now), rank, Math.Max(0, clock.Seconds(now)));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var now = DateTime.UtcNow;
        for (var i = 0; i < lines.Count; i++)
        {
            var row = lines[i];
            var w = LineWidth(row);
            var x = alignment switch { TextAlignment.Left => 0, TextAlignment.Right => boxWidth - w, _ => (boxWidth - w) / 2 };
            var top = i * lineHeight + (lineHeight - size * 1.18) / 2;

            if (boxes is { } lb)
            {
                if (row.Count == 0 || w < 1) continue;
                // The box arrives with its line's first unit; it moves only when whole lines do.
                var p = Pose(row.Min(l => l.Unit), now);
                if (p.Opacity <= 0.001) continue;
                var moves = animation.Unit is BuildUnit.Line or BuildUnit.All;
                var rect = new Rect(x - lb.Padding, i * lineHeight - lb.Padding / 2, w + lb.Padding * 2, lineHeight + lb.Padding);
                if (moves) rect.Offset(p.Dx * size, p.Dy * size);
                dc.PushOpacity(p.Opacity);
                dc.DrawRoundedRectangle(SlideRenderer.Brush(lb.Color), null, rect, lb.Radius, lb.Radius);
                dc.Pop();
                continue;
            }

            foreach (var l in row)
            {
                var f = Letter(l.Text);
                var advance = f.WidthIncludingTrailingWhitespace;
                var p = Pose(l.Unit, now);
                if (p.Opacity > 0.001 && p.Reveal > 0.001 && !string.IsNullOrWhiteSpace(l.Text)) DrawLetter(dc, f, x, top, advance, p);
                x += advance + tracking;
            }
        }
    }

    private void DrawLetter(DrawingContext dc, FormattedText f, double x, double top, double advance, BuildPose p)
    {
        var pushes = 0;
        if (p.Reveal < 0.999)
        {
            // Wipe on: the letter shows from its left edge.
            dc.PushClip(new RectangleGeometry(new Rect(x - size, top - size, size + advance * p.Reveal, size * 1.18 + size * 2)));
            pushes++;
        }
        dc.PushTransform(new TranslateTransform(p.Dx * size, p.Dy * size));
        pushes++;
        if (Math.Abs(p.Scale - 1) > 0.0001)
        {
            dc.PushTransform(new ScaleTransform(p.Scale, p.Scale, x + advance / 2, top + size * 0.59));
            pushes++;
        }
        var origin = new Point(x, top);
        if (p.Blur > 0.001)
        {
            // Out of focus: soft copies spread round the letter, which gather into it as it comes into focus.
            var r = p.Blur * size;
            dc.PushOpacity(p.Opacity * 0.35);
            for (var k = 0; k < 8; k++)
            {
                var a = k * Math.PI / 4;
                dc.DrawText(f, new Point(origin.X + Math.Cos(a) * r, origin.Y + Math.Sin(a) * r));
            }
            dc.Pop();
            dc.PushOpacity(p.Opacity * 0.5);
        }
        else dc.PushOpacity(p.Opacity);
        dc.DrawText(f, origin);
        dc.Pop();
        for (var k = 0; k < pushes; k++) dc.Pop();
    }
}
