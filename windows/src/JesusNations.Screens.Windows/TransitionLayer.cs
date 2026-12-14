using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// One layer of a screen (the media, or the words) that changes from one picture to the next with a transition, drawn
/// frame by frame with the same math as the Mac (`Transition.LookAt`): dissolve, dip to black, push, slide over, wipe,
/// zoom, or a cut. Opaque layers keep the old picture whole underneath while the new one comes in.
public sealed class TransitionLayer : Grid
{
    private sealed class Picture
    {
        public required FrameworkElement Element;
        public required Transition Own;
        public double EnterStart;
        public Transition? Next;
        public double? ExitStart;
        public bool NextIsEmpty;
    }

    private readonly bool opaque;
    private readonly Action<FrameworkElement>? onRemoved;
    private readonly List<Picture> pictures = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private bool running;

    /// `onRemoved` lets the owner stop a video once its picture has gone.
    public TransitionLayer(bool opaque, Action<FrameworkElement>? onRemoved = null)
    {
        this.opaque = opaque;
        this.onRemoved = onRemoved;
        ClipToBounds = true;
        Loaded += (_, _) => Start();
        Unloaded += (_, _) => Stop();
    }

    public IEnumerable<FrameworkElement> Shown => pictures.Where(p => p.ExitStart is null).Select(p => p.Element);

    /// Puts `next` up (or clears the layer, for null) with `transition`; what was up leaves under it.
    public void Show(FrameworkElement? next, Transition transition)
    {
        var now = clock.Elapsed.TotalSeconds;
        foreach (var p in pictures.Where(p => p.ExitStart is null))
        {
            p.Next = transition;
            p.ExitStart = now;
            p.NextIsEmpty = next is null;
        }
        if (next is not null)
        {
            next.RenderTransformOrigin = new Point(0.5, 0.5);
            Children.Add(next);
            pictures.Add(new Picture { Element = next, Own = transition, EnterStart = now });
        }
        Frame();
        Start();
    }

    private void Start()
    {
        if (running || !pictures.Any(Moving)) return;
        running = true;
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e) => Frame();

    private bool Moving(Picture p)
    {
        var now = clock.Elapsed.TotalSeconds;
        var entering = p.Own.Seconds >= 0.01 && now - p.EnterStart < p.Own.Seconds;
        var leaving = p.ExitStart is not null;
        return entering || leaving;
    }

    private void Frame()
    {
        var now = clock.Elapsed.TotalSeconds;
        double w = ActualWidth > 0 ? ActualWidth : 1920, h = ActualHeight > 0 ? ActualHeight : 1080;
        foreach (var p in pictures.ToList())
        {
            var enter = p.Own.Seconds < 0.01 ? 1 : (now - p.EnterStart) / p.Own.Seconds;
            double? exit = p.ExitStart is { } xs ? (p.Next!.Seconds < 0.01 ? 1 : (now - xs) / p.Next.Seconds) : null;
            var look = Transition.LookAt(p.Own, enter, p.Next, exit, p.NextIsEmpty, opaque);
            if (exit >= 1)
            {
                Remove(p);
                continue;
            }
            Apply(p.Element, look, w, h);
        }
        if (!pictures.Any(Moving)) Stop();
    }

    private static void Apply(FrameworkElement e, TransitionLook l, double w, double h)
    {
        e.Opacity = Math.Clamp(l.Opacity, 0, 1);
        if (l.OffsetX == 0 && l.OffsetY == 0 && Math.Abs(l.Scale - 1) < 0.0001) e.RenderTransform = Transform.Identity;
        else
        {
            var g = new TransformGroup();
            g.Children.Add(new ScaleTransform(l.Scale, l.Scale));
            g.Children.Add(new TranslateTransform(l.OffsetX * w, l.OffsetY * h));
            e.RenderTransform = g;
        }
        e.Clip = l.Reveal is { } r ? new RectangleGeometry(new Rect(r.X * w, r.Y * h, r.Width * w, r.Height * h)) : null;
    }

    private void Remove(Picture p)
    {
        pictures.Remove(p);
        Children.Remove(p.Element);
        onRemoved?.Invoke(p.Element);
    }

    private void Stop()
    {
        if (!running) return;
        running = false;
        CompositionTarget.Rendering -= OnRendering;
    }
}
