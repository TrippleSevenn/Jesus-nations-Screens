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

/// A stage screen for the band and the pastor: the words now, the words next, the slide's notes and the time.
public sealed class StageView : Grid
{
    private readonly Live live;
    private readonly TextBlock now = Text(64, Brushes.White, FontWeights.SemiBold);
    private readonly TextBlock next = Text(40, new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xB8)), FontWeights.Normal);
    private readonly TextBlock group = Text(28, new SolidColorBrush(Color.FromRgb(0xF2, 0xB8, 0x4B)), FontWeights.Bold);
    private readonly TextBlock notes = Text(30, new SolidColorBrush(Color.FromRgb(0xCA, 0xE7, 0xF9)), FontWeights.Normal);
    private readonly TextBlock clock = Text(56, Brushes.White, FontWeights.Bold);
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public StageView(Live live)
    {
        this.live = live;
        Background = Brushes.Black;
        var canvas = new Grid { Width = Core.Canvas.Width, Height = Core.Canvas.Height, Margin = new Thickness(0) };
        canvas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) });
        canvas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5, GridUnitType.Star) });
        canvas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
        canvas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(110) });

        group.Margin = new Thickness(60, 20, 60, 0);
        now.Margin = new Thickness(60, 10, 60, 10);
        next.Margin = new Thickness(60, 10, 60, 10);
        notes.Margin = new Thickness(60, 0, 60, 20);
        notes.VerticalAlignment = VerticalAlignment.Center;
        clock.Margin = new Thickness(60, 0, 60, 20);
        clock.HorizontalAlignment = HorizontalAlignment.Right;
        clock.VerticalAlignment = VerticalAlignment.Center;

        Add(canvas, group, 0);
        Add(canvas, new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = now, VerticalAlignment = VerticalAlignment.Top }, 1);
        var nextBox = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x37, 0x3D, 0x47)), BorderThickness = new Thickness(0, 2, 0, 0),
            Margin = new Thickness(60, 0, 60, 0),
            Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = next, VerticalAlignment = VerticalAlignment.Top },
        };
        next.Margin = new Thickness(0, 16, 0, 0);
        Add(canvas, nextBox, 2);
        Add(canvas, notes, 3);
        Add(canvas, clock, 3);
        now.Width = next.Width = Core.Canvas.Width - 120;
        Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = canvas });

        timer.Tick += (_, _) => clock.Text = DateTime.Now.ToString("h:mm:ss tt");
        timer.Start();
        clock.Text = DateTime.Now.ToString("h:mm:ss tt");
        Unloaded += (_, _) => timer.Stop();
        Update();
    }

    public void Update()
    {
        var order = live.Order;
        group.Text = live.Slide is not null && live.Index >= 0 && live.Index < order.Count ? order[live.Index].Group.Name.ToUpperInvariant() : "";
        now.Text = live.Slide?.PlainText ?? "";
        next.Text = live.Next is { } n ? n.Slide.PlainText : "";
        notes.Text = live.Slide?.Notes ?? "";
    }

    private static TextBlock Text(double size, Brush color, FontWeight weight) => new()
    {
        FontSize = size, Foreground = color, FontWeight = weight, TextWrapping = TextWrapping.Wrap,
        FontFamily = new FontFamily("Segoe UI"),
    };

    private static void Add(Grid g, UIElement e, int row) { Grid.SetRow(e, row); g.Children.Add(e); }
}
