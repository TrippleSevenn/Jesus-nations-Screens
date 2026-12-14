using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// Draws slides the way the Mac app lays them out: everything on a 1920 x 1080 canvas in points, scaled to fit
/// the screen. Live outputs play video; thumbnails show a still marker instead, so a long service doesn't decode
/// a video per thumbnail.
public sealed class SlideRenderer
{
    private readonly Library lib;
    public SlideRenderer(Library library) => lib = library;

    /// The video playing on the media layer, for the stage's video countdown.
    public MediaElement? MediaLayerVideo { get => layerVideo?.TryGetTarget(out var v) == true ? v : null; set => layerVideo = value is null ? null : new(value); }
    private WeakReference<MediaElement>? layerVideo;

    /// Seconds left in the media layer's video; null when none is playing or its length isn't known yet.
    public double? VideoRemaining()
    {
        if (MediaLayerVideo is not { IsLoaded: true } v || !v.NaturalDuration.HasTimeSpan) return null;
        return Math.Max(0, (v.NaturalDuration.TimeSpan - v.Position).TotalSeconds);
    }

    /// Fills live words ({time}, {date}, {timer:Name}) in text; null leaves them as typed.
    public Func<string, string>? FillTokens { get; set; }

    /// The slide's canvas, unscaled (1920 x 1080). `drawThemeBackground` is false when media is on the media layer:
    /// a theme's background never covers the media a slide fires. `build` is the live slide's clock: words with a
    /// build play it from there; without one (thumbnails, previews) they show finished.
    public FrameworkElement SlideCanvas(Slide slide, Theme theme, bool drawThemeBackground, bool live, bool showsSlideMedia = false, BuildClock? build = null)
    {
        var canvas = new System.Windows.Controls.Canvas { Width = Core.Canvas.Width, Height = Core.Canvas.Height, ClipToBounds = true };
        if (showsSlideMedia && slide.Media is { Kind: not MediaKind.Audio } m)
        {
            Add(canvas, Media(m, live: false, muted: true), Box.Full);
        }
        else if (drawThemeBackground)
        {
            if (theme.Background.A > 0) Add(canvas, new Rectangle { Fill = Brush(theme.Background) }, Box.Full);
            if (theme.Media is { } tm) Add(canvas, Media(tm, live, muted: true), Box.Full);
        }
        if (slide.Background is { } bg) Add(canvas, new Rectangle { Fill = Brush(bg) }, Box.Full);
        foreach (var e in slide.Elements) Add(canvas, Element(e, theme, live, build), e.Box, e.Rotation, e.Opacity);
        return canvas;
    }

    /// An overlay's elements on a clear canvas, styled by the library's first theme where they don't set their own.
    public FrameworkElement PropCanvas(Prop prop, Theme theme, bool live)
    {
        var canvas = new System.Windows.Controls.Canvas { Width = Core.Canvas.Width, Height = Core.Canvas.Height, ClipToBounds = true };
        foreach (var e in prop.Elements) Add(canvas, Element(e, theme, live), e.Box, e.Rotation, e.Opacity);
        return canvas;
    }

    /// A message: its words in its box, style and fill, on a clear canvas.
    public FrameworkElement MessageCanvas(MessageDef def, string text)
    {
        var canvas = new System.Windows.Controls.Canvas { Width = Core.Canvas.Width, Height = Core.Canvas.Height, ClipToBounds = true };
        var e = new SlideElement(new System.Text.Json.Nodes.JsonObject
        {
            ["kind"] = "text", ["text"] = text, ["box"] = def.Box.ToJson(),
            ["style"] = def.Json["style"]?.DeepClone() ?? new System.Text.Json.Nodes.JsonObject(),
            ["fill"] = def.Fill.ToJson(),
        });
        Add(canvas, Element(e, lib.DefaultTheme, live: true), e.Box);
        return canvas;
    }

    /// A canvas-sized thing scaled to fill its space, letterboxed in black.
    public static FrameworkElement Fit(FrameworkElement content, Brush? background = null) =>
        new Border { Background = background ?? Brushes.Black, Child = new Viewbox { Stretch = Stretch.Uniform, Child = content } };

    // MARK: Elements

    private FrameworkElement Element(SlideElement e, Theme theme, bool live, BuildClock? build = null)
    {
        switch (e.Kind)
        {
            case ElementKind.Text:
                var style = e.StyleWith(theme);
                // Live words ({time}, {timer:Countdown}) are redrawn as they change.
                if (FillTokens is { } fill && TextTokens.Ticks(e.Text))
                    return new TickingText(text => TextBox(e, style, text, build), e.Text, fill);
                return TextBox(e, style, build: build);
            case ElementKind.Shape:
                return Shape(e);
            case ElementKind.Image:
                return e.ImagePath is { } p && Image(p, live) is { } img
                    ? new System.Windows.Controls.Image { Source = img, Stretch = Stretch.Uniform }
                    : new Border();
            case ElementKind.Media:
                return e.Media is { } m ? Media(m, live, muted: m.Muted || !live, fill: false) : new Border();
        }
        return new Border();
    }

    /// Words in their box, drawn as the Mac app draws them: a box behind each line, then the outline (copies of the
    /// words offset all round, in the outline colour), then the words in their colour or gradient; the shadow and
    /// glow fall from the words and their outline together.
    private static FrameworkElement TextBox(SlideElement e, TextStyle style, string? text = null, BuildClock? build = null)
    {
        var box = e.Box;
        var words = style.Cased(text ?? e.Text);
        var animation = build is null ? null : style.Animation;
        var alignment = style.HAlign switch { HAlign.Leading => TextAlignment.Left, HAlign.Trailing => TextAlignment.Right, _ => TextAlignment.Center };
        var typeface = new Typeface(new FontFamily($"{style.Font}, Segoe UI"), style.Italic ? FontStyles.Italic : FontStyles.Normal,
            FontWeight.FromOpenTypeWeight(Math.Clamp(style.Weight, 1, 999)), FontStretches.Normal);
        var lineHeight = Math.Max(1, style.Size * 1.18 + style.LineSpacing);

        FrameworkElement Words(Brush brush)
        {
            if (animation is not null && build is not null)
                return new BuildText(words, typeface, Math.Max(1, style.Size), style.Tracking, lineHeight, Math.Max(1, box.W), alignment, brush, animation, build);
            if (style.Tracking != 0)
                return new TrackedText(words, typeface, Math.Max(1, style.Size), style.Tracking, lineHeight, Math.Max(1, box.W), alignment, brush);
            var t = new TextBlock
            {
                Text = words,
                Width = Math.Max(1, box.W),
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily($"{style.Font}, Segoe UI"),
                FontWeight = FontWeight.FromOpenTypeWeight(Math.Clamp(style.Weight, 1, 999)),
                FontStyle = style.Italic ? FontStyles.Italic : FontStyles.Normal,
                FontSize = Math.Max(1, style.Size),
                Foreground = brush,
                TextAlignment = alignment,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                LineHeight = Math.Max(1, style.Size * 1.18 + style.LineSpacing),
            };
            return t;
        }

        var glyphs = new Grid();
        if (style.Outline > 0)
        {
            var outline = Brush(style.OutlineColor);
            var n = style.Outline > 4 ? 16 : 8;
            for (var k = 0; k < n; k++)
            {
                var a = k * 2 * Math.PI / n;
                var copy = Words(outline);
                copy.RenderTransform = new TranslateTransform(Math.Cos(a) * style.Outline, Math.Sin(a) * style.Outline);
                glyphs.Children.Add(copy);
            }
        }
        glyphs.Children.Add(Words(style.Gradient is { } g ? Gradient(style.Color, g) : Brush(style.Color)));

        FrameworkElement drawn = glyphs;
        if (style.Shadow)
        {
            var sh = style.ShadowStyle;
            var direction = Math.Atan2(-sh.Y, sh.X) * 180 / Math.PI;
            drawn = new Border
            {
                Child = drawn,
                Effect = new DropShadowEffect
                {
                    BlurRadius = sh.Blur * 1.5, ShadowDepth = Math.Sqrt(sh.X * sh.X + sh.Y * sh.Y),
                    Direction = direction < 0 ? direction + 360 : direction,
                    Color = Color.FromRgb(Byte(sh.Color.R), Byte(sh.Color.G), Byte(sh.Color.B)), Opacity = Math.Clamp(sh.Color.A, 0, 1),
                },
            };
        }
        if (style.Glow is { } glow && glow.Radius > 0)
        {
            drawn = new Border
            {
                Child = drawn,
                Effect = new DropShadowEffect
                {
                    BlurRadius = glow.Radius * 2, ShadowDepth = 0,
                    Color = Color.FromRgb(Byte(glow.Color.R), Byte(glow.Color.G), Byte(glow.Color.B)), Opacity = Math.Clamp(glow.Color.A, 0, 1),
                },
            };
        }

        var layers = new Grid();
        if (style.LineBox is { } boxed && animation is not null && build is not null)
        {
            // Each line's box arrives with its words.
            layers.Children.Add(new BuildText(words, typeface, Math.Max(1, style.Size), style.Tracking, lineHeight, Math.Max(1, box.W), alignment,
                Brushes.Transparent, animation, build, boxes: boxed));
        }
        else if (style.LineBox is { } lb)
        {
            // Each line's box: the words' runs, unseen, on the box colour, which WPF paints line by line.
            var boxes = new TextBlock
            {
                Width = Math.Max(1, box.W),
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily($"{style.Font}, Segoe UI"),
                FontWeight = FontWeight.FromOpenTypeWeight(Math.Clamp(style.Weight, 1, 999)),
                FontStyle = style.Italic ? FontStyles.Italic : FontStyles.Normal,
                FontSize = Math.Max(1, style.Size),
                Foreground = Brushes.Transparent,
                TextAlignment = style.HAlign switch { HAlign.Leading => TextAlignment.Left, HAlign.Trailing => TextAlignment.Right, _ => TextAlignment.Center },
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                LineHeight = Math.Max(1, style.Size * 1.18 + style.LineSpacing),
            };
            var pad = new string('\u2009', Math.Max(0, (int)Math.Round(lb.Padding / Math.Max(1, style.Size * 0.2))));
            var lines = words.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) boxes.Inlines.Add(new System.Windows.Documents.LineBreak());
                if (lines[i].Length > 0) boxes.Inlines.Add(new System.Windows.Documents.Run(pad + lines[i] + pad) { Background = Brush(lb.Color) });
            }
            layers.Children.Add(boxes);
        }
        layers.Children.Add(drawn);

        var vertical = style.VAlign switch { VAlign.Top => VerticalAlignment.Top, VAlign.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Center };
        FrameworkElement inner = style.ShrinkToFit
            ? new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = layers, VerticalAlignment = vertical }
            : layers;
        if (!style.ShrinkToFit) layers.VerticalAlignment = vertical;
        return new Border
        {
            Background = e.Fill is { } f ? Brush(f) : null,
            CornerRadius = new CornerRadius(e.CornerRadius),
            BorderBrush = e.Stroke is { } s ? Brush(s) : null,
            BorderThickness = new Thickness(e.StrokeWidth),
            ClipToBounds = !style.ShrinkToFit,
            Child = inner,
        };
    }

    /// The text colour fading to the gradient's colour, along its angle, as the Mac app lays it.
    private static Brush Gradient(Rgba from, TextGradient g)
    {
        var a = g.Angle * Math.PI / 180;
        double dx = Math.Cos(a) / 2, dy = Math.Sin(a) / 2;
        var brush = new LinearGradientBrush(Color.FromArgb(Byte(from.A), Byte(from.R), Byte(from.G), Byte(from.B)),
            Color.FromArgb(Byte(g.Color.A), Byte(g.Color.R), Byte(g.Color.G), Byte(g.Color.B)),
            new Point(0.5 - dx, 0.5 - dy), new Point(0.5 + dx, 0.5 + dy));
        brush.Freeze();
        return brush;
    }

    private static FrameworkElement Shape(SlideElement e)
    {
        Shape s = e.Shape switch
        {
            "ellipse" => new Ellipse(),
            "line" => new Line { X1 = 0, Y1 = e.Box.H / 2, X2 = e.Box.W, Y2 = e.Box.H / 2 },
            "triangle" => new Polygon { Points = new PointCollection { new(e.Box.W / 2, 0), new(e.Box.W, e.Box.H), new(0, e.Box.H) } },
            _ => new Rectangle { RadiusX = e.CornerRadius, RadiusY = e.CornerRadius },
        };
        s.Fill = e.Fill is { } f ? Brush(f) : null;
        s.Stroke = e.Stroke is { } st ? Brush(st) : e.Shape == "line" && e.Fill is { } lf ? Brush(lf) : null;
        s.StrokeThickness = e.StrokeWidth > 0 ? e.StrokeWidth : e.Shape == "line" ? 4 : 0;
        return s;
    }

    // MARK: Media

    /// A picture, video or colour filling its box (cropped to fill, as the Mac app's media layer does), or fitted
    /// inside it for media placed on a slide.
    public FrameworkElement Media(MediaRef m, bool live, bool muted, bool fill = true)
    {
        var stretch = fill ? Stretch.UniformToFill : Stretch.Uniform;
        switch (m.Kind)
        {
            case MediaKind.Color:
                return new Rectangle { Fill = Rgba.FromHex(m.Path) is { } c ? Brush(c) : Brushes.Black };
            case MediaKind.Image:
                return Image(m.Path, live) is { } img
                    ? new System.Windows.Controls.Image { Source = img, Stretch = stretch }
                    : Missing(m);
            case MediaKind.Video when live:
                if (lib.Resolve(m.Path) is not { } file) return Missing(m);
                var player = new MediaElement
                {
                    Source = new Uri(file),
                    LoadedBehavior = MediaState.Manual,
                    UnloadedBehavior = MediaState.Close,
                    Stretch = stretch,
                    IsMuted = muted || m.Muted,
                };
                player.Loaded += (_, _) => player.Play();
                player.MediaEnded += (_, _) =>
                {
                    if (m.Loop) { player.Position = TimeSpan.Zero; player.Play(); }
                    else player.Pause();   // holds its last frame
                };
                return player;
            case MediaKind.Video:
                return Marker("▶ " + m.Name);
            case MediaKind.Camera when live:
                return new CameraView(m, stretch);
            case MediaKind.Camera:
                return Marker("Camera: " + m.Name);   // thumbnails don't open the camera
            case MediaKind.Ndi when live:
                return new NdiView(m, stretch);
            case MediaKind.Ndi:
                return Marker("NDI: " + m.Name);
            default:
                // App windows are a Mac source: shown as what they are.
                return Marker(m.Kind + ": " + m.Name);
        }
    }

    private FrameworkElement Missing(MediaRef m) => Marker("Missing: " + m.Name);

    private static FrameworkElement Marker(string label) => new Border
    {
        Background = new SolidColorBrush(Color.FromRgb(0x14, 0x1A, 0x22)),
        Child = new TextBlock
        {
            Text = label, Foreground = Brushes.Gray, FontSize = 48, Margin = new Thickness(40),
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Bottom,
        },
    };

    private readonly Dictionary<(string, bool), BitmapSource?> images = new();

    /// Pictures are read once and kept; thumbnails at a smaller size to spare memory.
    private BitmapSource? Image(string path, bool full)
    {
        if (lib.Resolve(path) is not { } file) return null;
        if (images.TryGetValue((file, full), out var cached)) return cached;
        BitmapSource? img = null;
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (!full) b.DecodePixelWidth = 480;
            b.UriSource = new Uri(file);
            b.EndInit();
            b.Freeze();
            img = b;
        }
        catch { }
        images[(file, full)] = img;
        return img;
    }

    public void ForgetImages() => images.Clear();

    // MARK: Helpers

    public static SolidColorBrush Brush(Rgba c)
    {
        var b = new SolidColorBrush(Color.FromArgb(Byte(c.A), Byte(c.R), Byte(c.G), Byte(c.B)));
        b.Freeze();
        return b;
    }

    private static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);

    private static void Add(System.Windows.Controls.Canvas c, FrameworkElement e, Box box, double rotation = 0, double opacity = 1)
    {
        e.Width = Math.Max(0, box.W);
        e.Height = Math.Max(0, box.H);
        System.Windows.Controls.Canvas.SetLeft(e, box.X);
        System.Windows.Controls.Canvas.SetTop(e, box.Y);
        if (rotation != 0) { e.RenderTransformOrigin = new Point(0.5, 0.5); e.RenderTransform = new RotateTransform(rotation); }
        if (opacity < 1) e.Opacity = Math.Max(0, opacity);
        c.Children.Add(e);
    }
}

/// Words with live tokens in them, rebuilt when the filled-in words change (once a second at most, from Tick).
public sealed class TickingText : ContentControl
{
    private readonly Func<string, FrameworkElement> build;
    private readonly string template;
    private readonly Func<string, string> fill;
    private string shown = "";

    public TickingText(Func<string, FrameworkElement> build, string template, Func<string, string> fill)
    {
        this.build = build;
        this.template = template;
        this.fill = fill;
        Focusable = false;
        Tick();
    }

    public void Tick()
    {
        var s = fill(template);
        if (s == shown && Content is not null) return;
        shown = s;
        Content = build(s);
    }

    /// Every ticking text under an element.
    public static void TickAll(DependencyObject root)
    {
        if (root is TickingText t) { t.Tick(); return; }
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) TickAll(child);
    }
}

/// Words drawn letter by letter with extra space between the letters (a style's letter spacing, which a TextBlock
/// can't do), wrapped to the box and aligned as a TextBlock would be.
public sealed class TrackedText : FrameworkElement
{
    private readonly string text;
    private readonly Typeface typeface;
    private readonly double size;
    private readonly double tracking;
    private readonly double lineHeight;
    private readonly double boxWidth;
    private readonly TextAlignment alignment;
    private readonly Brush brush;
    private readonly Dictionary<char, FormattedText> letters = new();
    private IReadOnlyList<string> lines = Array.Empty<string>();

    public TrackedText(string text, Typeface typeface, double size, double tracking, double lineHeight, double boxWidth, TextAlignment alignment, Brush brush)
    {
        this.text = text;
        this.typeface = typeface;
        this.size = size;
        this.tracking = tracking;
        this.lineHeight = lineHeight;
        this.boxWidth = boxWidth;
        this.alignment = alignment;
        this.brush = brush;
    }

    private FormattedText Letter(char c)
    {
        if (letters.TryGetValue(c, out var f)) return f;
        f = new FormattedText(c.ToString(), System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            typeface, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        letters[c] = f;
        return f;
    }

    /// Letters plus the spacing between them (none after the last, so centred words stay centred).
    private double RunWidth(string s) => s.Length == 0 ? 0 : s.Sum(c => Letter(c).WidthIncludingTrailingWhitespace) + tracking * (s.Length - 1);

    protected override Size MeasureOverride(Size available)
    {
        lines = TextLayout.Wrap(text, boxWidth, RunWidth);
        return new Size(boxWidth, lines.Count * lineHeight);
    }

    protected override void OnRender(DrawingContext dc)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var w = RunWidth(line);
            var x = alignment switch { TextAlignment.Left => 0, TextAlignment.Right => boxWidth - w, _ => (boxWidth - w) / 2 };
            var top = i * lineHeight + (lineHeight - size * 1.18) / 2;
            foreach (var c in line)
            {
                var f = Letter(c);
                dc.DrawText(f, new Point(x, top));
                x += f.WidthIncludingTrailingWhitespace + tracking;
            }
        }
    }
}
