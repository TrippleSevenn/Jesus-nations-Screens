using System.Text.RegularExpressions;

namespace JesusNations.Screens.Core;

/// Pasted words into a song: a line in brackets ("[Chorus]") or a known section name on its own line ("Verse 2",
/// "Chorus:") starts a group, and a blank line starts a new slide. Words before any heading go in "Verse 1".
public static partial class Lyrics
{
    [GeneratedRegex(@"^\s*\[(.+?)\]\s*$")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"^\s*((verse|chorus|pre-?chorus|bridge|tag|intro|outro|ending|interlude|instrumental|vamp|refrain|title)(\s*\d+)?)\s*:?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SectionName();

    public static Presentation Parse(string name, string text, PresentationKind kind = PresentationKind.Song)
    {
        var p = Presentation.Make(name, kind);
        SlideGroup? group = null;
        var lines = new List<string>();

        void Flush()
        {
            if (lines.Count == 0) return;
            group ??= Start(kind == PresentationKind.Song ? "Verse 1" : "Slides");
            group.Add(Slide.MakeText(string.Join("\n", lines)));
            lines.Clear();
        }

        SlideGroup Start(string groupName)
        {
            var g = SlideGroup.Make(groupName);
            p.Add(g);
            return g;
        }

        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.TrimEnd();
            var heading = Bracketed().Match(line) is { Success: true } b ? b.Groups[1].Value.Trim()
                : SectionName().Match(line) is { Success: true } s ? Tidy(s.Groups[1].Value) : null;
            if (heading is not null)
            {
                Flush();
                group = Start(heading);
            }
            else if (line.Trim().Length == 0)
            {
                Flush();
            }
            else
            {
                lines.Add(line.Trim());
            }
        }
        Flush();
        return p;
    }

    private static string Tidy(string s)
    {
        s = Regex.Replace(s.Trim(), @"\s+", " ");
        return char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();
    }
}

public static partial class Lyrics
{
    /// A presentation's words as text to edit: "[Group]" headings, a blank line between slides.
    public static string ToText(Presentation p)
    {
        var parts = new List<string>();
        foreach (var g in p.Groups)
        {
            var slides = g.Slides.Select(s => s.PlainText).ToList();
            parts.Add($"[{g.Name}]\n" + string.Join("\n\n", slides));
        }
        return string.Join("\n\n", parts);
    }

    /// New words into an existing presentation. Groups and slides are matched by position (a group also by name),
    /// and a matched one keeps its id, media, actions, notes, timings and design, so arrangements and everything the
    /// Mac app set on it survive; only the words change. Groups and slides beyond the new text are removed.
    public static void Apply(Presentation p, string text)
    {
        var parsed = Parse(p.Name, text, p.Kind);
        var oldGroups = p.Groups.ToList();
        var used = new HashSet<Guid>();
        var newGroups = new System.Text.Json.Nodes.JsonArray();
        for (var gi = 0; gi < parsed.Groups.Count; gi++)
        {
            var pg = parsed.Groups[gi];
            // The same name at this position, else the next unused group with this name, else a new one.
            var match = (gi < oldGroups.Count && oldGroups[gi].Name == pg.Name && !used.Contains(oldGroups[gi].Id) ? oldGroups[gi] : null)
                ?? oldGroups.FirstOrDefault(g => g.Name == pg.Name && !used.Contains(g.Id));
            if (match is null)
            {
                newGroups.Add(pg.Json.DeepClone());
                continue;
            }
            used.Add(match.Id);
            var oldSlides = match.Slides;
            var slides = new System.Text.Json.Nodes.JsonArray();
            for (var si = 0; si < pg.Slides.Count; si++)
            {
                if (si < oldSlides.Count)
                {
                    var keep = (System.Text.Json.Nodes.JsonObject)oldSlides[si].Json.DeepClone();
                    var s = new Slide(keep);
                    if (s.PlainText != pg.Slides[si].PlainText) s.SetText(pg.Slides[si].PlainText);
                    slides.Add(keep);
                }
                else slides.Add(pg.Slides[si].Json.DeepClone());
            }
            var g = (System.Text.Json.Nodes.JsonObject)match.Json.DeepClone();
            g["slides"] = slides;
            newGroups.Add(g);
        }
        p.Json["groups"] = newGroups;
        // Arrangements keep only groups that are still here.
        var ids = new HashSet<string>(newGroups.OfType<System.Text.Json.Nodes.JsonObject>().Select(o => o.Str("id") ?? ""));
        foreach (var a in p.Json.Arr("arrangements").Objects())
            if (a.Arr("groupIDs") is { } gids)
                foreach (var n in gids.ToList())
                    if (n is null || !ids.Contains(n.GetValue<string>())) gids.Remove(n);
    }
}
