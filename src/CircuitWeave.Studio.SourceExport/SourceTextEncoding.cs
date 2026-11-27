using System.Collections.Immutable;
using System.Text;

namespace CircuitWeave.Studio.SourceExport;

/// <summary>Encodes rewritten UTF-8 source without silently dropping its byte-order mark.</summary>
internal static class SourceTextEncoding
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly byte[] Bom = [0xef, 0xbb, 0xbf];

    internal static ImmutableArray<byte> EncodeRewrittenUtf8(string text, ImmutableArray<byte> original)
    {
        byte[] body = Utf8.GetBytes(text);
        if (!original.AsSpan().StartsWith(Bom)) return ImmutableArray.CreateRange(body);
        byte[] result = new byte[Bom.Length + body.Length];
        Bom.CopyTo(result, 0);
        body.CopyTo(result, Bom.Length);
        return ImmutableArray.CreateRange(result);
    }
}
