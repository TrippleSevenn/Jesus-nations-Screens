using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// Small dialogs, built in code: they share one look and have no layout worth a XAML file.
internal static class Ui
{
    public static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    public static Window Dialog(string title, double width, double height) => new()
    {
        Title = title, Width = width, Height = height, Background = Res("Panel"),
        WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
        ResizeMode = ResizeMode.CanResizeWithGrip,
    };

    public static TextBlock Label(string text, double top = 8) => new()
    {
        Text = text, Foreground = Res("InkSubtle"), FontSize = 12, Margin = new Thickness(3, top, 3, 2),
    };

    public static StackPanel Buttons(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var b in buttons) row.Children.Add(b);
        return row;
    }
}

/// Asks for one line of text.
public static class Prompt
{
    public static string? Ask(Window owner, string title, string label, string initial = "")
    {
        var w = Ui.Dialog(title, 420, 190);
        w.Owner = owner;
        w.ResizeMode = ResizeMode.NoResize;
        var box = new TextBox { Text = initial };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        ok.Click += (_, _) => w.DialogResult = true;
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(Ui.Label(label, 0));
        panel.Children.Add(box);
        panel.Children.Add(Ui.Buttons(cancel, ok));
        w.Content = panel;
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return w.ShowDialog() == true ? box.Text : null;
    }
}

/// A new song (or other presentation) from pasted words, or new words for an existing one. Editing changes only the
/// words: slides keep their media, notes, actions and design.
public sealed class SongEditor : Window
{
    public Presentation? Result { get; private set; }

    public SongEditor(Presentation? existing)
    {
        Title = existing is null ? "New" : "Edit words: " + existing.Name;
        Width = 640;
        Height = 720;
        Background = Ui.Res("Panel");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var name = new TextBox { Text = existing?.Name ?? "" };
        var kind = new ComboBox { IsEnabled = existing is null };
        foreach (var k in Enum.GetValues<PresentationKind>()) kind.Items.Add(new ComboBoxItem { Content = k.ToString(), Tag = k });
        kind.SelectedIndex = (int)(existing?.Kind ?? PresentationKind.Song);
        var words = new TextBox
        {
            Text = existing is null ? "" : Lyrics.ToText(existing),
            AcceptsReturn = true, AcceptsTab = false, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 15, FontFamily = new FontFamily("Segoe UI"),
        };
        var help = new TextBlock
        {
            Text = "A heading on its own line starts a section: [Chorus], Verse 2, Bridge:. A blank line starts a new slide.",
            TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("InkSubtle"), FontSize = 12, Margin = new Thickness(3, 6, 3, 0),
        };
        var ok = new Button { Content = existing is null ? "Create" : "Save", IsDefault = false, MinWidth = 90 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) =>
        {
            var n = name.Text.Trim();
            if (n.Length == 0) { name.Focus(); return; }
            if (existing is null)
            {
                Result = Lyrics.Parse(n, words.Text, kind.SelectedItem is ComboBoxItem { Tag: PresentationKind pk } ? pk : PresentationKind.Song);
            }
            else
            {
                existing.Name = n;
                Lyrics.Apply(existing, words.Text);
                Result = existing;
            }
            DialogResult = true;
        };

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var top = new StackPanel();
        top.Children.Add(Ui.Label("Name", 0));
        top.Children.Add(name);
        top.Children.Add(Ui.Label("Type"));
        top.Children.Add(kind);
        top.Children.Add(Ui.Label("Words"));
        Grid.SetRow(top, 0);
        Grid.SetRow(words, 1);
        var bottom = new StackPanel();
        bottom.Children.Add(help);
        bottom.Children.Add(Ui.Buttons(cancel, ok));
        Grid.SetRow(bottom, 2);
        grid.Children.Add(top);
        grid.Children.Add(words);
        grid.Children.Add(bottom);
        Content = grid;
        Loaded += (_, _) => (existing is null ? name : words).Focus();
    }
}

/// Which display each screen goes to on this PC, and the library's screens themselves (add, rename, remove).
/// The choice of display is kept on this PC, not in the library.
public sealed class ScreensWindow : Window
{
    private readonly Window main;
    private readonly StackPanel rows = new();

    public ScreensWindow(Window main)
    {
        this.main = main;
        Title = "Set up screens";
        Width = 760;
        Height = 520;
        Background = Ui.Res("Panel");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var addAudience = new Button { Content = "Add audience screen" };
        var addStage = new Button { Content = "Add stage screen" };
        var identify = new Button { Content = "Identify displays" };
        var done = new Button { Content = "Done", IsDefault = true, IsCancel = true, MinWidth = 90 };
        addAudience.Click += (_, _) => AddScreen(ScreenRole.Audience);
        addStage.Click += (_, _) => AddScreen(ScreenRole.Stage);
        identify.Click += (_, _) => Identify();
        done.Click += (_, _) => Close();

        var panel = new DockPanel { Margin = new Thickness(16) };
        var intro = new TextBlock
        {
            Text = "Choose where each screen shows on this PC. \"Window\" opens it in a window you can move, to try things. " +
                   "Use the Screens on/off switch (F12) to take every output down at once.",
            TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("InkSubtle"), Margin = new Thickness(0, 0, 0, 10),
        };
        DockPanel.SetDock(intro, Dock.Top);
        var buttons = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(addAudience);
        left.Children.Add(addStage);
        left.Children.Add(identify);
        DockPanel.SetDock(done, Dock.Right);
        buttons.Children.Add(done);
        buttons.Children.Add(left);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(intro);
        panel.Children.Add(buttons);
        panel.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = panel;
        Build();
    }

    private void Build()
    {
        rows.Children.Clear();
        var displays = Displays.All();
        var mine = OutputManager.OperatorDisplay(main);
        foreach (var s in App.Library.Show.Screens)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var name = new TextBox { Text = s.Name, VerticalContentAlignment = VerticalAlignment.Center };
            name.LostFocus += (_, _) =>
            {
                if (name.Text.Trim().Length > 0 && name.Text.Trim() != s.Name) { s.Name = name.Text.Trim(); App.Library.MarkShowChanged(); }
            };
            var role = new TextBlock { Text = s.Role == ScreenRole.Stage ? "Stage" : "Audience", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Foreground = Ui.Res("InkSubtle") };

            var pick = new ComboBox { ToolTip = "On the Mac: " + s.MacOutput };
            pick.Items.Add(new ComboBoxItem { Content = "None", Tag = "none" });
            pick.Items.Add(new ComboBoxItem { Content = "Window (to try things)", Tag = "window" });
            pick.Items.Add(new ComboBoxItem { Content = "NDI: " + NdiNames.OutputName(s), Tag = NdiNames.Target });
            pick.Items.Add(new ComboBoxItem { Content = "NDI with transparency (lower thirds)", Tag = NdiNames.TargetAlpha });
            foreach (var d in displays)
                pick.Items.Add(new ComboBoxItem
                {
                    Content = d.Title + (d.DeviceName == mine ? "  — this window is here" : ""),
                    Tag = d.DeviceName,
                });
            var current = App.Settings.OutputFor(s.Id);
            pick.SelectedItem = pick.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == current) ?? pick.Items[0];
            pick.SelectionChanged += (_, _) =>
            {
                if (pick.SelectedItem is not ComboBoxItem { Tag: string target }) return;
                if (target == mine && MessageBox.Show(this,
                        "This display has the operator window on it. The output will cover it.\n\nUse it anyway? (F12 takes outputs down.)",
                        "Set up screens", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    pick.SelectedItem = pick.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == App.Settings.OutputFor(s.Id));
                    return;
                }
                App.Settings.Outputs[s.Id] = target;
                App.Settings.Save();
                App.Outputs.Apply();
                if (NdiNames.IsTarget(target) && App.Outputs.Problem is { } problem)
                    MessageBox.Show(this, problem, "Set up screens", MessageBoxButton.OK, MessageBoxImage.Information);
            };

            var remove = new Button { Content = "Remove", ToolTip = "Remove this screen from the library" };
            remove.Click += (_, _) =>
            {
                if (MessageBox.Show(this, $"Remove the screen \"{s.Name}\" from the library? Other computers that use this library lose it too.",
                        "Set up screens", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                App.Library.Show.Json.Arr("screens")?.Remove(s.Json);
                App.Settings.Outputs.Remove(s.Id);
                App.Settings.Save();
                App.Library.MarkShowChanged();
                App.Outputs.Apply();
                Build();
            };

            Grid.SetColumn(name, 0);
            Grid.SetColumn(role, 1);
            Grid.SetColumn(pick, 2);
            Grid.SetColumn(remove, 3);
            row.Children.Add(name);
            row.Children.Add(role);
            row.Children.Add(pick);
            row.Children.Add(remove);
            rows.Children.Add(row);
        }
    }

    private void AddScreen(ScreenRole role)
    {
        var n = App.Library.Show.Screens.Count(s => s.Role == role) + 1;
        App.Library.Show.AddScreen(ScreenConfig.Make(role == ScreenRole.Stage ? $"Stage {n}" : $"Screen {n}", role));
        App.Library.MarkShowChanged();
        Build();
    }

    /// A large number on every display for three seconds, to tell them apart.
    private void Identify()
    {
        var shown = new List<Window>();
        foreach (var d in Displays.All())
        {
            var w = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, Topmost = true,
                Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x09, 0x0E, 0x14)), AllowsTransparency = true,
                Content = new Viewbox
                {
                    Margin = new Thickness(80),
                    Child = new TextBlock { Text = d.Number.ToString(), Foreground = Ui.Res("Accent"), FontWeight = FontWeights.Bold },
                },
            };
            w.SourceInitialized += (_, _) => Displays.Cover(w, d);
            w.Show();
            shown.Add(w);
        }
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => { timer.Stop(); foreach (var w in shown) w.Close(); };
        timer.Start();
    }
}
