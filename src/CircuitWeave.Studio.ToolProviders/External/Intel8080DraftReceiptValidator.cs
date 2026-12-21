using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Checks untrusted candidate receipt against caller-pinned input and output bytes; never authenticates execution.</summary>
public static class Intel8080DraftReceiptValidator
{
    public static void Validate(ReadOnlyMemory<byte> receiptBytes, ReadOnlyMemory<byte> draftManifestBytes,
        IReadOnlyDictionary<string, byte[]> draftFiles, string expectedProducerAssemblySha256,
        ReadOnlyMemory<byte> publicationBytes, ReadOnlyMemory<byte> hwirPreviewBytes,
        ReadOnlyMemory<byte> canonicalHwirBytes)
    {
        if (receiptBytes.Length is < 1 or > 1024 * 1024 || draftManifestBytes.Length is < 1 or > 1024 * 1024 ||
            publicationBytes.Length is < 1 or > 1024 * 1024 || hwirPreviewBytes.Length is < 1 or > 32 * 1024 * 1024 ||
            canonicalHwirBytes.Length is < 1 or > 32 * 1024 * 1024 || draftFiles.Count != 7)
            throw new InvalidDataException("Receipt or associated inputs exceed their bounds.");
        using JsonDocument receipt = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions { MaxDepth = 32 });
        using JsonDocument draft = JsonDocument.Parse(draftManifestBytes, new JsonDocumentOptions { MaxDepth = 32 });
        using JsonDocument publication = JsonDocument.Parse(publicationBytes, new JsonDocumentOptions { MaxDepth = 32 });
        static void Unique(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> names = new(StringComparer.Ordinal);
                foreach (JsonProperty p in value.EnumerateObject())
                { if (!names.Add(p.Name)) throw new InvalidDataException("Duplicate JSON property."); Unique(p.Value); }
            }
            else if (value.ValueKind == JsonValueKind.Array)
                foreach (JsonElement item in value.EnumerateArray()) Unique(item);
        }
        Unique(receipt.RootElement); Unique(draft.RootElement); Unique(publication.RootElement);
        static string Text(JsonElement item, string key) => item.GetProperty(key).GetString() ?? throw new InvalidDataException("Missing " + key);
        static string Hash(ReadOnlyMemory<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes.Span));
        static void Same(string actual, string expected)
        {
            if (actual.Length != 64 || expected.Length != 64 || actual.Any(c => !char.IsAsciiHexDigit(c)) ||
                expected.Any(c => !char.IsAsciiHexDigit(c)) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(expected)))
                throw new InvalidDataException("Receipt SHA-256 mismatch.");
        }
        JsonElement r = receipt.RootElement, d = draft.RootElement, p = publication.RootElement;
        if (Text(r, "schema") != "hardwarebridge.intel8080.draft-add-receipt/v1" ||
            Text(r, "disposition") != "candidate-only-unqualified" || Text(r, "executionAuthentication") != "not-established" ||
            Text(d, "schema") != "studio.local-source-export-draft/v1" || Text(d, "compiler") != "CompilerNotRun")
            throw new InvalidDataException("Invalid receipt or draft disposition.");
        Same(Text(r, "draftManifestSha256"), Hash(draftManifestBytes));
        Same(Text(r.GetProperty("producer"), "assemblySha256"), expectedProducerAssemblySha256);
        JsonElement selection = r.GetProperty("selection"), output = r.GetProperty("output");
        if (Text(selection, "assembly") != "emu8080.Core" || Text(selection, "type") != "Ops" ||
            Text(selection, "member") != "ADD" || Text(selection, "operation") != "widened-sum9" ||
            Text(output, "projectId") != "intel8080-add-sum9-candidate" || Text(output, "hwirArtifactId") != "hwir" ||
            Text(p, "projectId") != Text(output, "projectId") || Text(p, "defaultGraphArtifactId") != "hwir")
            throw new InvalidDataException("Receipt endpoint or publication identity differs.");
        Same(Text(output, "manifestSha256"), Hash(publicationBytes));
        Same(Text(output, "hwirPreviewSha256"), Hash(hwirPreviewBytes));
        Same(Text(output, "canonicalHwirSha256"), Hash(canonicalHwirBytes));
        JsonElement[] artifacts = p.GetProperty("artifacts").EnumerateArray().Where(a => Text(a, "id") == "hwir").ToArray();
        if (artifacts.Length != 1 || Text(artifacts[0], "kind") != "hardwareIr" ||
            Text(artifacts[0], "relativePath") != "hwir-preview.json" || artifacts[0].GetProperty("byteLength").GetInt64() != hwirPreviewBytes.Length)
            throw new InvalidDataException("HWIR artifact membership is ambiguous or invalid.");
        Same(Text(artifacts[0], "sha256"), Hash(hwirPreviewBytes));
        JsonElement[] declared = d.GetProperty("Files").EnumerateArray().ToArray();
        JsonElement[] observed = r.GetProperty("inputs").EnumerateArray().ToArray();
        if (declared.Length != 7 || observed.Length != 7) throw new InvalidDataException("Draft input count differs.");
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] requiredSources = ["Bus.cs", "Cpu.cs", "Flags.cs", "Memory.cs", "Ops.cs", "Registers.cs", "Utils.cs"];
        foreach (JsonElement file in declared)
        {
            string target = Text(file, "Target"), source = Text(file, "Source");
            if (!seen.Add(target) || !sources.Add(source) || !requiredSources.Contains(source, StringComparer.OrdinalIgnoreCase) ||
                Text(file, "Project") != "emu8080.Core.csproj" || !draftFiles.TryGetValue(target, out byte[]? bytes) || bytes.Length > 1024 * 1024 ||
                file.GetProperty("Extracted").GetBoolean() || bytes.Length != file.GetProperty("Bytes").GetInt32())
                throw new InvalidDataException("Draft source is absent, duplicate, extracted or oversized.");
            Same(Text(file, "SourceSha256"), Hash(bytes)); Same(Text(file, "ExportSha256"), Hash(bytes));
            JsonElement[] matches = observed.Where(x => Text(x, "Target") == target).ToArray();
            if (matches.Length != 1 || Text(matches[0], "Project") != Text(file, "Project") ||
                Text(matches[0], "Source") != source || matches[0].GetProperty("Bytes").GetInt32() != bytes.Length)
                throw new InvalidDataException("Receipt input identity differs.");
            Same(Text(matches[0], "Sha256"), Hash(bytes));
        }
    }
}
