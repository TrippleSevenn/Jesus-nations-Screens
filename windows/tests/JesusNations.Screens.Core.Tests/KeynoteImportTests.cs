using System.IO.Compression;
using System.Text;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Keynote files built here in the layout the importer reads (IWA chunks of Snappy-compressed archives), with
/// invented words.
public class KeynoteImportTests
{
    /// Snappy as literals only, with one back-reference copy to test overlapping copies.
    private static byte[] Snappy(byte[] raw)
    {
        var o = new List<byte>();
        var n = (ulong)raw.Length;
        while (n >= 0x80) { o.Add((byte)(n | 0x80)); n >>= 7; }
        o.Add((byte)n);
        for (var i = 0; i < raw.Length; i += 60)
        {
            var len = Math.Min(60, raw.Length - i);
            o.Add((byte)((len - 1) << 2));
            o.AddRange(raw.Skip(i).Take(len));
        }
        return o.ToArray();
    }

    private static byte[] Iwa(byte[] raw)
    {
        var s = Snappy(raw);
        return [0, (byte)s.Length, (byte)(s.Length >> 8), (byte)(s.Length >> 16), .. s];
    }

    /// One archive of text records: ArchiveInfo {2 MessageInfo {1 type, 3 length}} then the payloads.
    private static byte[] Archive(params (int Kind, string Text)[] stories)
    {
        var payloads = stories.Select(s => new Pb().Int(1, s.Kind).Str(3, s.Text).ToArray()).ToList();
        var info = new Pb();
        foreach (var p in payloads) info.Msg(2, new Pb().Int(1, 2001).Int(3, p.Length));
        var head = info.ToArray();
        var o = new List<byte>();
        var n = (ulong)head.Length;
        while (n >= 0x80) { o.Add((byte)(n | 0x80)); n >>= 7; }
        o.Add((byte)n);
        o.AddRange(head);
        foreach (var p in payloads) o.AddRange(p);
        return o.ToArray();
    }

    [Fact]
    public void SnappyCopiesThatOverlap()
    {
        // "ab" then a copy of 6 from 2 back: "abababab".
        byte[] s = [8, (1 << 2) | 0, (byte)'a', (byte)'b', (byte)(((6 - 4) << 2) | 1), 2];
        Assert.Equal("abababab", Encoding.ASCII.GetString(KeynoteImport.Snappy(s)!));
        Assert.Null(KeynoteImport.Snappy([9, 0, (byte)'a']));   // says 9 bytes, makes 1
    }

    [Fact]
    public void SlidesInTheDocumentsOrderWithNotes()
    {
        // The document lists slide 7 before slide 3.
        var doc = new Pb().Int(1, 7).Int(1, 3).ToArray();
        var file = Path.Combine(Path.GetTempPath(), "jns-key-" + Guid.NewGuid().ToString("N") + ".key");
        try
        {
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                void Add(string name, byte[] data) { using var s = zip.CreateEntry(name).Open(); s.Write(data); }
                Add("Index/Document.iwa", Iwa(doc));
                Add("Index/Slide-3.iwa", Iwa(Archive((0, "Second slide"), (4, "Say thanks"))));
                Add("Index/Slide-7.iwa", Iwa(Archive((0, "Welcome home\u2029to the morning"), (3, "Title"))));
                Add("Index/TemplateSlide-9.iwa", Iwa(Archive((0, "Layout only"))));
            }
            var p = TextImport.Any(file);
            Assert.Equal(PresentationKind.Message, p.Kind);
            var slides = p.Groups.Single().Slides;
            Assert.Equal(2, slides.Count);
            Assert.Equal("Welcome home\nto the morning", slides[0].PlainText);    // "Title" is Keynote's own prompt
            Assert.Equal("Welcome home", slides[0].Label);
            Assert.Equal("Second slide", slides[1].PlainText);
            Assert.Equal("Say thanks", slides[1].Notes);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void NotAKeynoteFileSaysSo()
    {
        var file = Path.Combine(Path.GetTempPath(), "jns-key-" + Guid.NewGuid().ToString("N") + ".key");
        File.WriteAllText(file, "not a zip");
        try { Assert.Contains("Could not read", Assert.Throws<ImportException>(() => TextImport.Any(file)).Message); }
        finally { File.Delete(file); }
    }
}
