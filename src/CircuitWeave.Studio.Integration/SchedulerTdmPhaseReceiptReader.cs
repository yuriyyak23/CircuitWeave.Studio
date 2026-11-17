using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded producer-reported scheduler TDM candidate receipt.</summary>
public sealed record StudioSchedulerTdmPhaseReceipt(
    string ReceiptSha256, string SchedulerSha256, string MethodSha256, string HwirSha256,
    string RtlSha256, string TestbenchSha256, string SimulationLogSha256,
    string Status, string Scope, int Attempts, int AcceptedCalls, int PhaseHits,
    int ForcedHits, int LegacyRotateHits, int FinalCount, string Qualification);

/// <summary>Reads one surveyed receipt and checks only its manifest-bound published siblings.</summary>
public sealed class SchedulerTdmPhaseReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-scheduler-tdm-phase";
    public const string ReceiptArtifactId = "scheduler-tdm-evidence";
    private const string Snapshot = "88bb1be720421eed62d9f42c1d2ca47807fe8a7fff46659f5ecc8baace7d46f4";
    private const string Schema = "circuitweave.scheduler-tdm-phase-candidate-evidence/v1";
    private const string Status = "candidate-structural-only";
    private const string Scope = "is_tdm_slot uses (post-increment counter mod 64)==0 only when the call is valid and explicit tdm_decode_valid is true. That input must be recomputed for this invocation after both pipeline bypass branches and boundary guard. background_ready is the normalized current HasReadyBackgroundCandidates result, including eligibility and valid SMT ports. force_tdm is is_tdm_slot && background_ready. legacy_tdm_rotate additionally requires CreditFairnessEnabled=false; credit ranking ignores TDM forcing. No full ordering/admission, outer-gate elaboration, physical reset/clock mapping, or target initialization qualification.";
    private const string Notice = "External pipeline/boundary gate and normalized ready mask are explicit inputs. Simulation proves only this candidate model, not source-to-RTL or Processor equivalence.";
    private const int ReceiptBytes = 1571;
    private const string Qualification = "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported candidate-model simulation only; no C#-to-RTL or Processor equivalence, full ordering/admission, outer-gate elaboration, physical reset/clock mapping, or target initialization qualification.";
    private static readonly string[] ProfileIds = ["dot", "hwir", ReceiptArtifactId, "scheduler-tdm-simulation-log", "scheduler-tdm-systemverilog", "scheduler-tdm-testbench", "source-map"];

    public StudioSchedulerTdmPhaseReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != ProfileIds.Length ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(ProfileIds))
            throw new InvalidDataException("Unsupported scheduler TDM receipt manifest profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
            if (!artifact.RelativePath.Replace('\\', '/').StartsWith("snapshots/" + Snapshot + "/", StringComparison.Ordinal))
                throw new InvalidDataException("Scheduler TDM receipt profile references another snapshot.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Scheduler TDM artifacts are not a unique manifest projection.");
        if (receiptBytes.Length != ReceiptBytes) throw new InvalidDataException("Scheduler TDM receipt has an unexpected byte length.");
        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-evidence.json", ReceiptBytes);
        string receiptSha = Hash(receiptBytes.Span);
        Link(receipt, receiptSha, ReceiptBytes);
        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Scheduler TDM receipt root must be an object.");
        Exact(root, "schema", "status", "scope", "schedulerSha256", "methodSha256", "hwirSha256", "rtlSha256", "testbenchSha256", "simulationLogSha256", "simulation", "notice");
        if (Text(root, "schema", 96) != Schema || Text(root, "status", 64) != Status ||
            Text(root, "scope", 1024) != Scope || Text(root, "notice", 256) != Notice)
            throw new InvalidDataException("Scheduler TDM receipt claims are outside the surveyed profile.");
        string scheduler = Digest(root, "schedulerSha256"), method = Digest(root, "methodSha256"),
            hwir = Digest(root, "hwirSha256"), rtl = Digest(root, "rtlSha256"),
            testbench = Digest(root, "testbenchSha256"), log = Digest(root, "simulationLogSha256");
        JsonElement simulation = Object(root, "simulation");
        Exact(simulation, "tool", "attempts", "acceptedCalls", "phaseHits", "forcedHits", "legacyRotateHits", "finalCount");
        if (Text(simulation, "tool", 64) != "Icarus Verilog 12.0") throw new InvalidDataException("Scheduler TDM tool claim is outside the surveyed profile.");
        int attempts = Integer(simulation, "attempts", 1028, 1028), accepted = Integer(simulation, "acceptedCalls", 736, 736),
            phases = Integer(simulation, "phaseHits", 8, 8), forced = Integer(simulation, "forcedHits", 5, 5),
            legacy = Integer(simulation, "legacyRotateHits", 3, 3), finalCount = Integer(simulation, "finalCount", 736, 736);
        // Producer hwirSha256 is a declared candidate source digest, not the digest of
        // the manifest's hwir-preview.json publication. Keep it explicitly unbound.
        _ = One(inspections, "hwir", StudioArtifactKind.HardwareIr, "hwir-preview.json", 24730);
        Link(One(inspections, "scheduler-tdm-systemverilog", StudioArtifactKind.SystemVerilog, "scheduler-tdm.sv", 1610), rtl, 1610);
        Link(One(inspections, "scheduler-tdm-testbench", StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-testbench.sv", 3338), testbench, 3338);
        Link(One(inspections, "scheduler-tdm-simulation-log", StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-simulation.log", 140), log, 140);
        cancellationToken.ThrowIfCancellationRequested();
        return new(receiptSha, scheduler, method, hwir, rtl, testbench, log, Status, Scope,
            attempts, accepted, phases, forced, legacy, finalCount, Qualification);
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id, StudioArtifactKind kind, string fileName, int? size)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        return found.Length == 1 && found[0].Artifact.Kind == kind && Path.GetFileName(found[0].Artifact.RelativePath) == fileName &&
            (size is null || found[0].Artifact.ByteLength == size) ? found[0] : throw new InvalidDataException("Missing or incorrectly typed scheduler TDM artifact: " + id);
    }
    private static void Link(StudioArtifactInspection artifact, string sha, int? size = null)
    {
        if (!artifact.HasDeclaredDigest || artifact.Artifact.ByteLength != artifact.ActualSize || size is not null && artifact.ActualSize != size ||
            !Same(artifact.Artifact.Sha256, sha) || !Same(artifact.ActualSha256, sha))
            throw new InvalidDataException("Scheduler TDM artifact is not manifest-bound: " + artifact.Artifact.Id);
    }
    private static JsonElement Object(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object ? value : throw new InvalidDataException("Invalid scheduler TDM JSON object: " + name);
    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal), actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject()) if (!expected.Contains(property.Name) || !actual.Add(property.Name)) throw new InvalidDataException("Unknown or duplicate scheduler TDM receipt field.");
        if (actual.Count != expected.Count) throw new InvalidDataException("Incomplete scheduler TDM receipt field set.");
    }
    private static string Text(JsonElement obj, string name, int max) => obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl) ? text : throw new InvalidDataException("Invalid scheduler TDM receipt field: " + name);
    private static int Integer(JsonElement obj, string name, int min, int max) => obj.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number) && number >= min && number <= max ? number : throw new InvalidDataException("Scheduler TDM receipt value outside bounds: " + name);
    private static string Digest(JsonElement obj, string name) { string value = Text(obj, name, 64); return value.Length == 64 && value.All(char.IsAsciiHexDigit) ? value.ToLowerInvariant() : throw new InvalidDataException("Invalid scheduler TDM SHA-256 field: " + name); }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
