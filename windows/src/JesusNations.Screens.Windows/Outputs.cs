using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// One screen's output: borderless over a whole display, or an ordinary window to try things with.
public sealed class OutputWindow : Window
{
    public Guid ScreenId { get; }
    public string Target { get; private set; }
    private readonly AudienceView? audience;
    private readonly StageView? stage;
    private readonly NdiSender? ndi;

    public OutputWindow(ScreenConfig screen, string target, Library lib, Live live, SlideRenderer renderer)
    {
        ScreenId = screen.Id;
        Target = target;
        Title = $"{screen.Name} — Jesus Nations Screens";
        Background = Brushes.Black;
        ShowActivated = false;
        ShowInTaskbar = target == "window";
        Cursor = target == "window" ? Cursors.Arrow : Cursors.None;
        if (screen.Role == ScreenRole.Stage) Content = stage = new StageView(lib, live, renderer, screen.Id);
        else Content = audience = new AudienceView(lib, live, renderer, playsVideo: true, screen.Id);

        if (NdiNames.IsTarget(target))
        {
            // Sent over NDI, not shown: drawn at the screen's size in a window kept off every display.
            var alpha = target == NdiNames.TargetAlpha;
            var view = (FrameworkElement)Content;
            // Out of the window first: a view can be the child of one parent only.
            Content = null;
            view.Width = screen.Width;
            view.Height = screen.Height;
            if (alpha) { Background = Brushes.Transparent; if (audience is not null) audience.Background = Brushes.Transparent; if (stage is not null) stage.Background = Brushes.Transparent; }
            Content = new System.Windows.Controls.Canvas { Children = { view } };
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -32000; Top = -32000; Width = 16; Height = 16;
            ndi = new NdiSender(view, NdiNames.OutputName(screen), screen.Width, screen.Height, alpha);
            Closed += (_, _) => ndi.Dispose();
        }
        else if (target == "window")
        {
            Width = 960;
            Height = 540 + SystemParameters.WindowCaptionHeight;
            WindowStyle = WindowStyle.SingleBorderWindow;
        }
        else
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SourceInitialized += (_, _) => Place();
        }
    }

    /// Covers its display exactly, in physical pixels.
    public void Place()
    {
        if (ndi is null && Displays.Find(Target) is { } d) Displays.Cover(this, d);
    }

    public void Update()
    {
        audience?.Update();
        stage?.Update();
    }
}

/// Keeps one output window open for each screen that has somewhere to go on this PC, and closes the rest.
public sealed class OutputManager
{
    private readonly Library lib;
    private readonly Live live;
    private readonly SlideRenderer renderer;
    private readonly LocalSettings settings;
    private readonly Dictionary<Guid, OutputWindow> windows = new();

    /// Off takes every output down at once (the operator's safety switch); on puts them back.
    public bool Enabled { get; private set; } = true;
    /// Why an output couldn't start (NDI not installed), for Setup to show; null when all is well.
    public string? Problem { get; private set; }

    public OutputManager(Library library, Live live, SlideRenderer renderer, LocalSettings settings)
    {
        lib = library;
        this.live = live;
        this.renderer = renderer;
        this.settings = settings;
        live.Changed += () => { foreach (var w in windows.Values) w.Update(); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) =>
            Application.Current.Dispatcher.BeginInvoke(Apply);
    }

    public void SetEnabled(bool on)
    {
        Enabled = on;
        Apply();
    }

    /// Opens, moves and closes windows to match the screens and this PC's choices. A display that has gone (a
    /// projector switched off) closes its window; it comes back when the display does.
    public void Apply()
    {
        var wanted = new Dictionary<Guid, (ScreenConfig Screen, string Target)>();
        Problem = null;
        if (Enabled)
            foreach (var s in lib.Show.Screens.Where(s => s.Enabled))
            {
                var t = settings.OutputFor(s.Id);
                if (NdiNames.IsTarget(t) && NdiLib.Runtime is null) { Problem = NdiLib.Missing; continue; }
                if (t == "window" || NdiNames.IsTarget(t) || (t != "none" && Displays.Find(t) is not null)) wanted[s.Id] = (s, t);
            }

        foreach (var (id, w) in windows.ToList())
            if (!wanted.TryGetValue(id, out var want) || want.Target != w.Target)
            {
                windows.Remove(id);
                w.Close();
            }

        foreach (var (id, (screen, target)) in wanted)
        {
            if (windows.TryGetValue(id, out var existing)) { existing.Place(); continue; }
            var w = new OutputWindow(screen, target, lib, live, renderer);
            windows[id] = w;
            w.Closed += (_, _) => { if (windows.TryGetValue(id, out var cur) && cur == w) windows.Remove(id); };
            w.Show();
        }
    }

    public void CloseAll()
    {
        foreach (var w in windows.Values.ToList()) w.Close();
        windows.Clear();
    }

    /// The display the operator window is on, so Setup can warn before an output covers it.
    public static string? OperatorDisplay(Window main) => Displays.DeviceNameOf(main);
}
