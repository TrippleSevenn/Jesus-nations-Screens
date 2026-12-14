using System.IO;
using JesusNations.Screens.Core;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace JesusNations.Screens.Windows;

/// A PDF as a deck, one picture per page, as the Mac imports one: each page is drawn on white, fitted inside twice
/// the 1920×1080 canvas so 4K outputs stay sharp, with Windows' own PDF renderer (Windows.Data.Pdf).
public static class PdfImport
{
    public static async Task<Presentation> Deck(string path, string mediaDir, Func<string, (double W, double H)?> pixelSize)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        PdfDocument doc;
        try { doc = await PdfDocument.LoadFromFileAsync(await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path))); }
        catch (Exception) { throw new ImportException($"{Path.GetFileName(path)} couldn't be read as a PDF (it may be damaged or have a password)."); }

        var temp = Path.Combine(Path.GetTempPath(), "jns-pdf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var pages = new List<string>();
            for (uint i = 0; i < doc.PageCount; i++)
            {
                using var page = doc.GetPage(i);
                var size = page.Size;
                if (size.Width <= 0 || size.Height <= 0) continue;
                var scale = Math.Min(3840 / size.Width, 2160 / size.Height);
                var options = new PdfPageRenderOptions
                {
                    DestinationWidth = (uint)Math.Round(size.Width * scale),
                    DestinationHeight = (uint)Math.Round(size.Height * scale),
                    BackgroundColor = global::Windows.UI.Color.FromArgb(255, 255, 255, 255),
                };
                var file = Path.Combine(temp, $"Page {i + 1:000}.png");
                using (var stream = new InMemoryRandomAccessStream())
                {
                    await page.RenderToStreamAsync(stream, options);   // PNG unless another encoder is asked for
                    using var output = File.Create(file);
                    await stream.AsStreamForRead().CopyToAsync(output);
                }
                pages.Add(file);
            }
            if (pages.Count == 0) throw new ImportException($"{Path.GetFileName(path)} has no pages to show.");
            // The deck copies the pages into the library's Media folder.
            return ImageImport.Deck(name, pages, mediaDir, pixelSize);
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }
}
