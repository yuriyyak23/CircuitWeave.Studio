using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>
/// Compact observations of the producer-reported VectorPod CSR / CSR_CLEAR
/// receipts. Every status remains unqualified producer text; this type is not
/// a formal verification result or an authenticated source statement.
/// </summary>
public sealed record StudioVectorPodCsrReceiptSummary(
    string ProjectId,
    string ReceiptProfile,
    string CandidateReceiptSha256,
    string SimulationReceiptSha256,
    string VerificationReceiptSha256,
    string ProducerReportedCandidateStatus,
    string ProducerReportedSimulationTrust,
    string ProducerReportedVerificationCandidateStatus,
    string ProducerReportedIcarusStatus,
    int ProducerReportedCsrVectorCount,
    int ProducerReportedCounterTransitionVectorCount,
    int ProducerReportedDecodeRetireCallEventVectorCount,
    int ProducerReportedIcarusVectorCount,
    int SourceHashFieldCount,
    int ProjectionModuleCount,
    bool ProducerReportsGoldenEquivalence,
    bool ProducerReportsStatefulImplementation,
    bool ProducerReportsPhysicalTimingModeled,
    string Qualification);

/// <summary>
/// Bounded exact-contract parser for the three receipts published by the
/// producer's <c>hybridcpu-vector-pod-csr</c> candidate. It reads only supplied
/// bytes and already captured artifact inspections. It never reads files,
/// starts tools, authenticates source declarations, or promotes reported PASS.
/// </summary>
public sealed class VectorPodCsrReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-vector-pod-csr";
    public const string CandidateReceiptArtifactId = "vector-pod-csr-candidate-receipt-json";
    public const string SimulationReceiptArtifactId = "vector-pod-csr-simulation-receipt-json";
    public const string VerificationReceiptArtifactId = "vector-pod-csr-verification-receipt-v2-json";
    private const int MaximumReceiptBytes = 16 * 1024;
    private const int MaximumDepth = 12;

    private const string CandidateSchema = "circuitweave.vector-pod-csr-candidate-run/v1";
    private const string SimulationSchema = "circuitweave.csr-clear-retire-event-independent-simulation/v1";
    private const string VerificationSchema = "circuitweave.csr-clear-retire-event-verification/v1";

    private static readonly string[] CandidateRootKeys =
    [
        "schema", "status", "activeBaseCommit", "goldenCommit", "sourceSha256", "goldenMethodBodyCheck",
        "csrClearPathSourceContractCheck", "retireEventInputMeaning", "modules", "designTopPointer",
        "designTopMeaning", "addressValidity", "staleSourceRejected", "hwirSha256", "mlirSha256",
        "vectorCount", "counterVectorCount", "csrClearRetirePathVectorCount", "expectedCounterVectorFileSha256",
        "expectedCsrClearRetirePathVectorFileSha256", "expectedVectorFileSha256", "statefulImplementation",
        "physicalClockResetStallHandshake", "goldenEquivalence", "note"
    ];
    private static readonly string[] CandidateLegacyRootKeys = CandidateRootKeys
        .Where(key => key is not ("csrClearPathSourceContractCheck" or "retireEventInputMeaning")).ToArray();

    private static readonly string[] CandidateSourceKeys =
    [
        "vectorConfig", "microOpControl", "architecturalState", "csrAddresses", "goldenVectorConfig",
        "goldenMicroOpControl", "goldenArchitecturalState", "activeRetire", "goldenRetire",
        "activeCsrClearDecode", "goldenCsrClearDecode", "activeGeneratedOpcode", "goldenGeneratedOpcode",
        "activeInstructionClassifier", "goldenInstructionClassifier", "goldenPipelineControl",
        "goldenPipelineRetire", "goldenPipelineState"
    ];

    private static readonly string[] SimulationRootKeys =
    ["schema", "trust", "simulator", "lowerer", "csrVectors", "counterTransitionVectors",
     "decodeRetireCallEventVectors", "results", "sha256", "limitations"];

    private static readonly string[] VerificationRootKeys =
    ["schema", "candidateStatus", "activeHead", "goldenCommit", "sourceSha256", "hwirSha256", "mlirSha256",
     "modules", "top", "topMeaning", "sourceContractChecks", "independentIcarus", "sourceInventory",
     "goldenEquivalence", "statefulImplementation", "clockResetStallReplayHandshake", "publicationUi", "conclusion"];

    private static readonly (string Name, string Id, StudioArtifactKind Kind)[] SimulationArtifacts =
    [
        ("csr-clear-retire-path-vectors.txt", "vector-pod-csr-csr-clear-retire-path-vectors-txt", StudioArtifactKind.CandidateRunProvenance),
        ("CsrClearRetirePathVectors.sv", "vector-pod-csr-CsrClearRetirePathVectors-sv", StudioArtifactKind.CandidateRunProvenance),
        ("counter-simulation.log", "vector-pod-csr-counter-simulation-log", StudioArtifactKind.CandidateRunProvenance),
        ("csr-clear-retire-path-simulation.log", "vector-pod-csr-csr-clear-retire-path-simulation-log", StudioArtifactKind.CandidateRunProvenance),
        ("vector-pod-csr.sv", "vector-pod-csr-vector-pod-csr-sv", StudioArtifactKind.SystemVerilog),
        ("VectorPodCsrVectors.sv", "vector-pod-csr-VectorPodCsrVectors-sv", StudioArtifactKind.CandidateRunProvenance),
        ("vector-exception-counter-vectors.txt", "vector-pod-csr-vector-exception-counter-vectors-txt", StudioArtifactKind.CandidateRunProvenance),
        ("vector-pod-csr.mlir", "vector-pod-csr-vector-pod-csr-mlir", StudioArtifactKind.Mlir),
        ("VectorRetireCounterClearVectors.sv", "vector-pod-csr-VectorRetireCounterClearVectors-sv", StudioArtifactKind.CandidateRunProvenance),
        ("vector-pod-csr.hwir.json", "vector-pod-csr-run-hwir", StudioArtifactKind.CandidateRunProvenance),
        ("vector-pod-csr-vectors.txt", "vector-pod-csr-vector-pod-csr-vectors-txt", StudioArtifactKind.CandidateRunProvenance),
        ("simulation.log", "vector-pod-csr-simulation-log", StudioArtifactKind.CandidateRunProvenance)
    ];

    private static readonly string[] ProjectionModuleIds =
    [
        "vector_pod_csr_read_projection", "vector_pod_csr_write_projection",
        "retired_csr_exception_counter_transition", "vector_exception_counter_clear_action",
        "csr_clear_instruction_decode", "csr_clear_microop_retire_effect",
        "processor_csr_clear_retire_event_projection"
    ];

    /// <summary>Receipt identities required by the consumer from the loaded manifest.</summary>
    public static IReadOnlyList<string> GetReceiptArtifactIds() => Array.AsReadOnly(
        new[] { CandidateReceiptArtifactId, SimulationReceiptArtifactId, VerificationReceiptArtifactId });

    public StudioVectorPodCsrReceiptSummary Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections,
        ReadOnlyMemory<byte> candidateReceipt,
        ReadOnlyMemory<byte> simulationReceipt,
        ReadOnlyMemory<byte> verificationReceipt,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        token.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported VectorPod CSR producer project.");
        ValidateInspectionProjection(project, inspections);

        JsonDocument candidate = ParsePinned(project, inspections, CandidateReceiptArtifactId,
            StudioArtifactKind.CandidateRunProvenance, candidateReceipt, token);
        using (candidate)
        {
            JsonDocument simulation = ParsePinned(project, inspections, SimulationReceiptArtifactId,
                StudioArtifactKind.CandidateRunProvenance, simulationReceipt, token);
            using (simulation)
            {
                JsonDocument verification = ParsePinned(project, inspections, VerificationReceiptArtifactId,
                    StudioArtifactKind.CandidateRunProvenance, verificationReceipt, token);
                using (verification)
                    return Validate(candidate.RootElement, simulation.RootElement, verification.RootElement,
                        inspections, candidateReceipt.Span, simulationReceipt.Span, verificationReceipt.Span, token);
            }
        }
    }

    private static StudioVectorPodCsrReceiptSummary Validate(JsonElement candidate, JsonElement simulation,
        JsonElement verification, IReadOnlyList<StudioArtifactInspection> inspections,
        ReadOnlySpan<byte> candidateBytes, ReadOnlySpan<byte> simulationBytes,
        ReadOnlySpan<byte> verificationBytes, CancellationToken token)
    {
        bool legacyCandidateProfile = HasExactKeys(candidate, CandidateLegacyRootKeys);
        ExactObject(candidate, legacyCandidateProfile ? CandidateLegacyRootKeys : CandidateRootKeys);
        ExactObject(simulation, SimulationRootKeys);
        ExactObject(verification, VerificationRootKeys);
        if (Text(candidate, "schema", 128) != CandidateSchema || Text(candidate, "status", 64) != "StructuralOnly" ||
            Text(simulation, "schema", 128) != SimulationSchema || Text(simulation, "trust", 64) != "StructuralOnly" ||
            Text(verification, "schema", 128) != VerificationSchema ||
            Text(verification, "candidateStatus", 64) != "StructuralOnly")
            throw new InvalidDataException("Unsupported VectorPod CSR receipt schema or producer-reported status.");
        if (Text(simulation, "simulator", 128) != "Icarus Verilog 12.0" ||
            Text(simulation, "lowerer", 256) != "CIRCT firtool-1.160.0 circt-opt --export-verilog")
            throw new InvalidDataException("Unsupported producer-reported VectorPod CSR tool declaration.");

        string activeCommit = Commit(candidate, "activeBaseCommit");
        string goldenCommit = Commit(candidate, "goldenCommit");
        if (Commit(verification, "activeHead") != activeCommit || Commit(verification, "goldenCommit") != goldenCommit)
            throw new InvalidDataException("VectorPod CSR receipt commit declarations disagree.");

        JsonElement candidateSources = Required(candidate, "sourceSha256");
        JsonElement verificationSources = Required(verification, "sourceSha256");
        ExactObject(candidateSources, CandidateSourceKeys);
        ExactObject(verificationSources, CandidateSourceKeys);
        foreach (string key in CandidateSourceKeys)
        {
            token.ThrowIfCancellationRequested();
            string a = Hash(candidateSources, key);
            string b = Hash(verificationSources, key);
            if (!SameHash(a, b)) throw new InvalidDataException("Producer-declared source hash maps disagree.");
        }

        IReadOnlyDictionary<string, string> candidateModules = ValidateModules(Required(candidate, "modules"), token);
        IReadOnlyDictionary<string, string> verificationModules = ValidateModules(Required(verification, "modules"), token);
        if (candidateModules.Count != verificationModules.Count ||
            candidateModules.Any(item => !verificationModules.TryGetValue(item.Key, out string? value) || value != item.Value))
            throw new InvalidDataException("Producer-declared projection module identities disagree.");
        if (!Text(candidate, "designTopPointer", 128).Equals("processor_csr_clear_retire_event_projection", StringComparison.Ordinal) ||
            Text(verification, "top", 128) != "processor_csr_clear_retire_event_projection")
            throw new InvalidDataException("Unsupported VectorPod CSR projection top.");

        RequireText(candidate, "goldenMethodBodyCheck", 1024);
        if (!legacyCandidateProfile)
        {
            RequireText(candidate, "csrClearPathSourceContractCheck", 2048);
            RequireText(candidate, "retireEventInputMeaning", 1024);
        }
        RequireText(candidate, "designTopMeaning", 1024);
        RequireText(candidate, "addressValidity", 512);
        RequireText(candidate, "note", 1024);
        RequireText(verification, "topMeaning", 1024);
        RequireText(verification, "conclusion", 2048);
        if (!Bool(candidate, "staleSourceRejected") || Bool(candidate, "statefulImplementation") ||
            Bool(candidate, "goldenEquivalence") || Text(candidate, "physicalClockResetStallHandshake", 64) != "unmodeled" ||
            Bool(verification, "goldenEquivalence") || Bool(verification, "statefulImplementation") ||
            Text(verification, "clockResetStallReplayHandshake", 64) != "unmodeled")
            throw new InvalidDataException("VectorPod CSR receipt scope exceeds its supported unqualified contract.");

        JsonElement sourceChecks = Required(verification, "sourceContractChecks");
        ExactObject(sourceChecks, "CsrClearMicroOpAndCreateRetireEffectTokenMatch",
            "canonicalCoreWriteReservationDiffersActiveGolden", "opcode",
            "MaterializeLaneAndStableCoreIdentityPathMatches", "RetireCoordinatorBeforeCsrSideEffectOrderCheckedActiveGolden",
            "activeGoldenOpcodeEqual", "capturePrevalidateBeforeApplyOrderCheckedActiveGolden",
            "instructionClassCsrTokenMatch", "publishedDecodeBranchTokenMatch", "clearFiveCounterStateMethodTokenEqual");
        foreach (JsonProperty property in sourceChecks.EnumerateObject())
            if (property.Name != "opcode" && property.Value.ValueKind != JsonValueKind.True)
                throw new InvalidDataException("Invalid producer-reported source contract check shape.");
        if (Integer(sourceChecks, "opcode", 1, 255) != 149)
            throw new InvalidDataException("Unsupported producer-reported CSR_CLEAR opcode.");

        int csrCount = PositiveCount(candidate, "vectorCount");
        int counterCount = PositiveCount(candidate, "counterVectorCount");
        int retireCount = PositiveCount(candidate, "csrClearRetirePathVectorCount");
        if (Integer(simulation, "csrVectors", 1, 10_000_000) != csrCount ||
            Integer(simulation, "counterTransitionVectors", 1, 10_000_000) != counterCount ||
            Integer(simulation, "decodeRetireCallEventVectors", 1, 10_000_000) != retireCount)
            throw new InvalidDataException("VectorPod CSR producer-reported vector counts disagree.");

        string mlirHash = Hash(candidate, "mlirSha256");
        RequireLinkedHash(inspections, "vector-pod-csr-vector-pod-csr-mlir", StudioArtifactKind.Mlir, mlirHash);
        if (!SameHash(mlirHash, Hash(verification, "mlirSha256")) ||
            !SameHash(Hash(candidate, "hwirSha256"), Hash(verification, "hwirSha256")))
            throw new InvalidDataException("VectorPod CSR receipt HWIR/MLIR digest declarations disagree.");
        RequireLinkedHash(inspections, "vector-pod-csr-vector-pod-csr-vectors-txt",
            StudioArtifactKind.CandidateRunProvenance, Hash(candidate, "expectedVectorFileSha256"));
        RequireLinkedHash(inspections, "vector-pod-csr-vector-exception-counter-vectors-txt",
            StudioArtifactKind.CandidateRunProvenance, Hash(candidate, "expectedCounterVectorFileSha256"));
        RequireLinkedHash(inspections, "vector-pod-csr-csr-clear-retire-path-vectors-txt",
            StudioArtifactKind.CandidateRunProvenance, Hash(candidate, "expectedCsrClearRetirePathVectorFileSha256"));

        JsonElement simulationHashes = Required(simulation, "sha256");
        ExactObject(simulationHashes, SimulationArtifacts.Select(item => item.Name).ToArray());
        JsonElement verificationIcarus = Required(verification, "independentIcarus");
        ExactObject(verificationIcarus, "artifactSha256", "results", "status", "vectors");
        JsonElement verificationHashes = Required(verificationIcarus, "artifactSha256");
        ExactObject(verificationHashes, SimulationArtifacts.Select(item => item.Name).ToArray());
        foreach ((string name, string artifactId, StudioArtifactKind kind) in SimulationArtifacts)
        {
            token.ThrowIfCancellationRequested();
            string fromSimulation = Hash(simulationHashes, name);
            string fromVerification = Hash(verificationHashes, name);
            if (!SameHash(fromSimulation, fromVerification))
                throw new InvalidDataException("VectorPod CSR simulation and verification artifact hashes disagree.");
            RequireLinkedHash(inspections, artifactId, kind, fromSimulation);
        }

        int totalVectors = checked(csrCount + counterCount + retireCount);
        if (Integer(verificationIcarus, "vectors", 1, 20_000_000) != totalVectors ||
            Text(verificationIcarus, "status", 32) != "PASS")
            throw new InvalidDataException("Unsupported producer-reported Icarus receipt result.");
        ValidateStringArray(Required(simulation, "results"), 3, 512);
        ValidateStringArray(Required(simulation, "limitations"), 4, 512);
        ValidateStringArray(Required(verificationIcarus, "results"), 3, 512);
        ValidateReportedLimitations(Required(simulation, "limitations"), token);
        ValidateReportedSimulationResults(Required(simulation, "results"), csrCount, counterCount, retireCount);
        ValidateReportedVerificationResults(Required(verificationIcarus, "results"));

        JsonElement sourceInventory = Required(verification, "sourceInventory");
        ExactObject(sourceInventory, "disposition", "selectedMembers", "types", "capturedFiles");
        if (Text(sourceInventory, "disposition", 64) != "incomplete-unqualified" ||
            Integer(sourceInventory, "selectedMembers", 0, 100_000) <= 0 ||
            Integer(sourceInventory, "types", 0, 100_000) <= 0 ||
            Integer(sourceInventory, "capturedFiles", 0, 100_000) <= 0)
            throw new InvalidDataException("Unsupported VectorPod CSR source inventory declaration.");
        JsonElement publicationUi = Required(verification, "publicationUi");
        ExactObject(publicationUi, "interactiveStudioVerified");
        if (Bool(publicationUi, "interactiveStudioVerified"))
            throw new InvalidDataException("Interactive Studio publication is not part of the verified receipt contract.");

        StudioArtifactInspection candidatePin = One(inspections, CandidateReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance);
        StudioArtifactInspection simulationPin = One(inspections, SimulationReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance);
        StudioArtifactInspection verificationPin = One(inspections, VerificationReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance);
        if (candidateBytes.Length > MaximumReceiptBytes || simulationBytes.Length > MaximumReceiptBytes || verificationBytes.Length > MaximumReceiptBytes)
            throw new InvalidDataException("VectorPod CSR receipt exceeds the 16 KiB limit.");
        token.ThrowIfCancellationRequested();
        return new StudioVectorPodCsrReceiptSummary(SupportedProjectId,
            legacyCandidateProfile ? "csr-clear-retire-v1" : "csr-clear-retire-v3",
            candidatePin.ActualSha256.ToLowerInvariant(), simulationPin.ActualSha256.ToLowerInvariant(),
            verificationPin.ActualSha256.ToLowerInvariant(), "StructuralOnly", "StructuralOnly", "StructuralOnly", "PASS",
            csrCount, counterCount, retireCount, totalVectors, CandidateSourceKeys.Length, ProjectionModuleIds.Length,
            ProducerReportsGoldenEquivalence: false, ProducerReportsStatefulImplementation: false,
            ProducerReportsPhysicalTimingModeled: false,
            Qualification: "UNQUALIFIED producer-reported finite combinational and software call-event simulation; not formal proof, hardware verification, physical timing, or active/Golden sequential equivalence.");
    }

    private static JsonDocument ParsePinned(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, string id, StudioArtifactKind kind,
        ReadOnlyMemory<byte> memory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (memory.Length is < 1 or > MaximumReceiptBytes)
            throw new InvalidDataException("VectorPod CSR receipt exceeds the 16 KiB limit.");
        StudioArtifactInspection pin = One(inspections, id, kind);
        if (!pin.HasDeclaredDigest || pin.ActualSize <= 0 || pin.ActualSize > MaximumReceiptBytes ||
            pin.Artifact.ByteLength != pin.ActualSize || memory.Length != pin.ActualSize ||
            !SameHash(pin.Artifact.Sha256, pin.ActualSha256) ||
            !SameHash(pin.Artifact.Sha256, Sha256(memory.Span)))
            throw new InvalidDataException("VectorPod CSR receipt bytes do not match their inspected manifest artifact.");
        try
        {
            JsonDocument document = JsonDocument.Parse(memory, new JsonDocumentOptions
            { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = MaximumDepth });
            CheckDuplicateProperties(document.RootElement, token);
            return document;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("VectorPod CSR receipt JSON is invalid or exceeds its depth limit.", ex);
        }
    }

    private static void ValidateInspectionProjection(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections)
    {
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)))
            throw new InvalidDataException("VectorPod CSR inspections are not a unique projection of the loaded manifest.");
    }

    private static void CheckDuplicateProperties(JsonElement value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate property in VectorPod CSR receipt JSON.");
                CheckDuplicateProperties(property.Value, token);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in value.EnumerateArray()) CheckDuplicateProperties(child, token);
    }

    private static IReadOnlyDictionary<string, string> ValidateModules(JsonElement modules, CancellationToken token)
    {
        if (modules.ValueKind != JsonValueKind.Array || modules.GetArrayLength() != ProjectionModuleIds.Length)
            throw new InvalidDataException("Unsupported VectorPod CSR module declaration list.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        Dictionary<string, string> identities = new(StringComparer.Ordinal);
        foreach (JsonElement module in modules.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            ExactObject(module, "id", "originPath", "originType", "originMember", "originSha256");
            string id = Text(module, "id", 128);
            if (!ProjectionModuleIds.Contains(id, StringComparer.Ordinal) || !seen.Add(id))
                throw new InvalidDataException("Unknown or duplicate VectorPod CSR projection module.");
            string path = Text(module, "originPath", 512);
            string type = Text(module, "originType", 256);
            string member = Text(module, "originMember", 256);
            string digest = Hash(module, "originSha256");
            identities.Add(id, string.Join("\0", path, type, member, digest));
        }
        if (seen.Count != ProjectionModuleIds.Length)
            throw new InvalidDataException("Incomplete VectorPod CSR projection module list.");
        return new ReadOnlyDictionary<string, string>(identities);
    }

    private static void ValidateReportedLimitations(JsonElement items, CancellationToken token)
    {
        string[] expected =
        [
            "finite combinational projections and call-event truth table",
            "retire_batch_apply_event means entry into successful ApplyCapturedRetireWindowBatch after prevalidation; it is not a clock or measured pipeline cycle",
            "no physical reset/stall/replay timing, arbitration handshake, memory, or waveform",
            "not active/Golden sequential equivalence"
        ];
        for (int i = 0; i < expected.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (items[i].GetString() != expected[i])
                throw new InvalidDataException("Unsupported VectorPod CSR simulation limitation declaration.");
        }
    }

    private static void ValidateReportedSimulationResults(JsonElement items, int csr, int counter, int retire)
    {
        string[] expected =
        [
            $"PASS: {csr} VectorPod CSR vectors\nVectorPodCsrVectors.sv:53: $finish called at 363584000 (1ps)",
            $"PASS: {counter} retire counter-clear vectors\nVectorRetireCounterClearVectors.sv:61: $finish called at 20036000 (1ps)",
            $"PASS: {retire} CSR_CLEAR decode-to-retire event vectors\nCsrClearRetirePathVectors.sv:56: $finish called at 262144000 (1ps)"
        ];
        for (int i = 0; i < expected.Length; i++)
            if (Text(items[i], "simulation result", 512) != expected[i])
                throw new InvalidDataException("Unsupported producer-reported simulation result declaration.");
    }

    private static void ValidateReportedVerificationResults(JsonElement items)
    {
        string[] expected =
        [
            "PASS: 363584 VectorPod CSR vectors\nVectorPodCsrVectors.sv:53: $finish called at 363584000 (1ps)",
            "PASS: 20036 retire counter-clear vectors\nVectorRetireCounterClearVectors.sv:61: $finish called at 20036000 (1ps)",
            "PASS: 262144 CSR_CLEAR decode-to-retire event vectors\nCsrClearRetirePathVectors.sv:56: $finish called at 262144000 (1ps)"
        ];
        for (int i = 0; i < expected.Length; i++)
            if (Text(items[i], "verification result", 512) != expected[i])
                throw new InvalidDataException("Unsupported producer-reported verification result declaration.");
    }

    private static void ValidateStringArray(JsonElement array, int expectedCount, int maxStringLength)
    {
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() != expectedCount)
            throw new InvalidDataException("Unsupported VectorPod CSR receipt list shape.");
        foreach (JsonElement value in array.EnumerateArray()) Text(value, "list item", maxStringLength);
    }

    private static void RequireText(JsonElement value, string name, int maximumLength) =>
        _ = Text(value, name, maximumLength);

    private static void RequireLinkedHash(IReadOnlyList<StudioArtifactInspection> inspections,
        string id, StudioArtifactKind kind, string digest)
    {
        StudioArtifactInspection artifact = One(inspections, id, kind);
        if (!artifact.HasDeclaredDigest || artifact.ActualSize <= 0 ||
            artifact.Artifact.ByteLength != artifact.ActualSize ||
            !SameHash(artifact.Artifact.Sha256, artifact.ActualSha256) ||
            !SameHash(digest, artifact.ActualSha256))
            throw new InvalidDataException("VectorPod CSR receipt hash does not match inspected artifact " + id + ".");
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> inspections,
        string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] found = inspections.Where(item => item.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind)
            throw new InvalidDataException("VectorPod CSR receipt is missing a unique inspected artifact of the expected kind: " + id);
        return found[0];
    }

    private static void ExactObject(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != names.Length ||
            names.Any(name => !value.TryGetProperty(name, out _)))
            throw new InvalidDataException("VectorPod CSR receipt has missing or unsupported properties.");
    }

    private static bool HasExactKeys(JsonElement value, IReadOnlyCollection<string> names) =>
        value.ValueKind == JsonValueKind.Object && value.EnumerateObject().Count() == names.Count &&
        names.All(name => value.TryGetProperty(name, out _));

    private static JsonElement Required(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(name, out JsonElement property))
            throw new InvalidDataException("VectorPod CSR receipt is missing property: " + name);
        return property;
    }

    private static string Text(JsonElement value, string name, int maxLength)
    {
        JsonElement textValue = value.ValueKind == JsonValueKind.Object ? Required(value, name) : value;
        if (textValue.ValueKind != JsonValueKind.String || textValue.GetString() is not { Length: > 0 } text || text.Length > maxLength)
            throw new InvalidDataException("Invalid VectorPod CSR receipt text: " + name);
        return text;
    }

    private static string Commit(JsonElement value, string name)
    {
        string text = Text(value, name, 40);
        if (text.Length != 40 || text.Any(character => !Uri.IsHexDigit(character)))
            throw new InvalidDataException("Invalid VectorPod CSR receipt commit: " + name);
        return text;
    }

    private static string Hash(JsonElement value, string name)
    {
        string text = Text(Required(value, name), name, 64);
        if (text.Length != 64 || text.Any(character => !Uri.IsHexDigit(character)))
            throw new InvalidDataException("Invalid VectorPod CSR receipt SHA-256: " + name);
        return text;
    }

    private static bool Bool(JsonElement value, string name)
    {
        JsonElement item = Required(value, name);
        return item.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("Invalid VectorPod CSR receipt Boolean: " + name)
        };
    }

    private static int PositiveCount(JsonElement value, string name) => Integer(value, name, 1, 10_000_000);

    private static int Integer(JsonElement value, string name, int minimum, int maximum)
    {
        JsonElement item = Required(value, name);
        if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out int result) || result < minimum || result > maximum)
            throw new InvalidDataException("Invalid VectorPod CSR receipt integer: " + name);
        return result;
    }

    private static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static bool SameHash(string? left, string? right)
    {
        if (left is not { Length: 64 } || right is not { Length: 64 }) return false;
        try { return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left), Convert.FromHexString(right)); }
        catch (FormatException) { return false; }
    }
}
