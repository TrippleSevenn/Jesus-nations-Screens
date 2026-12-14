using System.IO.Compression;
using System.Text;

namespace JesusNations.Screens.Core;

/// Keynote `.key` files, without Keynote, ported from the Mac app's KeynoteImport and PagesReader. A .key is a zip
/// (or an older package folder) of IWA files: Snappy-compressed protobuf archives. Each slide is
/// Index/Slide-<id>.iwa; slides are ordered by where their ids are first referenced in Index/Document.iwa. Text lives
/// in records of type 2001: field 1 is the kind (0 body, 3 text box, 4 note), field 3 the text. Notes become the
/// slide's stage notes.
public static class KeynoteImport
{
    public static Presentation FromFile(string path)
    {
        var file = Path.GetFileName(path.TrimEnd('\\', '/'));
        var name = Path.GetFileNameWithoutExtension(file);
        Dictionary<string, byte[]> files;
        try { files = Entries(path); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { throw ImportException.Unreadable(file); }
        return FromEntries(files, name, file);
    }

    public static Presentation FromEntries(Dictionary<string, byte[]> files, string name, string file)
    {
        if (!files.TryGetValue("Index/Document.iwa", out var docData) || DecodeIwa(docData) is not { } doc)
            throw ImportException.Unreadable(file);

        var slides = files
            .Where(f => f.Key.StartsWith("Index/Slide", StringComparison.Ordinal) && f.Key.EndsWith(".iwa", StringComparison.Ordinal) && !f.Key.Contains("Template"))
            .Select(f =>
            {
                var stem = f.Key["Index/Slide".Length..^".iwa".Length].TrimStart('-');
                return (Id: long.TryParse(stem, out var id) ? id : long.MaxValue, Data: f.Value);
            })
            .OrderBy(s => FirstReference(s.Id, doc))
            .ToList();

        var group = SlideGroup.Make("Slides");
        group.Json["color"] = SlideGroup.DefaultColor("Title").ToJson();
        foreach (var (_, data) in slides)
        {
            if (DecodeIwa(data) is not { } decoded) continue;
            var stories = Storages(decoded);
            var shown = stories.Where(s => s.Kind != 4).Select(s => s.Text).Where(t => !IsPlaceholder(t)).ToList();
            var notes = string.Join("\n", stories.Where(s => s.Kind == 4).Select(s => s.Text));
            var first = shown.FirstOrDefault()?.Split('\n')[0] ?? "";
            var slide = Slide.MakeText(string.Join("\n\n", shown), first.Length > 40 ? first[..40] : first);
            slide.Notes = notes;
            group.Add(slide);
        }
        if (group.Slides.Count == 0) throw ImportException.Unreadable(file);
        var p = Presentation.Make(name, PresentationKind.Message);
        p.Json.Remove("themeID");   // follows its type's theme
        p.Add(group);
        return p;
    }

    /// Every Index/*.iwa member, from a zip or a package folder (whose Index may itself be zipped).
    public static Dictionary<string, byte[]> Entries(string path)
    {
        var output = new Dictionary<string, byte[]>();
        if (Directory.Exists(path))
        {
            var index = Path.Combine(path, "Index");
            if (Directory.Exists(index))
                foreach (var f in Directory.GetFiles(index, "*.iwa")) output["Index/" + Path.GetFileName(f)] = File.ReadAllBytes(f);
            var zipped = Path.Combine(path, "Index.zip");
            if (output.Count == 0 && File.Exists(zipped)) return Entries(zipped);
            return output;
        }
        using var zip = ZipFile.OpenRead(path);
        foreach (var e in zip.Entries)
        {
            var n = e.FullName.Replace('\\', '/');
            if (!n.StartsWith("Index/", StringComparison.Ordinal) || !n.EndsWith(".iwa", StringComparison.Ordinal) || n.Count(c => c == '/') != 1) continue;
            using var s = e.Open();
            using var m = new MemoryStream();
            s.CopyTo(m);
            output[n] = m.ToArray();
        }
        if (output.Count == 0) throw new InvalidDataException();
        return output;
    }

    /// Where `08 <varint id>` first appears in the document: the order slides are listed in.
    public static int FirstReference(long id, byte[] b)
    {
        if (id == long.MaxValue) return int.MaxValue;
        var pat = new List<byte> { 0x08 };
        var v = (ulong)id;
        do { var c = (byte)(v & 0x7F); v >>= 7; if (v > 0) c |= 0x80; pat.Add(c); } while (v > 0);
        var hit = b.AsSpan().IndexOf(pat.ToArray());
        return hit < 0 ? int.MaxValue : hit;
    }

    public readonly record struct Storage(long Kind, string Text);

    /// Walks an IWA stream: [varint length][ArchiveInfo][payloads...]. ArchiveInfo field 2 lists MessageInfo
    /// {1 type, 3 length} for the payloads that follow.
    public static List<Storage> Storages(byte[] b)
    {
        var i = 0;
        var output = new List<Storage>();
        long? Varint()
        {
            long r = 0; var shift = 0;
            while (i < b.Length)
            {
                var c = b[i++];
                r |= (long)(c & 0x7F) << shift;
                if (c < 0x80) return r;
                shift += 7;
                if (shift > 56) return null;
            }
            return null;
        }
        while (i < b.Length)
        {
            if (Varint() is not { } infoLen || infoLen < 0 || i + infoLen > b.Length) break;
            var info = new PBMessage(b, i, (int)infoLen);
            i += (int)infoLen;
            foreach (var mi in info.Messages(2))
            {
                long type = mi.Int(1) ?? 0, len = mi.Int(3) ?? 0;
                if (len < 0 || i + len > b.Length) return output;
                if (type == 2001)
                {
                    var m = new PBMessage(b, i, (int)len);
                    var text = string.Concat(m.All(3).Where(v => v.Bytes is not null).Select(v => Encoding.UTF8.GetString(v.Bytes!)));
                    var clean = text.Replace('\u2029', '\n').Replace('\u2028', '\n').Replace("\uFFFC", "").Trim();
                    if (clean.Length > 0) output.Add(new Storage(m.Int(1) ?? 0, clean));
                }
                i += (int)len;
            }
        }
        return output;
    }

    /// Keynote's own empty-placeholder prompts.
    public static bool IsPlaceholder(string s) =>
        s is "Slide Title" or "Slide Subtitle" or "Slide Body" or "Title" or "Body" or "Double-tap to edit";

    /// IWA chunks: one byte 0x00, a 3 byte little-endian length, then raw Snappy.
    public static byte[]? DecodeIwa(byte[] b)
    {
        var i = 0;
        var output = new List<byte>();
        while (i + 4 <= b.Length)
        {
            if (b[i] != 0) return output.Count == 0 ? null : output.ToArray();
            var n = b[i + 1] | b[i + 2] << 8 | b[i + 3] << 16;
            i += 4;
            if (i + n > b.Length || Snappy(b.AsSpan(i, n)) is not { } chunk) return output.Count == 0 ? null : output.ToArray();
            output.AddRange(chunk);
            i += n;
        }
        return output.ToArray();
    }

    /// Raw Snappy decompression.
    public static byte[]? Snappy(ReadOnlySpan<byte> s)
    {
        var i = 0;
        long length = 0; var shift = 0;
        while (i < s.Length)
        {
            var c = s[i++];
            length |= (long)(c & 0x7F) << shift;
            if (c < 0x80) break;
            shift += 7;
            if (shift > 35) return null;
        }
        // A block can't be larger than this, so a bogus length can't take the memory.
        var output = new List<byte>((int)Math.Min(length, (long)s.Length * 255));
        while (i < s.Length)
        {
            var tag = s[i++];
            int len, off;
            switch (tag & 3)
            {
                case 0:   // literal
                    len = tag >> 2;
                    if (len >= 60)
                    {
                        var extra = len - 59;
                        if (i + extra > s.Length) return null;
                        len = 0;
                        for (var k = 0; k < extra; k++) len |= s[i + k] << (8 * k);
                        i += extra;
                    }
                    len += 1;
                    if (len <= 0 || i + len > s.Length) return null;
                    for (var k = 0; k < len; k++) output.Add(s[i + k]);
                    i += len;
                    continue;
                case 1:   // copy, 1 byte offset
                    if (i >= s.Length) return null;
                    len = ((tag >> 2) & 7) + 4;
                    off = (tag >> 5) << 8 | s[i++];
                    break;
                case 2:   // copy, 2 byte offset
                    if (i + 2 > s.Length) return null;
                    len = (tag >> 2) + 1;
                    off = s[i] | s[i + 1] << 8; i += 2;
                    break;
                default:  // copy, 4 byte offset
                    if (i + 4 > s.Length) return null;
                    len = (tag >> 2) + 1;
                    off = s[i] | s[i + 1] << 8 | s[i + 2] << 16 | s[i + 3] << 24; i += 4;
                    break;
            }
            if (off <= 0 || off > output.Count) return null;
            var start = output.Count - off;
            for (var k = 0; k < len; k++) output.Add(output[start + k]);   // may overlap itself
        }
        return output.Count == length ? output.ToArray() : null;
    }
}
