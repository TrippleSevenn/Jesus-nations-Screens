using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// What one audience screen shows, as its screen's look allows: the media layer, then the slide layer, each changing to
/// its next state with the transition the Mac would use (the screen's own, else the slide's, presentation's or show's),
/// then any overlays and the message. The media layer is only rebuilt
/// when the media changes, so a looping background keeps playing from slide to slide.
public sealed class AudienceView : Grid
{
    private readonly Library lib;
    private readonly Live live;
    private readonly SlideRenderer renderer;
    private readonly bool playsVideo;
    private readonly Guid? screenId;
    private readonly TransitionLayer mediaLayer = new(opaque: true, onRemoved: StopVideo);
    private readonly TransitionLayer slideLayer = new(opaque: false);
    private readonly Grid propsLayer = new();
    private readonly Grid messageLayer = new();
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? mediaKey;
    private string? slideKey;
    private string? propsKey;
    private string? messageKey;
    private bool paused;

    /// `playsVideo` is false for the operator's small preview: it shows a marker in place of video, so the sound
    /// and the decoding happen once, on the real outputs. `screenId` picks the look's layers and theme; the preview
    /// (null) shows every layer.
    public AudienceView(Library library, Live live, SlideRenderer renderer, bool playsVideo, Guid? screenId = null)
    {
        lib = library;
        this.live = live;
        this.renderer = renderer;
        this.playsVideo = playsVideo;
        this.screenId = screenId;
        Background = Brushes.Black;
        ClipToBounds = true;
        Children.Add(mediaLayer);
        Children.Add(slideLayer);
        Children.Add(propsLayer);
        Children.Add(messageLayer);
        // Live words ({time}, {timer:Name}) move on once a second.
        tick.Tick += (_, _) => { TickingText.TickAll(slideLayer); TickingText.TickAll(propsLayer); TickingText.TickAll(messageLayer); };
        Loaded += (_, _) => tick.Start();
        Unloaded += (_, _) => tick.Stop();
        Update(animate: false);
    }

    private ScreenConfig? Screen => screenId is { } id ? lib.Show.Screens.FirstOrDefault(s => s.Id == id) : null;

    private ScreenLook Look
    {
        get
        {
            if (screenId is not { } id) return ScreenLook.Everything;
            return Looks.For(lib.Show, id);
        }
    }

    public void Update(bool animate = true)
    {
        var look = Look;
        var layers = look.Layers.ToHashSet();
        // A screen that shows songs' words alone (a key) leaves the media out while a song is live.
        if (look.SongsWordsOnly && live.Slide is not null && live.Presentation?.Kind == PresentationKind.Song) layers.Remove(Layer.Media);
        var media = layers.Contains(Layer.Media) ? live.ShownMedia : null;

        var key = media is null ? null : media.Id + "|" + media.Path;
        if (key != mediaKey)
        {
            mediaKey = key;
            paused = false;
            // Straight onto the screen, cropped to fill it whatever its shape.
            var picture = media is null ? null : renderer.Media(media, live: playsVideo, muted: !playsVideo);
            if (picture is MediaElement video) renderer.MediaLayerVideo = video;
            FrameworkElement? next = picture is null ? null : new Border { Background = Brushes.Black, Child = picture };
            mediaLayer.Show(next, animate ? Screen?.MediaTransition ?? live.MediaTransitionNow : Transition.Cut);
        }
        if (live.MediaPaused != paused)
        {
            paused = live.MediaPaused;
            Pause(mediaLayer, paused);
        }

        // The slide: the look's theme (and the slide's words alone) when it sets one, else the presentation's.
        var theme = look.ThemeId is { } tid && live.Presentation is { } lp
            ? lib.Theme(lp.Json.Id("streamThemeID")) ?? lib.Theme(tid) ?? live.Theme ?? lib.DefaultTheme
            : live.Theme ?? lib.DefaultTheme;
        var slide = layers.Contains(Layer.Slide) ? live.Slide : null;
        if (slide is not null && look.ThemeId is not null) slide = slide.Flattened();
        var sKey = slide is null ? null : $"{live.Revision}|{theme.Id}|{media is null}|{look.ThemeId}";
        if (sKey != slideKey)
        {
            slideKey = sKey;
            FrameworkElement? shown = slide is null ? null
                : SlideRenderer.Fit(renderer.SlideCanvas(slide, theme, drawThemeBackground: media is null, live: playsVideo, build: live.Build), Brushes.Transparent);
            slideLayer.Show(shown, animate ? Screen?.SlideTransition ?? live.SlideTransitionNow : Transition.Cut);
        }

        // Overlays, each on its own, fading in and out.
        var props = layers.Contains(Layer.Props) ? live.PropsShown : Array.Empty<Prop>();
        var pKey = string.Join(",", props.Select(p => p.Id));
        if (pKey != propsKey)
        {
            propsKey = pKey;
            var shownIds = propsLayer.Children.OfType<FrameworkElement>().Where(c => c.Opacity > 0 || c.HasAnimatedProperties).Select(c => c.Tag).OfType<Guid>().ToHashSet();
            foreach (var c in propsLayer.Children.OfType<FrameworkElement>().ToList())
                if (c.Tag is Guid id && props.All(p => p.Id != id)) FadeOut(propsLayer, c, animate ? lib.Show.SlideTransition.Seconds : 0);
            foreach (var p in props.Where(p => !shownIds.Contains(p.Id)))
            {
                var canvas = renderer.PropCanvas(p, lib.DefaultTheme, playsVideo);
                var e = SlideRenderer.Fit(canvas, Brushes.Transparent);
                e.Tag = p.Id;
                FadeIn(propsLayer, e, animate ? lib.Show.SlideTransition.Seconds : 0);
            }
        }

        // The message bar.
        var message = layers.Contains(Layer.Messages) ? live.Message : null;
        var def = message is null ? null : MessageDef.All(lib.Show).FirstOrDefault(m => m.Id == message.Id);
        var mKey = message is null || def is null ? null : $"{message.Id}|{message.Text}";
        if (mKey != messageKey)
        {
            messageKey = mKey;
            FrameworkElement? bar = message is null || def is null ? null
                : SlideRenderer.Fit(renderer.MessageCanvas(def, message.Text), Brushes.Transparent);
            Swap(messageLayer, bar, animate ? lib.Show.SlideTransition.Seconds : 0);
        }
    }

    private static void FadeIn(Grid layer, FrameworkElement e, double seconds)
    {
        layer.Children.Add(e);
        if (seconds <= 0) return;
        e.Opacity = 0;
        e.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(seconds)));
    }

    private static void FadeOut(Grid layer, FrameworkElement e, double seconds)
    {
        e.Tag = null;
        if (seconds <= 0) { Remove(layer, e); return; }
        var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(seconds));
        fade.Completed += (_, _) => Remove(layer, e);
        e.BeginAnimation(OpacityProperty, fade);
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

    /// Holds or carries on every video in the layer.
    private static void Pause(DependencyObject d, bool pause)
    {
        if (d is MediaElement m) { if (pause) m.Pause(); else m.Play(); return; }
        foreach (var child in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) Pause(child, pause);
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
        var layout = screen is null ? StageLayouts.BuiltIn : StageLayouts.For(lib.Show, screen, live);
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
            if (clocksOnly && item.Kind is not (StageItemKind.Clock or StageItemKind.Timer or StageItemKind.VideoCountdown)) continue;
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
                    if (item.ChordChart(live) is { } chart)
                    {
                        var chartKey = "chords|" + chart;
                        if (box.Child is FrameworkElement { Tag: string had } && had == chartKey) continue;
                        box.Child = ChordWords(item, chart, chartKey);
                        break;
                    }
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

    /// Lyrics with each chord set above the syllable it lands on, the whole block shrunk to fit its box.
    private static FrameworkElement ChordWords(StageItem item, string chart, string key)
    {
        var pad = Math.Max(0, item.Padding);
        var family = new FontFamily($"{item.FontFamily}, Segoe UI");
        var chordBrush = SlideRenderer.Brush(item.ChordColor ?? new Rgba(0.792, 0.906, 0.976));
        var wordsBrush = SlideRenderer.Brush(item.Color);
        var chordSize = Math.Max(1, item.Size * item.ChordScale);
        var align = item.ShownHAlign switch { HAlign.Center => HorizontalAlignment.Center, HAlign.Trailing => HorizontalAlignment.Right, _ => HorizontalAlignment.Left };
        var block = new StackPanel();
        var lines = chart.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = align, Margin = new Thickness(0, i == 0 ? 0 : item.Size * 0.18, 0, 0) };
            foreach (var seg in Chords.Segments(lines[i]))
            {
                var cell = new StackPanel();
                var chord = new TextBlock { FontFamily = family, FontWeight = FontWeights.Heavy, FontSize = chordSize, Foreground = chordBrush };
                if (seg.Chord is { Length: > 0 } c)
                {
                    var (root, ext, bass) = Chords.Display(c);
                    chord.Inlines.Add(new System.Windows.Documents.Run(root));
                    if (ext.Length > 0)
                        chord.Inlines.Add(new System.Windows.Documents.Run(ext) { FontSize = chordSize * 0.68, BaselineAlignment = BaselineAlignment.Superscript });
                    chord.Inlines.Add(new System.Windows.Documents.Run(bass + " "));
                }
                else chord.Text = " ";
                cell.Children.Add(chord);
                cell.Children.Add(new TextBlock
                {
                    Text = seg.Text.Length == 0 ? " " : seg.Text,
                    FontFamily = family,
                    FontWeight = FontWeight.FromOpenTypeWeight(Math.Clamp(item.ShownWeight, 1, 999)),
                    FontSize = Math.Max(1, item.Size),
                    Foreground = wordsBrush,
                });
                row.Children.Add(cell);
            }
            block.Children.Add(row);
        }
        return new Viewbox
        {
            Tag = key,
            Child = block,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Margin = new Thickness(pad),
            HorizontalAlignment = align,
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
