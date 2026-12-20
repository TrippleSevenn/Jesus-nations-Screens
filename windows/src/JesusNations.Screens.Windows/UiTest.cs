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
        public int Actions;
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
        // Give the main window a moment to fill in before the first press.
        main.Dispatcher.BeginInvoke(() => timer.Start(), DispatcherPriority.ApplicationIdle);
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
        if (seen.Actions++ > 600) { faults.Add($"{Name(top)}: more than 600 presses, stopped (a list that keeps growing?)"); Close(top, main); return; }

        if (NextControl(top, seen) is { } next)
        {
            idle = 0;
            var (key, action) = next;
            seen.Done.Add(key);
            Do($"{Name(top)} > {key}", action);
            return;
        }
        if (NextTab(top, seen) is { } tab)
        {
            Do($"{Name(top)} > tab {Text(tab.Header)}", () => tab.IsSelected = true);
            return;
        }
        // Nothing left to press: let it settle once, in case the last press added controls, then move on.
        if (idle++ < 3) return;
        idle = 0;
        if (top == main)
        {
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
    private static (string key, Action action)? NextControl(Window w, Seen seen)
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
                    action = () => { tb.Focus(); tb.Text = "1"; clicked++; };
                    break;
                case ButtonBase b when b.GetType() != typeof(RepeatButton) && b.TemplatedParent is not ComboBox && b.TemplatedParent is not ScrollBar:
                    var words = Text(b.Content);
                    if (Skip.Contains(words)) continue;
                    kind = b is ToggleButton ? "toggle" : "button"; label = words.Length > 0 ? words : Label(b);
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
        var next = all.Where(c => !seen.Done.Contains(c.key)).OrderBy(c => c.rank).FirstOrDefault();
        return next.key is null ? null : (next.key, next.action);
    }

    private static TabItem? NextTab(Window w, Seen seen)
    {
        foreach (var t in Walk(w).OfType<TabControl>())
            foreach (var item in t.Items.OfType<TabItem>())
            {
                var key = Text(item.Header);
                if (item.IsEnabled && seen.Tabs.Add(key) && !item.IsSelected) return item;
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

    private static void Finish()
    {
        timer?.Stop();
        log.Add($"finished in {(DateTime.Now - started).TotalSeconds:0} s");
        var report = new
        {
            clicked,
            windows = windows.Count,
            faults,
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
