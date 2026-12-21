using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// The ports other apps and computers use to run the screens, and the web remote. Every change takes effect at once.
public sealed class NetworkWindow : Window
{
    private readonly ControlServices services;
    private readonly List<(NetServer Server, TextBlock Status)> statuses = new();
    private readonly TextBox remoteUrl = new() { IsReadOnly = true, BorderThickness = new Thickness(0), Background = null };
    private readonly ListBox recent = new() { Height = 120, Margin = new Thickness(0, 2, 0, 0) };
    private readonly TextBlock midiStatus = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
    private readonly StackPanel midiInputs = new();
    private readonly TextBlock midiOutputs = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ListBox midiMonitor = new() { Height = 90, Margin = new Thickness(0, 2, 0, 0) };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };

    private static ControlSettings C => App.Library.Show.Control;

    public NetworkWindow(ControlServices services)
    {
        this.services = services;
        Title = "Network control";
        Width = 620;
        Height = 820;
        Background = Ui.Res("Panel");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        remoteUrl.Foreground = Ui.Res("Ink");

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = "Let lighting desks, stream decks, show controllers and phones run the screens. Each one is off until you turn it on. " +
                   "Only this PC can use them unless you let other computers in below.",
            TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("InkSubtle"), Margin = new Thickness(0, 0, 0, 8),
        });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        void Row(string title, string tip, Func<bool> on, Action<bool> setOn, Func<int> port, Action<int> setPort, string server)
        {
            var r = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var check = new CheckBox { Content = title, IsChecked = on(), ToolTip = tip, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
            var box = new TextBox { Text = port().ToString(), ToolTip = "Port", Margin = new Thickness(0, 4, 8, 4) };
            var status = new TextBlock { Foreground = Ui.Res("InkSubtle"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            check.Click += (_, _) => { setOn(check.IsChecked == true); Changed(); };
            box.LostFocus += (_, _) =>
            {
                if (int.TryParse(box.Text.Trim(), out var p) && p is > 0 and < 65536) { if (p != port()) { setPort(p); Changed(); } }
                else box.Text = port().ToString();
            };
            Grid.SetRow(check, r); Grid.SetRow(box, r); Grid.SetRow(status, r);
            Grid.SetColumn(box, 1); Grid.SetColumn(status, 2);
            grid.Children.Add(check); grid.Children.Add(box); grid.Children.Add(status);
            statuses.Add((services.Servers.Single(s => s.Name == server), status));
        }
        Row("Web remote (HTTP)", "A remote control page for phones and tablets, and a JSON API for scripts",
            () => C.HttpEnabled, v => C.HttpEnabled = v, () => C.HttpPort, v => C.HttpPort = v, "HTTP");
        Row("Text commands (TCP)", "One command per line, such as \"next\" or \"clear\"; each gets OK or ERR back",
            () => C.TcpEnabled, v => C.TcpEnabled = v, () => C.TcpPort, v => C.TcpPort = v, "TCP");
        Row("Text commands (UDP)", "One command per packet, no reply",
            () => C.UdpEnabled, v => C.UdpEnabled = v, () => C.UdpPort, v => C.UdpPort = v, "UDP");
        Row("OSC", "OSC messages: /next, /clear, /look Stream; an address runs as the words it spells",
            () => C.OscEnabled, v => C.OscEnabled = v, () => C.OscPort, v => C.OscPort = v, "OSC");
        Row("RossTalk", "GPI and CC lines from a video switcher, through your mappings; other lines run as commands",
            () => C.RossTalkEnabled, v => C.RossTalkEnabled = v, () => C.RossTalkPort, v => C.RossTalkPort = v, "RossTalk");
        panel.Children.Add(grid);

        panel.Children.Add(Ui.Label("Web remote address", 10));
        panel.Children.Add(remoteUrl);

        panel.Children.Add(Ui.Label("Remote password (asked of other computers; once set, of this PC's browser too)", 10));
        var password = new TextBox { Text = C.RemotePassword };
        password.LostFocus += (_, _) => { if (password.Text != C.RemotePassword) { C.RemotePassword = password.Text; Changed(); } };
        panel.Children.Add(password);

        var others = new CheckBox
        {
            Content = "Let other computers on this network use these", IsChecked = C.AllowRemoteControl, Margin = new Thickness(0, 12, 0, 2),
            ToolTip = "Off: only this PC. On: the computers listed below, or any computer if none are listed.",
        };
        others.Click += (_, _) => { C.AllowRemoteControl = others.IsChecked == true; Changed(); };
        panel.Children.Add(others);
        panel.Children.Add(Ui.Label("Only these addresses or names (one per line; empty lets any computer in)", 4));
        var hosts = new TextBox { Text = string.Join("\n", C.AllowedHosts), AcceptsReturn = true, Height = 60, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        hosts.LostFocus += (_, _) =>
        {
            var list = hosts.Text.Split('\n', ',', ';').Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (!list.SequenceEqual(C.AllowedHosts)) { C.AllowedHosts = list; Changed(); }
        };
        panel.Children.Add(hosts);

        panel.Children.Add(new Separator { Margin = new Thickness(0, 14, 0, 4) });
        var midiOn = new CheckBox
        {
            Content = "Listen to MIDI", IsChecked = C.MidiEnabled, Margin = new Thickness(0, 4, 0, 2),
            ToolTip = "Notes, controllers and program changes run your mappings and the note map",
        };
        midiOn.Click += (_, _) => { C.MidiEnabled = midiOn.IsChecked == true; MidiChanged(); };
        panel.Children.Add(midiOn);
        panel.Children.Add(midiStatus);
        panel.Children.Add(Ui.Label("Inputs to listen to (none ticked: all of them)", 6));
        panel.Children.Add(midiInputs);
        var reconnect = new Button { Content = "Look for MIDI devices again", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        reconnect.Click += (_, _) => { BuildMidiInputs(); App.ApplyMidi(force: true); Refresh(); };
        panel.Children.Add(reconnect);
        panel.Children.Add(Ui.Label("Outputs slides and macros can send to", 8));
        panel.Children.Add(midiOutputs);

        var map = C.MidiMap;
        var mapRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var mapOn = new CheckBox
        {
            Content = "MIDI note map on channel", IsChecked = map.Enabled, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Notes 100 to 127 clear layers, run timers, pick playlists, items and slides, media, music, overlays and macros " +
                      "(the layout ProPresenter publishes in its MIDI settings); the velocity picks which one",
        };
        var mapChannel = new TextBox { Text = map.Channel.ToString(), Width = 40, Margin = new Thickness(6, 0, 0, 0) };
        mapOn.Click += (_, _) => { C.MidiMap.Enabled = mapOn.IsChecked == true; App.Library.MarkShowChanged(); };
        mapChannel.LostFocus += (_, _) =>
        {
            if (int.TryParse(mapChannel.Text.Trim(), out var ch) && ch is >= 1 and <= 16) { C.MidiMap.Channel = ch; App.Library.MarkShowChanged(); }
            else mapChannel.Text = C.MidiMap.Channel.ToString();
        };
        mapRow.Children.Add(mapOn);
        mapRow.Children.Add(mapChannel);
        panel.Children.Add(mapRow);
        panel.Children.Add(Ui.Label("MIDI received", 8));
        panel.Children.Add(midiMonitor);
        BuildMidiInputs();

        panel.Children.Add(Ui.Label("Recent commands", 12));
        panel.Children.Add(recent);

        var done = new Button { Content = "Done", IsDefault = true, IsCancel = true, MinWidth = 90 };
        done.Click += (_, _) => Close();
        panel.Children.Add(Ui.Buttons(done));

        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        timer.Tick += (_, _) => Refresh();
        timer.Start();
        Closed += (_, _) => timer.Stop();
        Refresh();
    }

    private void Changed()
    {
        App.Library.MarkShowChanged();
        services.Apply();
        Refresh();
    }

    private void BuildMidiInputs()
    {
        midiInputs.Children.Clear();
        var chosen = C.MidiSources;
        var sources = WinMidi.Sources().Union(chosen, StringComparer.OrdinalIgnoreCase).ToList();
        if (sources.Count == 0) midiInputs.Children.Add(new TextBlock { Text = "No MIDI inputs on this PC.", Foreground = Ui.Res("InkSubtle") });
        foreach (var name in sources)
        {
            var box = new CheckBox { Content = name, IsChecked = chosen.Contains(name, StringComparer.OrdinalIgnoreCase), Margin = new Thickness(0, 2, 0, 2) };
            box.Click += (_, _) =>
            {
                var list = C.MidiSources.Where(x => !x.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (box.IsChecked == true) list.Add(name);
                C.MidiSources = list;
                MidiChanged();
            };
            midiInputs.Children.Add(box);
        }
    }

    private void MidiChanged()
    {
        App.Library.MarkShowChanged();
        App.ApplyMidi();
        Refresh();
    }

    private void Refresh()
    {
        midiStatus.Text = App.Midi?.Status ?? "Off";
        var outs = App.Midi?.Destinations ?? Array.Empty<string>();
        midiOutputs.Text = outs.Count > 0 ? string.Join(", ", outs) : "None on this PC.";
        var heard = services.Hub.RecentMidi.Reverse().ToList();
        if (!heard.SequenceEqual(midiMonitor.Items.Cast<string>())) midiMonitor.ItemsSource = heard;
        foreach (var (server, status) in statuses)
        {
            status.Text = server.Status;
            status.ToolTip = server.Status;
        }
        remoteUrl.Text = services.RemoteUrl ?? "Turn on the web remote to get an address.";
        var lines = services.Hub.Recent.Reverse().Take(30)
            .Select(c => $"{c.At:HH:mm:ss}  {c.Source}  {c.Text}{(c.Ok ? "" : "  (not understood)")}").ToList();
        if (!lines.SequenceEqual(recent.Items.Cast<string>())) recent.ItemsSource = lines;
    }
}
