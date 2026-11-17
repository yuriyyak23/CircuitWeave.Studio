using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Small data-only projection of the exact assist-reservation producer profile.</summary>
public sealed record StudioAssistReservationSummary(
    string SemanticReceiptSha256, string SimulationReceiptSha256, string RtlSha256,
    string TestbenchSha256, string SimulationLogSha256, string WaveformSha256,
    int SemanticVectors, int RtlScenarios, string SemanticStatus, string SimulationStatus,
    string Scope, string Qualification);

/// <summary>Manifest-bound receipt reader; producer PASS labels are never proof authority.</summary>
public sealed class AssistReservationReader
{
    public const string SupportedProjectId = "hybridcpu-assist-reservation";
    public const string SemanticReceiptArtifactId = "assist-reservation-semantic-crosscheck";
    public const string SimulationReceiptArtifactId = "assist-reservation-simulation-receipt";
    public const string RtlArtifactId = "assist-reservation-rtl";
    public const string TestbenchArtifactId = "assist-reservation-testbench";
    public const string LogArtifactId = "assist-reservation-vvp-log";
    public const string WaveformArtifactId = "assist-reservation-waveform";
    private const int MaxBytes = 16 * 1024;
    private static readonly string[] SemanticFields = ["schema", "status", "vectors", "oracle", "scope"];
    private static readonly string[] SimulationFields = ["schema", "status", "semanticVectors", "rtlScenarios", "firtoolSha256", "iverilogSha256", "vvpSha256", "rtlSha256", "vcdSha256", "simulationLogSha256", "scope"];

    public StudioAssistReservationSummary Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> semanticBytes,
        ReadOnlyMemory<byte> simulationBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project || project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported assist-reservation project profile.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Assist-reservation artifacts are not a unique manifest projection.");
        StudioArtifactInspection semantic = Receipt(inspections, SemanticReceiptArtifactId, "assist-reservation-semantic-crosscheck.json", semanticBytes);
        StudioArtifactInspection simulation = Receipt(inspections, SimulationReceiptArtifactId, "assist-reservation-simulation-receipt.json", simulationBytes);
        using JsonDocument semanticDoc = Parse(semanticBytes), simulationDoc = Parse(simulationBytes);
        JsonElement s = semanticDoc.RootElement, r = simulationDoc.RootElement;
        Exact(s, SemanticFields); Exact(r, SimulationFields);
        if (Text(s, "schema", 96) != "circuitweave.assist-reservation-crosscheck/v3" ||
            Text(r, "schema", 96) != "circuitweave.assist-reservation-rtl-receipt/v1")
            throw new InvalidDataException("Unsupported assist-reservation receipt schema.");
        string semanticStatus = Text(s, "status", 32), simulationStatus = Text(r, "status", 32);
        int vectors = Integer(s, "vectors", 1, 100_000), semanticVectors = Integer(r, "semanticVectors", 1, 100_000);
        int scenarios = Integer(r, "rtlScenarios", 1, 100);
        if (semanticStatus != "passed" || simulationStatus != "passed" || vectors != 24192 || semanticVectors != vectors || scenarios != 11)
            throw new InvalidDataException("Assist-reservation receipt values are outside the surveyed producer profile.");
        string scope = Text(s, "scope", 512);
        string simScope = Text(r, "scope", 512);
        if (scope != "Combinational sampled-state projection. Not dynamic scheduler execution, full SRF register-array elaboration, RTL equivalence to Golden, or cycle/reset validation." ||
            simScope != "Quick independent combinational evaluator plus eleven directed reservation and Stage A/B counter scenarios, including unrecognized ResourceConflict telemetry encodings. No Golden equivalence, CPU cycle behavior, or clock/reset proof.")
            throw new InvalidDataException("Assist-reservation scope profile is unsupported.");
        StudioArtifactInspection rtl = One(inspections, RtlArtifactId, StudioArtifactKind.SystemVerilog, "assist-reservation.sv");
        StudioArtifactInspection tb = One(inspections, TestbenchArtifactId, StudioArtifactKind.SystemVerilog, "assist-reservation.tb.sv");
        StudioArtifactInspection log = One(inspections, LogArtifactId, StudioArtifactKind.CandidateRunProvenance, "vvp-simulation.log");
        StudioArtifactInspection vcd = One(inspections, WaveformArtifactId, StudioArtifactKind.VcdWaveform, "assist-reservation.vcd");
        string rtlSha = Link(rtl, Digest(r, "rtlSha256"));
        string tbSha = Link(tb, tb.Artifact.Sha256!);
        string logSha = Link(log, Digest(r, "simulationLogSha256"));
        string vcdSha = Link(vcd, Digest(r, "vcdSha256"));
        if (!Same(tbSha, tb.Artifact.Sha256) || !Same(logSha, log.Artifact.Sha256) || !Same(vcdSha, vcd.Artifact.Sha256))
            throw new InvalidDataException("Assist-reservation output pins mismatch.");
        foreach (string field in new[] { "firtoolSha256", "iverilogSha256", "vvpSha256" }) _ = Digest(r, field);
        cancellationToken.ThrowIfCancellationRequested();
        return new(semantic.ActualSha256, simulation.ActualSha256, rtlSha, tbSha, logSha, vcdSha,
            vectors, scenarios, "passed (producer-reported)", "passed (producer-reported)", scope + " " + simScope,
            "UNQUALIFIED; StructuralOnly; Formal NotRun; producer claims only; no dynamic scheduler, Golden, RTL equivalence, CPU cycle, clock or reset proof.");
    }

    private static StudioArtifactInspection Receipt(IReadOnlyList<StudioArtifactInspection> rows, string id, string filename, ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw new InvalidDataException("Assist-reservation receipt exceeds byte bound.");
        StudioArtifactInspection row = One(rows, id, StudioArtifactKind.CandidateRunProvenance, filename);
        string sha = Convert.ToHexString(SHA256.HashData(bytes.Span)).ToLowerInvariant();
        if (!row.HasDeclaredDigest || row.Artifact.ByteLength != bytes.Length || row.ActualSize != bytes.Length || !Same(row.Artifact.Sha256, sha) || !Same(row.ActualSha256, sha))
            throw new InvalidDataException("Assist-reservation receipt is not bound to manifest bytes.");
        return row;
    }
    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id, StudioArtifactKind kind, string name)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind || Path.GetFileName(found[0].Artifact.RelativePath) != name)
            throw new InvalidDataException("Missing or incorrectly typed assist-reservation artifact: " + id);
        return found[0];
    }
    private static string Link(StudioArtifactInspection row, string expected)
    {
        if (!row.HasDeclaredDigest || !Same(row.Artifact.Sha256, expected) || !Same(row.ActualSha256, expected) || row.Artifact.ByteLength != row.ActualSize)
            throw new InvalidDataException("Assist-reservation output does not match manifest bytes: " + row.Artifact.Id);
        return expected.ToLowerInvariant();
    }
    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes) => JsonDocument.Parse(bytes,
        new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
    private static void Exact(JsonElement value, string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected receipt JSON object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty p in value.EnumerateObject()) if (!seen.Add(p.Name) || !names.Contains(p.Name, StringComparer.Ordinal)) throw new InvalidDataException("Unknown or duplicate receipt property.");
        if (seen.Count != names.Length) throw new InvalidDataException("Receipt property set incomplete.");
    }
    private static string Text(JsonElement obj, string name, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement v) || v.ValueKind != JsonValueKind.String || v.GetString() is not { Length: > 0 } s || s.Length > max || s.Any(char.IsControl)) throw new InvalidDataException("Invalid receipt text: " + name);
        return s;
    }
    private static string Digest(JsonElement obj, string name)
    {
        string s = Text(obj, name, 64);
        if (s.Length != 64 || s.Any(c => !char.IsAsciiHexDigit(c))) throw new InvalidDataException("Invalid receipt digest: " + name);
        return s.ToLowerInvariant();
    }
    private static int Integer(JsonElement obj, string name, int min, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement v) || !v.TryGetInt32(out int n) || n < min || n > max) throw new InvalidDataException("Receipt number outside bounds: " + name);
        return n;
    }
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
