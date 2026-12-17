using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Visualization;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded, manifest-linked producer observations for one Assist attempt-chain publication.</summary>
public sealed record StudioAssistAttemptChainSummary(
    string SemanticReceiptSha256, string RtlReceiptSha256, string RtlSha256,
    string TestbenchSha256, string SimulationLogSha256, int SemanticVectors,
    int RtlSemanticVectors, int DirectedScenarios, string Status, string Trust,
    string Scope, string Qualification);

/// <summary>Reads data only; producer-reported PASS and trust labels confer no proof authority.</summary>
public sealed class AssistAttemptChainReader
{
    public const string SupportedProjectId = "hybridcpu-assist-attempt-chain-v1";
    public const string SemanticArtifactId = "assist-attempt-chain-semantic";
    public const string RtlReceiptArtifactId = "assist-attempt-chain-receipt";
    public const string RtlArtifactId = "assist-attempt-chain-rtl";
    public const string TestbenchArtifactId = "assist-attempt-chain-testbench";
    public const string SimulationLogArtifactId = "assist-attempt-chain-simulation-log";
    private const int MaxBytes = 16 * 1024;
    private static readonly string[] SemanticFields = ["status", "vectors", "directedCases", "oracle", "sourceSha256", "scope"];
    private static readonly string[] ReceiptFields = ["schema", "status", "trust", "sourceSha256", "semanticVectors", "directedScenarios", "rtlSha256", "testbenchSha256", "simulationLogSha256", "vcd", "firtoolSha256", "iverilogSha256", "vvpSha256", "limitation"];
    private const string SemanticOracle = "independent imperative per-rank retry/stop model; stage legality, backpressure, quota results, ranks and runtime port facts are sampled inputs";
    private const string SemanticScope = "Source-pinned four-rank Assist attempt control under AssistBundleQuota=1. Does not derive admission predicates or chain quota/backpressure mutation state. Rank3 credit-order source defect remains explicit as rank3_defined/rank3_out_of_range_reached.";
    private const string Limitation = "Ranks, runtime port facts, Stage A/B decisions and backpressure/quota outcomes are inputs. No reservation-state cascade, rank3 credit ranking definition, cycle lifecycle, full Processor or Golden equivalence.";

    public StudioAssistAttemptChainSummary Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> semanticBytes,
        ReadOnlyMemory<byte> receiptBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project || project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported assist-attempt-chain project profile.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Assist-attempt-chain artifacts are not a unique manifest projection.");

        StudioArtifactInspection semanticRow = Receipt(inspections, SemanticArtifactId, "assist-attempt-chain-semantic.json", semanticBytes);
        StudioArtifactInspection receiptRow = Receipt(inspections, RtlReceiptArtifactId, "assist-attempt-chain-rtl-receipt.json", receiptBytes);
        using JsonDocument semanticDoc = Parse(semanticBytes), receiptDoc = Parse(receiptBytes);
        JsonElement semantic = semanticDoc.RootElement, receipt = receiptDoc.RootElement;
        Exact(semantic, SemanticFields);
        Exact(receipt, ReceiptFields);
        if (Text(receipt, "schema", 96) != "circuitweave.assist-attempt-chain-rtl-receipt/v1")
            throw new InvalidDataException("Unsupported assist-attempt-chain receipt schema.");

        string semanticStatus = Text(semantic, "status", 32), receiptStatus = Text(receipt, "status", 32);
        int semanticVectors = Integer(semantic, "vectors", 1, 100_000);
        int directedCases = Integer(semantic, "directedCases", 1, 100);
        int rtlSemanticVectors = Integer(receipt, "semanticVectors", 1, 100_000);
        int rtlScenarios = Integer(receipt, "directedScenarios", 1, 100);
        if (semanticStatus != "passed" || receiptStatus != "passed" || Text(receipt, "trust", 32) != "StructuralOnly" ||
            semanticVectors != 4096 || directedCases != 12 || rtlSemanticVectors != 4108 || rtlScenarios != 12)
            throw new InvalidDataException("Assist-attempt-chain receipt values are outside the surveyed profile.");
        if (Text(semantic, "oracle", 512) != SemanticOracle || Text(semantic, "scope", 768) != SemanticScope ||
            Text(receipt, "limitation", 768) != Limitation)
            throw new InvalidDataException("Assist-attempt-chain scope profile is unsupported.");
        _ = Digest(semantic, "sourceSha256");
        _ = Digest(receipt, "sourceSha256");
        if (Text(receipt, "vcd", 64) != "not-emitted-combinational-only")
            throw new InvalidDataException("Unexpected assist-attempt-chain VCD declaration.");

        StudioArtifactInspection rtl = One(inspections, RtlArtifactId, StudioArtifactKind.SystemVerilog, "assist-attempt-chain.sv");
        StudioArtifactInspection testbench = One(inspections, TestbenchArtifactId, StudioArtifactKind.SystemVerilog, "assist-attempt-chain.tb.sv");
        StudioArtifactInspection log = One(inspections, SimulationLogArtifactId, StudioArtifactKind.CandidateRunProvenance, "vvp-simulation.log");
        string rtlSha = Link(rtl, Digest(receipt, "rtlSha256"));
        string testbenchSha = Link(testbench, Digest(receipt, "testbenchSha256"));
        string logSha = Link(log, Digest(receipt, "simulationLogSha256"));
        foreach (string toolField in new[] { "firtoolSha256", "iverilogSha256", "vvpSha256" }) _ = Digest(receipt, toolField);
        cancellationToken.ThrowIfCancellationRequested();
        return new(semanticRow.ActualSha256, receiptRow.ActualSha256, rtlSha, testbenchSha, logSha,
            semanticVectors, rtlSemanticVectors, rtlScenarios, "passed (producer-reported)", "StructuralOnly (producer-reported)",
            SemanticScope + " " + Limitation,
            "UNQUALIFIED; StructuralOnly; Formal NotRun; producer-reported only; no reservation-state cascade, dynamic cycle lifecycle, full Processor or Golden equivalence.");
    }

    private static StudioArtifactInspection Receipt(IReadOnlyList<StudioArtifactInspection> rows, string id, string filename, ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw new InvalidDataException("Assist-attempt-chain receipt exceeds byte bound.");
        StudioArtifactInspection row = One(rows, id, StudioArtifactKind.CandidateRunProvenance, filename);
        string sha = Convert.ToHexString(SHA256.HashData(bytes.Span)).ToLowerInvariant();
        if (!row.HasDeclaredDigest || row.Artifact.ByteLength != bytes.Length || row.ActualSize != bytes.Length || !Same(row.Artifact.Sha256, sha) || !Same(row.ActualSha256, sha))
            throw new InvalidDataException("Assist-attempt-chain receipt is not bound to manifest bytes.");
        return row;
    }
    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id, StudioArtifactKind kind, string name)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind || Path.GetFileName(found[0].Artifact.RelativePath) != name)
            throw new InvalidDataException("Missing or incorrectly typed assist-attempt-chain artifact: " + id);
        return found[0];
    }
    private static string Link(StudioArtifactInspection row, string expected)
    {
        if (!row.HasDeclaredDigest || !Same(row.Artifact.Sha256, expected) || !Same(row.ActualSha256, expected) || row.Artifact.ByteLength != row.ActualSize)
            throw new InvalidDataException("Assist-attempt-chain output does not match manifest bytes: " + row.Artifact.Id);
        return expected.ToLowerInvariant();
    }
    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes) => JsonDocument.Parse(bytes,
        new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
    private static void Exact(JsonElement value, string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected receipt JSON object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!seen.Add(property.Name) || !names.Contains(property.Name, StringComparer.Ordinal)) throw new InvalidDataException("Unknown or duplicate receipt property.");
        if (seen.Count != names.Length) throw new InvalidDataException("Receipt property set incomplete.");
    }
    private static string Text(JsonElement obj, string name, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text || text.Length > max || text.Any(char.IsControl))
            throw new InvalidDataException("Invalid receipt text: " + name);
        return text;
    }
    private static string Digest(JsonElement obj, string name)
    {
        string value = Text(obj, name, 64);
        if (value.Length != 64 || value.Any(character => !char.IsAsciiHexDigit(character))) throw new InvalidDataException("Invalid receipt digest: " + name);
        return value.ToLowerInvariant();
    }
    private static int Integer(JsonElement obj, string name, int min, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int number) || number < min || number > max)
            throw new InvalidDataException("Receipt number outside bounds: " + name);
        return number;
    }
    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
