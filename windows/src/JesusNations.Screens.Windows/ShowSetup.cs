using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// Making and changing timers, macros, messages, overlays and looks. Each is kept in the library as the Mac keeps it,
/// so a show set up on either computer runs on the other. Every change is saved as it is made.
public sealed class ShowSetupWindow : Window
{
    private static Library Lib => App.Library;
    private static ShowConfig ShowCfg => App.Library.Show;

    public ShowSetupWindow(string? tab = null)
    {
        Title = "Timers, macros, messages, overlays and looks";
        Width = 860;
        Height = 600;
        Background = Ui.Res("Panel");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var tabs = new TabControl { Margin = new Thickness(10) };
        tabs.Items.Add(new TabItem { Header = "Timers", Content = new Section(ShowEdits.Timers, "Timer", TimerDetail, () => ShowEdits.NewTimer(ShowEdits.FreeName(ShowCfg, ShowEdits.Timers, "Countdown"))) });
        tabs.Items.Add(new TabItem { Header = "Macros", Content = new Section(ShowEdits.Macros, "Macro", MacroDetail, () => ShowEdits.NewMacro(ShowEdits.FreeName(ShowCfg, ShowEdits.Macros, "Macro"))) });
        tabs.Items.Add(new TabItem { Header = "Messages", Content = new Section(ShowEdits.Messages, "Message", MessageDetail, () => ShowEdits.NewMessage(ShowEdits.FreeName(ShowCfg, ShowEdits.Messages, "Message"), "{Message}")) });
        tabs.Items.Add(new TabItem { Header = "Overlays", Content = new Section(ShowEdits.Props, "Overlay", PropDetail, () => ShowEdits.NewProp(ShowEdits.FreeName(ShowCfg, ShowEdits.Props, "Overlay"), "Words")) });
        tabs.Items.Add(new TabItem { Header = "Looks", Content = new Section(ShowEdits.Looks, "Look", LookDetail, () => ShowEdits.NewLook(ShowEdits.FreeName(ShowCfg, ShowEdits.Looks, "Look"))) });
        foreach (TabItem t in tabs.Items) if ((string)t.Header == tab) tabs.SelectedItem = t;
        var done = new Button { Content = "Done", IsDefault = true, IsCancel = true, MinWidth = 90 };
        done.Click += (_, _) => Close();
        var panel = new DockPanel();
        var bottom = Ui.Buttons(done);
        bottom.Margin = new Thickness(10, 0, 10, 10);
        DockPanel.SetDock(bottom, Dock.Bottom);
        panel.Children.Add(bottom);
        panel.Children.Add(tabs);
        Content = panel;
    }

    private static void Changed() => Lib.MarkShowChanged();

    /// A list of one kind with New, Up, Down and Delete, and the chosen one's details beside it.
    private sealed class Section : DockPanel
    {
        private readonly string key;
        private readonly ListBox list = new() { Width = 220 };
        private readonly ContentControl detail = new() { Margin = new Thickness(14, 0, 0, 0) };
        private readonly Func<JsonObject, Action, UIElement> makeDetail;

        public Section(string key, string noun, Func<JsonObject, Action, UIElement> makeDetail, Func<JsonObject> make)
        {
            this.key = key;
            this.makeDetail = makeDetail;
            Margin = new Thickness(8);
            var add = new Button { Content = "New", ToolTip = $"A new {noun.ToLowerInvariant()}" };
            var up = new Button { Content = "↑", ToolTip = "Move up" };
            var down = new Button { Content = "↓", ToolTip = "Move down" };
            var delete = new Button { Content = "Delete" };
            add.Click += (_, _) =>
            {
                var o = ShowEdits.Add(ShowCfg, key, make());
                Changed();
                Fill(o.Id("id"));
            };
            up.Click += (_, _) => { if (Selected is { } id && ShowEdits.Move(ShowCfg, key, id, -1)) { Changed(); Fill(id); } };
            down.Click += (_, _) => { if (Selected is { } id && ShowEdits.Move(ShowCfg, key, id, +1)) { Changed(); Fill(id); } };
            delete.Click += (_, _) =>
            {
                if (Selected is not { } id || ShowEdits.Find(ShowCfg, key, id) is not { } o) return;
                if (MessageBox.Show(Window.GetWindow(this), $"Delete {o.Str("name", noun)}? Steps and buttons that use it will do nothing.",
                        "Delete", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                ShowEdits.Remove(ShowCfg, key, id);
                Changed();
                Fill(null);
            };
            var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var b in new[] { add, up, down, delete }) buttons.Children.Add(b);
            var left = new DockPanel();
            DockPanel.SetDock(buttons, Dock.Bottom);
            left.Children.Add(buttons);
            left.Children.Add(list);
            DockPanel.SetDock(left, Dock.Left);
            Children.Add(left);
            Children.Add(new ScrollViewer { Content = detail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            list.SelectionChanged += (_, _) => ShowDetail();
            Fill(null);
        }

        private Guid? Selected => (list.SelectedItem as ListBoxItem)?.Tag as Guid?;

        private void Fill(Guid? select)
        {
            list.Items.Clear();
            foreach (var o in (ShowCfg.Json[key] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
                list.Items.Add(new ListBoxItem { Content = o.Str("name", ""), Tag = o.Id("id") });
            var i = list.Items.Cast<ListBoxItem>().ToList().FindIndex(x => (Guid?)x.Tag == select);
            list.SelectedIndex = i >= 0 ? i : list.Items.Count > 0 ? 0 : -1;
            ShowDetail();
        }

        private void ShowDetail()
        {
            detail.Content = Selected is { } id && ShowEdits.Find(ShowCfg, key, id) is { } o
                ? makeDetail(o, () => { if (list.SelectedItem is ListBoxItem item) item.Content = o.Str("name", ""); })
                : new TextBlock { Text = "Nothing here yet. Click New to make one.", Foreground = Ui.Res("InkSubtle") };
        }
    }

    // Fields

    private static StackPanel Panel() => new();

    private static TextBox NameBox(StackPanel p, JsonObject o, Action renamed)
    {
        p.Children.Add(Ui.Label("Name", 0));
        var box = new TextBox { Text = o.Str("name", "") };
        box.LostFocus += (_, _) =>
        {
            var name = box.Text.Trim();
            if (name.Length == 0) { box.Text = o.Str("name", ""); return; }
            if (name == o.Str("name", "")) return;
            o["name"] = name;
            Changed();
            renamed();
        };
        p.Children.Add(box);
        return box;
    }

    private static TextBox Field(StackPanel p, string label, string text, Func<string, bool> apply, string? tip = null)
    {
        p.Children.Add(Ui.Label(label));
        var box = new TextBox { Text = text, ToolTip = tip };
        var last = text;
        box.LostFocus += (_, _) =>
        {
            if (box.Text == last) return;
            if (apply(box.Text)) { last = box.Text; Changed(); }
            else box.Text = last;
        };
        p.Children.Add(box);
        return box;
    }

    private static CheckBox Check(StackPanel p, string label, bool on, Action<bool> apply, string? tip = null)
    {
        var c = new CheckBox { Content = label, IsChecked = on, ToolTip = tip, Margin = new Thickness(0, 10, 0, 0) };
        c.Click += (_, _) => { apply(c.IsChecked == true); Changed(); };
        p.Children.Add(c);
        return c;
    }

    private static string Clock(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// "5", "5:00", "1:30:00" as seconds (a bare number is minutes).
    private static double? ParseClock(string s)
    {
        var parts = s.Trim().Split(':');
        if (parts.Length == 1) return double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m >= 0 ? m * 60 : null;
        double total = 0;
        foreach (var part in parts)
        {
            if (!int.TryParse(part, out var n) || n < 0) return null;
            total = total * 60 + n;
        }
        return total;
    }

    // Timers

    private static UIElement TimerDetail(JsonObject o, Action renamed)
    {
        var p = Panel();
        NameBox(p, o, renamed);
        p.Children.Add(Ui.Label("Counts"));
        var kinds = new (string Value, string Title)[]
        {
            ("countdown", "Down from a length of time"), ("countdownToTime", "Down to a time of day"),
            ("elapsed", "Up from zero"), ("toNextService", "Down to the next service"),
        };
        var kind = new ComboBox();
        foreach (var k in kinds) kind.Items.Add(new ComboBoxItem { Content = k.Title, Tag = k.Value });
        kind.SelectedIndex = Math.Max(0, Array.FindIndex(kinds, k => k.Value == o.Str("kind", "countdown")));
        p.Children.Add(kind);
        var length = Field(p, "Length (minutes, or m:ss)", Clock(o.Num("duration", 300)), s =>
        {
            if (ParseClock(s) is not { } secs || secs <= 0) return false;
            o["duration"] = secs;
            return true;
        });
        var def = new TimerDef(o);
        var target = Field(p, "Time of day (such as 10:30 or 18:00)", DateTime.Today.Add(def.TargetTimeOfDay).ToString("HH:mm"), s =>
        {
            if (!TimeSpan.TryParseExact(s.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out var tod)) return false;
            o["target"] = ShowEdits.Iso8601(DateTime.Today.Add(tod));
            return true;
        });
        void ShowFields()
        {
            var k = (string)((ComboBoxItem)kind.SelectedItem).Tag;
            length.IsEnabled = k == "countdown";
            target.IsEnabled = k == "countdownToTime";
        }
        kind.SelectionChanged += (_, _) => { o["kind"] = (string)((ComboBoxItem)kind.SelectedItem).Tag; Changed(); ShowFields(); };
        ShowFields();
        Check(p, "Keep counting past zero", o.Bool("allowsOverrun", true), v => o["allowsOverrun"] = v,
            "Off: it stops at zero. On: it goes on, in red on stage screens.");
        var cues = (o["cues"] as JsonArray)?.Count ?? 0;
        if (cues > 0) p.Children.Add(Ui.Label($"{cues} cue{(cues == 1 ? "" : "s")} set on the Mac run as the timer passes them.", 12));
        return p;
    }

    // Macros

    private static UIElement MacroDetail(JsonObject o, Action renamed)
    {
        var p = Panel();
        NameBox(p, o, renamed);
        Check(p, "A moment of the service (its button stays lit until another moment runs)", o.Bool("moment", false), v => o["moment"] = v);
        p.Children.Add(Ui.Label("Steps, in order", 12));
        var steps = new ListBox { Height = 200 };
        var actions = o["actions"] as JsonArray ?? (JsonArray)(o["actions"] = new JsonArray());
        void FillSteps(int select)
        {
            steps.Items.Clear();
            foreach (var n in actions)
                steps.Items.Add(LiveAction.From(n) is { } a ? ShowEdits.Title(a, Lib) : "(a step this app doesn't know, kept)");
            steps.SelectedIndex = Math.Min(select, steps.Items.Count - 1);
        }
        void StepsChanged(int select)
        {
            o["stepsBy"] = "you";
            Changed();
            FillSteps(select);
        }
        FillSteps(0);
        p.Children.Add(steps);

        var up = new Button { Content = "↑", ToolTip = "Move the step up" };
        var down = new Button { Content = "↓", ToolTip = "Move the step down" };
        var remove = new Button { Content = "Remove step" };
        var run = new Button { Content = "Run it now", ToolTip = "Run the macro on the screens, to try it" };
        void MoveStep(int d)
        {
            var i = steps.SelectedIndex;
            var j = i + d;
            if (i < 0 || j < 0 || j >= actions.Count) return;
            var n = actions[i];
            actions.RemoveAt(i);
            actions.Insert(j, n);
            StepsChanged(j);
        }
        up.Click += (_, _) => MoveStep(-1);
        down.Click += (_, _) => MoveStep(+1);
        remove.Click += (_, _) =>
        {
            if (steps.SelectedIndex < 0) return;
            var i = steps.SelectedIndex;
            actions.RemoveAt(i);
            StepsChanged(i);
        };
        run.Click += (_, _) => App.Live.RunMacro(new Macro(o));
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var b in new[] { up, down, remove, run }) row.Children.Add(b);
        p.Children.Add(row);

        p.Children.Add(Ui.Label("Add a step: type it as you'd say it, such as clear, clear slide, look Stream, " +
                                "overlay Logo, timer Countdown start, stage Wrap up, music Walk-in, wait 5", 12));
        var typed = new TextBox();
        var addTyped = new Button { Content = "Add", IsDefault = false };
        void AddTyped()
        {
            if (typed.Text.Trim().Length == 0) return;
            if (ShowEdits.ParseSteps(typed.Text, Lib, App.Live) is not { } parsed)
            {
                MessageBox.Show(Window.GetWindow(p), $"\"{typed.Text.Trim()}\" isn't a step this app knows.", "Add a step",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var at = steps.SelectedIndex >= 0 ? steps.SelectedIndex + 1 : actions.Count;
            foreach (var a in parsed) actions.Insert(at++, ShowEdits.Store(a));
            typed.Text = "";
            StepsChanged(at - 1);
        }
        addTyped.Click += (_, _) => AddTyped();
        typed.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { AddTyped(); e.Handled = true; } };
        var addRow = new DockPanel();
        DockPanel.SetDock(addTyped, Dock.Right);
        addRow.Children.Add(addTyped);
        addRow.Children.Add(typed);
        p.Children.Add(addRow);

        var send = new Button { Content = "Add a send to other gear…", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        send.Click += (_, _) =>
        {
            if (SendDialog.Ask(Window.GetWindow(p)) is not { } a) return;
            var at = steps.SelectedIndex >= 0 ? steps.SelectedIndex + 1 : actions.Count;
            actions.Insert(at, ShowEdits.Store(a));
            StepsChanged(at);
        };
        p.Children.Add(send);
        return p;
    }

    // Messages

    private static UIElement MessageDetail(JsonObject o, Action renamed)
    {
        var p = Panel();
        NameBox(p, o, renamed);
        Field(p, "Words: put {Name} where the operator types something in; {Name=start} starts it filled in",
            o.Str("template", ""), s =>
            {
                if (s.Trim().Length == 0) return false;
                o["template"] = s;
                return true;
            }, "For example: {Name}, please come to the kids check in");
        p.Children.Add(Ui.Label("Live words fill themselves: {time}, {date}, {day}, {timer:Name}.", 8));
        return p;
    }

    // Overlays

    private static UIElement PropDetail(JsonObject o, Action renamed)
    {
        var p = Panel();
        NameBox(p, o, renamed);
        var texts = (o["elements"] as JsonArray)?.OfType<JsonObject>().Where(e => e.Str("kind", "text") == "text").ToList() ?? new();
        if (texts.Count == 1)
            Field(p, "Words", texts[0].Str("text", ""), s =>
            {
                texts[0]["text"] = s;
                return true;
            });
        else if (texts.Count > 1)
            p.Children.Add(Ui.Label($"Its words are in {texts.Count} boxes; change them in the Mac app.", 8));
        Field(p, "Takes itself down after (seconds; empty stays up)", o.Num("autoClear") is { } s0 and > 0 ? s0.ToString(CultureInfo.InvariantCulture) : "", s =>
        {
            if (s.Trim().Length == 0) { o.Remove("autoClear"); return true; }
            if (!double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var secs) || secs <= 0) return false;
            o["autoClear"] = secs;
            return true;
        });
        return p;
    }

    // Looks

    private static UIElement LookDetail(JsonObject o, Action renamed)
    {
        var p = Panel();
        NameBox(p, o, renamed);
        p.Children.Add(Ui.Label("What each screen shows in this look", 12));
        var look = new Look(o);
        foreach (var screen in ShowCfg.Screens)
        {
            var sc = screen;
            p.Children.Add(new TextBlock { Text = sc.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) });
            var row = new WrapPanel();
            var shown = look.For(sc.Id).Layers.ToHashSet();
            foreach (var layer in Enum.GetValues<Layer>())
            {
                var l = layer;
                var c = new CheckBox { Content = l == Layer.Props ? "Overlays" : l.ToString(), IsChecked = shown.Contains(l), Margin = new Thickness(0, 0, 14, 0) };
                c.Click += (_, _) =>
                {
                    if (c.IsChecked == true) shown.Add(l); else shown.Remove(l);
                    ShowEdits.SetLayers(o, sc.Id, shown);
                    Changed();
                    App.Outputs.Apply();
                };
                row.Children.Add(c);
            }
            p.Children.Add(row);
        }
        return p;
    }
}

/// A send to other gear: MIDI, TCP, UDP, OSC, RossTalk or a web request, as the Mac stores it.
public static class SendDialog
{
    public static LiveAction? Ask(Window owner)
    {
        var w = Ui.Dialog("Add a send", 460, 420);
        w.Owner = owner;
        var kinds = new[] { "OSC", "TCP text", "UDP text", "RossTalk", "Web request (HTTP)", "MIDI" };
        var kind = new ComboBox();
        foreach (var k in kinds) kind.Items.Add(k);
        kind.SelectedIndex = 0;
        var fields = new StackPanel();
        var boxes = new Dictionary<string, TextBox>();
        void Build()
        {
            fields.Children.Clear();
            boxes.Clear();
            void F(string key, string label, string value)
            {
                fields.Children.Add(Ui.Label(label));
                var b = new TextBox { Text = value };
                boxes[key] = b;
                fields.Children.Add(b);
            }
            switch (kind.SelectedIndex)
            {
                case 0: F("host", "Address of the computer or desk", ""); F("port", "Port", "8000"); F("address", "OSC address", "/cue/go"); F("args", "Values, separated by spaces (optional)", ""); break;
                case 1 or 2: F("host", "Address", ""); F("port", "Port", "9000"); F("text", "Text", ""); break;
                case 3: F("host", "Switcher address", ""); F("port", "Port", "7788"); F("command", "Command", "GPI 1"); break;
                case 4: F("method", "Method (GET, POST, PUT)", "GET"); F("url", "Address (http:// or https://)", "http://"); F("body", "Body (optional)", ""); break;
                default: F("port", "MIDI port (empty: every port)", ""); F("kind", "Kind: noteOn, noteOff, controlChange or programChange", "noteOn"); F("channel", "Channel (1 to 16)", "1"); F("number", "Note, controller or program", "60"); F("value", "Velocity or value", "127"); break;
            }
        }
        kind.SelectionChanged += (_, _) => Build();
        Build();
        var ok = new Button { Content = "Add", IsDefault = true, MinWidth = 80 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        LiveAction? result = null;
        ok.Click += (_, _) =>
        {
            string S(string k) => boxes[k].Text.Trim();
            int? I(string k, int min, int max) => int.TryParse(S(k), out var n) && n >= min && n <= max ? n : null;
            result = kind.SelectedIndex switch
            {
                0 when S("host").Length > 0 && I("port", 1, 65535) is { } port => new LiveAction("sendOSC", new JsonObject
                {
                    ["host"] = S("host"), ["port"] = port, ["address"] = S("address").StartsWith('/') ? S("address") : "/" + S("address"),
                    ["args"] = new JsonArray(S("args").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (JsonNode?)x).ToArray()),
                }),
                1 or 2 when S("host").Length > 0 && I("port", 1, 65535) is { } port => new LiveAction(kind.SelectedIndex == 1 ? "sendTCP" : "sendUDP",
                    new JsonObject { ["host"] = S("host"), ["port"] = port, ["text"] = boxes["text"].Text }),
                3 when S("host").Length > 0 && I("port", 1, 65535) is { } port => new LiveAction("sendRossTalk",
                    new JsonObject { ["host"] = S("host"), ["port"] = port, ["command"] = S("command") }),
                4 when Uri.TryCreate(S("url"), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" => new LiveAction("http",
                    new JsonObject { ["method"] = S("method").Length > 0 ? S("method").ToUpperInvariant() : "GET", ["url"] = S("url"), ["body"] = boxes["body"].Text }),
                5 when S("kind") is "noteOn" or "noteOff" or "controlChange" or "programChange"
                       && I("channel", 1, 16) is { } ch && I("number", 0, 127) is { } num && I("value", 0, 127) is { } val => new LiveAction("sendMIDI",
                    new JsonObject { ["port"] = S("port"), ["kind"] = S("kind"), ["channel"] = ch, ["number"] = num, ["value"] = val }),
                _ => null,
            };
            if (result is null)
                MessageBox.Show(w, "Fill in every field: an address, and a port from 1 to 65535 (for MIDI, numbers from 0 to 127).", "Add a send",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            else w.DialogResult = true;
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(Ui.Label("Send", 0));
        panel.Children.Add(kind);
        panel.Children.Add(fields);
        panel.Children.Add(Ui.Buttons(cancel, ok));
        w.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        return w.ShowDialog() == true ? result : null;
    }
}
