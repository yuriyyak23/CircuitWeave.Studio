using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded producer-reported observations for one exact assist-ranked publication.</summary>
public sealed record StudioAssistRankedCandidateChain(
    string CompileReceiptSha256,
    string EvaluatorReceiptSha256,
    string FactBusLayoutSha256,
    string ProducerStatus,
    string ProducerTrustLabel,
    string EvaluatorStatus,
    string EvaluatorTrustLabel,
    string HwirSemanticDigest,
    string MlirSha256,
    string RankedRtlSha256,
    string TestbenchSha256,
    string SimulationLogSha256,
    string WaveformSha256,
    int Vectors,
    int DirectedVectors,
    int RandomVectors,
    int OutputsPerVector,
    int OutputComparisons,
    IReadOnlyList<int> RankCommitVectorCounts,
    string Qualification);

/// <summary>
/// Reads a closed, optional producer receipt pair. Manifest binding authenticates only
/// captured bytes; the producer's differential and trust labels remain unqualified claims.
/// </summary>
public sealed class AssistRankedCandidateChainReader
{
    public const string SupportedProjectId = "hybridcpu-assist-ranked-candidate-chain";
    public const string CompileReceiptArtifactId = "assist-ranked-rtl-compile-receipt";
    public const string EvaluatorArtifactId = "assist-ranked-independent-evaluator";
    private const int MaximumReceiptBytes = 16 * 1024;
    private const string CompileSchema = "circuitweave.assist-ranked-candidate-chain-rtl-compile-receipt/v3";
    private const string EvaluatorSchema = "circuitweave.assist-ranked-hwir-rtl-crosscheck/v1";
    private static readonly string[] Ranks = ["rank0", "rank1", "rank2", "rank3"];
    private static readonly string[] DirectedNames =
    [
        "all_zero", "assist_disabled", "boundary_blocked", "entry_open_empty_facts",
        "entry_open_dense_facts", "rank0_hardpinned_dma_commit"
    ];
    private static readonly string[] CompileFields =
    [
        "schema", "status", "trust", "attemptHwirSha256", "attemptMlirSha256", "attemptRtlSha256",
        "rankedHwirSha256", "rankedMlirSha256", "rankedRtlSha256", "testbenchSha256",
        "independentEvaluatorReceiptSha256", "simulationLogSha256", "waveformSha256",
        "rankCommitVectorCounts", "vectorCount", "outputComparisons", "firtoolSha256",
        "iverilogSha256", "simulation", "scope"
    ];
    private static readonly string[] EvaluatorFields =
    [
        "schema", "status", "trust", "designCanonicalDigest", "vectorCount", "directedCases",
        "randomCases", "outputsCheckedPerVector", "totalOutputComparisons", "executor",
        "rankCommitVectorCounts", "directedOutcomes", "scope"
    ];
    private static readonly string[] OutcomeFields =
        ["name", "finalScanActive", "injectionCount", "attempts"];
    private static readonly string[] AttemptFields =
        ["reached", "candidateValid", "stageA", "stageB", "backpressure", "quota", "committed", "rejectReason"];

    public StudioAssistRankedCandidateChain Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections,
        ReadOnlyMemory<byte> compileReceiptBytes, ReadOnlyMemory<byte> evaluatorBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported assist-ranked candidate-chain project.");
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Assist-ranked artifacts are not a unique manifest projection.");

        StudioArtifactInspection compile = Receipt(inspections, CompileReceiptArtifactId,
            "assist-candidate-attempt-rtl-compile-receipt.json", compileReceiptBytes);
        StudioArtifactInspection evaluator = Receipt(inspections, EvaluatorArtifactId,
            "assist-ranked-candidate-chain-independent-evaluator.json", evaluatorBytes);
        StudioArtifactInspection factBusLayout = One(inspections, "assist-ranked-fact-bus-layout",
            StudioArtifactKind.CandidateRunProvenance, "fact-bus-layout.json");
        if (!factBusLayout.HasDeclaredDigest || factBusLayout.ActualSize != factBusLayout.Artifact.ByteLength ||
            factBusLayout.ActualSha256 is not { Length: 64 } layoutSha ||
            !Same(layoutSha, factBusLayout.Artifact.Sha256))
            throw new InvalidDataException("Assist-ranked fact-bus layout is not manifest-byte-bound.");
        using JsonDocument compileDoc = Parse(compileReceiptBytes);
        using JsonDocument evaluatorDoc = Parse(evaluatorBytes);
        JsonElement c = compileDoc.RootElement;
        JsonElement e = evaluatorDoc.RootElement;
        Exact(c, CompileFields);
        Exact(e, EvaluatorFields);

        if (Text(c, "schema", 128) != CompileSchema || Text(c, "status", 32) != "passed" ||
            Text(c, "trust", 64) != "IndependentCombinationalDifferential" ||
            Text(e, "schema", 128) != EvaluatorSchema ||
            Text(e, "status", 64) != "generated-independent-executor-expected-values" ||
            Text(e, "trust", 64) != "StructuralOnly")
            throw new InvalidDataException("Unsupported or trust-raising assist-ranked receipt profile.");

        string rankedMlir = Link(inspections, "assist-ranked-candidate-chain-mlir",
            StudioArtifactKind.Mlir, "assist-ranked-candidate-chain.mlir", Digest(c, "rankedMlirSha256"));
        string rankedRtl = Link(inspections, "rtl-000", StudioArtifactKind.SystemVerilog,
            "rtl-000.sv", Digest(c, "rankedRtlSha256"));
        string testbench = Link(inspections, "assist-ranked-candidate-chain-testbench",
            StudioArtifactKind.SystemVerilog, "assist-ranked-candidate-chain.tb.sv", Digest(c, "testbenchSha256"));
        string simulationLog = Link(inspections, "assist-ranked-simulation-log",
            StudioArtifactKind.CandidateRunProvenance, "ranked-tb-simulation.log", Digest(c, "simulationLogSha256"));
        string waveform = Link(inspections, "assist-ranked-candidate-chain-waveform",
            StudioArtifactKind.VcdWaveform, "assist-ranked-candidate-chain.vcd", Digest(c, "waveformSha256"));
        if (!Same(Digest(c, "independentEvaluatorReceiptSha256"), evaluator.Artifact.Sha256) ||
            !Same(evaluator.Artifact.Sha256, evaluator.ActualSha256))
            throw new InvalidDataException("Assist-ranked evaluator receipt link does not match the manifest.");

        int[] compileRanks = RankCounts(c.GetProperty("rankCommitVectorCounts"));
        int[] evaluatorRanks = RankCounts(e.GetProperty("rankCommitVectorCounts"));
        if (!compileRanks.SequenceEqual(evaluatorRanks))
            throw new InvalidDataException("Assist-ranked rank-commit declarations disagree.");

        int compileVectors = Integer(c, "vectorCount", 1, 100_000);
        int compileComparisons = Integer(c, "outputComparisons", 1, 1_000_000);
        int evaluatorVectors = Integer(e, "vectorCount", 1, 100_000);
        int directed = Integer(e, "directedCases", 1, 100_000);
        int random = Integer(e, "randomCases", 0, 100_000);
        int outputs = Integer(e, "outputsCheckedPerVector", 1, 100_000);
        int total = Integer(e, "totalOutputComparisons", 1, 1_000_000);
        if (compileVectors != evaluatorVectors || compileComparisons != total ||
            (long)directed + random != evaluatorVectors || (long)evaluatorVectors * outputs != total ||
            compileVectors != 38 || directed != 6 || random != 32 || outputs != 134 || total != 5092 ||
            compileRanks[0] != 1 || compileRanks.Skip(1).Any(count => count != 0))
            throw new InvalidDataException("Assist-ranked vector/comparison profile is inconsistent.");
        ValidateOutcomes(e.GetProperty("directedOutcomes"), cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        return new(compile.ActualSha256, evaluator.ActualSha256, factBusLayout.ActualSha256!,
            "passed (producer-reported)", "IndependentCombinationalDifferential (producer-reported)",
            "generated-independent-executor-expected-values (producer-reported)", "StructuralOnly (producer-reported)",
            Digest(c, "rankedHwirSha256"), rankedMlir, rankedRtl, testbench, simulationLog, waveform,
            evaluatorVectors, directed, random, outputs, total, Array.AsReadOnly(compileRanks),
            "UNQUALIFIED producer declarations; attempt hashes and tool/source identities are not manifest-bound; ranked HWIR digest is semantic metadata, not the hwir-preview file SHA; StructuralOnly; Formal NotRun; no source-level, sequential reset/stall/replay, Golden or CPU equivalence established.");
    }

    private static void ValidateOutcomes(JsonElement outcomes, CancellationToken token)
    {
        if (outcomes.ValueKind != JsonValueKind.Array || outcomes.GetArrayLength() != DirectedNames.Length)
            throw new InvalidDataException("Assist-ranked directed outcome list is outside its pinned profile.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (int index = 0; index < outcomes.GetArrayLength(); index++)
        {
            token.ThrowIfCancellationRequested();
            JsonElement outcome = outcomes[index];
            Exact(outcome, OutcomeFields);
            string name = Text(outcome, "name", 96);
            if (name != DirectedNames[index] || !seen.Add(name))
                throw new InvalidDataException("Assist-ranked directed outcome order/profile is unsupported.");
            Integer(outcome, "finalScanActive", 0, 1);
            Integer(outcome, "injectionCount", 0, 1_000_000);
            JsonElement attempts = outcome.GetProperty("attempts");
            if (attempts.ValueKind != JsonValueKind.Array || attempts.GetArrayLength() != 4)
                throw new InvalidDataException("Assist-ranked outcome must contain four rank attempts.");
            foreach (JsonElement attempt in attempts.EnumerateArray())
            {
                Exact(attempt, AttemptFields);
                foreach (string field in AttemptFields)
                    if (field != "rejectReason") Integer(attempt, field, 0, 1);
                Integer(attempt, "rejectReason", 0, 255);
            }
        }
    }

    private static StudioArtifactInspection Receipt(IReadOnlyList<StudioArtifactInspection> items,
        string id, string filename, ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaximumReceiptBytes)
            throw new InvalidDataException("Assist-ranked receipt is outside its byte bound.");
        StudioArtifactInspection item = One(items, id, StudioArtifactKind.CandidateRunProvenance, filename);
        string sha = Convert.ToHexString(SHA256.HashData(bytes.Span)).ToLowerInvariant();
        if (!item.HasDeclaredDigest || item.ActualSize != bytes.Length || item.Artifact.ByteLength != bytes.Length ||
            !Same(sha, item.Artifact.Sha256) || !Same(sha, item.ActualSha256))
            throw new InvalidDataException("Assist-ranked receipt bytes do not match the manifest: " + id);
        return item;
    }

    private static string Link(IReadOnlyList<StudioArtifactInspection> items, string id,
        StudioArtifactKind kind, string filename, string digest)
    {
        StudioArtifactInspection item = One(items, id, kind, filename);
        if (!item.HasDeclaredDigest || !Same(item.Artifact.Sha256, digest) ||
            !Same(item.ActualSha256, digest) || item.Artifact.ByteLength != item.ActualSize)
            throw new InvalidDataException("Assist-ranked linked artifact mismatch: " + id);
        return (item.Artifact.Sha256 ?? throw new InvalidDataException("Assist-ranked linked artifact SHA is absent."))
            .ToLowerInvariant();
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> items,
        string id, StudioArtifactKind kind, string filename)
    {
        StudioArtifactInspection[] found = items.Where(item => item.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind ||
            !string.Equals(Path.GetFileName(found[0].Artifact.RelativePath), filename, StringComparison.Ordinal))
            throw new InvalidDataException("Missing or incorrectly typed assist-ranked artifact: " + id);
        return found[0];
    }

    private static int[] RankCounts(JsonElement ranks)
    {
        Exact(ranks, Ranks);
        return Ranks.Select(rank => Integer(ranks, rank, 0, 1_000_000)).ToArray();
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes) => JsonDocument.Parse(bytes,
        new JsonDocumentOptions { MaxDepth = 12, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });

    private static void Exact(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected assist-ranked JSON object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!seen.Add(property.Name) || !names.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate assist-ranked JSON property.");
        if (seen.Count != names.Length || names.Any(name => !seen.Contains(name)))
            throw new InvalidDataException("Assist-ranked JSON property set is incomplete.");
    }

    private static string Text(JsonElement obj, string name, int maximum)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text || text.Length > maximum || text.Any(char.IsControl))
            throw new InvalidDataException("Invalid assist-ranked text field: " + name);
        return text;
    }

    private static string Digest(JsonElement obj, string name)
    {
        string value = Text(obj, name, 64);
        if (value.Length != 64 || value.Any(character => !char.IsAsciiHexDigit(character)))
            throw new InvalidDataException("Invalid assist-ranked SHA-256 field: " + name);
        return value.ToLowerInvariant();
    }

    private static int Integer(JsonElement obj, string name, int minimum, int maximum)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int number) ||
            number < minimum || number > maximum)
            throw new InvalidDataException("Assist-ranked value is outside its bound: " + name);
        return number;
    }

    private static bool Same(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
