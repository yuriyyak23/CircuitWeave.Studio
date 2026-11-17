using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded producer-reported scheduler TDM legacy-rank receipt.</summary>
public sealed record StudioSchedulerTdmLegacyRankReceipt(
    string ReceiptSha256, string SchedulerSha256, string MethodSha256, string AdmissionSha256,
    string EligibilitySha256, string HwirSha256, string RtlSha256, string TestbenchSha256,
    string SimulationLogSha256, string Status, string Scope, IReadOnlyList<string> DynamicGateInputs,
    IReadOnlyList<string> LegacyRanks, int Attempts, int AcceptedCalls, int PhaseHits,
    int ForcedHits, int LegacyRotateHits, int FinalCount, string Qualification);

/// <summary>Reads only the exact TDM legacy-rank receipt and its three manifest-bound output artifacts.</summary>
public sealed class SchedulerTdmLegacyRankReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-scheduler-tdm-legacy-rank";
    public const string ReceiptArtifactId = "scheduler-tdm-evidence";
    private const string LegacyRankSnapshot = "0dfcaf951d687e96087a2cf738c08d3dc254dc8cb0ee97ae5cd25410eb6de1e8";
    private const string PortStateSnapshot = "969f62255d981c6e28567b66b6a9c82962b13cab181efaaa12b2a59c49c10d83";
    private const string Schema = "circuitweave.scheduler-tdm-rank-candidate-evidence/v1";
    private const string Status = "candidate-structural-only";
    private const string Scope = "The phase is enabled only for a valid call when PipelinedFspEnabled is false and the current boundary guard allows the bundle. This collapses the checked exhaustive SCHED1/SCHED2 early-return enum; boundary_guard_blocked remains an explicit per-call input from the runtime legality service. ready_port_mask represents per-VT (_smtPortValid && _smtPorts nonnull) state and eligible_virtual_thread_mask is the FSM runnable mask; HWIR masks eligibility to SMT_WAYS=4, intersects both masks, then tests non-owner bits 1..3 for background readiness. Four two-bit rank outputs encode GetRankedVirtualThread(i, forceTdm) for the consumed legacy branch; credit ranking ignores these legacy ranks. Credit-ranked order and admission, boundary decision logic, physical reset/clock mapping, and target initialization qualification remain outside this candidate.";
    private const string GateFsp = "pipelined_fsp_enabled: phase decode is false when enabled because SCHED1/SCHED2 both return";
    private const string GateBoundary = "boundary_guard_blocked: current legality decision, recomputed upstream per call";
    private const string GatePortMasks = "smt_port_valid_mask & smt_port_nonnull_mask: per-VT ready port predicate";
    private const string GateRunnableMask = "eligible_virtual_thread_mask & 0x0f: four-way runnable normalization; visible-ready intersection and background bits derived in HWIR";
    private const string RankNormal = "forceTdm=0: [0,1,2,3]";
    private const string RankForced = "forceTdm=1: [1,2,3,0]";
    private const string RankBranch = "selected only in CreditFairnessEnabled=false branch";
    private const string Notice = "Pipeline/boundary decisions and normalized visible-ready mask are explicit inputs; backgroundReady is derived as (visibleReadyMask & 0b1110) != 0. Simulation proves only this candidate model, not mask construction, source-to-RTL, or Processor equivalence.";
    private const string PortStateNotice = "Pipeline/boundary decisions and three raw port/runnable masks are explicit per-call inputs; ready-port, normalized eligibility, visible-ready, and background predicate are derived in HWIR. Simulation proves this explicit-input model only, not runtime signal wiring, source-to-RTL, or Processor equivalence.";
    private const string PortStateScope = "The phase is enabled only for a valid call when PipelinedFspEnabled is false and the current boundary guard allows the bundle. This collapses the checked exhaustive SCHED1/SCHED2 early-return enum; boundary_guard_blocked remains an explicit per-call input from the runtime legality service. smt_port_valid_mask and smt_port_nonnull_mask represent the per-VT source conditions _smtPortValid[vt] and _smtPorts[vt] != null; HWIR intersects them, normalizes the FSM runnable mask to SMT_WAYS=4, intersects readiness with eligibility, then tests non-owner bits 1..3 for background readiness. Four two-bit rank outputs encode GetRankedVirtualThread(i, forceTdm) for the consumed legacy branch; credit ranking ignores these legacy ranks. Credit-ranked order and admission, boundary decision logic, physical reset/clock mapping, and target initialization qualification remain outside this candidate.";
    private const int ReceiptBytes = 2380;
    private const int RtlBytes = 3361;
    private const int TestbenchBytes = 5070;
    private const int SimulationLogBytes = 154;
    private static readonly string[] ProfileIds = ["dot", "hwir", "processor-capturedSources", "processor-sourceDependencies",
        "processor-sourceInventory", ReceiptArtifactId, "scheduler-tdm-simulation-log", "scheduler-tdm-systemverilog",
        "scheduler-tdm-testbench", "source-map"];
    private static readonly IReadOnlyDictionary<string, (StudioArtifactKind Kind, string File)> Profile =
        new Dictionary<string, (StudioArtifactKind, string)>(StringComparer.Ordinal)
        {
            ["dot"] = (StudioArtifactKind.DotGraph, "graph.dot"),
            ["hwir"] = (StudioArtifactKind.HardwareIr, "hwir-preview.json"),
            ["processor-capturedSources"] = (StudioArtifactKind.CapturedSources, "captured-sources.json"),
            ["processor-sourceDependencies"] = (StudioArtifactKind.SourceDependencies, "source-dependencies.json"),
            ["processor-sourceInventory"] = (StudioArtifactKind.SourceInventory, "source-inventory.json"),
            [ReceiptArtifactId] = (StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-evidence.json"),
            ["scheduler-tdm-simulation-log"] = (StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-simulation.log"),
            ["scheduler-tdm-systemverilog"] = (StudioArtifactKind.SystemVerilog, "scheduler-tdm.sv"),
            ["scheduler-tdm-testbench"] = (StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-testbench.sv"),
            ["source-map"] = (StudioArtifactKind.SourceMap, "source-map.json")
        };
    private static readonly IReadOnlyDictionary<string, int> LegacyRankSizes = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["dot"] = 18_554, ["hwir"] = 52_448, ["processor-capturedSources"] = 14_610_774,
        ["processor-sourceDependencies"] = 7_708_219, ["processor-sourceInventory"] = 31_702_159,
        [ReceiptArtifactId] = 2_380, ["scheduler-tdm-simulation-log"] = 154,
        ["scheduler-tdm-systemverilog"] = 3_361, ["scheduler-tdm-testbench"] = 5_070, ["source-map"] = 34_053
    };
    private static readonly IReadOnlyDictionary<string, int> PortStateSizes = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["dot"] = 19_186, ["hwir"] = 54_018, ["processor-capturedSources"] = 14_610_774,
        ["processor-sourceDependencies"] = 7_708_219, ["processor-sourceInventory"] = 31_702_159,
        [ReceiptArtifactId] = 2_678, ["scheduler-tdm-simulation-log"] = 156,
        ["scheduler-tdm-systemverilog"] = 3_482, ["scheduler-tdm-testbench"] = 6_009, ["source-map"] = 34_778
    };
    private const string Qualification = "UNQUALIFIED; StructuralOnly; Formal NotRun. This is producer-reported candidate-model data; it does not prove ready-mask construction, source-to-RTL or Processor equivalence, credit-ranked order/admission, boundary decision logic, physical reset/clock mapping, or target initialization.";

    public StudioSchedulerTdmLegacyRankReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != ProfileIds.Length ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(ProfileIds))
            throw new InvalidDataException("Unsupported scheduler TDM legacy-rank manifest profile.");
        string firstPath = project.Artifacts[0].RelativePath.Replace('\\', '/');
        string snapshot = firstPath.StartsWith("snapshots/" + LegacyRankSnapshot + "/", StringComparison.Ordinal)
            ? LegacyRankSnapshot
            : firstPath.StartsWith("snapshots/" + PortStateSnapshot + "/", StringComparison.Ordinal)
                ? PortStateSnapshot : throw new InvalidDataException("Unsupported scheduler TDM legacy-rank snapshot.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
            if (!Profile.TryGetValue(artifact.Id, out (StudioArtifactKind Kind, string File) expected) || artifact.Kind != expected.Kind ||
                artifact.RelativePath.Replace('\\', '/') != "snapshots/" + snapshot + "/" + expected.File ||
                artifact.ByteLength != (snapshot == LegacyRankSnapshot ? LegacyRankSizes[artifact.Id] : PortStateSizes[artifact.Id]))
                throw new InvalidDataException("Scheduler TDM legacy-rank profile references an unexpected path or artifact type.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Scheduler TDM legacy-rank artifacts are not a unique manifest projection.");
        int receiptSize = snapshot == LegacyRankSnapshot ? ReceiptBytes : 2678;
        int rtlSize = snapshot == LegacyRankSnapshot ? RtlBytes : 3482;
        int testbenchSize = snapshot == LegacyRankSnapshot ? TestbenchBytes : 6009;
        int simulationLogSize = snapshot == LegacyRankSnapshot ? SimulationLogBytes : 156;
        if (receiptBytes.Length != receiptSize) throw new InvalidDataException("Scheduler TDM legacy-rank receipt has an unexpected byte length.");
        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance,
            "scheduler-tdm-evidence.json", receiptSize);
        string receiptSha = Hash(receiptBytes.Span);
        Link(receipt, receiptSha, receiptSize);
        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Scheduler TDM legacy-rank receipt root must be an object.");
        Exact(root, "schema", "status", "scope", "schedulerSha256", "methodSha256", "admissionSha256",
            "eligibilitySha256", "hwirSha256", "rtlSha256", "dynamicGateInputs", "testbenchSha256",
            "simulationLogSha256", "legacyRanks", "simulation", "notice");
        string expectedNotice = snapshot == LegacyRankSnapshot ? Notice : PortStateNotice;
        if (Text(root, "schema", 96) != Schema || Text(root, "status", 64) != Status ||
            Text(root, "notice", 512) != expectedNotice)
            throw new InvalidDataException("Scheduler TDM legacy-rank receipt claims are outside the surveyed profile.");
        string scope = Text(root, "scope", 1200);
        string scheduler = Digest(root, "schedulerSha256"), method = Digest(root, "methodSha256"),
            admission = Digest(root, "admissionSha256"), eligibility = Digest(root, "eligibilitySha256"),
            hwir = Digest(root, "hwirSha256"), rtl = Digest(root, "rtlSha256"),
            testbench = Digest(root, "testbenchSha256"), log = Digest(root, "simulationLogSha256");
        string[] gates = Strings(root, "dynamicGateInputs", snapshot == LegacyRankSnapshot ? 2 : 4, 256);
        string[] ranks = Strings(root, "legacyRanks", 3, 128);
        string expectedScope = snapshot == LegacyRankSnapshot ? Scope : PortStateScope;
        string[] expectedGates = snapshot == LegacyRankSnapshot
            ? [GateFsp, GateBoundary]
            : [GateFsp, GateBoundary, GatePortMasks, GateRunnableMask];
        if (scope != expectedScope || !gates.SequenceEqual(expectedGates, StringComparer.Ordinal) ||
            !ranks.SequenceEqual(new[] { RankNormal, RankForced, RankBranch }, StringComparer.Ordinal))
            throw new InvalidDataException("Scheduler TDM legacy-rank scope or dynamic claims are outside the surveyed profile.");
        JsonElement simulation = Object(root, "simulation");
        Exact(simulation, "tool", "attempts", "acceptedCalls", "phaseHits", "forcedHits", "legacyRotateHits", "finalCount");
        if (Text(simulation, "tool", 64) != "Icarus Verilog 12.0") throw new InvalidDataException("Scheduler TDM legacy-rank tool claim is outside the surveyed profile.");
        int attempts = Integer(simulation, "attempts", 1028, 1028), accepted = Integer(simulation, "acceptedCalls", 736, 736),
            phases = Integer(simulation, "phaseHits", 6, 6), forced = Integer(simulation, "forcedHits", 1, 1),
            rotations = Integer(simulation, "legacyRotateHits", 1, 1), finalCount = Integer(simulation, "finalCount", 736, 736);
        Link(One(inspections, "scheduler-tdm-systemverilog", StudioArtifactKind.SystemVerilog, "scheduler-tdm.sv", rtlSize), rtl, rtlSize);
        Link(One(inspections, "scheduler-tdm-testbench", StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-testbench.sv", testbenchSize), testbench, testbenchSize);
        Link(One(inspections, "scheduler-tdm-simulation-log", StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-simulation.log", simulationLogSize), log, simulationLogSize);
        // scheduler/method/admission/eligibility/HWIR digests are producer claims, not manifest-bound inputs here.
        cancellationToken.ThrowIfCancellationRequested();
        return new(receiptSha, scheduler, method, admission, eligibility, hwir, rtl, testbench, log, Status,
            scope, Array.AsReadOnly(gates), Array.AsReadOnly(ranks), attempts, accepted, phases, forced, rotations,
            finalCount, Qualification);
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id,
        StudioArtifactKind kind, string fileName, int size)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        return found.Length == 1 && found[0].Artifact.Kind == kind && Path.GetFileName(found[0].Artifact.RelativePath) == fileName &&
            found[0].Artifact.ByteLength == size ? found[0] : throw new InvalidDataException("Missing or incorrectly typed scheduler TDM legacy-rank artifact: " + id);
    }
    private static void Link(StudioArtifactInspection artifact, string sha, int size)
    {
        if (!artifact.HasDeclaredDigest || artifact.Artifact.ByteLength != size || artifact.ActualSize != size ||
            !Same(artifact.Artifact.Sha256, sha) || !Same(artifact.ActualSha256, sha))
            throw new InvalidDataException("Scheduler TDM legacy-rank artifact is not manifest-bound: " + artifact.Artifact.Id);
    }
    private static JsonElement Object(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object ? value : throw new InvalidDataException("Invalid scheduler TDM legacy-rank JSON object: " + name);
    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal), actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject()) if (!expected.Contains(property.Name) || !actual.Add(property.Name)) throw new InvalidDataException("Unknown or duplicate scheduler TDM legacy-rank field.");
        if (actual.Count != expected.Count) throw new InvalidDataException("Incomplete scheduler TDM legacy-rank field set.");
    }
    private static string Text(JsonElement obj, string name, int max) => obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl) ? text : throw new InvalidDataException("Invalid scheduler TDM legacy-rank field: " + name);
    private static string[] Strings(JsonElement obj, string name, int count, int maxLength)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != count)
            throw new InvalidDataException("Invalid scheduler TDM legacy-rank array: " + name);
        string[] rows = value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } text && text.Length <= maxLength && !text.Any(char.IsControl)
            ? text : throw new InvalidDataException("Invalid scheduler TDM legacy-rank array item: " + name)).ToArray();
        return rows;
    }
    private static int Integer(JsonElement obj, string name, int min, int max) => obj.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number) && number >= min && number <= max ? number : throw new InvalidDataException("Scheduler TDM legacy-rank count outside bounds: " + name);
    private static string Digest(JsonElement obj, string name) { string value = Text(obj, name, 64); return value.Length == 64 && value.All(char.IsAsciiHexDigit) ? value.ToLowerInvariant() : throw new InvalidDataException("Invalid scheduler TDM legacy-rank SHA-256 field: " + name); }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
