using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace JesusNations.Screens.Windows;

/// The click-through test: JNS_UITEST=<report.json> with CUESCREENS_LIBRARY=<throwaway folder>. Once the main
/// window is up it presses every button, toggle, check box and menu item it can see, picks every tab and every
/// entry of every list and drop-down, types into empty fields, and does the same in each window that opens,
/// closing it when done. Question boxes and file pickers get No or Cancel, so nothing is deleted or overwritten.
/// The keyboard shortcuts run last. Any fault, from a control or from the app's own fault handler, is written to
/// the report with the control that caused it; then the app quits.
public static class UiTest
{
    public static bool Running { get; private set; }

    private sealed class Seen
    {
        public readonly HashSet<string> Done = new();
        public readonly HashSet<string> Tabs = new();
        public int Actions, Round;
    }

    private static string reportPath = "";
    private static readonly Dictionary<Window, Seen> windows = new();
    private static readonly List<Window> order = new();
    private static readonly Queue<(MenuItem item, string where)> menuItems = new();
    private static readonly List<string> faults = new(), log = new();
    private static string current = "";
    private static int clicked, keysDone, idle;
    private static bool pending;
    private static DateTime started;
    private static DispatcherTimer? timer;

    // Words on buttons that close their window: pressed after everything else in it, Done before Cancel.
    private static readonly string[] Closers = { "Done", "OK", "Close", "Make the service", "Cancel" };
    // Never pressed: it opens a web page to sign up.
    private static readonly string[] Skip = { "Get a key" };

    public static void StartIfAsked(MainWindow main)
    {
        reportPath = Environment.GetEnvironmentVariable("JNS_UITEST") ?? "";
        if (reportPath == "") return;
        Running = true;
        started = DateTime.Now;
        Application.Current.DispatcherUnhandledException += (_, e) =>
            faults.Add($"{current}: {e.Exception.GetType().Name}: {e.Exception.Message}");
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is ContextMenu m)
                foreach (var i in m.Items.OfType<MenuItem>().Where(i => i.IsEnabled))
                    menuItems.Enqueue((i, $"{current} > menu \"{Text(i.Header)}\""));
        }));
        timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
        timer.Tick += (_, _) => Tick(main);
        // MIDI and NDI first, then the click-through once the main window has filled in.
        main.Dispatcher.BeginInvoke(async () =>
        {
            try { await DeviceChecks(); }
            catch (Exception ex) { faults.Add($"device checks: {ex.GetType().Name}: {ex.Message}"); }
            timer.Start();
        }, DispatcherPriority.ApplicationIdle);
    }

    private static readonly List<string> devices = new();

    /// Windows' built-in synth plays through the sound card, and fails to open (error 1) on a machine with none,
    /// as a test server has; that is the machine, not the app.
    private static bool NoSoundDevice(string port, string message) =>
        port.Contains("GS Wavetable", StringComparison.OrdinalIgnoreCase) && message.Contains("error 1;");

    /// MIDI out through every port this PC has (a Windows PC always has its built-in synth), and NDI sent from
    /// this app and received back by it, through the NDI runtime, when the runtime is installed.
    /// JNS_UITEST_NDI=1 makes a missing runtime a fault (the test machine installs it first).
    private static async Task DeviceChecks()
    {
        var outs = App.Midi.Destinations;
        var ins = WinMidi.Sources();
        devices.Add($"MIDI inputs: {(ins.Count > 0 ? string.Join(", ", ins) : "none")}");
        devices.Add($"MIDI outputs: {(outs.Count > 0 ? string.Join(", ", outs) : "none")}");
        foreach (var o in outs)
        {
            try
            {
                App.Midi.Send(o, 0x90, 60, 1);
                await Task.Delay(50);
                App.Midi.Send(o, 0x80, 60, 0);
                devices.Add($"MIDI out to {o}: sent");
            }
            catch (Exception ex) when (NoSoundDevice(o, ex.Message)) { devices.Add($"MIDI out to {o}: not tested, {ex.Message}"); }
            catch (Exception ex) { faults.Add($"MIDI out to {o}: {ex.Message}"); }
        }
        // A slide action's MIDI send goes the same way, by name.
        if (outs.Count > 0)
        {
            var logs = new List<string>();
            var o = new JesusNations.Screens.Core.Outbound { Midi = App.Midi, Log = logs.Add };
            await o.Send(new JesusNations.Screens.Core.LiveAction("sendMIDI", new System.Text.Json.Nodes.JsonObject
            {
                ["port"] = outs[0], ["kind"] = "noteOn", ["channel"] = 1, ["number"] = 62, ["value"] = 1,
            }));
            await Task.Delay(300);
            if (logs.Any(l => l.Contains("MIDI")) && NoSoundDevice(outs[0], string.Join("; ", logs))) devices.Add($"A slide's MIDI send to {outs[0]}: not tested, {string.Join("; ", logs)}");
            else if (logs.Any(l => l.Contains("MIDI"))) faults.Add($"A MIDI send from a slide: {string.Join("; ", logs)}");
            else devices.Add($"A slide's MIDI send to {outs[0]}: sent");
        }

        var required = Environment.GetEnvironmentVariable("JNS_UITEST_NDI") == "1";
        if (NdiLib.Runtime is not { } runtime)
        {
            devices.Add("NDI: the runtime isn't installed, so NDI wasn't tested");
            if (required) faults.Add("NDI: the runtime isn't installed");
            return;
        }
        devices.Add($"NDI runtime: {runtime}");
        // A red picture sent the way an NDI screen sends, found on the network, and received back.
        var name = $"UI Test {Environment.ProcessId}";
        var picture = new Border { Width = 64, Height = 36, Background = Brushes.Red };
        var holder = new Window { Width = 64, Height = 36, Left = -2000, Top = -2000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Content = picture, Title = "NDI test picture" };
        holder.Show();
        using var sender = new NdiSender(picture, name, 64, 36, alpha: false);
        if (!sender.Running) { faults.Add("NDI: the sender could not start"); holder.Close(); return; }
        var result = await Task.Run(() =>
        {
            string? found = null;
            for (var i = 0; i < 10 && found is null; i++) found = NdiLib.Sources(1000).FirstOrDefault(s => s.Contains(name));
            if (found is null) return "NDI: this app's source wasn't found on the network";
            var recv = NdiLib.RecvOpen(found);
            try
            {
                for (var i = 0; i < 50; i++)
                {
                    if (!NdiLib.RecvFrame(recv, 200, out var f)) continue;
                    var px = new byte[4];
                    Marshal.Copy(f.Data + (f.YRes / 2) * f.Stride + (f.XRes / 2) * 4, px, 0, 4);
                    var size = $"{f.XRes}x{f.YRes}";
                    NdiLib.RecvFree(recv, ref f);
                    return px[2] > 200 && px[1] < 60 && px[0] < 60 && size == "64x36"
                        ? $"ok: {found} received at {size}, red as sent"
                        : $"NDI: {found} came back {size} with colour B{px[0]} G{px[1]} R{px[2]}, not red 64x36";
                }
                return "NDI: no picture arrived from this app's source";
            }
            finally { NdiLib.RecvClose(recv); }
        });
        holder.Close();
        if (result.StartsWith("ok: ")) devices.Add("NDI " + result[4..]); else faults.Add(result);

        // A screen set to NDI, as Set up screens does it: its source comes up named for the screen, at the
        // screen's size, with the live slide's words drawn (not a black picture), and goes when it's set back.
        if (App.Library.Show.Screens.FirstOrDefault(sc => sc.Role == JesusNations.Screens.Core.ScreenRole.Audience) is not { } screen) return;
        var was = App.Settings.OutputFor(screen.Id);
        App.Settings.Outputs[screen.Id] = JesusNations.Screens.Core.NdiNames.Target;
        try
        {
            App.Outputs.Apply();
            if (App.Outputs.Problem is { } problem) { faults.Add($"NDI screen: {problem}"); return; }
            var song = App.Library.Presentations.FirstOrDefault(p => p.Groups.Any(g => g.Slides.Count > 0));
            if (song is not null) App.Live.Fire(song, 0);
            var outputName = JesusNations.Screens.Core.NdiNames.OutputName(screen);
            var check = await Task.Run(() =>
            {
                string? found = null;
                for (var i = 0; i < 10 && found is null; i++) found = NdiLib.Sources(1000).FirstOrDefault(x => x.EndsWith($"({outputName})"));
                if (found is null) return $"NDI screen: \"{outputName}\" wasn't found on the network";
                var recv = NdiLib.RecvOpen(found);
                try
                {
                    for (var i = 0; i < 50; i++)
                    {
                        if (!NdiLib.RecvFrame(recv, 200, out var f)) continue;
                        var bytes = new byte[f.Stride * f.YRes];
                        Marshal.Copy(f.Data, bytes, 0, bytes.Length);
                        var size = $"{f.XRes}x{f.YRes}";
                        NdiLib.RecvFree(recv, ref f);
                        var lit = 0;
                        for (var k = 0; k + 3 < bytes.Length; k += 4 * 97) if (bytes[k] > 64 || bytes[k + 1] > 64 || bytes[k + 2] > 64) lit++;
                        if (song is not null && lit == 0) continue;   // the first frame can come before the slide is drawn
                        return size == $"{screen.Width}x{screen.Height}"
                            ? $"ok: {found} at {size}" + (song is null ? "" : $", the slide drawn ({lit} lit samples)")
                            : $"NDI screen: {found} came at {size}, not {screen.Width}x{screen.Height}";
                    }
                    return $"NDI screen: no picture with the slide on it came from {found}";
                }
                finally { NdiLib.RecvClose(recv); }
            });
            if (check.StartsWith("ok: ")) devices.Add("NDI screen " + check[4..]); else faults.Add(check);
        }
        finally
        {
            App.Settings.Outputs[screen.Id] = was;
            App.Outputs.Apply();
            App.Live.ClearAll();
        }
    }

    private static void Tick(MainWindow main)
    {
        if (pending) return;
        if (DateTime.Now - started > TimeSpan.FromMinutes(20)) { faults.Add("The click-through ran out of time"); Finish(); return; }
        if (DismissDialogs()) return;

        if (menuItems.Count > 0)
        {
            var (item, where) = menuItems.Dequeue();
            Do(where, () => { Invoke(item, "OnClick"); clicked++; });
            return;
        }

        // The newest window still open is worked on first; a window that opened from it comes back to it after.
        foreach (var w in Application.Current.Windows.OfType<Window>())
            if (!windows.ContainsKey(w) && w is not OutputWindow && w.IsVisible) { windows[w] = new Seen(); order.Add(w); log.Add($"opened {Name(w)}"); }
        var top = order.LastOrDefault(w => w.IsVisible);
        foreach (var gone in order.Where(w => !w.IsVisible && w != top).ToList()) order.Remove(gone);
        if (top is null) { Finish(); return; }

        var seen = windows[top];
        // A picture of each window as it first appears (one tick in, once it has laid out), for checking the look.
        if (seen.Actions == 1) Shot(top, "open");
        if (seen.Actions++ > 600) { faults.Add($"{Name(top)}: more than 600 presses, stopped (a list that keeps growing?)"); Close(top, main); return; }

        // Everything in view, then every tab (three rounds, for what a press on one tab adds to another), then the
        // buttons that close the window.
        var step = NextControl(top, seen, closers: false);
        if (step is null && NextTab(top, seen) is { } tab) step = ($"tab {Text(tab.Header)} round {seen.Round}", () => tab.IsSelected = true);
        step ??= NextControl(top, seen, closers: true);
        if (step is { } next)
        {
            idle = 0;
            var (key, action) = next;
            seen.Done.Add(key);
            Do($"{Name(top)} > {key}", action);
            return;
        }
        // Nothing left to press: let it settle once, in case the last press added controls, then move on.
        if (idle++ < 3) return;
        idle = 0;
        if (top == main)
        {
            if (keysDone == 0) Shot(main, "done");
            if (keysDone < Keys.Length) { var k = Keys[keysDone++]; Do($"key {k}", () => Press(main, k)); return; }
            Finish();
            return;
        }
        Close(top, main);
    }

    private static readonly Key[] Keys =
        { Key.Right, Key.Space, Key.PageDown, Key.Left, Key.PageUp, Key.F2, Key.F3, Key.F4, Key.F1, Key.F12, Key.F12 };

    private static void Close(Window w, MainWindow main)
    {
        log.Add($"closing {Name(w)} after {windows[w].Done.Count} controls");
        Shot(w, "done");
        order.Remove(w);
        if (w == main) return;
        Do($"close {Name(w)}", w.Close);
    }

    /// Runs one press after this tick returns: a press that opens a dialog waits there, and the timer keeps
    /// ticking inside the dialog's own loop to work on it.
    private static void Do(string where, Action a)
    {
        pending = true;
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            pending = false;
            current = where;
            try { a(); }
            catch (Exception ex)
            {
                var e = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
                faults.Add($"{where}: {e.GetType().Name}: {e.Message}");
            }
        }, DispatcherPriority.Input);
    }

    /// The next control in the window not yet used, in reading order, with the window's closing buttons last.
    private static (string key, Action action)? NextControl(Window w, Seen seen, bool closers)
    {
        var all = new List<(string key, Action action, int rank)>();
        var counts = new Dictionary<string, int>();
        foreach (var el in Walk(w))
        {
            if (el is not FrameworkElement fe || !fe.IsVisible || !fe.IsEnabled) continue;
            string? kind = null, label = null;
            Action? action = null;
            switch (el)
            {
                case MenuItem: continue;
                case ComboBox cb when cb.Items.Count > 0:
                    kind = "list"; label = Label(cb);
                    action = () => { var was = cb.SelectedIndex; for (var i = 0; i < Math.Min(cb.Items.Count, 25); i++) cb.SelectedIndex = i; cb.SelectedIndex = was < 0 ? 0 : was; clicked++; };
                    break;
                case ListBox lb when lb.Items.Count > 0:
                    kind = "items"; label = Label(lb);
                    action = () => { for (var i = 0; i < Math.Min(lb.Items.Count, 25); i++) { lb.SelectedIndex = i; lb.ScrollIntoView(lb.SelectedItem); } clicked++; };
                    break;
                case TextBox tb when !tb.IsReadOnly && tb.Text.Length == 0:
                    kind = "field"; label = Label(tb);
                    // A reference where one is asked for, so the window's buttons have something to work on.
                    var words = w is BibleWindow ? "John 3:16" : "1";
                    action = () => { tb.Focus(); tb.Text = words; clicked++; };
                    break;
                case FrameworkElement tile when VisualTreeHelper.GetParent(tile) is Panel { Name: "SlideGrid" }:
                    kind = "slide"; label = (VisualTreeHelper.GetParent(tile) as Panel)!.Children.IndexOf(tile).ToString();
                    if (int.Parse(label) >= 30) continue;
                    action = () =>
                    {
                        tile.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                        clicked++;
                    };
                    break;
                case ButtonBase b when b.GetType() != typeof(RepeatButton) && b.TemplatedParent is not ComboBox && b.TemplatedParent is not ScrollBar:
                    var content = Text(b.Content);
                    if (Skip.Contains(content)) continue;
                    kind = b is ToggleButton ? "toggle" : "button"; label = content.Length > 0 ? content : Label(b);
                    action = () => { Invoke(b, "OnClick"); clicked++; };
                    break;
            }
            if (kind is null || action is null) continue;
            var key = $"{kind} \"{label}\"";
            counts[key] = counts.GetValueOrDefault(key) + 1;
            if (counts[key] > 1) key += $" #{counts[key]}";
            var rank = Array.IndexOf(Closers, label);
            all.Add((key, action, rank < 0 ? -1 : rank));
        }
        var next = all.Where(c => !seen.Done.Contains(c.key) && (c.rank >= 0) == closers).OrderBy(c => c.rank).FirstOrDefault();
        return next.key is null ? null : (next.key, next.action);
    }

    private static TabItem? NextTab(Window w, Seen seen)
    {
        while (seen.Round < 3)
        {
            var tabs = Walk(w).OfType<TabControl>().SelectMany(t => t.Items.OfType<TabItem>()).Where(i => i.IsEnabled).ToList();
            if (tabs.Count == 0) return null;
            foreach (var item in tabs)
                if (seen.Tabs.Add($"{seen.Round} {Text(item.Header)}")) return item;
            seen.Round++;
        }
        return null;
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        var list = new List<DependencyObject>();
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            list.Add(d);
            var n = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0;
            for (var i = n - 1; i >= 0; i--) stack.Push(VisualTreeHelper.GetChild(d, i));
        }
        return list;
    }

    private static void Press(Window w, Key key)
    {
        var source = PresentationSource.FromVisual(w);
        if (source is null) return;
        w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
        clicked++;
    }

    private static void Invoke(object target, string method)
    {
        for (var t = target.GetType(); t is not null; t = t.BaseType)
            if (t.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null) is { } m)
            {
                m.Invoke(target, null);
                return;
            }
    }

    private static string Name(Window w) => string.IsNullOrWhiteSpace(w.Title) ? w.GetType().Name : w.Title;

    private static string Label(FrameworkElement e) =>
        e.ToolTip is string tip ? tip : !string.IsNullOrEmpty(e.Name) ? e.Name : AutomationText(e);

    private static string AutomationText(FrameworkElement e)
    {
        var n = System.Windows.Automation.AutomationProperties.GetName(e);
        return string.IsNullOrEmpty(n) ? e.GetType().Name : n;
    }

    private static string Text(object? content) => content switch
    {
        null => "",
        string s => s,
        TextBlock t => t.Text,
        Panel p => string.Join(" ", p.Children.OfType<object>().Select(Text).Where(x => x.Length > 0)),
        ContentControl c => Text(c.Content),
        _ => "",
    };

    private static int shots;

    /// Saves the window as a PNG next to the report (in a "screens" folder), so the look can be checked
    /// on a machine nobody is sitting at. A failure here is logged, never a fault.
    private static void Shot(Window w, string when)
    {
        try
        {
            // The window's own top visual covers its whole client area, margins and background included.
            if (VisualTreeHelper.GetChildrenCount(w) == 0 || VisualTreeHelper.GetChild(w, 0) is not FrameworkElement root
                || root.ActualWidth < 1 || root.ActualHeight < 1) return;
            var dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(reportPath)) ?? ".", "screens");
            Directory.CreateDirectory(dir);
            var dpi = VisualTreeHelper.GetDpi(root);
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            var area = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(w.Background ?? Brushes.Black, null, area);
                dc.DrawRectangle(new VisualBrush(root) { Viewbox = area, ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill }, null, area);
            }
            bmp.Render(dv);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            var safe = string.Concat(Name(w).Select(c => char.IsLetterOrDigit(c) ? c : '-'));
            using var f = File.Create(Path.Combine(dir, $"{++shots:00}-{safe}-{when}.png"));
            enc.Save(f);
        }
        catch (Exception ex) { log.Add($"screenshot of {Name(w)} failed: {ex.Message}"); }
    }

    private static void Finish()
    {
        timer?.Stop();
        log.Add($"finished in {(DateTime.Now - started).TotalSeconds:0} s");
        var report = new
        {
            clicked,
            windows = windows.Count,
            faults,
            devices,
            log,
            controls = windows.ToDictionary(kv => $"{Name(kv.Key)} ({kv.Key.GetHashCode()})", kv => kv.Value.Done.OrderBy(x => x).ToList()),
        };
        File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Application.Current.Shutdown();
    }

    // MARK: Question boxes and file pickers

    private const uint WM_COMMAND = 0x0111, BM_CLICK = 0x00F5;
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint threadId, EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder s, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder s, int max);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    /// Answers any Windows dialog on this thread (a message box, a file or folder picker): Cancel, else No,
    /// else OK. Its words go in the log.
    private static bool DismissDialogs()
    {
        var found = false;
        EnumThreadWindows(GetCurrentThreadId(), (hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || ClassOf(hwnd) != "#32770") return true;
            var buttons = new Dictionary<string, IntPtr>();
            var words = new List<string>();
            EnumChildWindows(hwnd, (c, _) =>
            {
                var t = TextOf(c).Replace("&", "");
                if (ClassOf(c) == "Button") buttons[t] = c; else if (t.Length > 0) words.Add(t);
                return true;
            }, IntPtr.Zero);
            var pick = new[] { "Cancel", "No", "OK" }.FirstOrDefault(buttons.ContainsKey);
            log.Add($"{current}: dialog \"{TextOf(hwnd)}\" ({string.Join(" / ", buttons.Keys)}): {string.Join(" ", words)} -> {pick ?? "close"}");
            if (pick is not null) PostMessage(buttons[pick], BM_CLICK, IntPtr.Zero, IntPtr.Zero);
            else PostMessage(hwnd, WM_COMMAND, (IntPtr)2, IntPtr.Zero); // IDCANCEL
            found = true;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static string ClassOf(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
    private static string TextOf(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
}
