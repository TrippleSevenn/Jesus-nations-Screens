using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// This PC's own settings, kept out of the library so a library shared with a Mac or another PC doesn't carry them:
/// where the library is, and which display each screen goes to (displays are this computer's hardware).
/// Stored in %APPDATA%\Jesus Nations Screens\settings.json.
public sealed class LocalSettings
{
    public const string AppFolderName = "Jesus Nations Screens";

    public string? LibraryPath { get; set; }

    /// Screen id to output: "none", "window", or a display's device name ("\\.\DISPLAY2").
    public Dictionary<Guid, string> Outputs { get; } = new();

    public string File { get; }

    public LocalSettings(string file) => File = file;

    public static string DefaultFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName, "settings.json");

    /// Documents\Jesus Nations Screens, unless CUESCREENS_LIBRARY (tests) or a chosen folder says otherwise.
    public string ResolveLibraryRoot()
    {
        if (Environment.GetEnvironmentVariable("CUESCREENS_LIBRARY") is { Length: > 0 } env) return env;
        if (LibraryPath is { Length: > 0 } chosen) return chosen;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), AppFolderName);
    }

    public string OutputFor(Guid screen) => Outputs.TryGetValue(screen, out var o) ? o : "none";

    public static LocalSettings Load(string? file = null)
    {
        var s = new LocalSettings(file ?? DefaultFile);
        try
        {
            var o = Json.ParseObject(System.IO.File.ReadAllText(s.File));
            s.LibraryPath = o.Str("libraryPath");
            if (o["outputs"] is JsonObject outs)
                foreach (var (k, v) in outs)
                    if (Guid.TryParse(k, out var g) && v is JsonValue jv && jv.TryGetValue<string>(out var str)) s.Outputs[g] = str;
        }
        catch { }
        return s;
    }

    public void Save()
    {
        var outs = new JsonObject();
        foreach (var (k, v) in Outputs) outs[Json.IdString(k)] = v;
        var o = new JsonObject { ["outputs"] = outs };
        if (LibraryPath is not null) o["libraryPath"] = LibraryPath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, Json.ToSwiftJson(o));
        }
        catch { }
    }
}
