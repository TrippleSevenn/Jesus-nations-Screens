using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace JesusNations.Screens.Core;

// Overlays (props) and audience messages as the Mac app stores them in show.json ("props", "messages"). Read only:
// they are made on the Mac; the Windows app shows and hides them.

/// Slide elements shown over everything else on the audience screens, until hidden or their auto clear time is up.
public sealed class Prop
{
    public JsonObject Json { get; }
    public Prop(JsonObject json) => Json = json;

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name => Json.Str("name", "Prop");
    public IReadOnlyList<SlideElement> Elements => Json.Arr("elements").Objects().Select(o => new SlideElement(o)).ToList();
    /// Seconds on screen before it takes itself down; null stays up.
    public double? AutoClear => Json.Num("autoClear") is > 0 and var s ? s : null;

    public static IReadOnlyList<Prop> All(ShowConfig show) => show.Json.Arr("props").Objects().Select(o => new Prop(o)).ToList();

    public static Prop? Find(ShowConfig show, string name) => FindByName(All(show), name, p => p.Id, p => p.Name);

    internal static T? FindByName<T>(IReadOnlyList<T> all, string name, Func<T, Guid> id, Func<T, string> label) where T : class
    {
        name = name.Trim();
        if (Guid.TryParse(name, out var g)) return all.FirstOrDefault(x => id(x) == g);
        return all.FirstOrDefault(x => string.Equals(label(x), name, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(x => label(x).StartsWith(name, StringComparison.OrdinalIgnoreCase));
    }
}

/// A message to the room ("{Name}, please come to the kids check in"), in a bar over the slides. Its {fields} are filled
/// in by the operator; {Field=start} gives a field its starting words.
public sealed class MessageDef
{
    public JsonObject Json { get; }
    public MessageDef(JsonObject json) => Json = json;

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name => Json.Str("name", "Message");
    public string Template => Json.Str("template", "");
    public TextStyle Style => TextStyle.From(Json["style"]);
    public Box Box => Box.From(Json["box"]) ?? new Box(0, 960, 1920, 120);
    public Rgba Fill => Rgba.From(Json["fill"]) ?? new Rgba(0, 0, 0, 0.75);

    public static IReadOnlyList<MessageDef> All(ShowConfig show) => show.Json.Arr("messages").Objects().Select(o => new MessageDef(o)).ToList();

    public static MessageDef? Find(ShowConfig show, string name) => Prop.FindByName(All(show), name, m => m.Id, m => m.Name);

    private static readonly Regex Field = new(@"\{([^}]+)\}", RegexOptions.Compiled);

    private static (string Name, string Start) Split(string raw)
    {
        var eq = raw.IndexOf('=');
        return eq < 0 ? (raw, "") : (raw[..eq].Trim(), raw[(eq + 1)..]);
    }

    /// The fields the operator fills in, in order, once each, with their starting words. Live tokens ({time},
    /// {timer:Name}) fill themselves and aren't listed.
    public IReadOnlyList<(string Name, string Start)> Fields
    {
        get
        {
            var out_ = new List<(string, string)>();
            foreach (Match m in Field.Matches(Template))
            {
                var (name, start) = Split(m.Groups[1].Value);
                if (TextTokens.IsLive(name) || out_.Any(f => f.Item1 == name)) continue;
                out_.Add((name, start));
            }
            return out_;
        }
    }

    /// The words with the operator's values in place; a field left out keeps its starting words.
    public string Render(IReadOnlyDictionary<string, string> values)
    {
        var s = Field.Replace(Template, m =>
        {
            var raw = m.Groups[1].Value;
            if (!raw.Contains('=')) return m.Value;
            var (name, start) = Split(raw);
            return values.TryGetValue(name, out var v) ? v : start;
        });
        foreach (var (k, v) in values) s = s.Replace("{" + k + "}", v);
        return s;
    }
}

/// A message on the audience screens now.
public sealed record LiveMessage(Guid Id, string Text);
