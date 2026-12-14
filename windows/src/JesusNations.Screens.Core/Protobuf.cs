namespace JesusNations.Screens.Core;

/// A raw protobuf wire format reader, for files that come without a schema (ProPresenter 7). Fields are looked
/// up by number. Every accessor is forgiving: a missing or malformed field reads as null or empty, never a throw.
public sealed class PBMessage
{
    public enum WireKind { Varint, Fixed64, Bytes, Fixed32 }

    /// One field as it was on the wire: a number for varints and fixed values, bytes for length-delimited ones.
    public readonly record struct Value(WireKind Kind, ulong Number, byte[]? Bytes);

    public readonly record struct Field(int Number, Value Value);

    public IReadOnlyList<Field> Fields { get; }
    /// False when the bytes stopped parsing part way through. The fields read before that point are kept.
    public bool Complete { get; }

    public PBMessage(byte[] b) : this(b, 0, b.Length) { }

    public PBMessage(byte[] b, int start, int length)
    {
        var output = new List<Field>();
        var i = start;
        var end = start + length;
        var ok = true;

        bool ReadVarint(out ulong r)
        {
            r = 0;
            var shift = 0;
            while (i < end)
            {
                var c = b[i++];
                if (shift < 64) r |= (ulong)(c & 0x7f) << shift;
                if (c < 0x80) return true;
                shift += 7;
                if (shift > 70) return false;
            }
            return false;
        }

        while (i < end)
        {
            if (!ReadVarint(out var key)) { ok = false; break; }
            var number = unchecked((int)(key >> 3));
            if (number <= 0) { ok = false; break; }
            var stop = false;
            switch (key & 7)
            {
                case 0:
                    if (!ReadVarint(out var v)) { ok = false; stop = true; break; }
                    output.Add(new Field(number, new Value(WireKind.Varint, v, null)));
                    break;
                case 1:
                {
                    if (i + 8 > end) { ok = false; stop = true; break; }
                    ulong x = 0;
                    for (var k = 0; k < 8; k++) x |= (ulong)b[i + k] << (8 * k);
                    i += 8;
                    output.Add(new Field(number, new Value(WireKind.Fixed64, x, null)));
                    break;
                }
                case 2:
                {
                    if (!ReadVarint(out var n) || n > (ulong)(end - i)) { ok = false; stop = true; break; }
                    var bytes = new byte[(int)n];
                    Array.Copy(b, i, bytes, 0, (int)n);
                    i += (int)n;
                    output.Add(new Field(number, new Value(WireKind.Bytes, 0, bytes)));
                    break;
                }
                case 5:
                {
                    if (i + 4 > end) { ok = false; stop = true; break; }
                    uint x = 0;
                    for (var k = 0; k < 4; k++) x |= (uint)b[i + k] << (8 * k);
                    i += 4;
                    output.Add(new Field(number, new Value(WireKind.Fixed32, x, null)));
                    break;
                }
                default:
                    ok = false; stop = true;   // groups (3, 4) and anything else
                    break;
            }
            if (stop) break;
        }
        Fields = output;
        Complete = ok;
    }

    // MARK: Lookup

    public IEnumerable<Value> All(int n) => Fields.Where(f => f.Number == n).Select(f => f.Value);
    public Value? First(int n)
    {
        foreach (var f in Fields) if (f.Number == n) return f.Value;
        return null;
    }
    public bool Has(int n) => Fields.Any(f => f.Number == n);

    public byte[]? Bytes(int n) => First(n) is { Kind: WireKind.Bytes } v ? v.Bytes : null;

    /// The field as UTF-8 text, or null when it is missing or not valid UTF-8.
    public string? String(int n)
    {
        var b = Bytes(n);
        if (b is null) return null;
        try { return StrictUtf8.GetString(b); } catch (System.Text.DecoderFallbackException) { return null; }
    }

    private static readonly System.Text.UTF8Encoding StrictUtf8 = new(false, true);

    public PBMessage? Message(int n) => Bytes(n) is { } b ? new PBMessage(b) : null;

    public IReadOnlyList<PBMessage> Messages(int n) =>
        All(n).Where(v => v.Kind == WireKind.Bytes).Select(v => new PBMessage(v.Bytes!)).ToList();

    public ulong? Varint(int n) => First(n) is { Kind: WireKind.Varint } v ? v.Number : null;

    public long? Int(int n) => Varint(n) is { } v ? unchecked((long)v) : null;

    public bool? Bool(int n) => Varint(n) is { } v ? v != 0 : null;

    public double? Double(int n) => First(n) switch
    {
        { Kind: WireKind.Fixed64 } v => BitConverter.Int64BitsToDouble(unchecked((long)v.Number)),
        { Kind: WireKind.Fixed32 } v => BitConverter.Int32BitsToSingle(unchecked((int)(uint)v.Number)),
        { Kind: WireKind.Varint } v => v.Number,
        _ => null,
    };

    /// A path of nested messages: `m.At(23, 2, 1)` is field 23, its field 2, its field 1.
    public PBMessage? At(params int[] path)
    {
        PBMessage? m = this;
        foreach (var n in path) m = m?.Message(n);
        return m;
    }
}
