using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// Reading and writing the JSON the Mac app writes with Swift's JSONEncoder.
///
/// Every stored value is kept as a JsonNode tree and the model types are views over it, so a field the Windows
/// app doesn't know about (a newer Mac feature) is written back exactly as it was read. Swift's encoding rules
/// the views rely on:
///   - UUIDs are upper case strings ("E621E1F8-C36C-495A-93FC-0C247A3E6E5F").
///   - Dates are ISO 8601 ("2026-12-01T10:00:00Z").
///   - An enum with associated values is an object with one key, the case name, holding its values by label,
///     or "_0", "_1"... when unlabelled: {"presentation":{"_0":"E621..."}}. A case with none is {"none":{}}.
///   - A dictionary whose keys are not strings (UUID keys) is a flat array: [key, value, key, value].
public static class Json
{
    public static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = false };
    public static readonly JsonDocumentOptions DocOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static JsonObject ParseObject(string text) =>
        JsonNode.Parse(text, NodeOptions, DocOptions) as JsonObject ?? throw new JsonException("Not a JSON object");

    // MARK: Reading, leniently: a missing or wrong-typed value gives the fallback, as the Mac app's decoders do.

    public static string? Str(this JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static string Str(this JsonObject o, string key, string fallback) => o.Str(key) ?? fallback;

    public static double? Num(this JsonObject o, string key) => Num(o[key]);

    public static double Num(this JsonObject o, string key, double fallback) => o.Num(key) ?? fallback;

    public static double? Num(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        if (v.TryGetValue<double>(out var d)) return d;
        // Values made in memory keep their own type (an int stays an int).
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<long>(out var l)) return l;
        if (v.TryGetValue<float>(out var f)) return f;
        if (v.TryGetValue<decimal>(out var m)) return (double)m;
        if (v.TryGetValue<JsonElement>(out var e) && e.ValueKind == JsonValueKind.Number) return e.GetDouble();
        return null;
    }

    public static bool Bool(this JsonObject o, string key, bool fallback) =>
        o[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback;

    public static Guid? Id(this JsonObject o, string key) =>
        Guid.TryParse(o.Str(key), out var g) ? g : null;

    public static JsonObject? Obj(this JsonObject o, string key) => o[key] as JsonObject;

    public static JsonArray? Arr(this JsonObject o, string key) => o[key] as JsonArray;

    /// The array at `key`, made when missing, so a view can add to it.
    public static JsonArray ArrMake(this JsonObject o, string key)
    {
        if (o[key] is JsonArray a) return a;
        a = new JsonArray();
        o[key] = a;
        return a;
    }

    public static IEnumerable<JsonObject> Objects(this JsonArray? a) =>
        a is null ? Enumerable.Empty<JsonObject>() : a.OfType<JsonObject>();

    // MARK: Writing

    public static string IdString(Guid g) => g.ToString("D").ToUpperInvariant();

    public static string DateString(DateTimeOffset d) =>
        d.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static void SetOrRemove(this JsonObject o, string key, JsonNode? value)
    {
        if (value is null) o.Remove(key); else o[key] = value;
    }

    // MARK: Swift enums

    /// The case name and its values of a Swift enum value, or null when it isn't one.
    public static (string Case, JsonObject Values)? SwiftCase(JsonNode? n)
    {
        if (n is not JsonObject o || o.Count != 1) return null;
        var (k, v) = o.First();
        return (k, v as JsonObject ?? new JsonObject());
    }

    /// A Swift enum value: {"case": {"_0": first, ...}}.
    public static JsonObject SwiftCase(string name, params JsonNode?[] unlabelled)
    {
        var values = new JsonObject();
        for (var i = 0; i < unlabelled.Length; i++) values["_" + i] = unlabelled[i];
        return new JsonObject { [name] = values };
    }

    /// A Swift dictionary with UUID keys, stored as [key, value, key, value].
    public static IEnumerable<(Guid Key, JsonNode? Value)> UuidDictionary(JsonNode? n)
    {
        if (n is not JsonArray a) yield break;
        for (var i = 0; i + 1 < a.Count; i += 2)
            if (a[i] is JsonValue kv && kv.TryGetValue<string>(out var ks) && Guid.TryParse(ks, out var g))
                yield return (g, a[i + 1]);
    }

    /// Text as Swift's JSONEncoder writes it with [.prettyPrinted, .sortedKeys]: two space indents, `"key" : value`,
    /// keys in order, "/" escaped. Keeping to it means a library shared between a Mac and a PC (a synced folder)
    /// doesn't show every file as changed after each save.
    public static string ToSwiftJson(JsonNode? node)
    {
        var sb = new StringBuilder();
        Write(sb, node, 0);
        return sb.ToString();
    }

    private static void Write(StringBuilder sb, JsonNode? node, int depth)
    {
        switch (node)
        {
            case null:
                sb.Append("null");
                break;
            case JsonObject o:
                if (o.Count == 0) { sb.Append("{\n\n").Append(' ', depth * 2).Append('}'); break; }
                sb.Append("{\n");
                var keys = o.Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
                for (var i = 0; i < keys.Count; i++)
                {
                    sb.Append(' ', (depth + 1) * 2);
                    WriteString(sb, keys[i]);
                    sb.Append(" : ");
                    Write(sb, o[keys[i]], depth + 1);
                    if (i < keys.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', depth * 2).Append('}');
                break;
            case JsonArray a:
                if (a.Count == 0) { sb.Append("[\n\n").Append(' ', depth * 2).Append(']'); break; }
                sb.Append("[\n");
                for (var i = 0; i < a.Count; i++)
                {
                    sb.Append(' ', (depth + 1) * 2);
                    Write(sb, a[i], depth + 1);
                    if (i < a.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', depth * 2).Append(']');
                break;
            case JsonValue v:
                WriteValue(sb, v);
                break;
        }
    }

    private static void WriteValue(StringBuilder sb, JsonValue v)
    {
        if (v.TryGetValue<JsonElement>(out var e))
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.String: WriteString(sb, e.GetString()!); return;
                case JsonValueKind.Number: sb.Append(e.GetRawText()); return;   // exactly as read
                case JsonValueKind.True: sb.Append("true"); return;
                case JsonValueKind.False: sb.Append("false"); return;
                default: sb.Append("null"); return;
            }
        }
        if (v.TryGetValue<string>(out var s)) { WriteString(sb, s); return; }
        if (v.TryGetValue<bool>(out var b)) { sb.Append(b ? "true" : "false"); return; }
        if (v.TryGetValue<int>(out var i)) { sb.Append(i.ToString(CultureInfo.InvariantCulture)); return; }
        if (v.TryGetValue<long>(out var l)) { sb.Append(l.ToString(CultureInfo.InvariantCulture)); return; }
        if (v.TryGetValue<double>(out var d)) { sb.Append(FormatDouble(d)); return; }
        if (v.TryGetValue<float>(out var f)) { sb.Append(FormatDouble(f)); return; }
        sb.Append(v.ToJsonString());
    }

    /// A whole number without a point (Swift writes 1920 for 1920.0), anything else in its shortest form.
    public static string FormatDouble(double d)
    {
        if (double.IsNaN(d) || double.IsInfinity(d)) return "0";
        if (d == Math.Floor(d) && Math.Abs(d) < 1e15) return ((long)d).ToString(CultureInfo.InvariantCulture);
        return d.ToString("R", CultureInfo.InvariantCulture);
    }

    private static void WriteString(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '/': sb.Append("\\/"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }
}
