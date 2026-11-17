using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Read-only producer receipt projection for one pipeline memory-step candidate.</summary>
public sealed record StudioPipelineMemoryStepReceipts(
    string CandidateReceiptSha256, string RunReceiptSha256, string EvaluatorReceiptSha256,
    string CandidateStatus, string RunStatus, string EvaluatorResult,
    string HwirSemanticSha256, string MlirSha256, string RtlSha256,
    string VectorsSha256, string TestbenchSha256, string SimulationLogSha256,
    int Modules, int Vectors, int EvaluatorVectors,
    int PipelineDisabledHoldChecks, int EnabledPostEdgeStallAdvanceChecks,
    int SecondEnabledControllerEdgePublicationChecks,
    int StaleQueuedHeadSkippedChecks, int CanceledInServiceCompletionSuppressedChecks,
    int CanceledPublishedCompletionUnavailableToTakeChecks,
    IReadOnlyList<string> Limitations,
    string Qualification);

/// <summary>
/// Parses three optional producer receipts for one exact publication profile. Receipt
/// hashes and linked artifact bytes are checked against the manifest; producer source,
/// tool and evaluator claims remain unauthenticated and never change workspace trust.
/// </summary>
public sealed class PipelineMemoryStepReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-pipeline-memory-logical-step";
    public const string CandidateArtifactId = "pipeline-step-provenance";
    public const string RunArtifactId = "pipeline-step-run-receipt";
    public const string EvaluatorArtifactId = "pipeline-step-independent-evaluator";
    private const int MaximumReceiptBytes = 16 * 1024;
    private const string CandidateSchema = "circuitweave.hybridcpu.pipeline-memory-step-candidate/v1";
    private const string RunSchema = "circuitweave.hybridcpu.pipeline-memory-step-rtl-run/v1";
    private const string EvaluatorSchema = "circuitweave.hybridcpu.pipeline-memory-independent-evaluator/v1";
    private static readonly string[] Excluded =
    [
        "physicalClock", "physicalReset", "physicalRamPorts", "ramLatency", "ramCollisions",
        "securePipelineAdmission", "sharedCoreCwtDedupAndRebase", "trap", "retire",
        "cpuEquivalence", "GoldenEquivalence"
    ];
    private static readonly string[] Coverage =
    [
        "pipelineDisabledHolds", "enabledWithPostEdgeStallAdvances",
        "completionPublishesAtSecondEnabledControllerEdge", "canceledQueuedHeadSkipped",
        "canceledInServiceCompletionSuppressed", "canceledPublishedCompletionUnavailableToTake"
    ];

    public StudioPipelineMemoryStepReceipts Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections,
        ReadOnlyMemory<byte> candidateBytes, ReadOnlyMemory<byte> runBytes,
        ReadOnlyMemory<byte> evaluatorBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported pipeline memory-step project.");
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Pipeline memory-step artifacts are not a unique manifest projection.");

        StudioArtifactInspection candidate = Receipt(inspections, CandidateArtifactId,
            "pipeline-memory-step-candidate.json", candidateBytes);
        StudioArtifactInspection run = Receipt(inspections, RunArtifactId,
            "pipeline-memory-step-rtl-run.json", runBytes);
        StudioArtifactInspection evaluator = Receipt(inspections, EvaluatorArtifactId,
            "pipeline-memory-step-independent-evaluator.json", evaluatorBytes);

        using JsonDocument candidateDoc = Parse(candidateBytes);
        using JsonDocument runDoc = Parse(runBytes);
        using JsonDocument evaluatorDoc = Parse(evaluatorBytes);
        JsonElement c = candidateDoc.RootElement;
        JsonElement r = runDoc.RootElement;
        JsonElement e = evaluatorDoc.RootElement;
        Exact(c, "schema", "status", "verification", "source", "sourceOrder", "scope", "excluded", "hwirSha256", "rtlSha256", "rtlRunSha256");
        Exact(c.GetProperty("source"), "controllerSha256", "bindingSha256", "stageFlowSha256");
        Exact(r, "schema", "status", "source", "hwirSha256", "mlirSha256", "rtlSha256", "rawExportSha256", "modules", "vectorsSha256", "independentEvaluatorSha256", "testbenchSha256", "simulationLogSha256", "vectors", "coverage", "independentReference", "tools", "runnerSha256", "limitations");
        Exact(r.GetProperty("source"), "repository", "commit", "controllerPath", "controllerSha256", "bindingPath", "bindingSha256", "stageFlowPath", "stageFlowSha256");
        Exact(r.GetProperty("coverage"), Coverage);
        Exact(r.GetProperty("tools"), "circtOptVersion", "circtOptSha256", "iverilogVersion", "iverilogSha256", "vvpVersion", "vvpSha256");
        Exact(e, "schema", "result", "vectors", "directedTrace", "staleQueuedHeadSkippedChecks", "canceledInServiceCompletionSuppressedChecks", "canceledPublishedCompletionUnavailableToTakeChecks", "pipelineDisabledHoldChecks", "enabledPostEdgeStallAdvanceChecks", "secondEnabledControllerEdgePublicationChecks", "reference");
        Exact(e.GetProperty("directedTrace"), "startStep", "endStep", "stateBasis");

        if (Text(c, "schema", 128) != CandidateSchema || Text(c, "status", 64) != "candidateOnly" ||
            Text(c, "verification", 64) != "StructuralOnly" ||
            Text(r, "schema", 128) != RunSchema || Text(r, "status", 64) != "candidate-rtl-simulated-unqualified" ||
            Text(e, "schema", 128) != EvaluatorSchema || Text(e, "result", 32) != "PASS")
            throw new InvalidDataException("Unsupported or trust-raising pipeline memory-step receipt profile.");

        string hwir = Digest(c, "hwirSha256");
        if (!Same(hwir, Digest(r, "hwirSha256")))
            throw new InvalidDataException("Pipeline memory-step semantic HWIR digests disagree.");
        string rtl = Digest(c, "rtlSha256");
        string runDigest = Digest(c, "rtlRunSha256");
        string runSha = (run.Artifact.Sha256 ??
            throw new InvalidDataException("Pipeline memory-step run receipt has no manifest SHA."))
            .ToLowerInvariant();
        if (!Same(rtl, Digest(r, "rtlSha256")) || !Same(rtl, Link(inspections, "pipeline-step-rtl", StudioArtifactKind.SystemVerilog, "pipeline-memory-step-rtl.sv", Digest(r, "rtlSha256"))) ||
            !Same(runDigest, runSha) || !Same(runDigest, run.ActualSha256))
            throw new InvalidDataException("Pipeline memory-step candidate receipt links disagree with the manifest.");

        string mlir = Link(inspections, "pipeline-step-mlir", StudioArtifactKind.Mlir, "pipeline-memory-step.mlir", Digest(r, "mlirSha256"));
        string vectors = Link(inspections, "pipeline-step-vectors", StudioArtifactKind.CandidateRunProvenance, "pipeline-memory-step-vectors.txt", Digest(r, "vectorsSha256"));
        string testbench = Link(inspections, "pipeline-step-testbench", StudioArtifactKind.CandidateRunProvenance, "pipeline-memory-step.tb.sv", Digest(r, "testbenchSha256"));
        string simulationLog = Link(inspections, "pipeline-step-simulation-log", StudioArtifactKind.CandidateRunProvenance, "pipeline-memory-step-simulation.log", Digest(r, "simulationLogSha256"));
        string evaluatorSha = Link(inspections, EvaluatorArtifactId, StudioArtifactKind.CandidateRunProvenance,
            "pipeline-memory-step-independent-evaluator.json", Digest(r, "independentEvaluatorSha256"));
        if (!Same(evaluatorSha, evaluator.ActualSha256) ||
            !Same(Digest(r, "rtlSha256"), rtl) ||
            Int(r, "vectors", 1, 1_000_000) != Int(e, "vectors", 1, 1_000_000))
            throw new InvalidDataException("Pipeline memory-step run/evaluator receipt links disagree.");

        foreach (string name in new[] { "controllerSha256", "bindingSha256", "stageFlowSha256" })
        {
            cancellationToken.ThrowIfCancellationRequested();
            string candidateSource = Digest(c.GetProperty("source"), name);
            string runSource = Digest(r.GetProperty("source"), name);
            if (!Same(candidateSource, runSource)) throw new InvalidDataException("Pipeline memory-step source declarations disagree.");
        }

        string[] excluded = Strings(c, "excluded", Excluded);
        string[] limitations = Strings(r, "limitations", expected: null, maximum: 16, maxText: 256);
        if (limitations.Length < 5 || !limitations.Any(x => x.Contains("no physical", StringComparison.OrdinalIgnoreCase)) ||
            !limitations.Any(x => x.Contains("no CPU", StringComparison.OrdinalIgnoreCase)) ||
            Text(c, "status", 64) != "candidateOnly" || Text(e, "result", 32) != "PASS")
            throw new InvalidDataException("Pipeline memory-step limitations are incomplete.");
        foreach (string name in Coverage)
            if (r.GetProperty("coverage").GetProperty(name).ValueKind != JsonValueKind.True)
                throw new InvalidDataException("Pipeline memory-step coverage declarations are incomplete.");

        int modules = Int(r, "modules", 1, 64);
        int vectorsCount = Int(r, "vectors", 1, 1_000_000);
        int evaluatorVectors = Int(e, "vectors", 1, 1_000_000);
        int[] checks =
        [
            Int(e, "pipelineDisabledHoldChecks", 1, 1_000_000),
            Int(e, "enabledPostEdgeStallAdvanceChecks", 1, 1_000_000),
            Int(e, "secondEnabledControllerEdgePublicationChecks", 1, 1_000_000),
            Int(e, "staleQueuedHeadSkippedChecks", 1, 1_000_000),
            Int(e, "canceledInServiceCompletionSuppressedChecks", 1, 1_000_000),
            Int(e, "canceledPublishedCompletionUnavailableToTakeChecks", 1, 1_000_000)
        ];
        if (modules != 3 || vectorsCount != evaluatorVectors ||
            Int(e.GetProperty("directedTrace"), "endStep", 0, 1_000_000) < Int(e.GetProperty("directedTrace"), "startStep", 0, 1_000_000) ||
            checks[0] != 200 || checks[1] != 29 || checks[2] != 1 || checks[3] != 1 || checks[4] != 1 || checks[5] != 1)
            throw new InvalidDataException("Pipeline memory-step counts do not match the pinned publication profile.");

        return new(candidate.ActualSha256, run.ActualSha256, evaluator.ActualSha256,
            "candidateOnly", "candidate-rtl-simulated-unqualified", "PASS (producer-reported)",
            hwir, mlir, rtl, vectors, testbench, simulationLog, modules, vectorsCount, evaluatorVectors,
            checks[0], checks[1], checks[2], checks[3], checks[4], checks[5],
            Array.AsReadOnly(limitations),
            "Producer-reported candidate and evaluator PASS are UNQUALIFIED; receipts and tool/source claims are not independent evidence; StructuralOnly; Formal NotRun; no physical clock/reset/RAM or CPU/Golden equivalence established.");
    }

    private static StudioArtifactInspection Receipt(IReadOnlyList<StudioArtifactInspection> items, string id,
        string filename, ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaximumReceiptBytes) throw new InvalidDataException("Pipeline memory-step receipt is outside its byte bound.");
        StudioArtifactInspection item = One(items, id, StudioArtifactKind.CandidateRunProvenance, filename);
        string sha = Convert.ToHexString(SHA256.HashData(bytes.Span)).ToLowerInvariant();
        if (!item.HasDeclaredDigest || item.ActualSize != bytes.Length || item.Artifact.ByteLength != bytes.Length ||
            !Same(sha, item.Artifact.Sha256) || !Same(sha, item.ActualSha256))
            throw new InvalidDataException("Pipeline memory-step receipt bytes do not match manifest identity: " + id);
        return item;
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> items, string id,
        StudioArtifactKind kind, string filename)
    {
        StudioArtifactInspection[] found = items.Where(item => item.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind || Path.GetFileName(found[0].Artifact.RelativePath) != filename)
            throw new InvalidDataException("Missing or incorrectly typed pipeline memory-step artifact: " + id);
        return found[0];
    }

    private static string Link(IReadOnlyList<StudioArtifactInspection> items, string id, StudioArtifactKind kind,
        string filename, string digest)
    {
        StudioArtifactInspection item = One(items, id, kind, filename);
        if (!item.HasDeclaredDigest || !Same(item.Artifact.Sha256, digest) || !Same(item.ActualSha256, digest) ||
            item.Artifact.ByteLength != item.ActualSize)
            throw new InvalidDataException("Pipeline memory-step linked artifact mismatch: " + id);
        return (item.Artifact.Sha256 ??
            throw new InvalidDataException("Pipeline memory-step linked artifact has no manifest SHA."))
            .ToLowerInvariant();
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes) => JsonDocument.Parse(bytes,
        new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });

    private static void Exact(JsonElement obj, params string[] names)
    {
        if (obj.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected pipeline memory-step JSON object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!seen.Add(property.Name) || !names.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate pipeline memory-step property.");
        if (seen.Count != names.Length || names.Any(name => !seen.Contains(name)))
            throw new InvalidDataException("Pipeline memory-step property set is incomplete.");
    }

    private static string Text(JsonElement obj, string name, int max)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out JsonElement value) ||
            value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text ||
            text.Length > max || text.Any(char.IsControl)) throw new InvalidDataException("Invalid pipeline memory-step field: " + name);
        return text;
    }

    private static string Digest(JsonElement obj, string name)
    {
        string value = Text(obj, name, 64);
        if (value.Length != 64 || value.Any(ch => !char.IsAsciiHexDigit(ch))) throw new InvalidDataException("Invalid pipeline memory-step digest.");
        return value.ToLowerInvariant();
    }

    private static int Int(JsonElement obj, string name, int min, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int count) || count < min || count > max)
            throw new InvalidDataException("Pipeline memory-step count is outside its bound: " + name);
        return count;
    }

    private static string[] Strings(JsonElement obj, string name, string[]? expected, int maximum = 32, int maxText = 128)
    {
        JsonElement array = obj.GetProperty(name);
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > maximum ||
            (expected is not null && array.GetArrayLength() != expected.Length)) throw new InvalidDataException("Invalid pipeline memory-step list: " + name);
        string[] values = array.EnumerateArray().Select(item =>
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { Length: > 0 } value || value.Length > maxText || value.Any(char.IsControl))
                throw new InvalidDataException("Invalid pipeline memory-step list item: " + name);
            return value;
        }).ToArray();
        if (expected is not null && !values.SequenceEqual(expected, StringComparer.Ordinal))
            throw new InvalidDataException("Pipeline memory-step exclusion list is incomplete.");
        return values;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
