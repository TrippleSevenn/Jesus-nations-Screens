using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// The Controls tab: the look, macros, overlays, the audience message and music, made here (Set up show) or on the Mac.
public partial class MainWindow
{
    private bool fillingLooks;
    private readonly Dictionary<string, TextBox> messageFieldBoxes = new();

    private void BuildControls()
    {
        fillingLooks = true;
        LookPicker.Items.Clear();
        var looks = Looks.All(Lib.Show);
        foreach (var l in looks) LookPicker.Items.Add(new ComboBoxItem { Content = l.Name, Tag = l.Id });
        LookPicker.IsEnabled = looks.Count > 1;
        var current = Looks.Current(Lib.Show);
        LookPicker.SelectedIndex = current is null ? -1 : looks.ToList().FindIndex(l => l.Id == current.Id);
        fillingLooks = false;

        MacroButtons.Children.Clear();
        var macros = Macro.All(Lib.Show);
        NoMacros.Visibility = macros.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var m in macros)
        {
            var macro = m;
            var b = new Button { Content = m.Name, Tag = m.Id, ToolTip = $"Run {m.Name}", BorderThickness = new Thickness(0, 0, 0, 3), BorderBrush = SlideRenderer.Brush(m.Color) };
            b.Click += (_, _) => Live.RunMacro(macro);
            MacroButtons.Children.Add(b);
        }

        PropButtons.Children.Clear();
        var props = Prop.All(Lib.Show);
        NoProps.Visibility = props.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var p in props)
        {
            var id = p.Id;
            var b = new System.Windows.Controls.Primitives.ToggleButton { Content = p.Name, Tag = id, ToolTip = $"Put {p.Name} up or take it down" };
            b.Click += (_, _) => Live.ToggleProp(id);
            PropButtons.Children.Add(b);
        }

        var previous = (MessagePicker.SelectedItem as ComboBoxItem)?.Tag;
        MessagePicker.Items.Clear();
        var messages = MessageDef.All(Lib.Show);
        NoMessages.Visibility = messages.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        MessagePicker.Visibility = MessageButtons.Visibility = messages.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var m in messages) MessagePicker.Items.Add(new ComboBoxItem { Content = m.Name, Tag = m.Id });
        var keep = messages.ToList().FindIndex(m => Equals(m.Id, previous));
        MessagePicker.SelectedIndex = messages.Count == 0 ? -1 : Math.Max(0, keep);

        AudioPlaylistButtons.Children.Clear();
        var music = Lib.Show.AudioPlaylists;
        NoAudioPlaylists.Visibility = music.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var pl in music)
        {
            var id = pl.Id;
            var b = new Button { Content = pl.Name, Tag = id, ToolTip = $"Play {pl.Name} ({pl.Tracks.Count} tracks)" };
            b.Click += (_, _) => Live.Audio.PlayPlaylist(id);
            AudioPlaylistButtons.Children.Add(b);
        }
        if (musicTimer is null)
        {
            // The playhead moves on its own, so the bar is redrawn while music plays.
            musicTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            musicTimer.Tick += (_, _) => RefreshMusic();
            musicTimer.Start();
            Live.Audio.Log = text => StatusText.Text = text;
        }
        RefreshControls();
    }

    private System.Windows.Threading.DispatcherTimer? musicTimer;

    private void RefreshMusic()
    {
        var deck = Live.Audio;
        var playlist = Lib.Show.AudioPlaylist(deck.PlaylistId);
        NowPlaying.Text = deck.Playing is { } m
            ? (deck.Paused ? "Paused: " : "") + m.Name + (playlist is null ? "" : $"  ·  {playlist.Name}")
            : "Nothing playing";
        TrackProgress.Value = deck.Duration > 0 ? Math.Clamp(deck.Position / deck.Duration, 0, 1) : 0;
        PauseMusic.Content = deck.Paused ? "Resume" : "Pause";
        foreach (var b in AudioPlaylistButtons.Children.OfType<Button>())
            b.FontWeight = b.Tag is Guid id && id == deck.PlaylistId ? FontWeights.Bold : FontWeights.Normal;
    }

    private void PauseMusic_Click(object sender, RoutedEventArgs e)
    {
        if (Live.Audio.Paused) Live.Audio.Resume(); else Live.Audio.Pause();
        RefreshMusic();
    }

    private void NextTrack_Click(object sender, RoutedEventArgs e) => Live.Audio.Next();
    private void StopMusic_Click(object sender, RoutedEventArgs e) => Live.Audio.Stop();

    /// Lights what is running: the overlays up, the last macro and the moment.
    private void RefreshControls()
    {
        RefreshMusic();
        foreach (var b in PropButtons.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>())
            b.IsChecked = b.Tag is Guid id && Live.PropIsUp(id);
        foreach (var b in MacroButtons.Children.OfType<Button>())
            b.FontWeight = b.Tag is Guid id && (id == Live.MomentId || id == Live.LastMacroId) ? FontWeights.Bold : FontWeights.Normal;
        var current = Looks.Current(Lib.Show);
        fillingLooks = true;
        for (var i = 0; i < LookPicker.Items.Count; i++)
            if (LookPicker.Items[i] is ComboBoxItem { Tag: Guid id } && id == current?.Id) LookPicker.SelectedIndex = i;
        fillingLooks = false;
    }

    private void LookPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (fillingLooks || LookPicker.SelectedItem is not ComboBoxItem { Tag: Guid id }) return;
        Live.SetLook(id);
    }

    private MessageDef? SelectedMessage =>
        MessagePicker.SelectedItem is ComboBoxItem { Tag: Guid id } ? MessageDef.All(Lib.Show).FirstOrDefault(m => m.Id == id) : null;

    private void MessagePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        MessageFields.Children.Clear();
        messageFieldBoxes.Clear();
        if (SelectedMessage is not { } def) return;
        foreach (var (name, start) in def.Fields)
        {
            MessageFields.Children.Add(new TextBlock { Text = name, FontSize = 12, Margin = new Thickness(0, 4, 0, 1), Foreground = (Brush)FindResource("InkSubtle") });
            var box = new TextBox { Text = start };
            MessageFields.Children.Add(box);
            messageFieldBoxes[name] = box;
        }
    }

    private void ShowMessage_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedMessage is not { } def) return;
        var values = new JsonObject();
        foreach (var (name, box) in messageFieldBoxes) values[name] = box.Text;
        Live.ShowMessage(def.Id, values);
    }

    private void HideMessage_Click(object sender, RoutedEventArgs e) => Live.HideMessage();
}
