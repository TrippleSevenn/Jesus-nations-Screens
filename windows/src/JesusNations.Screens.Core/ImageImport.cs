using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// Pictures as slides: images chosen together or a folder of them become one presentation, one slide per picture in
/// name order (so 10 follows 9). Each is copied into the library's Media folder, in a folder of its own, so the deck
/// no longer depends on Downloads. The pictures sit on the slide layer, fitted to the canvas.
public static class ImageImport
{
    public static readonly string[] Extensions = { ".jpg", ".jpeg", ".png", ".heic", ".tif", ".tiff", ".gif", ".bmp", ".webp" };
    private const double CanvasW = 1920, CanvasH = 1080;

    public static bool IsImage(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// File names compared as people read them: numbers by value, so "Slide 10" follows "Slide 9".
    public static int NaturalCompare(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                var si = i; while (i < a.Length && char.IsDigit(a[i])) i++;
                var sj = j; while (j < b.Length && char.IsDigit(b[j])) j++;
                var na = a[si..i].TrimStart('0'); var nb = b[sj..j].TrimStart('0');
                if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                var c = string.CompareOrdinal(na, nb);
                if (c != 0) return c;
            }
            else
            {
                var c = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    public static IReadOnlyList<string> Ordered(IEnumerable<string> paths) =>
        paths.OrderBy(Path.GetFileName, Comparer<string?>.Create((x, y) => NaturalCompare(x ?? "", y ?? ""))).ToList();

    /// Every picture in a folder and its subfolders, leaving out a zip's __MACOSX copies and hidden files.
    public static IReadOnlyList<string> Images(string folder) => Ordered(
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => IsImage(f) && !f.Replace('\\', '/').Contains("/__MACOSX/") && !Path.GetFileName(f).StartsWith('.')));

    /// A name for pictures chosen on their own: what their names share ("Easter 1.png", "Easter 2.png" make
    /// "Easter"), or "Pictures".
    public static string Name(IReadOnlyList<string> paths)
    {
        var stems = paths.Select(Path.GetFileNameWithoutExtension).Select(s => s ?? "").ToList();
        if (stems.Count == 0) return "Pictures";
        var common = stems[0];
        foreach (var s in stems.Skip(1))
        {
            var n = 0;
            while (n < common.Length && n < s.Length && common[n] == s[n]) n++;
            common = common[..n];
        }
        if (stems.Count == 1) return common;
        var trimmed = common.Trim(" -_.(0123456789".ToCharArray());
        return trimmed.Length == 0 ? "Pictures" : trimmed;
    }

    /// Copies the pictures into a new folder under `mediaDir` and makes the deck. `pixelSize` gives a picture's
    /// width and height (null when it can't be read: it is then fitted as a 16:9 picture).
    public static Presentation Deck(string name, IReadOnlyList<string> images, string mediaDir, Func<string, (double W, double H)?> pixelSize)
    {
        if (images.Count == 0) throw new ImportException($"{name} has no pictures in it.");
        var clean = string.Concat((name.Length == 0 ? "Pictures" : name).Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or ':' ? '-' : c));
        var dir = Path.Combine(mediaDir, clean);
        for (var n = 2; Directory.Exists(dir); n++) dir = Path.Combine(mediaDir, $"{clean} {n}");
        Directory.CreateDirectory(dir);

        var group = SlideGroup.Make("Slides");
        foreach (var src in images)
        {
            var dest = Path.Combine(dir, Path.GetFileName(src));
            for (var n = 2; File.Exists(dest); n++)
                dest = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(src)} {n}{Path.GetExtension(src)}");
            File.Copy(src, dest);

            var aspect = CanvasW / CanvasH;
            if (pixelSize(dest) is { } size && size.H > 0 && size.W > 0) aspect = size.W / size.H;
            double w = CanvasW, h = w / aspect;
            if (h > CanvasH) { h = CanvasH; w = h * aspect; }
            var stem = Path.GetFileNameWithoutExtension(src);
            var media = new JsonObject
            {
                ["id"] = Json.IdString(Guid.NewGuid()), ["path"] = dest, ["kind"] = "image", ["loop"] = false, ["muted"] = false,
            };
            var element = new JsonObject
            {
                ["id"] = Json.IdString(Guid.NewGuid()), ["kind"] = "media", ["name"] = stem,
                ["box"] = new Box((CanvasW - w) / 2, (CanvasH - h) / 2, w, h).ToJson(), ["media"] = media,
            };
            var slide = Slide.MakeText("", stem);
            slide.Json["elements"] = new JsonArray(element);
            group.Add(slide);
        }
        var p = Presentation.Make(name, PresentationKind.Other);
        p.Add(group);
        return p;
    }
}
