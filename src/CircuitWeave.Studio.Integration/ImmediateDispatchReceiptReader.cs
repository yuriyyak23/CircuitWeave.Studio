using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Unqualified, data-only observation of an imported finite dispatch candidate.</summary>
public sealed record StudioImmediateDispatchReceipt(string ReceiptSha256, int CaseCount,
    string MlirSha256, string RtlSha256, string WaveformSha256,
    string ProducerReportedStatus, string Qualification, string ReceiptProfile);

/// <summary>Parses only the exact imported immediate-dispatch receipt contract; never executes its claims.</summary>
public sealed class ImmediateDispatchReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-working-scalar-dispatch";
    public const string ArtifactId = "windows-candidate-receipt";
    private const int MaximumBytes = 16 * 1024;
    private const string WrapperSchema = "circuitweave.imported-windows-candidate/v1";
    private const string ReceiptSchema = "circuitweave.immediate-dispatch-source-oracle/v1";
    private const string Scope = "Caller-supplied run receipt and hashes match; producer did not execute or independently attest tools, vectors, RTL, waveform or equivalence.";
    private const string HighMultiplySchema = "circuitweave.high-multiply-dispatch-source-oracle/v1";
    private static readonly string[] CommonKeys = { "schema", "status", "cases", "aluSha256", "enumSha256", "mlirSha256", "vectorsSha256", "rtlSha256", "waveformSha256", "oracle", "simulation", "limitations" };
    private static readonly string[] BaseFiveKeys = { "schema", "status", "cases", "projectSha256", "mlirSha256", "vectorsSha256", "rtlSha256", "waveformSha256", "aluSha256", "enumSha256", "circtSha256", "iverilogSha256", "vvpSha256", "vectorBenchSha256", "scope", "caseBreakdown", "sourceAstOracle", "rtlVerification", "toolPaths", "limitations" };
    private static readonly string[] VerifiedCandidateKeys = { "schema", "status", "cases", "projectSha256", "mlirSha256", "vectorsSha256", "rtlSha256", "waveformSha256", "aluSha256", "enumSha256", "circtSha256", "iverilogSha256", "vvpSha256", "vectorBenchSha256", "admissionBenchSha256", "admissionCases", "immediateBoundaryCases", "wordImmediateBoundaryCases", "immediateBoundaryBenchSha256", "bitBoundaryCases", "bitBoundaryBenchSha256", "minmaxBoundaryCases", "minmaxBoundaryBenchSha256", "shiftBoundaryCases", "shiftBoundaryBenchSha256", "scope" };
    private static readonly string[] HighMultiplyKeys = { "schema", "status", "cases", "mlirSha256", "vectorsSha256", "rtlSha256", "waveformSha256", "aluSha256", "enumSha256", "toolchain", "slice", "notes" };

    public StudioImmediateDispatchReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> artifacts, ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(artifacts);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported immediate-dispatch project.");
        if (bytes.Length is 0 or > MaximumBytes) throw new InvalidDataException("Immediate-dispatch receipt size is outside its limit.");
        StudioArtifactInspection pin = artifacts.SingleOrDefault(a => a.Artifact.Id == ArtifactId)
            ?? throw new InvalidDataException("Immediate-dispatch receipt artifact is missing.");
        if (pin.Artifact.Kind != StudioArtifactKind.CandidateRunProvenance || pin.ActualSize != bytes.Length ||
            !SameHash(pin.ActualSha256, HashBytes(bytes.Span)) || pin.Artifact.Sha256 is not { } receiptPin || !SameHash(receiptPin, pin.ActualSha256))
            throw new InvalidDataException("Immediate-dispatch receipt bytes do not match the inspected artifact pin.");

        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = doc.RootElement;
        Exact(root, "schema", "status", "scope", "receipt");
        if (Text(root, "schema", 96) != WrapperSchema || Text(root, "status", 64) != "unattested-candidate" ||
            Text(root, "scope", 512) != Scope) throw new InvalidDataException("Unsupported candidate wrapper contract.");
        JsonElement r = root.GetProperty("receipt");
        string profile;
        if (HasExactKeys(r, CommonKeys)) profile = "immediate-dispatch-v1";
        else if (HasExactKeys(r, BaseFiveKeys)) profile = "immediate-dispatch-base-five-v1";
        else if (HasExactKeys(r, VerifiedCandidateKeys)) profile = "immediate-dispatch-verified-candidate-v1";
        else if (HasExactKeys(r, HighMultiplyKeys)) profile = "immediate-dispatch-high-multiply-v1";
        else throw new InvalidDataException("Unsupported immediate-dispatch receipt profile.");
        string expectedSchema = profile == "immediate-dispatch-high-multiply-v1" ? HighMultiplySchema : ReceiptSchema;
        if (Text(r, "schema", 96) != expectedSchema || Text(r, "status", 64) != "finite-candidate")
            throw new InvalidDataException("Unsupported immediate-dispatch receipt contract.");
        JsonElement caseValue = r.GetProperty("cases");
        if (caseValue.ValueKind != JsonValueKind.Number || !caseValue.TryGetInt32(out int cases))
            throw new InvalidDataException("Invalid immediate-dispatch case count.");
        if (cases is < 1 or > 1_000_000) throw new InvalidDataException("Immediate-dispatch case count exceeds its limit.");
        foreach (string field in new[] { "aluSha256", "enumSha256", "mlirSha256", "vectorsSha256", "rtlSha256", "waveformSha256" }) _ = Hash(r, field);
        if (profile != "immediate-dispatch-v1")
        {
            foreach (string field in r.EnumerateObject().Where(p => p.Name.EndsWith("Sha256", StringComparison.Ordinal)).Select(p => p.Name)) _ = Hash(r, field);
            if (r.TryGetProperty("projectSha256", out _)) _ = Hash(r, "projectSha256");
            if (profile == "immediate-dispatch-base-five-v1") ValidateBaseFive(r);
            else if (profile == "immediate-dispatch-verified-candidate-v1") ValidateVerifiedCandidate(r);
            else if (profile == "immediate-dispatch-high-multiply-v1") ValidateHighMultiply(r, cases);
        }
        RequireLink(artifacts, "hierarchy-mlir", StudioArtifactKind.Mlir, Hash(r, "mlirSha256"));
        RequireLink(artifacts, "windows-candidate-rtl", StudioArtifactKind.SystemVerilog, Hash(r, "rtlSha256"));
        RequireLink(artifacts, "windows-candidate-waveform", StudioArtifactKind.VcdWaveform, Hash(r, "waveformSha256"));
        if (profile == "immediate-dispatch-v1") { _ = Text(r, "oracle", 512); _ = Text(r, "simulation", 512); }
        if (r.TryGetProperty("limitations", out JsonElement limits) && (limits.ValueKind != JsonValueKind.Array || limits.GetArrayLength() is < 1 or > 8 ||
            limits.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.String || (v.GetString()?.Length ?? 0) > 512)))
            throw new InvalidDataException("Immediate-dispatch limitations exceed their supported shape.");
        return new(pin.ActualSha256, cases, Hash(r, "mlirSha256"), Hash(r, "rtlSha256"), Hash(r, "waveformSha256"),
            "finite-candidate / unattested-candidate", "UNQUALIFIED; no Golden equivalence; no formal proof", profile);
    }

    private static bool HasExactKeys(JsonElement element, IReadOnlyCollection<string> expected)
    {
        if (element.ValueKind != JsonValueKind.Object) return false;
        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (JsonProperty p in element.EnumerateObject()) if (!found.Add(p.Name)) return false;
        return found.Count == expected.Count && expected.All(found.Contains);
    }

    private static void ValidateBaseFive(JsonElement r)
    {
        _ = Text(r, "scope", 1024); _ = Text(r, "sourceAstOracle", 1024); _ = Text(r, "rtlVerification", 1024);
        JsonElement breakdown = r.GetProperty("caseBreakdown");
        Exact(breakdown, "edgeValues", "edgePairsPerArm", "randomPairsPerArm", "opcodeEncodingsPerPair", "edgeCases", "randomCases", "total");
        long total = 0;
        foreach (JsonProperty p in breakdown.EnumerateObject())
        {
            int n = p.Value.GetInt32();
            if (n is < 1 or > 1_000_000) throw new InvalidDataException("Immediate-dispatch breakdown is outside its limit.");
            if (p.Name is "edgeCases" or "randomCases") total = checked(total + n);
        }
        if (total != r.GetProperty("cases").GetInt32() || breakdown.GetProperty("total").GetInt32() != total)
            throw new InvalidDataException("Immediate-dispatch breakdown count does not match cases.");
        JsonElement paths = r.GetProperty("toolPaths");
        Exact(paths, "circt", "iverilog", "vvp");
        foreach (JsonProperty p in paths.EnumerateObject()) _ = Text(paths, p.Name, 1024);
    }

    private static void ValidateVerifiedCandidate(JsonElement r)
    {
        _ = Text(r, "scope", 1024);
        foreach (string field in new[] { "admissionCases", "immediateBoundaryCases", "wordImmediateBoundaryCases", "bitBoundaryCases", "minmaxBoundaryCases", "shiftBoundaryCases" })
            if (r.GetProperty(field).GetInt32() is < 1 or > 1_000_000) throw new InvalidDataException("Immediate-dispatch sub-count is outside its limit.");
    }

    private static void ValidateHighMultiply(JsonElement r, int cases)
    {
        if (cases != 359_488) throw new InvalidDataException("Unsupported high-multiply dispatch case count.");
        JsonElement toolchain = r.GetProperty("toolchain");
        Exact(toolchain, "circt", "trust", "goldenEquivalence", "oracle", "iverilog");
        if (Text(toolchain, "circt", 128) != "firtool-1.160.0" ||
            Text(toolchain, "trust", 64) != "candidateOnly" ||
            toolchain.GetProperty("goldenEquivalence").ValueKind != JsonValueKind.False ||
            Text(toolchain, "oracle", 128) != "Roslyn source-AST projection" ||
            Text(toolchain, "iverilog", 128) != "Icarus Verilog 12.0")
            throw new InvalidDataException("Unsupported high-multiply dispatch toolchain declaration.");
        JsonElement slice = r.GetProperty("slice");
        if (slice.ValueKind != JsonValueKind.Array || slice.GetArrayLength() != 3 ||
            slice[0].ValueKind != JsonValueKind.String || slice[0].GetString() != "MULH" ||
            slice[1].ValueKind != JsonValueKind.String || slice[1].GetString() != "MULHU" ||
            slice[2].ValueKind != JsonValueKind.String || slice[2].GetString() != "MULHSU")
            throw new InvalidDataException("Unsupported high-multiply dispatch slice.");
        if (Text(r, "notes", 512) != "Source-bound active ScalarAluOps.Compute; no frontend legality, Golden equivalence, or Verified claim.")
            throw new InvalidDataException("Unsupported high-multiply dispatch notes profile.");
    }

    private static void RequireLink(IReadOnlyList<StudioArtifactInspection> artifacts, string id, StudioArtifactKind kind, string hash)
    {
        StudioArtifactInspection link = artifacts.SingleOrDefault(a => a.Artifact.Id == id)
            ?? throw new InvalidDataException("Immediate-dispatch linked artifact is missing.");
        if (link.Artifact.Kind != kind || !SameHash(link.ActualSha256, hash) ||
            link.Artifact.Sha256 is not { } declaredPin || !SameHash(declaredPin, link.ActualSha256))
            throw new InvalidDataException("Immediate-dispatch linked artifact does not match its declared digest.");
    }
    private static void Exact(JsonElement e, params string[] keys)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected receipt object.");
        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (JsonProperty p in e.EnumerateObject()) if (!found.Add(p.Name) || !keys.Contains(p.Name, StringComparer.Ordinal)) throw new InvalidDataException("Unknown or duplicate receipt property.");
        if (found.Count != keys.Length || keys.Any(k => !found.Contains(k))) throw new InvalidDataException("Receipt property set is incomplete.");
    }
    private static string Text(JsonElement e, string key, int max) { JsonElement value = e.GetProperty(key); string? s = value.ValueKind == JsonValueKind.String ? value.GetString() : null; if (string.IsNullOrEmpty(s) || s.Length > max) throw new InvalidDataException("Invalid receipt text."); return s; }
    private static string Hash(JsonElement e, string key) { string s = Text(e, key, 64); if (s.Length != 64 || s.Any(c => !Uri.IsHexDigit(c))) throw new InvalidDataException("Invalid receipt hash."); return s; }
    private static string HashBytes(ReadOnlySpan<byte> b) => Convert.ToHexString(SHA256.HashData(b));
    private static bool SameHash(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
