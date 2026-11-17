using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Producer-reported, manifest-bound observations for one Stage B lane publication.</summary>
public sealed record StudioStageBLaneSummary(
    string SemanticReceiptSha256, string SimulationReceiptSha256,
    string RtlSha256, string SimulationLogSha256, string WaveformSha256,
    int Vectors, int ExhaustiveLaneMasks, int ReplayChooserCases, int DirectedRtlScenarios,
    string SemanticStatus, string SimulationStatus, string Scope, string Qualification);

/// <summary>Reads bounded data only; receipt claims never change workspace trust.</summary>
public sealed class StageBLaneReader
{
    public const string SupportedProjectId = "hybridcpu-stage-b-lane";
    public const string SemanticArtifactId = "stage-b-lane-crosscheck";
    public const string SimulationArtifactId = "stage-b-lane-receipt";
    public const string RtlArtifactId = "stage-b-lane-rtl";
    public const string LogArtifactId = "stage-b-lane-vvp-log";
    public const string WaveformArtifactId = "stage-b-lane-waveform";
    private const string Snapshot = "a7fba2fe7962a98a1ccd9bbbf64a5ad628c6084a9b1d45bbdb279c1c3c96710c";
    private const int MaximumReceiptBytes = 16 * 1024;
    private static readonly string[] ProfileArtifactIds =
    [
        "dot", "hwir", "source-map", "stage-b-lane-captured-sources", "stage-b-lane-crosscheck",
        "stage-b-lane-mlir", "stage-b-lane-receipt", "stage-b-lane-rtl",
        "stage-b-lane-source-inventory", "stage-b-lane-source-pins", "stage-b-lane-testbench",
        "stage-b-lane-tool-hashes", "stage-b-lane-vvp-log", "stage-b-lane-waveform"
    ];
    private const string SemanticScope = "Independent scalar evaluator over validated HWIR, source-extracted slot-class map and separately coded lane chooser oracle; no CPU timeline or Golden equivalence.";
    private const string SimulationScope = "Combinational Stage B lane materialization; no Stage A, scheduler state mutation/commit, CPU cycle/reset/stall/replay trace, or Golden equivalence.";
    private static readonly string[] SemanticFields = ["schema", "status", "vectors", "exhaustiveHardPinnedLane6Masks", "exhaustiveReplayChooserCases", "scope"];
    private static readonly string[] SimulationFields = ["schema", "status", "independentVectors", "hardPinnedLane6ExhaustiveMasks", "replayChooserCases", "directedRtlScenarios", "firtoolSha256", "iverilogSha256", "vvpSha256", "rtlSha256", "vcdSha256", "simulationLogSha256", "scope"];

    public StudioStageBLaneSummary Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections,
        ReadOnlyMemory<byte> semanticBytes, ReadOnlyMemory<byte> simulationBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != ProfileArtifactIds.Length ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(ProfileArtifactIds))
            throw new InvalidDataException("Unsupported Stage B lane project profile.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Stage B lane artifacts are not a unique manifest projection.");
        foreach (StudioArtifactInspection inspection in inspections)
        {
            string relative = inspection.Artifact.RelativePath.Replace('\\', '/');
            if (!relative.StartsWith("snapshots/" + Snapshot + "/", StringComparison.Ordinal))
                throw new InvalidDataException("Stage B lane profile references a different snapshot.");
        }

        StudioArtifactInspection semanticRow = Receipt(inspections, SemanticArtifactId,
            "stage-b-lane-semantic-crosscheck.json", semanticBytes);
        StudioArtifactInspection simulationRow = Receipt(inspections, SimulationArtifactId,
            "stage-b-lane-simulation-receipt.json", simulationBytes);
        using JsonDocument semanticDoc = Parse(semanticBytes), simulationDoc = Parse(simulationBytes);
        JsonElement semantic = semanticDoc.RootElement, simulation = simulationDoc.RootElement;
        Exact(semantic, SemanticFields);
        Exact(simulation, SimulationFields);
        if (Text(semantic, "schema", 96) != "circuitweave.stage-b-lane-crosscheck/v1" ||
            Text(simulation, "schema", 96) != "circuitweave.stage-b-lane-rtl-receipt/v1")
            throw new InvalidDataException("Unsupported Stage B lane receipt schema.");
        string semanticStatus = Text(semantic, "status", 32);
        string simulationStatus = Text(simulation, "status", 32);
        int vectors = Integer(semantic, "vectors", 1, 100_000);
        int semanticMasks = Integer(semantic, "exhaustiveHardPinnedLane6Masks", 1, 100_000);
        int semanticReplay = Integer(semantic, "exhaustiveReplayChooserCases", 1, 100_000);
        int rtlVectors = Integer(simulation, "independentVectors", 1, 100_000);
        int rtlMasks = Integer(simulation, "hardPinnedLane6ExhaustiveMasks", 1, 100_000);
        int rtlReplay = Integer(simulation, "replayChooserCases", 1, 100_000);
        int scenarios = Integer(simulation, "directedRtlScenarios", 1, 100);
        if (semanticStatus != "passed" || simulationStatus != "passed" || vectors != 74744 ||
            rtlVectors != vectors || semanticMasks != 65536 || rtlMasks != semanticMasks ||
            semanticReplay != 5120 || rtlReplay != semanticReplay || scenarios != 7)
            throw new InvalidDataException("Stage B lane receipt values are outside the surveyed profile.");
        if (Text(semantic, "scope", 512) != SemanticScope || Text(simulation, "scope", 512) != SimulationScope)
            throw new InvalidDataException("Stage B lane scope profile is unsupported.");

        StudioArtifactInspection rtl = One(inspections, RtlArtifactId, StudioArtifactKind.SystemVerilog, "stage-b-lane.sv");
        StudioArtifactInspection testbench = One(inspections, "stage-b-lane-testbench", StudioArtifactKind.SystemVerilog, "stage-b-lane.tb.sv");
        StudioArtifactInspection log = One(inspections, LogArtifactId, StudioArtifactKind.CandidateRunProvenance, "vvp-simulation.log");
        StudioArtifactInspection waveform = One(inspections, WaveformArtifactId, StudioArtifactKind.VcdWaveform, "stage-b-lane.vcd");
        string rtlSha = Link(rtl, Digest(simulation, "rtlSha256"));
        string logSha = Link(log, Digest(simulation, "simulationLogSha256"));
        string waveformSha = Link(waveform, Digest(simulation, "vcdSha256"));
        _ = Link(testbench, testbench.Artifact.Sha256 ?? string.Empty); // Manifest-bound only; the receipt has no testbench link.
        foreach (string field in new[] { "firtoolSha256", "iverilogSha256", "vvpSha256" }) _ = Digest(simulation, field);
        cancellationToken.ThrowIfCancellationRequested();
        return new(semanticRow.ActualSha256, simulationRow.ActualSha256, rtlSha, logSha, waveformSha,
            vectors, semanticMasks, semanticReplay, scenarios, "passed (producer-reported)",
            "passed (producer-reported)", SemanticScope + " " + SimulationScope,
            "UNQUALIFIED; StructuralOnly; Formal NotRun; producer claims only; no Stage A, scheduler mutation/commit, CPU cycle/reset/stall/replay, or Golden equivalence.");
    }

    private static StudioArtifactInspection Receipt(IReadOnlyList<StudioArtifactInspection> rows, string id,
        string filename, ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaximumReceiptBytes) throw new InvalidDataException("Stage B lane receipt exceeds byte bound.");
        StudioArtifactInspection row = One(rows, id, StudioArtifactKind.CandidateRunProvenance, filename);
        string sha = Convert.ToHexString(SHA256.HashData(bytes.Span)).ToLowerInvariant();
        if (!row.HasDeclaredDigest || row.Artifact.ByteLength != bytes.Length || row.ActualSize != bytes.Length ||
            !Same(row.Artifact.Sha256, sha) || !Same(row.ActualSha256, sha))
            throw new InvalidDataException("Stage B lane receipt is not bound to manifest bytes.");
        return row;
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id,
        StudioArtifactKind kind, string filename)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind ||
            Path.GetFileName(found[0].Artifact.RelativePath) != filename)
            throw new InvalidDataException("Missing or incorrectly typed Stage B lane artifact: " + id);
        return found[0];
    }

    private static string Link(StudioArtifactInspection row, string expected)
    {
        if (expected.Length != 64 || !row.HasDeclaredDigest || !Same(row.Artifact.Sha256, expected) ||
            !Same(row.ActualSha256, expected) || row.Artifact.ByteLength != row.ActualSize)
            throw new InvalidDataException("Stage B lane output does not match manifest bytes: " + row.Artifact.Id);
        return expected.ToLowerInvariant();
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes) => JsonDocument.Parse(bytes,
        new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });

    private static void Exact(JsonElement value, string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected Stage B lane receipt object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!seen.Add(property.Name) || !names.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate Stage B lane receipt property.");
        if (seen.Count != names.Length) throw new InvalidDataException("Stage B lane receipt property set incomplete.");
    }

    private static string Text(JsonElement obj, string name, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text || text.Length > max || text.Any(char.IsControl))
            throw new InvalidDataException("Invalid Stage B lane receipt text: " + name);
        return text;
    }

    private static string Digest(JsonElement obj, string name)
    {
        string value = Text(obj, name, 64);
        if (value.Length != 64 || value.Any(character => !char.IsAsciiHexDigit(character)))
            throw new InvalidDataException("Invalid Stage B lane digest: " + name);
        return value.ToLowerInvariant();
    }

    private static int Integer(JsonElement obj, string name, int min, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int number) || number < min || number > max)
            throw new InvalidDataException("Stage B lane receipt number outside bounds: " + name);
        return number;
    }

    private static bool Same(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
