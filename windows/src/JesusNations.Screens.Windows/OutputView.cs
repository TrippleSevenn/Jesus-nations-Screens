using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// What one audience screen shows: the media layer, then the slide layer, each dissolving to its next state over
/// the show's transition time. The media layer is only rebuilt when the media changes, so a looping background
/// keeps playing from slide to slide.
public sealed class AudienceView : Grid
{
    private readonly Library lib;
    private readonly Live live;
    private readonly SlideRenderer renderer;
    private readonly bool playsVideo;
    private readonly Grid mediaLayer = new();
    private readonly Grid slideLayer = new();
    private string? mediaKey;
    private int shownRevision = -1;

    /// `playsVideo` is false for the operator's small preview: it shows a marker in place of video, so the sound
    /// and the decoding happen once, on the real outputs.
    public AudienceView(Library library, Live live, SlideRenderer renderer, bool playsVideo)
    {
        lib = library;
        this.live = live;
        this.renderer = renderer;
        this.playsVideo = playsVideo;
        Background = Brushes.Black;
        ClipToBounds = true;
        Children.Add(mediaLayer);
        Children.Add(slideLayer);
        Update(animate: false);
    }

    public void Update(bool animate = true)
    {
        if (live.Revision == shownRevision) return;
        shownRevision = live.Revision;
        var media = live.ShownMedia;

        var key = media is null ? null : media.Id + "|" + media.Path;
        if (key != mediaKey)
        {
            mediaKey = key;
            // Straight onto the screen, cropped to fill it whatever its shape.
            FrameworkElement? next = media is null ? null
                : new Border { Background = Brushes.Black, Child = renderer.Media(media, live: playsVideo, muted: !playsVideo) };
            Swap(mediaLayer, next, animate ? lib.Show.MediaFade : 0);
        }

        FrameworkElement? slide = live.Slide is { } s
            ? SlideRenderer.Fit(renderer.SlideCanvas(s, live.Theme ?? lib.DefaultTheme, drawThemeBackground: media is null, live: playsVideo),
                Brushes.Transparent)
            : null;
        Swap(slideLayer, slide, animate ? lib.Show.SlideFade : 0);
    }

    /// Fades the layer's current content out and the new one in, then lets the old one go.
    private static void Swap(Grid layer, FrameworkElement? next, double seconds)
    {
        var old = layer.Children.Cast<UIElement>().ToList();
        var duration = TimeSpan.FromSeconds(Math.Max(0, seconds));
        if (next is not null)
        {
            layer.Children.Add(next);
            if (seconds > 0)
            {
                next.Opacity = 0;
                next.BeginAnimation(OpacityProperty, new DoubleAnimation(1, duration));
            }
        }
        foreach (var o in old)
        {
            if (seconds <= 0) { Remove(layer, o); continue; }
            var fade = new DoubleAnimation(0, duration);
            fade.Completed += (_, _) => Remove(layer, o);
            o.BeginAnimation(OpacityProperty, fade);
        }
    }

    private static void Remove(Grid layer, UIElement e)
    {
        if (e is FrameworkElement fe) StopVideo(fe);
        layer.Children.Remove(e);
    }

    private static void StopVideo(DependencyObject d)
    {
        if (d is MediaElement m) { m.Stop(); m.Close(); return; }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) StopVideo(VisualTreeHelper.GetChild(d, i));
        if (d is Border { Child: { } c }) StopVideo(c);
        if (d is Viewbox { Child: { } v }) StopVideo(v);
    }
}

/// A stage screen for the band and the pastor, drawn from the stage layout designed on the Mac: each item in its box
/// on a 1920 x 1080 canvas, scaled to fit the screen. A library with no layouts gets the Mac's built-in one.
public sealed class StageView : Grid
{
    private readonly Library lib;
    private readonly Live live;
    private readonly SlideRenderer renderer;
    private readonly Guid screenId;
    private readonly System.Windows.Controls.Canvas canvas = new() { Width = Core.Canvas.Width, Height = Core.Canvas.Height, ClipToBounds = true };
    private readonly List<(StageItem Item, Border Box)> items = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string layoutKey = "";
    private int shownRevision = -1;

    public StageView(Library library, Live live, SlideRenderer renderer, Guid screenId)
    {
        lib = library;
        this.live = live;
        this.renderer = renderer;
        this.screenId = screenId;
        Background = Brushes.Black;
        Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = canvas });
        timer.Tick += (_, _) => Refresh(clocksOnly: true);
        timer.Start();
        Unloaded += (_, _) => timer.Stop();
        Loaded += (_, _) => timer.Start();
        Update();
    }

    /// Redraws after a change on the screens or to the library (a layout edited on the Mac and reloaded).
    public void Update()
    {
        var screen = lib.Show.Screens.FirstOrDefault(s => s.Id == screenId);
        var layout = screen is null ? StageLayouts.BuiltIn : StageLayouts.For(lib.Show, screen);
        var key = layout.Json.ToJsonString();
        if (key != layoutKey)
        {
            layoutKey = key;
            Build(layout);
        }
        Refresh(clocksOnly: false);
    }

    private void Build(StageLayout layout)
    {
        canvas.Children.Clear();
        items.Clear();
        canvas.Background = SlideRenderer.Brush(layout.Background);
        foreach (var item in layout.Items)
        {
            var b = item.Box;
            var slideKind = item.Kind is StageItemKind.CurrentSlide or StageItemKind.NextSlide;
            var box = new Border
            {
                Width = Math.Max(1, b.W), Height = Math.Max(1, b.H),
                CornerRadius = new CornerRadius(Math.Max(0, item.CornerRadius ?? 0)),
                Background = item.Fill is { } f ? SlideRenderer.Brush(f) : null,
                ClipToBounds = true,
            };
            if (!slideKind && item.BorderColor is { } bc)
            {
                box.BorderBrush = SlideRenderer.Brush(bc);
                box.BorderThickness = new Thickness(Math.Max(0, item.BorderWidth ?? 2));
            }
            System.Windows.Controls.Canvas.SetLeft(box, b.X);
            System.Windows.Controls.Canvas.SetTop(box, b.Y);
            canvas.Children.Add(box);
            items.Add((item, box));
        }
        shownRevision = -1;
    }

    private void Refresh(bool clocksOnly)
    {
        var slidesChanged = live.Revision != shownRevision;
        if (!clocksOnly) shownRevision = live.Revision;
        var now = DateTime.Now;
        foreach (var (item, box) in items)
        {
            if (clocksOnly && item.Kind is not (StageItemKind.Clock or StageItemKind.Timer)) continue;
            switch (item.Kind)
            {
                case StageItemKind.CurrentSlide:
                case StageItemKind.NextSlide:
                    if (!slidesChanged && box.Child is not null) continue;
                    box.Child = SlidePicture(item);
                    break;
                case StageItemKind.Timer:
                    var def = Timers.All(lib.Show).FirstOrDefault(t => t.Id == item.TimerId);
                    var value = live.TimerValue(def?.Id, now);
                    var readout = Timers.Format(value);
                    var key = $"{def?.Name}|{readout}|{value < 0}";
                    if (box.Child is FrameworkElement { Tag: string was } && was == key) continue;
                    box.Child = TimerReadout(item, def, readout, value < 0, key);
                    break;
                case StageItemKind.StageMessage:
                    var message = item.Text(live, now) ?? "";
                    if (box.Child is FrameworkElement { Tag: string sent } && sent == message) continue;
                    box.Child = message.Length == 0 ? null : MessageBox(item, message);
                    break;
                default:
                    var text = item.Text(live, now);
                    if (text is null) { box.Child = null; continue; }
                    if (box.Child is FrameworkElement { Tag: string shown } && shown == text) continue;
                    box.Child = Words(item, text);
                    break;
            }
        }
    }

    /// A timer: its name small above it (unless the item hides it), the time below, in the overrun colour past zero.
    private static FrameworkElement TimerReadout(StageItem item, TimerDef? def, string readout, bool over, string key)
    {
        var pad = Math.Max(0, item.Padding);
        var align = item.ShownHAlign switch { HAlign.Center => HorizontalAlignment.Center, HAlign.Trailing => HorizontalAlignment.Right, _ => HorizontalAlignment.Left };
        var stack = new StackPanel();
        if (def is not null && item.ShowLabel)
            stack.Children.Add(new TextBlock
            {
                Text = def.Name.ToUpper(System.Globalization.CultureInfo.CurrentCulture),
                FontFamily = new FontFamily($"{item.FontFamily}, Segoe UI"),
                FontWeight = FontWeight.FromOpenTypeWeight(Math.Clamp(item.ShownWeight, 1, 999)),
                FontSize = Math.Max(1, item.Size * 0.3),
                Foreground = SlideRenderer.Brush(item.LabelColor),
                HorizontalAlignment = align,
                Margin = new Thickness(0, 0, 0, 2),
            });
        var time = new TextBlock
        {
            Text = readout,
            FontFamily = new FontFamily($"{item.FontFamily}, Segoe UI"),
            FontWeight = FontWeight.FromOpenTypeWeight(Math.Clamp(item.ShownWeight, 1, 999)),
            FontSize = Math.Max(1, item.Size),
            Foreground = SlideRenderer.Brush(over ? item.OverrunColor : item.Color),
            HorizontalAlignment = align,
        };
        System.Windows.Documents.Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        stack.Children.Add(time);
        return new Viewbox
        {
            Tag = key,
            Child = stack,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Margin = new Thickness(pad),
            HorizontalAlignment = align,
            VerticalAlignment = item.ShownVAlign switch { VAlign.Middle => VerticalAlignment.Center, VAlign.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Top },
        };
    }

    /// The stage message, in the classic outline of its own colour unless the item has its own border or fill.
    private static FrameworkElement MessageBox(StageItem item, string text)
    {
        var words = Words(item, text);
        if (item.BorderColor is not null || item.Fill is not null) return words;
        words.Tag = null;
        return new Border
        {
            Tag = text,
            Child = words,
            BorderBrush = SlideRenderer.Brush(item.Color),
            BorderThickness = new Thickness(Math.Max(0, item.BorderWidth ?? 4)),
            CornerRadius = new CornerRadius(Math.Max(0, item.CornerRadius ?? 16)),
        };
    }

    /// The words in the item's font, size and colour, aligned in its box and shrunk to fit when they would overflow.
    private static FrameworkElement Words(StageItem item, string text)
    {
        var b = item.Box;
        var pad = Math.Max(0, item.Padding);
        var inner = Math.Max(1, b.W - 2 * pad);
        var t = new TextBlock
        {
            Text = text,
            Width = inner,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily($"{item.FontFamily}, Segoe UI"),
            FontWeight = FontWeight.FromOpenTypeWeight(Math.Clamp(item.ShownWeight, 1, 999)),
            FontSize = Math.Max(1, item.Size),
            Foreground = SlideRenderer.Brush(item.Color),
            TextAlignment = item.ShownHAlign switch { HAlign.Center => TextAlignment.Center, HAlign.Trailing => TextAlignment.Right, _ => TextAlignment.Left },
        };
        if (item.Kind is StageItemKind.Clock) System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        return new Viewbox
        {
            Tag = text,
            Child = t,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Margin = new Thickness(pad),
            HorizontalAlignment = item.ShownHAlign switch { HAlign.Center => HorizontalAlignment.Center, HAlign.Trailing => HorizontalAlignment.Right, _ => HorizontalAlignment.Left },
            VerticalAlignment = item.ShownVAlign switch { VAlign.Middle => VerticalAlignment.Center, VAlign.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Top },
        };
    }

    /// The current or next slide as the audience sees it, its own picture behind its words, in a thin frame.
    private FrameworkElement SlidePicture(StageItem item)
    {
        var slide = item.Kind == StageItemKind.CurrentSlide ? live.Slide : live.Next?.Slide;
        var frame = new Border
        {
            Background = Brushes.Black,
            BorderBrush = item.BorderColor is { } bc ? SlideRenderer.Brush(bc) : new SolidColorBrush(Color.FromArgb(128, 128, 128, 128)),
            BorderThickness = new Thickness(Math.Max(0, item.BorderWidth ?? 1)),
            CornerRadius = new CornerRadius(Math.Max(0, item.CornerRadius ?? 4)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true,
        };
        // 16:9, as large as fits the box.
        var b = item.Box;
        var w = Math.Min(b.W, b.H * 16 / 9);
        frame.Width = Math.Max(1, w);
        frame.Height = Math.Max(1, w * 9 / 16);
        if (slide is not null)
            frame.Child = new Viewbox
            {
                Stretch = Stretch.Uniform,
                Child = renderer.SlideCanvas(slide, live.Theme ?? lib.DefaultTheme, drawThemeBackground: true, live: false, showsSlideMedia: true),
            };
        return frame;
    }
}
