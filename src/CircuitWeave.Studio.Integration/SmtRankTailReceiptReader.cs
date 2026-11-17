using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Compact producer-reported observations for the exact SMT rank-tail publication.</summary>
public sealed record StudioSmtRankTailReceiptSummary(
    string ReferenceReceiptSha256, string SimulationReceiptSha256,
    int ProducerReportedReferenceCases, int ProducerReportedRtlVectors,
    int BoundArtifactCount, string Qualification);

/// <summary>
/// Reads only captured bytes for one exact SMT rank-tail publication profile.
/// It never resolves producer source paths, reads files, starts tools or promotes producer claims.
/// </summary>
public sealed class SmtRankTailReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-smt-rank-tail";
    public const string ReferenceArtifactId = "smt-rank-tail-reference";
    public const string SimulationArtifactId = "smt-rank-tail-simulation";
    private const int MaximumReceiptBytes = 8 * 1024;
    private const int MaximumDepth = 12;
    private const string ReferenceSchema = "circuitweave.smt-rank-tail-reference/v1";
    private const string SimulationSchema = "circuitweave.smt-rank-tail-simulation-receipt/v1";

    private static readonly (string File, string Id, StudioArtifactKind Kind)[] LinkedFiles =
    [
        ("smt-rank-tail-captured-sources.json", "smt-rank-tail-captured-sources", StudioArtifactKind.CapturedSources),
        ("smt-rank-tail.mlir", "smt-rank-tail-mlir", StudioArtifactKind.Mlir),
        ("smt-rank-tail.sv", "smt-rank-tail-rtl", StudioArtifactKind.SystemVerilog),
        ("smt-rank-tail.tb.sv", "smt-rank-tail-testbench", StudioArtifactKind.SystemVerilog),
        ("smt-rank-tail-reference-v1.json", ReferenceArtifactId, StudioArtifactKind.CandidateRunProvenance),
        ("smt-rank-tail-source-inventory.json", "smt-rank-tail-source-inventory", StudioArtifactKind.SourceInventory)
    ];

    public StudioSmtRankTailReceiptSummary Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections,
        ReadOnlyMemory<byte> referenceBytes, ReadOnlyMemory<byte> simulationBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported SMT rank-tail project.");
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("SMT receipt artifacts are not a unique projection of the loaded manifest.");

        StudioArtifactInspection reference = One(inspections, ReferenceArtifactId, StudioArtifactKind.CandidateRunProvenance);
        StudioArtifactInspection simulation = One(inspections, SimulationArtifactId, StudioArtifactKind.CandidateRunProvenance);
        VerifyReceiptBytes(reference, referenceBytes);
        VerifyReceiptBytes(simulation, simulationBytes);

        using JsonDocument referenceDoc = Parse(referenceBytes);
        using JsonDocument simulationDoc = Parse(simulationBytes);
        RejectDuplicates(referenceDoc.RootElement, cancellationToken);
        RejectDuplicates(simulationDoc.RootElement, cancellationToken);
        int referenceCases = ReadReference(referenceDoc.RootElement, cancellationToken);
        (int rtlVectors, int linked) = ReadSimulation(simulationDoc.RootElement, inspections, cancellationToken);
        return new(reference.ActualSha256.ToLowerInvariant(), simulation.ActualSha256.ToLowerInvariant(),
            referenceCases, rtlVectors, linked,
            "UNQUALIFIED; StructuralOnly; producer-reported data; no scheduler, Golden, C# ↔ HWIR ↔ RTL, or formal equivalence claim");
    }

    private static int ReadReference(JsonElement root, CancellationToken token)
    {
        Exact(root, "schema", "classification", "modelCommit", "goldenCommit", "smtWays", "sources",
            "sourceContracts", "coverage", "witnesses");
        if (Text(root, "schema", 128) != ReferenceSchema ||
            Text(root, "classification", 256) != "source-pinned C# reference-vector exploration; not RTL, not a processor equivalence result" ||
            !Commit(Text(root, "modelCommit", 64)) || !Commit(Text(root, "goldenCommit", 64)) ||
            Int(root, "smtWays", 1, 16) != 4)
            throw new InvalidDataException("Unsupported SMT rank-tail reference receipt profile.");

        JsonElement sources = root.GetProperty("sources");
        Exact(sources, "admission", "smt", "scheduler", "assist");
        foreach (JsonProperty source in sources.EnumerateObject())
        {
            token.ThrowIfCancellationRequested();
            Exact(source.Value, "path", "bytes", "sha256");
            _ = Text(source.Value, "path", 1024); // Intentionally inert; never interpreted as a filesystem path.
            _ = Int(source.Value, "bytes", 1, 16 * 1024 * 1024);
            _ = Hash(source.Value, "sha256");
        }

        JsonElement contracts = root.GetProperty("sourceContracts");
        Exact(contracts, "rank", "main", "assist", "limitations");
        foreach (string key in new[] { "rank", "main", "assist", "limitations" }) _ = Text(contracts, key, 2048);

        JsonElement coverage = root.GetProperty("coverage");
        Exact(coverage, "cases", "owners", "tailValues", "creditsPerVt", "readinessMasks",
            "assistValidMasks", "assistPresentMasks", "mainDuplicateVectors", "mainInvalidTailFilteredVectors",
            "assistOutOfRangeReachableIfQuotaAvailableVectors", "assistDuplicateProbeVectors",
            "assistInvalidShortCircuits", "assistOwnerShortCircuits");
        int cases = Int(coverage, "cases", 1, 100_000_000);
        if (cases != 33_554_432 || Int(coverage, "readinessMasks", 1, 256) != 16 ||
            Int(coverage, "assistValidMasks", 1, 256) != 16 || Int(coverage, "assistPresentMasks", 1, 256) != 16)
            throw new InvalidDataException("Unsupported SMT rank-tail reference coverage profile.");
        foreach (string key in new[] { "mainDuplicateVectors", "mainInvalidTailFilteredVectors",
                     "assistOutOfRangeReachableIfQuotaAvailableVectors", "assistDuplicateProbeVectors",
                     "assistInvalidShortCircuits", "assistOwnerShortCircuits" })
            _ = Int(coverage, key, 0, cases);
        ExactIntArray(coverage.GetProperty("owners"), [0, 1, 2, 3]);
        ExactIntArray(coverage.GetProperty("creditsPerVt"), [0, 1, 2, 3]);
        JsonElement tails = coverage.GetProperty("tailValues");
        if (tails.ValueKind != JsonValueKind.Array || tails.GetArrayLength() != 8)
            throw new InvalidDataException("Unsupported SMT rank-tail values.");
        string[] expectedTailClasses = ["valid", "valid", "valid", "valid", "out-of-range", "out-of-range", "out-of-range", "out-of-range"];
        long[] expectedTailValues = [0, 1, 2, 3, 4, uint.MaxValue, 2_147_483_648, uint.MaxValue - 1L];
        int tailIndex = 0;
        foreach (JsonElement tail in tails.EnumerateArray())
        {
            Exact(tail, "value", "classification");
            if (Int64(tail, "value", 0, uint.MaxValue) != expectedTailValues[tailIndex] ||
                Text(tail, "classification", 32) != expectedTailClasses[tailIndex])
                throw new InvalidDataException("Unsupported SMT rank-tail classification/value profile.");
            tailIndex++;
        }
        Exact(root.GetProperty("witnesses"), "assistDuplicatePresentTail", "mainDuplicateValidTail",
            "assistOutOfRangeTail", "mainOutOfRangeTailFiltered");
        return cases;
    }

    private static (int Vectors, int Linked) ReadSimulation(JsonElement root,
        IReadOnlyList<StudioArtifactInspection> inspections, CancellationToken token)
    {
        Exact(root, "schema", "disposition", "referenceVectors", "rtlVectors", "tools",
            "sourceHwirDigest", "fileSha256", "simulationLog");
        if (Text(root, "schema", 128) != SimulationSchema ||
            Text(root, "disposition", 256) != "source-pinned combinational consumer projection; StructuralOnly; not scheduler or Golden equivalence")
            throw new InvalidDataException("Unsupported SMT rank-tail simulation receipt profile.");
        _ = Text(root, "referenceVectors", 256);
        _ = Hash(root, "sourceHwirDigest"); // Canonical content digest; deliberately not compared to file SHA.
        JsonElement tools = root.GetProperty("tools");
        Exact(tools, "circt", "iverilog", "vvp");
        foreach (string tool in new[] { "circt", "iverilog", "vvp" }) _ = Text(tools, tool, 128);
        string vectorText = Text(root, "rtlVectors", 256);
        const string exactVectorText = "131,072 Icarus cases covering owner 0..3, tail valid/out-of-range classes, all 2-bit credit patterns, and 16 joint readiness/presence masks";
        if (!string.Equals(vectorText, exactVectorText, StringComparison.Ordinal))
            throw new InvalidDataException("Unsupported SMT rank-tail RTL vector declaration.");
        int vectors = 131_072;

        JsonElement hashes = root.GetProperty("fileSha256");
        if (hashes.ValueKind != JsonValueKind.Object || hashes.EnumerateObject().Count() != 9)
            throw new InvalidDataException("Unsupported SMT rank-tail file hash map.");
        Dictionary<string, (string Id, StudioArtifactKind Kind)> expected = LinkedFiles.ToDictionary(x => x.File,
            x => (x.Id, x.Kind), StringComparer.Ordinal);
        HashSet<string> seen = new(StringComparer.Ordinal);
        int bound = 0;
        foreach (JsonProperty file in hashes.EnumerateObject())
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(file.Name)) throw new InvalidDataException("Duplicate SMT rank-tail file hash declaration.");
            string hash = ValidateHash(file.Value, file.Name);
            if (expected.TryGetValue(file.Name, out (string Id, StudioArtifactKind Kind) link))
            {
                RequireArtifact(inspections, link.Id, link.Kind, hash);
                bound++;
            }
            else if (file.Name is not ("smt-rank-tail-simulation.log" or "smt-rank-tail-source-pins.json" or "smt-rank-tail.hwir.json"))
                throw new InvalidDataException("Unknown SMT rank-tail file hash declaration.");
            // These producer files are not manifest artifacts; their hashes remain inert declarations.
        }
        if (expected.Keys.Any(key => !seen.Contains(key)) || !seen.Contains("smt-rank-tail-simulation.log") ||
            !seen.Contains("smt-rank-tail-source-pins.json") || !seen.Contains("smt-rank-tail.hwir.json"))
            throw new InvalidDataException("Incomplete SMT rank-tail file hash map.");
        _ = OpaqueText(root, "simulationLog", 1024); // Producer log is inert, even when it contains PASS text.
        return (vectors, bound);
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaximumReceiptBytes)
            throw new InvalidDataException("SMT rank-tail receipt exceeds its 8 KiB bound.");
        ReadOnlyMemory<byte> json = bytes.Length >= 3 && bytes.Span[0] == 0xEF &&
            bytes.Span[1] == 0xBB && bytes.Span[2] == 0xBF ? bytes[3..] : bytes;
        return JsonDocument.Parse(json, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = MaximumDepth });
    }

    private static void RejectDuplicates(JsonElement element, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                token.ThrowIfCancellationRequested();
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate SMT rank-tail receipt property.");
                RejectDuplicates(property.Value, token);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in element.EnumerateArray()) RejectDuplicates(child, token);
    }

    private static void VerifyReceiptBytes(StudioArtifactInspection inspection, ReadOnlyMemory<byte> bytes)
    {
        if (!inspection.HasDeclaredDigest || inspection.ActualSize != bytes.Length ||
            inspection.Artifact.ByteLength != inspection.ActualSize || !Same(inspection.Artifact.Sha256, inspection.ActualSha256) ||
            !Same(Convert.ToHexString(SHA256.HashData(bytes.Span)), inspection.ActualSha256))
            throw new InvalidDataException("SMT rank-tail receipt bytes do not match imported artifact pins.");
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> inspections,
        string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] found = inspections.Where(item => item.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind)
            throw new InvalidDataException("Missing or incorrectly typed SMT rank-tail artifact: " + id);
        return found[0];
    }

    private static void RequireArtifact(IReadOnlyList<StudioArtifactInspection> inspections,
        string id, StudioArtifactKind kind, string hash)
    {
        StudioArtifactInspection item = One(inspections, id, kind);
        if (!item.HasDeclaredDigest || item.ActualSize <= 0 || item.Artifact.ByteLength != item.ActualSize ||
            !Same(item.Artifact.Sha256, item.ActualSha256) || !Same(item.ActualSha256, hash))
            throw new InvalidDataException("SMT rank-tail receipt link does not match pinned artifact: " + id);
    }

    private static void Exact(JsonElement element, params string[] properties)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected SMT rank-tail receipt object.");
        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!found.Add(property.Name) || !properties.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate SMT rank-tail receipt property.");
        if (found.Count != properties.Length || properties.Any(name => !found.Contains(name)))
            throw new InvalidDataException("SMT rank-tail receipt property set is incomplete.");
    }

    private static string Text(JsonElement element, string property, int maximum)
    {
        if (!element.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text || text.Length > maximum || text.Any(char.IsControl))
            throw new InvalidDataException("Invalid SMT rank-tail receipt text: " + property);
        return text;
    }

    private static string OpaqueText(JsonElement element, string property, int maximum)
    {
        if (!element.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text || text.Length > maximum ||
            text.Any(c => char.IsControl(c) && c is not ('\r' or '\n')))
            throw new InvalidDataException("Invalid SMT rank-tail opaque text: " + property);
        return text;
    }

    private static string Hash(JsonElement element, string property) =>
        ValidateHash(element.TryGetProperty(property, out JsonElement value) ? value : default, property);

    private static string ValidateHash(JsonElement value, string property)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: 64 } text ||
            text.Any(c => !Uri.IsHexDigit(c)))
            throw new InvalidDataException("Invalid SMT rank-tail digest: " + property);
        return text;
    }

    private static int Int(JsonElement element, string property, int minimum, int maximum)
    {
        if (!element.TryGetProperty(property, out JsonElement value) || !value.TryGetInt32(out int number) ||
            number < minimum || number > maximum)
            throw new InvalidDataException("Invalid SMT rank-tail integer: " + property);
        return number;
    }

    private static long Int64(JsonElement element, string property, long minimum, long maximum)
    {
        if (!element.TryGetProperty(property, out JsonElement value) || !value.TryGetInt64(out long number) ||
            number < minimum || number > maximum)
            throw new InvalidDataException("Invalid SMT rank-tail integer: " + property);
        return number;
    }

    private static void ExactIntArray(JsonElement array, int[] expected)
    {
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() != expected.Length)
            throw new InvalidDataException("Unsupported SMT rank-tail integer array.");
        for (int i = 0; i < expected.Length; i++)
            if (!array[i].TryGetInt32(out int actual) || actual != expected[i])
                throw new InvalidDataException("Unsupported SMT rank-tail integer array.");
    }

    private static bool Same(string? left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static bool Commit(string value) => value.Length == 40 && value.All(Uri.IsHexDigit);
}
