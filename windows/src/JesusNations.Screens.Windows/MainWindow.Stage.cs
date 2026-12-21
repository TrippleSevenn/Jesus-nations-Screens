using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// The timers made on the Mac, to start, stop and reset, and the message to the stage screens.
public partial class MainWindow
{
    /// The quick messages, as the Mac app offers them.
    private static readonly string[] QuickStageMessages = ["Wrap it up", "Two minutes", "Go to chorus", "Stretch", "Watch me"];

    private readonly DispatcherTimer timerTick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly List<(Guid Id, TextBlock Readout, Button StartStop)> timerRows = new();

    private void SetUpStageTools()
    {
        foreach (var q in QuickStageMessages)
        {
            var b = new Button { Content = q, ToolTip = $"Send “{q}” to the stage screens", Padding = new Thickness(8, 2, 8, 2), FontSize = 11 };
            b.Click += (_, _) => { StageMessageBox.Text = q; Live.SetStageMessage(q); };
            StageQuick.Children.Add(b);
        }
        BuildTimerRows();
        timerTick.Tick += (_, _) => { RefreshTimers(); ClockText.Text = DateTime.Now.ToString("h:mm:ss"); };
        timerTick.Start();
        Closed += (_, _) => timerTick.Stop();
    }

    /// One row per timer in the library: name, readout, Start or Stop, Reset.
    private void BuildTimerRows()
    {
        TimerRows.Children.Clear();
        timerRows.Clear();
        var all = Timers.All(Lib.Show);
        NoTimers.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var t in all)
        {
            var id = t.Id;
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var reset = new Button { Content = "Reset", ToolTip = $"Put {t.Name} back to its start", Padding = new Thickness(8, 2, 8, 2) };
            reset.Click += (_, _) => Live.ResetTimer(id);
            var startStop = new Button { Content = "Start", Width = 56, Padding = new Thickness(8, 2, 8, 2) };
            startStop.Click += (_, _) =>
            {
                if (Live.TimerRunFor(id)?.Running == true) Live.StopTimer(id); else Live.StartTimer(id);
            };
            var readout = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Width = 84, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            System.Windows.Documents.Typography.SetNumeralAlignment(readout, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(reset, Dock.Right);
            DockPanel.SetDock(startStop, Dock.Right);
            DockPanel.SetDock(readout, Dock.Right);
            row.Children.Add(reset);
            row.Children.Add(startStop);
            row.Children.Add(readout);
            row.Children.Add(new TextBlock { Text = t.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            TimerRows.Children.Add(row);
            timerRows.Add((id, readout, startStop));
        }
        RefreshTimers();
    }

    private void RefreshTimers()
    {
        var now = DateTime.Now;
        foreach (var (id, readout, startStop) in timerRows)
        {
            var value = Live.TimerValue(id, now);
            readout.Text = Timers.Format(value);
            readout.Foreground = value < 0 ? (Brush)FindResource("LiveRed") : (Brush)FindResource("Ink");
            var running = Live.TimerRunFor(id)?.Running == true;
            startStop.Content = running ? "Stop" : "Start";
        }
        SendStageButton.FontWeight = Live.StageMessage is null ? FontWeights.Normal : FontWeights.Bold;
    }

    private void SendStageMessage_Click(object sender, RoutedEventArgs e) => Live.SetStageMessage(StageMessageBox.Text);

    private void HideStageMessage_Click(object sender, RoutedEventArgs e) => Live.SetStageMessage(null);

    private void StageMessageBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Live.SetStageMessage(StageMessageBox.Text);
        e.Handled = true;
    }
}
