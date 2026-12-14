using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// The church's Planning Center token, kept for this Windows account only (DPAPI), never in the library: the
/// library may sit in a shared folder that other people and computers can read.
public static class PlanningCenterLogin
{
    private static string File => Path.Combine(Path.GetDirectoryName(LocalSettings.DefaultFile)!, "planningcenter.bin");

    public static (string Id, string Secret)? Load()
    {
        try
        {
            var plain = ProtectedData.Unprotect(System.IO.File.ReadAllBytes(File), null, DataProtectionScope.CurrentUser);
            var o = JsonNode.Parse(Encoding.UTF8.GetString(plain)) as JsonObject;
            return o?.Str("id") is { Length: > 0 } id && o.Str("secret") is { Length: > 0 } s ? (id, s) : null;
        }
        catch (Exception) { return null; }
    }

    public static void Save(string id, string secret)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        var plain = Encoding.UTF8.GetBytes(new JsonObject { ["id"] = id.Trim(), ["secret"] = secret.Trim() }.ToJsonString());
        System.IO.File.WriteAllBytes(File, ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser));
    }

    public static void Forget() { try { System.IO.File.Delete(File); } catch (IOException) { } }
}

/// Connects to Planning Center and makes a plan into a service, as the Mac's Planning Center import does.
public sealed class PlanningCenterWindow : Window
{
    private readonly Library lib;
    private readonly TextBox appId = new();
    private readonly PasswordBox secret = new();
    private readonly ComboBox types = new(), plans = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button connect = new() { Content = "Connect", MinWidth = 90 };
    private readonly Button import = new() { Content = "Make the service", MinWidth = 120, IsDefault = true, IsEnabled = false };
    private PlanningCenter? pco;

    /// The playlist made, for the operator window to select.
    public Playlist? Made { get; private set; }

    public PlanningCenterWindow(Library library)
    {
        lib = library;
        Title = "Planning Center";
        Width = 520;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = Ui.Res("Panel");

        var help = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("InkSubtle"),
            Text = "Make a Personal Access Token at api.planningcenteronline.com (Personal Access Tokens, with access to Services), then paste its application ID and secret here. They're kept for your Windows account on this PC only.",
        };
        var saved = PlanningCenterLogin.Load();
        if (saved is { } s) { appId.Text = s.Id; secret.Password = s.Secret; }
        var forget = new Button { Content = "Forget", MinWidth = 80, Margin = new Thickness(8, 0, 0, 0) };
        forget.Click += (_, _) =>
        {
            PlanningCenterLogin.Forget();
            appId.Text = ""; secret.Password = "";
            pco = null; types.Items.Clear(); plans.Items.Clear(); import.IsEnabled = false;
            status.Text = "Forgotten.";
        };
        connect.Click += async (_, _) => await Connect(save: true);
        types.SelectionChanged += async (_, _) => await LoadPlans();
        import.Click += async (_, _) => await Import();
        var close = new Button { Content = "Close", IsCancel = true, MinWidth = 80 };

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(help);
        panel.Children.Add(Ui.Label("Application ID"));
        panel.Children.Add(appId);
        panel.Children.Add(Ui.Label("Secret"));
        panel.Children.Add(secret);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0), Children = { connect, forget } });
        panel.Children.Add(Ui.Label("Service type", 14));
        panel.Children.Add(types);
        panel.Children.Add(Ui.Label("Plan"));
        panel.Children.Add(plans);
        panel.Children.Add(status);
        panel.Children.Add(Ui.Buttons(close, import));
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (saved is not null) Loaded += async (_, _) => await Connect(save: false);
    }

    private async Task Connect(bool save)
    {
        connect.IsEnabled = false;
        status.Text = "Connecting…";
        try
        {
            pco = new PlanningCenter(appId.Text, secret.Password);
            var list = await pco.ServiceTypes();
            if (save) PlanningCenterLogin.Save(appId.Text, secret.Password);
            types.Items.Clear();
            foreach (var t in list) types.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t });
            status.Text = list.Count == 0 ? "This account has no service types." : "Connected. Pick a plan.";
            if (types.Items.Count > 0) types.SelectedIndex = 0;
        }
        catch (ImportException e) { pco = null; status.Text = e.Message; }
        finally { connect.IsEnabled = true; }
    }

    private async Task LoadPlans()
    {
        plans.Items.Clear();
        import.IsEnabled = false;
        if (pco is null || types.SelectedItem is not ComboBoxItem { Tag: PlanningCenter.ServiceType t }) return;
        try
        {
            foreach (var p in await pco.Plans(t.Id))
                plans.Items.Add(new ComboBoxItem { Content = p.Title.Length == 0 ? p.Dates : $"{p.Dates} · {p.Title}", Tag = p });
            if (plans.Items.Count > 0) { plans.SelectedIndex = 0; import.IsEnabled = true; }
            else status.Text = t.Name + " has no upcoming plans.";
        }
        catch (ImportException e) { status.Text = e.Message; }
    }

    private async Task Import()
    {
        if (pco is null || types.SelectedItem is not ComboBoxItem { Tag: PlanningCenter.ServiceType t }
            || plans.SelectedItem is not ComboBoxItem { Tag: PlanningCenter.Plan p }) return;
        import.IsEnabled = false;
        status.Text = "Making the service…";
        try
        {
            var r = await pco.ImportPlan(lib, t.Id, p.Id);
            Made = r.Playlist;
            status.Text = $"Made the service {r.Playlist.Name}." + (r.Lines.Count > 0 ? "\n" + string.Join("\n", r.Lines) : "");
        }
        catch (ImportException e) { status.Text = e.Message; }
        finally { import.IsEnabled = true; }
    }
}
