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

    /// The slide's canvas, unscaled (1920 x 1080). `drawThemeBackground` is false when media is on the media layer:
    /// a theme's background never covers the media a slide fires.
    public FrameworkElement SlideCanvas(Slide slide, Theme theme, bool drawThemeBackground, bool live, bool showsSlideMedia = false)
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
        foreach (var e in slide.Elements) Add(canvas, Element(e, theme, live), e.Box, e.Rotation, e.Opacity);
        return canvas;
    }

    /// A canvas-sized thing scaled to fill its space, letterboxed in black.
    public static FrameworkElement Fit(FrameworkElement content, Brush? background = null) =>
        new Border { Background = background ?? Brushes.Black, Child = new Viewbox { Stretch = Stretch.Uniform, Child = content } };

    // MARK: Elements

    private FrameworkElement Element(SlideElement e, Theme theme, bool live)
    {
        switch (e.Kind)
        {
            case ElementKind.Text:
                return TextBox(e, e.StyleWith(theme));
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

    private static FrameworkElement TextBox(SlideElement e, TextStyle style)
    {
        var box = e.Box;
        var text = new TextBlock
        {
            Text = style.Cased(e.Text),
            Width = Math.Max(1, box.W),
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily($"{style.Font}, Segoe UI"),
            FontWeight = FontWeight.FromOpenTypeWeight(Math.Clamp(style.Weight, 1, 999)),
            FontStyle = style.Italic ? FontStyles.Italic : FontStyles.Normal,
            FontSize = Math.Max(1, style.Size),
            Foreground = Brush(style.Color),
            TextAlignment = style.HAlign switch { HAlign.Leading => TextAlignment.Left, HAlign.Trailing => TextAlignment.Right, _ => TextAlignment.Center },
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            LineHeight = Math.Max(1, style.Size * 1.18 + style.LineSpacing),
        };
        if (style.Shadow)
            text.Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 3, Direction = 270, Opacity = 0.65, Color = Colors.Black };

        var vertical = style.VAlign switch { VAlign.Top => VerticalAlignment.Top, VAlign.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Center };
        FrameworkElement inner = style.ShrinkToFit
            ? new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = text, VerticalAlignment = vertical }
            : text;
        if (!style.ShrinkToFit) text.VerticalAlignment = vertical;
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
            default:
                // Cameras, NDI and app windows are Mac sources: shown as what they are.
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
