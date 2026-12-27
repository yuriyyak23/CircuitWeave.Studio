using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Syntax-only inspection of the Core effect-map draft; no artifact admission.</summary>
public static class StudioCoreEffectMapDraftParser
{
    public const string Schema = "circuitweave.step-schedule-effect-map/v1-draft";
    public const string Status = "CandidateOnly";
    public static bool CapabilityAvailable => false;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly string[] Aliases = ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"];

    public static bool HasCanonicalSyntax(ReadOnlyMemory<byte> input, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (input.IsEmpty || input.Length > 65536) return false;
        try
        {
            byte[] bytes = input.ToArray();
            _ = Utf8.GetCharCount(bytes);
            var r = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 4 });
            Expect(ref r, JsonTokenType.StartObject);
            Field(ref r, "schema"); if (String(ref r) != Schema) return false;
            Field(ref r, "boundarySha256"); if (!Hash(String(ref r))) return false;
            Field(ref r, "imageSha256"); if (!Hash(String(ref r))) return false;
            Field(ref r, "sourceRegionId"); String(ref r);
            Field(ref r, "backingRegionId"); String(ref r);
            Field(ref r, "effects"); Expect(ref r, JsonTokenType.StartArray);
            for (int i = 0; i < 4; i++)
            {
                token.ThrowIfCancellationRequested();
                Expect(ref r, JsonTokenType.StartObject);
                Field(ref r, "ordinal"); if (Number(ref r) != i) return false;
                Field(ref r, "alias"); if (String(ref r) != Aliases[i]) return false;
                Field(ref r, "sourceEffectId"); String(ref r);
                Field(ref r, "blockId"); String(ref r);
                Field(ref r, "effectOrder"); Number(ref r);
                Field(ref r, "indexValueId"); String(ref r);
                Field(ref r, "dataValueId"); String(ref r);
                Field(ref r, "inputVersion"); if (String(ref r) != "mem_v0") return false;
                Field(ref r, "outputVersion");
                if (i < 3) Expect(ref r, JsonTokenType.Null); else if (String(ref r) != "mem_v1") return false;
                Field(ref r, "sourcePath"); String(ref r);
                Field(ref r, "sourceStart"); int start = Number(ref r);
                Field(ref r, "sourceLength"); int length = Number(ref r);
                if (length == 0 || start > int.MaxValue - length) return false;
                Field(ref r, "sourceSha256"); if (!Hash(String(ref r))) return false;
                Expect(ref r, JsonTokenType.EndObject);
            }
            Expect(ref r, JsonTokenType.EndArray); Expect(ref r, JsonTokenType.EndObject);
            token.ThrowIfCancellationRequested();
            return !r.Read() && r.BytesConsumed == bytes.Length && NoWhitespace(bytes);
        }
        catch (Exception e) when (e is JsonException or DecoderFallbackException or EncoderFallbackException or InvalidOperationException or FormatException or OverflowException) { return false; }
    }

    private static void Expect(ref Utf8JsonReader r, JsonTokenType type)
    { if (!r.Read() || r.TokenType != type) throw new FormatException(); }
    private static void Field(ref Utf8JsonReader r, string name)
    { Expect(ref r, JsonTokenType.PropertyName); if (!r.ValueSpan.SequenceEqual(Utf8.GetBytes(name))) throw new FormatException(); }
    private static int Number(ref Utf8JsonReader r)
    {
        Expect(ref r, JsonTokenType.Number); var s = r.ValueSpan;
        if (s.IsEmpty || (s.Length > 1 && s[0] == (byte)'0')) throw new FormatException();
        foreach (byte b in s) if (b < '0' || b > '9') throw new FormatException();
        return r.GetInt32();
    }
    private static string String(ref Utf8JsonReader r)
    {
        Expect(ref r, JsonTokenType.String); var s = r.ValueSpan;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\') continue;
            if (++i >= s.Length) throw new FormatException();
            if (s[i] == '"' || s[i] == '\\') continue;
            if (s[i] != 'u' || i + 4 >= s.Length || s[i+1] != '0' || s[i+2] != '0' ||
                !Hex(s[i+3]) || !Hex(s[i+4]) || s[i+3] > '1') throw new FormatException();
            i += 4;
        }
        string value = r.GetString() ?? throw new FormatException();
        if (value.Length == 0 || Utf8.GetByteCount(value) > 4096) throw new FormatException();
        return value;
    }
    private static bool Hex(byte b) => (b >= '0' && b <= '9') || (b >= 'a' && b <= 'f');
    private static bool Hash(string s) => s.Length == 64 && s.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));
    private static bool NoWhitespace(byte[] bytes)
    {
        bool inside = false, escaped = false;
        foreach (byte b in bytes)
        {
            if (inside) { if (escaped) escaped = false; else if (b == '\\') escaped = true; else if (b == '"') inside = false; }
            else if (b == '"') inside = true;
            else if (b == ' ' || b == '\t' || b == '\r' || b == '\n') return false;
        }
        return true;
    }
}
