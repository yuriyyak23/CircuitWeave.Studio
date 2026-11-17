using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Legacy VectorPod publication observation; all producer claims remain unqualified.</summary>
public sealed record StudioLegacyVectorPodCsrReceiptSummary(string CandidateSha256, string SimulationSha256,
    string VerificationSha256, int ProducerReportedVectorCount, string ProducerReportedSimulationStatus,
    int BoundOutputCount, string ReceiptProfile, string Qualification);

/// <summary>Independent exact parser for vector-pod-csr publication v1 receipts.</summary>
public sealed class LegacyVectorPodCsrReceiptReader
{
    public const string CandidateSchema = "circuitweave.vector-pod-csr-candidate-run/v1";
    public const string SimulationSchema = "circuitweave.vector-pod-csr-independent-simulation/v2";
    public const string VerificationSchema = "circuitweave.vector-pod-csr-verification-receipt/v2";
    public const string SimulationV3Schema = "circuitweave.vector-pod-csr-independent-simulation/v3";
    public const string VerificationV3Schema = "circuitweave.vector-pod-csr-verification-receipt/v3";
    private const int MaxBytes = 16 * 1024;
    private const int MaxDepth = 12;
    private static readonly string[] CandidateKeys = ["schema", "status", "activeBaseCommit", "goldenCommit", "sourceSha256", "goldenMethodBodyCheck", "modules", "designTopPointer", "designTopMeaning", "addressValidity", "staleSourceRejected", "hwirSha256", "mlirSha256", "vectorCount", "expectedVectorFileSha256", "statefulImplementation", "physicalClockResetStallHandshake", "goldenEquivalence", "note"];
    private static readonly string[] CandidateSourceKeys = ["vectorConfig", "microOpControl", "architecturalState", "csrAddresses", "goldenVectorConfig", "goldenMicroOpControl", "goldenArchitecturalState"];
    private static readonly string[] SimulationKeys = ["schema", "status", "simulatedVectors", "activeBaseCommit", "goldenCommit", "rtlSha256", "vectorSha256", "simulationLogSha256", "testbenchSha256", "circtOpt", "circtOptSha256", "iverilog", "iverilogSha256", "vvpSha256", "readWriteModuleOrigins", "statefulImplementation", "clockResetStallHandshake", "goldenEquivalence"];
    private static readonly string[] VerificationKeys = ["schema", "candidateStatus", "candidateReceiptSha256", "simulationReceiptSha256", "activeModelHead", "goldenCommit", "dirtyActiveInputs", "activeInputs", "pinnedGoldenInputs", "goldenCommitAvailableInLocalModelGit", "hardwareBridgeSources", "outputs", "digests", "checks", "goldenQualification", "unqualified", "reproducibleCandidateCommand", "reproducibleLowerAndSimulate"];
    private static readonly string[] SimulationV3Keys = ["schema", "status", "simulatedVectors", "activeBaseCommit", "goldenCommit", "candidateReceiptSha256", "canonicalHwirSha256", "serializedHwirSha256", "mlirSha256", "rtl", "vectors", "testbench", "simulationLog", "tools", "goldenEquivalence", "statefulTrace", "waveformProduced"];
    private static readonly string[] VerificationV3Keys = ["schema", "candidateStatus", "activeModelHead", "goldenCommit", "goldenCommitAvailableInLocalModelGit", "activeInputs", "pinnedGoldenInputs", "hardwareBridgeSources", "outputs", "digests", "checks", "qualification", "unqualified", "reproducibleCommands"];
    private static readonly (string Name, string Id, StudioArtifactKind Kind)[] Outputs =
    [
        ("vector-pod-csr.hwir.json", "vector-pod-csr-run-hwir", StudioArtifactKind.CandidateRunProvenance),
        ("vector-pod-csr.mlir", "vector-pod-csr-vector-pod-csr-mlir", StudioArtifactKind.Mlir),
        ("vector-pod-csr.sv", "vector-pod-csr-vector-pod-csr-sv", StudioArtifactKind.SystemVerilog),
        ("vector-pod-csr-vectors.txt", "vector-pod-csr-vector-pod-csr-vectors-txt", StudioArtifactKind.CandidateRunProvenance),
        ("simulation.log", "vector-pod-csr-simulation-log", StudioArtifactKind.CandidateRunProvenance),
        ("VectorPodCsrVectors.sv", "vector-pod-csr-VectorPodCsrVectors-sv", StudioArtifactKind.CandidateRunProvenance)
    ];
    private static readonly (string Field, string Id, StudioArtifactKind Kind)[] SimulationOutputs =
    [
        ("rtlSha256", "vector-pod-csr-vector-pod-csr-sv", StudioArtifactKind.SystemVerilog),
        ("vectorSha256", "vector-pod-csr-vector-pod-csr-vectors-txt", StudioArtifactKind.CandidateRunProvenance),
        ("simulationLogSha256", "vector-pod-csr-simulation-log", StudioArtifactKind.CandidateRunProvenance),
        ("testbenchSha256", "vector-pod-csr-VectorPodCsrVectors-sv", StudioArtifactKind.CandidateRunProvenance)
    ];

    public static bool HasExactSchemaTuple(ReadOnlyMemory<byte> candidateBytes, ReadOnlyMemory<byte> simulationBytes,
        ReadOnlyMemory<byte> verificationBytes)
    {
        try
        {
            using JsonDocument c = Parse(candidateBytes);
            using JsonDocument s = Parse(simulationBytes);
            using JsonDocument v = Parse(verificationBytes);
            if (c.RootElement.ValueKind != JsonValueKind.Object || s.RootElement.ValueKind != JsonValueKind.Object || v.RootElement.ValueKind != JsonValueKind.Object ||
                !c.RootElement.TryGetProperty("schema", out JsonElement cs) || !s.RootElement.TryGetProperty("schema", out JsonElement ss) || !v.RootElement.TryGetProperty("schema", out JsonElement vs) ||
                cs.ValueKind != JsonValueKind.String || ss.ValueKind != JsonValueKind.String || vs.ValueKind != JsonValueKind.String || cs.GetString() != CandidateSchema)
                return false;
            return (ss.GetString() == SimulationSchema && vs.GetString() == VerificationSchema) ||
                (ss.GetString() == SimulationV3Schema && vs.GetString() == VerificationV3Schema);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException) { return false; }
    }

    public StudioLegacyVectorPodCsrReceiptSummary Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> artifacts, ReadOnlyMemory<byte> candidateBytes,
        ReadOnlyMemory<byte> simulationBytes, ReadOnlyMemory<byte> verificationBytes,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(project); ArgumentNullException.ThrowIfNull(artifacts);
        token.ThrowIfCancellationRequested();
        if (project.ProjectId != VectorPodCsrReceiptReader.SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project || project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported legacy VectorPod CSR project.");
        ValidateReceiptPin(project, artifacts, VectorPodCsrReceiptReader.CandidateReceiptArtifactId, candidateBytes);
        ValidateReceiptPin(project, artifacts, VectorPodCsrReceiptReader.SimulationReceiptArtifactId, simulationBytes);
        ValidateReceiptPin(project, artifacts, VectorPodCsrReceiptReader.VerificationReceiptArtifactId, verificationBytes);
        using JsonDocument c = Parse(candidateBytes); using JsonDocument s = Parse(simulationBytes); using JsonDocument v = Parse(verificationBytes);
        JsonElement candidate = c.RootElement, simulation = s.RootElement, verification = v.RootElement;
        if (Text(simulation, "schema", 100) == SimulationV3Schema && Text(verification, "schema", 100) == VerificationV3Schema)
            return ReadPublicationV2(project, artifacts, candidate, simulation, verification, candidateBytes, simulationBytes, verificationBytes, token);
        Exact(candidate, CandidateKeys); Exact(simulation, SimulationKeys); Exact(verification, VerificationKeys);
        if (Text(candidate, "schema", 100) != CandidateSchema || Text(simulation, "schema", 100) != SimulationSchema || Text(verification, "schema", 100) != VerificationSchema)
            throw new InvalidDataException("Legacy VectorPod CSR schema tuple mismatch.");
        if (Text(candidate, "status", 32) != "StructuralOnly" || Text(verification, "candidateStatus", 32) != "StructuralOnly" ||
            Text(simulation, "status", 16) != "PASS" || Bool(candidate, "goldenEquivalence") || Bool(simulation, "goldenEquivalence") ||
            Bool(candidate, "statefulImplementation") || Bool(simulation, "statefulImplementation") ||
            Text(candidate, "physicalClockResetStallHandshake", 32) != "unmodeled" || Text(simulation, "clockResetStallHandshake", 32) != "unmodeled")
            throw new InvalidDataException("Legacy VectorPod CSR claims exceed the supported unqualified scope.");

        string active = Commit(candidate, "activeBaseCommit"), golden = Commit(candidate, "goldenCommit");
        if (Commit(simulation, "activeBaseCommit") != active || Commit(verification, "activeModelHead") != active ||
            Commit(simulation, "goldenCommit") != golden || Commit(verification, "goldenCommit") != golden)
            throw new InvalidDataException("Legacy VectorPod CSR receipt commit declarations disagree.");
        int vectors = PositiveCount(candidate, "vectorCount", 10_000_000);
        if (PositiveCount(simulation, "simulatedVectors", 10_000_000) != vectors) throw new InvalidDataException("Legacy VectorPod CSR receipt vector counts disagree.");
        if (!SameHash(Hash(verification, "candidateReceiptSha256"), Digest(candidateBytes.Span)) ||
            !SameHash(Hash(verification, "simulationReceiptSha256"), Digest(simulationBytes.Span)))
            throw new InvalidDataException("Legacy VectorPod CSR verification receipt does not bind receipt bytes.");

        Exact(Required(candidate, "sourceSha256"), CandidateSourceKeys);
        foreach (string key in CandidateSourceKeys) _ = Hash(Required(candidate, "sourceSha256"), key);
        if (!Bool(candidate, "staleSourceRejected")) throw new InvalidDataException("Legacy candidate does not declare stale-source refusal.");
        _ = Bool(verification, "goldenCommitAvailableInLocalModelGit");
        _ = Text(candidate, "goldenMethodBodyCheck", 2048); _ = Text(candidate, "designTopPointer", 128);
        _ = Text(candidate, "designTopMeaning", 1024); _ = Text(candidate, "addressValidity", 1024); _ = Text(candidate, "note", 1024);
        if (Text(candidate, "designTopPointer", 128) != "vector_pod_csr_read_projection")
            throw new InvalidDataException("Unsupported legacy VectorPod CSR top pointer.");
        RequireLink(artifacts, "vector-pod-csr-vector-pod-csr-mlir", StudioArtifactKind.Mlir, Hash(candidate, "mlirSha256"));
        RequireLink(artifacts, "vector-pod-csr-vector-pod-csr-vectors-txt", StudioArtifactKind.CandidateRunProvenance,
            Hash(candidate, "expectedVectorFileSha256"));
        _ = Text(simulation, "circtOpt", 128); _ = Hash(simulation, "circtOptSha256"); _ = Text(simulation, "iverilog", 128);
        _ = Hash(simulation, "iverilogSha256"); _ = Hash(simulation, "vvpSha256");
        ValidateModuleOrigins(Required(candidate, "modules"), Required(simulation, "readWriteModuleOrigins"), token);
        foreach ((string Field, string Id, StudioArtifactKind Kind) link in SimulationOutputs) RequireLink(artifacts, link.Id, link.Kind, Hash(simulation, link.Field));
        ValidateVerificationOutputs(artifacts, Required(verification, "outputs"));
        ValidateDigests(artifacts, Required(verification, "digests"));
        return new(Digest(candidateBytes.Span), Digest(simulationBytes.Span), Digest(verificationBytes.Span), vectors,
            "PASS (producer-reported)", Outputs.Length, "publication-v1",
            "UNQUALIFIED; source/tool declarations are unauthenticated; no Golden equivalence or formal proof");
    }

    private static StudioLegacyVectorPodCsrReceiptSummary ReadPublicationV2(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> artifacts, JsonElement candidate, JsonElement simulation,
        JsonElement verification, ReadOnlyMemory<byte> candidateBytes, ReadOnlyMemory<byte> simulationBytes,
        ReadOnlyMemory<byte> verificationBytes, CancellationToken token)
    {
        Exact(candidate, CandidateKeys); Exact(simulation, SimulationV3Keys); Exact(verification, VerificationV3Keys);
        if (Text(candidate, "schema", 100) != CandidateSchema || Text(simulation, "schema", 100) != SimulationV3Schema ||
            Text(verification, "schema", 100) != VerificationV3Schema || Text(candidate, "status", 32) != "StructuralOnly" ||
            Text(simulation, "status", 16) != "PASS" || Text(verification, "candidateStatus", 32) != "StructuralOnly" ||
            Bool(candidate, "goldenEquivalence") || Bool(candidate, "statefulImplementation") || Bool(simulation, "goldenEquivalence") ||
            Bool(simulation, "statefulTrace") || Bool(simulation, "waveformProduced") || Text(candidate, "physicalClockResetStallHandshake", 32) != "unmodeled" ||
            !Bool(candidate, "staleSourceRejected") || Text(candidate, "designTopPointer", 128) != "vector_pod_csr_read_projection")
            throw new InvalidDataException("VectorPod publication v2 claims exceed its supported unqualified scope.");
        string active = Commit(candidate, "activeBaseCommit"), golden = Commit(candidate, "goldenCommit");
        if (Commit(simulation, "activeBaseCommit") != active || Commit(verification, "activeModelHead") != active ||
            Commit(simulation, "goldenCommit") != golden || Commit(verification, "goldenCommit") != golden)
            throw new InvalidDataException("VectorPod publication v2 commit declarations disagree.");
        int vectors = PositiveCount(candidate, "vectorCount", 10_000_000);
        if (PositiveCount(simulation, "simulatedVectors", 10_000_000) != vectors ||
            !SameHash(Hash(simulation, "candidateReceiptSha256"), Digest(candidateBytes.Span)))
            throw new InvalidDataException("VectorPod publication v2 count or candidate receipt binding mismatch.");
        if (!SameHash(Hash(candidate, "mlirSha256"), Hash(simulation, "mlirSha256")) ||
            !SameHash(Hash(candidate, "hwirSha256"), Hash(simulation, "canonicalHwirSha256")))
            throw new InvalidDataException("VectorPod publication v2 receipt declarations disagree.");
        Exact(Required(candidate, "sourceSha256"), CandidateSourceKeys);
        foreach (string key in CandidateSourceKeys) _ = Hash(Required(candidate, "sourceSha256"), key);
        _ = Text(candidate, "goldenMethodBodyCheck", 2048); _ = Text(candidate, "designTopMeaning", 1024);
        _ = Text(candidate, "addressValidity", 1024); _ = Text(candidate, "note", 1024);
        _ = Bool(verification, "goldenCommitAvailableInLocalModelGit");
        Exact(Required(simulation, "tools"), "circtOpt", "circtOptSha256", "iverilog", "iverilogSha256", "vvpSha256");
        _ = Text(Required(simulation, "tools"), "circtOpt", 128); _ = Hash(Required(simulation, "tools"), "circtOptSha256");
        _ = Text(Required(simulation, "tools"), "iverilog", 128); _ = Hash(Required(simulation, "tools"), "iverilogSha256"); _ = Hash(Required(simulation, "tools"), "vvpSha256");
        ValidateCandidateModules(Required(candidate, "modules"), token);
        RequireLink(artifacts, "vector-pod-csr-vector-pod-csr-mlir", StudioArtifactKind.Mlir, Hash(simulation, "mlirSha256"));
        RequireLink(artifacts, "vector-pod-csr-vector-pod-csr-mlir", StudioArtifactKind.Mlir, Hash(candidate, "mlirSha256"));
        ValidateNestedOutput(artifacts, simulation, "rtl", "vector-pod-csr-vector-pod-csr-sv", StudioArtifactKind.SystemVerilog);
        ValidateNestedOutput(artifacts, simulation, "vectors", "vector-pod-csr-vector-pod-csr-vectors-txt", StudioArtifactKind.CandidateRunProvenance);
        ValidateNestedOutput(artifacts, simulation, "testbench", "vector-pod-csr-VectorPodCsrVectors-sv", StudioArtifactKind.CandidateRunProvenance);
        ValidateNestedOutput(artifacts, simulation, "simulationLog", "vector-pod-csr-simulation-log", StudioArtifactKind.CandidateRunProvenance);
        RequireLink(artifacts, "vector-pod-csr-vector-pod-csr-vectors-txt", StudioArtifactKind.CandidateRunProvenance, Hash(candidate, "expectedVectorFileSha256"));
        ValidatePublicationV2Outputs(artifacts, Required(verification, "outputs"), candidateBytes, simulationBytes);
        ValidatePublicationV2Digests(artifacts, Required(verification, "digests"), Hash(candidate, "hwirSha256"));
        return new(Digest(candidateBytes.Span), Digest(simulationBytes.Span), Digest(verificationBytes.Span), vectors,
            "PASS (producer-reported)", 10, "publication-v2",
            "UNQUALIFIED; source/tool declarations are unauthenticated; no Golden equivalence or formal proof");
    }

    private static void ValidateVerificationOutputs(IReadOnlyList<StudioArtifactInspection> artifacts, JsonElement outputs)
    {
        Exact(outputs, Outputs.Select(x => x.Name).ToArray());
        foreach ((string Name, string Id, StudioArtifactKind Kind) item in Outputs)
        {
            JsonElement entry = Required(outputs, item.Name); Exact(entry, "sha256", "bytes");
            StudioArtifactInspection pin = One(artifacts, item.Id, item.Kind);
            if (!SameHash(Hash(entry, "sha256"), pin.ActualSha256) || Count(entry, "bytes", int.MaxValue) != pin.ActualSize)
                throw new InvalidDataException("Legacy VectorPod CSR verification output mismatch: " + item.Name);
        }
    }

    private static void ValidateNestedOutput(IReadOnlyList<StudioArtifactInspection> artifacts, JsonElement root,
        string field, string id, StudioArtifactKind kind)
    {
        JsonElement entry = Required(root, field); Exact(entry, "sha256", "bytes");
        StudioArtifactInspection pin = One(artifacts, id, kind);
        if (!SameHash(Hash(entry, "sha256"), pin.ActualSha256) || Count(entry, "bytes", int.MaxValue) != pin.ActualSize)
            throw new InvalidDataException("VectorPod publication v2 nested output mismatch: " + field);
    }

    private static void ValidatePublicationV2Outputs(IReadOnlyList<StudioArtifactInspection> artifacts,
        JsonElement outputs, ReadOnlyMemory<byte> candidateBytes, ReadOnlyMemory<byte> simulationBytes)
    {
        (string Name, string Id, StudioArtifactKind Kind)[] all =
        [
            .. Outputs,
            ("candidate-receipt.json", VectorPodCsrReceiptReader.CandidateReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance),
            ("simulation-receipt.json", VectorPodCsrReceiptReader.SimulationReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance),
            ("vector-pod-csr-source-inventory.json", "source-inventory", StudioArtifactKind.SourceInventory),
            ("vector-pod-csr-captured-sources.json", "captured-sources", StudioArtifactKind.CapturedSources)
        ];
        Exact(outputs, all.Select(x => x.Name).ToArray());
        foreach ((string Name, string Id, StudioArtifactKind Kind) item in all)
        {
            JsonElement entry = Required(outputs, item.Name); Exact(entry, "sha256", "bytes");
            StudioArtifactInspection pin = One(artifacts, item.Id, item.Kind);
            if (!SameHash(Hash(entry, "sha256"), pin.ActualSha256) || Count(entry, "bytes", int.MaxValue) != pin.ActualSize)
                throw new InvalidDataException("VectorPod publication v2 verification output mismatch: " + item.Name);
        }
        if (!SameHash(Hash(Required(outputs, "candidate-receipt.json"), "sha256"), Digest(candidateBytes.Span)) ||
            !SameHash(Hash(Required(outputs, "simulation-receipt.json"), "sha256"), Digest(simulationBytes.Span)))
            throw new InvalidDataException("VectorPod publication v2 verification outputs do not bind receipt bytes.");
    }

    private static void ValidatePublicationV2Digests(IReadOnlyList<StudioArtifactInspection> artifacts,
        JsonElement digests, string candidateHwirDeclaration)
    {
        Exact(digests, "canonicalHwir", "serializedHwirJson", "mlir", "rtl", "vectors");
        if (!SameHash(Hash(digests, "canonicalHwir"), candidateHwirDeclaration))
            throw new InvalidDataException("VectorPod publication v2 canonical HWIR declarations disagree.");
        foreach ((string name, string id, StudioArtifactKind kind) in new[] { ("serializedHwirJson", "vector-pod-csr-run-hwir", StudioArtifactKind.CandidateRunProvenance), ("mlir", "vector-pod-csr-vector-pod-csr-mlir", StudioArtifactKind.Mlir), ("rtl", "vector-pod-csr-vector-pod-csr-sv", StudioArtifactKind.SystemVerilog), ("vectors", "vector-pod-csr-vector-pod-csr-vectors-txt", StudioArtifactKind.CandidateRunProvenance) })
            RequireLink(artifacts, id, kind, Hash(digests, name));
    }

    private static void ValidateCandidateModules(JsonElement modules, CancellationToken token)
    {
        if (modules.ValueKind != JsonValueKind.Array || modules.GetArrayLength() != 2)
            throw new InvalidDataException("VectorPod publication v2 candidate modules have an unsupported shape.");
        HashSet<string> supported = new(StringComparer.Ordinal) { "vector_pod_csr_read_projection", "vector_pod_csr_write_projection" };
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonElement module in modules.EnumerateArray())
        {
            token.ThrowIfCancellationRequested(); Exact(module, "id", "originPath", "originMember", "originSha256");
            string id = Text(module, "id", 128);
            if (!supported.Contains(id) || !seen.Add(id)) throw new InvalidDataException("Unknown or duplicate VectorPod v2 candidate module.");
            _ = Text(module, "originPath", 512); _ = Text(module, "originMember", 256); _ = Hash(module, "originSha256");
        }
    }

    private static void ValidateReceiptPin(StudioProjectManifest project, IReadOnlyList<StudioArtifactInspection> artifacts,
        string id, ReadOnlyMemory<byte> bytes)
    {
        if (project.Artifacts.Count != artifacts.Count || artifacts.Select(x => x.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != artifacts.Count ||
            artifacts.Any(x => !project.Artifacts.Contains(x.Artifact)))
            throw new InvalidDataException("Legacy VectorPod CSR inspections are not a unique manifest projection.");
        StudioArtifactInspection pin = One(artifacts, id, StudioArtifactKind.CandidateRunProvenance);
        if (bytes.Length == 0 || pin.ActualSize != bytes.Length || pin.Artifact.ByteLength != bytes.Length ||
            !SameHash(pin.Artifact.Sha256, pin.ActualSha256) || !SameHash(Digest(bytes.Span), pin.ActualSha256))
            throw new InvalidDataException("Legacy VectorPod CSR receipt bytes do not match the manifest pin: " + id);
    }

    private static void ValidateDigests(IReadOnlyList<StudioArtifactInspection> artifacts, JsonElement digests)
    {
        Exact(digests, "canonicalHwir", "serializedHwirJson", "mlir", "rtl", "vectors");
        _ = Hash(digests, "canonicalHwir");
        foreach ((string name, string id, StudioArtifactKind kind) in new[] { ("serializedHwirJson", "vector-pod-csr-run-hwir", StudioArtifactKind.CandidateRunProvenance), ("mlir", "vector-pod-csr-vector-pod-csr-mlir", StudioArtifactKind.Mlir), ("rtl", "vector-pod-csr-vector-pod-csr-sv", StudioArtifactKind.SystemVerilog), ("vectors", "vector-pod-csr-vector-pod-csr-vectors-txt", StudioArtifactKind.CandidateRunProvenance) })
            RequireLink(artifacts, id, kind, Hash(digests, name));
    }

    private static void ValidateModuleOrigins(JsonElement candidateModules, JsonElement simulationModules, CancellationToken token)
    {
        if (candidateModules.ValueKind != JsonValueKind.Array || candidateModules.GetArrayLength() != 2 || simulationModules.ValueKind != JsonValueKind.Array || simulationModules.GetArrayLength() != 2)
            throw new InvalidDataException("Legacy VectorPod CSR module-origin lists have an unsupported shape.");
        HashSet<string> supported = new(StringComparer.Ordinal) { "vector_pod_csr_read_projection", "vector_pod_csr_write_projection" };
        Dictionary<string, string> candidate = new(StringComparer.Ordinal);
        foreach (JsonElement m in candidateModules.EnumerateArray()) { token.ThrowIfCancellationRequested(); Exact(m, "id", "originPath", "originMember", "originSha256"); string id = Text(m, "id", 128); if (!supported.Contains(id) || !candidate.TryAdd(id, string.Join("\0", Text(m, "originPath", 512), Text(m, "originMember", 256), Hash(m, "originSha256")))) throw new InvalidDataException("Unknown or duplicate candidate module origin."); }
        Dictionary<string, string> simulation = new(StringComparer.Ordinal);
        foreach (JsonElement m in simulationModules.EnumerateArray()) { token.ThrowIfCancellationRequested(); Exact(m, "module", "sourcePath", "member", "originIdentitySha256"); string id = Text(m, "module", 128); if (!supported.Contains(id) || !simulation.TryAdd(id, string.Join("\0", Text(m, "sourcePath", 512), Text(m, "member", 256), Hash(m, "originIdentitySha256")))) throw new InvalidDataException("Unknown or duplicate simulation module origin."); }
        if (candidate.Count != 2 || candidate.Any(x => !simulation.TryGetValue(x.Key, out string? value) || value != x.Value))
            throw new InvalidDataException("Legacy VectorPod CSR module origin declarations disagree.");
    }

    private static void RequireLink(IReadOnlyList<StudioArtifactInspection> artifacts, string id, StudioArtifactKind kind, string hash)
    {
        StudioArtifactInspection pin = One(artifacts, id, kind);
        if (pin.ActualSize <= 0 || pin.Artifact.ByteLength != pin.ActualSize || !SameHash(pin.Artifact.Sha256, pin.ActualSha256) || !SameHash(hash, pin.ActualSha256))
            throw new InvalidDataException("Legacy VectorPod CSR artifact link mismatch: " + id);
    }
    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> a, string id, StudioArtifactKind kind)
    { StudioArtifactInspection[] found = a.Where(x => x.Artifact.Id == id).ToArray(); if (found.Length != 1 || found[0].Artifact.Kind != kind) throw new InvalidDataException("Missing or ambiguous legacy artifact: " + id); return found[0]; }
    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes)
    { if (bytes.Length is 0 or > MaxBytes) throw new InvalidDataException("Legacy VectorPod CSR receipt exceeds size limit."); JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = MaxDepth, CommentHandling = JsonCommentHandling.Disallow }); try { Duplicates(doc.RootElement); return doc; } catch { doc.Dispose(); throw; } }
    private static void Duplicates(JsonElement e)
    { if (e.ValueKind == JsonValueKind.Object) { HashSet<string> s = new(StringComparer.Ordinal); foreach (JsonProperty p in e.EnumerateObject()) { if (!s.Add(p.Name)) throw new InvalidDataException("Duplicate legacy receipt property."); Duplicates(p.Value); } } else if (e.ValueKind == JsonValueKind.Array) foreach (JsonElement v in e.EnumerateArray()) Duplicates(v); }
    private static void Exact(JsonElement e, params string[] names)
    { if (e.ValueKind != JsonValueKind.Object || e.EnumerateObject().Count() != names.Length || names.Any(n => !e.TryGetProperty(n, out _))) throw new InvalidDataException("Legacy receipt has unknown, missing or invalid properties."); }
    private static JsonElement Required(JsonElement e, string name) { if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out JsonElement v)) throw new InvalidDataException("Missing legacy receipt field: " + name); return v; }
    private static string Text(JsonElement e, string name, int max) { JsonElement v = Required(e, name); if (v.ValueKind != JsonValueKind.String || v.GetString() is not { Length: > 0 } s || s.Length > max) throw new InvalidDataException("Invalid legacy receipt text: " + name); return s; }
    private static string Hash(JsonElement e, string name) { string v = Text(e, name, 64); if (v.Length != 64 || v.Any(c => !Uri.IsHexDigit(c))) throw new InvalidDataException("Invalid legacy SHA-256: " + name); return v; }
    private static string Commit(JsonElement e, string name) { string v = Text(e, name, 40); if (v.Length != 40 || v.Any(c => !Uri.IsHexDigit(c))) throw new InvalidDataException("Invalid legacy commit: " + name); return v; }
    private static int Count(JsonElement e, string name, int max) { JsonElement v = Required(e, name); if (!v.TryGetInt32(out int n) || n < 0 || n > max) throw new InvalidDataException("Invalid legacy receipt count: " + name); return n; }
    private static int PositiveCount(JsonElement e, string name, int max) { int n = Count(e, name, max); if (n == 0) throw new InvalidDataException("Invalid legacy receipt count: " + name); return n; }
    private static bool Bool(JsonElement e, string name) { JsonElement v = Required(e, name); return v.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidDataException("Invalid legacy receipt Boolean: " + name) }; }
    private static string Digest(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static bool SameHash(string? a, string? b) { if (a is not { Length: 64 } || b is not { Length: 64 }) return false; try { return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(a), Convert.FromHexString(b)); } catch (FormatException) { return false; } }
}
