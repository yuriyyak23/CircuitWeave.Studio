using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Parses one bounded producer output envelope; parsing does not authenticate a process.</summary>
public static class Intel8080BridgeOutputEnvelope
{
    private const string Prefix = "CW8080_RESULT_V1:";
    private static readonly string[] Expected = ["add-sum9.hwir.json", "add-sum9.mlir", "draft-add-receipt.json",
        "studio/studio.project.json", "studio/hwir-preview.json", "studio/graph.json", "studio/graph.dot", "studio/source-map.json"];

    public static IReadOnlyDictionary<string, byte[]> Read(ReadOnlyMemory<byte> output, bool outputTruncated)
    {
        if (outputTruncated || output.Length is < 1 or > 4 * 1024 * 1024)
            throw new InvalidDataException("Bridge output is empty, truncated or oversized.");
        string text;
        try { text = new UTF8Encoding(false, true).GetString(output.Span); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("Bridge output is not UTF-8.", ex); }
        string[] matches = text.Split('\n').Select(s => s.TrimEnd('\r')).Where(s => s.StartsWith(Prefix, StringComparison.Ordinal)).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("Bridge must return exactly one candidate envelope.");
        using JsonDocument doc = JsonDocument.Parse(matches[0][Prefix.Length..], new JsonDocumentOptions { MaxDepth = 3 });
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid Bridge envelope.");
        Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal); long total = 0;
        foreach (JsonProperty entry in doc.RootElement.EnumerateObject())
        {
            if (!Expected.Contains(entry.Name, StringComparer.Ordinal) || files.ContainsKey(entry.Name) || entry.Value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Unexpected or duplicate Bridge output.");
            byte[] bytes;
            try { bytes = entry.Value.GetBytesFromBase64(); }
            catch (FormatException ex) { throw new InvalidDataException("Invalid Bridge output encoding.", ex); }
            total = checked(total + bytes.Length);
            if (bytes.Length is < 1 or > 1024 * 1024 || total > 2 * 1024 * 1024)
                throw new InvalidDataException("Bridge output exceeds its byte limit.");
            files.Add(entry.Name, bytes);
        }
        if (files.Count != Expected.Length) throw new InvalidDataException("Incomplete Bridge output envelope.");
        return new ReadOnlyDictionary<string, byte[]>(files);
    }
}
