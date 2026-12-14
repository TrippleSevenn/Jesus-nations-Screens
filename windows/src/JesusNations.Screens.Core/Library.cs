using System.Text;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// The library on disk, the same layout the Mac app uses, so one library (a synced folder, a copied one) opens
/// on either:
///   &lt;root&gt;/Presentations/&lt;name&gt;.json   one per presentation, named after it (the id inside is what counts)
///   &lt;root&gt;/show.json                    everything else
///   &lt;root&gt;/Media/                       copied media
/// Nothing is ever written over a file that could not be read; it is moved aside first, as the Mac app does.
public sealed class Library
{
    public string Root { get; }
    public string PresentationsDir => Path.Combine(Root, "Presentations");
    public string ShowFile => Path.Combine(Root, "show.json");
    public string MediaDir => Path.Combine(Root, "Media");

    public ShowConfig Show { get; private set; } = new(new JsonObject());
    public List<Presentation> Presentations { get; } = new();

    /// Open without saving: another computer has it open, or show.json could not be read.
    public bool ReadOnly { get; set; }
    /// Problems this session (a file that could not be read or saved), newest last.
    public List<string> Problems { get; } = new();

    public event Action? Changed;

    private readonly Dictionary<Guid, string> fileNames = new();
    private readonly HashSet<Guid> dirty = new();
    private bool showDirty;
    private bool showFileLocked;

    public Library(string root)
    {
        Root = root;
    }

    public static Library Open(string root)
    {
        var lib = new Library(root);
        lib.Load();
        return lib;
    }

    // MARK: Loading

    public void Load()
    {
        Directory.CreateDirectory(PresentationsDir);
        Directory.CreateDirectory(MediaDir);
        Presentations.Clear();
        fileNames.Clear();

        var showMissing = !File.Exists(ShowFile);
        if (showMissing)
        {
            Show = new ShowConfig(Defaults.Show());
            showDirty = true;
        }
        else
        {
            string? text = null;
            try { text = File.ReadAllText(ShowFile, Encoding.UTF8); }
            catch (Exception e)
            {
                showFileLocked = true;
                Report($"show.json could not be read ({e.Message}). Running on defaults; it will not be saved over.");
            }
            if (text is null)
            {
                Show = new ShowConfig(Defaults.Show());
            }
            else
            {
                try { Show = new ShowConfig(Json.ParseObject(text)); }
                catch (Exception)
                {
                    var aside = Path.Combine(Root, $"show.unreadable-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.json");
                    TryMove(ShowFile, aside);
                    Report($"show.json could not be read and was moved to {Path.GetFileName(aside)}.");
                    Show = new ShowConfig(Defaults.Show());
                    showDirty = true;
                }
            }
        }

        foreach (var f in Directory.EnumerateFiles(PresentationsDir, "*.json"))
        {
            try
            {
                var p = new Presentation(Json.ParseObject(File.ReadAllText(f, Encoding.UTF8)));
                if (p.Id == Guid.Empty) continue;
                Presentations.Add(p);
                fileNames[p.Id] = Path.GetFileName(f);
            }
            catch (Exception e)
            {
                Report($"{Path.GetFileName(f)} could not be read ({e.Message}).");
            }
        }

        if (Presentations.Count == 0 && showMissing)
        {
            // First launch: a starter library.
            foreach (var p in Defaults.Presentations()) { Presentations.Add(p); dirty.Add(p.Id); }
            var pl = Core.Playlist.Make("Sunday");
            foreach (var p in Presentations) pl.Add(PlaylistItem.ForPresentation(p.Id));
            Show.AddPlaylist(pl);
        }
        Sort();
        Save();
    }

    private void Sort() => Presentations.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));

    // MARK: Lookups

    public Presentation? Presentation(Guid? id) => id is null ? null : Presentations.FirstOrDefault(p => p.Id == id);
    public Theme? Theme(Guid? id) => id is null ? null : Show.Themes.FirstOrDefault(t => t.Id == id);
    public Theme DefaultTheme => Show.Themes.FirstOrDefault() ?? Core.Theme.Fallback;
    public Playlist? Playlist(Guid? id) => id is null ? null : Show.Playlists.FirstOrDefault(p => p.Id == id);

    /// The theme a presentation is drawn with: its own, else its type's, else the first.
    public Theme ThemeFor(Presentation p) => (Theme(p.ThemeId) ?? Theme(Show.TypeThemeId(p.Kind)) ?? DefaultTheme).ForPresentation(p);

    public IEnumerable<Presentation> Search(string query)
    {
        var q = query.Trim();
        if (q.Length == 0) return Presentations;
        return Presentations.Where(p => p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || p.Groups.Any(g => g.Slides.Any(s => s.PlainText.Contains(q, StringComparison.CurrentCultureIgnoreCase))));
    }

    // MARK: Changes

    public void MarkChanged(Presentation p)
    {
        p.Touch();
        dirty.Add(p.Id);
        Sort();
        Changed?.Invoke();
    }

    public void MarkShowChanged()
    {
        showDirty = true;
        Changed?.Invoke();
    }

    public void Add(Presentation p)
    {
        Presentations.Add(p);
        MarkChanged(p);
    }

    /// Moves a presentation's file to the library's Trash folder (never deletes it) and takes it out of playlists.
    public void Delete(Presentation p)
    {
        Presentations.Remove(p);
        dirty.Remove(p.Id);
        if (fileNames.Remove(p.Id, out var name) && !ReadOnly)
        {
            var trash = Path.Combine(Root, "Trash");
            Directory.CreateDirectory(trash);
            TryMove(Path.Combine(PresentationsDir, name), UniquePath(Path.Combine(trash, name)));
        }
        foreach (var pl in Show.Playlists)
        {
            var items = pl.Json.Arr("items");
            if (items is null) continue;
            foreach (var hit in items.Objects().Where(o => new PlaylistItem(o).PresentationId == p.Id).ToList()) items.Remove(hit);
        }
        showDirty = true;
        Changed?.Invoke();
    }

    /// Copies a file into the library's Media folder (once), so the library carries it to another computer.
    public string CopyIntoMedia(string file)
    {
        var dest = Path.Combine(MediaDir, Path.GetFileName(file));
        if (Path.GetFullPath(file).Equals(Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase)) return dest;
        if (File.Exists(dest) && new FileInfo(dest).Length == new FileInfo(file).Length) return dest;
        dest = UniquePath(dest);
        File.Copy(file, dest);
        return dest;
    }

    // MARK: Media paths

    /// Where a media file is on this computer. Paths are absolute, so a library made on a Mac or another PC points
    /// into that computer's Media folder; a path into another library's Media folder finds the same file in this
    /// library's. The stored path is never changed, so the computer that wrote it still finds it.
    public string? Resolve(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith('#')) return null;
        try { if (File.Exists(path)) return path; } catch { }
        var norm = path.Replace('\\', '/');
        var at = norm.LastIndexOf("/Media/", StringComparison.Ordinal);
        if (at >= 0)
        {
            var rest = norm[(at + "/Media/".Length)..].Replace('/', Path.DirectorySeparatorChar);
            var mine = Path.Combine(MediaDir, rest);
            if (File.Exists(mine)) return mine;
        }
        return null;
    }

    // MARK: Saving

    public void Save()
    {
        if (ReadOnly) { dirty.Clear(); showDirty = false; return; }
        var failed = new HashSet<Guid>();
        foreach (var id in dirty)
        {
            var p = Presentation(id);
            if (p is null) continue;
            try
            {
                var name = FileName(p);
                WriteAtomic(Path.Combine(PresentationsDir, name), Json.ToSwiftJson(p.Json));
                if (fileNames.TryGetValue(id, out var old) && !old.Equals(name, StringComparison.OrdinalIgnoreCase))
                    TryDelete(Path.Combine(PresentationsDir, old));
                fileNames[id] = name;
            }
            catch (Exception e)
            {
                failed.Add(id);
                Report($"{p.Name} could not be saved: {e.Message}");
            }
        }
        dirty.Clear();
        dirty.UnionWith(failed);

        if (showDirty && !showFileLocked)
        {
            try
            {
                WriteAtomic(ShowFile, Json.ToSwiftJson(Show.Json));
                showDirty = false;
            }
            catch (Exception e) { Report($"show.json could not be saved: {e.Message}"); }
        }
    }

    public bool HasUnsavedChanges => dirty.Count > 0 || showDirty;

    /// The file a presentation is saved in: its name, made safe for Windows and macOS, with " 2", " 3"... when another
    /// presentation already has that file. A file that already fits keeps its number, so names don't shuffle.
    public string FileName(Presentation p)
    {
        var sb = new StringBuilder();
        foreach (var c in p.Name)
        {
            if (char.IsControl(c)) continue;
            sb.Append(c is '/' or ':' or '\\' or '*' or '?' or '"' or '<' or '>' or '|' ? '-' : c);
        }
        var name = sb.ToString().Trim().TrimStart('.').TrimEnd('.', ' ');
        if (name.Length == 0) name = "Untitled";
        if (name.Length > 120) name = name[..120].Trim();
        if (IsReservedWindowsName(name)) name += " (song)";

        var taken = new HashSet<string>(fileNames.Where(kv => kv.Key != p.Id).Select(kv => kv.Value), StringComparer.OrdinalIgnoreCase);
        string Candidate(int n) => n == 1 ? $"{name}.json" : $"{name} {n}.json";
        if (fileNames.TryGetValue(p.Id, out var mine))
            for (var n = 1; n < 1000; n++)
                if (Candidate(n).Equals(mine, StringComparison.OrdinalIgnoreCase) && !taken.Contains(mine)) return Candidate(n);
        var k = 1;
        while (taken.Contains(Candidate(k))) k++;
        return Candidate(k);
    }

    private static bool IsReservedWindowsName(string s)
    {
        var u = s.ToUpperInvariant();
        return u is "CON" or "PRN" or "AUX" or "NUL" || (u.Length == 4 && (u.StartsWith("COM") || u.StartsWith("LPT")) && char.IsDigit(u[3]));
    }

    /// Written beside the file and then swapped in, so a crash or a full disk never leaves half a file.
    private static void WriteAtomic(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(tmp, path, null, ignoreMetadataErrors: true);
        else File.Move(tmp, path);
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var n = 2; ; n++)
        {
            var c = Path.Combine(dir, $"{stem} {n}{ext}");
            if (!File.Exists(c)) return c;
        }
    }

    private static void TryMove(string from, string to) { try { File.Move(from, to); } catch { } }
    private static void TryDelete(string path) { try { File.Delete(path); } catch { } }

    private void Report(string s) => Problems.Add(s);
}
