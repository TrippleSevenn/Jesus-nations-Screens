using System.IO;
using System.Windows;
using System.Windows.Threading;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

public partial class App : Application
{
    public static LocalSettings Settings { get; private set; } = null!;
    public static Library Library { get; private set; } = null!;
    public static Live Live { get; private set; } = null!;
    public static SlideRenderer Renderer { get; private set; } = null!;
    public static OutputManager Outputs { get; private set; } = null!;
    public static AssistantTools Tools { get; private set; } = null!;
    public static ControlServices Control { get; private set; } = null!;
    public static WinMidi Midi { get; private set; } = null!;
    private static string midiSettings = "";

    private BridgeServer? bridge;

    private DispatcherTimer? lockTimer;
    private DispatcherTimer? saveTimer;
    private DispatcherTimer? liveTimer;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppLook.Apply();
        DispatcherUnhandledException += (_, ex) =>
        {
            // On a Sunday a mistake in one control must never take the screens down: report it and carry on.
            Log(ex.Exception.ToString());
            MessageBox.Show(ex.Exception.Message, "Jesus Nations Screens", MessageBoxButton.OK, MessageBoxImage.Warning);
            ex.Handled = true;
        };

        Settings = LocalSettings.Load();
        var root = Settings.ResolveLibraryRoot();
        Directory.CreateDirectory(root);

        var readOnly = false;
        if (LibraryLock.OtherHolder(root) is { } holder)
        {
            var who = holder.Host.Equals(LibraryLock.ThisHost, StringComparison.OrdinalIgnoreCase)
                ? "another copy of Jesus Nations Screens on this PC" : holder.Host;
            var answer = MessageBox.Show(
                $"This library is open on {who}.\n\nIf both save, one will write over the other's changes.\n\n" +
                "Yes: open it without saving here.\nNo: open it anyway (when the other one is finished with it).\nCancel: quit.",
                "Jesus Nations Screens", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (answer == MessageBoxResult.Cancel) { Shutdown(); return; }
            readOnly = answer == MessageBoxResult.Yes;
        }

        Library = Library.Open(root);
        Library.ReadOnly = readOnly;
        if (!readOnly)
        {
            LibraryLock.Touch(root);
            lockTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            lockTimer.Tick += (_, _) => LibraryLock.Touch(root);
            lockTimer.Start();
        }

        // Changes are saved a moment after they're made, and on quitting.
        saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        saveTimer.Tick += (_, _) =>
        {
            if (Library.HasUnsavedChanges) Library.Save();
            // Network settings changed by Claude or another window: open and close ports to match.
            Control?.Apply();
            ApplyMidi();
        };
        saveTimer.Start();

        Live = new Live(Library);
        Live.Audio.Output = new AudioOutput();
        Renderer = new SlideRenderer(Library) { FillTokens = text => TextTokens.Fill(text, DateTime.Now, Library.Show, Live) };
        Live.VideoRemainingSource = Renderer.VideoRemaining;
        // Timer cues run as a timer passes their time.
        liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        liveTimer.Tick += (_, _) => Live.Tick(DateTime.Now);
        liveTimer.Start();
        Outputs = new OutputManager(Library, Live, Renderer, Settings);

        var main = new MainWindow();
        MainWindow = main;
        main.Show();
        Outputs.Apply();

        // The Claude connector reaches the app here. Each tool call runs on this UI thread, like a button press.
        Tools = new AssistantTools(Library, Live, main);
        try
        {
            bridge = new BridgeServer((name, input) => Dispatcher.Invoke(() => Tools.Run(name, input)));
            bridge.Start();
        }
        catch (Exception ex) { Log("The Claude connector could not start: " + ex); }

        // Commands from other apps and computers run on this UI thread too.
        Control = new ControlServices(Library, Live, work => Dispatcher.Invoke(work));
        try { Control.Apply(); }
        catch (Exception ex) { Log("Network control could not start: " + ex); }

        // MIDI in from this PC's ports; MIDI and network sends from slides and macros. Messages arrive on winmm's
        // thread and are acted on here; failures to send show in the status bar.
        void Report(string text) => Dispatcher.BeginInvoke(() => main.StatusText.Text = text);
        Midi = new WinMidi((m, source) => Dispatcher.BeginInvoke(() => Control.Hub.HandleMidi(m, source)));
        Live.Outbound.Midi = Midi;
        Live.Outbound.Log = Report;
        Control.Hub.MidiMap.Log = Report;
        ApplyMidi();

        UiTest.StartIfAsked(main);
    }

    /// Opens the MIDI inputs the settings ask for, when they change (or `force`: after plugging one in).
    public static void ApplyMidi(bool force = false)
    {
        if (Midi is null) return;
        var c = Library.Show.Control;
        var now = $"{c.MidiEnabled}:{string.Join("|", c.MidiSources)}";
        if (!force && now == midiSettings) return;
        midiSettings = now;
        try { Midi.Start(c.MidiEnabled, c.MidiSources); }
        catch (Exception ex) { Log("MIDI could not start: " + ex); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            bridge?.Dispose();
            Control?.StopAll();
            Midi?.Dispose();
            Outputs?.CloseAll();
            if (Library is not null)
            {
                Library.Save();
                if (!Library.ReadOnly) LibraryLock.Release(Library.Root);
            }
        }
        catch (Exception ex) { Log(ex.ToString()); }
        base.OnExit(e);
    }

    public static void Log(string s)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LocalSettings.AppFolderName);
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "log.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {s}\n");
        }
        catch { }
    }
}
