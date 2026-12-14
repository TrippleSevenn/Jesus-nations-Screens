using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// A throwaway copy of the fixture library (written the way the Mac app's encoder writes), per test.
public sealed class TempLibrary : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "jns-test-" + Guid.NewGuid().ToString("N"));

    public TempLibrary(bool withFixture = true)
    {
        Directory.CreateDirectory(Root);
        if (!withFixture) return;
        var src = Path.Combine(AppContext.BaseDirectory, "Fixtures", "MacLibrary");
        foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(Root, Path.GetRelativePath(src, f));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest);
        }
    }

    public void Dispose() { try { Directory.Delete(Root, true); } catch { } }
}

public class LibraryTests
{
    static readonly Guid Hymn = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001");
    static readonly Guid Notices = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000002");

    [Fact]
    public void ReadsAMacLibrary()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);

        Assert.Empty(lib.Problems);
        Assert.Equal(2, lib.Presentations.Count);
        var hymn = lib.Presentation(Hymn)!;
        Assert.Equal("Test Hymn", hymn.Name);
        Assert.Equal(PresentationKind.Song, hymn.Kind);
        Assert.Equal(2, hymn.Groups.Count);
        Assert.Equal("Chorus", hymn.Groups[1].Name);

        var pl = Assert.Single(lib.Show.Playlists);
        Assert.Equal("Sunday", pl.Name);
        Assert.Equal(new[] { PlaylistItemKind.Header, PlaylistItemKind.Presentation, PlaylistItemKind.Media, PlaylistItemKind.Presentation },
            pl.Items.Select(i => i.Kind));
        Assert.Equal("Worship", pl.Items[0].Text);
        Assert.Equal(Hymn, pl.Items[1].PresentationId);
        Assert.Equal(MediaKind.Video, pl.Items[2].Media!.Kind);
        Assert.False(pl.Items[2].Media!.Loop);

        var screens = lib.Show.Screens;
        Assert.Equal("Display EPSON PJ", screens[0].MacOutput);
        Assert.Equal("NDI Stream", screens[1].MacOutput);

        Assert.Equal("Lyrics", lib.DefaultTheme.Name);
        Assert.Equal(96, lib.DefaultTheme.Text.Size);
        Assert.Equal(0.4, lib.Show.SlideTransition.Seconds, 3);
    }

    [Fact]
    public void PlayOrderFollowsTheArrangement()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var hymn = lib.Presentation(Hymn)!;

        // Default arrangement: Verse 1, Chorus, Verse 1.
        Assert.Equal(new[] { "Verse 1", "Verse 1", "Chorus", "Verse 1", "Verse 1" }, hymn.Ordered().Select(s => s.Group.Name));
        // The playlist item's own arrangement: the chorus alone.
        var chorusOnly = Guid.Parse("CCCCCCCC-0000-4000-8000-000000000002");
        Assert.Equal(new[] { "Chorus" }, hymn.Ordered(chorusOnly).Select(s => s.Group.Name));
    }

    [Fact]
    public void ElementStyleOverridesTheTheme()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var hymn = lib.Presentation(Hymn)!;
        var chorus = hymn.Groups[1].Slides[0].Elements[0];
        var style = chorus.StyleWith(lib.ThemeFor(hymn));
        Assert.Equal(120, style.Size);
        Assert.Equal("CHORUS WORDS", style.Cased(chorus.Text));
        // A missing box is the safe area, as the Mac app reads it.
        Assert.Equal(Box.Safe, chorus.Box);
    }

    [Fact]
    public void SavingKeepsEverythingItDoesNotUnderstand()
    {
        using var t = new TempLibrary();
        var before = Json.ParseObject(File.ReadAllText(Path.Combine(t.Root, "show.json")));
        var lib = Library.Open(t.Root);
        lib.MarkShowChanged();
        var hymn = lib.Presentation(Hymn)!;
        hymn.Groups[0].Slides[0].SetText("Changed words");
        lib.MarkChanged(hymn);
        lib.Save();

        var after = Json.ParseObject(File.ReadAllText(Path.Combine(t.Root, "show.json")));
        Assert.True(JsonNode.DeepEquals(before, after));
        Assert.Equal(1, after.Obj("aFutureMacSetting")!.Arr("kept")![0]!.GetValue<int>());

        var saved = Json.ParseObject(File.ReadAllText(Path.Combine(t.Root, "Presentations", "Test Hymn.json")));
        Assert.Equal("Changed words", saved.Arr("groups")![0]!["slides"]![0]!["elements"]![0]!["text"]!.GetValue<string>());
        // A Swift enum and an action the Windows app doesn't run are written back as they were.
        Assert.NotNull(saved.Obj("build")!.Obj("theme"));
        Assert.Equal("media", saved.Arr("groups")![0]!["slides"]![1]!["actions"]![0]!["clear"]!["_0"]!.GetValue<string>());
    }

    [Fact]
    public void WritesJsonTheWayTheMacDoes()
    {
        using var t = new TempLibrary();
        var original = File.ReadAllText(Path.Combine(t.Root, "show.json")).TrimEnd();
        var lib = Library.Open(t.Root);
        lib.MarkShowChanged();
        lib.Save();
        // Sorted keys, `"key" : value`, escaped slashes and numbers as written: an untouched file comes out the same.
        Assert.Equal(original.Replace("\r\n", "\n"), File.ReadAllText(Path.Combine(t.Root, "show.json")).TrimEnd());
    }

    [Fact]
    public void ReadsUuidKeyedDictionaries()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var look = lib.Show.Json.Arr("looks")!.Objects().Single();
        var (screen, value) = Json.UuidDictionary(look["screens"]).Single();
        Assert.Equal(Guid.Parse("11111111-1111-4111-8111-111111111111"), screen);
        Assert.Equal(2, ((JsonObject)value!).Arr("layers")!.Count);
    }

    [Fact]
    public void FindsMediaInThisLibrarysMediaFolder()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        File.WriteAllText(Path.Combine(lib.MediaDir, "sky.jpg"), "x");
        var path = lib.Presentation(Hymn)!.Groups[1].Slides[0].Media!.Path;
        Assert.Equal(Path.Combine(lib.MediaDir, "sky.jpg"), lib.Resolve(path));
        Assert.Null(lib.Resolve("/Users/someone/elsewhere/missing.jpg"));
        Assert.Null(lib.Resolve("#FF0000"));
    }

    [Fact]
    public void ANewLibraryStartsWithStarterContent()
    {
        using var t = new TempLibrary(withFixture: false);
        var lib = Library.Open(t.Root);
        Assert.Contains(lib.Presentations, p => p.Name == "Amazing Grace");
        Assert.Single(lib.Show.Playlists);
        Assert.Equal(2, lib.Show.Screens.Count);
        Assert.True(File.Exists(Path.Combine(t.Root, "show.json")));
        Assert.True(File.Exists(Path.Combine(t.Root, "Presentations", "Amazing Grace.json")));

        // And it reads back the same.
        var again = Library.Open(t.Root);
        Assert.Equal(lib.Presentations.Select(p => p.Id).OrderBy(x => x), again.Presentations.Select(p => p.Id).OrderBy(x => x));
    }

    [Fact]
    public void AnUnreadableShowFileIsMovedAsideNotOverwritten()
    {
        using var t = new TempLibrary();
        File.WriteAllText(Path.Combine(t.Root, "show.json"), "{ not json");
        var lib = Library.Open(t.Root);
        Assert.Single(Directory.GetFiles(t.Root, "show.unreadable-*.json"));
        Assert.NotEmpty(lib.Problems);
    }

    [Fact]
    public void RenamingMovesTheFileAndNamesAreSafeOnWindows()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var hymn = lib.Presentation(Hymn)!;
        hymn.Name = "Test: Hymn? <new>";
        lib.MarkChanged(hymn);
        lib.Save();
        Assert.False(File.Exists(Path.Combine(t.Root, "Presentations", "Test Hymn.json")));
        Assert.True(File.Exists(Path.Combine(t.Root, "Presentations", "Test- Hymn- -new-.json")));
    }

    [Fact]
    public void TwoPresentationsWithOneNameGetTwoFiles()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        lib.Add(Lyrics.Parse("Notices", "Another"));
        lib.Save();
        Assert.True(File.Exists(Path.Combine(t.Root, "Presentations", "Notices.json")));
        Assert.True(File.Exists(Path.Combine(t.Root, "Presentations", "Notices 2.json")));
        Assert.Equal(3, Library.Open(t.Root).Presentations.Count);
    }

    [Fact]
    public void DeletingMovesToTheLibrarysTrashAndOutOfPlaylists()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        lib.Delete(lib.Presentation(Notices)!);
        lib.Save();
        Assert.True(File.Exists(Path.Combine(t.Root, "Trash", "Notices.json")));
        Assert.DoesNotContain(lib.Show.Playlists[0].Items, i => i.PresentationId == Notices);
    }

    [Fact]
    public void ReadOnlyNeverWrites()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        lib.ReadOnly = true;
        var path = Path.Combine(t.Root, "Presentations", "Test Hymn.json");
        var before = File.ReadAllText(path);
        var hymn = lib.Presentation(Hymn)!;
        hymn.Name = "Something else";
        lib.MarkChanged(hymn);
        lib.Save();
        Assert.Equal(before, File.ReadAllText(path));
    }

    [Fact]
    public void LockSeesAnotherComputer()
    {
        using var t = new TempLibrary();
        Assert.Null(LibraryLock.OtherHolder(t.Root));
        File.WriteAllText(Path.Combine(t.Root, LibraryLock.FileName),
            $"{{\"host\":\"Church-Mac\",\"pid\":123,\"at\":{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}");
        Assert.Equal("Church-Mac", LibraryLock.OtherHolder(t.Root)?.Host);
        // An old one has gone away.
        File.WriteAllText(Path.Combine(t.Root, LibraryLock.FileName),
            $"{{\"host\":\"Church-Mac\",\"pid\":123,\"at\":{DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds()}}}");
        Assert.Null(LibraryLock.OtherHolder(t.Root));
        // This copy's own lock is not another holder.
        LibraryLock.Touch(t.Root);
        Assert.Null(LibraryLock.OtherHolder(t.Root));
        LibraryLock.Release(t.Root);
        Assert.False(File.Exists(Path.Combine(t.Root, LibraryLock.FileName)));
    }

    [Fact]
    public void LocalSettingsRoundTrip()
    {
        using var t = new TempLibrary(withFixture: false);
        var file = Path.Combine(t.Root, "settings.json");
        var s = LocalSettings.Load(file);
        var id = Guid.NewGuid();
        s.Outputs[id] = @"\\.\DISPLAY2";
        s.LibraryPath = @"D:\Church\Library";
        s.Save();
        var back = LocalSettings.Load(file);
        Assert.Equal(@"\\.\DISPLAY2", back.OutputFor(id));
        Assert.Equal("none", back.OutputFor(Guid.NewGuid()));
        Assert.Equal(@"D:\Church\Library", back.LibraryPath);
    }

    [Fact]
    public void CamerasKeepTheMacsFormAndAName()
    {
        // The Mac writes a camera with only its device id in the path.
        var mac = MediaRef.From(JsonNode.Parse("""{"id":"AAAAAAAA-0000-4000-8000-000000000009","path":"camera:0x1420000046d0825","kind":"camera","loop":true,"muted":true}"""))!;
        Assert.Equal(MediaKind.Camera, mac.Kind);
        Assert.Equal("Camera", mac.Name);
        mac.Json["name"] = "Front of house";
        Assert.Equal("Front of house", mac.Name);
        Assert.Equal("camera:0x1420000046d0825", mac.Path);
    }

    [Fact]
    public void NdiSourcesKeepTheMacsFormAndReadShort()
    {
        var m = NdiNames.Ref("STUDIO-MAC.LOCAL (Program Out)");
        Assert.Equal("ndi:STUDIO-MAC.LOCAL (Program Out)", m.Path);
        Assert.Equal(MediaKind.Ndi, m.Kind);
        Assert.Equal("Program Out · studio-mac", m.Name);
        Assert.Equal("Plain", NdiNames.Short("Plain"));
        Assert.True(NdiNames.IsTarget("ndi") && NdiNames.IsTarget("ndi-alpha") && !NdiNames.IsTarget("window"));
    }

    [Fact]
    public void NdiAlphaIsSentStraight()
    {
        // Half-transparent white, premultiplied as WPF draws it, then opaque and clear pixels that stay as they are.
        byte[] px = [128, 128, 128, 128, 10, 20, 30, 255, 0, 0, 0, 0];
        NdiNames.Unpremultiply(px);
        Assert.Equal(new byte[] { 255, 255, 255, 128, 10, 20, 30, 255, 0, 0, 0, 0 }, px);
    }
}
