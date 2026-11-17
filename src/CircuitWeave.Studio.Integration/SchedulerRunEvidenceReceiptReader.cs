using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Compact, unqualified observation of the exact scheduler run receipt.</summary>
public sealed record StudioSchedulerRunEvidenceReceipt(string ReceiptSha256,
    string ProducerReportedStatus, string SimulationResult, int SimulationVectors,
    string ClassAdmissionResult, int ClassAdmissionCases, int BoundArtifactCount,
    string Qualification);

/// <summary>Reads one exact producer receipt as inert data; it never resolves receipt paths or runs tools.</summary>
public sealed class SchedulerRunEvidenceReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-scheduler-outer-gate-refresh";
    public const string ReceiptArtifactId = "scheduler-outer-gate-refresh-run-evidence";
    private const int MaximumBytes = 16 * 1024;
    private const string Schema = "circuitweave.hybridcpu-scheduler-outer-gate-refresh-run/v1";

    private static readonly (string File, string ArtifactId, StudioArtifactKind Kind)[] LinkedArtifacts =
    [
        ("scheduler-outer-gate-refresh.hwir.json", "scheduler-outer-gate-refresh-canonical-hwir", StudioArtifactKind.CandidateRunProvenance),
        ("scheduler-outer-gate-refresh.mlir", "scheduler-outer-gate-refresh-mlir", StudioArtifactKind.Mlir),
        ("design.sv", "scheduler-outer-gate-refresh-rtl", StudioArtifactKind.SystemVerilog),
        ("circt-export-mixed.txt", "scheduler-outer-gate-refresh-circt-export", StudioArtifactKind.CandidateRunProvenance),
        ("scheduler-outer-gate-refresh.tb.sv", "scheduler-outer-gate-refresh-testbench", StudioArtifactKind.CandidateRunProvenance),
        ("scheduler-outer-gate-vectors.hex", "scheduler-outer-gate-refresh-vectors", StudioArtifactKind.CandidateRunProvenance),
        ("circt-version.txt", "scheduler-outer-gate-refresh-circt-version", StudioArtifactKind.CandidateRunProvenance),
        ("iverilog-version.txt", "scheduler-outer-gate-refresh-iverilog-version", StudioArtifactKind.CandidateRunProvenance),
        ("vvp-version.txt", "scheduler-outer-gate-refresh-vvp-version", StudioArtifactKind.CandidateRunProvenance),
        ("simulation.log", "scheduler-outer-gate-refresh-simulation-log", StudioArtifactKind.CandidateRunProvenance),
        ("scheduler-class-admission-vectors.json", "scheduler-outer-gate-refresh-class-admission-vectors", StudioArtifactKind.CandidateRunProvenance),
        ("golden-scheduler-source-comparison-6946ccab.json", "scheduler-outer-gate-refresh-golden-source-comparison", StudioArtifactKind.CandidateRunProvenance),
        ("sourceProjectionReceipt.json", "scheduler-outer-gate-refresh-source-projection-receipt", StudioArtifactKind.CandidateRunProvenance)
    ];

    public StudioSchedulerRunEvidenceReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported scheduler run-evidence project.");
        if (bytes.Length is 0 or > MaximumBytes)
            throw new InvalidDataException("Scheduler run-evidence receipt is outside its 16 KiB limit.");
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Scheduler receipt artifacts are not a unique projection of the loaded manifest.");

        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance);
        if (!receipt.HasDeclaredDigest || receipt.ActualSize != bytes.Length ||
            receipt.Artifact.ByteLength != receipt.ActualSize || !Same(receipt.Artifact.Sha256, receipt.ActualSha256) ||
            !Same(Convert.ToHexString(SHA256.HashData(bytes.Span)), receipt.ActualSha256))
            throw new InvalidDataException("Scheduler run-evidence bytes do not match the imported artifact pin.");

        using JsonDocument document = JsonDocument.Parse(bytes,
            new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
        JsonElement root = document.RootElement;
        Exact(root, "schema", "status", "sourceProjectionReceiptSha256", "canonicalHwirDigest", "artifacts",
            "artifactsSourceProjectionReceipt", "simulation", "rtlSha256", "mlirSha256", "vectorsSha256", "classAdmission");
        if (Text(root, "schema", 128) != Schema || Text(root, "status", 64) != "PASS")
            throw new InvalidDataException("Unsupported scheduler run-evidence schema or status.");
        _ = Hash(root, "canonicalHwirDigest"); // Canonical serialization digest is not the manifest artifact SHA.

        Dictionary<string, (string ArtifactId, StudioArtifactKind Kind)> expected = LinkedArtifacts.ToDictionary(
            item => item.File, item => (item.ArtifactId, item.Kind), StringComparer.Ordinal);
        JsonElement artifactHashes = root.GetProperty("artifacts");
        if (artifactHashes.ValueKind != JsonValueKind.Object || artifactHashes.EnumerateObject().Count() != expected.Count + 1)
            throw new InvalidDataException("Scheduler run-evidence artifact map has an unsupported shape.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        int bound = 0;
        foreach (JsonProperty property in artifactHashes.EnumerateObject())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!seen.Add(property.Name)) throw new InvalidDataException("Duplicate scheduler artifact hash declaration.");
            Exact(property.Value, "sha256");
            string hash = Hash(property.Value, "sha256");
            if (expected.TryGetValue(property.Name, out (string ArtifactId, StudioArtifactKind Kind) link))
            {
                RequireArtifact(inspections, link.ArtifactId, link.Kind, hash);
                bound++;
            }
            else if (property.Name != "compile.log")
                throw new InvalidDataException("Unknown scheduler artifact hash declaration.");
            // compile.log is not a published manifest artifact; its digest remains inert metadata.
        }
        if (expected.Keys.Any(name => !seen.Contains(name)) || !seen.Contains("compile.log"))
            throw new InvalidDataException("Scheduler run-evidence artifact map is incomplete.");

        string projectionHash = Hash(root, "sourceProjectionReceiptSha256");
        RequireArtifact(inspections, "scheduler-outer-gate-refresh-source-projection-receipt",
            StudioArtifactKind.CandidateRunProvenance, projectionHash);
        JsonElement projectionLink = root.GetProperty("artifactsSourceProjectionReceipt");
        Exact(projectionLink, "sha256");
        if (!Same(Hash(projectionLink, "sha256"), projectionHash))
            throw new InvalidDataException("Scheduler source-projection receipt links disagree.");

        JsonElement simulation = root.GetProperty("simulation");
        Exact(simulation, "result", "vectors", "logSha256");
        string simulationResult = Text(simulation, "result", 64);
        if (simulationResult != "PASS") throw new InvalidDataException("Unsupported producer simulation result.");
        int simulationVectors = Count(simulation, "vectors");
        string simulationLogHash = Hash(simulation, "logSha256");
        RequireArtifact(inspections, "scheduler-outer-gate-refresh-simulation-log",
            StudioArtifactKind.CandidateRunProvenance, simulationLogHash);

        string rtlHash = Hash(root, "rtlSha256");
        string mlirHash = Hash(root, "mlirSha256");
        string vectorsHash = Hash(root, "vectorsSha256");
        RequireArtifact(inspections, "scheduler-outer-gate-refresh-rtl", StudioArtifactKind.SystemVerilog, rtlHash);
        RequireArtifact(inspections, "scheduler-outer-gate-refresh-mlir", StudioArtifactKind.Mlir, mlirHash);
        RequireArtifact(inspections, "scheduler-outer-gate-refresh-vectors", StudioArtifactKind.CandidateRunProvenance, vectorsHash);

        JsonElement admission = root.GetProperty("classAdmission");
        Exact(admission, "result", "cases", "vectorSha256", "vectorsSha256");
        string admissionResult = Text(admission, "result", 64);
        if (admissionResult != "PASS") throw new InvalidDataException("Unsupported class-admission result.");
        int admissionCases = Count(admission, "cases");
        string admissionVectorHash = Hash(admission, "vectorSha256");
        if (!Same(admissionVectorHash, Hash(admission, "vectorsSha256")))
            throw new InvalidDataException("Scheduler class-admission vector hashes disagree.");
        RequireArtifact(inspections, "scheduler-outer-gate-refresh-class-admission-vectors",
            StudioArtifactKind.CandidateRunProvenance, admissionVectorHash);

        return new(receipt.ActualSha256.ToLowerInvariant(), "PASS (producer-reported)",
            "PASS (producer-reported)", simulationVectors, "PASS (producer-reported)", admissionCases, bound,
            "UNQUALIFIED; StructuralOnly; Formal NotRun; no C# ↔ HWIR ↔ RTL or formal equivalence claim");
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> inspections,
        string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] found = inspections.Where(item => item.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind)
            throw new InvalidDataException("Missing or incorrectly typed scheduler artifact: " + id);
        return found[0];
    }

    private static void RequireArtifact(IReadOnlyList<StudioArtifactInspection> inspections,
        string id, StudioArtifactKind kind, string hash)
    {
        StudioArtifactInspection item = One(inspections, id, kind);
        if (!item.HasDeclaredDigest || item.ActualSize <= 0 || item.Artifact.ByteLength != item.ActualSize ||
            !Same(item.Artifact.Sha256, item.ActualSha256) || !Same(item.ActualSha256, hash))
            throw new InvalidDataException("Scheduler receipt link does not match its pinned artifact: " + id);
    }

    private static void Exact(JsonElement element, params string[] properties)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected scheduler receipt object.");
        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!found.Add(property.Name) || !properties.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate scheduler receipt property.");
        if (found.Count != properties.Length || properties.Any(name => !found.Contains(name)))
            throw new InvalidDataException("Scheduler receipt property set is incomplete.");
    }

    private static string Text(JsonElement element, string property, int maximum)
    {
        if (!element.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text || text.Length > maximum ||
            text.Any(character => char.IsControl(character)))
            throw new InvalidDataException("Invalid scheduler receipt text: " + property);
        return text;
    }

    private static string Hash(JsonElement element, string property) =>
        ValidateHash(element.TryGetProperty(property, out JsonElement value) ? value : default, property);

    private static string ValidateHash(JsonElement value, string property)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: 64 } text ||
            text.Any(character => !Uri.IsHexDigit(character)))
            throw new InvalidDataException("Invalid scheduler receipt digest: " + property);
        return text;
    }

    private static int Count(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out JsonElement value) || !value.TryGetInt32(out int count) ||
            count is < 1 or > 10_000_000)
            throw new InvalidDataException("Invalid scheduler receipt count: " + property);
        return count;
    }

    private static bool Same(string? left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
