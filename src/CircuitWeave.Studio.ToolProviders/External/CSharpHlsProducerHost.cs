using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.Integration;
using Microsoft.Win32.SafeHandles;
using System.Collections.ObjectModel;
using System.Diagnostics;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.ToolProviders.External;

public enum CSharpHlsHostFailure { UnsupportedCapability, Refused, NeedsContract, FreshRunRequired, ProcessFailed, Cancelled, PublicationFailed, SearchTimedOut, CaptureBindingRefused, ProjectCaptureRefused, GeneratorAdmissionRefused, PolicyRefused, GeneratorRouteRefused, DiagnosticOnly, CommitUnknown }
public enum CSharpHlsPublicationPointerState { Unavailable, Absent, Observed }
public sealed class CSharpHlsHostException(CSharpHlsHostFailure kind, string detail, Exception? cause = null)
    : IOException($"{kind} · {detail}", cause)
{
    public CSharpHlsHostFailure Kind { get; } = kind;
    [System.Text.Json.Serialization.JsonIgnore]
    public CSharpHlsVariantPin? ConfirmedVariantPin { get; internal init; }
    public StudioPolicyRefusal? PolicyRefusal { get; internal init; }
    public CSharpHlsAuthenticatedCommitEvidence? AuthenticatedCommit { get; internal init; }
    public string? ProposedManifestSha256 { get; internal init; }
    public Guid? PublicationAttemptId { get; internal init; }
    public string? PredecessorManifestSha256 { get; internal init; }
    public string? UnconfirmedApprovalNonce { get; internal init; }
    public string? ObservedManifestSha256 { get; internal init; }
    public string? CurrentManifestSha256 { get; internal init; }
    public CSharpHlsPublicationPointerState? CurrentPointerState { get; internal init; }
    public CSharpHlsStageCheckpoint? PartialScalarHwir { get; internal init; }
    public StudioRamWritebackStage? PartialRamWriteback { get; internal init; }
    public StudioRamWritebackScheduleRefusal? WritebackScheduleRefusal { get; internal init; }
    public StudioRamSearchPrefixV1? PartialRamSearch { get; internal init; }
    public IReadOnlyList<CSharpHlsPartialRamStage> RetainedStages { get; internal init; } = [];
}

public enum CSharpHlsStopStage { Bir, Architecture, Schedule, Hwir, Rtl }
public sealed class CSharpHlsBackendException(StudioCSharpHlsBackendFailure failure,
    IReadOnlyList<CSharpHlsPartialRamStage>? retainedStages = null, string? partialDiagnostic = null)
    : Exception($"BackendFailed · invocation {failure.Invocation}\nRequest {failure.RequestSha256}\n" +
        $"Snapshot {failure.SnapshotBinding} · {failure.SnapshotSha256}\n" +
        (failure.FailedSelection is { } selection ? $"Failed selection · {selection}\n" : "") +
        $"HWIR artifact · {(retainedStages is { Count: > 0 } ? "PartialHwir" : "EvidenceUnavailable")} · {failure.HwirSha256 ?? "unavailable"}\n" +
        (partialDiagnostic is not null ? $"Retained stages · {partialDiagnostic}\n" : "") +
        "Publication and verification · NotRun\n" +
        string.Join("\n", failure.DiagnosticSummary.Take(6)))
{
    public StudioCSharpHlsBackendFailure Failure { get; } = failure;
    public IReadOnlyList<CSharpHlsPartialRamStage> RetainedStages { get; } = retainedStages ?? [];
}
public sealed record ElasticIntent(string WrapperModule, int OutputStages, bool Persistent = false, string? ReplaySha256 = null);
public sealed record CSharpHlsScheduledInput(ReadOnlyMemory<byte> Bytes, string Sha256, bool EmitRtl)
{
    public ElasticIntent? Elastic { get; init; }
    public CSharpHlsStageCheckpoint? ElasticReplay { get; init; }
    public CSharpHlsStageCheckpoint? ElasticParent { get; init; }
    public bool ScalarV2 { get; init; }
    public bool ScalarMappingV3 { get; init; }
    public bool ScalarMappingV4 { get; init; }
    public bool FixedBindingV4 { get; init; }
    internal string ScalarStageFormat => ScalarMappingV4 ? "scalar-mapping-v4" :
        ScalarMappingV3 ? "scalar-mapping-v3" : "scalar-stage-v2";
    public int? TemporalEdges { get; init; }
    public int? TemporalTimeoutSeconds { get; init; }
    public CSharpHlsStopStage? StopAfter { get; init; }
    public bool CompareForwarding { get; init; }
    public CSharpHlsStageCheckpoint? ResumeCheckpoint { get; init; }
    public bool RetainSchedule { get; init; }
    public CSharpHlsStoredSchedule? ResumeSchedule { get; init; }
}
/// <summary>RAM semantic BIR checkpoint control, independent of scalar schedule input.</summary>
public sealed record CSharpHlsMemoryBirInput(bool StopAfterBir, CSharpHlsStageCheckpoint? ResumeCheckpoint = null)
{
    /// <summary>Capture a fresh BIR-only checkpoint with the v2 frontend input pin.</summary>
    public bool CaptureFrontendPinnedCheckpoint { get; init; }
    internal CSharpHlsRamWritebackInput? Writeback { get; init; }
    public bool PublishRanking { get; init; }
    public bool PublishCandidateReviewPin { get; init; }
    internal byte[]? RankedReport => SelectedPlan?.RankedReport ?? SavedPlan?.RankedReport;
    internal string? RankedReportSha256 => SelectedPlan?.RankedReportSha256 ?? SavedPlan?.RankedReportSha256;
    public string? RankedPriorities { get; init; }
    public CSharpHlsProducerHost.RamExplorationRun? RankedBaseline { get; init; }
    public string? SharedOpcode { get; init; }
    public bool RetainBir { get; init; }
    public CSharpHlsProducerHost.RamPlan? SelectedPlan { get; init; }
    internal CSharpHlsProducerHost.PhysicalRamSelection? SavedPlan { get; init; }
    internal CSharpHlsProducerHost.PhysicalRamSelection? PhysicalPlan => SelectedPlan?.Physical ?? SavedPlan;
    internal StudioRetainedRamPortMapping? CatalogPortMapping => PhysicalPlan?.RetainedPortMapping;
    internal CSharpHlsProducerHost.RetainedRamComparison? CatalogComparison =>
        SelectedPlan?.RetainedComparison ?? SavedPlan?.RetainedComparison;
    internal StudioRamStructuralIdentityRow? StructuralIdentity =>
        SelectedPlan?.StructuralIdentity ?? SavedPlan?.RetainedComparison?.StructuralIdentity;
    public StudioRamSearch? Search { get; init; }
    public StudioRamIntent? Intent { get; init; }
    public TimeSpan? SearchTimeBudget { get; init; }
    public StudioRamBudget? Budget { get; init; }
}
internal sealed record CSharpHlsRamWritebackInput(CSharpHlsStopStage Stop, string? CertificateSha256, bool BirBoundSchedule)
{
    internal bool PublishFoldedRtl { get; init; }
    internal string? FoldedReportSha256 { get; init; }
    internal string? HwirSha256 { get; init; }
    internal string? ApprovedMemoryMappingSha256 { get; init; }
    internal StudioRamAllocation? SharedAllocation { get; init; }
    internal StudioRamAllocation? DedicatedAllocation { get; init; }
    internal System.Collections.Immutable.ImmutableDictionary<string, string>? ParentLatchImages { get; init; }
    internal ReadOnlyMemory<byte> ParentHwir { get; init; }
    internal (int Header, int Latch)? SharedPhases { get; init; }
    internal System.Collections.Immutable.ImmutableArray<string> SharedRegisters { get; init; }
    internal System.Collections.Immutable.ImmutableHashSet<(int Bank, int Phase)>? SharedBankImages { get; init; }
    internal bool FullBirSchedule { get; init; }
    internal System.Collections.Immutable.ImmutableHashSet<(int Phase, int Order)>? BirOperations { get; init; }
    internal IReadOnlyList<StudioRamWritebackPhiTransfer>? HeaderFusionTransfers { get; init; }
    internal IReadOnlyList<StudioRamWritebackAccessPin>? MemoryMappingAccesses { get; init; }
    internal bool HeaderFusion => HeaderFusionTransfers is not null;
    internal bool SharedHeaderFusion => HeaderFusion && SharedAllocation is not null;
    internal string Format => SharedHeaderFusion ? (MemoryMappingAccesses is not null ? "ram-writeback-v9" : "ram-writeback-v8") : MemoryMappingAccesses is not null ? "ram-writeback-v7" : HeaderFusion ? "ram-writeback-v6" : DedicatedAllocation is not null ? "ram-writeback-v5" :
        FullBirSchedule ? "ram-writeback-v4" : SharedAllocation is not null ? "ram-writeback-v3" :
        BirBoundSchedule ? "ram-writeback-v2" : "ram-writeback-v1";
    internal string ReplayHwirVersion => SharedHeaderFusion ? (MemoryMappingAccesses is not null ? "v7" : "v6") : MemoryMappingAccesses is not null ? "v5" : HeaderFusion ? "v4" :
        DedicatedAllocation is not null ? "v3" : FullBirSchedule ? "v2" : "v1";
}
public sealed record CSharpHlsProducerRunPreviewRamIntent(bool StopAfterBir, bool RetainBir, string? SharedOpcode,
    StudioRamSearch? Search, StudioRamBudget? Budget)
{
    public StudioRamIntent? Intent { get; init; }
    public TimeSpan? SearchTimeBudget { get; init; }
}
public sealed record CSharpHlsStageCheckpoint(string Sha256, ReadOnlyMemory<byte> Bytes)
{
    /// <summary>Independently retained semantic snapshot digest for a memory BIR checkpoint.</summary>
    public string? ExpectedMemorySnapshotSha256 { get; init; }
    internal (string RequestSha256, string SnapshotSha256)? SavedRamOrigin { get; init; }
}
public sealed record CSharpHlsStoredSchedule(string StageKey, ReadOnlyMemory<byte> Bytes);
public sealed record CSharpHlsStageKey(string Stage, string Sha256, IReadOnlyList<string> Dependencies);
public sealed record CSharpHlsScheduleAssignment(string OperationId, int StartCycle, string? ResourceId, int? ResourceInstance);
public sealed record CSharpHlsScheduleEvidence(string ProblemSha256, IReadOnlyList<CSharpHlsScheduleAssignment> Assignments);
public sealed record CSharpHlsStageObservation(CSharpHlsStopStage Stage, Guid Invocation, string RequestSha256,
    string SnapshotSha256, string SemanticId, string BirId, string? ArchitectureId, string? HwirSha256,
    string? RtlSha256, string StdoutSha256, string ApprovalNonce)
{
    /// <summary>Producer and toolchain identities pinned and revalidated by the approved Host run.</summary>
    public string? ProducerImageSha256 { get; internal init; }
    public string? ProducerSourceSnapshotSha256 { get; internal init; }
    public string? ProducerRuntimeIdentitySha256 { get; internal init; }
    public string? SystemRuntimeIdentitySha256 { get; internal init; }
    public string? FirtoolRuntimeIdentitySha256 { get; internal init; }
    public IReadOnlyList<CSharpHlsStageKey> StageKeys { get; internal init; } = [];
    public string? ScheduleInputSha256 { get; internal init; }
    public ElasticObservation? Elastic { get; internal init; }
    public FixedBindingObservation? FixedBindings { get; internal init; }
    public FixedMappingObservation? FixedMapping { get; internal init; }
    public ReadOnlyMemory<byte> ProducerReport { get; internal init; }
    public string? ResumedCheckpointSha256 { get; internal init; }
    public string? ResumedScheduleKey { get; internal init; }
    public CSharpHlsStoredSchedule? StoredSchedule { get; internal init; }
    public CSharpHlsScheduleEvidence? ScheduleEvidence { get; internal init; }
    public StudioRamWritebackStage? RamWriteback { get; internal init; }
    public string? CheckpointSha256 { get; internal init; }
    public byte[]? CheckpointBytes { get; internal init; }
    public string? MemoryBirCheckpointSha256 { get; internal init; }
    public byte[]? MemoryBirCheckpointBytes { get; internal init; }
    internal (string RequestSha256, string SnapshotSha256)? MemoryBirReplayOrigin { get; init; }

    public CSharpHlsStageCheckpoint GetMemoryBirReplayCheckpoint()
    {
        if (MemoryBirReplayOrigin is not { } origin || MemoryBirCheckpointBytes is not { } bytes ||
            MemoryBirCheckpointSha256 is not { } digest)
            throw new InvalidOperationException("The selected observation has no admitted memory BIR checkpoint.");
        return new(digest, bytes) { SavedRamOrigin = origin };
    }
    public bool DedicatedForwarding { get; internal init; }
    public int? ForwardingRegisters { get; internal init; }
    public CSharpHlsForwardingAlternative? Alternative { get; internal init; }
}
public sealed record CSharpHlsForwardingAlternative(Guid Invocation, string ArchitectureId, bool DedicatedForwarding,
    int ForwardingRegisters, string HwirSha256, string? RtlSha256);

/// <summary>Machine-local pins for one self-contained Linux Core producer and its RTL tool.</summary>
public sealed record CSharpHlsProducerRuntimeProfile(string Distribution, string RuntimeDirectory,
    string LockFilePath, string LockFileSha256, string SourceHead, string FirtoolWslPath,
    string FirtoolSha256, string FirtoolVersion)
{
    public bool UseSnapshotAddressedTransport { get; init; } = true;
    public bool EnableStageCheckpoints { get; init; }
    public string? SourceSnapshotSha256 { get; init; }
    public string RamStructuralFormat { get; init; } = StudioRamStructuralCapabilities.V2;
    public bool UseInterruptedRamPrefix { get; init; }
    public string? StudioGraphFormat { get; init; }
    public bool UseScheduledStudioGraph { get; init; }
    public bool UseRamStudioGraph { get; init; }
    public string? CaptureRuntimeDirectory { get; init; }
    public string? CaptureRuntimeLockFilePath { get; init; }
    public string? CaptureRuntimeLockFileSha256 { get; init; }
    /// <summary>Exact Windows mirror of the WSL firtool binary and its dynamic dependency closure.</summary>
    public string? FirtoolRuntimeDirectory { get; init; }
    public string? FirtoolRuntimeLockPath { get; init; }
    public string? FirtoolRuntimeLockSha256 { get; init; }
    public string? BindDataLauncherPath { get; init; }
    public string? BindDataLauncherSha256 { get; init; }
    public bool UseDeliveryPipe { get; init; }
    internal bool UseLivePublicationClaim { get; init; }
    internal bool UseStreamReceipt { get; init; }
    public string? GeneratorAttestationPublicKeyPath { get; init; }
    public string? GeneratorAttestationPublicKeySha256 { get; init; }
    public string? GeneratorAttestationKeyId { get; init; }
}

/// <summary>Machine-local settings for the generic Core producer host; never a portable project default.</summary>
public sealed record CSharpHlsProducerLocalProfile(string Schema, string Distribution,
    string RuntimeDirectory, string LockFilePath, string LockFileSha256, string SourceHead,
    string SourceSnapshotSha256,
    string FirtoolWslPath, string FirtoolSha256, string FirtoolVersion,
    string FirtoolRuntimeDirectory, string FirtoolRuntimeLockPath, string FirtoolRuntimeLockSha256,
    string BindDataLauncherPath, string BindDataLauncherSha256)
{
    public const string LocalSchema = "circuitweave.studio.csharp-hls-host-profile/v2";
    public const string LocalSchemaWithCaptureRuntime = "circuitweave.studio.csharp-hls-host-profile/v3";
    public const string LocalSchemaWithGeneratorRoute = "circuitweave.studio.csharp-hls-host-profile/v4";
    public const string LocalSchemaWithDeliveryPipe = "circuitweave.studio.csharp-hls-host-profile/v5";
    public const string LocalSchemaWithLiveClaim = "circuitweave.studio.csharp-hls-host-profile/v6";
    public const string LocalSchemaWithStreamReceipt = "circuitweave.studio.csharp-hls-host-profile/v7";
    public const int MaximumBytes = 64 * 1024;
    public string? GeneratorAttestationPublicKeyPath { get; init; }
    public string? GeneratorAttestationPublicKeySha256 { get; init; }
    public string? GeneratorAttestationKeyId { get; init; }
    public string RamStructuralFormat { get; init; } = StudioRamStructuralCapabilities.V2;
    public bool UseInterruptedRamPrefix { get; init; }
    public string? StudioGraphFormat { get; init; }
    public bool UseScheduledStudioGraph { get; init; }
    public bool UseRamStudioGraph { get; init; }
    public string? CaptureRuntimeDirectory { get; init; }
    public string? CaptureRuntimeLockFilePath { get; init; }
    public string? CaptureRuntimeLockFileSha256 { get; init; }
    public CSharpHlsGeneratorRouteProfile? GeneratorRouteProfile { get; init; }
    public string? GeneratorRouteProfileSha256 { get; init; }

    public static async Task<CSharpHlsProducerLocalProfile> ReadAsync(string path,
        CancellationToken cancellationToken = default)
    {
        string absolute = SafeToolPaths.RequireCanonicalAbsolute(path);
        SafeToolPaths.CheckComponentsNoLinks(absolute, directory: false);
        await using FileStream stream = new(absolute, FileMode.Open, FileAccess.Read, FileShare.Read,
            16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Local C# HLS host profile exceeds its 64 KiB bound.");
        long expectedLength = stream.Length;
        byte[] bytes = new byte[checked((int)expectedLength)];
        await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        if (stream.Length != expectedLength || stream.ReadByte() != -1)
            throw new InvalidDataException("Local C# HLS host profile changed length while it was read.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement root = document.RootElement;
        string[] names = ["schema", "distribution", "runtimeDirectory", "lockFilePath", "lockFileSha256",
            "sourceHead", "sourceSnapshotSha256", "firtoolWslPath", "firtoolSha256", "firtoolVersion", "firtoolRuntimeDirectory",
            "firtoolRuntimeLockPath", "firtoolRuntimeLockSha256", "bindDataLauncherPath", "bindDataLauncherSha256"];
        string[] optionalTrustNames = ["generatorAttestationPublicKeyPath", "generatorAttestationPublicKeySha256", "generatorAttestationKeyId"];
        string[] captureRuntimeNames = ["captureRuntimeDirectory", "captureRuntimeLockFilePath", "captureRuntimeLockFileSha256"];
        string[] generatorRouteNames = ["generatorRouteProfilePath", "generatorRouteProfileSha256"];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
            if (property.Name is not ("ramStructuralFormat" or "studioGraphFormat" or "useInterruptedRamPrefix" or "useScheduledStudioGraph" or "useRamStudioGraph") && !names.Contains(property.Name, StringComparer.Ordinal) &&
                !optionalTrustNames.Contains(property.Name, StringComparer.Ordinal) &&
                !captureRuntimeNames.Contains(property.Name, StringComparer.Ordinal) &&
                !generatorRouteNames.Contains(property.Name, StringComparer.Ordinal) || !seen.Add(property.Name))
                throw new InvalidDataException("Local C# HLS host profile has an unknown or duplicate field.");
        if (root.ValueKind != JsonValueKind.Object || !names.All(seen.Contains))
            throw new InvalidDataException("Local C# HLS host profile is missing required fields.");
        string Value(string name) => root.GetProperty(name).ValueKind == JsonValueKind.String
            ? root.GetProperty(name).GetString()! : throw new InvalidDataException("Local C# HLS host profile field is not a string: " + name);
        CSharpHlsProducerLocalProfile profile = new(Value("schema"), Value("distribution"),
            Value("runtimeDirectory"), Value("lockFilePath"), Value("lockFileSha256"), Value("sourceHead"),
            Value("sourceSnapshotSha256"),
            Value("firtoolWslPath"), Value("firtoolSha256"), Value("firtoolVersion"),
            Value("firtoolRuntimeDirectory"), Value("firtoolRuntimeLockPath"), Value("firtoolRuntimeLockSha256"),
            Value("bindDataLauncherPath"), Value("bindDataLauncherSha256"));
        if (seen.Contains("ramStructuralFormat"))
        {
            string requestedFormat = Value("ramStructuralFormat");
            profile = profile with { RamStructuralFormat = requestedFormat is StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2
                ? requestedFormat : StudioRamStructuralCapabilities.ForFormat(requestedFormat).ResultFormat };
        }
        if (seen.Contains("studioGraphFormat"))
        {
            string requestedFormat = Value("studioGraphFormat");
            _ = StudioStructuralGraphCapability.FormatForSchema(requestedFormat);
            profile = profile with { StudioGraphFormat = requestedFormat };
        }
        if (seen.Contains("useScheduledStudioGraph"))
        {
            JsonElement value = root.GetProperty("useScheduledStudioGraph");
            if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                value.GetBoolean() && profile.StudioGraphFormat != StudioStructuralGraphCapability.GraphSchemaV2)
                throw new InvalidDataException("Scheduled Studio graph requires graph v2.");
            profile = profile with { UseScheduledStudioGraph = value.GetBoolean() };
        }
        if (seen.Contains("useRamStudioGraph"))
        {
            JsonElement value = root.GetProperty("useRamStudioGraph");
            if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                value.GetBoolean() && profile.StudioGraphFormat != StudioStructuralGraphCapability.GraphSchemaV2)
                throw new InvalidDataException("RAM Studio graph requires graph v2.");
            profile = profile with { UseRamStudioGraph = value.GetBoolean() };
        }
        if (seen.Contains("useInterruptedRamPrefix"))
        {
            JsonElement value = root.GetProperty("useInterruptedRamPrefix");
            if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Local C# HLS interrupted RAM prefix option must be boolean.");
            profile = profile with { UseInterruptedRamPrefix = value.GetBoolean() };
        }
        // Validate the schema's field groups before opening any referenced profile.
        bool hasCapture = captureRuntimeNames.All(seen.Contains);
        bool hasRoute = generatorRouteNames.All(seen.Contains);
        bool validGroups = profile.Schema switch
        {
            LocalSchema => !captureRuntimeNames.Any(seen.Contains) && !generatorRouteNames.Any(seen.Contains),
            LocalSchemaWithCaptureRuntime => hasCapture && !generatorRouteNames.Any(seen.Contains),
            LocalSchemaWithGeneratorRoute => hasCapture && hasRoute,
            LocalSchemaWithDeliveryPipe or LocalSchemaWithLiveClaim or LocalSchemaWithStreamReceipt => (!captureRuntimeNames.Any(seen.Contains) || hasCapture) &&
                (!generatorRouteNames.Any(seen.Contains) || hasCapture && hasRoute),
            _ => false
        };
        if (!validGroups)
            throw new InvalidDataException("Local C# HLS host profile schema and field groups disagree.");
        if (optionalTrustNames.Any(seen.Contains))
        {
            if (!optionalTrustNames.All(seen.Contains))
                throw new InvalidDataException("Local C# HLS attestation trust pin fields must be supplied together.");
            string TrustValue(string name) => Value(name);
            profile = profile with
            {
                GeneratorAttestationPublicKeyPath = TrustValue(optionalTrustNames[0]),
                GeneratorAttestationPublicKeySha256 = TrustValue(optionalTrustNames[1]),
                GeneratorAttestationKeyId = TrustValue(optionalTrustNames[2])
            };
        }
        if (captureRuntimeNames.Any(seen.Contains))
        {
            if (!captureRuntimeNames.All(seen.Contains))
                throw new InvalidDataException("Local C# HLS capture runtime pin fields must be supplied together.");
            profile = profile with
            {
                CaptureRuntimeDirectory = Value(captureRuntimeNames[0]),
                CaptureRuntimeLockFilePath = Value(captureRuntimeNames[1]),
                CaptureRuntimeLockFileSha256 = Value(captureRuntimeNames[2])
            };
        }
        if (generatorRouteNames.Any(seen.Contains))
        {
            if (!generatorRouteNames.All(seen.Contains))
                throw new InvalidDataException("Local C# HLS generator route profile pins must be supplied together.");
            CSharpHlsGeneratorRouteProfile route = await CSharpHlsGeneratorRouteHost.ReadProfileAsync(
                Value(generatorRouteNames[0]), Value(generatorRouteNames[1]), cancellationToken).ConfigureAwait(false);
            profile = profile with { GeneratorRouteProfile = route, GeneratorRouteProfileSha256 = Value(generatorRouteNames[1]) };
        }
        bool legacySchema = profile.Schema == LocalSchema && !captureRuntimeNames.Any(seen.Contains);
        bool captureSchema = profile.Schema == LocalSchemaWithCaptureRuntime && captureRuntimeNames.All(seen.Contains);
        bool routeSchema = profile.Schema == LocalSchemaWithGeneratorRoute && captureRuntimeNames.All(seen.Contains) &&
            generatorRouteNames.All(seen.Contains);
        bool pipeSchema = profile.Schema is LocalSchemaWithDeliveryPipe or LocalSchemaWithLiveClaim or LocalSchemaWithStreamReceipt;
        bool routeDistributionMatches = !(routeSchema || pipeSchema && hasRoute) || GeneratorRouteDistributionMatches(
            profile.Distribution, profile.GeneratorRouteProfile);
        if ((!legacySchema && !captureSchema && !routeSchema && !pipeSchema) || !routeDistributionMatches ||
            profile.Distribution is not ("Ubuntu" or "Ubuntu-24.04" or "Ubuntu-26.04") ||
            profile.FirtoolVersion != "1.160.0" ||
            !Regex.IsMatch(profile.SourceHead, @"\A[0-9a-fA-F]{40}\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.SourceSnapshotSha256, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.LockFileSha256, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.FirtoolSha256, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.FirtoolRuntimeLockSha256, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.BindDataLauncherSha256, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Local C# HLS host profile schema or pinned identity is unsupported.");
        CSharpHlsProducerHost.ValidateWslPath(profile.FirtoolWslPath);
        foreach (string localPath in new[] { profile.RuntimeDirectory, profile.LockFilePath,
                     profile.FirtoolRuntimeDirectory, profile.FirtoolRuntimeLockPath, profile.BindDataLauncherPath,
                     profile.GeneratorAttestationPublicKeyPath, profile.CaptureRuntimeDirectory,
                     profile.CaptureRuntimeLockFilePath }.Where(path => path is not null).Select(path => path!))
            _ = SafeToolPaths.RequireCanonicalAbsolute(localPath);
        if (profile.CaptureRuntimeLockFileSha256 is { } captureLockSha &&
            !Regex.IsMatch(captureLockSha, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Local C# HLS capture runtime lock SHA-256 is malformed.");
        if (profile.GeneratorAttestationPublicKeyPath is not null &&
            (!Regex.IsMatch(profile.GeneratorAttestationPublicKeySha256 ?? "", @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
             string.IsNullOrWhiteSpace(profile.GeneratorAttestationKeyId) || profile.GeneratorAttestationKeyId.Length > 128))
            throw new InvalidDataException("Local C# HLS generator attestation key pin is malformed.");
        if (profile.GeneratorAttestationPublicKeyPath is { } publicKeyPath)
        {
            SafeToolPaths.CheckComponentsNoLinks(publicKeyPath, directory: false);
            byte[] publicKey = await CSharpHlsProducerHost.ReadBoundedFileAsync(publicKeyPath, 16 * 1024, cancellationToken).ConfigureAwait(false);
            if (publicKey.Length is < 1 or > 16 * 1024 || !CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(publicKey), Convert.FromHexString(profile.GeneratorAttestationPublicKeySha256!)))
                throw new InvalidDataException("Local C# HLS generator attestation public key differs from its SHA-256 pin.");
        }
        SafeToolPaths.CheckComponentsNoLinks(profile.BindDataLauncherPath, directory: false);
        await using (FileStream launcher = new(profile.BindDataLauncherPath, FileMode.Open, FileAccess.Read,
            FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            if (launcher.Length is < 1 or > 1024 * 1024 || !CryptographicOperations.FixedTimeEquals(
                    await SHA256.HashDataAsync(launcher, cancellationToken).ConfigureAwait(false), Convert.FromHexString(profile.BindDataLauncherSha256)))
                throw new InvalidDataException("Local C# HLS bind-data launcher differs from its SHA-256 pin.");
        }
        return profile;
    }

    internal static bool GeneratorRouteDistributionMatches(string hostDistribution,
        CSharpHlsGeneratorRouteProfile? routeProfile) => routeProfile is not null &&
        string.Equals(routeProfile.WslDistributionName ?? routeProfile.Distribution,
            hostDistribution, StringComparison.Ordinal);

    public CSharpHlsProducerRuntimeProfile ToRuntimeProfile() => new(Distribution, RuntimeDirectory,
        LockFilePath, LockFileSha256, SourceHead, FirtoolWslPath, FirtoolSha256, FirtoolVersion)
    {
        SourceSnapshotSha256 = SourceSnapshotSha256,
        RamStructuralFormat = RamStructuralFormat,
        UseInterruptedRamPrefix = UseInterruptedRamPrefix,
        UseDeliveryPipe = Schema is LocalSchemaWithDeliveryPipe or LocalSchemaWithLiveClaim or LocalSchemaWithStreamReceipt,
        UseLivePublicationClaim = Schema is LocalSchemaWithLiveClaim or LocalSchemaWithStreamReceipt,
        UseStreamReceipt = Schema == LocalSchemaWithStreamReceipt,
        StudioGraphFormat = StudioGraphFormat,
        UseScheduledStudioGraph = UseScheduledStudioGraph,
        UseRamStudioGraph = UseRamStudioGraph,
        FirtoolRuntimeDirectory = FirtoolRuntimeDirectory,
        FirtoolRuntimeLockPath = FirtoolRuntimeLockPath,
        FirtoolRuntimeLockSha256 = FirtoolRuntimeLockSha256,
        BindDataLauncherPath = BindDataLauncherPath,
        BindDataLauncherSha256 = BindDataLauncherSha256,
        GeneratorAttestationPublicKeyPath = GeneratorAttestationPublicKeyPath,
        GeneratorAttestationPublicKeySha256 = GeneratorAttestationPublicKeySha256,
        GeneratorAttestationKeyId = GeneratorAttestationKeyId,
        CaptureRuntimeDirectory = CaptureRuntimeDirectory,
        CaptureRuntimeLockFilePath = CaptureRuntimeLockFilePath,
        CaptureRuntimeLockFileSha256 = CaptureRuntimeLockFileSha256
    };

    public CSharpHlsCaptureRuntimeProfile ToCaptureRuntimeProfile() =>
        new(CaptureRuntimeDirectory ?? throw new InvalidDataException("Pinned capture runtime directory is missing."),
            CaptureRuntimeLockFilePath ?? throw new InvalidDataException("Pinned capture runtime lock path is missing."),
            CaptureRuntimeLockFileSha256 ?? throw new InvalidDataException("Pinned capture runtime lock SHA is missing."));
}

public sealed record CSharpHlsHostOutputFile(string RelativePath, long Bytes, string Sha256);

/// <summary>Host-generated isolation record; producer-reported evidence remains separate.</summary>
public sealed record CSharpHlsResponseDelivery(string Channel, string Challenge, string ResponseSha256)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? StdoutPrefixBytes { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? ProcessOutputTruncated { get; init; }
}

public sealed record CSharpHlsHostReceipt(string Schema, string ApprovalNonce, string RequestSha256,
    string ProducerIdentitySha256, string ProducerImageSha256, string ProducerSourceSnapshotSha256,
    string SystemRuntimeIdentitySha256, string FirtoolRuntimeIdentitySha256,
    string FirtoolSha256,
    string Boundary, int ExitCode, string StandardOutputSha256, string StandardErrorSha256,
    string ManifestSha256, IReadOnlyList<CSharpHlsHostOutputFile> OutputFiles,
    string? ProjectCaptureReceiptSha256 = null,
    CSharpHlsProjectCaptureHostReceipt? ProjectCaptureReceipt = null,
    string? GeneratorRouteReceiptSha256 = null,
    CSharpHlsGeneratorRouteReceipt? GeneratorRouteReceipt = null,
    byte[]? GeneratorRouteReceiptBytes = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CSharpHlsResponseDelivery? Delivery { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string ResponseSha256 => Delivery?.ResponseSha256 ?? StandardOutputSha256;

    // Only the verified host receipt authorizes interpreting its Core completion
    // envelope as a successful result. ExitCode always preserves the launcher exit.
    public int RequireResultExitCode(ReadOnlySpan<byte> response) =>
        MatchesResponse(response) ? 0 : throw new InvalidDataException("Core response differs from the admitted Host receipt.");

    public bool MatchesResponse(ReadOnlySpan<byte> response)
    {
        bool streamReceipt = Schema == CSharpHlsProducerHost.StreamReceiptSchema;
        bool recoveredExit = Schema == CSharpHlsProducerHost.RecoveredExitReceiptSchema;
        if (response.IsEmpty || response.Length > 8 * 1024 * 1024 ||
            (streamReceipt ? ExitCode != 2 : recoveredExit ? !CSharpHlsProducerHost.IsRecoverableProcessExit(ExitCode) : ExitCode != 0) ||
            !recoveredExit && Delivery?.ProcessOutputTruncated is not null) return false;
        string digest = Convert.ToHexStringLower(SHA256.HashData(response));
        if (Schema == CSharpHlsProducerHost.HostReceiptSchema)
            return Delivery is null && digest.Equals(StandardOutputSha256, StringComparison.OrdinalIgnoreCase);
        bool partial = Schema == CSharpHlsProducerHost.PrefixReceiptSchema;
        if ((!streamReceipt && !recoveredExit && !partial && Schema != CSharpHlsProducerHost.RecoveredReceiptSchema) ||
            Delivery is not { Challenge: { Length: 64 } challenge } delivery ||
            !challenge.All(char.IsAsciiHexDigitLower) || digest != delivery.ResponseSha256 ||
            RequestSha256 is not { Length: 64 } || !RequestSha256.All(char.IsAsciiHexDigit) ||
            ManifestSha256 is not { Length: 64 } || !ManifestSha256.All(char.IsAsciiHexDigit) ||
            response[^1] != (byte)'\n') return false;
        string empty = Convert.ToHexString(SHA256.HashData(ReadOnlySpan<byte>.Empty));
        string header = $"CW-COMMITTED/1 {challenge} {RequestSha256.ToLowerInvariant()} {ManifestSha256.ToLowerInvariant()} {digest}\n";
        if (response.Length + header.Length > CSharpHlsProducerHost.MaximumOutputBytesPerStream) return false;
        if (recoveredExit)
            return delivery.Channel == "private-file/v2" && delivery.ProcessOutputTruncated == false &&
                delivery.StdoutPrefixBytes is int captured && captured >= 0 && captured <= response.Length &&
                empty.Equals(StandardErrorSha256, StringComparison.OrdinalIgnoreCase) &&
                Convert.ToHexString(SHA256.HashData(response[..captured])).Equals(StandardOutputSha256, StringComparison.OrdinalIgnoreCase);
        if (partial)
            return delivery.Channel == "private-file/v2" && delivery.StdoutPrefixBytes is int count &&
                count > 0 && count < response.Length && response[count - 1] != (byte)'\n' &&
                empty.Equals(StandardErrorSha256, StringComparison.OrdinalIgnoreCase) &&
                Convert.ToHexString(SHA256.HashData(response[..count])).Equals(StandardOutputSha256, StringComparison.OrdinalIgnoreCase);
        if (delivery.StdoutPrefixBytes is not null ||
            !empty.Equals(StandardOutputSha256, StringComparison.OrdinalIgnoreCase)) return false;
        if (streamReceipt)
            return delivery.Channel == "stderr-receipt/v1" &&
                StandardErrorSha256 is { Length: 64 } && StandardErrorSha256.All(char.IsAsciiHexDigit) &&
                !empty.Equals(StandardErrorSha256, StringComparison.OrdinalIgnoreCase);
        if (delivery.Channel == "private-file/v2")
            return empty.Equals(StandardErrorSha256, StringComparison.OrdinalIgnoreCase);
        if (delivery.Channel != "stderr/v1") return false;
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.ASCII.GetBytes(header));
        hash.AppendData(response);
        return Convert.ToHexString(hash.GetHashAndReset()).Equals(StandardErrorSha256, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Consumes one exact approval grant and owns the staged run until publication admission.</summary>
public sealed class CSharpHlsProducerRunPreview : IAsyncDisposable
{
    private enum PreviewState { Pending, Approved, Running, Terminal }

    private readonly object _lifecycle = new();
    private readonly TaskCompletionSource<Exception?> _terminal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private PreviewState _state;
    private CSharpHlsRunApproval? _issuedApproval;

    internal CSharpHlsProducerRunPreview(string stageRoot, byte[] requestBytes, string requestSha256,
        CSharpHlsProducerRuntimeProfile profile, string producerIdentitySha256, string producerImageSha256,
        string producerSourceSnapshotSha256,
        YosysWslRuntimeProfile systemProfile, string systemIdentitySha256,
        string firtoolRuntimeIdentitySha256, string previewDigest,
        CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt = null,
        string? projectCaptureReceiptSha256 = null,
        CSharpHlsGeneratorRouteReceipt? generatorRouteReceipt = null,
        string? generatorRouteReceiptSha256 = null,
        byte[]? generatorRouteReceiptBytes = null)
    {
        StageRoot = stageRoot;
        RequestBytes = requestBytes;
        RequestSha256 = requestSha256;
        Profile = profile;
        ProducerIdentitySha256 = producerIdentitySha256;
        ProducerImageSha256 = producerImageSha256;
        ProducerSourceSnapshotSha256 = producerSourceSnapshotSha256;
        SystemProfile = systemProfile;
        SystemIdentitySha256 = systemIdentitySha256;
        FirtoolRuntimeIdentitySha256 = firtoolRuntimeIdentitySha256;
        PreviewDigest = previewDigest;
        ProjectCaptureReceipt = projectCaptureReceipt;
        ProjectCaptureReceiptSha256 = projectCaptureReceiptSha256;
        GeneratorRouteReceipt = generatorRouteReceipt;
        GeneratorRouteReceiptSha256 = generatorRouteReceiptSha256;
        GeneratorRouteReceiptBytes = generatorRouteReceiptBytes;
    }

    internal string StageRoot { get; }
    internal CSharpHlsPublicationSession? PublicationSession { get; private set; }
    internal long PublicationApprovalOrder { get; private set; }

    public void BindPublicationSession(CSharpHlsPublicationSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_lifecycle)
        {
            if (_state != PreviewState.Pending || PublicationSession is not null)
                throw new InvalidOperationException("Bind the publication session once before approval.");
            PublicationSession = session;
        }
    }
    internal byte[] RequestBytes { get; }
    internal CSharpHlsScheduledInput? Schedule { get; init; }
    internal bool ArchitectureSearch => Schedule?.TemporalEdges is not null || MemoryBir?.RankedPriorities is not null;
    public bool UsesProducerStructuralGraph { get; internal init; }
    internal bool UsesRamStructuralGraph { get; init; }
    internal CSharpHlsMemoryBirInput? MemoryBir { get; init; }
    internal CSharpHlsStageCheckpoint? ResumeCheckpoint { get; init; }
    internal string? BoundMemorySnapshotSha256 { get; init; }
    internal string? BoundMemorySnapshotVersion { get; init; }
    public StudioRamStructuralCapabilities? StructuralContract => MemoryBir?.Search is null && MemoryBir?.Intent is null ? null :
        StudioRamStructuralCapabilities.ForFormat(Profile.RamStructuralFormat is StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2
            ? "ram-structural-v3" : Profile.RamStructuralFormat);
    public string RamApprovalSummary => MemoryBir is { Writeback: { } writeback, PhysicalPlan: { } parent }
        ? $"{(writeback.PublishFoldedRtl ? CSharpHlsProducerHost.FoldedPublicationFormat + " · new private publication" : writeback.Format + " · " + writeback.Stop)} · CandidateOnly\nParent HWIR checkpoint {parent.HwirCheckpointSha256}" +
          (writeback.FoldedReportSha256 is { } report ? $"\nApproved folded search report {report}" : "") +
          (writeback.CertificateSha256 is { } pin ? $"\nApproved replay certificate {pin}" : "") +
          (writeback.HwirSha256 is { } hwir ? $"\nApproved replay HWIR {hwir}" : "") +
          (writeback.ApprovedMemoryMappingSha256 is { } mapping ? $"\nApproved replay memory mapping {mapping}" : "")
        : MemoryBir?.RankedPriorities is { } priorities
        ? $"ram-ranked-v1 · RTL CandidateOnly · priorities {priorities} · publication NotRun"
        : MemoryBir is { PublishRanking: true, PhysicalPlan: { } ranked }
        ? $"{StudioRankedPublication.Format} · CandidateOnly · report {MemoryBir.RankedReportSha256}\nArchitecture {ranked.ArchitectureCheckpointSha256}\nHWIR checkpoint {ranked.HwirCheckpointSha256}\nHWIR {ranked.HwirSha256}\nExpected RTL {MemoryBir.SelectedPlan?.RankedRtlSha256 ?? ranked.SavedRtlSha256}"
        : StructuralContract is { } contract
        ? (MemoryBir?.Intent is null ? "" : Profile.RamStructuralFormat switch
            {
                StudioRamPortLineage.Format => $"{StudioRamPortLineage.Format} · {StudioRamPortLineage.ResultSchema}\n",
                StudioRamStructuralV5.Format => $"{StudioRamStructuralV5.Format} · {StudioRamStructuralV5.ResultSchema}\n",
                StudioRamFoldedSearchV1.Format => $"{StudioRamFoldedSearchV1.Format} · {StudioRamFoldedSearchV1.ResultSchema}\n",
                StudioRamFoldedSearchV1.FormatV2 => $"{StudioRamFoldedSearchV1.FormatV2} · {StudioRamFoldedSearchV1.ResultSchemaV2}\n",
                _ => ""
            }) +
          $"{contract.ResultFormat} · {contract.ResultSchema} · contract SHA-256 {contract.ContractSha256()}"
        : MemoryBir?.SelectedPlan is { } plan
            ? $"{plan.Physical.PublicationFormat} · {plan.Contract.ResultSchema} · contract {plan.Contract.ContractSha256()} · report {plan.ResponseSha256}\nArchitecture {plan.Row.ArchitectureCheckpointSha256}\nHWIR checkpoint {plan.Row.HwirCheckpointSha256}\nHWIR {plan.Row.HwirSha256}" +
                (plan.StructuralIdentity is { } identity
                    ? $"\nMemory port schedule {identity.ScheduleSha256 ?? "NotRun"} · RTL {identity.RtlSha256 ?? "NotRun"}" : "")
            : MemoryBir?.SavedPlan is { } saved
                ? $"{saved.PublicationFormat} · exact saved publication {saved.OriginSha256}\nArchitecture {saved.ArchitectureCheckpointSha256}\nHWIR checkpoint {saved.HwirCheckpointSha256}\nHWIR {saved.HwirSha256}"
            : MemoryBir?.StopAfterBir == true
                ? (BoundMemorySnapshotVersion is { } version ? $"BIR only · snapshot {version}" : "BIR only")
                : "compilation-v1";
    public string? ResumeCheckpointSha256 => MemoryBir?.PhysicalPlan?.HwirCheckpointSha256 ?? ResumeCheckpoint?.Sha256;
    public CSharpHlsProducerRunPreviewRamIntent? RamIntent => MemoryBir is { } input
        ? new(input.StopAfterBir, input.RetainBir, input.SharedOpcode, input.Search, input.Budget) { Intent = input.Intent, SearchTimeBudget = input.SearchTimeBudget } : null;
    public string? ScheduleSha256 => Schedule?.Sha256;
    public CSharpHlsStopStage? StopAfter => MemoryBir?.Writeback is { PublishFoldedRtl: true } ? null : MemoryBir?.Writeback?.Stop ??
        (MemoryBir?.RankedPriorities is not null ? CSharpHlsStopStage.Rtl :
        MemoryBir?.Search is not null || MemoryBir?.Intent is not null ? CSharpHlsStopStage.Hwir :
        MemoryBir?.StopAfterBir == true ? CSharpHlsStopStage.Bir : Schedule?.StopAfter);
    public bool IsDirectPacked { get; internal init; }
    public string? ClockedProfile { get; internal init; }
    public byte[] CopyRequestBytes() => RequestBytes.ToArray();
    public string DescribeRequest() => (ClockedProfile == "hwp-clocked-sync-enable-v1"
        ? CSharpHlsProducerHost.DescribeTransition(RequestBytes)
        : StudioCSharpHlsRequestCaptureScope.DescribeApproval(RequestBytes)) +
        (UsesProducerStructuralGraph ? $"\nStructural graph · {(UsesRamStructuralGraph ? StudioStructuralGraphCapability.RamFormatV2 : StudioStructuralGraphCapability.FormatForSchema(Profile.StudioGraphFormat!))} · StructuralOnly" +
            (UsesRamStructuralGraph ? "\nRAM graph · cyclic architecture · CandidateOnly RTL · retained stage lineage" : "") : "");
    internal CSharpHlsProducerRuntimeProfile Profile { get; }
    internal YosysWslRuntimeProfile SystemProfile { get; }
    internal string PreviewDigest { get; }
    public string SystemIdentitySha256 { get; }
    public string FirtoolRuntimeIdentitySha256 { get; }
    public string RequestSha256 { get; }
    public string ProducerIdentitySha256 { get; }
    public string ProducerImageSha256 { get; }
    public string ProducerSourceSnapshotSha256 { get; }
    public CSharpHlsProjectCaptureHostReceipt? ProjectCaptureReceipt { get; }
    public string? ProjectCaptureReceiptSha256 { get; }
    public CSharpHlsGeneratorRouteReceipt? GeneratorRouteReceipt { get; }
    public string? GeneratorRouteReceiptSha256 { get; }
    public byte[]? GeneratorRouteReceiptBytes { get; }
    internal byte[]? GeneratorRequestInventory { get; init; }
    internal string? GeneratorRequestInventorySha256 { get; init; }
    public string OutputDirectory => Path.Combine(StageRoot, "publication");
    public string Boundary => WslCgroupProcessRunner.BoundaryDescription +
        " · bubblewrap unshare-all · closed root filesystem · network namespace unshared";

    /// <summary>Creates the only grant usable for this live preview instance.</summary>
    public CSharpHlsRunApproval ApproveOnce()
    {
        lock (_lifecycle)
        {
            if (_state != PreviewState.Pending)
                throw new InvalidOperationException("This C# HLS run preview is already approved, running, or closed.");
            PublicationApprovalOrder = PublicationSession?.RegisterApproval() ?? 0;
            CSharpHlsRunApproval approval = new(PreviewDigest, Guid.NewGuid().ToString("N"));
            _issuedApproval = approval;
            _state = PreviewState.Approved;
            return approval;
        }
    }

    internal bool TryBegin(CSharpHlsRunApproval approval)
    {
        ArgumentNullException.ThrowIfNull(approval);
        lock (_lifecycle)
        {
            // A digest identifies content, not the originating preview. A foreign grant
            // must not be consumed, even when both previews have identical digests.
            if (_state != PreviewState.Approved || !ReferenceEquals(_issuedApproval, approval) ||
                !approval.Consume(PreviewDigest))
                return false;
            _issuedApproval = null;
            _state = PreviewState.Running;
            return true;
        }
    }

    // Only the admitted run owns the stage while it is active. Its terminal path
    // releases that ownership, or transfers it to the returned publication object.
    internal void CompleteRun(bool publicationTransferred, Exception? leaseReleaseFailure = null,
        bool preserveUnconfirmedStage = false)
    {
        lock (_lifecycle)
        {
            if (_state != PreviewState.Running)
                throw new InvalidOperationException("No active C# HLS run owns this preview.");
            _state = PreviewState.Terminal;
        }
        if (preserveUnconfirmedStage) PrivateWindowsToolStage.AbandonOwned(StageRoot);
        FinishStage(remove: !publicationTransferred && !preserveUnconfirmedStage, leaseReleaseFailure);
    }

    private void FinishStage(bool remove, Exception? leaseReleaseFailure = null)
    {
        Exception? failure = null;
        try
        {
            // Do not attempt stage deletion after a lease release failure.
            if (leaseReleaseFailure is not null)
                throw new ToolCleanupUnconfirmedException("Core C# HLS process or runtime lease cleanup unconfirmed.", leaseReleaseFailure);
            if (remove) CSharpHlsProducerHost.RemoveStage(StageRoot);
        }
        catch (Exception ex)
        {
            failure = ex;
            throw;
        }
        finally
        {
            // Store the failure as a result so an undisposed preview does not leave
            // an unobserved faulted task. Every disposal observer sees the same result.
            _terminal.TrySetResult(failure);
        }
    }

    /// <summary>Closes an idle preview, or waits for the admitted run to finish.
    /// This does not cancel the run; the caller owns its cancellation token.</summary>
    public async ValueTask DisposeAsync()
    {
        bool remove = false;
        lock (_lifecycle)
        {
            if (_state is PreviewState.Pending or PreviewState.Approved)
            {
                _issuedApproval = null;
                _state = PreviewState.Terminal;
                remove = true;
            }
        }
        if (remove) FinishStage(remove: true);
        Exception? failure = await _terminal.Task.ConfigureAwait(false);
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}

/// <summary>A one-use grant tied to its issuing preview instance and immutable request/runtime/output digest.</summary>
public sealed class CSharpHlsRunApproval
{
    private int _consumed;
    internal CSharpHlsRunApproval(string previewDigest, string nonce)
    { PreviewDigest = previewDigest; Nonce = nonce; }
    internal string PreviewDigest { get; }
    public string Nonce { get; }
    internal bool Consume(string digest) => string.Equals(PreviewDigest, digest, StringComparison.Ordinal) &&
        Interlocked.CompareExchange(ref _consumed, 1, 0) == 0;
}

/// <summary>Successful output is temporary until the caller admits it through Studio's loader.</summary>
public sealed class CSharpHlsProducerRun : IAsyncDisposable
{
    // 0 = temporary, 1 = retained, 2 = disposed
    private int _state;
    internal CSharpHlsProducerRun(string stageRoot, string publicationPath, byte[] producerReceipt,
        byte[] producerResponse, string? atomicReceiptSha256, CSharpHlsHostReceipt hostReceipt)
    { StageRoot = stageRoot; PublicationPath = publicationPath; _producerReceipt = producerReceipt;
        _producerResponse = producerResponse; AtomicReceiptSha256 = atomicReceiptSha256; HostReceipt = hostReceipt; }
    private string StageRoot { get; }
    public string PublicationPath { get; }
    private readonly byte[] _producerReceipt;
    // Do not expose the Host's admitted receipt array through ReadOnlyMemory.
    public ReadOnlyMemory<byte> ProducerReceipt => _producerReceipt.ToArray();
    /// <summary>Exact bounded Core response bytes, including the envelope and embedded receipt.
    /// RecoveryChannel identifies delivery outside the primary stdout pipe.</summary>
    public ReadOnlyMemory<byte> ProducerResponse => CopyProducerResponse();
    private readonly byte[] _producerResponse;
    internal int ProducerResponseLength => _producerResponse.Length;
    internal byte[] CopyProducerResponse() => _producerResponse.ToArray();
    /// <summary>True when the committed response arrived via Core's session-bound mirror.</summary>
    public bool RecoveredProducerResponse => RecoveryChannel is not null;
    public string? RecoveryChannel => HostReceipt.Delivery?.Channel;
    public string? AtomicReceiptSha256 { get; }
    public CSharpHlsHostReceipt HostReceipt { get; }
    public StudioCSharpHlsTransitionResultV1? TransitionResult { get; internal init; }
    public CSharpHlsAuthenticatedCommitEvidence? AuthenticatedCommit { get; internal init; }
    public StudioRamArchitecture? RamArchitecture { get; internal init; }
    public StudioRamLoopWitness? RamLoop { get; internal init; }
    public StudioRamCandidateReviewPin? CandidateReviewPin { get; internal init; }
    public CSharpHlsFoldedPublicationReceipt? FoldedPublication { get; internal init; }
    internal CSharpHlsStageCheckpoint? RetainedRamBir { get; init; }
    internal CSharpHlsProducerHost.PhysicalRamSelection? RetainedPhysicalPlan { get; init; }
    internal byte[]? RankedReport { get; init; }
    internal CSharpHlsProducerHost.RetainedRamComparison? RetainedComparison { get; init; }
    internal StudioRetainedRamPortMapping? RetainedPortMapping { get; init; }

    /// <summary>Call only after StudioWorkspaceLoader and the producer receipt reader admit the publication.</summary>
    public void KeepPublication()
    {
        int previous = Interlocked.CompareExchange(ref _state, 1, 0);
        if (previous == 2) throw new ObjectDisposedException(nameof(CSharpHlsProducerRun));
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _state, 2) == 0)
            CSharpHlsProducerHost.RemoveStage(StageRoot);
        return ValueTask.CompletedTask;
    }
}

/// <summary>Runs a pinned Core producer in the existing WSL cgroup host and a closed bubblewrap filesystem.</summary>
public static partial class CSharpHlsProducerHost
{
    public const int MaximumStoredScheduleBytes = 256 * 1024;
    public const int MaximumStageCheckpointBytes = 64 * 1024 * 1024;
    public const int MaximumRequestBytes = 384 * 1024 * 1024;
    public const int MaximumSemanticContextBytes = 12 * 1024 * 1024;
    public const int MaximumOutputBytesPerStream = 512 * 1024;
    public const int MaximumOutputFiles = 4096;
    public const long MaximumPublicationBytes = 128L * 1024 * 1024 + 4L * 1024 * 1024;
    internal const string RuntimeLockSchema = "circuitweave.csharp-hls-runtime-lock/v1";
    internal const string RuntimeLockSchemaV2 = "circuitweave.csharp-hls-runtime-lock/v2";
    internal const string RuntimeLockSchemaV3 = "circuitweave.csharp-hls-runtime-lock/v3";
    internal const string RuntimeLockSchemaV4 = "circuitweave.csharp-hls-runtime-lock/v4";
    public const string HostReceiptSchema = "circuitweave.studio.csharp-hls-host-receipt/v5";
    public const string RecoveredReceiptSchema = "circuitweave.studio.csharp-hls-host-receipt/v6";
    public const string PrefixReceiptSchema = "circuitweave.studio.csharp-hls-host-receipt/v7";
    public const string StreamReceiptSchema = "circuitweave.studio.csharp-hls-host-receipt/v9";
    public const string RecoveredExitReceiptSchema = "circuitweave.studio.csharp-hls-host-receipt/v8";

    // Refusal (2), shell/launcher failure and timeout/termination codes do not
    // qualify. The private frame must still attest a committed Core outcome.
    internal static bool IsRecoverableProcessExit(int exitCode) => exitCode is > 0 and < 124 and not 2;
    private const string LoaderRelative = "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2";
    private const string LibraryRelative = "usr/lib/x86_64-linux-gnu";
    internal const string Entrypoint = "CircuitWeave.Cli";

    /// <summary>Validates the optional v3 SDK/MSBuild closure before a project capture is staged.</summary>
    public static Task<CSharpHlsCaptureRuntimeSnapshot> CaptureRuntimeSnapshotAsync(
        CSharpHlsProducerRuntimeProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.CaptureRuntimeDirectory is not { Length: > 0 } runtimeDirectory ||
            profile.CaptureRuntimeLockFilePath is not { Length: > 0 } lockPath ||
            profile.CaptureRuntimeLockFileSha256 is not { Length: 64 } lockSha)
            throw new InvalidDataException("A versioned C# HLS profile with a separately pinned capture runtime is required.");
        return CSharpHlsCaptureRuntimeSnapshot.CaptureAsync(
            new CSharpHlsCaptureRuntimeProfile(runtimeDirectory, lockPath, lockSha), cancellationToken);
    }

    public static async Task<CSharpHlsProducerRunPreview> PrepareAsync(
        CSharpHlsProducerRuntimeProfile profile, YosysWslRuntimeProfile systemProfile,
        ReadOnlyMemory<byte> requestBytes, CancellationToken cancellationToken = default,
        CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt = null,
        CSharpHlsGeneratorRouteRun? generatorRouteRun = null, CSharpHlsScheduledInput? scheduled = null,
        CSharpHlsMemoryBirInput? memoryBir = null, StudioCSharpHlsValidationMode? requestedMode = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(systemProfile);
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The pinned Core C# HLS host currently supports Windows x64 to WSL x64 only.");
        if (requestBytes.Length is < 1 or > MaximumRequestBytes)
            throw new InvalidDataException("Core C# HLS request exceeds its 384 MiB bound.");
        if (!string.Equals(profile.Distribution, systemProfile.Distribution, StringComparison.Ordinal))
            throw new InvalidDataException("Core producer and WSL system runtime distributions differ.");

        cancellationToken.ThrowIfCancellationRequested();
        return await PrepareFrozenAsync(profile, systemProfile, requestBytes.ToArray(), cancellationToken,
            projectCaptureReceipt, generatorRouteRun, scheduled, memoryBir, null, requestedMode: requestedMode).ConfigureAwait(false);
    }

    // Only private arrays enter here. The factory has already read its output
    // into an owned, bounded buffer and checked the producer's response digest.
    private static async Task<CSharpHlsProducerRunPreview> PrepareFrozenAsync(
        CSharpHlsProducerRuntimeProfile profile, YosysWslRuntimeProfile systemProfile, byte[] frozenRequest,
        CancellationToken cancellationToken, CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt,
        CSharpHlsGeneratorRouteRun? generatorRouteRun, CSharpHlsScheduledInput? scheduled,
        CSharpHlsMemoryBirInput? memoryBir, string? expectedCaptureSha256, string? expectedRequestSha256 = null,
        StudioCSharpHlsValidationMode? requestedMode = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The C# HLS producer requires the Windows x64 host.");
        cancellationToken.ThrowIfCancellationRequested();
        if (frozenRequest.Length is < 1 or > MaximumRequestBytes)
            throw new InvalidDataException("Invalid Core request length.");
        string requestSha;
        using (IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            const int chunk = 256 * 1024;
            for (int offset = 0; offset < frozenRequest.Length; offset += chunk)
            {
                cancellationToken.ThrowIfCancellationRequested();
                hash.AppendData(frozenRequest, offset, Math.Min(chunk, frozenRequest.Length - offset));
            }
            requestSha = Convert.ToHexString(hash.GetHashAndReset());
        }
        if (expectedRequestSha256 is not null && !EqualDigest(requestSha, expectedRequestSha256))
            throw new InvalidDataException("HardwareBridge returned a different scalar request.");
        cancellationToken.ThrowIfCancellationRequested();
        (byte[] Semantic, string? Profile, bool RequiresAttestation) inspected = InspectRequest(frozenRequest, profile, cancellationToken, expectedCaptureSha256);
        if (memoryBir?.RankedPriorities is not null || memoryBir?.RankedBaseline is not null)
        {
            if (memoryBir is not { RankedBaseline.ReportV3: { } prior, RankedPriorities: { Length: > 0 and <= 512 } order,
                    Intent: { } searchIntent, ResumeCheckpoint: { } checkpoint } ||
                !EqualDigest(prior.RequestSha256, requestSha) || !EqualDigest(prior.BirCheckpointSha256, checkpoint.Sha256) ||
                !prior.RequestedSelections.SequenceEqual(searchIntent.Policies) || prior.Budget != searchIntent.Budget ||
                prior.MaximumEnabledEdges != searchIntent.MaximumEnabledEdges ||
                prior.MaximumInitiationInterval != searchIntent.MaximumInitiationInterval)
                throw new InvalidDataException("Ranked search requires the original v3 request, BIR and bounds.");
            string[] names = order.Split(',');
            if (names.Length > 6 || names.Distinct(StringComparer.Ordinal).Count() != names.Length ||
                names.Any(n => !prior.Pareto.Objectives.Contains(n) || !n.All(char.IsAsciiLetter)))
                throw new InvalidDataException("Invalid ordered Core priorities.");
        }
        byte[] semanticRequest = inspected.Semantic;
        string? clockedProfile = !ReferenceEquals(semanticRequest, frozenRequest) ? "hwp-clocked-sync-enable-v1" :
            inspected.Profile is "hwp-packed-transition-v1" or "hwp-bounded-ram-1r1w-v1" ? inspected.Profile : null;
        bool directPacked = clockedProfile == "hwp-packed-transition-v1";
        if (profile.StudioGraphFormat is { } requestedGraphFormat)
            _ = StudioStructuralGraphCapability.FormatForSchema(requestedGraphFormat);
        if (profile.UseScheduledStudioGraph && profile.StudioGraphFormat != StudioStructuralGraphCapability.GraphSchemaV2)
            throw new InvalidDataException("Scheduled Studio graph requires graph v2.");
        if (profile.UseRamStudioGraph && profile.StudioGraphFormat != StudioStructuralGraphCapability.GraphSchemaV2)
            throw new InvalidDataException("RAM Studio graph requires graph v2.");
        bool scheduledGraph = profile.UseScheduledStudioGraph && scheduled?.FixedBindingV4 == true;
        bool ramGraph = profile.UseRamStudioGraph &&
            clockedProfile == "hwp-bounded-ram-1r1w-v1" && scheduled is null &&
            (memoryBir is null || memoryBir is { Writeback: null, Search: null, Intent: null,
                RankedPriorities: null, PublishRanking: false, StopAfterBir: false });
        bool useProducerStructuralGraph = profile.StudioGraphFormat is not null &&
            (ramGraph || inspected.Profile == "hwp-scalar-v1" && clockedProfile is null && memoryBir is null &&
            (scheduled is null || scheduledGraph));
        string? boundMemorySnapshot = null;
        string? boundMemorySnapshotVersion = null;
        if (memoryBir is not null)
        {
            if (memoryBir.CaptureFrontendPinnedCheckpoint)
            {
                if (!memoryBir.StopAfterBir || memoryBir.ResumeCheckpoint is not null)
                    throw new InvalidDataException("A fresh frontend-pinned checkpoint requires BIR-only capture.");
                boundMemorySnapshotVersion = "v2";
            }
            if (memoryBir.PublishCandidateReviewPin && (memoryBir.PublishRanking || memoryBir.Writeback is not null ||
                memoryBir.PhysicalPlan?.PublicationFormat != "ram-compilation-v2"))
                throw new InvalidDataException("Candidate review pins require one unranked final RAM publication.");
            if (memoryBir.Writeback is { } writebackInput &&
                (memoryBir is not { SavedPlan: { } writebackParent, SelectedPlan: null,
                    Search: null, Intent: null, RankedPriorities: null, PublishRanking: false } ||
                 writebackInput.HeaderFusion && (writebackInput.DedicatedAllocation is null && writebackInput.SharedAllocation is null ||
                    writebackInput.ParentLatchImages is not { IsEmpty: false } ||
                    (writebackInput.Stop == CSharpHlsStopStage.Rtl || writebackInput.CertificateSha256 is not null) &&
                    (writebackInput.CertificateSha256 is null || writebackInput.HwirSha256 is null)) ||
                 writebackInput.FullBirSchedule &&
                    (writebackInput.BirOperations is not { IsEmpty: false } || writebackInput.ParentHwir.IsEmpty) ||
                 writebackInput.FullBirSchedule && writebackInput.SharedAllocation is null && writebackInput.DedicatedAllocation is null ||
                 writebackInput.DedicatedAllocation is { } dedicated &&
                    (!writebackInput.FullBirSchedule || writebackInput.SharedAllocation is not null ||
                     dedicated.Opcode is not null || dedicated.Units.Count != 0 ||
                     writebackInput.ParentLatchImages is not { IsEmpty: false } ||
                     dedicated.BirSha256 != writebackParent.Metrics.BirSha256) ||
                 (writebackInput.SharedAllocation is not null || writebackInput.DedicatedAllocation is not null) &&
                    (writebackInput.SharedPhases is null || writebackInput.SharedRegisters.IsDefaultOrEmpty ||
                     writebackInput.SharedBankImages is not { IsEmpty: false }) ||
                 writebackInput.HwirSha256 is { } hwirPin &&
                    (writebackInput.SharedAllocation is null && writebackInput.DedicatedAllocation is null ||
                     writebackInput.CertificateSha256 is null ||
                     hwirPin.Length != 64 || !hwirPin.All(char.IsAsciiHexDigitLower)) ||
                 (writebackInput.SharedAllocation is { } shared
                    ? !IsSharedWritebackSelection(memoryBir.SharedOpcode) || memoryBir.SharedOpcode != shared.Opcode ||
                      shared.BirSha256 != writebackParent.Metrics.BirSha256 ||
                      writebackParent.Metrics.SharedOpcode != shared.Opcode
                    : memoryBir.SharedOpcode is not null || writebackParent.Selection is not (null or "dedicated") ||
                      writebackParent.Metrics.SharedOpcode is not null)))
                throw new InvalidDataException("Certified writeback requires one exact saved RAM plan matching its mode.");
            if (memoryBir.Writeback is { PublishFoldedRtl: true } folded &&
                (clockedProfile != "hwp-bounded-ram-1r1w-v1" || folded.Stop != CSharpHlsStopStage.Rtl || folded.FoldedReportSha256 is null ||
                 folded.ApprovedMemoryMappingSha256 is null || folded.Format is not ("ram-writeback-v7" or "ram-writeback-v9")))
                throw new InvalidDataException("Final folded publication requires the exact reported mapping replay.");
            if (memoryBir.SavedPlan?.RankedReportSha256 is not null && !memoryBir.PublishRanking ||
                memoryBir.PublishRanking && (memoryBir is not
                    { RankedReport.Length: > 0 and <= 8388608, RankedReportSha256.Length: 64,
                      PhysicalPlan.PublicationFormat: "ram-compilation-v2" } ||
                (memoryBir.SelectedPlan?.RankedRtlSha256 ?? memoryBir.SavedPlan?.SavedRtlSha256) is not { Length: 64 } ||
                memoryBir.Intent is not null || memoryBir.Search is not null || memoryBir.StopAfterBir ||
                memoryBir.RankedPriorities is not null))
                throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                    "Ranked publication requires a ranked StagedFsm winner and the approved report.");
            if (memoryBir.Intent is { } explicitIntent)
            {
                explicitIntent.Validate();
                if (profile.RamStructuralFormat == StudioRamFoldedSearchV1.Format &&
                    (profile.UseInterruptedRamPrefix || memoryBir.RankedBaseline is not null))
                    throw new InvalidDataException("Folded RAM search requires a complete ordinary structural report.");
                if (profile.RamStructuralFormat == StudioRamFoldedSearchV1.FormatV2 &&
                    (memoryBir.RankedBaseline is not null ||
                     GetInterruptedRamPrefixBudgetMs(memoryBir.SearchTimeBudget ?? TimeSpan.FromSeconds(300)) <= 0))
                    throw new InvalidDataException("Folded RAM prefix search requires an unranked intent and time reserved for verification.");
                if (memoryBir.SearchTimeBudget is { } time && (time <= TimeSpan.Zero || time > TimeSpan.FromSeconds(300)))
                    throw new InvalidDataException("Search time budget must be within the advertised v3 maximum of 300 seconds.");
                if (profile.RamStructuralFormat is not ("ram-structural-v3" or StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2) || memoryBir.Search is not null || memoryBir.Budget is not null ||
                    memoryBir.StopAfterBir || memoryBir.RetainBir || memoryBir.SharedOpcode is not null || memoryBir.ResumeCheckpoint is null)
                    throw new InvalidDataException("Explicit RAM intent requires v3 and a pinned BIR.");
                if (profile.UseInterruptedRamPrefix &&
                    (profile.RamStructuralFormat is not ("ram-structural-v3" or StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.FormatV2) ||
                     GetInterruptedRamPrefixBudgetMs(memoryBir.SearchTimeBudget ?? TimeSpan.FromSeconds(300)) <= 0))
                    throw new InvalidDataException("Interrupted RAM prefixes require a bounded v3/v4 intent with time reserved for verification.");
            }
            if (memoryBir.Search is { } search)
            {
                if (profile.RamStructuralFormat is "ram-structural-v3" or StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2)
                    throw new InvalidDataException("Use explicit typed intent for structural v3.");
                search.Validate(memoryBir.Budget);
                if (memoryBir.StopAfterBir || memoryBir.RetainBir || memoryBir.SharedOpcode is not null ||
                    memoryBir.ResumeCheckpoint is null)
                    throw new InvalidDataException("Structural exploration requires one pinned RAM BIR and stops at HWIR.");
            }
            else if (memoryBir.Budget is not null || memoryBir.Intent is null && memoryBir.SearchTimeBudget is not null)
                throw new InvalidDataException("A budget requires a compatible structural search.");
            if (StudioRamStagedPolicy.Parse(memoryBir.SharedOpcode) is { } staged &&
                memoryBir.PhysicalPlan?.PublicationFormat != "ram-compilation-v2")
                throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                    $"RAM {memoryBir.SharedOpcode} · {staged.Registered}. " +
                    "Staged policies require an exact physical checkpoint selected through structural v3.");
            if (!CSharpHlsRamAllocationReader.SupportsPhysicalPolicy(memoryBir.SharedOpcode) ||
                memoryBir.StopAfterBir && (memoryBir.SharedOpcode is not null || memoryBir.RetainBir))
                throw new InvalidDataException("Single RAM compilation requires a concrete policy. Use a separate structural search for capacity ranges.");
            if (clockedProfile != "hwp-bounded-ram-1r1w-v1" || scheduled is not null ||
                (memoryBir.StopAfterBir || memoryBir.RetainBir || memoryBir.ResumeCheckpoint is not null) && !profile.EnableStageCheckpoints)
                throw new InvalidDataException("Memory BIR checkpoint controls require an enabled RAM profile and an independent stage or resume request.");
            if (memoryBir.ResumeCheckpoint is { } memoryResume)
            {
                if (memoryResume.Bytes.Length is < 1 or > 64 * 1024 * 1024)
                    throw new InvalidDataException("Memory BIR checkpoint exceeds the 64 MiB bound.");
                byte[] frozen = memoryResume.Bytes.ToArray();
                string actual = Convert.ToHexString(SHA256.HashData(frozen));
                if (!EqualDigest(actual, memoryResume.Sha256))
                    throw new InvalidDataException("Memory BIR checkpoint bytes differ from the selected SHA-256.");
                string? expectedSnapshot = memoryBir.PhysicalPlan?.SnapshotSha256 ?? memoryBir.RankedBaseline?.SnapshotSha256;
                bool portLineage = (profile.RamStructuralFormat is StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2 || profile.UseInterruptedRamPrefix) &&
                    memoryBir is { Intent: not null, RankedBaseline: null };
                if (expectedSnapshot is null && memoryResume.SavedRamOrigin is { } origin &&
                    EqualDigest(origin.RequestSha256, requestSha))
                    expectedSnapshot = origin.SnapshotSha256;
                if (memoryResume.ExpectedMemorySnapshotSha256 is { } suppliedSnapshot)
                {
                    if (suppliedSnapshot.Length != 64 || !suppliedSnapshot.All(char.IsAsciiHexDigit) ||
                        expectedSnapshot is not null && !EqualDigest(expectedSnapshot, suppliedSnapshot))
                        throw new InvalidDataException("The selected memory snapshot pin conflicts with the approved request.");
                    expectedSnapshot = suppliedSnapshot;
                }
                RamBirPins inspectedBir = InspectRamBir(frozen, expectedSemanticSnapshotSha256: expectedSnapshot,
                    token: cancellationToken, requireBoundSnapshot:
                        portLineage || memoryResume.ExpectedMemorySnapshotSha256 is not null ? true : null)!;
                if (inspectedBir.SemanticSnapshotSha256 is not null)
                {
                    if (!inspectedBir.HasBoundSemanticSnapshot)
                        throw new InvalidDataException("A snapshot-bound RAM checkpoint requires an approved snapshot from its physical plan or ranked baseline.");
                    boundMemorySnapshot = inspectedBir.SemanticSnapshotSha256;
                    boundMemorySnapshotVersion = inspectedBir.SnapshotVersion;
                }
                if (memoryBir.RankedBaseline is { } baseline && !EqualDigest(inspectedBir.BoundarySha256, baseline.BirSha256))
                    throw new InvalidDataException("Ranked baseline differs from the pinned BIR.");
                if (memoryBir.PhysicalPlan is { } physical && !EqualDigest(physical.Metrics.BirSha256, inspectedBir.BoundarySha256))
                    throw new InvalidDataException("Selected physical plan belongs to a different BIR boundary.");
                memoryBir = memoryBir with { ResumeCheckpoint = new(actual.ToLowerInvariant(), frozen) };
            }
        }
        if (clockedProfile is not null && scheduled is not null)
            throw new InvalidDataException("A clocked transition cannot carry a scalar schedule.");
        if (scheduled is not null)
        {
            if (scheduled.Bytes.Length is < 1 or > 1024 * 1024)
                throw new InvalidDataException("Retained schedule exceeds the Core byte limit.");
            byte[] frozenSchedule = scheduled.Bytes.ToArray();
            string pin = Convert.ToHexString(SHA256.HashData(frozenSchedule)).ToLowerInvariant();
            if (!string.Equals(pin, scheduled.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Retained schedule differs from the selected input.");
            using JsonDocument scheduleDocument = JsonDocument.Parse(frozenSchedule, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
            if (scheduled.ScalarV2 && (scheduled.StopAfter is null || scheduled.Elastic is not null ||
                scheduled.TemporalEdges is not null || scheduled.CompareForwarding || scheduled.RetainSchedule ||
                scheduled.ResumeSchedule is not null || !profile.EnableStageCheckpoints))
                throw new InvalidDataException("Scalar v2 requires one fixed checkpoint stop.");
            if (scheduled.ScalarMappingV3 && scheduled.ScalarMappingV4 ||
                (scheduled.ScalarMappingV3 || scheduled.ScalarMappingV4) && (!scheduled.ScalarV2 ||
                scheduled.StopAfter is not (CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl)))
                throw new InvalidDataException("Choose one scalar mapping version with a fixed Schedule, HWIR or RTL checkpoint stop.");
            if (scheduled.FixedBindingV4 && (scheduled.StopAfter is not null || scheduled.ScalarV2 ||
                scheduled.Elastic is not null || scheduled.TemporalEdges is not null || scheduled.CompareForwarding ||
                scheduled.ScalarMappingV3 || scheduled.ScalarMappingV4 || scheduled.RetainSchedule || scheduled.ResumeSchedule is not null))
                throw new InvalidDataException("Published fixed bindings require one final fixed scheduled compilation.");
            if ((scheduled.Elastic?.ReplaySha256 is null) != (scheduled.ElasticReplay is null) ||
                (scheduled.ElasticReplay is null) != (scheduled.ElasticParent is null))
                throw new InvalidDataException("Elastic replay requires the approved entry and its exact RTL parent.");
            if (scheduled.ElasticReplay is { } replay)
            {
                if (scheduled.Elastic is not { Persistent: true } || scheduled.ResumeCheckpoint is not null ||
                    replay.Bytes.Length is < 1 or > MaximumStageCheckpointBytes)
                    throw new InvalidDataException("Choose exactly one bounded elastic replay entry.");
                byte[] entry = replay.Bytes.ToArray();
                CSharpHlsStageCheckpoint frozen = new CSharpHlsStageCheckpoint(replay.Sha256, entry);
                string parentPin = CSharpHlsElasticStore.ParentAddress(frozen, cancellationToken);
                if (replay.Sha256 != scheduled.Elastic.ReplaySha256 ||
                    scheduled.ElasticParent is not { Bytes.Length: > 0 and <= MaximumStageCheckpointBytes } parent ||
                    parent.Sha256 != parentPin)
                    throw new InvalidDataException("Elastic replay addresses do not match the selected checkpoint.");
                byte[] parentBytes = parent.Bytes.ToArray();
                if (Convert.ToHexStringLower(SHA256.HashData(parentBytes)) != parentPin)
                    throw new InvalidDataException("Elastic RTL parent digest mismatch.");
                scheduled = scheduled with { ElasticReplay = frozen, ElasticParent = new(parentPin, parentBytes) };
            }
            if (scheduled.Elastic is { } topology &&
                (scheduled.StopAfter != CSharpHlsStopStage.Rtl || !scheduled.EmitRtl ||
                 scheduled.CompareForwarding || scheduled.TemporalEdges is not null || scheduled.RetainSchedule ||
                 scheduled.ResumeSchedule is not null || (!topology.Persistent && scheduled.ResumeCheckpoint is not null) ||
                 topology.Persistent && !profile.EnableStageCheckpoints ||
                 topology.OutputStages is < 0 or > 16 || topology.WrapperModule is not { Length: > 0 and <= 128 } ||
                 !Regex.IsMatch(topology.WrapperModule, @"\A[A-Za-z_][A-Za-z0-9_]*\z") ||
                 scheduled.ResumeCheckpoint is null && scheduleDocument.RootElement.GetProperty("schema").GetString() != "circuitweave.retained-schedule/v1"))
                throw new InvalidDataException("Elastic requires fixed RTL, retained schedule or explicit v2 checkpoint, wrapper identifier and 0–16 output stages.");
            if (scheduled.TemporalTimeoutSeconds is int seconds &&
                (scheduled.TemporalEdges is null || seconds is < 1 or > 120))
                throw new InvalidDataException("A temporal host timeout must be between 1 and 120 seconds.");
            if (scheduled.TemporalEdges is { } bound)
            {
                if (bound is < 4 or > 18 || scheduled.StopAfter != CSharpHlsStopStage.Hwir || scheduled.EmitRtl ||
                    scheduled.CompareForwarding || scheduled.RetainSchedule || scheduled.ResumeSchedule is not null ||
                    scheduled.ResumeCheckpoint is not null || profile.EnableStageCheckpoints)
                    throw new InvalidDataException("Temporal exploration requires a scalar interface schedule and no stage store.");
                RequireScheduleConstraints(scheduleDocument.RootElement);
                JsonElement constraints = scheduleDocument.RootElement;
                if (constraints.GetProperty("periodPicoseconds").GetInt32() != 0 ||
                    constraints.GetProperty("timing").GetArrayLength() != 0 ||
                    constraints.GetProperty("resources").GetArrayLength() != 0 ||
                    constraints.TryGetProperty("additionalResults", out JsonElement extra) && extra.ValueKind != JsonValueKind.Null ||
                    constraints.TryGetProperty("dedicatedForwarding", out JsonElement forwarding) && forwarding.ValueKind != JsonValueKind.False)
                    throw new InvalidDataException("Temporal search requires interface-only constraints with zero period and empty timing/resources.");
            }
            if (!string.Equals(scheduleDocument.RootElement.GetProperty("requestSha256").GetString(),
                    requestSha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Retained schedule belongs to another request.");
            if (scheduled.StopAfter is { } stop && (!Enum.IsDefined(stop) || scheduled.EmitRtl != (stop == CSharpHlsStopStage.Rtl)))
                throw new InvalidDataException("Stage-only RTL intent is inconsistent.");
            if (scheduled.CompareForwarding && scheduled.StopAfter is not (CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl))
                throw new InvalidDataException("Comparison requires an HWIR or RTL stop.");
            if ((scheduled.RetainSchedule || scheduled.ResumeSchedule is not null) &&
                (scheduled.StopAfter is not (CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl) ||
                 scheduled.ResumeCheckpoint is not null || scheduled.CompareForwarding))
                throw new InvalidDataException("Use the schedule store with a single Schedule, HWIR or RTL stage run.");
            if (scheduled.ResumeSchedule is { } saved)
            {
                RequireScheduleConstraints(scheduleDocument.RootElement);
                if (saved.Bytes.Length is < 1 or > MaximumStoredScheduleBytes)
                    throw new InvalidDataException("Schedule entry exceeds the Core store limit.");
                byte[] retained = saved.Bytes.ToArray();
                string key = saved.StageKey.ToLowerInvariant();
                ReadStoredSchedule(retained, key);
                scheduled = scheduled with { ResumeSchedule = new(key, retained) };
            }
            if (scheduled.ResumeCheckpoint is { } resume)
            {
                if (!profile.EnableStageCheckpoints ||
                    (scheduled.StopAfter is not (CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl) &&
                     scheduled.StopAfter is not null && !scheduled.ScalarV2) ||
                    scheduled.CompareForwarding || resume.Bytes.Length is < 1 or > 64 * 1024 * 1024)
                    throw new InvalidDataException("Checkpoint resume requires a bounded Schedule, HWIR, RTL or publication run without comparison.");
                if (!(scheduled.ScalarV2 || scheduled.Elastic?.Persistent == true) ||
                    !scheduleDocument.RootElement.GetProperty("schema").ValueEquals("circuitweave.retained-schedule/v1"))
                    RequireScheduleConstraints(scheduleDocument.RootElement);
                byte[] resumeBytes = resume.Bytes.ToArray();
                string resumeSha = Convert.ToHexString(SHA256.HashData(resumeBytes));
                if (!EqualDigest(resumeSha, resume.Sha256))
                    throw new InvalidDataException("Retained stage checkpoint differs from its selected SHA-256.");
                scheduled = scheduled with { ResumeCheckpoint = new(resumeSha.ToLowerInvariant(), resumeBytes) };
            }
            scheduled = scheduled with { Bytes = frozenSchedule, Sha256 = pin };
        }
        cancellationToken.ThrowIfCancellationRequested();

        if (projectCaptureReceipt is not null)
        {
            CSharpHlsCaptureRuntimeSnapshot captureRuntime = await CaptureRuntimeSnapshotAsync(profile,
                cancellationToken).ConfigureAwait(false);
            if (!EqualDigest(captureRuntime.IdentitySha256, projectCaptureReceipt.CaptureRuntimeIdentitySha256))
                throw new InvalidDataException("Project capture receipt evaluator runtime identity differs from the current locked SDK closure.");
        }

        ValidateGeneratorAttestationTrust(profile, inspected.RequiresAttestation);
        CSharpHlsProducerRuntimeSnapshot producer = await CSharpHlsProducerRuntimeSnapshot.CaptureAsync(profile,
            cancellationToken).ConfigureAwait(false);
        YosysWslRuntimeSnapshot system = await YosysWslRuntimeSnapshot.CaptureAsync(systemProfile,
            cancellationToken).ConfigureAwait(false);
        CSharpHlsFirtoolRuntimeSnapshot firtoolRuntime = await CSharpHlsFirtoolRuntimeSnapshot.CaptureAsync(
            profile, cancellationToken).ConfigureAwait(false);
        string? projectCaptureReceiptSha = ValidateProjectCaptureReceipt(semanticRequest, profile,
            projectCaptureReceipt, producer.ImageIdentitySha256, producer.SourceSnapshotSha256,
            system.IdentitySha256, generatorRouteRun);
        string? generatorRouteReceiptSha = ValidateGeneratorRouteRun(semanticRequest, profile, producer,
            projectCaptureReceipt, generatorRouteRun);
        byte[]? inventory = generatorRouteRun?.RequestInventory;
        if (inspected.RequiresAttestation != (inventory is not null) ||
            inventory is { Length: < 2 or > 32 * 1024 * 1024 })
            throw new InvalidDataException("Generator admission requires the trusted route's frozen request inventory.");
        string? inventorySha = inventory is null ? null : Convert.ToHexStringLower(SHA256.HashData(inventory));
        await VerifyWslFirtoolRuntimeAsync(new BoundedProcessRunner(), profile, firtoolRuntime,
            cancellationToken).ConfigureAwait(false);
        string previewDigest = HashText(string.Join('\n', requestSha, producer.IdentitySha256,
            producer.ImageIdentitySha256, producer.SourceSnapshotSha256,
            system.IdentitySha256, firtoolRuntime.IdentitySha256, profile.Distribution,
            profile.GeneratorAttestationPublicKeySha256 ?? "", profile.GeneratorAttestationKeyId ?? "",
            projectCaptureReceiptSha ?? "",
            generatorRouteReceiptSha ?? "",
            WslCgroupProcessRunner.BoundaryDescription,
            "closed-fs-v1", "output-v1", "LegacyStrict"));
        previewDigest = HashText($"{previewDigest}\nsnapshot-addressed-transport-v1\n{profile.UseSnapshotAddressedTransport}");
        previewDigest = HashText($"{previewDigest}\nstage-checkpoints-v1\n{profile.EnableStageCheckpoints}");
        if (inventorySha is not null) previewDigest = HashText($"{previewDigest}\ngenerator-request-pins-v1\n{inventorySha}");
        if (profile.UseDeliveryPipe)
            previewDigest = HashText($"{previewDigest}\ncommitted-response-{(profile.UseStreamReceipt ? "pipe-v3" :
                profile.UseLivePublicationClaim ? "pipe-v2" : "pipe-v1")}");
        if (useProducerStructuralGraph)
        {
            string graphCapability = ramGraph ? StudioStructuralGraphCapability.RamFormatV2 :
                scheduledGraph ? StudioStructuralGraphCapability.ScheduledFormatV2 :
                StudioStructuralGraphCapability.FormatForSchema(profile.StudioGraphFormat!);
            string scope = ramGraph ? "FinalUnrankedRamPublication" :
                scheduledGraph ? "FinalScheduledFixedBindingsPublication" : "FinalUnscheduledScalarPublication";
            previewDigest = HashText($"{previewDigest}\n{graphCapability}\n{profile.StudioGraphFormat}\n{scope}");
        }
        if (scheduled is not null)
            previewDigest = HashText($"{previewDigest}\nschedule-v1\n{scheduled.Sha256}\n{scheduled.EmitRtl}");
        if (scheduled?.ResumeCheckpoint is { } resumeCheckpoint)
            previewDigest = HashText($"{previewDigest}\nresume-stage-v1\n{resumeCheckpoint.Sha256}");
        if (memoryBir is not null)
        {
            previewDigest = HashText($"{previewDigest}\nmemory-bir-stage-v1\n{memoryBir.StopAfterBir}");
            previewDigest = HashText($"{previewDigest}\nram-allocation-v1\n{memoryBir.SharedOpcode ?? "dedicated"}");
            if (memoryBir.Intent is { } explicitIntent)
            {
                StudioRamStructuralCapabilities contract = StudioRamStructuralCapabilities.ForFormat(profile.RamStructuralFormat is StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2
                    ? "ram-structural-v3" : profile.RamStructuralFormat);
                if (profile.RamStructuralFormat == "ram-structural-v4")
                    previewDigest = HashText($"{previewDigest}\nram-structural-v4\ncircuitweave.ram-structural-capabilities/v4");
                if (profile.RamStructuralFormat == StudioRamStructuralV5.Format)
                    previewDigest = HashText($"{previewDigest}\n{StudioRamStructuralV5.Format}\n{StudioRamStructuralV5.CapabilitySchema}");
                if (profile.RamStructuralFormat == StudioRamFoldedSearchV1.Format)
                    previewDigest = HashText($"{previewDigest}\n{StudioRamFoldedSearchV1.Format}\ncircuitweave.ram-folded-search-capabilities/v1");
                if (profile.RamStructuralFormat == StudioRamFoldedSearchV1.FormatV2)
                    previewDigest = HashText($"{previewDigest}\n{StudioRamFoldedSearchV1.FormatV2}\ncircuitweave.ram-folded-search-capabilities/v2");
                previewDigest = HashText($"{previewDigest}\n{contract.ResultFormat}\n{contract.ContractSha256()}\n{explicitIntent.Argument()}\n{explicitIntent.Budget?.Argument() ?? "unbounded"}\n{explicitIntent.MaximumEnabledEdges}\n{explicitIntent.MaximumInitiationInterval}\n{memoryBir.SearchTimeBudget?.Ticks}");
                if (profile.UseInterruptedRamPrefix)
                {
                    string prefixContract = profile.RamStructuralFormat is StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.FormatV2
                        ? StudioRamSearchPrefixV1.CapabilitySchemaV2 : "ram-interrupted-prefix-v1";
                    previewDigest = HashText($"{previewDigest}\n{prefixContract}\n{GetInterruptedRamPrefixBudgetMs(memoryBir.SearchTimeBudget ?? TimeSpan.FromSeconds(300))}");
                }
                previewDigest = HashText($"{previewDigest}\nram-parent-intent/v1\n{explicitIntent.IntentSha256()}");
            }
            if (memoryBir.Search is { } ranges)
            {
                StudioRamStructuralCapabilities contract = StudioRamStructuralCapabilities.ForFormat(profile.RamStructuralFormat);
                previewDigest = HashText($"{previewDigest}\n{contract.ResultFormat}\n{contract.ContractSha256()}\n{ranges.Argument()}\n{memoryBir.Budget?.Argument() ?? "unbounded"}");
            }
            if (memoryBir.PhysicalPlan is { } plan)
            {
                if (memoryBir.Search is not null || memoryBir.Intent is not null || memoryBir.StopAfterBir || memoryBir.RetainBir ||
                    memoryBir.ResumeCheckpoint is not { } resume ||
                    !EqualDigest(resume.Sha256, plan.BirCheckpointSha256) || memoryBir.SharedOpcode != plan.Metrics.SharedOpcode ||
                    !EqualDigest(requestSha, plan.RequestSha256) ||
                    memoryBir.SelectedPlan is { } selected && (memoryBir.SavedPlan is not null ||
                        (profile.RamStructuralFormat is StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2 ? "ram-structural-v3" : profile.RamStructuralFormat) != selected.Contract.ResultFormat) ||
                    !EqualDigest(producer.ImageIdentitySha256, plan.Image) ||
                    !EqualDigest(producer.SourceSnapshotSha256, plan.Source) ||
                    producer.IdentitySha256 != plan.Runtime || system.IdentitySha256 != plan.SystemRuntime ||
                    firtoolRuntime.IdentitySha256 != plan.FirtoolRuntime)
                    throw new InvalidDataException("Selected plan requires the original BIR, request, policy and runtime. Start a compatible fresh search.");
                if (plan.PublicationFormat is not ("compilation-v1" or "ram-compilation-v2") ||
                    plan.PublicationFormat == "ram-compilation-v2" &&
                    (plan.Selection is null || plan.Selection != plan.Metrics.SharedOpcode || StudioRamStagedPolicy.Parse(plan.Selection) is null))
                    throw new InvalidDataException("Invalid retained RAM publication route.");
                string origin = memoryBir.Writeback?.FoldedReportSha256 is not null
                    ? memoryBir.CatalogComparison?.Report?.Format ?? throw new InvalidDataException("Missing folded report format.")
                    : memoryBir.SelectedPlan?.Contract.ContractSha256() ?? "saved-publication";
                if (memoryBir.StructuralIdentity is { } identity)
                    previewDigest = HashText($"{previewDigest}\n{StudioRamStructuralV5.ResultSchema}\n{identity.ScheduleSha256}\n{identity.RtlSha256}");
                if (memoryBir.SelectedPlan is { RankedReportSha256: { } report, RankedRtlSha256: { } rtl })
                    previewDigest = HashText($"{previewDigest}\nram-ranked-v1\n{report}\n{rtl}");
                if (memoryBir.PublishRanking)
                    previewDigest = HashText($"{previewDigest}\n{StudioRankedPublication.Format}\n{memoryBir.RankedReportSha256}");
                if (memoryBir.PublishCandidateReviewPin)
                    previewDigest = HashText($"{previewDigest}\ncircuitweave.ram-candidate-review-pin/v1");
                if (memoryBir.SavedPlan?.SavedRtlSha256 is { } savedRtl)
                    previewDigest = HashText($"{previewDigest}\nsaved-rtl\n{savedRtl}");
                if (memoryBir.CatalogComparison is { } comparison)
                {
                    if (comparison.Comparison.Rows is not [var comparisonRow] ||
                        comparisonRow.ConstraintsSha256 != comparison.ApprovedConstraintsSha256)
                        throw new InvalidDataException("Selected RAM comparison differs from the approved constraints.");
                    previewDigest = HashText($"{previewDigest}\n{comparison.Comparison.Schema}\n{comparison.ApprovedConstraintsSha256}");
                    if (comparison.Report is { } sourceReport)
                        previewDigest = HashText($"{previewDigest}\n{sourceReport.Format}\n{sourceReport.Sha256}");
                }
                if (memoryBir.CatalogPortMapping is { } portMapping)
                {
                    portMapping.ValidateIdentity(requestSha.ToLowerInvariant(), plan.SnapshotSha256,
                        new StudioRamPhysicalPins(plan.Selection ?? throw new InvalidDataException("Missing RAM selection."),
                            plan.Metrics.BirSha256, plan.BirCheckpointSha256, plan.ArchitectureCheckpointSha256,
                            plan.HwirCheckpointSha256, plan.HwirSha256));
                    previewDigest = HashText($"{previewDigest}\nretained-ram-port-mapping-v1\n{portMapping.ParentIntentSha256}\n{portMapping.ReportSha256}\n{portMapping.MappingSha256}");
                }
                if (memoryBir.Writeback?.FoldedReportSha256 is { } foldedReport)
                {
                    bool matchingOrigin = foldedReport == plan.OriginSha256 ||
                        memoryBir.CatalogComparison?.Report is { Format: StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2 } retainedReport &&
                        retainedReport.Sha256 == foldedReport;
                    if (!matchingOrigin || memoryBir.Writeback.ApprovedMemoryMappingSha256 is null)
                        throw new InvalidDataException("Folded replay differs from the selected report.");
                    previewDigest = HashText($"{previewDigest}\n{memoryBir.CatalogComparison!.Report!.Format}\n{foldedReport}");
                }
                previewDigest = HashText($"{previewDigest}\n{plan.PublicationFormat}\n{plan.Selection}\n{origin}\n{plan.OriginSha256}\n{plan.SnapshotSha256}\n{plan.Metrics.BirSha256}\n{plan.ArchitectureCheckpointSha256}\n{plan.HwirCheckpointSha256}\n{plan.HwirSha256}");
            }
            if (memoryBir.RetainBir)
                previewDigest = HashText($"{previewDigest}\nretain-memory-bir-v1");
            if (memoryBir.ResumeCheckpoint is { } memoryResume)
                previewDigest = HashText($"{previewDigest}\nresume-memory-bir-v1\n{memoryResume.Sha256}");
            if (boundMemorySnapshot is not null)
                previewDigest = HashText($"{previewDigest}\nmemory-bir-snapshot-{boundMemorySnapshotVersion}\n{boundMemorySnapshot}");
            else if (memoryBir.CaptureFrontendPinnedCheckpoint)
                previewDigest = HashText($"{previewDigest}\nmemory-bir-snapshot-v2\nfresh");
            if (memoryBir.Writeback is { } writeback)
            {
                if (writeback.PublishFoldedRtl)
                    previewDigest = HashText($"{previewDigest}\n{FoldedPublicationFormat}\nrequire-missing-manifest");
                previewDigest = HashText($"{previewDigest}\n{writeback.Format}\n{writeback.Stop}\n{writeback.CertificateSha256}");
                if (writeback.HwirSha256 is { } hwir)
                    previewDigest = HashText($"{previewDigest}\nram-writeback-replay-hwir-{writeback.ReplayHwirVersion}\n{hwir}");
                if (writeback.ApprovedMemoryMappingSha256 is { } mapping)
                    previewDigest = HashText($"{previewDigest}\n{writeback.Format}-replay-mapping-pin\n{mapping}");
            }
        }
        if (scheduled?.ElasticParent is { } parentEntry)
            previewDigest = HashText($"{previewDigest}\nelastic-rtl-parent\n{parentEntry.Sha256}");
        if (scheduled?.RetainSchedule == true)
            previewDigest = HashText($"{previewDigest}\nschedule-store-v1");
        if (scheduled?.ResumeSchedule is { } resumeSchedule)
            previewDigest = HashText($"{previewDigest}\nresume-schedule-v1\n{resumeSchedule.StageKey}\n{Convert.ToHexStringLower(SHA256.HashData(resumeSchedule.Bytes.Span))}");
        if (clockedProfile is not null)
            previewDigest = HashText($"{previewDigest}\n{clockedProfile}\ncompilation-v1\nCandidateOnly");
        if (scheduled?.CompareForwarding == true) previewDigest = HashText($"{previewDigest}\ncompare-forwarding\nboth");
        if (scheduled?.Elastic is { } elastic)
            previewDigest = HashText(FormattableString.Invariant($"{previewDigest}\nelastic-v{(elastic.Persistent ? 2 : 1)}\n{elastic.WrapperModule}\n{elastic.OutputStages}\n{elastic.ReplaySha256}"));
        if (scheduled?.ScalarV2 == true)
            previewDigest = HashText($"{previewDigest}\n{scheduled.ScalarStageFormat}");
        if (scheduled?.FixedBindingV4 == true)
            previewDigest = HashText($"{previewDigest}\ncircuitweave.fixed-bindings/v4\nfinal-publication");
        if (scheduled?.StopAfter is { } stopAfter) previewDigest = HashText($"{previewDigest}\nstop-after\n{stopAfter}");
        cancellationToken.ThrowIfCancellationRequested();
        if (scheduled?.TemporalEdges is { } edges)
            previewDigest = HashText($"{previewDigest}\ntemporal-structural-v1\n{edges}\n{scheduled.TemporalTimeoutSeconds ?? 120}");
        if (memoryBir?.RankedBaseline is { } rankedOrigin)
        {
            if (rankedOrigin.RuntimeIdentitySha256 != producer.IdentitySha256 || rankedOrigin.SystemRuntime != system.IdentitySha256 ||
                rankedOrigin.FirtoolRuntime != firtoolRuntime.IdentitySha256 || rankedOrigin.ProducerImageSha256 != producer.ImageIdentitySha256 ||
                rankedOrigin.ProducerSourceSnapshotSha256 != producer.SourceSnapshotSha256)
                throw new InvalidDataException("Ranked search requires the original structural runtime.");
            previewDigest = HashText($"{previewDigest}\nram-ranked-v1\n{memoryBir.RankedPriorities}\n{rankedOrigin.SnapshotSha256}\n{rankedOrigin.StdoutSha256}");
        }
        DirectoryInfo stage = PrivateWindowsToolStage.CreateOwned("cw-csharp-hls-");
        return new CSharpHlsProducerRunPreview(stage.FullName, frozenRequest, requestSha, profile,
            producer.IdentitySha256, producer.ImageIdentitySha256, producer.SourceSnapshotSha256,
            systemProfile, system.IdentitySha256,
            firtoolRuntime.IdentitySha256, previewDigest, projectCaptureReceipt,
            projectCaptureReceiptSha, generatorRouteRun?.Receipt, generatorRouteReceiptSha,
            generatorRouteRun?.ReceiptBytes.ToArray()) { Schedule = scheduled, MemoryBir = memoryBir,
                GeneratorRequestInventory = inventory, GeneratorRequestInventorySha256 = inventorySha,
                ResumeCheckpoint = memoryBir?.ResumeCheckpoint ?? scheduled?.ResumeCheckpoint,
                BoundMemorySnapshotSha256 = boundMemorySnapshot,
                BoundMemorySnapshotVersion = boundMemorySnapshotVersion,
                IsDirectPacked = directPacked, ClockedProfile = clockedProfile,
                UsesProducerStructuralGraph = useProducerStructuralGraph, UsesRamStructuralGraph = ramGraph };
    }

    /// <summary>Creates the semantic request with the locked Core bundle before the normal preview/approval flow.</summary>
    public static async Task<CSharpHlsProducerRunPreview> PrepareFromCaptureAsync(
        CSharpHlsProducerRuntimeProfile profile, YosysWslRuntimeProfile systemProfile,
        ReadOnlyMemory<byte> captureBytes, string expectedCaptureSha256,
        ReadOnlyMemory<byte> semanticContextBytes, CancellationToken cancellationToken = default,
        CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt = null, CSharpHlsScheduledInput? scheduled = null,
        StudioCSharpHlsValidationMode? requestedMode = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(systemProfile);
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The pinned Core C# HLS host currently supports Windows x64 to WSL x64 only.");
        if (captureBytes.Length is < 1 or > MaximumRequestBytes || semanticContextBytes.Length is < 1 or > MaximumSemanticContextBytes ||
            expectedCaptureSha256 is not { Length: 64 } || !expectedCaptureSha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Capture, semantic context or external capture SHA is outside its bound.");
        byte[] frozenCapture = captureBytes.ToArray();
        byte[] frozenSemanticContext = semanticContextBytes.ToArray();
        if (!EqualDigest(Convert.ToHexString(SHA256.HashData(frozenCapture)), expectedCaptureSha256))
            throw new InvalidDataException("Capture bytes do not match the external capture SHA-256 pin.");
        ValidateCaptureSemanticContext(frozenCapture, frozenSemanticContext);
        if (!string.Equals(profile.Distribution, systemProfile.Distribution, StringComparison.Ordinal))
            throw new InvalidDataException("Core producer and WSL host runtime distributions differ.");

        CSharpHlsProducerRuntimeSnapshot producer = await CSharpHlsProducerRuntimeSnapshot.CaptureAsync(profile,
            cancellationToken).ConfigureAwait(false);
        YosysWslRuntimeSnapshot system = await YosysWslRuntimeSnapshot.CaptureAsync(systemProfile,
            cancellationToken).ConfigureAwait(false);
        CSharpHlsFirtoolRuntimeSnapshot firtoolRuntime = await CSharpHlsFirtoolRuntimeSnapshot.CaptureAsync(
            profile, cancellationToken).ConfigureAwait(false);
        await VerifyWslFirtoolRuntimeAsync(new BoundedProcessRunner(), profile, firtoolRuntime,
            cancellationToken).ConfigureAwait(false);
        DirectoryInfo stage = PrivateWindowsToolStage.CreateOwned("cw-csharp-hls-request-");
        string stageRoot = stage.FullName;
        bool cleanupConfirmed = true;
        List<PinnedRuntimeLease> leases = new();
        try
        {
            string runtimeRoot = Path.Combine(stageRoot, "runtime");
            string coreRoot = Path.Combine(runtimeRoot, "core");
            string inputRoot = Path.Combine(stageRoot, "input");
            string outputRoot = Path.Combine(stageRoot, "output");
            using SafeFileHandle stageOwner = PinnedRuntimeLease.HoldStageRoot(stageRoot);
            using SafeFileHandle inputOwner = PrivateWindowsToolStage.CreateCatalogStage(stageOwner, inputRoot);
            Directory.CreateDirectory(coreRoot);
            Directory.CreateDirectory(outputRoot);
            await CopyPinnedFilesAsync(profile.RuntimeDirectory, coreRoot, producer.Files, cancellationToken)
                .ConfigureAwait(false);
            await CopyHashPinnedFilesAsync(system.RuntimeDirectory, runtimeRoot, system.FileSha256,
                YosysWslRuntimeSnapshot.MaximumFileBytes, cancellationToken).ConfigureAwait(false);
            SortedDictionary<string, string> runtimePins = new(StringComparer.Ordinal);
            foreach ((string relative, string sha) in system.FileSha256) runtimePins.Add(relative, sha);
            SortedDictionary<string, (long Bytes, string Sha256)> additionalFirtoolFiles = new(StringComparer.Ordinal);
            if (profile.BindDataLauncherPath is not { Length: > 0 } launcherPath ||
                profile.BindDataLauncherSha256 is not { Length: 64 } launcherSha ||
                Path.GetFileName(launcherPath) != "cw-run-nobody-bind-data")
                throw new InvalidDataException("Pinned bind-data launcher path and SHA are required.");
            string stagedLauncherDirectory = Path.Combine(runtimeRoot, "host");
            Directory.CreateDirectory(stagedLauncherDirectory);
            FileInfo launcherInfo = new(launcherPath);
            if (launcherInfo.Length is < 1 or > 1024 * 1024)
                throw new InvalidDataException("Pinned bind-data launcher exceeds its 1 MiB bound.");
            SortedDictionary<string, (long Bytes, string Sha256)> launcherPin = new(StringComparer.Ordinal)
            {
                ["cw-run-nobody-bind-data"] = (launcherInfo.Length, launcherSha.ToUpperInvariant())
            };
            await CopyPinnedFilesAsync(Path.GetDirectoryName(launcherPath)!, stagedLauncherDirectory,
                launcherPin, cancellationToken).ConfigureAwait(false);
            runtimePins.Add("host/cw-run-nobody-bind-data", launcherSha.ToUpperInvariant());
            foreach ((string relative, (long bytes, string sha)) in firtoolRuntime.Files)
            {
                if (runtimePins.TryGetValue(relative, out string? existingSha))
                {
                    if (!EqualDigest(existingSha, sha))
                        throw new InvalidDataException("WSL system and firtool runtime locks conflict at " + relative + ".");
                }
                else
                {
                    runtimePins.Add(relative, sha);
                    additionalFirtoolFiles.Add(relative, (bytes, sha));
                }
            }
            if (additionalFirtoolFiles.Count > 0)
                await CopyPinnedFilesAsync(firtoolRuntime.RuntimeDirectory, runtimeRoot, additionalFirtoolFiles,
                    cancellationToken).ConfigureAwait(false);

            string capturePath = Path.Combine(inputRoot, "capture.json");
            string contextPath = Path.Combine(inputRoot, "semantic-context-v1.json");
            string outputPath = Path.Combine(outputRoot, "request.json");
            await File.WriteAllBytesAsync(capturePath, frozenCapture, cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(contextPath, frozenSemanticContext, cancellationToken).ConfigureAwait(false);
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, coreRoot,
                producer.Files.ToDictionary(pair => pair.Key, pair => pair.Value.Sha256, StringComparer.Ordinal),
                cancellationToken).ConfigureAwait(false));
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, runtimeRoot,
                runtimePins, cancellationToken).ConfigureAwait(false));
            await using FileStream captureLease = OpenReadLease(capturePath);
            await using FileStream contextLease = OpenReadLease(contextPath);
            if (!EqualDigest(Convert.ToHexString(await SHA256.HashDataAsync(captureLease, cancellationToken)
                    .ConfigureAwait(false)), expectedCaptureSha256))
                throw new InvalidDataException("Staged capture differs from its external SHA-256 pin.");

            if (contextLease.Length != frozenSemanticContext.Length ||
                !EqualDigest(Convert.ToHexString(await SHA256.HashDataAsync(contextLease, cancellationToken)
                    .ConfigureAwait(false)), Convert.ToHexString(SHA256.HashData(frozenSemanticContext))))
                throw new InvalidDataException("Staged semantic context differs from the validated bytes.");

            string wslStage = ToWslPath(stageRoot);
            string systemWsl = wslStage + "/runtime";
            string inputWsl = wslStage + "/input";
            string outputWsl = wslStage + "/output";
            string cgroupLoader = systemWsl + "/" + LoaderRelative;
            string cgroupLibrary = systemWsl + "/" + LibraryRelative;
            string bwrap = systemWsl + "/usr/bin/bwrap";
            string guestLibrary = "/runtime/" + LibraryRelative;
            string[] firtoolLibraryDirectories = firtoolRuntime.Files.Keys
                .Where(path => Regex.IsMatch(path[(path.LastIndexOf('/') + 1)..],
                    @"\A.+\.so(?:\.[0-9]+)*\z", RegexOptions.CultureInvariant))
                .Select(path => "/" + path[..path.LastIndexOf('/')])
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            string firtoolLibraryPath = string.Join(':', firtoolLibraryDirectories
                .Prepend(guestLibrary).Prepend("/usr/lib/x86_64-linux-gnu"));
            string guestCli = "/runtime/core/" + Entrypoint;
            List<string> guestArgs =
            [
                cgroupLoader, "--library-path", cgroupLibrary, bwrap,
                "--unshare-user", "--uid", "0", "--gid", "0", "--unshare-all",
                "--as-pid-1", "--die-with-parent", "--cap-drop", "ALL",
                "--tmpfs", "/", "--dir", "/runtime", "--dir", "/input", "--dir", "/output",
                "--dir", "/usr", "--dir", "/usr/lib", "--dir", "/usr/lib/x86_64-linux-gnu",
                "--dir", "/lib64", "--dir", "/tmp", "--size", "67108864", "--tmpfs", "/tmp",
                "--chmod", "1777", "/tmp", "--proc", "/proc", "--dev", "/dev",
                "--ro-bind", systemWsl, "/runtime",
                "--ro-bind", systemWsl + "/" + LoaderRelative, "/lib64/ld-linux-x86-64.so.2",
                "--ro-bind", inputWsl, "/input", "--bind", outputWsl, "/output",
                "--setenv", "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "1",
                "--setenv", "LD_LIBRARY_PATH", firtoolLibraryPath,
                "--setenv", "HOME", "/tmp", "--setenv", "TMPDIR", "/tmp",
                "--setenv", "PATH", "/runtime/core", "--chdir", "/tmp",
                guestCli, "csharp-hls", "request-from-capture",
                "--capture", "/input/capture.json", "--capture-sha256", expectedCaptureSha256.ToLowerInvariant(),
                "--context", "/input/semantic-context-v1.json", "--output", "/output/request.json"
            ];
            string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
                throw new InvalidDataException("Windows system root is unavailable.");
            string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
            SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
            Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
            {
                ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32")
            };
            void CheckRuntimeTree()
            {
                PinnedRuntimeLease.RequireExactTree(runtimeRoot,
                    runtimePins.Keys.Concat(producer.Files.Keys.Select(key => "core/" + key)), 65_536, cancellationToken);
                PinnedRuntimeLease.RequireExactTree(inputRoot, ["capture.json", "semantic-context-v1.json"], 2,
                    cancellationToken);
            }
            CheckRuntimeTree();
            ToolProcessResult process = await WslCgroupProcessRunner.RunAsync(
                new BoundedProcessRunner(), wslExe, profile.Distribution, systemWsl,
                cgroupLoader, cgroupLibrary, systemWsl + "/usr/bin/dash", guestArgs, stageRoot,
                environment, MaximumOutputBytesPerStream, TimeSpan.FromMinutes(2), cancellationToken,
                memoryLimitBytes: 1024L * 1024 * 1024,
                shellLoaderWsl: "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
                shellLibraryWsl: "/usr/lib/x86_64-linux-gnu",
                readOnlyBindDataSources: ExpandFirtoolBindDataSources(firtoolRuntime.Files),
                unprivilegedLauncherWsl: systemWsl + "/host/cw-run-nobody-bind-data",
                runtimeExecutablePaths: YosysWslRuntimeSnapshot.ExecutableFileKeys.Concat(new[]
                {
                    "core/" + Entrypoint, "host/cw-run-nobody-bind-data", profile.FirtoolWslPath.TrimStart('/')
                }).ToArray(), shellDashWsl: "/usr/bin/dash").ConfigureAwait(false);
            CheckRuntimeTree();
            cancellationToken.ThrowIfCancellationRequested();
            if (process.OutputTruncated)
                throw new InvalidDataException("Core semantic request factory exceeded the bounded output capture limit.");
            if (process.ExitCode != 0)
            {
                if (process.ExitCode == 2) ThrowIfCoreRefusal(process.StandardError);
                if (process.ExitCode == 130)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.Cancelled, "Core semantic request cancelled.");
                string diagnostic = (process.StderrText + " " + process.StdoutText).Trim();
                if (diagnostic.Length > 768) diagnostic = diagnostic[..768];
                throw new InvalidDataException("Core semantic request factory refused the capture (exit " +
                    process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + "): " + diagnostic);
            }
            using JsonDocument response = JsonDocument.Parse(process.StandardOutput, new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            JsonElement root = response.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 5 ||
                !root.TryGetProperty("output", out JsonElement output) || output.GetString() != "/output/request.json" ||
                !root.TryGetProperty("schemaVersion", out JsonElement schema) || schema.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("status", out JsonElement status) || status.GetString() != "Ready" || !root.TryGetProperty("code", out JsonElement code) ||
                code.GetString() != "CWHLS2000" || !root.TryGetProperty("requestSha256", out JsonElement shaValue) ||
                shaValue.ValueKind != JsonValueKind.String || shaValue.GetString() is not { Length: 64 } requestSha ||
                !requestSha.All(Uri.IsHexDigit))
                throw new InvalidDataException("Core semantic request factory did not return a bounded ready receipt.");
            byte[] requestBytes = await ReadBoundedFileAsync(outputPath, MaximumRequestBytes, cancellationToken).ConfigureAwait(false);
            if (!EqualDigest(Convert.ToHexString(SHA256.HashData(requestBytes)), requestSha))
                throw new InvalidDataException("Core semantic request bytes do not match the factory's returned SHA-256.");
            Utf8JsonReader header = new Utf8JsonReader(requestBytes);
            if (!header.Read() || header.TokenType != JsonTokenType.StartObject || !header.Read() ||
                !header.ValueTextEquals("schemaVersion") || !header.Read() || !header.ValueTextEquals(schema.GetString()!))
                throw new InvalidDataException("Semantic request schema differs from its factory receipt.");
            CSharpHlsProducerRuntimeSnapshot producerAfter = await CSharpHlsProducerRuntimeSnapshot.CaptureAsync(profile,
                cancellationToken).ConfigureAwait(false);
            YosysWslRuntimeSnapshot systemAfter = await YosysWslRuntimeSnapshot.CaptureAsync(systemProfile,
                cancellationToken).ConfigureAwait(false);
            CSharpHlsFirtoolRuntimeSnapshot firtoolAfter = await CSharpHlsFirtoolRuntimeSnapshot.CaptureAsync(
                profile, cancellationToken).ConfigureAwait(false);
            if (!EqualDigest(producer.IdentitySha256, producerAfter.IdentitySha256) ||
                !EqualDigest(producer.SourceSnapshotSha256, producerAfter.SourceSnapshotSha256) ||
                !EqualDigest(system.IdentitySha256, systemAfter.IdentitySha256) ||
                !EqualDigest(firtoolRuntime.IdentitySha256, firtoolAfter.IdentitySha256))
                throw new InvalidDataException("STALE: Core, host, or firtool runtime changed while creating the semantic request.");
            return await PrepareFrozenAsync(profile, systemProfile, requestBytes, cancellationToken,
                projectCaptureReceipt, null, scheduled, null, expectedCaptureSha256, requestedMode: requestedMode).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is WslCleanupUnconfirmedException or ToolCleanupUnconfirmedException)
        {
            cleanupConfirmed = false;
            throw;
        }
        finally
        {
            await PrivateWindowsToolStage.ReleaseStageAsync(stageRoot, cleanupConfirmed, leases).ConfigureAwait(false);
        }
    }

    public static void ValidateCaptureSemanticContext(ReadOnlyMemory<byte> captureBytes,
        ReadOnlyMemory<byte> semanticContextBytes)
    {
        using JsonDocument capture = JsonDocument.Parse(captureBytes,
            new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        using JsonDocument context = JsonDocument.Parse(semanticContextBytes,
            new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement captureRoot = capture.RootElement;
        JsonElement contextRoot = context.RootElement;

        static string RequiredString(JsonElement owner, string property, string description)
        {
            if (owner.ValueKind != JsonValueKind.Object || !owner.TryGetProperty(property, out JsonElement value) ||
                value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                throw new InvalidDataException(description + " is missing a valid '" + property + "' field.");
            return value.GetString()!;
        }

        int captureVersion = ReadCaptureVersion(captureRoot);
        if (RequiredString(captureRoot, "status", "Core project capture") != "CapturedSdkEvaluatedCompileItems" ||
            RequiredString(captureRoot, "coverage", "Core project capture") != "ProjectEvaluated")
            throw new InvalidDataException("Core request factory input must be a ProjectEvaluated SDK project capture.");

        if (RequiredString(contextRoot, "schemaVersion", "Core semantic context") !=
            "circuitweave.csharp-hls-semantic-context/v1")
            throw new InvalidDataException("Core request factory input must use semantic-context v1.");
        string captureConfiguration = RequiredString(captureRoot, "configuration", "Core project capture");
        string contextConfiguration = RequiredString(contextRoot, "configuration", "Core semantic context");
        if (captureConfiguration is not ("Debug" or "Release") || contextConfiguration != captureConfiguration)
            throw new InvalidDataException("Core semantic context configuration must match the evaluated capture configuration.");

        if (!captureRoot.TryGetProperty("snapshot", out JsonElement snapshot) || snapshot.ValueKind != JsonValueKind.Object ||
            RequiredString(snapshot, "coverage", "Core capture snapshot") != "ProjectEvaluated")
            throw new InvalidDataException("Core project capture snapshot coverage is inconsistent.");
        ValidateCaptureVersionedProfiles(captureRoot, snapshot, captureVersion);
        if (captureVersion >= 9)
            ValidateProjectNodeTfmsAndEdges(snapshot, depth: 0);
    }

    internal static string? ValidateProjectCaptureReceipt(ReadOnlySpan<byte> requestBytes,
        CSharpHlsProducerRuntimeProfile profile, CSharpHlsProjectCaptureHostReceipt? receipt,
        string producerImageSha256, string producerSourceSnapshotSha256,
        string systemRuntimeIdentitySha256, CSharpHlsGeneratorRouteRun? generatorRouteRun = null)
    {
        if (receipt is null) return null;
        static bool IsDigest(string value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
        static string? Field(JsonElement element, string name) => element.TryGetProperty(name, out JsonElement value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        using JsonDocument requestDocument = JsonDocument.Parse(requestBytes.ToArray());
        JsonElement request = requestDocument.RootElement;
        string? captureSha = Field(request, "captureSha256");
        bool relativePathSafe = !string.IsNullOrWhiteSpace(receipt.ProjectRelativePath) &&
            !Path.IsPathRooted(receipt.ProjectRelativePath) &&
            receipt.ProjectRelativePath.Replace('\\', '/').Split('/').All(part => part is not ("" or "." or ".."));
        bool sourceRootSafe = !string.IsNullOrWhiteSpace(receipt.ProjectSourceRoot) &&
            Path.IsPathFullyQualified(receipt.ProjectSourceRoot) &&
            !receipt.ProjectSourceRoot.Contains('\0') && receipt.ProjectSourceRoot.Length <= 4096;
        if (receipt.Schema != "circuitweave.studio.csharp-hls-project-capture-host-receipt/v1" ||
            receipt.ExitCode != 0 || receipt.CaptureBytes < 1 || receipt.ProjectInputBytes < 1 ||
            receipt.ProjectInputFileCount is < 1 or > 2048 || receipt.CapturedSourceCount < 1 ||
            receipt.MetadataReferenceCount < 1 || !IsDigest(receipt.CaptureSha256) ||
            !IsDigest(receipt.ProjectTreeSha256) || !IsDigest(receipt.CaptureRuntimeIdentitySha256) ||
            !IsDigest(receipt.ProducerImageSha256) || !IsDigest(receipt.ProducerSourceSnapshotSha256) ||
            !IsDigest(receipt.SystemRuntimeIdentitySha256) || !IsDigest(receipt.StandardOutputSha256) ||
            !IsDigest(receipt.StandardErrorSha256) || !IsDigest(captureSha ?? "") ||
            (generatorRouteRun is null && !EqualDigest(receipt.CaptureSha256, captureSha!)) ||
            (generatorRouteRun is not null &&
                (!EqualDigest(receipt.CaptureSha256, generatorRouteRun.Receipt.CaptureSha256) ||
                 !EqualDigest(generatorRouteRun.Receipt.AttachedCaptureSha256, captureSha!))) ||
            !EqualDigest(receipt.ProducerImageSha256, producerImageSha256) ||
            !EqualDigest(receipt.ProducerSourceSnapshotSha256, producerSourceSnapshotSha256) ||
            !EqualDigest(receipt.ProducerSourceSnapshotSha256, profile.SourceSnapshotSha256 ?? "") ||
            !EqualDigest(receipt.SystemRuntimeIdentitySha256, systemRuntimeIdentitySha256) ||
            Field(request, "configuration") != receipt.Configuration ||
            !request.TryGetProperty("snapshot", out JsonElement snapshot) ||
            Field(snapshot, "targetFramework") != receipt.TargetFramework || !relativePathSafe || !sourceRootSafe ||
            string.IsNullOrEmpty(receipt.Boundary) || receipt.Boundary.Length > 1024 ||
            string.IsNullOrEmpty(receipt.ApprovalNonce) || receipt.ApprovalNonce.Length > 128)
            throw new InvalidDataException("Project capture host receipt does not bind the request and exact capture/runtime identities.");
        byte[] receiptBytes = JsonSerializer.SerializeToUtf8Bytes(receipt, new JsonSerializerOptions
        { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
        if (receiptBytes.Length > 64 * 1024)
            throw new InvalidDataException("Project capture host receipt exceeds its 64 KiB bound.");
        return Convert.ToHexString(SHA256.HashData(receiptBytes)).ToLowerInvariant();
    }

    private static string? ValidateGeneratorRouteRun(ReadOnlySpan<byte> requestBytes,
        CSharpHlsProducerRuntimeProfile profile, CSharpHlsProducerRuntimeSnapshot producer,
        CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt, CSharpHlsGeneratorRouteRun? route)
    {
        if (route is null) return null;
        // A Studio project-capture receipt is optional for an externally pinned capture.
        // The route host creates this run only after binding the exact input bytes/SHA;
        // when a project receipt exists, also require its capture identity to agree.
        if (route.ReceiptBytes.Length is < 1 or > CSharpHlsGeneratorRouteHost.MaximumReceiptBytes ||
            !Regex.IsMatch(route.ReceiptSha256, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
            !EqualDigest(Convert.ToHexString(SHA256.HashData(route.ReceiptBytes)), route.ReceiptSha256) ||
            !EqualDigest(route.Receipt.AttachedCaptureSha256, route.AttachedCaptureSha256) ||
            !EqualDigest(Convert.ToHexString(SHA256.HashData(route.AttachedCaptureBytes)), route.AttachedCaptureSha256) ||
            !EqualDigest(route.Receipt.FinalHlsRequestSha256, route.FinalRequestSha256) ||
            !EqualDigest(Convert.ToHexString(SHA256.HashData(route.FinalRequestBytes)), route.FinalRequestSha256) ||
            (projectCaptureReceipt is not null &&
                !EqualDigest(route.Receipt.CaptureSha256, projectCaptureReceipt.CaptureSha256)) ||
            !EqualDigest(route.Receipt.ProducerImageSha256, producer.ImageIdentitySha256) ||
            !EqualDigest(route.Receipt.ProducerSourceSnapshotSha256, producer.SourceSnapshotSha256) ||
            !EqualDigest(route.FinalRequestSha256, Convert.ToHexString(SHA256.HashData(requestBytes))) ||
            route.Receipt.Evidence != "StructuralOnly" || route.Receipt.Execution != "NotEstablished" ||
            route.Receipt.Schema != CSharpHlsGeneratorRouteHost.ReceiptSchema || route.Receipt.Status != "Ready")
            throw new InvalidDataException("Core generator route receipt, project capture receipt, producer identity or final request bytes do not agree.");

        using JsonDocument request = JsonDocument.Parse(requestBytes.ToArray(), new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 32 });
        if (!request.RootElement.TryGetProperty("captureSha256", out JsonElement capture) ||
            capture.ValueKind != JsonValueKind.String ||
            !EqualDigest(capture.GetString() ?? "", route.Receipt.AttachedCaptureSha256))
            throw new InvalidDataException("Producer request capture identity does not equal the generator route's attached capture.");

        if (profile.GeneratorAttestationPublicKeySha256 is not { } trustedSha ||
            profile.GeneratorAttestationKeyId is not { } trustedKeyId ||
            !EqualDigest(route.Receipt.TrustedPublicKeySha256, trustedSha) ||
            !string.Equals(route.Receipt.AttestationKeyId, trustedKeyId, StringComparison.Ordinal))
            throw new InvalidDataException("Generator route attestation key differs from the producer host trust pin.");
        return route.ReceiptSha256.ToLowerInvariant();
    }

    public static async Task<CSharpHlsProducerRun> RunAsync(CSharpHlsProducerRunPreview preview,
        CSharpHlsRunApproval approval, IToolProcessRunner? processRunner = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.StopAfter is not null)
            throw new InvalidOperationException("Use RunStageAsync for a stage preview.");
        return (await ExecuteApprovedAsync(preview, approval, processRunner, cancellationToken).ConfigureAwait(false)).Publication!;
    }

    public static async Task<CSharpHlsStageObservation> RunStageAsync(CSharpHlsProducerRunPreview preview,
        CSharpHlsRunApproval approval, IToolProcessRunner? processRunner = null, CancellationToken cancellationToken = default)
    {
        if (preview.StopAfter is null || preview.MemoryBir?.Search is not null || preview.MemoryBir?.Intent is not null)
            throw new InvalidOperationException("A single-stage preview is required. Use ExploreRamAsync for a structural batch.");
        return (await ExecuteApprovedAsync(preview, approval, processRunner, cancellationToken).ConfigureAwait(false)).Observation!;
    }

    // Host-owned inputs. A reopened publication has a manifest pin, not a new search receipt.
    internal sealed record RetainedRamStructuralReport(string Format, string Sha256, StudioRamIntent Intent);
    internal sealed record RetainedRamComparison(StudioRamVariantComparisonV1 Comparison, string ApprovedConstraintsSha256)
    {
        internal RetainedRamStructuralReport? Report { get; init; }
        internal ReadOnlyMemory<byte> ReportBytes { get; init; }
        internal StudioRamStructuralIdentityRow? StructuralIdentity { get; init; }
    }

    internal sealed record PhysicalRamSelection(string RequestSha256, string SnapshotSha256,
        string BirCheckpointSha256, string ArchitectureCheckpointSha256, string HwirCheckpointSha256,
        StudioRamMetrics Metrics, int LogicalEdges, int PhysicalEdges, string Runtime, string Image,
        string Source, string SystemRuntime, string FirtoolRuntime, string OriginSha256,
        ReadOnlyMemory<byte> ArchitectureManifest, ReadOnlyMemory<byte> HwirManifest)
    {
        internal string HwirSha256 => Metrics.HwirSha256;
        internal RetainedRamComparison? RetainedComparison { get; init; }
        internal StudioRetainedRamPortMapping? RetainedPortMapping { get; init; }
        internal string? SavedRtlSha256 { get; init; }
        internal byte[]? RankedReport { get; init; }
        internal string? RankedReportSha256 { get; init; }
        internal string PublicationFormat { get; init; } = "compilation-v1";
        internal string? Selection { get; init; }
    }

    public sealed class RamPlan
    {
        internal RamPlan(RamExplorationRun run, StudioRamStructuralReport.Variant row, byte[] architecture, byte[] hwir,
            StudioRetainedRamPortMapping? retainedPortMapping = null)
        {
            if (!run.Variants.Contains(row)) throw new InvalidDataException("Selection is outside the approved report.");
            Row = row;
            Physical = new(run.RequestSha256, run.SnapshotSha256, row.BirCheckpointSha256,
                row.ArchitectureCheckpointSha256, row.HwirCheckpointSha256, row.Metrics,
                row.LogicalMaximumEnabledEdges, row.PhysicalMaximumEnabledEdges, run.RuntimeIdentitySha256,
                run.ProducerImageSha256, run.ProducerSourceSnapshotSha256, run.SystemRuntime, run.FirtoolRuntime,
                run.StdoutSha256, architecture, hwir)
                { Selection = row.Selection, RetainedPortMapping = retainedPortMapping,
                    PublicationFormat = run.Contract.ResultFormat == "ram-structural-v3" && StudioRamStagedPolicy.Parse(row.Selection) is not null ? "ram-compilation-v2" : "compilation-v1" };
            RequestSha256 = run.RequestSha256;
            SnapshotSha256 = run.SnapshotSha256;
            Contract = run.Contract;
            ResponseSha256 = run.StdoutSha256;
        }

        internal PhysicalRamSelection Physical { get; }
        public StudioRamStructuralReport.Variant Row { get; }
        public string RequestSha256 { get; }
        public string SnapshotSha256 { get; }
        public StudioRamStructuralCapabilities Contract { get; }
        public string ResponseSha256 { get; }
        public StudioRamVariantComparisonV1? PinnedComparison => RetainedComparison?.Comparison;
        internal CSharpHlsRamWritebackInput? FoldedWriteback { get; init; }
        internal StudioRamStructuralIdentityRow? StructuralIdentity { get; init; }
        internal RetainedRamComparison? RetainedComparison { get; init; }
        public string? RankedReportSha256 { get; internal init; }
        internal byte[]? RankedReport { get; init; }
        public string? RankedRtlSha256 { get; internal init; }
    }

    public sealed record RamExplorationRun(StudioRamStructuralReport? LegacyReport, string StdoutSha256,
        string ProducerImageSha256, string ProducerSourceSnapshotSha256, string RuntimeIdentitySha256, string ApprovalNonce)
    {
        public StudioRamStructuralCapabilities Contract { get; internal init; } = StudioRamStructuralCapabilities.ForFormat(StudioRamStructuralCapabilities.V1);
        internal string SystemRuntime { get; init; } = "";
        internal string FirtoolRuntime { get; init; } = "";
        public StudioRamStructuralReportV3? ReportV3 { get; internal init; }
        public StudioRamPortLineage? PortLineage { get; internal init; }
        public ImmutableArray<StudioRamPortMapping> VerifiedPortMappings { get; internal init; } = [];
        public StudioRamStructuralV5? StructuralIdentity { get; internal init; }
        public StudioRamFoldedSearchV1? FoldedSearch { get; internal init; }
        public ImmutableArray<StudioRamStructuralIdentityRow> VerifiedStructuralIdentities { get; internal init; } = [];
        public StudioRamVariantComparisonV1? VerifiedComparison { get; internal init; }
        public string? ComparisonIncompleteReason { get; internal init; }
        public StudioRamStructuralReport Report => LegacyReport ??
            throw new InvalidOperationException("Use the v3 report for explicit RAM intent.");
        public string RequestSha256 => ReportV3?.RequestSha256 ?? Report.RequestSha256;
        public string SnapshotSha256 => ReportV3?.SnapshotSha256 ?? Report.SnapshotSha256;
        public string BirSha256 => ReportV3?.BirSha256 ?? Report.BirSha256;
        public StudioRamDisposition Disposition => ReportV3?.Disposition() ?? Report.Disposition();
        public string SearchStatus => Disposition.ToString();
        public System.Collections.Immutable.ImmutableArray<StudioRamStructuralReport.Variant> Variants =>
            ReportV3?.Variants ?? Report.Variants;
        public System.Collections.Immutable.ImmutableArray<StudioRamStructuralReport.Row> StructuralRows =>
            ReportV3?.StructuralRows ?? Report.StructuralRows;
        public StudioRamStructuralReport.Front Pareto => ReportV3?.Pareto ?? Report.Pareto;

        public RamPlan? SelectedPlan { get; internal init; }
        public bool CanResumeFolded => SelectedPlan?.FoldedWriteback is not null &&
            FoldedSearch?.Alternatives.Any(row => row.Selection == SelectedPlan.Row.Selection && row.Disposition == "CandidateOnly") == true;

        public CSharpHlsMemoryBirInput Resume(CSharpHlsStageCheckpoint checkpoint)
        {
            RamPlan plan = SelectedPlan ?? throw new InvalidOperationException("No retained physical plan was selected.");
            return new(false, checkpoint) { SelectedPlan = plan, SharedOpcode = plan.Row.Metrics.SharedOpcode };
        }

        /// <summary>Prepare a separate approved execution of the selected folded candidate.</summary>
        public CSharpHlsMemoryBirInput ResumeFolded(CSharpHlsStageCheckpoint checkpoint, CSharpHlsStopStage stop)
        {
            RamPlan plan = SelectedPlan ?? throw new InvalidOperationException("No folded RAM parent was selected.");
            StudioRamFoldedSearchV1 folded = FoldedSearch ?? throw new InvalidOperationException("No folded search was admitted.");
            StudioRamFoldedAlternativeV1 alternative = folded.Alternatives.Single(row => row.Selection == plan.Row.Selection);
            CSharpHlsRamWritebackInput template = plan.FoldedWriteback ?? throw new InvalidOperationException("Selected parent has no folded candidate.");
            if (stop is not (CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl) ||
                alternative.Disposition != "CandidateOnly" || alternative.CertificateSha256 != template.CertificateSha256 ||
                alternative.LoweredHwirSha256 != template.HwirSha256 || alternative.MappingSha256 != template.ApprovedMemoryMappingSha256 ||
                alternative.ParentArchitectureCheckpointSha256 != plan.Row.ArchitectureCheckpointSha256 ||
                alternative.ParentHwirCheckpointSha256 != plan.Row.HwirCheckpointSha256 || alternative.ParentHwirSha256 != plan.Row.HwirSha256 ||
                template.FoldedReportSha256 != StdoutSha256 ||
                checkpoint.Sha256 != plan.Row.BirCheckpointSha256)
                throw new InvalidDataException("Folded replay differs from the selected parent or report.");
            return new(false, checkpoint) { SavedPlan = plan.Physical, SharedOpcode = plan.Row.Metrics.SharedOpcode,
                Writeback = template with { Stop = stop } };
        }

        public CSharpHlsMemoryBirInput ResumeFoldedPublication(CSharpHlsStageCheckpoint checkpoint)
        {
            CSharpHlsMemoryBirInput replay = ResumeFolded(checkpoint, CSharpHlsStopStage.Rtl);
            return replay with { Writeback = replay.Writeback! with { PublishFoldedRtl = true } };
        }
    }

    public static async Task<RamExplorationRun> ExploreRamAsync(CSharpHlsProducerRunPreview preview,
        CSharpHlsRunApproval approval, IToolProcessRunner? processRunner = null, CancellationToken cancellationToken = default,
        Func<RamExplorationRun, Task<StudioRamStructuralReport.Variant?>>? choose = null,
        CancellationToken cooperativeStop = default, Action? cooperativeStopAvailable = null)
    {
        if (preview.MemoryBir?.Search is null && preview.MemoryBir?.Intent is null) throw new InvalidOperationException("A RAM exploration preview is required.");
        return (await ExecuteApprovedAsync(preview, approval, processRunner, cancellationToken, choose,
            cooperativeStop: cooperativeStop, cooperativeStopAvailable: cooperativeStopAvailable).ConfigureAwait(false)).Exploration!;
    }

    public sealed record ArchitectureSearchResult(string Summary, RamPlan? ExactPlan = null);

    public static async Task<string> RunArchitectureSearchAsync(CSharpHlsProducerRunPreview preview,
        CSharpHlsRunApproval approval, CancellationToken token) =>
        (await SearchArchitectureAsync(preview, approval, token).ConfigureAwait(false)).Summary;

    public static async Task<ArchitectureSearchResult> SearchArchitectureAsync(CSharpHlsProducerRunPreview preview,
        CSharpHlsRunApproval approval, CancellationToken token)
    {
        ArchitectureSearchResult? summary = null;
        await ExecuteApprovedAsync(preview, approval, null, token, describe: value => summary = value).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return summary ?? throw new InvalidDataException("Missing architecture search response.");
    }

    private static async Task<(CSharpHlsProducerRun? Publication, CSharpHlsStageObservation? Observation,
        RamExplorationRun? Exploration)> ExecuteApprovedAsync(
        CSharpHlsProducerRunPreview preview, CSharpHlsRunApproval approval, IToolProcessRunner? processRunner,
        CancellationToken cancellationToken, Func<RamExplorationRun, Task<StudioRamStructuralReport.Variant?>>? choose = null,
        Action<ArchitectureSearchResult>? describe = null, CancellationToken cooperativeStop = default,
        Action? cooperativeStopAvailable = null)
    {
        if (preview.ArchitectureSearch != (describe is not null))
            throw new InvalidOperationException("Architecture search requires its own approved execution route.");
        string stageRoot = preview.StageRoot;
        List<PinnedRuntimeLease> leases = new();
        bool success = false;
        bool retainUncertainStage = false;
        CSharpHlsPublicationSession.Attempt? pendingAttempt = null;
        bool liveClaim = false;
        bool publicationInvoked = false;
        bool staleVerifiedResult = false;
        Exception? processCleanupFailure = null;
        JsonDocument? managedCompilation = null;
        if (!preview.TryBegin(approval)) throw new UnauthorizedAccessException("One-use C# HLS approval is invalid, stale, or already consumed.");
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!EqualDigest(Convert.ToHexString(SHA256.HashData(preview.RequestBytes)), preview.RequestSha256))
                throw new InvalidDataException("STALE: approved request bytes changed.");
            bool requiresGeneratorAttestation = InspectRequest(preview.RequestBytes, preview.Profile, cancellationToken).RequiresAttestation;
            ValidateGeneratorAttestationTrust(preview.Profile, requiresGeneratorAttestation);
            CSharpHlsProducerRuntimeSnapshot producer = await CSharpHlsProducerRuntimeSnapshot.CaptureAsync(
                preview.Profile, cancellationToken).ConfigureAwait(false);
            YosysWslRuntimeSnapshot system = await YosysWslRuntimeSnapshot.CaptureAsync(
                preview.SystemProfile, cancellationToken).ConfigureAwait(false);
            CSharpHlsFirtoolRuntimeSnapshot firtoolRuntime = await CSharpHlsFirtoolRuntimeSnapshot.CaptureAsync(
                preview.Profile, cancellationToken).ConfigureAwait(false);
            await VerifyApprovedRuntimeBeforeProbeAsync(
                new ApprovedRuntimePins(preview.ProducerIdentitySha256, preview.ProducerImageSha256,
                    preview.ProducerSourceSnapshotSha256, preview.SystemIdentitySha256, preview.FirtoolRuntimeIdentitySha256),
                new ApprovedRuntimePins(producer.IdentitySha256, producer.ImageIdentitySha256,
                    producer.SourceSnapshotSha256, system.IdentitySha256, firtoolRuntime.IdentitySha256),
                ct => VerifyWslFirtoolRuntimeAsync(processRunner ?? new BoundedProcessRunner(), preview.Profile,
                    firtoolRuntime, ct), cancellationToken).ConfigureAwait(false);

            string runtimeRoot = Path.Combine(stageRoot, "runtime");
            string coreRoot = Path.Combine(runtimeRoot, "core");
            string toolchainRoot = Path.Combine(runtimeRoot, "toolchain");
            string inputRoot = Path.Combine(stageRoot, "input");
            string publicationRoot = Path.Combine(stageRoot, "publication");
            using SafeFileHandle stageOwner = PinnedRuntimeLease.HoldStageRoot(stageRoot);
            using SafeFileHandle runtimeOwner = PrivateWindowsToolStage.CreateCatalogStage(stageOwner, runtimeRoot);
            using SafeFileHandle inputOwner = PrivateWindowsToolStage.CreateCatalogStage(stageOwner, inputRoot);
            Directory.CreateDirectory(coreRoot);
            Directory.CreateDirectory(toolchainRoot);
            Directory.CreateDirectory(publicationRoot);
            Directory.CreateDirectory(Path.Combine(publicationRoot, "workspace"));
            bool exportCheckpoint = preview.Profile.EnableStageCheckpoints && preview.Schedule is { Elastic: null } &&
                (preview.StopAfter is CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl || preview.StopAfter is null && preview.ResumeCheckpoint is not null);
            bool exportMemoryBirCheckpoint = preview.MemoryBir is { StopAfterBir: true };
            bool useStageStore = preview.UsesRamStructuralGraph ||
                preview.Schedule is { ScalarV2: true } or { Elastic.Persistent: true } ||
                exportCheckpoint || exportMemoryBirCheckpoint ||
                preview.ResumeCheckpoint is not null || preview.MemoryBir?.RetainBir == true;
            string stageStoreRoot = Path.Combine(publicationRoot, "stages");
            if (useStageStore) Directory.CreateDirectory(stageStoreRoot);
            if (preview.Schedule?.ElasticParent is { } rtlParent)
                await File.WriteAllBytesAsync(Path.Combine(stageStoreRoot, rtlParent.Sha256 + ".cw-stage"),
                    rtlParent.Bytes, cancellationToken).ConfigureAwait(false);
            if (preview.Schedule?.ElasticReplay is { } replayEntry)
                await File.WriteAllBytesAsync(Path.Combine(stageStoreRoot, replayEntry.Sha256 + ".cw-stage"),
                    replayEntry.Bytes, cancellationToken).ConfigureAwait(false);
            if (preview.ResumeCheckpoint is { } resumeCheckpoint)
            {
                if (!preview.Profile.EnableStageCheckpoints ||
                    preview.MemoryBir is null &&
                    (preview.StopAfter is not (CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl) &&
                     preview.StopAfter is not null && preview.Schedule?.ScalarV2 != true))
                    throw new InvalidDataException("Checkpoint resume is not enabled for this profile and stage.");
                await File.WriteAllBytesAsync(Path.Combine(stageStoreRoot, resumeCheckpoint.Sha256.ToLowerInvariant() + ".cw-stage"),
                    resumeCheckpoint.Bytes, cancellationToken).ConfigureAwait(false);
            }
            if (preview.MemoryBir?.PhysicalPlan is { } physical)
            {
                await StagePinnedAsync(physical.ArchitectureCheckpointSha256, physical.ArchitectureManifest);
                await StagePinnedAsync(physical.HwirCheckpointSha256, physical.HwirManifest);

                async Task StagePinnedAsync(string pin, ReadOnlyMemory<byte> manifest)
                {
                    if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(manifest.Span)), pin))
                        throw new InvalidDataException("Retained physical manifest changed before launch.");
                    await using FileStream stream = new FileStream(Path.Combine(stageStoreRoot, pin.ToLowerInvariant() + ".cw-stage"),
                        FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await stream.WriteAsync(manifest, cancellationToken).ConfigureAwait(false);
                }
            }
            bool useScheduleStore = preview.Schedule is { RetainSchedule: true } || preview.Schedule?.ResumeSchedule is not null;
            string scheduleStoreRoot = Path.Combine(publicationRoot, "schedules");
            if (useScheduleStore) Directory.CreateDirectory(scheduleStoreRoot);
            if (preview.Schedule?.ResumeSchedule is { } retainedSchedule)
                await File.WriteAllBytesAsync(Path.Combine(scheduleStoreRoot, retainedSchedule.StageKey + ".cw-schedule"),
                    retainedSchedule.Bytes, cancellationToken).ConfigureAwait(false);
            await CopyPinnedFilesAsync(preview.Profile.RuntimeDirectory, coreRoot, producer.Files,
                cancellationToken).ConfigureAwait(false);
            await CopyHashPinnedFilesAsync(system.RuntimeDirectory, runtimeRoot,
                system.FileSha256, YosysWslRuntimeSnapshot.MaximumFileBytes,
                cancellationToken).ConfigureAwait(false);
            SortedDictionary<string, string> runtimePins = new(StringComparer.Ordinal);
            foreach ((string relative, string sha) in system.FileSha256) runtimePins.Add(relative, sha);
            SortedDictionary<string, (long Bytes, string Sha256)> additionalFirtoolFiles = new(StringComparer.Ordinal);
            if (preview.Profile.BindDataLauncherPath is not { Length: > 0 } launcherPath ||
                preview.Profile.BindDataLauncherSha256 is not { Length: 64 } launcherSha ||
                Path.GetFileName(launcherPath) != "cw-run-nobody-bind-data")
                throw new InvalidDataException("Pinned bind-data launcher path and SHA are required.");
            string launcherDirectory = Path.GetDirectoryName(launcherPath)!;
            string stagedLauncherDirectory = Path.Combine(runtimeRoot, "host");
            Directory.CreateDirectory(stagedLauncherDirectory);
            FileInfo launcherInfo = new(launcherPath);
            if (launcherInfo.Length is < 1 or > 1024 * 1024)
                throw new InvalidDataException("Pinned bind-data launcher exceeds its 1 MiB bound.");
            SortedDictionary<string, (long Bytes, string Sha256)> launcherPin = new(StringComparer.Ordinal)
            {
                ["cw-run-nobody-bind-data"] = (launcherInfo.Length, launcherSha.ToUpperInvariant())
            };
            await CopyPinnedFilesAsync(launcherDirectory, stagedLauncherDirectory, launcherPin,
                cancellationToken).ConfigureAwait(false);
            runtimePins.Add("host/cw-run-nobody-bind-data", launcherSha.ToUpperInvariant());
            foreach ((string relative, (long bytes, string sha)) in firtoolRuntime.Files)
            {
                if (runtimePins.TryGetValue(relative, out string? existingSha))
                {
                    if (!EqualDigest(existingSha, sha))
                        throw new InvalidDataException("WSL system and firtool runtime locks conflict at " + relative + ".");
                }
                else
                {
                    runtimePins.Add(relative, sha);
                    additionalFirtoolFiles.Add(relative, (bytes, sha));
                }
            }
            if (additionalFirtoolFiles.Count > 0)
                await CopyPinnedFilesAsync(firtoolRuntime.RuntimeDirectory, runtimeRoot, additionalFirtoolFiles,
                    cancellationToken).ConfigureAwait(false);
            string requestPath = Path.Combine(inputRoot, "request.json");
            string snapshotPath = Path.Combine(inputRoot, "snapshot.json");
            // The approved digest covers prefix + graph + suffix. Each file
            // staged for Core has its own identity when the transport splits it.
            string wireSha = preview.RequestSha256;
            string? snapshotSha = null;
            int wireLength = preview.RequestBytes.Length, snapshotLength = 0;
            if (preview.Profile.UseSnapshotAddressedTransport &&
                CSharpHlsSnapshotAddressing.TrySplit(preview.RequestBytes, preview.RequestSha256,
                    out byte[] addressedRequest, out byte[] snapshotBytes, out snapshotSha))
            {
                wireSha = Convert.ToHexString(SHA256.HashData(addressedRequest));
                wireLength = addressedRequest.Length;
                snapshotLength = snapshotBytes.Length;
                await File.WriteAllBytesAsync(requestPath, addressedRequest, cancellationToken).ConfigureAwait(false);
                await File.WriteAllBytesAsync(snapshotPath, snapshotBytes, cancellationToken).ConfigureAwait(false);
            }
            else
                await File.WriteAllBytesAsync(requestPath, preview.RequestBytes, cancellationToken).ConfigureAwait(false);
            string keyPath = Path.Combine(inputRoot, "attestation-public.pem");
            string inventoryPath = Path.Combine(inputRoot, "generator-request-pins.json");
            if (requiresGeneratorAttestation)
            {
                if (preview.GeneratorRequestInventory is not { Length: >= 2 and <= 32 * 1024 * 1024 } approvedInventory ||
                    preview.GeneratorRequestInventorySha256 is null)
                    throw new InvalidDataException("Missing approved generator request inventory.");
                await File.WriteAllBytesAsync(inventoryPath, approvedInventory, cancellationToken).ConfigureAwait(false);
                SafeToolPaths.CheckComponentsNoLinks(preview.Profile.GeneratorAttestationPublicKeyPath!, directory: false);
                byte[] publicKey = await ReadBoundedFileAsync(preview.Profile.GeneratorAttestationPublicKeyPath!, 16 * 1024, cancellationToken)
                    .ConfigureAwait(false);
                if (publicKey.Length is < 1 or > 16 * 1024 || !CryptographicOperations.FixedTimeEquals(
                        SHA256.HashData(publicKey), Convert.FromHexString(preview.Profile.GeneratorAttestationPublicKeySha256!)))
                    throw new InvalidDataException("STALE: generator attestation public key changed after host profile validation.");
                await File.WriteAllBytesAsync(keyPath, publicKey, cancellationToken)
                    .ConfigureAwait(false);
            }


            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, coreRoot,
                producer.Files.ToDictionary(pair => pair.Key, pair => pair.Value.Sha256, StringComparer.Ordinal),
                cancellationToken).ConfigureAwait(false));
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, runtimeRoot,
                runtimePins, cancellationToken).ConfigureAwait(false));
            await using FileStream? keyLease = requiresGeneratorAttestation ? OpenReadLease(keyPath) : null;
            await using FileStream? inventoryLease = requiresGeneratorAttestation ? OpenReadLease(inventoryPath) : null;
            if (keyLease is not null && (keyLease.Length > 16 * 1024 || !EqualDigest(Convert.ToHexString(
                    await SHA256.HashDataAsync(keyLease, cancellationToken).ConfigureAwait(false)), preview.Profile.GeneratorAttestationPublicKeySha256!)))
                throw new InvalidDataException("STALE: staged generator key differs from the approved pin.");
            if (inventoryLease is not null && (inventoryLease.Length != preview.GeneratorRequestInventory!.Length ||
                !EqualDigest(Convert.ToHexString(await SHA256.HashDataAsync(inventoryLease, cancellationToken).ConfigureAwait(false)),
                    preview.GeneratorRequestInventorySha256!)))
                throw new InvalidDataException("STALE: staged generator request inventory differs from the approved pin.");
            await using FileStream requestLease = OpenReadLease(requestPath);
            await using FileStream? snapshotLease = snapshotSha is null ? null : OpenReadLease(snapshotPath);
            if (requestLease.Length != wireLength || !EqualDigest(Convert.ToHexString(
                    await SHA256.HashDataAsync(requestLease, cancellationToken).ConfigureAwait(false)), wireSha))
                throw new InvalidDataException("STALE: staged Core request differs from the approved transport bytes.");
            if (snapshotLease is not null && (snapshotLease.Length != snapshotLength || !EqualDigest(Convert.ToHexString(
                    await SHA256.HashDataAsync(snapshotLease, cancellationToken).ConfigureAwait(false)), snapshotSha!)))
                throw new InvalidDataException("STALE: staged Core snapshot differs from the approved graph.");
            CSharpHlsMemoryBirInput? ranking = preview.MemoryBir is { PublishRanking: true } publicationIntent
                ? publicationIntent : null;
            string reportPath = Path.Combine(inputRoot, "ranked-report.json");
            if (ranking is not null)
                await File.WriteAllBytesAsync(reportPath, ranking.RankedReport!, cancellationToken).ConfigureAwait(false);
            await using FileStream? reportLease = ranking is null ? null : OpenReadLease(reportPath);
            if (reportLease is not null && !EqualDigest(Convert.ToHexString(
                    await SHA256.HashDataAsync(reportLease, cancellationToken).ConfigureAwait(false)), ranking!.RankedReportSha256!))
                throw new InvalidDataException("Staged ranked report differs from the approved digest.");
            string schedulePath = Path.Combine(inputRoot, "schedule.json");
            if (preview.Schedule is { } staged)
                await File.WriteAllBytesAsync(schedulePath, staged.Bytes.ToArray(), cancellationToken).ConfigureAwait(false);
            await using FileStream? scheduleLease = preview.Schedule is null ? null : OpenReadLease(schedulePath);
            if (scheduleLease is not null && !EqualDigest(Convert.ToHexString(
                    await SHA256.HashDataAsync(scheduleLease, cancellationToken).ConfigureAwait(false)), preview.ScheduleSha256!))
                throw new InvalidDataException("Staged schedule differs from the approved bytes.");

            string wslStage = ToWslPath(stageRoot);
            string systemWsl = wslStage + "/runtime";
            string coreWsl = wslStage + "/runtime/core";
            string inputWsl = wslStage + "/input";
            string outputWsl = wslStage + "/publication";
            string workspaceWsl = outputWsl + "/workspace";
            string stageStoreWsl = outputWsl + "/stages";
            string cgroupLoader = systemWsl + "/" + LoaderRelative;
            string cgroupLibrary = systemWsl + "/" + LibraryRelative;
            string cgroupDash = systemWsl + "/usr/bin/dash";
            string bwrap = systemWsl + "/usr/bin/bwrap";
            string guestLibrary = "/runtime/" + LibraryRelative;
            string[] firtoolLibraryDirectories = firtoolRuntime.Files.Keys
                .Where(path => Regex.IsMatch(path[(path.LastIndexOf('/') + 1)..],
                    @"\A.+\.so(?:\.[0-9]+)*\z", RegexOptions.CultureInvariant))
                .Select(path => "/" + path[..path.LastIndexOf('/')])
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            string firtoolLibraryPath = string.Join(':', firtoolLibraryDirectories
                .Prepend(guestLibrary).Prepend("/usr/lib/x86_64-linux-gnu"));
            string guestCli = "/runtime/core/" + Entrypoint;
            string requestSha = preview.RequestSha256.ToLowerInvariant();
            List<string> guestArgs =
            [
                cgroupLoader, "--library-path", cgroupLibrary, bwrap,
                "--unshare-user", "--uid", "0", "--gid", "0", "--unshare-all",
                "--as-pid-1", "--die-with-parent", "--cap-drop", "ALL",
                "--tmpfs", "/", "--dir", "/runtime", "--dir", "/input", "--dir", "/output",
                "--dir", "/usr", "--dir", "/usr/local", "--dir", "/usr/local/lib", "--dir", "/usr/lib",
                "--dir", "/usr/lib/x86_64-linux-gnu", "--dir", "/lib64",
                "--dir", "/tmp", "--size", "67108864", "--tmpfs", "/tmp", "--chmod", "1777", "/tmp",
                "--proc", "/proc", "--dev", "/dev",
                "--ro-bind", systemWsl, "/runtime",
                "--ro-bind", systemWsl + "/" + LoaderRelative, "/lib64/ld-linux-x86-64.so.2",
                "--setenv", "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "1",
                "--setenv", "LD_LIBRARY_PATH", firtoolLibraryPath,
                "--setenv", "HOME", "/tmp",
                "--setenv", "TMPDIR", "/tmp",
                "--setenv", "PATH", "/runtime/core",
                "--chdir", "/tmp",
                guestCli,
                "csharp-hls", "produce", "--request", "/input/request.json",
                "--request-sha256", requestSha, "--workspace", "/output/workspace",
                "--producer-image-sha256", preview.ProducerImageSha256.ToLowerInvariant(),
                "--producer-source-snapshot-sha256", preview.ProducerSourceSnapshotSha256.ToLowerInvariant()
            ];
            if (snapshotLease is not null) guestArgs.AddRange(["--snapshot-input", "/input/snapshot.json"]);
            if (useStageStore) guestArgs.AddRange(["--stage-store", "/output/stages"]);
            if (preview.ResumeCheckpoint is { } resume)
                guestArgs.AddRange(["--resume-stage", (preview.MemoryBir?.PhysicalPlan?.HwirCheckpointSha256 ??
                    resume.Sha256).ToLowerInvariant()]);
            if (useScheduleStore) guestArgs.AddRange(["--schedule-store", "/output/schedules"]);
            if (preview.Schedule?.ResumeSchedule is { } savedSchedule)
                guestArgs.AddRange(["--resume-schedule", savedSchedule.StageKey]);
            if (preview.MemoryBir?.Writeback is { } writeback)
            {
                if (writeback.PublishFoldedRtl)
                    guestArgs.AddRange(["--result-format", FoldedPublicationFormat, "--require-missing-manifest", "true"]);
                else
                    guestArgs.AddRange(["--result-format", writeback.Format, "--stop-after", writeback.Stop.ToString().ToLowerInvariant()]);
                if (writeback.Stop == CSharpHlsStopStage.Rtl) guestArgs.AddRange(["--clocked-rtl", "CandidateOnly"]);
                if (writeback.CertificateSha256 is { } pin) guestArgs.AddRange(["--writeback-certificate-sha256", pin]);
                if (writeback.HwirSha256 is { } hwir) guestArgs.AddRange(["--writeback-hwir-sha256", hwir]);
            }
            else if (preview.MemoryBir?.RankedPriorities is { } priorities)
                guestArgs.AddRange(["--stop-after", "rtl", "--clocked-rtl", "CandidateOnly", "--ram-priorities", priorities]);
            else if (preview.Schedule?.Elastic is { } elasticIntent)
            {
                guestArgs.AddRange(["--result-format", elasticIntent.Persistent ? "elastic-v2" : "elastic-v1", "--stop-after", "rtl", "--elastic-module",
                    elasticIntent.WrapperModule, "--elastic-stages", elasticIntent.OutputStages.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
                if (elasticIntent.ReplaySha256 is { } address) guestArgs.AddRange(["--resume-elastic", address]);
            }
            else if (preview.Schedule?.ScalarV2 == true)
                guestArgs.AddRange(["--result-format", preview.Schedule.ScalarStageFormat,
                    "--stop-after", preview.StopAfter!.Value.ToString().ToLowerInvariant()]);
            else if (preview.Schedule?.TemporalEdges is { } bound)
                guestArgs.AddRange(["--result-format", "temporal-structural-v1", "--stop-after", "hwir",
                    "--architecture", "temporal", "--temporal-max-edges", bound.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            else if (ranking is not null)
                guestArgs.AddRange(["--result-format", StudioRankedPublication.Format, "--ranked-report",
                    "/input/ranked-report.json", "--ranked-report-sha256", ranking.RankedReportSha256!.ToLowerInvariant()]);
            else if (preview.MemoryBir?.PhysicalPlan?.PublicationFormat == "ram-compilation-v2")
                guestArgs.AddRange(["--result-format", "ram-compilation-v2"]);
            else if (preview.StopAfter is { } terminal) guestArgs.AddRange(["--stop-after", terminal.ToString().ToLowerInvariant()]);
            else guestArgs.AddRange(["--result-format", "compilation-v1"]);
            if (preview.MemoryBir?.PublishCandidateReviewPin == true)
                guestArgs.AddRange(["--ram-candidate-pin-format", "circuitweave.ram-candidate-review-pin/v1"]);
            if (preview.Schedule?.FixedBindingV4 == true)
                guestArgs.AddRange(["--fixed-binding-format", "circuitweave.fixed-bindings/v4"]);
            if (preview.MemoryBir?.Intent is { } explicitIntent)
            {
                guestArgs.AddRange(["--result-format", preview.ArchitectureSearch ? "ram-ranked-v1" :
                    preview.Profile.RamStructuralFormat is StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2
                        ? preview.Profile.RamStructuralFormat : preview.StructuralContract!.ResultFormat, "--architecture", "ram-variants",
                    "--architecture-unit", explicitIntent.Argument()]);
                if (explicitIntent.Budget is { } budget) guestArgs.AddRange(["--ram-operator-budget", budget.Argument()]);
                if (explicitIntent.MaximumEnabledEdges is { } edges) guestArgs.AddRange(["--ram-max-edges", edges.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
                if (explicitIntent.MaximumInitiationInterval is { } ii) guestArgs.AddRange(["--ram-max-ii", ii.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            }
            if (preview.MemoryBir?.Search is { } ranges)
            {
                guestArgs.AddRange(["--result-format", preview.StructuralContract!.ResultFormat, "--architecture", "ram-variants",
                    "--architecture-unit", ranges.Argument()]);
                if (preview.MemoryBir.Budget is { } budget)
                    guestArgs.AddRange(["--ram-operator-budget", budget.Argument()]);
            }
            else if (preview.MemoryBir?.SharedOpcode is { } opcode)
                guestArgs.AddRange(["--architecture", "temporal", "--architecture-unit", opcode]);
            if (preview.Schedule is { } schedule)
            {
                guestArgs.AddRange(["--schedule", "/input/schedule.json", "--schedule-sha256", schedule.Sha256]);
                if (schedule.CompareForwarding) guestArgs.AddRange(["--compare-forwarding", "both"]);
                if (schedule.EmitRtl) guestArgs.AddRange(["--clocked-rtl", "CandidateOnly"]);
            }
            if (preview.ClockedProfile is not null && preview.StopAfter is null && preview.MemoryBir?.Writeback is null)
                guestArgs.AddRange(["--clocked-rtl", "CandidateOnly"]);
            if (preview.UsesRamStructuralGraph)
            {
                if (preview.MemoryBir?.SharedOpcode is null)
                    guestArgs.AddRange(["--architecture", "fsm"]);
                if (preview.ClockedProfile is null)
                    throw new InvalidDataException("RAM graph requires a cyclic RAM profile.");
            }
            if (preview.ProjectCaptureReceipt is { } captureReceipt)
                guestArgs.AddRange(["--source-display-root", captureReceipt.ProjectSourceRoot]);
            if (requiresGeneratorAttestation)
                guestArgs.AddRange(["--generator-attestation-public-key", "/input/attestation-public.pem",
                    "--generator-attestation-public-key-sha256", preview.Profile.GeneratorAttestationPublicKeySha256!,
                    "--generator-attestation-key-id", preview.Profile.GeneratorAttestationKeyId!,
                    "--generator-request-pins", "/input/generator-request-pins.json",
                    "--generator-request-pins-sha256", preview.GeneratorRequestInventorySha256!]);
            string[] runtimeDirectories = firtoolRuntime.Files.Keys
                .SelectMany(path => ParentDirectories("/" + path))
                .Append("/usr/local/lib")
                .Distinct(StringComparer.Ordinal).OrderBy(path => path.Count(ch => ch == '/'))
                .ThenBy(path => path, StringComparer.Ordinal).ToArray();
            int insertAt = guestArgs.IndexOf("--ro-bind");
            guestArgs.InsertRange(insertAt, runtimeDirectories
                .Where(directory => directory is not ("/usr" or "/usr/local" or "/usr/local/lib" or
                    "/usr/lib" or "/usr/lib/x86_64-linux-gnu" or "/lib64"))
                .SelectMany(directory => new[] { "--dir", directory }));
            string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
                throw new InvalidOperationException("Windows system root is unavailable.");
            string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
            SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
            Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
            {
                ["SystemRoot"] = systemRoot,
                ["WINDIR"] = systemRoot,
                ["PATH"] = Path.Combine(systemRoot, "System32")
            };
            List<string> writableOutputs = new List<string> { workspaceWsl };
            if (useStageStore) writableOutputs.Add(stageStoreWsl);
            if (useScheduleStore) writableOutputs.Add(outputWsl + "/schedules");
            IToolProcessRunner runner = processRunner ?? new BoundedProcessRunner();
            async Task<ToolProcessResult> InvokeCoreAsync(IReadOnlyList<string> arguments, bool discovery,
                TimeSpan? timeoutOverride = null, byte[]? responseKey = null, string? claimChallenge = null)
            {
                void CheckRuntimeTree()
                {
                    PinnedRuntimeLease.RequireExactTree(runtimeRoot,
                        runtimePins.Keys.Concat(producer.Files.Keys.Select(key => "core/" + key)), 65_536, cancellationToken);
                    List<string> inputs = ["request.json"];
                    if (snapshotLease is not null) inputs.Add("snapshot.json");
                    if (keyLease is not null) inputs.Add("attestation-public.pem");
                    if (inventoryLease is not null) inputs.Add("generator-request-pins.json");
                    if (reportLease is not null) inputs.Add("ranked-report.json");
                    if (scheduleLease is not null) inputs.Add("schedule.json");
                    PinnedRuntimeLease.RequireExactTree(inputRoot, inputs, 6, cancellationToken);
                }
                CheckRuntimeTree();
                ToolProcessResult response = await WslCgroupProcessRunner.RunAsync(runner, wslExe, preview.Profile.Distribution,
                systemWsl, cgroupLoader, cgroupLibrary, cgroupDash, arguments, stageRoot,
                environment, discovery ? 16384 : preview.ArchitectureSearch || preview.MemoryBir?.Writeback is not null
                    ? 8 * 1024 * 1024 : (preview.StructuralContract?.MaximumBytes ?? MaximumOutputBytesPerStream),
                discovery ? TimeSpan.FromSeconds(15) : timeoutOverride ?? preview.MemoryBir?.SearchTimeBudget ??
                    TimeSpan.FromSeconds(preview.Schedule?.TemporalTimeoutSeconds ?? (preview.MemoryBir?.Intent is null ? 120 : 300)), cancellationToken,
                memoryLimitBytes: 4L * 1024 * 1024 * 1024,
                shellLoaderWsl: "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
                shellLibraryWsl: "/usr/lib/x86_64-linux-gnu",
                readOnlyBindDataSources: ExpandFirtoolBindDataSources(firtoolRuntime.Files),
                unprivilegedLauncherWsl: systemWsl + "/host/cw-run-nobody-bind-data",
                runtimeExecutablePaths: YosysWslRuntimeSnapshot.ExecutableFileKeys.Concat(new[]
                {
                    "core/" + Entrypoint, "host/cw-run-nobody-bind-data",
                    preview.Profile.FirtoolWslPath.TrimStart('/')
                }).ToArray(), shellDashWsl: "/usr/bin/dash",
                writableOutputDirectoriesWsl: discovery ? null : writableOutputs.ToArray(), deliveryKey: responseKey,
                publicationClaimChallenge: claimChallenge,
                authorizePublicationClaim: claimChallenge is null ? null :
                    attemptId => pendingAttempt is { } attempt &&
                        attempt.Session.TryAuthorizeClaim(attempt, attemptId, cancellationToken))
                    .ConfigureAwait(false);
                CheckRuntimeTree();
                return response;
            }

            StudioRamStructuralCapabilities? negotiated = null;
            StudioRamStructuralCapabilitiesV3? negotiatedV3 = null;
            StudioArchitectureCapabilities.Limits? architectureLimits = null;
            bool foldedV2 = preview.Profile.RamStructuralFormat == StudioRamFoldedSearchV1.FormatV2 && preview.MemoryBir?.Intent is not null;
            bool foldedCancellation = false;
            bool foldedStopFile = false;
            bool prefixEnabled = (preview.Profile.UseInterruptedRamPrefix || foldedV2) && preview.MemoryBir?.Intent is not null;
            bool prefixIncludesSchedule = preview.Profile.RamStructuralFormat == StudioRamStructuralV5.Format || foldedV2;
            if (preview.UsesProducerStructuralGraph)
            {
                string graphSchema = preview.Profile.StudioGraphFormat!;
                bool scheduledGraph = preview.Schedule is not null;
                bool ramGraph = preview.UsesRamStructuralGraph;
                string capability = ramGraph ? StudioStructuralGraphCapability.RamFormatV2 :
                    scheduledGraph ? StudioStructuralGraphCapability.ScheduledFormatV2 :
                    StudioStructuralGraphCapability.FormatForSchema(graphSchema);
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "architecture-capabilities", "--result-format", capability]);
                ToolProcessResult response = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (response.ExitCode != 0 || response.OutputTruncated)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Pinned Core did not return structural graph capabilities.");
                try { StudioStructuralGraphCapability.Validate(response.StandardOutput, graphSchema, scheduledGraph, ramGraph); }
                catch (Exception error) when (error is JsonException or InvalidDataException)
                {
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Incompatible structural graph capability. No fallback was attempted.", error);
                }
                guestArgs.AddRange(["--studio-graph-format", graphSchema]);
            }
            if (preview.Schedule?.FixedBindingV4 == true)
            {
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "architecture-capabilities", "--fixed-binding-format", "circuitweave.fixed-bindings/v4"]);
                ToolProcessResult response = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (response.ExitCode != 0 || response.OutputTruncated ||
                    !StudioArchitectureCapabilities.SupportsPublishedFixedBindingsV4(response.StandardOutput))
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Pinned Core did not confirm published fixed bindings v4. No compilation or fallback attempted.");
            }
            if (preview.MemoryBir?.PublishCandidateReviewPin == true)
            {
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "architecture-capabilities", "--ram-candidate-pin-format", "circuitweave.ram-candidate-review-pin/v1"]);
                ToolProcessResult response = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (response.ExitCode != 0 || response.OutputTruncated ||
                    !StudioArchitectureCapabilities.SupportsRamCandidateReviewPinV1(response.StandardOutput))
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Pinned Core did not confirm RAM candidate review pin v1. No fallback attempted.");
            }
            if (preview.MemoryBir?.Writeback is { } writebackCapability)
            {
                if (writebackCapability.PublishFoldedRtl)
                {
                    List<string> foldedProbe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                    foldedProbe.AddRange(["csharp-hls", "ram-capabilities", "--result-format", FoldedPublicationFormat]);
                    ToolProcessResult foldedResponse = await InvokeCoreAsync(foldedProbe, true).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (foldedResponse.ExitCode != 0 || foldedResponse.OutputTruncated)
                        throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                            "Pinned Core did not advertise final folded publication.");
                    ValidateFoldedPublicationCapability(foldedResponse.StandardOutput);
                }
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "ram-capabilities", "--result-format", writebackCapability.Format]);
                ToolProcessResult response = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (response.ExitCode != 0 || response.OutputTruncated)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "The pinned producer did not advertise certified RAM writeback.");
                if (writebackCapability.SharedHeaderFusion && writebackCapability.MemoryMappingAccesses is not null)
                    CSharpHlsRamWritebackReader.ReadSharedHeaderFusionMappingCapabilities(response.StandardOutput);
                else if (writebackCapability.SharedHeaderFusion)
                    CSharpHlsRamWritebackReader.ReadSharedHeaderFusionCapabilities(response.StandardOutput);
                else if (writebackCapability.MemoryMappingAccesses is not null)
                    CSharpHlsRamWritebackReader.ReadHeaderFusionMappingCapabilities(response.StandardOutput);
                else if (writebackCapability.HeaderFusion)
                    CSharpHlsRamWritebackReader.ReadHeaderFusionCapabilities(response.StandardOutput);
                else if (writebackCapability.DedicatedAllocation is not null)
                    CSharpHlsRamWritebackReader.ReadDedicatedFullBirCapabilities(response.StandardOutput);
                else if (writebackCapability.SharedAllocation is not null)
                    CSharpHlsRamWritebackReader.ReadSharedCapabilities(response.StandardOutput, writebackCapability.FullBirSchedule);
                else CSharpHlsRamWritebackReader.ReadCapabilities(response.StandardOutput, writebackCapability.BirBoundSchedule);
                if (writebackCapability.HwirSha256 is not null)
                {
                    List<string> hwirProbe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                    hwirProbe.AddRange(["csharp-hls", "ram-capabilities", "--result-format",
                        "ram-writeback-replay-hwir-" + writebackCapability.ReplayHwirVersion]);
                    ToolProcessResult hwirResponse = await InvokeCoreAsync(hwirProbe, true).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (hwirResponse.ExitCode != 0 || hwirResponse.OutputTruncated)
                        throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                            "Pinned Core does not support exact HWIR replay. No fallback was attempted.");
                    try
                    {
                        using JsonDocument json = JsonDocument.Parse(hwirResponse.StandardOutput,
                            new JsonDocumentOptions { MaxDepth = 3, AllowDuplicateProperties = false });
                        JsonElement root = json.RootElement;
                        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 5 ||
                            root.GetProperty("schema").GetString() !=
                                "circuitweave.ram-writeback-replay-hwir-capabilities/" + writebackCapability.ReplayHwirVersion ||
                            root.GetProperty("resultFormat").GetString() != writebackCapability.Format ||
                            root.GetProperty("hwirPin").GetString() != "--writeback-hwir-sha256" ||
                            root.GetProperty("replayPin").GetString() != "--writeback-certificate-sha256" ||
                            root.GetProperty("mismatch").GetString() != "RefusedBeforeBackend")
                            throw new InvalidDataException("Incompatible exact HWIR replay capability.");
                    }
                    catch (Exception error) when (error is JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
                    {
                        throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                            "Incompatible exact HWIR replay capability. No fallback was attempted.", error);
                    }
                }
                if (writebackCapability.ApprovedMemoryMappingSha256 is { } mapping)
                {
                    List<string> probeMapping = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                    probeMapping.AddRange(["csharp-hls", "ram-capabilities", "--result-format",
                        writebackCapability.Format + "-replay-mapping-pin"]);
                    ToolProcessResult mappingResponse = await InvokeCoreAsync(probeMapping, true).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    RequireWritebackMappingPinCapability(mappingResponse, writebackCapability.Format);
                    guestArgs.AddRange(["--writeback-memory-mapping-sha256", mapping]);
                }
            }
            if (preview.BoundMemorySnapshotVersion is { } snapshotVersion)
            {
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "ram-capabilities", "--result-format", "memory-bir-snapshot-" + snapshotVersion]);
                ToolProcessResult response = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (response.ExitCode != 0 || response.OutputTruncated ||
                    !IsMemorySnapshotCapability(Encoding.UTF8.GetString(response.StandardOutput), snapshotVersion))
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "The pinned producer did not advertise the retained memory BIR snapshot format.");
                guestArgs.AddRange(["--memory-bir-format", "snapshot-bound-" + snapshotVersion]);
            }
            static bool IsMemorySnapshotCapability(string output, string version)
            {
                try
                {
                    using JsonDocument document = JsonDocument.Parse(output,
                        new JsonDocumentOptions { MaxDepth = 3, AllowDuplicateProperties = false });
                    JsonElement root = document.RootElement;
                    return root.GetProperty("schema").GetString() == "circuitweave.memory-bir-snapshot-capabilities/" + version &&
                        root.GetProperty("option").GetString() == "--memory-bir-format" &&
                        root.GetProperty("format").GetString() == "snapshot-bound-" + version &&
                        root.GetProperty("envelope").GetString() == "circuitweave.memory-bir-snapshot/" + version;
                }
                catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException)
                {
                    return false;
                }
            }
            if (preview.Schedule is { Elastic: not null } or { ScalarV2: true })
            {
                string format = preview.Schedule.ScalarV2 ? preview.Schedule.ScalarStageFormat :
                    preview.Schedule.Elastic!.Persistent ? "elastic-v2" : "elastic-v1";
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "architecture-capabilities", "--result-format", format]);
                ToolProcessResult response = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (response.ExitCode != 0 || response.OutputTruncated || !(format switch
                    {
                        "elastic-v1" => SupportsElastic(response.StandardOutput),
                        "elastic-v2" => SupportsPersistentElastic(response.StandardOutput),
                        "scalar-mapping-v3" => StudioArchitectureCapabilities.SupportsScalarMappingV3(response.StandardOutput),
                        "scalar-mapping-v4" => StudioArchitectureCapabilities.SupportsScalarMappingV4(response.StandardOutput),
                        _ => CSharpHlsScalarStage.Supports(response.StandardOutput)
                    }))
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        $"Pinned Core did not confirm {format}. No compilation or fallback attempted.");
            }
            if (ranking is not null)
            {
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "architecture-capabilities", "--result-format", StudioRankedPublication.Format]);
                ToolProcessResult response = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (response.ExitCode != 0 || response.OutputTruncated)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Pinned Core did not return ranked publication capabilities.");
                try { StudioRankedPublication.ValidateCapability(response.StandardOutput); }
                catch (Exception error) when (error is JsonException or InvalidDataException)
                {
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Incompatible ranked publication capability. No fallback was attempted.");
                }
                probe[^1] = StudioRankedPublication.PointerCasCapabilityFormat;
                ToolProcessResult pointerCas = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (pointerCas.OutputTruncated)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Pinned Core returned an oversized ranked publication pointer capability.");
                try
                {
                    if (StudioRankedPublication.ReadPointerCasCapability(pointerCas.StandardOutput, pointerCas.ExitCode))
                        guestArgs.AddRange([StudioRankedPublication.RequireMissingManifestFlag, "true"]);
                }
                catch (Exception error) when (error is JsonException or InvalidDataException)
                {
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Pinned Core returned an incompatible ranked publication pointer capability.");
                }
                if (Directory.EnumerateFileSystemEntries(Path.Combine(publicationRoot, "workspace")).Any())
                    throw new InvalidDataException("Ranked publication requires a private empty destination.");
            }
            if (preview.ArchitectureSearch)
            {
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "architecture-capabilities"]);
                ToolProcessResult response = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (response.ExitCode != 0 || response.OutputTruncated)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability, "Architecture capability probe failed.");
                StudioArchitectureCapabilities.Limits limits = architectureLimits = StudioArchitectureCapabilities.ReadLimits(response.StandardOutput);
                if (preview.Schedule?.TemporalEdges is { } temporal &&
                    (temporal < limits.TemporalMinimumEnabledEdges || temporal > limits.TemporalMaximumEnabledEdges))
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Temporal bound exceeds the pinned producer's enabled-edge range.");
                if (preview.MemoryBir?.RankedPriorities is not null &&
                    (preview.MemoryBir.SearchTimeBudget ?? TimeSpan.FromSeconds(300)) > TimeSpan.FromSeconds(limits.MaximumSearchSeconds))
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Requested ranked search budget exceeds the pinned producer's limit.");
            }
            if (preview.MemoryBir?.Search is not null || preview.MemoryBir?.Intent is not null ||
                preview.MemoryBir?.PhysicalPlan?.PublicationFormat == "ram-compilation-v2")
            {
                StudioRamStructuralCapabilities requiredContract = preview.StructuralContract ?? StudioRamStructuralCapabilities.ForFormat("ram-structural-v3");
                // Probe the very same leased image, without mounting the request or writable stage store.
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "ram-capabilities", "--result-format", requiredContract.ResultFormat]);
                ToolProcessResult capabilities = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (capabilities.ExitCode != 0)
                    throw new CSharpHlsHostException(capabilities.ExitCode switch
                    {
                        130 => CSharpHlsHostFailure.Cancelled,
                        1 or 2 => CSharpHlsHostFailure.UnsupportedCapability,
                        _ => CSharpHlsHostFailure.ProcessFailed
                    }, $"Core capability probe for {requiredContract.ResultFormat} exited {capabilities.ExitCode}.");
                if (capabilities.OutputTruncated)
                    throw new InvalidDataException("Truncated RAM capability response.");
                if (requiredContract.ResultFormat == "ram-structural-v3")
                {
                    StudioRamStructuralCapabilitiesV3 v3 = StudioRamStructuralCapabilitiesV3.Read(capabilities.StandardOutput);
                    ImmutableArray<string> policies = preview.MemoryBir?.Intent?.Policies ?? System.Collections.Immutable.ImmutableArray<string>.Empty;
                    if (policies.Length > v3.MaximumSelections ||
                        policies.Any(p => StudioRamStagedPolicy.Parse(p) is not null && !v3.StagedPolicies.Contains(p)) ||
                        preview.MemoryBir?.PhysicalPlan is { PublicationFormat: "ram-compilation-v2" } exact &&
                        (v3.SupportFor(StudioCompilerService.ExactHwirResume) != StudioCompilerServiceStatus.Supported ||
                         v3.SupportFor(StudioCompilerService.CandidatePublication) != StudioCompilerServiceStatus.Supported ||
                         exact.Selection is null || !v3.StagedPolicies.Contains(exact.Selection)))
                        throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability, "Pinned producer does not advertise the selected staged policy.");
                    negotiatedV3 = v3;
                    negotiated = requiredContract;
                }
                else negotiated = StudioRamStructuralCapabilities.Read(capabilities.StandardOutput, requiredContract.ResultFormat);
                if (negotiated != requiredContract ||
                    negotiated.SupportFor(StudioCompilerService.StructuralHwirStop) != StudioCompilerServiceStatus.Supported)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "The approved runtime did not confirm the HWIR search contract.");
                if (preview.MemoryBir is { Intent: not null, RankedBaseline: null } &&
                    preview.Profile.RamStructuralFormat is StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2)
                {
                    if (preview.BoundMemorySnapshotSha256 is null)
                        throw new InvalidDataException("RAM port lineage requires a bound semantic snapshot.");
                    List<string> lineageProbe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                    lineageProbe.AddRange(["csharp-hls", "ram-capabilities", "--result-format",
                        preview.Profile.RamStructuralFormat is StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2
                            ? StudioRamStructuralV5.Format : preview.Profile.RamStructuralFormat]);
                    ToolProcessResult lineageCapability = await InvokeCoreAsync(lineageProbe, true).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (lineageCapability.ExitCode != 0 || lineageCapability.OutputTruncated)
                        throw new InvalidDataException("RAM port lineage capability probe failed.");
                    if (preview.Profile.RamStructuralFormat is StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2)
                        StudioRamStructuralV5.ValidateCapability(lineageCapability.StandardOutput);
                    else
                        StudioRamPortLineage.ValidateCapability(lineageCapability.StandardOutput);
                    if (preview.Profile.RamStructuralFormat is StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2)
                    {
                        List<string> foldedProbe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                        foldedProbe.AddRange(["csharp-hls", "ram-capabilities", "--result-format", preview.Profile.RamStructuralFormat]);
                        ToolProcessResult foldedCapability = await InvokeCoreAsync(foldedProbe, true).ConfigureAwait(false);
                        cancellationToken.ThrowIfCancellationRequested();
                        if (foldedCapability.ExitCode != 0 || foldedCapability.OutputTruncated)
                            throw new InvalidDataException("Folded RAM capability probe failed.");
                        StudioRamFoldedSearchV1.ValidateCapability(foldedCapability.StandardOutput, foldedV2);
                        if (foldedV2)
                        {
                            List<string> cancelProbe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                            cancelProbe.AddRange(["csharp-hls", "ram-capabilities", "--result-format", "ram-folded-search-cancellation-v1"]);
                            ToolProcessResult cancelCapability = await InvokeCoreAsync(cancelProbe, true).ConfigureAwait(false);
                            cancellationToken.ThrowIfCancellationRequested();
                            if (cancelCapability.ExitCode == 0)
                            {
                                if (cancelCapability.OutputTruncated)
                                    throw new InvalidDataException("Truncated folded cancellation capability.");
                                StudioRamFoldedSearchV1.ValidateCancellationCapability(cancelCapability.StandardOutput);
                                foldedCancellation = true;
                            }
                            if (foldedCancellation && cooperativeStop.CanBeCanceled)
                            {
                                List<string> stopProbe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                                stopProbe.AddRange(["csharp-hls", "ram-capabilities", "--result-format", "ram-folded-search-stop-file-v1"]);
                                ToolProcessResult stopCapability = await InvokeCoreAsync(stopProbe, true).ConfigureAwait(false);
                                cancellationToken.ThrowIfCancellationRequested();
                                if (stopCapability.ExitCode == 0)
                                {
                                    if (stopCapability.OutputTruncated)
                                        throw new InvalidDataException("Truncated folded stop capability.");
                                    ValidateFoldedStopCapability(stopCapability.StandardOutput);
                                    foldedStopFile = true;
                                }
                            }
                        }
                    }
                }
            }
            if (prefixEnabled)
            {
                if (preview.Profile.RamStructuralFormat is not ("ram-structural-v3" or StudioRamPortLineage.Format or StudioRamStructuralV5.Format or StudioRamFoldedSearchV1.FormatV2) ||
                    preview.MemoryBir is not { Intent: { } prefixIntent, ResumeCheckpoint: { } prefixBir } ||
                    preview.BoundMemorySnapshotSha256 is not { } expectedSnapshot ||
                    !EqualDigest(InspectRamBir(prefixBir.Bytes, expectedSemanticSnapshotSha256: expectedSnapshot, token: cancellationToken)!.SemanticSnapshotSha256 ?? "", expectedSnapshot))
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Interrupted RAM prefixes require the original BIR pinned to the approved semantic snapshot.");
                List<string> prefixProbe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                prefixProbe.AddRange(["csharp-hls", "ram-capabilities", "--result-format",
                    prefixIncludesSchedule ? "ram-structural-prefix-v2" : "ram-structural-prefix-v1"]);
                ToolProcessResult prefixResponse = await InvokeCoreAsync(prefixProbe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (prefixResponse.ExitCode != 0 || prefixResponse.OutputTruncated)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Pinned Core did not advertise interrupted RAM prefix support.");
                try { StudioRamSearchPrefixV1.ValidateCapability(prefixResponse.StandardOutput, prefixIncludesSchedule); }
                catch (Exception error) when (error is JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
                {
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Pinned Core advertised an incompatible interrupted RAM prefix contract.", error);
                }
            }
            bool willPublish = describe is null && (preview.StopAfter is null || ranking is not null);
            liveClaim = willPublish && preview.Profile.UseLivePublicationClaim;
            if (liveClaim && preview.PublicationSession is null)
                throw new CSharpHlsHostException(CSharpHlsHostFailure.Refused,
                    "The selected publication transport requires a live publication session.");
            bool streamReceipt = liveClaim && preview.Profile.UseStreamReceipt;
            if (willPublish && preview.Profile.UseDeliveryPipe)
            {
                // Older producers ignore the delivery environment. Never pass them
                // a secret on stdin that a child compiler could inherit.
                List<string> probe = guestArgs.GetRange(0, guestArgs.IndexOf(guestCli) + 1);
                probe.AddRange(["csharp-hls", "produce",
                    streamReceipt ? "--committed-stream-receipt-capability" :
                    liveClaim ? "--committed-claim-capability" : "--committed-response-capability"]);
                ToolProcessResult capability = await InvokeCoreAsync(probe, true).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (capability.StartedAndRunning || capability.ExitCode != 0 || capability.OutputTruncated ||
                    capability.StandardError.Length != 0 ||
                    !capability.StandardOutput.AsSpan().SequenceEqual(streamReceipt
                        ? "CW-CLAIM/1 pipe-v3 32 private-file/v2 524288 attempt-mac-v1 stderr-receipt/v1\n"u8
                        : liveClaim ? "CW-CLAIM/1 pipe-v2 32 private-file/v2 524288 attempt-mac-v1\n"u8
                        : "CW-COMMITTED/1 pipe-v1 32 private-file/v2 524288\n"u8))
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                        "Pinned Core does not support the selected committed response transport.");
            }
            guestArgs.InsertRange(guestArgs.IndexOf("--setenv"),
                ["--ro-bind", inputWsl, "/input", "--bind", outputWsl, "/output"]);
            Stopwatch searchElapsed = System.Diagnostics.Stopwatch.StartNew();
            ToolProcessResult process;
            TimeSpan? prefixProcessTimeout = null;
            if (prefixEnabled)
            {
                TimeSpan approvedBudget = preview.MemoryBir!.SearchTimeBudget ?? TimeSpan.FromSeconds(300);
                int deterministicBudgetMs = GetInterruptedRamPrefixBudgetMs(approvedBudget);
                int reserveMs = checked((int)Math.Floor(approvedBudget.TotalMilliseconds) - deterministicBudgetMs);
                if (deterministicBudgetMs <= 0)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.SearchTimedOut,
                        "Approved RAM search time expired during capability negotiation, before candidate search.");
                guestArgs.AddRange(["--ram-prefix-budget-ms", deterministicBudgetMs.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
                prefixProcessTimeout = TimeSpan.FromMilliseconds((long)deterministicBudgetMs + reserveMs);
            }
            string? deliveryChallenge = null;
            using DeliveryKey? deliveryKey = willPublish && preview.Profile.UseDeliveryPipe ? new DeliveryKey() : null;
            string recoveryRoot = Path.Combine(publicationRoot, "recovery");
            if (willPublish)
            {
                deliveryChallenge = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
                guestArgs.InsertRange(guestArgs.IndexOf("--setenv"),
                    ["--setenv", "CW_COMMITTED_RESPONSE_V1", deliveryChallenge]);
            }
            if (deliveryKey is not null)
            {
                Directory.CreateDirectory(recoveryRoot);
                SafeToolPaths.CheckComponentsNoLinks(recoveryRoot, directory: true);
                if (Directory.EnumerateFileSystemEntries(recoveryRoot).Any())
                    throw new InvalidDataException("Core recovery directory is not empty.");
                writableOutputs.Add(outputWsl + "/recovery");
                guestArgs.InsertRange(guestArgs.IndexOf("--setenv"),
                    ["--setenv", "CW_COMMITTED_RESPONSE_V2", streamReceipt ? "pipe-v3" : liveClaim ? "pipe-v2" : "pipe-v1",
                        "--setenv", "CW_PUBLICATION_ATTEMPT_V1", "1"]);
            }
            using SafeFileHandle? recoveryLease = deliveryKey is null ? null : PinnedRuntimeLease.HoldStageRoot(recoveryRoot);
            if (willPublish && preview.PublicationSession is not null)
                pendingAttempt = new(preview, approval);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (willPublish) preview.PublicationSession?.RequireCurrent(preview.PublicationApprovalOrder);
                publicationInvoked = willPublish;
                if (!foldedStopFile)
                    process = await InvokeCoreAsync(guestArgs, false, prefixProcessTimeout, deliveryKey?.Bytes, liveClaim ? deliveryChallenge : null).ConfigureAwait(false);
                else
                {
                    using SafeFileHandle stopDirectory = PinnedRuntimeLease.HoldStageRoot(publicationRoot);
                    string stopPath = Path.Combine(publicationRoot, "ram-stop-request");
                    guestArgs.AddRange(["--ram-cooperative-stop-file", "/output/ram-stop-request"]);
                    Exception? markerError = null;
                    using (cooperativeStop.Register(() =>
                    {
                        try
                        {
                            using FileStream marker = new FileStream(stopPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                        }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                        {
                            Interlocked.Exchange(ref markerError, error);
                        }
                    }))
                    {
                        cooperativeStopAvailable?.Invoke();
                        process = await InvokeCoreAsync(guestArgs, false, prefixProcessTimeout, deliveryKey?.Bytes, liveClaim ? deliveryChallenge : null).ConfigureAwait(false);
                    }
                    if (markerError is not null)
                        throw new IOException("Could not request cooperative RAM search stop.", markerError);
                }
            }
            catch (TimeoutException ex) when ((preview.ArchitectureSearch || preview.MemoryBir?.Intent is not null) && !cancellationToken.IsCancellationRequested)
            {
                throw new CSharpHlsHostException(CSharpHlsHostFailure.SearchTimedOut, "Structural search exceeded the approved host time budget; no candidate was accepted.", ex);
            }
            // Freeze the runner's response before classification or hashing.
            process = process with { StandardOutput = process.StandardOutput.ToArray(), StandardError = process.StandardError.ToArray() };
            Guid? authorizedAttemptId = pendingAttempt?.PublicationAttemptId;
            void RequireAuthorizedClaimReceipt()
            {
                if ((liveClaim || process.PublicationClaimAttemptId is not null) &&
                    (authorizedAttemptId is null || process.PublicationClaimAttemptId != authorizedAttemptId))
                    throw new InvalidDataException("Core returned a receipt without the original authorized publication claim.");
            }

            async Task<(byte[] Response, string Manifest)> ReadPrivateReceiptAsync(string entry)
            {
                RequireAuthorizedClaimReceipt();
                try
                {
                    return await deliveryKey!.ClaimAsync(recoveryRoot, entry, deliveryChallenge!, requestSha,
                        process.PublicationClaimAttemptId, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception error) when (process.PublicationClaimAttemptId is { } attemptId &&
                    error is (IOException or InvalidDataException or UnauthorizedAccessException))
                {
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                        "The private Core receipt could not be verified after the live publication claim.", error)
                    {
                        PublicationAttemptId = attemptId
                    };
                }
            }

            string[] ReadRecoveryEntries()
            {
                try { return Directory.EnumerateFileSystemEntries(recoveryRoot).Take(2).ToArray(); }
                catch (Exception error) when (process.PublicationClaimAttemptId is { } attemptId &&
                    error is (IOException or UnauthorizedAccessException))
                {
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                        "The private Core receipt directory could not be read after the live publication claim.", error)
                    {
                        PublicationAttemptId = attemptId
                    };
                }
            }

            if (authorizedAttemptId is { } authorizedAttempt &&
                process.PublicationClaimAttemptId != authorizedAttempt)
                throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                    "The launcher result does not match the authorized Core claim.")
                {
                    PublicationAttemptId = authorizedAttempt
                };
            if (process.PublicationClaimAttemptId is not null || liveClaim && process.ExitCode == 0)
                RequireAuthorizedClaimReceipt();
            int? recoveredLauncherExit = null;
            string? confirmedManifest = null;
            string? originalStdoutPin = null;
            int? stdoutPrefixBytes = null;
            string? recoveryChannel = null;
            if (streamReceipt && pendingAttempt is not null && process.PublicationClaimAttemptId is { } streamAttempt &&
                !process.StartedAndRunning && !process.OutputTruncated &&
                process.StandardError.AsSpan().StartsWith("CW-STREAM-RECEIPT/1\n"u8))
            {
                cancellationToken.ThrowIfCancellationRequested();
                RequireAuthorizedClaimReceipt();
                if (ReadRecoveryEntries().Length != 0)
                    throw new InvalidDataException("Stream receipt conflicts with a private recovery entry.");
                (byte[] response, string streamManifest) = deliveryKey!.ClaimStream(process.StandardError,
                    deliveryChallenge!, requestSha, streamAttempt, cancellationToken);
                pendingAttempt.HoldAuthenticatedResponse(response, requestSha, streamManifest, process.ExitCode,
                    process.OutputTruncated, streamAttempt);
                if (process.ExitCode != 2 || process.StandardOutput.Length != 0)
                    throw new InvalidDataException("The authenticated stream receipt is retained; the process outcome prevents admission.");
                confirmedManifest = streamManifest;
                originalStdoutPin = process.CapturedStdoutSha256;
                recoveryChannel = "stderr-receipt/v1";
                process = process with { ExitCode = 0, StandardOutput = response };
            }
            if (confirmedManifest is null && deliveryChallenge is not null && process.ExitCode == 0 && !process.StartedAndRunning &&
                !process.OutputTruncated && (process.StandardOutput.Length == 0 || deliveryKey is not null))
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool legacy = deliveryKey is null;
                bool incomplete = process.StandardOutput.Length == 0 || process.StandardOutput[^1] != (byte)'\n';
                string? recoveryEntry = null;
                if (!legacy)
                {
                    string[] entries = ReadRecoveryEntries();
                    string? entry = entries.Length == 1 ? Path.GetFileName(entries[0]) : null;
                    bool requiresClaimReceipt = process.PublicationClaimAttemptId is not null;
                    if (requiresClaimReceipt && (!IsCommittedRecoveryEntry(entry) || process.StandardError.Length != 0))
                        throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                            "The live publication claim did not deliver a unique private Core receipt.")
                        {
                            PublicationAttemptId = process.PublicationClaimAttemptId
                        };
                    if (entries.Length > 1 || entries.Length == 1 && !IsCommittedRecoveryEntry(entry) ||
                        incomplete && (entry is null || process.StandardError.Length != 0))
                        throw new InvalidDataException("Unexpected Core recovery output.");
                    if (entry == "committed.v2" || incomplete || requiresClaimReceipt)
                        recoveryEntry = entry;
                }
                // Core generates this authenticated frame only after workspace commit.
                // A failed delivery rename can leave the complete frame at its source.
                if (legacy || recoveryEntry is not null)
                {
                    (byte[] Response, string Manifest) recovered = legacy
                        ? ReadCommittedResponse(process.StandardError, deliveryChallenge, requestSha)
                        : await ReadPrivateReceiptAsync(recoveryEntry!).ConfigureAwait(false);
                    confirmedManifest = recovered.Manifest;
                    if (!legacy)
                        pendingAttempt?.HoldAuthenticatedResponse(recovered.Response, requestSha, recovered.Manifest,
                            process.ExitCode, process.OutputTruncated, process.PublicationClaimAttemptId);
                    if (!incomplete)
                    {
                        if (!recovered.Response.AsSpan().SequenceEqual(process.StandardOutput))
                            throw new InvalidDataException("Stdout conflicts with the committed Core response.");
                    }
                    else
                    {
                        if (process.StandardOutput.Length >= recovered.Response.Length ||
                            !recovered.Response.AsSpan().StartsWith(process.StandardOutput))
                            throw new InvalidDataException("Partial stdout conflicts with the committed Core response.");
                        if (process.StandardOutput.Length > 0) stdoutPrefixBytes = process.StandardOutput.Length;
                        recoveryChannel = legacy ? "stderr/v1" : "private-file/v2";
                        originalStdoutPin = process.CapturedStdoutSha256;
                        process = process with { StandardOutput = recovered.Response };
                    }
                }
            }
            // The private frame establishes the Core outcome. The launcher
            // outcome and captured streams still determine eligibility for admission.
            if (pendingAttempt is not null && deliveryKey is not null && deliveryChallenge is not null &&
                !process.StartedAndRunning && (process.ExitCode != 0 || process.OutputTruncated) &&
                !cancellationToken.IsCancellationRequested)
            {
                string[] entries = ReadRecoveryEntries();
                if (entries.Length == 1 && Path.GetFileName(entries[0]) is { } entry && IsCommittedRecoveryEntry(entry))
                {
                    (byte[] Response, string Manifest) recovered = await ReadPrivateReceiptAsync(entry).ConfigureAwait(false);
                    pendingAttempt.HoldAuthenticatedResponse(recovered.Response, requestSha, recovered.Manifest,
                        process.ExitCode, process.OutputTruncated, process.PublicationClaimAttemptId);
                    if (!recovered.Response.AsSpan().StartsWith(process.StandardOutput))
                        throw new InvalidDataException("Captured stdout conflicts with the authenticated Core response.");
                    if (process.OutputTruncated || process.StandardError.Length != 0 ||
                        !IsRecoverableProcessExit(process.ExitCode))
                        throw new InvalidDataException("The authenticated Core result is retained; the process outcome prevents admission.");

                    recoveredLauncherExit = process.ExitCode;
                    confirmedManifest = recovered.Manifest;
                    originalStdoutPin = process.CapturedStdoutSha256;
                    stdoutPrefixBytes = process.StandardOutput.Length;
                    recoveryChannel = "private-file/v2";
                    // Existing result readers consume the authenticated Core result.
                    // Preserve the launcher exit separately in the host receipt.
                    process = process with { ExitCode = 0, StandardOutput = recovered.Response };
                }
            }
            deliveryKey?.Dispose(); // No later admission or refusal handling needs the pipe secret.
            // An uncertain commit takes precedence over cancellation and ordinary refusals
            // in either stream. Preserve the private handoff even if delivery was canceled.
            if (publicationInvoked && process.ExitCode == 2 && !process.OutputTruncated)
            {
                ReadCoreRefusal(process.StandardOutput, null, true, deliveryKey is null ? null : deliveryChallenge,
                    process.PublicationClaimAttemptId);
                ReadCoreRefusal(process.StandardError, null, true, deliveryKey is null ? null : deliveryChallenge,
                    process.PublicationClaimAttemptId);
            }
            if (process.PublicationClaimAttemptId is { } unconfirmedClaim && confirmedManifest is null)
                throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                    "The live publication claim ended without an authenticated Core receipt.")
                {
                    PublicationAttemptId = unconfirmedClaim
                };

            bool interruptedPrefixResponse = prefixEnabled && !process.OutputTruncated && (process.ExitCode is 2 or 130) &&
                process.StandardOutput.Length > 0 && HasRamPrefixSchema(process.StandardOutput);
            if (!interruptedPrefixResponse) cancellationToken.ThrowIfCancellationRequested();
            if (process.OutputTruncated)
                throw new InvalidDataException("Core producer exceeded the bounded stdout/stderr capture limit.");
            // This digest pins the response bytes used by catalog and gateway readers.
            string stdoutSha256 = process.CapturedStdoutSha256;
            if (interruptedPrefixResponse)
            {
                if (process.StandardError.Length != 0)
                    throw new InvalidDataException("Interrupted RAM search returned conflicting stderr.");
                if (Directory.EnumerateFileSystemEntries(Path.Combine(publicationRoot, "workspace")).Any())
                    throw new InvalidDataException("Interrupted RAM search wrote a publication.");
                CSharpHlsMemoryBirInput prefixInput = preview.MemoryBir!;
                CSharpHlsStageCheckpoint prefixBir = prefixInput.ResumeCheckpoint!;
                string snapshot = preview.BoundMemorySnapshotSha256!;
                TimeSpan approvedBudget = prefixInput.SearchTimeBudget ?? TimeSpan.FromSeconds(300);
                TimeSpan remaining = approvedBudget - searchElapsed.Elapsed;
                if (remaining <= TimeSpan.Zero)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.SearchTimedOut,
                        "Approved RAM search time expired before interrupted prefix verification.");
                using CancellationTokenSource verificationBudget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                verificationBudget.CancelAfter(remaining);
                CancellationToken verificationToken = verificationBudget.Token;
                StudioRamSearchPrefixV1 prefix;
                try
                {
                    RamBirPins inspectedBir = InspectRamBir(prefixBir.Bytes, expectedSemanticSnapshotSha256: snapshot,
                        token: verificationToken, requireBoundSnapshot: true)!;
                    prefix = StudioRamSearchPrefixV1.Read(process.StandardOutput, requestSha.ToLowerInvariant(),
                        snapshot, prefixBir.Sha256.ToLowerInvariant(), inspectedBir.BoundarySha256,
                        prefixInput.Intent!, process.ExitCode, prefixIncludesSchedule, verificationToken);
                    foreach (StudioRamSearchPrefixRowV1 row in prefix.Rows)
                    {
                        RamLineage lineage = await ReadRamLineageAsync(stageStoreRoot, prefix.BirCheckpointSha256,
                            row.ArchitectureCheckpointSha256, row.HwirCheckpointSha256, row.HwirSha256,
                            row.Selection == "dedicated" ? null : row.Selection, 64 * 1024 * 1024,
                            verificationToken, expectedBir: prefix.BirSha256,
                            expectedSemanticSnapshot: snapshot,
                            identity: prefixIncludesSchedule
                                ? new(row.Selection, row.ArchitectureCheckpointSha256, row.HwirCheckpointSha256,
                                    row.HwirSha256, row.ScheduleSha256, row.RtlSha256)
                                : null).ConfigureAwait(false);
                        RamBirPins checkedBir = InspectRamBir(lineage.BirManifest,
                            expectedSemanticSnapshotSha256: snapshot, token: verificationToken, requireBoundSnapshot: true)!;
                        if (!EqualDigest(checkedBir.BoundarySha256, prefix.BirSha256))
                            throw new InvalidDataException("Interrupted RAM prefix checkpoint differs from the pinned BIR.");
                    }
                    verificationToken.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && verificationBudget.IsCancellationRequested)
                {
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.SearchTimedOut,
                        "Approved RAM search time expired during interrupted prefix verification.");
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (searchElapsed.Elapsed >= approvedBudget)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.SearchTimedOut,
                        "Approved RAM search time expired before interrupted prefix delivery.");
                preview.PublicationSession?.RequireCurrent(preview.PublicationApprovalOrder);
                cancellationToken.ThrowIfCancellationRequested();
                throw new CSharpHlsHostException(prefix.Status == "Cancelled"
                        ? CSharpHlsHostFailure.Cancelled : CSharpHlsHostFailure.SearchTimedOut,
                    $"Interrupted RAM search · {prefix.Status} · {prefix.CompletedSelectionCount} selections completed · {prefix.Rows.Length} checkpoint sets verified · Publication NotRun · Verification NotRun")
                { PartialRamSearch = prefix };
            }
            if (process.ExitCode == 2)
            {
                // Admission can fail before a search report exists. Schema-bearing
                // partial reports continue through the corresponding strict reader.
                ThrowIfCoreRefusal(process.StandardOutput, preview);
                ThrowIfCoreRefusal(process.StandardError, preview);
                if (preview.Schedule is { ScalarV2: true } or { Elastic.Persistent: true } &&
                    process.StandardOutput.Length > 0 && process.StandardOutput[0] == (byte)'{')
                {
                    if (Directory.EnumerateFileSystemEntries(Path.Combine(publicationRoot, "workspace")).Any())
                        throw new InvalidDataException("Failed stage run wrote a publication.");
                    try
                    {
                        _ = CSharpHlsScalarStage.Observe(process.StandardOutput, preview, stdoutSha256, approval.Nonce);
                    }
                    catch (ScalarBackendFailure partial)
                    {
                        byte[] bytes = await CSharpHlsElasticStore.ReadAsync(stageStoreRoot, partial.Address,
                            partial.Keys, cancellationToken).ConfigureAwait(false);
                        throw new CSharpHlsHostException(CSharpHlsHostFailure.ProcessFailed, partial.Message, partial)
                            { PartialScalarHwir = new(partial.Address, bytes) };
                    }
                    throw new InvalidDataException("Core returned a success report with a failure exit code.");
                }
            }
            if (describe is not null)
            {
                if (process.ExitCode is not (0 or 2) || process.StandardOutput.Length == 0 ||
                    Directory.EnumerateFileSystemEntries(Path.Combine(publicationRoot, "workspace")).Any())
                    throw new InvalidDataException($"Architecture search returned no admissible preview (exit {process.ExitCode}).");
                string image = preview.ProducerImageSha256.ToLowerInvariant();
                string source = preview.ProducerSourceSnapshotSha256.ToLowerInvariant();
                string report;
                RamPlan? exact = null;
                if (preview.MemoryBir is { RankedBaseline: { ReportV3: { } baseline } origin } ranked)
                {
                    StudioRankedRamReader.Result decision = StudioRankedRamReader.Read(process.StandardOutput, process.ExitCode, requestSha,
                        baseline.SnapshotSha256, image, source, ranked.ResumeCheckpoint!.Sha256, ranked.Intent!,
                        ranked.RankedPriorities!, baseline);
                    report = decision.Summary;
                    if (decision.Candidate is { } winner && decision.RtlSha256 is { } rtl)
                    {
                        int maximum = architectureLimits!.MaximumPublishedBankElements;
                        if (baseline.Banks.Any(bank => bank.Elements > maximum))
                            report += $"\nPublication blocked · runtime allows at most {maximum} elements per cyclic bank.";
                        else
                        {
                            try
                            {
                                RamLineage lineage = await ReadRamLineageAsync(stageStoreRoot, winner.BirCheckpointSha256,
                                    winner.ArchitectureCheckpointSha256, winner.HwirCheckpointSha256, winner.HwirSha256,
                                    winner.Metrics.SharedOpcode, 64 * 1024 * 1024, cancellationToken,
                                    expectedBir: winner.BirSha256).ConfigureAwait(false);
                                exact = new(origin, winner, lineage.ArchitectureManifest, lineage.HwirManifest)
                                    { RankedReportSha256 = stdoutSha256, RankedRtlSha256 = rtl, RankedReport = process.StandardOutput };
                            }
                            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
                            {
                                report += $"\nPublication blocked · exact ranked checkpoints unavailable or invalid ({error.GetType().Name}).";
                            }
                        }
                    }
                }
                else
                    report = StudioTemporalReader.Describe(process.StandardOutput, process.ExitCode, requestSha,
                        ReadApprovedCompanionSnapshot(preview.RequestBytes), image, source,
                        preview.Schedule!.Sha256, preview.Schedule.TemporalEdges!.Value);
                cancellationToken.ThrowIfCancellationRequested();
                string checkpoint = preview.MemoryBir?.RankedBaseline is not null
                    ? preview.MemoryBir.ResumeCheckpoint!.Sha256
                    : preview.Schedule!.Sha256;
                describe(new($"{report}\nRequest {requestSha}\nCheckpoint {checkpoint}\nProducer image {image}\nProducer source {source}\nReport {stdoutSha256}", exact));
                return (null, null, null);
            }
            StudioCSharpHlsBackendFailure? backend = null;
            if (process.ExitCode == 2 && process.StandardOutput.Length is > 0 and <= CSharpHlsBackendFailureReader.MaximumBytes)
            {
                string? expectedSnapshot = preview.ClockedProfile == "hwp-clocked-sync-enable-v1" || preview.Schedule is not null
                    ? ReadApprovedCompanionSnapshot(UnwrapTransition(preview.RequestBytes)) : preview.MemoryBir?.PhysicalPlan?.SnapshotSha256;
                backend = CSharpHlsBackendFailureReader.TryRead(2, process.StandardOutput, preview.RequestSha256, expectedSnapshot);
            }
            if (preview.MemoryBir is { ResumeCheckpoint: { } bir } intent &&
                (intent.Intent is not null || intent.Search is not null) &&
                (process.ExitCode == 0 || process.ExitCode == 2 && process.StandardOutput.Length > 0 && backend is null ||
                    foldedCancellation && process.ExitCode == 130 && process.StandardOutput.Length > 0))
            {
                if (negotiated is null || Directory.EnumerateFileSystemEntries(Path.Combine(publicationRoot, "workspace")).Any())
                    throw new InvalidDataException("RAM exploration requires a negotiated contract and no publication.");
                StudioRamStructuralReport? legacy = null;
                StudioRamStructuralReportV3? current = null;
                StudioRamPortLineage? portLineage = null;
                StudioRamStructuralV5? structuralIdentity = null;
                StudioRamFoldedSearchV1? foldedSearch = null;
                if (intent.Intent is { } foldedIntent && preview.Profile.RamStructuralFormat is StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2)
                {
                    foldedSearch = StudioRamFoldedSearchV1.Read(process.StandardOutput, preview.RequestSha256.ToLowerInvariant(),
                        preview.BoundMemorySnapshotSha256 ?? throw new InvalidDataException("Missing bound memory snapshot."),
                        bir.Sha256.ToLowerInvariant(), foldedIntent, process.ExitCode, foldedV2, allowCancellation: foldedCancellation);
                    structuralIdentity = foldedSearch.Baseline;
                    portLineage = structuralIdentity.Lineage;
                    current = portLineage.Report;
                }
                else if (intent.Intent is { } approvedV5 && preview.Profile.RamStructuralFormat == StudioRamStructuralV5.Format)
                {
                    structuralIdentity = StudioRamStructuralV5.Read(process.StandardOutput, preview.RequestSha256.ToLowerInvariant(),
                        preview.BoundMemorySnapshotSha256 ?? throw new InvalidDataException("Missing bound memory snapshot."),
                        bir.Sha256.ToLowerInvariant(), approvedV5, process.ExitCode);
                    portLineage = structuralIdentity.Lineage;
                    current = portLineage.Report;
                }
                else if (intent.Intent is { } approvedV4 && preview.Profile.RamStructuralFormat == StudioRamPortLineage.Format)
                {
                    portLineage = StudioRamPortLineage.Read(process.StandardOutput, preview.RequestSha256.ToLowerInvariant(),
                        preview.BoundMemorySnapshotSha256 ?? throw new InvalidDataException("Missing bound memory snapshot."),
                        bir.Sha256.ToLowerInvariant(), approvedV4, process.ExitCode);
                    current = portLineage.Report;
                }
                else if (intent.Intent is { } approvedV3)
                    current = StudioRamStructuralReportV3.Read(process.StandardOutput, preview.RequestSha256.ToLowerInvariant(),
                        bir.Sha256.ToLowerInvariant(), approvedV3, process.ExitCode);
                else
                    legacy = StudioRamStructuralReport.Read(process.StandardOutput, preview.RequestSha256, bir.Sha256,
                        intent.Search!, intent.Budget, process.ExitCode, negotiated);
                RamExplorationRun exploration = new RamExplorationRun(legacy, stdoutSha256, preview.ProducerImageSha256,
                    preview.ProducerSourceSnapshotSha256, producer.IdentitySha256, approval.Nonce)
                    { ReportV3 = current, Contract = negotiated, FoldedSearch = foldedSearch, SystemRuntime = preview.SystemIdentitySha256,
                        FirtoolRuntime = preview.FirtoolRuntimeIdentitySha256 };
                if ((preview.BoundMemorySnapshotSha256 is { } boundSnapshot &&
                        !EqualDigest(exploration.SnapshotSha256, boundSnapshot)) ||
                    !EqualDigest(exploration.BirSha256, InspectRamBir(bir.Bytes,
                        expectedSemanticSnapshotSha256: preview.BoundMemorySnapshotSha256, token: cancellationToken)!.BoundarySha256))
                    throw new InvalidDataException("Structural response differs from the approved BIR boundary.");
                cancellationToken.ThrowIfCancellationRequested();
                if (current is { Variants.IsEmpty: false } && intent.Intent is { } approvedIntent)
                {
                    TimeSpan timeBudget = intent.SearchTimeBudget ?? TimeSpan.FromSeconds(300);
                    (StudioRamVariantComparisonV1 Value, string? IncompleteReason) comparison = await ReadVerifiedRamComparisonAsync(stageStoreRoot, current, approvedIntent,
                        negotiatedV3 ?? throw new InvalidDataException("RAM v3 capability was not confirmed."),
                        timeBudget - searchElapsed.Elapsed, cancellationToken, portLineage, structuralIdentity,
                        maximumVerifiedRows: foldedSearch is { IsPartial: true } ? foldedSearch.CompletedCount : null).ConfigureAwait(false);
                    exploration = exploration with { VerifiedComparison = comparison.Value,
                        ComparisonIncompleteReason = comparison.IncompleteReason,
                        PortLineage = comparison.IncompleteReason is null && foldedSearch?.IsPartial != true ? portLineage : null,
                        VerifiedPortMappings = portLineage is null ? [] :
                            portLineage.Mappings[..comparison.Value.Rows.Length],
                        VerifiedStructuralIdentities = structuralIdentity is null ? [] :
                            structuralIdentity.Rows[..comparison.Value.Rows.Length],
                        StructuralIdentity = comparison.IncompleteReason is null && foldedSearch?.IsPartial != true ? structuralIdentity : null };
                }
                if (foldedSearch?.IsPartial == true)
                {
                    if (exploration.ComparisonIncompleteReason is not null)
                        throw new CSharpHlsHostException(CSharpHlsHostFailure.SearchTimedOut,
                            "Folded RAM prefix checkpoint verification did not complete within the approved budget.");
                    return (null, null, exploration);
                }
                if (foldedStopFile && cooperativeStop.IsCancellationRequested)
                    return (null, null, exploration);
                // The callback may display a complete refusal. Only a reported candidate can transfer manifests.
                if (choose is not null && await choose(exploration).WaitAsync(cancellationToken).ConfigureAwait(false) is { } row)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (exploration.Disposition != StudioRamDisposition.CandidateFound || !exploration.Variants.Contains(row))
                        throw new InvalidDataException("Selection is outside the approved search.");
                    StudioRamPhysicalPins physicalPins = new StudioRamPhysicalPins(row.Selection, row.BirSha256, row.BirCheckpointSha256,
                        row.ArchitectureCheckpointSha256, row.HwirCheckpointSha256, row.HwirSha256);
                    StudioRamStructuralIdentityRow? selectedIdentity = structuralIdentity?.Rows.Single(item => item.Selection == row.Selection);
                    StudioRamPortMapping? selectedMapping = portLineage?.Mappings.Single(m => m.SelectionId == row.Selection);
                    RamLineage lineage = await ReadRamLineageAsync(stageStoreRoot, row.BirCheckpointSha256,
                        row.ArchitectureCheckpointSha256, row.HwirCheckpointSha256, row.HwirSha256,
                        row.Metrics.SharedOpcode, 64 * 1024 * 1024, cancellationToken, expectedBir: row.BirSha256,
                        portMapping: selectedMapping,
                        expectedSemanticSnapshot: selectedMapping is null && selectedIdentity is null ? null : exploration.SnapshotSha256,
                        comparisonRow: current?.StructuralRows.Single(metrics => metrics.Selection == row.Selection),
                        identity: selectedIdentity)
                        .ConfigureAwait(false);
                    StudioRamVariantComparisonV1? comparison = current is null ? null :
                        StudioRamVariantComparisonReaderV1.ProjectPinnedSelection(current, intent.Intent!,
                            physicalPins,
                            negotiatedV3 ?? throw new InvalidDataException("RAM v3 capability was not confirmed."));
                    StudioRetainedRamPortMapping? retainedMapping = selectedMapping is { Disposition: "Mapped" } && comparison is not null
                        ? StudioRetainedRamPortMapping.Create(exploration.RequestSha256.ToLowerInvariant(),
                            exploration.SnapshotSha256, physicalPins, intent.Intent!.IntentSha256(), stdoutSha256.ToLowerInvariant(), selectedMapping)
                        : null;
                    exploration = exploration with { SelectedPlan = new(exploration, row,
                        lineage.ArchitectureManifest, lineage.HwirManifest, retainedMapping)
                    {
                        StructuralIdentity = selectedIdentity,
                        FoldedWriteback = foldedSearch?.Alternatives.Single(item => item.Selection == row.Selection) is
                            { Disposition: "CandidateOnly" } foldedCandidate
                            ? PrepareFoldedWriteback(lineage, current!.Loop, row, foldedCandidate, stdoutSha256.ToLowerInvariant(), cancellationToken) : null,
                        RetainedComparison = comparison is null ? null : new(comparison, intent.Intent!.IntentSha256())
                        {
                            Report = new(preview.Profile.RamStructuralFormat, stdoutSha256.ToLowerInvariant(), intent.Intent),
                            ReportBytes = process.StandardOutput,
                            StructuralIdentity = selectedIdentity
                        }
                    } };
                }
                cancellationToken.ThrowIfCancellationRequested();
                return (null, null, exploration);
            }
            if (process.ExitCode != 0)
            {
                if (process.ExitCode == 2 &&
                    preview.MemoryBir is { Writeback: { Stop: CSharpHlsStopStage.Rtl } failedWriteback,
                        PhysicalPlan: { } writebackParent } &&
                    ReadWritebackBackendFailure(failedWriteback, writebackParent) is { } writebackPartial)
                {
                    if (Directory.EnumerateFileSystemEntries(Path.Combine(publicationRoot, "workspace")).Any())
                        throw new InvalidDataException("Failed writeback stage wrote a publication.");
                    RequireWritebackParent(failedWriteback, writebackPartial);
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.ProcessFailed,
                        "Core RTL backend failed after producing verified writeback stage bytes.")
                    {
                        PartialRamWriteback = writebackPartial,
                        RetainedStages = Array.AsReadOnly(new[]
                        {
                            new CSharpHlsPartialRamStage("lowered HWIR", writebackPartial.HwirSha256,
                                writebackPartial.Hwir.AsSpan().ToArray())
                        })
                    };
                }
                if (backend is { } failure)
                {
                    if (preview.MemoryBir?.PhysicalPlan is { } failedPlan && failure.PartialStages is { } failedStages &&
                        (!EqualDigest(failedStages.Architecture.CheckpointSha256, failedPlan.ArchitectureCheckpointSha256) ||
                         !EqualDigest(failedStages.Hwir.CheckpointSha256, failedPlan.HwirCheckpointSha256) ||
                         !EqualDigest(failedStages.ArtifactSha256, failedPlan.HwirSha256)))
                        throw new InvalidDataException("Backend partial artifacts belong to another plan.");
                    IReadOnlyList<CSharpHlsPartialRamStage>? stages = null;
                    string? partialDiagnostic = null;
                    if (failure.PartialStages is { } partial && preview.MemoryBir is { } memory && useStageStore)
                    {
                        try
                        {
                            stages = await ReadPartialRamStagesAsync(stageStoreRoot, partial, memory,
                                failure.FailedSelection, cancellationToken).ConfigureAwait(false);
                        }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                            InvalidDataException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
                        {
                            partialDiagnostic = "EvidenceUnavailable · " + error.Message;
                        }
                    }
                    throw new CSharpHlsBackendException(failure, stages, partialDiagnostic);
                }
                string diagnostic = (process.StderrText + " " + process.StdoutText).Trim();
                if (diagnostic.Length > 768) diagnostic = diagnostic[..768];
                throw new CSharpHlsHostException(process.ExitCode switch
                {
                    130 => CSharpHlsHostFailure.Cancelled,
                    2 => CSharpHlsHostFailure.Refused,
                    _ => CSharpHlsHostFailure.ProcessFailed
                }, "Core producer (exit " +
                    process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + "): " + diagnostic);
            }

            StudioRamWritebackPins WritebackPins(CSharpHlsRamWritebackInput input, PhysicalRamSelection parent) =>
                new(requestSha, parent.SnapshotSha256.ToLowerInvariant(), preview.ProducerImageSha256.ToLowerInvariant(),
                    preview.ProducerSourceSnapshotSha256.ToLowerInvariant(), parent.Metrics.BirSha256.ToLowerInvariant(),
                    parent.ArchitectureCheckpointSha256.ToLowerInvariant(), parent.HwirCheckpointSha256.ToLowerInvariant(),
                    parent.HwirSha256.ToLowerInvariant(), input.CertificateSha256, input.Stop.ToString())
                { BankImages = input.SharedBankImages, BirOperations = input.BirOperations,
                    ParentLatchImages = input.ParentLatchImages, ParentHwir = input.ParentHwir,
                    HeaderFusionTransfers = input.HeaderFusionTransfers, ApprovedLoweredHwirSha256 = input.HwirSha256,
                    ApprovedMemoryMappingSha256 = input.ApprovedMemoryMappingSha256,
                    MemoryMappingAccesses = input.MemoryMappingAccesses };
            StudioRamWritebackStage? ReadWritebackBackendFailure(CSharpHlsRamWritebackInput input, PhysicalRamSelection parent)
            {
                StudioRamWritebackPins pins = WritebackPins(input, parent);
                return input.SharedHeaderFusion && input.MemoryMappingAccesses is not null && input.SharedAllocation is { } sharedMapped
                    ? CSharpHlsRamWritebackReader.TryReadSharedHeaderFusionMappingBackendFailure(process.StandardError, pins, sharedMapped, cancellationToken)
                    : input.SharedHeaderFusion && input.SharedAllocation is { } sharedFolded
                    ? CSharpHlsRamWritebackReader.TryReadSharedHeaderFusionBackendFailure(process.StandardError, pins, sharedFolded, cancellationToken)
                    : input.MemoryMappingAccesses is not null && input.DedicatedAllocation is { } mapped
                    ? CSharpHlsRamWritebackReader.TryReadHeaderFusionMappingBackendFailure(process.StandardError, pins, mapped, cancellationToken)
                    : input.HeaderFusion && input.DedicatedAllocation is { } fused
                    ? CSharpHlsRamWritebackReader.TryReadHeaderFusionBackendFailure(process.StandardError, pins, fused, cancellationToken)
                    : input.DedicatedAllocation is { } dedicated
                    ? CSharpHlsRamWritebackReader.TryReadDedicatedFullBirBackendFailure(process.StandardError, pins, dedicated, cancellationToken)
                    : input.SharedAllocation is { } shared
                        ? CSharpHlsRamWritebackReader.TryReadSharedBackendFailure(process.StandardError, pins, shared, input.FullBirSchedule, cancellationToken)
                        : null;
            }

            static void RequireWritebackParent(CSharpHlsRamWritebackInput input, StudioRamWritebackStage observed)
            {
                if (input.HwirSha256 is { } hwir && !string.Equals(hwir, observed.HwirSha256, StringComparison.Ordinal))
                    throw new InvalidDataException("Writeback differs from the approved HWIR replay pin.");
                if ((input.SharedAllocation is not null || input.DedicatedAllocation is not null) &&
                    (input.SharedPhases != (observed.Plan.HeaderPhase, observed.Plan.LatchPhase) ||
                     !input.SharedRegisters.SequenceEqual(observed.Plan.Registers, StringComparer.Ordinal)))
                    throw new InvalidDataException("Writeback differs from the saved loop or written bank registers.");
            }

            if (preview.StopAfter is { } requested)
            {
                if (Directory.EnumerateFileSystemEntries(Path.Combine(publicationRoot,"workspace")).Any())
                    throw new InvalidDataException("Stage-only run wrote a publication.");
                if (preview.MemoryBir is { Writeback: { } writebackStop, PhysicalPlan: { } parent,
                    ResumeCheckpoint: { } parentBir })
                {
                    StudioRamWritebackPins pins = WritebackPins(writebackStop, parent);
                    StudioRamWritebackStage observed = writebackStop.SharedHeaderFusion && writebackStop.MemoryMappingAccesses is not null && writebackStop.SharedAllocation is { } sharedMapped
                        ? CSharpHlsRamWritebackReader.ReadSharedHeaderFusionMappingStage(process.StandardOutput, pins, sharedMapped, cancellationToken)
                        : writebackStop.SharedHeaderFusion && writebackStop.SharedAllocation is { } sharedFolded
                        ? CSharpHlsRamWritebackReader.ReadSharedHeaderFusionStage(process.StandardOutput, pins, sharedFolded, cancellationToken)
                        : writebackStop.MemoryMappingAccesses is not null && writebackStop.DedicatedAllocation is { } mappedWriteback
                        ? CSharpHlsRamWritebackReader.ReadHeaderFusionMappingStage(process.StandardOutput, pins, mappedWriteback, cancellationToken)
                        : writebackStop.HeaderFusion && writebackStop.DedicatedAllocation is { } foldedWriteback
                        ? CSharpHlsRamWritebackReader.ReadHeaderFusionStage(process.StandardOutput, pins, foldedWriteback, cancellationToken)
                        : writebackStop.DedicatedAllocation is { } dedicatedWriteback
                        ? CSharpHlsRamWritebackReader.ReadDedicatedFullBirStage(process.StandardOutput, pins, dedicatedWriteback, cancellationToken)
                        : writebackStop.SharedAllocation is { } shared
                            ? CSharpHlsRamWritebackReader.ReadSharedStage(process.StandardOutput, pins, shared, writebackStop.FullBirSchedule, cancellationToken)
                        : CSharpHlsRamWritebackReader.ReadStage(process.StandardOutput, pins, writebackStop.BirBoundSchedule);
                    RequireWritebackParent(writebackStop, observed);
                    IReadOnlyList<CSharpHlsStageKey> keys = InspectRamBir(parentBir.Bytes, expectedSemanticSnapshotSha256: parent.SnapshotSha256, token: cancellationToken)!.Keys;
                    cancellationToken.ThrowIfCancellationRequested();
                    return (null, new CSharpHlsStageObservation(requested, observed.Invocation, observed.RequestSha256,
                        observed.SnapshotSha256, keys[0].Sha256, keys[1].Sha256, null, observed.HwirSha256,
                        observed.RtlSha256, stdoutSha256, approval.Nonce)
                    {
                        RamWriteback = observed,
                        StageKeys = keys,
                        ResumedCheckpointSha256 = parent.HwirCheckpointSha256,
                        ProducerImageSha256 = preview.ProducerImageSha256,
                        ProducerSourceSnapshotSha256 = preview.ProducerSourceSnapshotSha256,
                        ProducerRuntimeIdentitySha256 = producer.IdentitySha256,
                        SystemRuntimeIdentitySha256 = preview.SystemIdentitySha256,
                        FirtoolRuntimeIdentitySha256 = firtoolRuntime.IdentitySha256,
                        ProducerReport = process.StandardOutput
                    }, null);
                }
                if (preview.Schedule is { ScalarV2: true } or { Elastic.Persistent: true })
                {
                    CSharpHlsStageObservation observed;
                    if (preview.Schedule.ScalarV2)
                        observed = CSharpHlsScalarStage.Observe(process.StandardOutput, preview, stdoutSha256, approval.Nonce);
                    else
                    {
                        using JsonDocument elasticDoc = JsonDocument.Parse(process.StandardOutput,
                            new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
                        observed = ReadPersistentElastic(elasticDoc.RootElement, preview.Schedule.Elastic!, preview, stdoutSha256, approval.Nonce);
                        string parentPin = elasticDoc.RootElement.GetProperty("coreCheckpointSha256").GetString()!;
                        byte[] parentBytes = await CSharpHlsElasticStore.ReadAsync(stageStoreRoot, parentPin,
                            observed.StageKeys.Take(6).ToArray(), cancellationToken).ConfigureAwait(false);
                        observed = observed with { Elastic = observed.Elastic! with { RtlParent = new(parentPin, parentBytes) } };
                    }
                    string address = observed.Elastic?.CheckpointSha256 ?? observed.CheckpointSha256 ??
                        throw new InvalidDataException("Missing retained stage address.");
                    byte[] entry = await CSharpHlsElasticStore.ReadAsync(stageStoreRoot, address, observed.StageKeys, cancellationToken).ConfigureAwait(false);
                    if (observed.Elastic?.RtlParent is { } retainedParent)
                        CSharpHlsElasticStore.RequireResult(observed, entry, retainedParent.Bytes, cancellationToken);
                    if ((preview.Schedule.ScalarMappingV3 || preview.Schedule.ScalarMappingV4) && observed.FixedMapping is not null &&
                        requested is CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl)
                        observed = observed with { FixedMapping = CSharpHlsScalarStage.ConfirmMaterializedMapping(
                            observed, entry, cancellationToken) };
                    return (null, observed with { CheckpointSha256 = address, CheckpointBytes = entry, ProducerReport = process.StandardOutput,
                        ResumedCheckpointSha256 = preview.Schedule.Elastic?.ReplaySha256 ?? preview.ResumeCheckpointSha256 }, null);
                }
                using JsonDocument report = JsonDocument.Parse(process.StandardOutput, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
                JsonElement row = report.RootElement;
                if (preview.Schedule?.Elastic is { } topology)
                {
                    CSharpHlsStageObservation observation = ReadElastic(row, topology, preview, stdoutSha256, approval.Nonce);
                    cancellationToken.ThrowIfCancellationRequested();
                    return (null, observation, null);
                }
                if (preview.MemoryBir is { StopAfterBir: true })
                {
                    if (requested != CSharpHlsStopStage.Bir || row.ValueKind != JsonValueKind.Object ||
                        row.GetProperty("schema").GetString() != "circuitweave.memory-bir-stage-result/v1" ||
                        row.GetProperty("stage").GetString() != "Bir" || row.GetProperty("status").GetString() != "CandidateOnly" ||
                        row.GetProperty("publication").GetString() != "NotRun" || row.GetProperty("verification").GetString() != "NotRun" ||
                        row.GetProperty("independentlyVerified").GetBoolean() || row.GetProperty("invocation").GetGuid() == Guid.Empty ||
                        !EqualDigest(row.GetProperty("requestSha256").GetString()!, preview.RequestSha256) ||
                        !EqualDigest(row.GetProperty("producerImageSha256").GetString()!, preview.ProducerImageSha256) ||
                        !EqualDigest(row.GetProperty("producerSourceSnapshotSha256").GetString()!, preview.ProducerSourceSnapshotSha256) ||
                        !EqualDigest(row.GetProperty("companionSha256").GetString()!, ReadMemoryBirCompanionSha256(preview.RequestBytes)))
                        throw new InvalidDataException("Memory BIR stage report differs from the approved RAM request.");
                    string memorySnapshot = row.GetProperty("snapshotSha256").GetString() ?? "";
                    if (memorySnapshot.Length != 64 || !memorySnapshot.All(Uri.IsHexDigit))
                        throw new InvalidDataException("Memory BIR stage snapshot pin is malformed.");
                    JsonElement keys = row.GetProperty("stages").GetProperty("keys");
                    IReadOnlyList<CSharpHlsStageKey> memoryKeys = ReadMemoryBirStageKeys(keys);
                    string checkpointDigest = row.GetProperty("checkpointSha256").GetString() ?? "";
                    if (checkpointDigest.Length != 64 || !checkpointDigest.All(Uri.IsHexDigit) ||
                        preview.ResumeCheckpoint is { } expectedMemory && !EqualDigest(checkpointDigest, expectedMemory.Sha256))
                        throw new InvalidDataException("Memory BIR checkpoint does not match its approved identity.");
                    string checkpointFile = Path.GetFullPath(Path.Combine(stageStoreRoot, checkpointDigest.ToLowerInvariant() + ".cw-stage"));
                    string memoryStagePrefix = Path.GetFullPath(stageStoreRoot) + Path.DirectorySeparatorChar;
                    SafeToolPaths.CheckComponentsNoLinks(checkpointFile, directory: false);
                    FileAttributes memoryAttributes = File.GetAttributes(checkpointFile);
                    if (!checkpointFile.StartsWith(memoryStagePrefix, StringComparison.OrdinalIgnoreCase) ||
                        (memoryAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                        throw new InvalidDataException("Memory BIR checkpoint is outside the isolated stage store.");
                    await using FileStream memoryStream = new(checkpointFile, FileMode.Open, FileAccess.Read,
                        FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    if (memoryStream.Length is < 1 or > 64L * 1024 * 1024)
                        throw new InvalidDataException("Memory BIR checkpoint exceeds its 64 MiB bound.");
                    byte[] memoryBytes = new byte[checked((int)memoryStream.Length)];
                    await memoryStream.ReadExactlyAsync(memoryBytes, cancellationToken).ConfigureAwait(false);
                    if (memoryStream.ReadByte() != -1 || !EqualDigest(Convert.ToHexString(SHA256.HashData(memoryBytes)), checkpointDigest))
                        throw new InvalidDataException("Memory BIR checkpoint bytes differ from the reported digest.");
                    string? expectedMemorySnapshot = preview.BoundMemorySnapshotSha256 ??
                        (preview.MemoryBir.CaptureFrontendPinnedCheckpoint ? memorySnapshot : null);
                    RamBirPins stored = InspectRamBir(memoryBytes, expectedSemanticSnapshotSha256: expectedMemorySnapshot,
                        token: cancellationToken, requireBoundSnapshot: expectedMemorySnapshot is not null)!;
                    if (preview.BoundMemorySnapshotVersion is { } version && stored.SnapshotVersion != version)
                        throw new InvalidDataException("Memory BIR bytes differ from the selected snapshot format.");
                    if (preview.BoundMemorySnapshotSha256 is { } boundSnapshot &&
                        !EqualDigest(memorySnapshot, boundSnapshot))
                        throw new InvalidDataException("Memory BIR bytes differ from the approved snapshot contract.");
                    IReadOnlyList<CSharpHlsStageKey> storedKeys = stored.Keys;
                    if (!storedKeys.Select(key => key.Sha256).SequenceEqual(memoryKeys.Select(key => key.Sha256),
                            StringComparer.OrdinalIgnoreCase))
                        throw new InvalidDataException("Memory BIR report differs from the retained checkpoint DAG.");

                    return (null, new CSharpHlsStageObservation(CSharpHlsStopStage.Bir,
                        row.GetProperty("invocation").GetGuid(), preview.RequestSha256, memorySnapshot,
                        memoryKeys[0].Sha256, memoryKeys[1].Sha256, null, null, null,
                        stdoutSha256, approval.Nonce)
                    {
                        StageKeys = memoryKeys, ProducerImageSha256 = preview.ProducerImageSha256,
                        ProducerSourceSnapshotSha256 = preview.ProducerSourceSnapshotSha256,
                        ProducerRuntimeIdentitySha256 = producer.IdentitySha256,
                        SystemRuntimeIdentitySha256 = preview.SystemIdentitySha256,
                        FirtoolRuntimeIdentitySha256 = firtoolRuntime.IdentitySha256,
                        ResumedCheckpointSha256 = preview.ResumeCheckpoint?.Sha256,
                        CheckpointSha256 = checkpointDigest.ToLowerInvariant(), CheckpointBytes = memoryBytes,
                        MemoryBirCheckpointSha256 = checkpointDigest.ToLowerInvariant(),
                        MemoryBirCheckpointBytes = memoryBytes,
                        MemoryBirReplayOrigin = (preview.RequestSha256, memorySnapshot)
                    }, null);
                }
                string Pin(string field) => row.GetProperty(field).GetString() is { Length: 64 } s && s.All(Uri.IsHexDigit)
                    ? s : throw new InvalidDataException("Invalid compiler stage pin.");
                using JsonDocument approvedRequest = JsonDocument.Parse(preview.RequestBytes, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
                JsonElement approvedCompanion = approvedRequest.RootElement.GetProperty("companion");
                byte[] stageCompanion = Convert.FromBase64String(approvedCompanion.GetProperty("base64").GetString()!);
                using JsonDocument companionDoc = JsonDocument.Parse(stageCompanion, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
                if (!EqualDigest(Pin("scheduleInputSha256"),preview.ScheduleSha256!) ||
                    !EqualDigest(Pin("producerImageSha256"),preview.ProducerImageSha256) ||
                    !EqualDigest(Pin("producerSourceSnapshotSha256"),preview.ProducerSourceSnapshotSha256) ||
                    !EqualDigest(Pin("companionSha256"),approvedCompanion.GetProperty("sha256").GetString()!) ||
                    !EqualDigest(Pin("companionSha256"),Convert.ToHexString(SHA256.HashData(stageCompanion))) ||
                    !EqualDigest(Pin("snapshotSha256"),companionDoc.RootElement.GetProperty("snapshotSha256").GetString()!) ||
                    row.GetProperty("invocation").GetGuid() == Guid.Empty ||
                    row.GetProperty("schema").GetString() != "circuitweave.compiler-stage-result/v1" ||
                    row.GetProperty("stage").GetString() != requested.ToString() || row.GetProperty("status").GetString() != "CandidateOnly" ||
                    row.GetProperty("publication").GetString() != "NotRun" || row.GetProperty("verification").GetString() != "NotRun" ||
                    row.GetProperty("independentlyVerified").GetBoolean() || !EqualDigest(Pin("requestSha256"),preview.RequestSha256))
                    throw new InvalidDataException("Stage report differs from the approved request.");
                string? Optional(string name, bool required) => required ? Pin(name) : row.GetProperty(name).ValueKind == JsonValueKind.Null
                    ? null : throw new InvalidDataException("Unrequested stage artifact.");
                string? architectureId = Optional("architectureId", requested != CSharpHlsStopStage.Bir);
                IReadOnlyList<CSharpHlsStageKey> stageKeys = ReadApprovedStageKeys(row.GetProperty("stages").GetProperty("keys"),
                    requested, architectureId);
                using JsonDocument selected = JsonDocument.Parse(preview.Schedule!.Bytes,new JsonDocumentOptions { AllowDuplicateProperties = false });
                CSharpHlsScheduleEvidence? certificateEvidence = null;
                if (requested is CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl)
                {
                    JsonElement returnedCertificate = row.GetProperty("certificate");
                    if (returnedCertificate.ValueKind != JsonValueKind.Object ||
                        (preview.ResumeCheckpoint is null && preview.Schedule.ResumeSchedule is null &&
                         (!selected.RootElement.TryGetProperty("certificate", out JsonElement supplied) ||
                          supplied.ValueKind != JsonValueKind.Object || !JsonElement.DeepEquals(supplied, returnedCertificate))))
                        throw new InvalidDataException("Stage result did not use the approved schedule.");
                    certificateEvidence = ReadScheduleEvidence(returnedCertificate, JsonNamingPolicy.CamelCase);
                }
                else if (row.GetProperty("certificate").ValueKind != JsonValueKind.Null)
                    throw new InvalidDataException("Unexpected schedule claim before scheduling.");
                bool dedicated = selected.RootElement.TryGetProperty("dedicatedForwarding",out JsonElement forward) && forward.GetBoolean();
                int? registers = requested is CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl ? row.GetProperty("forwardingRegisters").GetInt32() : null;
                if (row.GetProperty("dedicatedForwarding").GetBoolean() != dedicated || registers is < 0 or > 4096)
                    throw new InvalidDataException("Invalid primary forwarding allocation.");
                CSharpHlsForwardingAlternative? alternative = null;
                if (preview.Schedule.CompareForwarding)
                {
                    JsonElement other = row.GetProperty("alternative");
                    string OtherPin(string key) => other.GetProperty(key).GetString() is { Length: 64 } s && s.All(Uri.IsHexDigit)
                        ? s : throw new InvalidDataException("Invalid alternative pin.");
                    alternative = new(other.GetProperty("invocation").GetGuid(),OtherPin("architectureId"),
                        other.GetProperty("dedicatedForwarding").GetBoolean(),other.GetProperty("forwardingRegisters").GetInt32(),
                        OtherPin("hwirSha256"),requested == CSharpHlsStopStage.Rtl ? OtherPin("rtlSha256") : null);
                    if (!EqualDigest(OtherPin("scheduleSha256"), stageKeys[3].Sha256) ||
                        alternative.Invocation == Guid.Empty || alternative.Invocation == row.GetProperty("invocation").GetGuid() ||
                        alternative.DedicatedForwarding == dedicated || alternative.ForwardingRegisters is < 0 or > 4096 ||
                        EqualDigest(alternative.ArchitectureId,Pin("architectureId")) ||
                        requested != CSharpHlsStopStage.Rtl && other.GetProperty("rtlSha256").ValueKind != JsonValueKind.Null)
                        throw new InvalidDataException("Inconsistent storage comparison.");
                }
                else if (row.GetProperty("alternative").ValueKind != JsonValueKind.Null)
                    throw new InvalidDataException("Unexpected alternative architecture.");
                CSharpHlsStoredSchedule? storedSchedule = null;
                if (useScheduleStore)
                {
                    CSharpHlsStageKey scheduleKey = stageKeys[3];
                    if (preview.Schedule.ResumeSchedule is { } expected && expected.StageKey != scheduleKey.Sha256)
                        throw new InvalidDataException("Reopened Schedule returned a different stage key.");
                    string path = Path.Combine(scheduleStoreRoot, scheduleKey.Sha256 + ".cw-schedule");
                    SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
                    await using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (file.Length is < 1 or > MaximumStoredScheduleBytes)
                        throw new InvalidDataException("Schedule entry exceeds the Core store limit.");
                    byte[] bytes = new byte[(int)file.Length];
                    await file.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
                    if (file.ReadByte() != -1 || (preview.Schedule.ResumeSchedule is { } saved &&
                        !bytes.AsSpan().SequenceEqual(saved.Bytes.Span)))
                        throw new InvalidDataException("Schedule store entry changed.");
                    CSharpHlsScheduleEvidence storedEvidence = ReadStoredSchedule(bytes, scheduleKey.Sha256, stageKeys[1].Sha256);
                    if (certificateEvidence is null || storedEvidence.ProblemSha256 != certificateEvidence.ProblemSha256 ||
                        !storedEvidence.Assignments.SequenceEqual(certificateEvidence.Assignments))
                        throw new InvalidDataException("Stored schedule certificate differs from the stage report.");
                    storedSchedule = new(scheduleKey.Sha256, bytes);
                }
                string? checkpointSha = null;
                byte[]? checkpoint = null;
                if (exportCheckpoint)
                {
                    string expectedCheckpointSha = Pin("checkpointSha256").ToLowerInvariant();
                    string checkpointLeaf = expectedCheckpointSha + ".cw-stage";
                    if (!SafeRelative(checkpointLeaf) ||
                        !expectedCheckpointSha.All(Uri.IsHexDigit) ||
                        expectedCheckpointSha.Length != 64)
                        throw new InvalidDataException("Invalid compiler stage checkpoint digest.");
                    string checkpointPath = Path.GetFullPath(Path.Combine(stageStoreRoot, checkpointLeaf));
                    string stagePrefix = Path.GetFullPath(stageStoreRoot) + Path.DirectorySeparatorChar;
                    SafeToolPaths.CheckComponentsNoLinks(checkpointPath, directory: false);
                    FileAttributes checkpointAttributes = File.GetAttributes(checkpointPath);
                    if (!checkpointPath.StartsWith(stagePrefix, StringComparison.OrdinalIgnoreCase) ||
                        (checkpointAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                        throw new InvalidDataException("Compiler stage checkpoint is not a regular file in the isolated stage store.");
                    await using FileStream checkpointStream = new(checkpointPath, FileMode.Open, FileAccess.Read,
                        FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    if (checkpointStream.Length is < 1 or > 64L * 1024 * 1024)
                        throw new InvalidDataException("Compiler stage checkpoint exceeds its 64 MiB bound.");
                    checkpoint = new byte[checked((int)checkpointStream.Length)];
                    await checkpointStream.ReadExactlyAsync(checkpoint, cancellationToken).ConfigureAwait(false);
                    if (checkpointStream.ReadByte() != -1)
                        throw new InvalidDataException("Compiler stage checkpoint grew while the host was reading it.");
                    checkpointSha = Convert.ToHexString(SHA256.HashData(checkpoint));
                    if (!EqualDigest(checkpointSha, expectedCheckpointSha))
                        throw new InvalidDataException("Compiler stage checkpoint digest differs from its report.");
                }
                return (null,new CSharpHlsStageObservation(requested, row.GetProperty("invocation").GetGuid(),Pin("requestSha256"),Pin("snapshotSha256"),
                    Pin("semanticId"),Pin("birId"),architectureId,
                    Optional("hwirSha256", requested is CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl),
                    Optional("rtlSha256",requested == CSharpHlsStopStage.Rtl),stdoutSha256,approval.Nonce) { DedicatedForwarding = dedicated, ForwardingRegisters = registers, Alternative = alternative,
                    CheckpointSha256 = checkpointSha, CheckpointBytes = checkpoint,
                    ScheduleInputSha256 = preview.ScheduleSha256, StageKeys = stageKeys,
                    ProducerImageSha256 = preview.ProducerImageSha256,
                    ProducerSourceSnapshotSha256 = preview.ProducerSourceSnapshotSha256,
                    ProducerRuntimeIdentitySha256 = producer.IdentitySha256,
                    SystemRuntimeIdentitySha256 = preview.SystemIdentitySha256,
                    FirtoolRuntimeIdentitySha256 = firtoolRuntime.IdentitySha256,
                    ResumedCheckpointSha256 = preview.ResumeCheckpoint?.Sha256,
                    ResumedScheduleKey = preview.Schedule.ResumeSchedule?.StageKey, StoredSchedule = storedSchedule,
                    ScheduleEvidence = certificateEvidence }, null);
            }
            byte[] receiptBytes = [];
            string? atomicReceiptSha256 = null;
            string? constraintsSha256 = null;
            string? guestPublication;
            CSharpHlsFoldedPublicationReceipt? foldedPublication = null;
            using JsonDocument? approvedEnvelope = preview.Schedule is null && preview.ClockedProfile is null ? null :
                JsonDocument.Parse(preview.RequestBytes, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
            JsonElement approved = approvedEnvelope?.RootElement ?? default;
            if (preview.ClockedProfile == "hwp-clocked-sync-enable-v1")
                approved = approved.GetProperty("request");
            byte[] companionBytes = approvedEnvelope is null ? [] : approved.GetProperty("companion").GetProperty("base64").GetBytesFromBase64();
            using JsonDocument? companionDocument = approvedEnvelope is null ? null :
                JsonDocument.Parse(companionBytes, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
            StudioRankedPublication? rankedResult = null;
            if (ranking is not null)
            {
                using JsonDocument outer = JsonDocument.Parse(process.StandardOutput, PartialStageJson);
                rankedResult = new StudioRankedPublication(outer.RootElement, ranking.RankedReport!);
            }
            byte[] compilationBytes = rankedResult?.Compilation ?? process.StandardOutput;
            using JsonDocument? scalarResponse = approvedEnvelope is null ? ParseScalarCompilation(process.StandardOutput) : null;
            if (preview.MemoryBir?.Writeback is { PublishFoldedRtl: true })
            {
                guestPublication = "/output/workspace/studio.project.json";
            }
            else if (scalarResponse is not null)
            {
                (receiptBytes, guestPublication, atomicReceiptSha256) = ReadCompilationResultResponse(scalarResponse.RootElement,
                    preview.RequestSha256, preview.ProducerImageSha256, preview.ProducerSourceSnapshotSha256,
                    preview.Profile.SourceSnapshotSha256 ??
                        throw new InvalidDataException("CompilationResult requires a pinned producer source snapshot."));
                ValidateProducerReceiptToolchain(receiptBytes, preview.RequestBytes, preview.Profile,
                    preview.ProducerImageSha256, preview.ProducerSourceSnapshotSha256);
            }
            else
            {
                managedCompilation = ReadManagedCompilationResultResponse(compilationBytes,
                    approved, companionBytes, companionDocument!.RootElement, preview.RequestSha256, preview.ProducerImageSha256,
                    preview.ProducerSourceSnapshotSha256, preview.ResumeCheckpoint is null ? preview.ScheduleSha256 : null, preview.ClockedProfile,
                    preview.MemoryBir?.PhysicalPlan is { PublicationFormat: "ram-compilation-v2" } selectedPhysical
                        ? new StudioRamPhysicalPins(selectedPhysical.Selection!, selectedPhysical.Metrics.BirSha256,
                            selectedPhysical.BirCheckpointSha256, selectedPhysical.ArchitectureCheckpointSha256,
                            selectedPhysical.HwirCheckpointSha256, selectedPhysical.HwirSha256) : null);
                JsonElement result = managedCompilation.RootElement;
                constraintsSha256 = ReadConstraintsDigest(result, preview.Schedule);
                if (preview.Schedule?.ResumeCheckpoint is not null && preview.StopAfter is null &&
                    (constraintsSha256 is null || !EqualDigest(constraintsSha256, preview.ScheduleSha256!)))
                    throw new InvalidDataException("Resumed publication changed the approved schedule constraints digest.");
                guestPublication = result.GetProperty("publication").GetString();
            }
            if (guestPublication != "/output/workspace/studio.project.json")
                throw new InvalidDataException("Core producer response identifies a different publication path.");
            string manifestPath = Path.Combine(publicationRoot, "workspace", "studio.project.json");
            OutputFile[] outputFiles = await InspectPublicationAsync(
                Path.GetDirectoryName(manifestPath)!, cancellationToken).ConfigureAwait(false);
            OutputFile manifest = outputFiles.SingleOrDefault(file => file.RelativePath == "studio.project.json") ??
                throw new InvalidDataException("Core producer did not publish studio.project.json.");
            if (confirmedManifest is not null && !EqualDigest(confirmedManifest, manifest.Sha256))
                throw new InvalidDataException("Committed Core response differs from the installed manifest.");
            using JsonDocument publicationDocument = ParseInspectedManifest(outputFiles);
            if (preview.MemoryBir is { Writeback: { PublishFoldedRtl: true } finalReplay, PhysicalPlan: { } finalParent })
                foldedPublication = await ReadFoldedPublicationAsync(process.StandardOutput, preview, finalReplay,
                    finalParent, approved, manifestPath, manifest, outputFiles, publicationDocument.RootElement,
                    cancellationToken).ConfigureAwait(false);
            await ValidateStructuralGraphModeAsync(manifestPath, outputFiles, publicationDocument.RootElement,
                preview.UsesProducerStructuralGraph ? preview.Profile.StudioGraphFormat : null,
                preview.UsesProducerStructuralGraph && preview.Schedule is not null,
                preview.UsesRamStructuralGraph, cancellationToken).ConfigureAwait(false);
            if (scalarResponse is not null)
            {
                Dictionary<string, string> inventory = ValidateCompilationInventory(manifest, outputFiles, publicationDocument.RootElement, scalarResponse.RootElement);
                JsonElement pointer = scalarResponse.RootElement.GetProperty("publicationEvidence");
                if (!inventory.TryGetValue("csharp-hls-publication-evidence", out string? sha) ||
                    !EqualDigest(sha, pointer.GetProperty("sha256").GetString()!))
                    throw new InvalidDataException("Scalar publication evidence differs from the inspected inventory.");
            }
            await ValidateAtomicReceiptPointerAsync(manifestPath, outputFiles, publicationDocument.RootElement, atomicReceiptSha256,
                cancellationToken).ConfigureAwait(false);
            if (constraintsSha256 is not null)
                await ValidatePublishedConstraintsDigestAsync(manifestPath, outputFiles, publicationDocument.RootElement,
                    constraintsSha256, cancellationToken).ConfigureAwait(false);
            ManagedEvidence? validatedEvidence = null;
            if (managedCompilation is not null)
                validatedEvidence = await ValidateManagedCompilationInventoryAsync(manifestPath, manifest, outputFiles, publicationDocument.RootElement,
                    managedCompilation.RootElement, approvedEnvelope!.RootElement, companionDocument!.RootElement,
                    preview.ClockedProfile, cancellationToken,
                    preview.Schedule?.ResumeCheckpoint is null ? null : preview.Schedule,
                    preview.MemoryBir?.ResumeCheckpoint, preview.MemoryBir?.SharedOpcode, rankedResult,
                    preview.Schedule?.FixedBindingV4 == true, preview.MemoryBir?.PublishCandidateReviewPin == true).ConfigureAwait(false);
            if (foldedPublication is null && preview.MemoryBir?.PhysicalPlan is { } stagedPlan)
            {
                StudioRamStructuralIdentityRow? identity = preview.MemoryBir.StructuralIdentity;
                string? portSchedule = ValidateCheckpointAllocation(stagedPlan.ArchitectureManifest,
                    validatedEvidence?.Allocation, cancellationToken, readPortScheduleIdentity: identity is not null);
                if (identity is not null && portSchedule != identity.ScheduleSha256)
                    throw new InvalidDataException("Published allocation differs from the approved RAM port schedule.");
            }
            if (foldedPublication is null && preview.MemoryBir?.PhysicalPlan is { } approvedPlan &&
                (validatedEvidence?.Architecture is not { } rebuilt || validatedEvidence.Loop is null ||
                 rebuilt.SnapshotSha256 != approvedPlan.SnapshotSha256 || rebuilt.RamBirSha256 != approvedPlan.Metrics.BirSha256 ||
                 rebuilt.Metrics != approvedPlan.Metrics ||
                 validatedEvidence.Loop.LogicalMaximumEnabledEdges != approvedPlan.LogicalEdges ||
                 validatedEvidence.Loop.MaximumEnabledEdges != approvedPlan.PhysicalEdges ||
                 rebuilt.SharedOpcode != approvedPlan.Metrics.SharedOpcode || rebuilt.HwirSha256 != approvedPlan.HwirSha256 ||
                 rebuilt.ArchitectureCheckpointSha256 != approvedPlan.ArchitectureCheckpointSha256 ||
                 rebuilt.HwirCheckpointSha256 != approvedPlan.HwirCheckpointSha256))
                throw new InvalidDataException("Publication differs from the exact selected physical plan.");
            StudioCSharpHlsTransitionResultV1? transitionResult = null;
            CSharpHlsStageCheckpoint? retainedRamBir = null;
            CSharpHlsStageCheckpoint? graphRamBir = null;
            if ((preview.MemoryBir?.RetainBir == true || preview.UsesRamStructuralGraph) &&
                validatedEvidence is { Architecture: not null } ramEvidence)
            {
                using JsonDocument provenance = JsonDocument.Parse(ramEvidence.Provenance, PartialStageJson);
                string checkpoint = provenance.RootElement.GetProperty("memoryBirCheckpointSha256").GetString() ?? "";
                if (checkpoint.Length != 64 || !checkpoint.All(char.IsAsciiHexDigitLower) ||
                    ramEvidence.Architecture.ArchitectureCheckpointSha256 is not { } architecturePin ||
                    ramEvidence.Architecture.HwirCheckpointSha256 is not { } hwirPin ||
                    EqualDigest(checkpoint, architecturePin) || EqualDigest(checkpoint, hwirPin))
                    throw new InvalidDataException("Retained RAM result requires distinct BIR, Architecture and HWIR checkpoint pins.");
                if (preview.UsesRamStructuralGraph)
                {
                    StudioRamArchitecture architecture = ramEvidence.Architecture;
                    RamLineage lineage = await ReadRamLineageAsync(stageStoreRoot, checkpoint, architecturePin, hwirPin,
                        architecture.HwirSha256, architecture.SharedOpcode, 64 * 1024 * 1024, cancellationToken,
                        expectedBir: architecture.RamBirSha256, expectedSemanticSnapshot: architecture.SnapshotSha256,
                        identity: preview.MemoryBir?.StructuralIdentity).ConfigureAwait(false);
                    ValidateCheckpointAllocation(lineage.ArchitectureManifest, ramEvidence.Allocation, cancellationToken);
                    if (!EqualDigest(InspectRamBir(lineage.BirManifest,
                        expectedSemanticSnapshotSha256: architecture.SnapshotSha256, token: cancellationToken)!.BoundarySha256, architecture.RamBirSha256))
                        throw new InvalidDataException("Published RAM graph BIR differs from its allocation lineage.");
                    if (preview.MemoryBir?.ResumeCheckpoint is { } approvedBir &&
                        (!EqualDigest(approvedBir.Sha256, checkpoint) || !approvedBir.Bytes.Span.SequenceEqual(lineage.BirManifest)))
                        throw new InvalidDataException("Published RAM graph lineage differs from the approved BIR checkpoint.");
                    graphRamBir = new(checkpoint, lineage.BirManifest);
                }
                else
                    graphRamBir = await ReadMemoryBirCheckpointAsync(
                        Path.Combine(stageStoreRoot, checkpoint + ".cw-stage"), checkpoint, cancellationToken).ConfigureAwait(false);
                if (preview.MemoryBir?.RetainBir == true) retainedRamBir = graphRamBir;
            }
            if (preview.UsesRamStructuralGraph && graphRamBir is null)
                throw new InvalidDataException("RAM graph requires the published BIR checkpoint lineage.");
            if (managedCompilation is not null && preview.ClockedProfile is not null && preview.Schedule is null)
            {
                JsonElement result = managedCompilation.RootElement;
                JsonElement companion = approved.GetProperty("companion");
                string outputProfile = result.GetProperty("profileId").GetString() ?? "";
                StudioCSharpHlsTransitionProfile transitionProfile = outputProfile switch
                {
                    "hwp-clocked-sync-enable-v1" => StudioCSharpHlsTransitionProfile.ExplicitClocked,
                    "hwp-packed-transition-v1" => StudioCSharpHlsTransitionProfile.DirectPacked,
                    "hwp-bounded-ram-1r1w-v1" => StudioCSharpHlsTransitionProfile.Ram,
                    "hwp-clocked-transaction-fsm-v1" => StudioCSharpHlsTransitionProfile.TransactionFsm,
                    _ => throw new InvalidDataException("Unsupported transition profile.")
                };
                string coreSnapshot = transitionProfile == StudioCSharpHlsTransitionProfile.ExplicitClocked
                    ? companionDocument!.RootElement.GetProperty("snapshotSha256").GetString()!
                    : preview.MemoryBir?.PhysicalPlan?.SnapshotSha256 ?? result.GetProperty("snapshotSha256").GetString()!;
                byte[] provenanceBytes = validatedEvidence?.Provenance ??
                    throw new InvalidDataException("Validated transition provenance bytes are missing.");
                StudioCSharpHlsTransitionExpectedV1 expectedTransition = new StudioCSharpHlsTransitionExpectedV1(transitionProfile,
                    preview.RequestSha256.ToLowerInvariant(), coreSnapshot, companion.GetProperty("sha256").GetString()!,
                    preview.ProducerImageSha256.ToLowerInvariant(), preview.ProducerSourceSnapshotSha256.ToLowerInvariant(),
                    approved.TryGetProperty("captureSha256", out JsonElement capture) && capture.ValueKind == JsonValueKind.String
                        ? capture.GetString() : null,
                    null, null, true)
                { PackedCompanion = transitionProfile == StudioCSharpHlsTransitionProfile.DirectPacked
                    ? companionBytes : ReadOnlyMemory<byte>.Empty,
                    MemoryBirCheckpointSha256 = (graphRamBir?.Sha256 ?? preview.MemoryBir?.ResumeCheckpoint?.Sha256)?.ToLowerInvariant(),
                    Physical = preview.MemoryBir?.PhysicalPlan is { PublicationFormat: "ram-compilation-v2" } physicalPlan
                        ? new StudioRamPhysicalPins(physicalPlan.Selection!, physicalPlan.Metrics.BirSha256,
                            physicalPlan.BirCheckpointSha256, physicalPlan.ArchitectureCheckpointSha256,
                            physicalPlan.HwirCheckpointSha256, physicalPlan.HwirSha256) : null };
                transitionResult = CSharpHlsTransitionResultReader.Read(process.ExitCode,
                    compilationBytes, provenanceBytes, expectedTransition);
            }
            if (foldedPublication is null && preview.MemoryBir?.PhysicalPlan is not null && transitionResult is not
                { PublicationStatus: StudioCSharpHlsTransitionPublicationStatus.CandidateOnly,
                  ManagedRtl: StudioCSharpHlsTransitionRtlReport.ManagedCandidateReported, RtlSha256.Length: 64 })
                throw new CSharpHlsHostException(CSharpHlsHostFailure.PublicationFailed,
                    "Selected HWIR has no admitted RTL candidate publication.");
            if (foldedPublication is null && (preview.MemoryBir?.SelectedPlan?.RankedRtlSha256 ?? preview.MemoryBir?.SavedPlan?.SavedRtlSha256 ??
                 preview.MemoryBir?.StructuralIdentity?.RtlSha256) is { } expectedRtl &&
                !EqualDigest(expectedRtl, transitionResult?.RtlSha256 ?? ""))
                throw new CSharpHlsHostException(CSharpHlsHostFailure.PublicationFailed,
                    "Published RTL differs from the approved exact candidate.");
            string producerIdentity = preview.ProducerIdentitySha256;
            string systemIdentity = preview.SystemIdentitySha256;
            CSharpHlsHostOutputFile[] hostFiles = outputFiles.Select(file =>
                new CSharpHlsHostOutputFile(file.RelativePath, file.Bytes, file.Sha256)).ToArray();
            bool streamDelivered = recoveryChannel == "stderr-receipt/v1";
            string receiptSchema = streamDelivered ? StreamReceiptSchema :
                recoveredLauncherExit.HasValue ? RecoveredExitReceiptSchema :
                recoveryChannel is null ? HostReceiptSchema :
                stdoutPrefixBytes is null ? RecoveredReceiptSchema : PrefixReceiptSchema;
            CSharpHlsHostReceipt hostReceipt = new(receiptSchema,
                approval.Nonce, preview.RequestSha256,
                producerIdentity, preview.ProducerImageSha256, preview.ProducerSourceSnapshotSha256, systemIdentity,
                preview.FirtoolRuntimeIdentitySha256, preview.Profile.FirtoolSha256,
                preview.Boundary, streamDelivered ? 2 : recoveredLauncherExit ?? process.ExitCode, originalStdoutPin ?? stdoutSha256,
                process.CapturedStderrSha256, manifest.Sha256, Array.AsReadOnly(hostFiles),
                preview.ProjectCaptureReceiptSha256, preview.ProjectCaptureReceipt,
                preview.GeneratorRouteReceiptSha256, preview.GeneratorRouteReceipt,
                preview.GeneratorRouteReceiptBytes?.ToArray())
            {
                Delivery = recoveryChannel is null ? null :
                    new(recoveryChannel, deliveryChallenge!, stdoutSha256.ToLowerInvariant())
                    { StdoutPrefixBytes = stdoutPrefixBytes, ProcessOutputTruncated = recoveredLauncherExit.HasValue ? false : null }
            };
            // Transfer only a private snapshot of the exact validated transport.
            byte[] admittedResponse = process.StandardOutput.ToArray();
            if (!hostReceipt.MatchesResponse(admittedResponse))
                throw new InvalidDataException("Core response transport differs from the publication receipt.");

            await requestLease.DisposeAsync().ConfigureAwait(false);
            if (keyLease is not null) await keyLease.DisposeAsync().ConfigureAwait(false);
            if (inventoryLease is not null) await inventoryLease.DisposeAsync().ConfigureAwait(false);
            if (snapshotLease is not null) await snapshotLease.DisposeAsync().ConfigureAwait(false);
            if (reportLease is not null) await reportLease.DisposeAsync().ConfigureAwait(false);
            if (scheduleLease is not null) await scheduleLease.DisposeAsync().ConfigureAwait(false);
            foreach (PinnedRuntimeLease lease in leases) await lease.DisposeAsync().ConfigureAwait(false);
            leases.Clear();
            if (deliveryKey is not null)
            {
                File.Delete(Path.Combine(recoveryRoot, "committed.pending"));
                File.Delete(Path.Combine(recoveryRoot, "committed.v2"));
            }
            PrivateWindowsToolStage.RemoveLeasedDirectory(runtimeRoot, runtimeOwner);
            PrivateWindowsToolStage.RemoveLeasedDirectory(inputRoot, inputOwner);
            cancellationToken.ThrowIfCancellationRequested();
            if (!willPublish) preview.PublicationSession?.RequireCurrent(preview.PublicationApprovalOrder);
            CSharpHlsProducerRun run = new(stageRoot, manifestPath, receiptBytes, admittedResponse,
                atomicReceiptSha256, hostReceipt) { TransitionResult = transitionResult,
                AuthenticatedCommit = pendingAttempt?.AuthenticatedCommit,
                RamArchitecture = validatedEvidence?.Architecture, RamLoop = validatedEvidence?.Loop,
                    CandidateReviewPin = validatedEvidence?.CandidateReviewPin, FoldedPublication = foldedPublication,
                    RetainedRamBir = retainedRamBir, RetainedPhysicalPlan = foldedPublication is null ? preview.MemoryBir?.PhysicalPlan : null,
                    RankedReport = ranking?.RankedReport,
                    RetainedComparison = foldedPublication is null && ranking is null && preview.MemoryBir is { PhysicalPlan: { } retainedPhysical } retainedMemory &&
                        (retainedPhysical.PublicationFormat == "ram-compilation-v2" ||
                         retainedPhysical.PublicationFormat == "compilation-v1" &&
                         (retainedMemory.SelectedPlan?.FoldedWriteback is not null ||
                          retainedMemory.SavedPlan?.RetainedComparison?.Report?.Format is StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2))
                        ? retainedMemory.CatalogComparison : null,
                    RetainedPortMapping = ranking is null && preview.MemoryBir?.PhysicalPlan?.PublicationFormat == "ram-compilation-v2"
                        ? preview.MemoryBir.CatalogPortMapping : null };
            if (willPublish && preview.PublicationSession is { } session &&
                !session.TryTransferResult(preview.PublicationApprovalOrder, cancellationToken))
            {
                // Receipt and publication were verified. Only the local handoff
                // is stale, so it must not enter the unknown-commit path.
                staleVerifiedResult = true;
                throw new CSharpHlsHostException(CSharpHlsHostFailure.Refused,
                    "STALE: publication verified but its session closed or accepted a newer result.");
            }
            success = true;
            return (run, null, null);
        }
        catch (CSharpHlsHostException error) when (error.Kind == CSharpHlsHostFailure.CommitUnknown)
        {
            retainUncertainStage = true;
            if (pendingAttempt is not null)
            {
                pendingAttempt.ProposalSha256 = error.ProposedManifestSha256 ?? pendingAttempt.ProposalSha256;
                if (!liveClaim)
                    pendingAttempt.PublicationAttemptId ??= error.PublicationAttemptId;
                if (pendingAttempt.PublicationAttemptId == error.PublicationAttemptId)
                    pendingAttempt.PredecessorManifestSha256 = error.PredecessorManifestSha256;
            }
            // Read only the original private workspace. A matching pointer is
            // an observation, since the admitted result envelope is unavailable.
            (CSharpHlsPublicationPointerState pointerState, string? observed) = await ObserveUnconfirmedManifestAsync(stageRoot).ConfigureAwait(false);
            string status = pointerState == CSharpHlsPublicationPointerState.Absent ? "pointer absent" :
                observed is null ? "pointer unavailable" : observed == error.ProposedManifestSha256
                ? $"pointer matches proposal {observed}" : $"pointer differs from proposal · {observed}";
            Guid? originalAttempt = liveClaim ? pendingAttempt?.PublicationAttemptId :
                pendingAttempt?.PublicationAttemptId ?? error.PublicationAttemptId;
            string correlation = originalAttempt is { } id ? $"attempt {id:N} · " : string.Empty;
            if (error.PublicationAttemptId is not null && error.ProposedManifestSha256 is not null)
                correlation += $"expected predecessor {error.PredecessorManifestSha256 ?? "absent"} · ";
            throw new CSharpHlsHostException(error.Kind,
                $"CWHLS2003 · {correlation}proposed {error.ProposedManifestSha256 ?? "unavailable"} · Core observed {error.ObservedManifestSha256 ?? "unavailable"}" +
                $" · host {status} · no publication admitted.", error)
            {
                AuthenticatedCommit = pendingAttempt?.AuthenticatedCommit,
                ProposedManifestSha256 = error.ProposedManifestSha256,
                PublicationAttemptId = originalAttempt,
                PredecessorManifestSha256 = originalAttempt == error.PublicationAttemptId ? error.PredecessorManifestSha256 : null,
                UnconfirmedApprovalNonce = pendingAttempt?.ApprovalNonce,
                ObservedManifestSha256 = error.ObservedManifestSha256,
                CurrentManifestSha256 = observed, CurrentPointerState = pointerState
            };
        }
        catch (Exception ex) when (ex is WslCleanupUnconfirmedException or ToolCleanupUnconfirmedException)
        {
            processCleanupFailure = ex;
            PrivateWindowsToolStage.AbandonOwned(stageRoot);
            throw;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or
            TimeoutException or JsonException or UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            if (publicationInvoked && !staleVerifiedResult)
            {
                (CSharpHlsPublicationPointerState pointerState, string? observed) = await ObserveUnconfirmedManifestAsync(stageRoot).ConfigureAwait(false);
                CSharpHlsAuthenticatedCommitEvidence? evidence = pendingAttempt?.AuthenticatedCommit;
                Guid? attemptId = pendingAttempt?.PublicationAttemptId;
                if (pointerState != CSharpHlsPublicationPointerState.Absent || evidence is not null || attemptId is not null)
                {
                    retainUncertainStage = true;
                    string committed = evidence is null ? string.Empty :
                        $" · authenticated Core committed response {evidence.ResponseSha256} · manifest {evidence.ManifestSha256}" +
                        $" · process exit {evidence.ProcessExitCode}, truncated={evidence.OutputTruncated}";
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                        $"Publication result could not be admitted · current pointer {observed ?? "unavailable"}{committed}.", error)
                    { CurrentManifestSha256 = observed, CurrentPointerState = pointerState,
                      AuthenticatedCommit = evidence, ProposedManifestSha256 = evidence?.ManifestSha256,
                      PublicationAttemptId = attemptId, UnconfirmedApprovalNonce = pendingAttempt?.ApprovalNonce };
                }
            }
            if (error is not CSharpHlsHostException { Kind: CSharpHlsHostFailure.PublicationFailed or
                CSharpHlsHostFailure.Refused or CSharpHlsHostFailure.FreshRunRequired } hostError ||
                preview.MemoryBir?.PhysicalPlan is not { } selected || preview.ResumeCheckpoint is not { } bir)
                throw;
            // Preserve only the earlier approved immutable inputs, never a failed publication's output.
            ReadOnlyCollection<CSharpHlsPartialRamStage> stages = Array.AsReadOnly(new CSharpHlsPartialRamStage[]
            {
                new("BIR checkpoint", selected.BirCheckpointSha256, bir.Bytes),
                new("Architecture checkpoint", selected.ArchitectureCheckpointSha256, selected.ArchitectureManifest),
                new("HWIR checkpoint", selected.HwirCheckpointSha256, selected.HwirManifest)
            });
            throw new CSharpHlsHostException(hostError.Kind,
                $"Approved input checkpoints only · request {selected.RequestSha256} · snapshot {selected.SnapshotSha256}\n" +
                $"HWIR {selected.HwirSha256} · no accepted publication · verification NotRun\n{error.Message}", error)
                { RetainedStages = stages, WritebackScheduleRefusal = hostError.WritebackScheduleRefusal };
        }
        finally
        {
            try { await FinishRunAsync().ConfigureAwait(false); }
            finally
            {
                if (pendingAttempt is { } attempt) attempt.Session.ReleaseClaim(attempt);
            }
        }

        async Task FinishRunAsync()
        {
            managedCompilation?.Dispose();
            Exception? leaseReleaseFailure = null;
            foreach (PinnedRuntimeLease lease in leases.AsEnumerable().Reverse())
            {
                try { await lease.DisposeAsync().ConfigureAwait(false); }
                catch (Exception ex) { leaseReleaseFailure ??= ex; }
            }
            if (leaseReleaseFailure is not null) PrivateWindowsToolStage.AbandonOwned(stageRoot);
            if (pendingAttempt is not null && retainUncertainStage &&
                leaseReleaseFailure is null && processCleanupFailure is null)
            {
                // Transfer the original private-stage registration, not just its path.
                // A retired session releases it immediately or after its last read.
                try { preview.PublicationSession!.Retain(pendingAttempt); }
                catch (ToolCleanupUnconfirmedException failure) { leaseReleaseFailure = failure; }
                preview.CompleteRun(publicationTransferred: true, leaseReleaseFailure);
            }
            else
            {
                pendingAttempt?.Dispose();
                preview.CompleteRun(success, leaseReleaseFailure ?? processCleanupFailure, retainUncertainStage);
            }
        }
    }

    private static bool IsCommittedRecoveryEntry(string? name) =>
        name is "committed.v2" or "committed.pending";

    private sealed class DeliveryKey : IDisposable
    {
        private byte[]? _bytes = RandomNumberGenerator.GetBytes(32);
        internal byte[] Bytes => Volatile.Read(ref _bytes) ?? throw new ObjectDisposedException(nameof(DeliveryKey));

        // The only consumer of the live transport secret after process cleanup.
        // Disposal cannot erase the selected reader's key while it is in flight.
        internal async Task<(byte[] Response, string Manifest)> ClaimAsync(
            string directory, string entry, string challenge, string request, Guid? claimedAttempt, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            byte[] key = Interlocked.Exchange(ref _bytes, null) ??
                throw new InvalidOperationException("The Core delivery was already claimed or retired.");
            try
            {
                return await ReadCommittedFileAsync(directory, entry, key, challenge, request, claimedAttempt, token).ConfigureAwait(false);
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        }

        internal (byte[] Response, string Manifest) ClaimStream(
            ReadOnlySpan<byte> capture, string challenge, string request, Guid attempt, CancellationToken token)
        {
            ReadOnlySpan<byte> tag = "CW-STREAM-RECEIPT/1\n"u8;
            token.ThrowIfCancellationRequested();
            // The runner strips READY, but the negotiated pipe-v3 limit includes it.
            int receiptBudget = MaximumOutputBytesPerStream - BoundedProcessRunner.GetPublicationClaimReadyByteCount(challenge);
            if (capture.Length > receiptBudget || !capture.StartsWith(tag))
                throw new InvalidDataException("Invalid bounded Core stream receipt.");
            byte[] key = Interlocked.Exchange(ref _bytes, null) ??
                throw new InvalidOperationException("The Core delivery was already claimed or retired.");
            try { return ReadAuthenticatedCommittedFrame(capture[tag.Length..], key, challenge, request, attempt); }
            finally { CryptographicOperations.ZeroMemory(key); }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _bytes, null) is { } key) CryptographicOperations.ZeroMemory(key);
        }
    }

    // The one-use key binds this frame to the live pinned process. It is not a
    // deployment credential and never travels in the saved package.
    private static async Task<(byte[] Response, string Manifest)> ReadCommittedFileAsync(
        string directory, string entry, byte[] key, string challenge, string request, Guid? claimedAttempt, CancellationToken token)
    {
        using StudioSecureFileTree tree = CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureFileTree.Open(directory);
        // A transient sharing violation must not discard the only authenticated
        // response. Keep the directory handle and retry only the no-follow open.
        FileStream opened;
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                opened = tree.OpenRegularRead(entry);
                break;
            }
            catch (IOException error) when (attempt < 3 && OperatingSystem.IsWindows() &&
                error.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 32 or 33 })
            {
                await Task.Delay(attempt switch { 0 => 50, 1 => 150, _ => 450 }, token).ConfigureAwait(false);
            }
        }
        await using FileStream stream = opened;
        long length = stream.Length;
        const int macBytes = 32;
        if (length is <= macBytes or > MaximumOutputBytesPerStream + macBytes)
            throw new InvalidDataException("Invalid Core recovery file size.");
        byte[] file = new byte[(int)length];
        // A byte-range lock can also interrupt an already open handle. Restart
        // only on that handle, never by resolving a replacement at the same path.
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                if (stream.Length != length)
                    throw new InvalidDataException("Core recovery file changed before reading.");
                if (attempt != 0) stream.Position = 0;
                await stream.ReadExactlyAsync(file, token).ConfigureAwait(false);
                if (await stream.ReadAsync(file.AsMemory(0, 1), token).ConfigureAwait(false) != 0 ||
                    stream.Length != length)
                    throw new InvalidDataException("Core recovery file changed during admission.");
                break;
            }
            catch (IOException error) when (attempt < 3 && OperatingSystem.IsWindows() &&
                error.HResult == unchecked((int)0x80070021)) // ERROR_LOCK_VIOLATION
            {
                await Task.Delay(attempt switch { 0 => 50, 1 => 150, _ => 450 }, token).ConfigureAwait(false);
            }
        }
        token.ThrowIfCancellationRequested();
        return ReadAuthenticatedCommittedFrame(file, key, challenge, request, claimedAttempt);
    }

    private static (byte[] Response, string Manifest) ReadAuthenticatedCommittedFrame(
        ReadOnlySpan<byte> receipt, byte[] key, string challenge, string request, Guid? claimedAttempt)
    {
        const int macBytes = 32;
        if (receipt.Length is <= macBytes or > MaximumOutputBytesPerStream + macBytes)
            throw new InvalidDataException("Invalid Core recovery frame size.");
        using var authentication = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key);
        if (claimedAttempt is { } id)
        {
            authentication.AppendData("CW-CLAIM-RECEIPT/1"u8);
            authentication.AppendData(id.ToByteArray());
        }
        authentication.AppendData(receipt[macBytes..]);
        byte[] expected = authentication.GetHashAndReset();
        if (!CryptographicOperations.FixedTimeEquals(expected, receipt[..macBytes]))
            throw new InvalidDataException("Core recovery file does not match the live attempt.");
        return ReadCommittedResponse(receipt[macBytes..], challenge, request);
    }

    // Both transports carry the same bounded frame. The old CLI emits it on stderr.
    // Never use a workspace file, a refusal or a previous attempt as the response.
    private static (byte[] Response, string Manifest) ReadCommittedResponse(
        ReadOnlySpan<byte> frame, string challenge, string request)
    {
        const string tag = "CW-COMMITTED/1 ";
        const int fields = 4;
        int header = tag.Length + fields * 65;
        if (frame.Length <= header || frame.Length > MaximumOutputBytesPerStream ||
            frame[header - 1] != (byte)'\n' || frame[^1] != (byte)'\n')
            throw new InvalidDataException("No bounded Core recovery frame.");
        string prefix = tag + challenge + " " + request.ToLowerInvariant() + " ";
        if (!frame.StartsWith(Encoding.ASCII.GetBytes(prefix)) || frame[prefix.Length + 64] != (byte)' ')
            throw new InvalidDataException("Core recovery frame belongs to another request or attempt.");
        string manifest = Encoding.ASCII.GetString(frame.Slice(prefix.Length, 64));
        ReadOnlySpan<byte> response = frame[header..];
        if (!manifest.All(char.IsAsciiHexDigitLower) ||
            !frame.Slice(prefix.Length + 65, 64).SequenceEqual(
                Encoding.ASCII.GetBytes(Convert.ToHexStringLower(SHA256.HashData(response)))))
            throw new InvalidDataException("Invalid Core recovery pins.");
        return (response.ToArray(), manifest);
    }

    internal static async Task<(CSharpHlsPublicationPointerState State, string? Sha256)> ObserveUnconfirmedManifestAsync(
        string stageRoot, CancellationToken token = default)
    {
        using CancellationTokenSource recovery = CancellationTokenSource.CreateLinkedTokenSource(token);
        recovery.CancelAfter(TimeSpan.FromSeconds(10));
        string workspace = Path.Combine(stageRoot, "publication", "workspace");
        try
        {
            using StudioSecureFileTree tree = CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureFileTree.Open(workspace);
            FileStream pointer;
            try
            {
                pointer = tree.OpenRegularRead("studio.project.json");
            }
            catch (IOException error) when (OperatingSystem.IsWindows() &&
                error.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 2 })
            {
                // ERROR_FILE_NOT_FOUND inside the already-open workspace.
                return (CSharpHlsPublicationPointerState.Absent, null);
            }
            await using FileStream stream = pointer;
            long length = stream.Length;
            if (length is < 1 or > 4L * 1024 * 1024) return (CSharpHlsPublicationPointerState.Unavailable, null);
            byte[] bytes = new byte[(int)length];
            await stream.ReadExactlyAsync(bytes, recovery.Token).ConfigureAwait(false);
            if (await stream.ReadAsync(bytes.AsMemory(0, 1), recovery.Token).ConfigureAwait(false) != 0 || stream.Length != length)
                return (CSharpHlsPublicationPointerState.Unavailable, null);
            recovery.Token.ThrowIfCancellationRequested();
            return (CSharpHlsPublicationPointerState.Observed, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException or
            System.Security.SecurityException or PlatformNotSupportedException)
        {
            return (CSharpHlsPublicationPointerState.Unavailable, null);
        }
    }

    private static async Task<OutputFile[]> InspectPublicationAsync(string root, CancellationToken token)
    {
        string canonicalRoot = SafeToolPaths.RequireCanonicalAbsolute(root);
        SafeToolPaths.CheckComponentsNoLinks(canonicalRoot, directory: true);
        Stack<string> pending = new();
        int directories = 0;
        pending.Push(canonicalRoot);
        List<OutputFile> files = new();
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        while (pending.TryPop(out string? directory))
        {
            token.ThrowIfCancellationRequested();
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Core publication contains a reparse point.");
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (++directories > MaximumOutputFiles)
                        throw new InvalidDataException("Core publication directory inventory exceeds its bound.");
                    pending.Push(entry);
                    continue;
                }
                string relative = Path.GetRelativePath(canonicalRoot, entry).Replace(Path.DirectorySeparatorChar, '/');
                if (!SafeRelative(relative) || !names.Add(relative) || files.Count >= MaximumOutputFiles)
                    throw new InvalidDataException("Core publication has an unsafe, colliding, or excessive output inventory.");
                long maxFile = relative == "studio.project.json" ? 4L * 1024 * 1024 : 32L * 1024 * 1024;
                await using FileStream stream = new(entry, FileMode.Open, FileAccess.Read, FileShare.Read,
                    65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                if (stream.Length < 0 || stream.Length > maxFile)
                    throw new InvalidDataException("Core publication contains an output file outside its size bound.");
                total = checked(total + stream.Length);
                if (total > MaximumPublicationBytes)
                    throw new InvalidDataException("Core publication exceeds its total output byte bound.");
                byte[]? manifest = null;
                if (relative == "studio.project.json")
                {
                    manifest = new byte[checked((int)stream.Length)];
                    await stream.ReadExactlyAsync(manifest, token).ConfigureAwait(false);
                    if (stream.ReadByte() != -1) throw new InvalidDataException("Publication manifest grew during inspection.");
                }
                string sha = Convert.ToHexString(manifest is null
                    ? await SHA256.HashDataAsync(stream, token).ConfigureAwait(false) : SHA256.HashData(manifest));
                files.Add(new(relative, stream.Length, sha, manifest));
            }
        }
        if (files.Count is < 2 or > MaximumOutputFiles ||
            files.Count(file => file.RelativePath == "studio.project.json") != 1 ||
            files.Any(file => file.RelativePath is not ("studio.project.json" or ".studio-publish.lock") &&
                !file.RelativePath.StartsWith("snapshots/", StringComparison.Ordinal)) ||
            files.Any(file => file.RelativePath == ".studio-publish.lock" && file.Bytes != 0))
            throw new InvalidDataException("Core publication contains missing, duplicate, or out-of-scope output files.");
        return files.OrderBy(file => file.RelativePath, StringComparer.Ordinal).ToArray();
    }

    private static async Task ValidateAtomicReceiptPointerAsync(string manifestPath, IReadOnlyList<OutputFile> outputFiles,
        JsonElement root, string? expectedSha256, CancellationToken token)
    {
        if (!root.TryGetProperty("artifacts", out JsonElement artifacts) || artifacts.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Core publication manifest has no artifact array for its atomic receipt pointer.");
        JsonElement[] matches = artifacts.EnumerateArray().Where(item =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out JsonElement id) &&
            id.ValueKind == JsonValueKind.String && id.GetString() == "csharp-hls-atomic-receipt").Take(2).ToArray();
        if (matches.Length == 0)
        {
            if (expectedSha256 is not null)
                throw new InvalidDataException("Core producer atomicReceipt pointer has no artifact in the final manifest.");
            return;
        }
        if (matches.Length != 1 || expectedSha256 is null ||
            !matches[0].TryGetProperty("sha256", out JsonElement sha) || sha.ValueKind != JsonValueKind.String ||
            !EqualDigest(sha.GetString()!, expectedSha256) ||
            !matches[0].TryGetProperty("relativePath", out JsonElement relative) || relative.ValueKind != JsonValueKind.String ||
            !SafeRelative(relative.GetString()!) || !relative.GetString()!.StartsWith("snapshots/", StringComparison.Ordinal))
            throw new InvalidDataException("Core producer atomicReceipt pointer does not match exactly one manifest artifact.");
        string relativePath = relative.GetString()!;
        OutputFile[] inspected = outputFiles.Where(file => file.RelativePath == relativePath).Take(2).ToArray();
        if (inspected.Length != 1 || !EqualDigest(inspected[0].Sha256, expectedSha256))
            throw new InvalidDataException("Core producer atomicReceipt artifact bytes differ from its stdout pointer.");
        string publicationRoot = Path.GetDirectoryName(Path.GetFullPath(manifestPath)) ??
            throw new InvalidDataException("Core publication manifest has no parent directory.");
        string artifactPath = Path.GetFullPath(Path.Combine(publicationRoot,
            relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!SafeToolPaths.IsWithin(publicationRoot, artifactPath))
            throw new InvalidDataException("Core atomic receipt path escapes the publication directory.");
        SafeToolPaths.CheckComponentsNoLinks(artifactPath, directory: false);
        await using FileStream stream = new(artifactPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 or > 64 * 1024 || stream.Length != inspected[0].Bytes)
            throw new InvalidDataException("Core atomic receipt artifact is outside its fixed byte bound.");
        string actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
        if (stream.Length != inspected[0].Bytes || !EqualDigest(actual, expectedSha256))
            throw new InvalidDataException("Core atomic receipt artifact SHA differs from the producer response pointer.");
    }

    private static string? ReadConstraintsDigest(JsonElement response, CSharpHlsScheduledInput? schedule)
    {
        if (schedule is null) return null;
        if (!response.TryGetProperty("constraintsSha256", out JsonElement digest)) return null;
        if (digest.ValueKind == JsonValueKind.Null) return null;
        if (digest.ValueKind != JsonValueKind.String || digest.GetString() is not { } value ||
            !Regex.IsMatch(value, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Scheduled producer response has an invalid input constraints digest.");
        return value;
    }

    private static void RequireScheduleConstraints(JsonElement schedule)
    {
        if (schedule.GetProperty("schema").GetString() != "circuitweave.schedule-constraints/v1" ||
            (schedule.TryGetProperty("certificate", out JsonElement certificate) && certificate.ValueKind != JsonValueKind.Null))
            throw new InvalidDataException("Resume requires schedule constraints without a certificate.");
    }

    private static CSharpHlsScheduleEvidence ReadStoredSchedule(ReadOnlyMemory<byte> bytes, string key, string? birKey = null)
    {
        if (bytes.Length is < 1 or > MaximumStoredScheduleBytes ||
            key.Length != 64 || !key.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Expected a bounded schedule entry with a canonical stage key.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            MaxDepth = 12, AllowDuplicateProperties = false
        });
        JsonElement row = document.RootElement;
        if (row.GetProperty("Schema").GetString() != "circuitweave.schedule-stage/v1" ||
            row.GetProperty("Key").GetString() != key ||
            row.GetProperty("Bir").GetString() is not { Length: 64 } bir ||
            !bir.All(char.IsAsciiHexDigitLower) || (birKey is not null && bir != birKey) ||
            row.GetProperty("Certificate").ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Schedule store entry does not match its stage identity.");
        return ReadScheduleEvidence(row.GetProperty("Certificate"), naming: null);
    }

    private static CSharpHlsScheduleEvidence ReadScheduleEvidence(JsonElement certificate, JsonNamingPolicy? naming)
    {
        string Name(string property) => naming?.ConvertName(property) ?? property;
        if (certificate.GetProperty(Name("ProblemDigest")).GetString() is not { Length: 64 } problem ||
            !problem.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid schedule certificate problem digest.");
        JsonElement assignments = certificate.GetProperty(Name("Assignments"));
        if (assignments.ValueKind != JsonValueKind.Array || assignments.GetArrayLength() is < 1 or > 128)
            throw new InvalidDataException("Invalid schedule certificate assignment count.");
        List<CSharpHlsScheduleAssignment> result = new List<CSharpHlsScheduleAssignment>(assignments.GetArrayLength());
        HashSet<string> operationIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement row in assignments.EnumerateArray())
        {
            if (row.GetProperty(Name("OperationId")).GetString() is not { Length: > 0 } operation ||
                !operationIds.Add(operation))
                throw new InvalidDataException("Duplicate or missing scheduled operation identity.");
            int cycle = row.GetProperty(Name("StartCycle")).GetInt32();
            string? resource = row.GetProperty(Name("ResourceId")).GetString();
            JsonElement instance = row.GetProperty(Name("ResourceInstance"));
            result.Add(new(operation, cycle, resource, instance.ValueKind == JsonValueKind.Null ? null : instance.GetInt32()));
        }
        return new(problem, result.AsReadOnly());
    }

    internal static IReadOnlyList<CSharpHlsStageKey> ReadApprovedStageKeys(JsonElement rows,
        CSharpHlsStopStage terminal, string? architectureId, bool stringSteps = false, bool elastic = false)
    {
        string[] names = ["Semantic", "BIR", "Architecture", "Schedule", "HWIR", "RTL"];
        int[][] parents = [[], [0], [1], [1], [2, 3], [4]];
        int count = terminal switch
        {
            CSharpHlsStopStage.Bir => 2,
            CSharpHlsStopStage.Architecture => 3,
            CSharpHlsStopStage.Schedule => 4,
            CSharpHlsStopStage.Hwir => 5,
            CSharpHlsStopStage.Rtl => 6,
            _ => throw new InvalidDataException("Unknown terminal compiler stage.")
        };
        if (elastic && (terminal != CSharpHlsStopStage.Rtl || stringSteps) ||
            rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != count + (elastic ? 1 : 0))
            throw new InvalidDataException("Compiler stage graph differs from the requested terminal stage.");

        CSharpHlsStageKey[] keys = new CSharpHlsStageKey[count];
        HashSet<string> unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < count; index++)
        {
            JsonElement row = rows[index];
            JsonElement step = row.GetProperty("step");
            if ((stringSteps ? !step.ValueEquals(index switch { 1 => "Bir", 4 => "Hwir", 5 => "Rtl", _ => names[index] }) : step.GetInt32() != index) ||
                row.GetProperty("digest").GetString() is not { Length: 64 } digest || !digest.All(Uri.IsHexDigit) || !unique.Add(digest))
                throw new InvalidDataException("Unexpected or duplicate compiler stage key.");

            string[] expected = parents[index].Select(parent => keys[parent].Sha256).ToArray();
            if (!row.GetProperty("dependencies").EnumerateArray().Select(value => value.GetString())
                .SequenceEqual(expected, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Compiler stage graph has inconsistent dependencies.");
            keys[index] = new(names[index], digest, Array.AsReadOnly(expected));
        }
        if (architectureId is not null && !EqualDigest(architectureId, keys[2].Sha256))
            throw new InvalidDataException("Architecture identity differs from its stage key.");
        return Array.AsReadOnly(keys);
    }

    private static void RequireWritebackMappingPinCapability(ToolProcessResult response, string format)
    {
        try
        {
            if (response.OutputTruncated || response.StandardOutput.Length is < 1 or > 4096)
                throw new InvalidDataException("Invalid RAM mapping replay capability size.");
            using JsonDocument document = JsonDocument.Parse(response.StandardOutput,
                new JsonDocumentOptions { MaxDepth = 5, AllowDuplicateProperties = false });
            JsonElement root = document.RootElement;
            if (response.ExitCode == 0 && JsonElement.DeepEquals(root, JsonSerializer.SerializeToElement(new
            {
                schema = "circuitweave.ram-writeback-mapping-pin-capabilities/v1",
                format, option = "--writeback-memory-mapping-sha256"
            }))) return;
            throw new InvalidDataException("Unrecognized RAM mapping replay capability.");
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
        {
            throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                "Pinned Core returned an incompatible RAM mapping replay capability.", error);
        }
    }

    internal static void ThrowIfCoreRefusal(byte[] bytes, CSharpHlsProducerRunPreview? preview = null,
        bool commitUnknownOnly = false) => ReadCoreRefusal(bytes, preview, commitUnknownOnly, null);

    private static CSharpHlsHostException ReadPolicyPreflightRefusal(JsonElement root)
    {
        string? Value(string name) => root.TryGetProperty(name, out var field) &&
            field.ValueKind == JsonValueKind.String ? field.GetString() : null;
        bool IsNull(string name) => root.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Null;

        string? reason = Value("reasonCode");
        string? mode = Value("requestedMode");
        string? profile = Value("requestedProfile");
        string? version = Value("requirementsVersion");
        bool selectionValid = reason == "InvalidPolicyRequest"
            ? IsNull("requestedMode") && IsNull("requestedProfile") && IsNull("requirementsVersion")
            : mode is "Prototype" or "Engineering" or "Qualification" &&
              profile is "Standard" or "ExtendedLocal" or "StrictIndependent" &&
              version is { Length: > 0 and <= 256 };
        if (root.EnumerateObject().Count() != 13 || Value("status") != "Refused" ||
            Value("code") != "CWHLS2010" || Value("authority") != "None" ||
            !IsNull("appliedMode") || !IsNull("appliedProfile") ||
            Value("compilation") != "NotRun" || Value("publication") != "NotRun" ||
            Value("verification") != "NotRun" || !selectionValid ||
            reason is not ("InvalidPolicyRequest" or "UnsupportedPolicyRequirements" or
                "PolicyProviderUnavailable" or "AppliedRunAuthorityUnavailable"))
            return new(CSharpHlsHostFailure.PolicyRefused,
                "CWHLS2010 · malformed policy preflight diagnostic · policy and execution unconfirmed.");

        return new(CSharpHlsHostFailure.PolicyRefused,
            $"CWHLS2010 · unbound preflight · requestedMode={mode ?? "unknown"} · {reason} · compilation, publication and verification reported NotRun.");
    }

    private static void ReadCoreRefusal(byte[] bytes, CSharpHlsProducerRunPreview? preview,
        bool commitUnknownOnly, string? deliveryChallenge, Guid? expectedAttempt = null)
    {
        if (bytes.Length is < 1 or > CSharpHlsBackendFailureReader.MaximumBytes) return;
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes, PartialStageJson);
            JsonElement root = document.RootElement;
            if (commitUnknownOnly && root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("status", out JsonElement unknownStatus) && unknownStatus.ValueKind == JsonValueKind.String &&
                unknownStatus.ValueEquals("Refused") && root.TryGetProperty("code", out JsonElement unknownCode) &&
                unknownCode.ValueKind == JsonValueKind.String && unknownCode.ValueEquals("CWHLS2003") &&
                root.TryGetProperty("publication", out JsonElement unknownPublication) &&
                unknownPublication.ValueKind == JsonValueKind.String && unknownPublication.ValueEquals("CommitUnknown") &&
                root.TryGetProperty("message", out JsonElement unknownMessage) && unknownMessage.ValueKind == JsonValueKind.String)
            {
                static string ReadManifestPin(JsonElement pin)
                {
                    string? value = pin.ValueKind == JsonValueKind.String ? pin.GetString() : null;
                    if (value is not { Length: 64 } || !value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
                        throw new InvalidDataException("Invalid CommitUnknown manifest pin.");
                    return value;
                }
                if (!root.TryGetProperty("proposedManifestSha256", out JsonElement proposed) ||
                    !root.TryGetProperty("observedManifestSha256", out JsonElement observed))
                    throw new InvalidDataException("Missing CommitUnknown manifest pins.");
                Guid? attemptId = null;
                string? predecessor = null;
                int fields = root.EnumerateObject().Count();
                if (fields != 6)
                {
                    if (fields != 9 || deliveryChallenge is null ||
                        !root.TryGetProperty("deliveryChallenge", out var challenge) ||
                        ReadManifestPin(challenge) != deliveryChallenge ||
                        !root.TryGetProperty("attemptId", out var id) || id.ValueKind != JsonValueKind.String ||
                        !Guid.TryParseExact(id.GetString(), "N", out var parsed) || parsed == Guid.Empty ||
                        parsed.ToString("N") != id.GetString() ||
                        !root.TryGetProperty("predecessorManifestSha256", out var prior))
                        throw new InvalidDataException("Invalid Core publication attempt binding.");
                    attemptId = parsed;
                    predecessor = prior.ValueKind == JsonValueKind.Null ? null : ReadManifestPin(prior);
                }
                if (expectedAttempt is not null && attemptId != expectedAttempt)
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                        "Core returned CommitUnknown with an inconsistent publication attempt identity.");
                string proposal = ReadManifestPin(proposed);
                string? observation = observed.ValueKind == JsonValueKind.Null ? null : ReadManifestPin(observed);
                throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                    $"CWHLS2003 · publication CommitUnknown · proposed {proposal} · observed {observation ?? "unavailable"} · no publication admitted.")
                    {
                        ProposedManifestSha256 = proposal, ObservedManifestSha256 = observation,
                        PublicationAttemptId = attemptId, PredecessorManifestSha256 = predecessor
                    };
            }
            if (commitUnknownOnly) return;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("schema", out var preflightSchema) &&
                preflightSchema.ValueKind == JsonValueKind.String &&
                preflightSchema.ValueEquals("circuitweave.csharp-hls-policy-preflight-refusal/v1"))
                throw ReadPolicyPreflightRefusal(root);
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("schema", out JsonElement reuseSchema) &&
                reuseSchema.ValueKind == JsonValueKind.String && reuseSchema.ValueEquals("circuitweave.project-reuse-refusal/v1"))
            {
                CSharpHlsProjectReuseRefusal refusal = CSharpHlsProjectReuseRefusalReader.Read(bytes);
                throw new CSharpHlsHostException(refusal.ReasonCode == "FreshRunRequired"
                    ? CSharpHlsHostFailure.FreshRunRequired : CSharpHlsHostFailure.ProjectCaptureRefused,
                    $"CWHLS3001 · {refusal.ReasonCode} · publication and verification NotRun. No fresh Csc evidence.");
            }
            if (preview is not null && root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("schema", out JsonElement schema) && schema.ValueKind == JsonValueKind.String &&
                schema.GetString()!.StartsWith("circuitweave.csharp-hls-policy-refusal/", StringComparison.Ordinal))
            {
                StudioPolicyRefusal refusal;
                try
                {
                    refusal = StudioPolicyRefusal.Read(root, preview.RequestSha256,
                        preview.ProducerImageSha256, preview.ProducerSourceSnapshotSha256);
                }
                catch (Exception error) when (error is InvalidDataException or InvalidOperationException or
                    FormatException or KeyNotFoundException or JsonException)
                {
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.PolicyRefused,
                        "CWHLS2010 · untrusted policy refusal · " + error.Message +
                        " · effective mode and publication unconfirmed.", error);
                }
                throw new CSharpHlsHostException(CSharpHlsHostFailure.PolicyRefused,
                    $"CWHLS2010 · requested {refusal.RequestedMode} · effectiveMode=null · {refusal.ReasonCode} · " +
                    $"attempt {refusal.Attempt?.ToString() ?? "unavailable"} · sessionSha256 {refusal.SessionSha256 ?? "unavailable"} · publication and verification NotRun" +
                    (refusal.ResultSha256 is null ? "" : $" · result {refusal.ResultSha256} · missing {string.Join(", ", refusal.MissingAuthorities)}"))
                    { PolicyRefusal = refusal };
            }
            if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("schema", out _) ||
                !root.TryGetProperty("status", out JsonElement status) || status.ValueKind != JsonValueKind.String) return;
            string? reason = root.TryGetProperty("reasonCode", out JsonElement reasonCode) &&
                reasonCode.ValueKind == JsonValueKind.String ? reasonCode.GetString() : null;
            // Early Core preflight has no run/session binding. Never promote it
            // to StudioPolicyRefusal, even when the reported mode is recognized.
            if (root.TryGetProperty("code", out JsonElement policyCode) && policyCode.ValueKind == JsonValueKind.String &&
                policyCode.ValueEquals("CWHLS2010"))
            {
                bool IsText(string name, string expected) => root.TryGetProperty(name, out JsonElement field) &&
                    field.ValueKind == JsonValueKind.String && field.ValueEquals(expected);
                string? mode = root.TryGetProperty("requestedMode", out JsonElement requested) &&
                    requested.ValueKind == JsonValueKind.String ? requested.GetString() : null;
                if (root.EnumerateObject().Count() != 8 || !status.ValueEquals("Refused") ||
                    !root.TryGetProperty("requestedMode", out _) ||
                    requested.ValueKind is not (JsonValueKind.String or JsonValueKind.Null) ||
                    !root.TryGetProperty("effectiveMode", out JsonElement effective) || effective.ValueKind != JsonValueKind.Null ||
                    !IsText("publication", "NotRun") || !IsText("verification", "NotRun") ||
                    !root.TryGetProperty("message", out JsonElement description) || description.ValueKind != JsonValueKind.String ||
                    reason is not { Length: > 0 and <= 128 } || !reason.All(char.IsAsciiLetterOrDigit))
                    throw new CSharpHlsHostException(CSharpHlsHostFailure.PolicyRefused,
                        "CWHLS2010 · malformed policy diagnostic · policy and execution unconfirmed.");
                string label = mode is "Prototype" or "Engineering" or "Qualification" ? mode : "unknown";
                throw new CSharpHlsHostException(CSharpHlsHostFailure.PolicyRefused,
                    $"CWHLS2010 · unbound diagnostic · requestedMode={label} · effectiveMode=null · {reason} · publication and verification reported NotRun.");
            }
            if (status.ValueEquals("SearchExhausted") && reason == "timeBudgetExceeded" &&
                root.EnumerateObject().Count() == 3 && root.TryGetProperty("publication", out JsonElement state) &&
                state.ValueKind == JsonValueKind.String && state.ValueEquals("NotRun"))
                throw new CSharpHlsHostException(CSharpHlsHostFailure.SearchTimedOut,
                    "Core timeBudgetExceeded · no completed search or publication.");
            if (status.ValueEquals("UnsupportedPolicy") && reason == "unsupportedPolicy" &&
                root.EnumerateObject().Count() == 3 && root.TryGetProperty("message", out JsonElement unsupported) &&
                unsupported.ValueKind == JsonValueKind.String)
                throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                    "Core unsupportedPolicy · the approved RAM constraints cannot be used.");
            if (root.TryGetProperty("code", out JsonElement reportedCode) && reportedCode.ValueKind == JsonValueKind.String &&
                reportedCode.ValueEquals("CWHLS3010"))
                throw new CSharpHlsHostException(CSharpHlsHostFailure.DiagnosticOnly,
                    "CWHLS3010 · capture review does not establish admission.");
            if (status.GetString() is not ("Refused" or "NeedsContract")) return;
            bool failed = root.TryGetProperty("publication", out JsonElement publication) &&
                publication.ValueKind == JsonValueKind.String && publication.ValueEquals("Failed") &&
                root.TryGetProperty("code", out JsonElement code) && code.ValueKind == JsonValueKind.String && code.ValueEquals("CWHLS2003");
            CSharpHlsHostFailure kind = failed ? CSharpHlsHostFailure.PublicationFailed :
                status.ValueEquals("NeedsContract") ? CSharpHlsHostFailure.NeedsContract : CSharpHlsHostFailure.Refused;
            string detail = root.TryGetProperty("message", out JsonElement message) && message.ValueKind == JsonValueKind.String
                ? message.GetString()! : root.GetRawText();

            string? diagnostic = root.TryGetProperty("code", out JsonElement reported) && reported.ValueKind == JsonValueKind.String
                ? reported.GetString() : null;
            StudioRamWritebackScheduleRefusal? writebackRefusal = null;
            if (preview?.MemoryBir?.Writeback is not null &&
                StudioRamWritebackScheduleRefusal.TryRead(root, out writebackRefusal) && writebackRefusal is { } schedule)
                detail = $"Writeback schedule refused · {schedule.Outcome} · II {schedule.InitiationInterval} enabled edges · " +
                    $"resource minimum {schedule.ResourceMinimumII} · recurrence minimum " +
                    (schedule.RecurrenceMinimumII?.ToString() ?? "no finite II");
            kind = diagnostic switch
            {
                "CWHLS3011" => CSharpHlsHostFailure.CaptureBindingRefused,
                "CWHLS3001" => CSharpHlsHostFailure.ProjectCaptureRefused,
                "CWHLS1017" => CSharpHlsHostFailure.GeneratorAdmissionRefused,
                "CWHLS4001" => CSharpHlsHostFailure.GeneratorRouteRefused,
                "CWHLS2003" when reason == "incompatibleMemoryCheckpoint" => CSharpHlsHostFailure.FreshRunRequired,
                _ => kind
            };
            if (diagnostic is { Length: 9 } && diagnostic.StartsWith("CWHLS", StringComparison.Ordinal) &&
                diagnostic[5..].All(char.IsAsciiDigit))
                detail = diagnostic + " · " + detail;
            throw new CSharpHlsHostException(kind, detail[..Math.Min(detail.Length, 768)])
                { WritebackScheduleRefusal = writebackRefusal };
        }
        catch (JsonException) { } // Non-JSON stderr or malformed stdout is handled by the caller.
    }

    internal static string ReadApprovedCompanionSnapshot(ReadOnlyMemory<byte> requestBytes)
    {
        using JsonDocument request = JsonDocument.Parse(requestBytes, new JsonDocumentOptions
            { MaxDepth = 64, AllowDuplicateProperties = false });
        JsonElement companion = request.RootElement.GetProperty("companion");
        byte[] bytes = Convert.FromBase64String(companion.GetProperty("base64").GetString()!);
        if (!EqualDigest(Convert.ToHexString(SHA256.HashData(bytes)), companion.GetProperty("sha256").GetString()!))
            throw new InvalidDataException("Approved failure companion differs from the request pin.");
        using JsonDocument payload = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        string? snapshot = payload.RootElement.GetProperty("snapshotSha256").GetString();
        if (snapshot is not { Length: 64 } || !snapshot.All(Uri.IsHexDigit))
            throw new InvalidDataException("Approved failure companion is missing its snapshot pin.");
        return snapshot;
    }

    private static string ReadMemoryBirCompanionSha256(ReadOnlyMemory<byte> requestBytes)
    {
        using JsonDocument request = JsonDocument.Parse(UnwrapTransition(requestBytes.ToArray()),
            new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement companion = request.RootElement.GetProperty("companion");
        byte[] bytes = Convert.FromBase64String(companion.GetProperty("base64").GetString()!);
        string actual = Convert.ToHexString(SHA256.HashData(bytes));
        if (!EqualDigest(actual, companion.GetProperty("sha256").GetString()!))
            throw new InvalidDataException("RAM companion bytes differ from their request pin.");
        return actual;
    }

    private static IReadOnlyList<CSharpHlsStageKey> ReadMemoryBirStageKeys(JsonElement rows,
        string stepField = "step", string digestField = "digest", string dependenciesField = "dependencies")
    {
        string[] names = ["Semantic", "BIR"];
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != names.Length)
            throw new InvalidDataException("Memory BIR stage DAG must contain exactly Semantic and BIR.");
        CSharpHlsStageKey[] keys = new CSharpHlsStageKey[names.Length];
        for (int index = 0; index < names.Length; index++)
        {
            JsonElement row = rows[index];
            if (row.GetProperty(stepField).GetInt32() != index ||
                row.GetProperty(digestField).GetString() is not { Length: 64 } digest || !digest.All(Uri.IsHexDigit))
                throw new InvalidDataException("Memory BIR stage key is malformed.");
            string[] expected = index == 0 ? [] : [keys[0].Sha256];
            if (!row.GetProperty(dependenciesField).EnumerateArray().Select(value => value.GetString())
                .SequenceEqual(expected, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Memory BIR DAG dependencies differ from Semantic → BIR.");
            keys[index] = new(names[index], digest, Array.AsReadOnly(expected));
        }
        return Array.AsReadOnly(keys);
    }

    private static JsonDocument ReadManagedCompilationResultResponse(byte[] stdout,
        JsonElement approved, byte[] companionBytes, JsonElement companionRoot, string expectedRequestSha256,
        string expectedImageSha256, string expectedSourceSha256, string? expectedScheduleSha256,
        string? clockedProfile = null, StudioRamPhysicalPins? physical = null)
    {
        if (stdout.Length is < 1 or > MaximumOutputBytesPerStream)
            throw new InvalidDataException("Managed CompilationResult/v1 exceeds its byte bound.");
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(stdout, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        }
        catch (JsonException ex) { throw new InvalidDataException("Managed CompilationResult/v1 is malformed.", ex); }
        try
        {
            JsonElement root = document.RootElement;

            static string? Text(JsonElement obj, string name) => obj.TryGetProperty(name, out JsonElement value) &&
                value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            JsonElement companion = approved.GetProperty("companion");

            bool descriptor = clockedProfile is "hwp-packed-transition-v1" or "hwp-bounded-ram-1r1w-v1";
            if (clockedProfile is not null and not ("hwp-clocked-sync-enable-v1" or "hwp-packed-transition-v1" or "hwp-bounded-ram-1r1w-v1"))
                throw new InvalidDataException("Unsupported explicit clocked profile.");
            string? expectedSnapshot = descriptor ? null : companionRoot.GetProperty("snapshotSha256").GetString();
            if (!EqualDigest(Convert.ToHexString(SHA256.HashData(companionBytes)), Text(companion,"sha256") ?? "") ||
                !descriptor && expectedSnapshot is null ||
                clockedProfile is not null && (root.GetProperty("scheduleSha256").ValueKind != JsonValueKind.Null ||
                    root.GetProperty("constraintsSha256").ValueKind != JsonValueKind.Null ||
                    root.GetProperty("scheduledArchitecture").ValueKind != JsonValueKind.Null))
                throw new InvalidDataException("Clocked profile or companion is inconsistent.");
            string outputProfile = Text(root, "profileId") ?? "";
            bool transactionFsm = clockedProfile == "hwp-bounded-ram-1r1w-v1" &&
                outputProfile == "hwp-clocked-transaction-fsm-v1";
            string expectedProfile = transactionFsm ? "hwp-clocked-transaction-fsm-v1" :
                clockedProfile ?? "hwp-clocked-fixed-pipeline-v1";
            if (root.ValueKind != JsonValueKind.Object || Text(root, "schema") != (physical is not null ? "circuitweave.ram-compilation-result/v2" : "circuitweave.csharp-hls-compilation-result/v1") ||
                Text(root, "status") != "CandidateOnly" || Text(root, "code") != "CWHLS0000" ||
                outputProfile != expectedProfile ||
                Text(root, "policy") != "NotEstablished" || Text(root, "verification") != "NotRun" ||
                !root.TryGetProperty("independentlyVerified", out JsonElement verified) || verified.ValueKind != JsonValueKind.False ||
                Text(root, "requestSha256") is not { } requestSha || !EqualDigest(requestSha, expectedRequestSha256) ||
                Text(root, "captureSha256") != Text(approved, "captureSha256") ||
                Text(root, "companionSha256") != Text(companion, "sha256") ||
                Text(root, "producerImageSha256") is not { } imageSha || !EqualDigest(imageSha, expectedImageSha256) ||
                Text(root, "producerSourceSnapshotSha256") is not { } sourceSha || !EqualDigest(sourceSha, expectedSourceSha256) ||
                Text(root, "publication") != "/output/workspace/studio.project.json" ||
                expectedScheduleSha256 is not null && (Text(root, "scheduleSha256") is not { } scheduleSha || !EqualDigest(scheduleSha, expectedScheduleSha256)) ||
                Text(root, "snapshotSha256") is not { Length: 64 } snapshot || !snapshot.All(Uri.IsHexDigit) || expectedSnapshot is not null && !EqualDigest(snapshot, expectedSnapshot) ||
                Text(root, "manifestSha256") is not { Length: 64 } manifestSha || !Regex.IsMatch(manifestSha, @"\A[A-Fa-f0-9]{64}\z") ||
                Text(root, "studioSnapshot") is not { Length: 64 } studioSnapshot || !Regex.IsMatch(studioSnapshot, @"\A[A-Fa-f0-9]{64}\z") ||
                Text(root, "hwirSha256") is not { Length: 64 } hwirSha || !Regex.IsMatch(hwirSha, @"\A[A-Fa-f0-9]{64}\z") ||
                Text(root, "publicationStatus") != "CandidateOnly" ||
                !root.TryGetProperty("toolchain", out JsonElement toolchain) || toolchain.ValueKind != JsonValueKind.Object ||
                !approved.TryGetProperty("toolchain", out JsonElement requestToolchain) ||
                !JsonElement.DeepEquals(toolchain, requestToolchain) ||
                !root.TryGetProperty("producerReceipt", out JsonElement receipt) || receipt.ValueKind != JsonValueKind.Null ||
                !root.TryGetProperty("atomicReceipt", out JsonElement atomic) || atomic.ValueKind != JsonValueKind.Null ||
                !root.TryGetProperty("publicationEvidence", out JsonElement evidence) || evidence.ValueKind != JsonValueKind.Null ||
                !root.TryGetProperty("artifacts", out JsonElement artifacts) || artifacts.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Managed CompilationResult/v1 differs from the approved run or claims unsupported evidence.");
            if (physical is not null) CSharpHlsTransitionResultReader.ValidateRamV2(root, physical);
            else CSharpHlsTransitionResultReader.ValidateCompilationV1(root);
            return document;
        }
        catch { document.Dispose(); throw; }
    }

    private sealed record ManagedEvidence(byte[] Provenance, StudioRamArchitecture? Architecture,
        StudioRamLoopWitness? Loop, byte[]? Allocation, string? RankingLineageSha256, byte[]? LoopBound)
    {
        public StudioRamCandidateReviewPin? CandidateReviewPin { get; init; }
    }

    private static async Task ValidateStructuralGraphModeAsync(string manifestPath, IReadOnlyList<OutputFile> outputFiles,
        JsonElement manifest, string? approvedSchema, bool scheduled, bool ram, CancellationToken token)
    {
        JsonElement[] graphs = manifest.GetProperty("artifacts").EnumerateArray()
            .Where(a => a.GetProperty("id").GetString() == StudioStructuralGraphCapability.ArtifactId ||
                        a.GetProperty("kind").GetString() == "structuralGraph" ||
                        a.TryGetProperty("mediaType", out JsonElement media) &&
                        media.GetString() == StudioStructuralGraphCapability.MediaType)
            .ToArray();
        if (approvedSchema is null && graphs.Length == 0) return;
        if (approvedSchema is null || graphs.Length != 1 || graphs[0].GetProperty("id").GetString() != StudioStructuralGraphCapability.ArtifactId ||
            graphs[0].GetProperty("kind").GetString() != "structuralGraph" ||
            !graphs[0].TryGetProperty("mediaType", out JsonElement mediaType) ||
            mediaType.GetString() != StudioStructuralGraphCapability.MediaType ||
            !graphs[0].TryGetProperty("byteLength", out JsonElement length) ||
            !length.TryGetInt64(out long bytes) || bytes is < 1 or > 16777216)
            throw new InvalidDataException("Published structural graph differs from the approved producer mode.");
        string? path = graphs[0].GetProperty("relativePath").GetString();
        string? pin = graphs[0].GetProperty("sha256").GetString();
        if (path is null || !SafeRelative(path) || pin is null ||
            outputFiles.SingleOrDefault(file => file.RelativePath == path) is not { } output ||
            output.Bytes != bytes || !EqualDigest(output.Sha256, pin))
            throw new InvalidDataException("Structural graph differs from the inspected output inventory.");
        using StudioSecureFileTree tree = CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureFileTree.Open(Path.GetDirectoryName(manifestPath)!);
        await using FileStream stream = tree.OpenRegularRead(path);
        if (stream.Length != bytes) throw new InvalidDataException("Structural graph size changed.");
        byte[] content = new byte[checked((int)bytes)];
        await stream.ReadExactlyAsync(content, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1 || !EqualDigest(Convert.ToHexString(SHA256.HashData(content)), pin))
            throw new InvalidDataException("Structural graph bytes changed.");
        StudioGraphSnapshot graph = CircuitWeave.Studio.Model.StudioJson.DeserializeStrict<StudioGraphSnapshot>(content, token);
        if (graph.SchemaVersion != approvedSchema || graph.Trust != StudioDocumentTrust.StructuralOnly)
            throw new InvalidDataException("Structural graph schema differs from the approved producer mode.");
        if (scheduled || ram)
        {
            JsonElement[] roots = manifest.GetProperty("artifacts").EnumerateArray()
                .Where(a => a.GetProperty("id").ValueEquals("transition-design")).Take(2).ToArray();
            if (roots is not [var root] || !root.GetProperty("kind").ValueEquals("hardwareIr") ||
                root.GetProperty("sha256").GetString() is not { Length: 64 } rootPin ||
                !rootPin.All(char.IsAsciiHexDigitLower) || graph.Provenance?.HwirDigest != rootPin ||
                graph.Hierarchy is null)
                throw new InvalidDataException("Structural graph differs from its published HWIR.");
            if (ram)
            {
                if (CircuitWeave.Studio.Model.StudioSnapshotValidator.Validate(graph, token).Count != 0 ||
                    graph.Provenance is not { SourceDigest: null, BindingsLockDigest: null, RtlDigest: null,
                        ToolchainDigest: null, VerificationDigest: null } ||
                    root.GetProperty("relativePath").GetString() is not { } rootPath || !SafeRelative(rootPath) ||
                    outputFiles.SingleOrDefault(file => file.RelativePath == rootPath) is not { } rootFile ||
                    !EqualDigest(rootFile.Sha256, rootPin) || rootFile.Bytes is < 1 or > 16 * 1024 * 1024)
                    throw new InvalidDataException("RAM structural graph lacks its exact canonical HWIR.");
                await using FileStream hwirStream = tree.OpenRegularRead(rootPath);
                if (hwirStream.Length != rootFile.Bytes) throw new InvalidDataException("RAM HWIR size changed.");
                byte[] hwir = new byte[checked((int)rootFile.Bytes)];
                await hwirStream.ReadExactlyAsync(hwir, token).ConfigureAwait(false);
                if (hwirStream.ReadByte() != -1 || !EqualDigest(Convert.ToHexString(SHA256.HashData(hwir)), rootPin))
                    throw new InvalidDataException("RAM HWIR bytes changed.");
                using JsonDocument canonical = JsonDocument.Parse(hwir, new JsonDocumentOptions
                    { MaxDepth = 64, AllowDuplicateProperties = false });
                if (!canonical.RootElement.TryGetProperty("domain", out JsonElement domain) ||
                    !domain.ValueEquals("CircuitWeave/HWIR/canonical/v1") ||
                    !canonical.RootElement.GetProperty("schemaVersion").ValueEquals("hwir/v0.1"))
                    throw new InvalidDataException("RAM graph requires canonical HWIR.");
                _ = StudioHierarchyValidator.Validate(graph, canonical.RootElement, token);
            }
        }
    }

    private static Dictionary<string, string> ValidateCompilationInventory(OutputFile manifest,
        IReadOnlyList<OutputFile> outputFiles, JsonElement publication, JsonElement result, string snapshotField = "studioSnapshot")
    {
        string snapshot = result.GetProperty(snapshotField).GetString()!;
        if (snapshot is not { Length: 64 } || !snapshot.All(char.IsAsciiHexDigitLower) ||
            !EqualDigest(manifest.Sha256, result.GetProperty("manifestSha256").GetString()!) ||
            publication.TryGetProperty("snapshotDigest", out JsonElement manifestSnapshot) &&
                (manifestSnapshot.ValueKind != JsonValueKind.String || !EqualDigest(manifestSnapshot.GetString()!, snapshot)))
            throw new InvalidDataException("CompilationResult differs from the inspected manifest or snapshot.");
        Dictionary<string, OutputFile> files = outputFiles.ToDictionary(f => f.RelativePath, StringComparer.Ordinal);
        Dictionary<string, JsonElement> declared = publication.GetProperty("artifacts").EnumerateArray()
            .ToDictionary(a => a.GetProperty("id").GetString()!, StringComparer.Ordinal);
        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> artifactDigests = new(StringComparer.Ordinal);
        foreach (JsonElement artifact in result.GetProperty("artifacts").EnumerateArray())
        {
            string id = artifact.GetProperty("id").GetString() ?? "";
            string path = artifact.GetProperty("relativePath").GetString() ?? "";
            string sha = artifact.GetProperty("sha256").GetString() ?? "";
            string kind = artifact.GetProperty("kind").GetString() ?? "";
            if (id.Length is < 1 or > 128 || !SafeRelative(path) ||
                !path.StartsWith("snapshots/" + snapshot + "/", StringComparison.Ordinal) || !paths.Add(path) ||
                !Regex.IsMatch(sha, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
                !artifact.TryGetProperty("byteLength", out JsonElement size) || !size.TryGetInt64(out long bytes) || bytes < 1)
                throw new InvalidDataException("Managed CompilationResult/v1 artifact inventory is malformed or duplicated.");
            if (!files.TryGetValue(path, out OutputFile? file) || file.Bytes != bytes || !EqualDigest(file.Sha256, sha) ||
                !declared.Remove(id, out JsonElement entry) || entry.GetProperty("relativePath").GetString() != path ||
                !EqualDigest(entry.GetProperty("sha256").GetString()!, sha) ||
                entry.GetProperty("byteLength").GetInt64() != bytes ||
                entry.GetProperty("kind").GetString() != JsonNamingPolicy.CamelCase.ConvertName(kind))
                throw new InvalidDataException("Compilation artifact differs from the manifest or inspected bytes.");
            artifactDigests.Add(id, sha);
        }
        if (declared.Count != 0) throw new InvalidDataException("Compilation inventory omits manifest artifacts.");
        return artifactDigests;
    }

    private static async Task<ManagedEvidence> ValidateManagedCompilationInventoryAsync(string manifestPath, OutputFile manifest,
        IReadOnlyList<OutputFile> outputFiles, JsonElement publication, JsonElement result, JsonElement envelope, JsonElement companionRoot,
        string? clockedProfile, CancellationToken token, CSharpHlsScheduledInput? approvedResume = null,
        CSharpHlsStageCheckpoint? approvedMemoryBirResume = null, string? approvedOpcode = null,
        StudioRankedPublication? ranking = null, bool requireFixedBindingsV4 = false, bool? requireCandidateReviewPin = false)
    {
        Dictionary<string, string> artifactDigests = ValidateCompilationInventory(manifest, outputFiles, publication, result);
        Dictionary<string, string>.KeyCollection ids = artifactDigests.Keys;
        string profileId = result.GetProperty("profileId").GetString() ?? "";
        bool transactionFsm = profileId == "hwp-clocked-transaction-fsm-v1";
        if (profileId is not ("hwp-clocked-fixed-pipeline-v1" or "hwp-clocked-sync-enable-v1" or
            "hwp-packed-transition-v1" or "hwp-bounded-ram-1r1w-v1" or "hwp-clocked-transaction-fsm-v1") ||
            transactionFsm && clockedProfile != "hwp-bounded-ram-1r1w-v1" ||
            ids.Count == 0 || !ids.Contains("transition-provenance") || !ids.Contains("transition-design") ||
            (result.GetProperty("scheduleSha256").ValueKind == JsonValueKind.String) != ids.Contains("retained-schedule") ||
            !ids.Contains("csharp-hls-design-index") ||
            profileId is "hwp-packed-transition-v1" or "hwp-bounded-ram-1r1w-v1" or "hwp-clocked-transaction-fsm-v1" &&
                (ids.Contains("retained-schedule") || ids.Contains("schedule-constraints")) ||
            !ids.Contains("retained-schedule") && (!ids.Contains("transition-rtl") || ids.Contains("schedule-constraints")) ||
            profileId == "hwp-packed-transition-v1" && (!artifactDigests.TryGetValue("packed-transition",out string? packed) || !EqualDigest(packed,result.GetProperty("companionSha256").GetString()!) || ids.Contains("ram-transition")) ||
            profileId is "hwp-bounded-ram-1r1w-v1" or "hwp-clocked-transaction-fsm-v1" && (!artifactDigests.TryGetValue("ram-transition",out string? ram) || !EqualDigest(ram,result.GetProperty("companionSha256").GetString()!) || ids.Contains("packed-transition")) ||
            profileId is not "hwp-packed-transition-v1" && ids.Contains("packed-transition") ||
            profileId is not ("hwp-bounded-ram-1r1w-v1" or "hwp-clocked-transaction-fsm-v1") && ids.Contains("ram-transition") ||
            !artifactDigests.TryGetValue("transition-design", out string? designSha) ||
            !EqualDigest(designSha, result.GetProperty("hwirSha256").GetString()!) ||

            ids.Contains("retained-schedule") && !EqualDigest(artifactDigests["retained-schedule"], result.GetProperty("scheduleSha256").GetString()!) ||
            result.TryGetProperty("constraintsSha256", out JsonElement constraints) && constraints.ValueKind == JsonValueKind.String &&
                (!artifactDigests.TryGetValue("schedule-constraints", out string? constraintsArtifactSha) ||
                 !EqualDigest(constraintsArtifactSha, constraints.GetString()!)))
            throw new InvalidDataException("Managed CompilationResult/v1 omits required candidate artifacts.");

        // A matching file inventory alone cannot bind the advertised root to its design.
        byte[]? pinnedProvenanceBytes = null;
        Dictionary<string, byte[]> ramBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        async Task<JsonDocument> ReadPinnedAsync(string id, string expectedKind = "CandidateRunProvenance",
            long maximumBytes = 2 * 1024 * 1024)
        {
            JsonElement row = result.GetProperty("artifacts").EnumerateArray().Single(a => a.GetProperty("id").GetString() == id);
            if (row.GetProperty("kind").GetString() != expectedKind || row.GetProperty("byteLength").GetInt64() > maximumBytes)
                throw new InvalidDataException("Unexpected managed evidence kind or size.");
            string file = Path.Combine(Path.GetDirectoryName(manifestPath)!, row.GetProperty("relativePath").GetString()!);
            SafeToolPaths.CheckComponentsNoLinks(file, directory: false);
            await using FileStream input = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous);
            if (input.Length != row.GetProperty("byteLength").GetInt64()) throw new InvalidDataException("Changed managed evidence size.");
            byte[] content = new byte[(int)input.Length];
            await input.ReadExactlyAsync(content,token).ConfigureAwait(false);
            if (input.ReadByte() != -1 || !EqualDigest(Convert.ToHexString(SHA256.HashData(content)),artifactDigests[id]))
                throw new InvalidDataException("Changed managed evidence.");
            if (id == "transition-provenance") pinnedProvenanceBytes = content;
            if (id is "ram-loop-bound" or "ram-allocation" or "ram-architecture-lineage") ramBytes.Add(id, content);
            return JsonDocument.Parse(content,new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        }
        if (artifactDigests.ContainsKey("ram-ranking-lineage") != (ranking is not null))
            throw new InvalidDataException("Missing or unsolicited ranking lineage.");
        bool hasCandidateReviewPin = artifactDigests.ContainsKey("ram-candidate-review-pin");
        if (requireCandidateReviewPin is { } required && hasCandidateReviewPin != required ||
            hasCandidateReviewPin && (ranking is not null || !transactionFsm || !result.GetProperty("schema").ValueEquals(CSharpHlsTransitionResultReader.RamCompilationSchemaV2)))
            throw new InvalidDataException("Missing or unsolicited RAM candidate review pin.");
        if (artifactDigests.ContainsKey("fixed-bindings") != requireFixedBindingsV4 ||
            requireFixedBindingsV4 && (profileId != "hwp-clocked-fixed-pipeline-v1" || !ids.Contains("scheduled-lineage") ||
                !ids.Contains("retained-schedule") || !result.GetProperty("schema").ValueEquals("circuitweave.csharp-hls-compilation-result/v1")))
            throw new InvalidDataException("Missing or unsolicited published fixed bindings.");
        if (requireFixedBindingsV4)
        {
            using JsonDocument bindings = await ReadPinnedAsync("fixed-bindings", maximumBytes: 96 * 1024).ConfigureAwait(false);
            JsonElement mapping = bindings.RootElement;
            if (!mapping.GetProperty("schema").ValueEquals("circuitweave.fixed-bindings/v4") ||
                !JsonElement.DeepEquals(mapping.GetProperty("requestSha256"), result.GetProperty("requestSha256")) ||
                !JsonElement.DeepEquals(mapping.GetProperty("snapshotSha256"), result.GetProperty("snapshotSha256")) ||
                !JsonElement.DeepEquals(mapping.GetProperty("hwirSha256"), result.GetProperty("hwirSha256")))
                throw new InvalidDataException("Published fixed bindings differ from the approved compilation.");
        }
        string? rankingLineageSha256 = null;
        if (ranking is not null)
        {
            using JsonDocument rankingProof = await ReadPinnedAsync("ram-ranking-lineage").ConfigureAwait(false);
            string lineagePin = artifactDigests["ram-ranking-lineage"];
            ranking.ValidateLineage(rankingProof.RootElement, lineagePin);
            rankingLineageSha256 = lineagePin;
        }
        if (approvedResume is not null)
        {
            using JsonDocument retained = await ReadPinnedAsync("retained-schedule").ConfigureAwait(false);
            using JsonDocument approved = JsonDocument.Parse(approvedResume.Bytes,
                new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
            JsonElement actual = retained.RootElement;
            if (actual.ValueKind != JsonValueKind.Object ||
                !actual.TryGetProperty("schema", out JsonElement schema) ||
                schema.GetString() != "circuitweave.retained-schedule/v1" ||
                !actual.TryGetProperty("certificate", out JsonElement certificate) ||
                certificate.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Resumed publication has no retained schedule certificate.");

            Dictionary<string, JsonElement> approvedFields = approved.RootElement.EnumerateObject()
                .Where(property => property.Name is not ("schema" or "certificate"))
                .ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
            Dictionary<string, JsonElement> actualFields = actual.EnumerateObject()
                .Where(property => property.Name is not ("schema" or "certificate"))
                .ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
            foreach (string name in approvedFields.Keys.Union(actualFields.Keys, StringComparer.Ordinal))
            {
                bool hasApproved = approvedFields.TryGetValue(name, out JsonElement approvedValue);
                bool hasActual = actualFields.TryGetValue(name, out JsonElement actualValue);
                if (hasApproved && hasActual)
                {
                    if (!JsonElement.DeepEquals(approvedValue, actualValue))
                        throw new InvalidDataException("Published retained schedule changed approved constraints.");
                }
                else if (name == "dedicatedForwarding" && (hasApproved ? approvedValue.GetBoolean() : actualValue.GetBoolean()))
                    throw new InvalidDataException("Published schedule omitted a true forwarding policy.");
                else if (name == "additionalResults" && (hasApproved ? approvedValue.ValueKind != JsonValueKind.Null : actualValue.ValueKind != JsonValueKind.Null))
                    throw new InvalidDataException("Published schedule omitted non-null result bindings.");
                else if (name is not ("dedicatedForwarding" or "additionalResults"))
                    throw new InvalidDataException("Published retained schedule omits an approved constraint.");
            }
        }
        using JsonDocument index = await ReadPinnedAsync("csharp-hls-design-index").ConfigureAwait(false);
        using JsonDocument evidence = await ReadPinnedAsync("transition-provenance").ConfigureAwait(false);
        using JsonDocument? boundDesign = transactionFsm
            ? await ReadPinnedAsync("transition-design", "HardwareIr", 8 * 1024 * 1024).ConfigureAwait(false)
            : null;
        if (boundDesign is not null)
            ValidateTransactionCompletionHwir(boundDesign.RootElement, result.GetProperty("transactionCompletion"));
        JsonElement proof = evidence.RootElement;
        if (approvedMemoryBirResume is not null &&
            (!proof.TryGetProperty("memoryBirCheckpointSha256", out JsonElement memoryCheckpoint) ||
             memoryCheckpoint.ValueKind != JsonValueKind.String ||
             !EqualDigest(memoryCheckpoint.GetString()!, approvedMemoryBirResume.Sha256)))
            throw new InvalidDataException("Published transition provenance differs from the resumed Memory BIR checkpoint.");
        if (clockedProfile is "hwp-bounded-ram-1r1w-v1" or "hwp-clocked-sync-enable-v1")
        {
            JsonElement approvedTransition;
            if (clockedProfile == "hwp-clocked-sync-enable-v1")
            {
                approvedTransition = envelope.GetProperty("transition");
                if (!JsonElement.DeepEquals(proof.GetProperty("transition"), approvedTransition))
                    throw new InvalidDataException("Managed explicit-clocked transition differs from the approved request.");
            }
            else
            {
                if (!JsonElement.DeepEquals(proof.GetProperty("transition"), companionRoot))
                    throw new InvalidDataException("Managed RAM transition differs from the approved companion.");
            }
        }
        foreach (string key in new[] { "profileId", "requestSha256", "snapshotSha256", "companionSha256", "captureSha256",
            "producerImageSha256", "producerSourceSnapshotSha256", "hwirSha256", "scheduleSha256", "constraintsSha256" })
            if (!JsonElement.DeepEquals(result.GetProperty(key), proof.GetProperty(key)))
                throw new InvalidDataException("Managed provenance differs from the compilation result.");
        JsonElement indexed = index.RootElement;
        foreach (string key in new[] { "snapshotSha256", "companionSha256", "defaultRootId" })
            if (!JsonElement.DeepEquals(result.GetProperty(key), indexed.GetProperty(key)))
                throw new InvalidDataException("Managed design index identity mismatch.");
        JsonElement roots = indexed.GetProperty("roots");
        JsonElement reported = result.GetProperty("roots");
        if (roots.GetArrayLength() != 1 || reported.GetArrayLength() != 1 ||
            roots[0].GetProperty("rootId").GetString() != indexed.GetProperty("defaultRootId").GetString() ||
            roots[0].GetProperty("designArtifactId").GetString() != "transition-design" ||
            roots[0].GetProperty("designArtifactSha256").GetString() != designSha ||
            roots[0].GetProperty("validatorDigest").GetString() != proof.GetProperty("validatorDigest").GetString() ||
            roots[0].GetProperty("rtlArtifactSha256").GetString() != artifactDigests.GetValueOrDefault("transition-rtl") ||
            roots[0].GetProperty("rtlArtifactId").GetString() != (ids.Contains("transition-rtl") ? "transition-rtl" : null) ||
            proof.GetProperty("rtlSha256").GetString() != artifactDigests.GetValueOrDefault("transition-rtl") ||
            proof.GetProperty("verification").GetString() != "NotRun" || proof.GetProperty("independentlyVerified").GetBoolean())
            throw new InvalidDataException("Managed root, RTL or validation pins disagree.");
        if (result.GetProperty("schema").ValueEquals(CSharpHlsTransitionResultReader.RamCompilationSchemaV2) &&
            (reported[0].GetProperty("symbolIdentitySha256").GetString() != roots[0].GetProperty("symbolIdentitySha256").GetString() ||
             reported[0].GetProperty("symbolIdentitySha256").GetString() != proof.GetProperty("transition").GetProperty("symbolSha256").GetString()))
            throw new InvalidDataException("Staged RAM declaration differs from the approved companion or design index.");
        foreach (string key in new[] { "rootId", "status", "code", "symbolIdentitySha256", "designArtifactId", "designArtifactSha256", "rtlStatus", "rtlArtifactId", "rtlArtifactSha256" })
            if (!JsonElement.DeepEquals(reported[0].GetProperty(key), roots[0].GetProperty(key)))
                throw new InvalidDataException("Managed root differs from design index.");
        StudioRamArchitecture? architecture = null;
        StudioRamLoopWitness? loop = null;
        string[] ramIds = ["ram-allocation", "ram-architecture-lineage", "ram-loop-bound"];
        if (boundDesign is not null)
        {
            if (!ramIds.All(ids.Contains))
                throw new InvalidDataException("Missing RAM allocation, architecture lineage or loop witness.");
            foreach (string id in ramIds)
            {
                using JsonDocument pinned = await ReadPinnedAsync(id).ConfigureAwait(false);
            }
            byte[] plan = ramBytes[ramIds[0]], lineage = ramBytes[ramIds[1]];
            loop = CSharpHlsRamLoopReader.Read(ramBytes[ramIds[2]], plan, lineage,
                result.GetProperty("transactionCompletion").GetProperty("maximumCompletionEnabledEdges").GetInt32());
            token.ThrowIfCancellationRequested();
            architecture = CSharpHlsRamAllocationReader.ReadBound(plan, lineage,
                result.GetProperty("requestSha256").GetString()!, result.GetProperty("snapshotSha256").GetString()!,
                designSha, artifactDigests.GetValueOrDefault("transition-rtl"), approvedOpcode, loop,
                boundDesign.RootElement.GetProperty("modules")[0], result.GetProperty("transactionCompletion"));
            if (approvedMemoryBirResume is { } retainedBir &&
                (architecture.ArchitectureCheckpointSha256 is not { } architecturePin ||
                 architecture.HwirCheckpointSha256 is not { } hwirPin ||
                 EqualDigest(architecturePin, retainedBir.Sha256) || EqualDigest(hwirPin, retainedBir.Sha256)))
                throw new InvalidDataException("Resumed RAM result requires distinct BIR, Architecture and HWIR checkpoint pins.");
        }
        else if (approvedOpcode is not null || ramIds.Any(ids.Contains))
            throw new InvalidDataException("RAM allocation requires the approved transaction FSM profile.");
        ManagedEvidence evidenceResult = new ManagedEvidence(pinnedProvenanceBytes ?? throw new InvalidDataException("Managed provenance bytes were not pinned."),
            architecture, loop, ramBytes.GetValueOrDefault("ram-allocation"), rankingLineageSha256,
            ramBytes.GetValueOrDefault("ram-loop-bound"));
        if (hasCandidateReviewPin)
        {
            using JsonDocument pin = await ReadPinnedAsync("ram-candidate-review-pin", maximumBytes: 4096).ConfigureAwait(false);
            evidenceResult = evidenceResult with { CandidateReviewPin = ReadPublishedCandidateReviewPin(pin.RootElement, result, evidenceResult) };
        }
        return evidenceResult;
    }

    private static void ValidateTransactionCompletionHwir(JsonElement design, JsonElement completion)
    {
        static string String(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement field) &&
            field.ValueKind == JsonValueKind.String ? field.GetString()! :
            throw new InvalidDataException("Transaction FSM completion or HWIR field is missing: " + name);
        static int Integer(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement field) &&
            field.TryGetInt32(out int number) ? number :
            throw new InvalidDataException("Transaction FSM completion or HWIR field is not an integer: " + name);
        if (completion.ValueKind != JsonValueKind.Object ||
            String(completion, "schema") != "circuitweave.bounded-transaction-completion/v1" ||
            String(completion, "kind") != "BoundedVariable" ||
            String(completion, "startPolicy") != "AutomaticFromIdleOnEnabledEdge" ||
            String(completion, "completionSignal") != "out_valid" ||
            String(completion, "enableSignal") != "enable" ||
            String(completion, "stallSemantics") != "HoldWhenDisabledResetDominates")
            throw new InvalidDataException("Transaction FSM completion contract is unsupported.");
        int minimum = Integer(completion, "minimumCompletionEnabledEdges");
        int maximum = Integer(completion, "maximumCompletionEnabledEdges");
        string clock = String(completion, "clockDomain");
        if (minimum is < 1 || maximum is < 2 or > 65536 || minimum > maximum || clock.Length is < 1 or > 128 ||
            String(design, "domain") != "CircuitWeave/HWIR/canonical/v1" ||
            String(design, "schemaVersion") != "hwir/v0.1" ||
            String(design.GetProperty("toolchain"), "hardwareLanguageProfile") != "hwp-clocked-transaction-fsm-v1")
            throw new InvalidDataException("Transaction FSM bounds or canonical HWIR identity is malformed.");
        JsonElement modules = design.GetProperty("modules");
        if (modules.ValueKind != JsonValueKind.Array || modules.GetArrayLength() != 1)
            throw new InvalidDataException("Transaction FSM HWIR must contain one canonical module.");
        JsonElement module = modules[0];
        if (String(design, "topModule") != String(module, "name"))
            throw new InvalidDataException("Transaction FSM HWIR top module identity is inconsistent.");
        JsonElement timing = module.GetProperty("contract").GetProperty("timing");
        if (Integer(timing, "latencyCycles") != maximum ||
            Integer(timing, "initiationInterval") != maximum || String(timing, "clockDomain") != clock)
            throw new InvalidDataException("Transaction FSM HWIR timing differs from its bounded completion contract.");
        bool Port(JsonElement ports, string name, string direction, bool clockPort = false)
        {
            if (ports.ValueKind != JsonValueKind.Array) return false;
            foreach (JsonElement port in ports.EnumerateArray())
            {
                if (String(port, "name") != name || String(port, "direction") != direction ||
                    Integer(port.GetProperty("type"), "width") != 1)
                    continue;
                if (!clockPort || String(port, "kind") == "Clock") return true;
            }
            return false;
        }
        JsonElement modulePorts = module.GetProperty("ports");
        JsonElement contractPorts = module.GetProperty("contract").GetProperty("ports");
        JsonElement clockDomains = module.GetProperty("clockDomains");
        bool domainBound = clockDomains.ValueKind == JsonValueKind.Array && clockDomains.EnumerateArray().Any(domain =>
            String(domain, "name") == clock && String(domain, "edge") == "Rising");
        if (!Port(modulePorts, clock, "Input", clockPort: true) ||
            !Port(modulePorts, "enable", "Input") || !Port(modulePorts, "out_valid", "Output") ||
            !Port(contractPorts, clock, "Input", clockPort: true) ||
            !Port(contractPorts, "enable", "Input") || !Port(contractPorts, "out_valid", "Output") || !domainBound)
            throw new InvalidDataException("Transaction FSM HWIR ports or clock domain disagree with its completion contract.");
    }

    private static async Task ValidatePublishedConstraintsDigestAsync(string manifestPath,
        IReadOnlyList<OutputFile> outputFiles, JsonElement manifest, string expectedConstraintsSha256, CancellationToken token)
    {
        if (!manifest.TryGetProperty("artifacts", out JsonElement artifacts) ||
            artifacts.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Scheduled publication has no artifact inventory.");
        JsonElement[] matches = artifacts.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object &&
            item.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String &&
            id.GetString() == "schedule-constraints").Take(2).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("Missing or ambiguous schedule constraints.");
        JsonElement constraint = matches[0];
        long? manifestArtifactBytes = constraint.TryGetProperty("byteLength", out JsonElement byteLength) &&
            byteLength.ValueKind == JsonValueKind.Number && byteLength.TryGetInt64(out long parsedBytes)
                ? parsedBytes : null;
        if (matches.Length != 1 || !matches[0].TryGetProperty("sha256", out JsonElement sha) ||
            sha.ValueKind != JsonValueKind.String || sha.GetString() is not { } constraintsSha ||
            !Regex.IsMatch(constraintsSha, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
            !EqualDigest(constraintsSha, expectedConstraintsSha256) ||
            !constraint.TryGetProperty("kind", out JsonElement kind) || kind.ValueKind != JsonValueKind.String ||
            kind.GetString() != "CandidateRunProvenance" || manifestArtifactBytes is null or < 1 or > 1024 * 1024 ||
            !matches[0].TryGetProperty("relativePath", out JsonElement relative) ||
            relative.ValueKind != JsonValueKind.String || !SafeRelative(relative.GetString()!) ||
            !relative.GetString()!.StartsWith("snapshots/", StringComparison.Ordinal))
            throw new InvalidDataException("Scheduled publication does not identify exactly one safe constraints artifact.");
        OutputFile[] files = outputFiles.Where(file => file.RelativePath == relative.GetString()).Take(2).ToArray();
        if (files.Length != 1 || files[0].Bytes != manifestArtifactBytes || !EqualDigest(files[0].Sha256, constraintsSha))
            throw new InvalidDataException("Published constraints artifact bytes differ from the manifest digest.");
        string publicationRoot = Path.GetDirectoryName(Path.GetFullPath(manifestPath)) ??
            throw new InvalidDataException("Scheduled publication manifest has no parent directory.");
        string artifactPath = Path.GetFullPath(Path.Combine(publicationRoot,
            relative.GetString()!.Replace('/', Path.DirectorySeparatorChar)));
        if (!SafeToolPaths.IsWithin(publicationRoot, artifactPath))
            throw new InvalidDataException("Constraints artifact escapes the publication directory.");
        SafeToolPaths.CheckComponentsNoLinks(artifactPath, directory: false);
        await using FileStream stream = new(artifactPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 or > 1024 * 1024 || files[0].Bytes != stream.Length)
            throw new InvalidDataException("Published constraints artifact exceeds its byte bound.");
        string actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
        if (stream.Length != files[0].Bytes || !EqualDigest(actual, constraintsSha))
            throw new InvalidDataException("Published constraints artifact digest changed after inspection.");
    }

    internal static (byte[] Receipt, string Publication, string? AtomicReceiptSha256) ReadProducerResponse(byte[] stdout)
    {
        if (stdout.Length is < 1 or > MaximumOutputBytesPerStream)
            throw new InvalidDataException("Core producer response exceeds its byte bound.");
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(stdout, new JsonDocumentOptions
            {
                MaxDepth = 32,
                AllowDuplicateProperties = false
            });
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Core producer response contains malformed or duplicate JSON fields.", ex);
        }
        using JsonDocument documentLease = document;
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("status", out JsonElement status) ||
            status.GetString() != "CandidateOnly" || !root.TryGetProperty("publication", out JsonElement publication) ||
            publication.ValueKind != JsonValueKind.String || !root.TryGetProperty("receipt", out JsonElement receipt) ||
            receipt.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core producer response is not a bounded CandidateOnly publication receipt.");
        string? atomicReceiptSha256 = null;
        if (root.TryGetProperty("atomicReceipt", out JsonElement atomicReceipt))
        {
            if (atomicReceipt.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Core producer atomicReceipt pointer must be an object.");
            HashSet<string> pointerFields = new(StringComparer.Ordinal);
            foreach (JsonProperty property in atomicReceipt.EnumerateObject())
                if (!pointerFields.Add(property.Name) || property.Name is not ("schema" or "artifactId" or "sha256"))
                    throw new InvalidDataException("Core producer atomicReceipt pointer has duplicate or unsupported fields.");
            if (pointerFields.Count != 3 ||
                !atomicReceipt.TryGetProperty("schema", out JsonElement atomicSchema) || atomicSchema.ValueKind != JsonValueKind.String ||
                atomicSchema.GetString() is not ("circuitweave.csharp-hls-atomic-receipt/v1" or
                    "circuitweave.csharp-hls-atomic-receipt/v2" or
                    "circuitweave.csharp-hls-atomic-receipt/v3" or
                    "circuitweave.csharp-hls-atomic-receipt/v4" or
                    "circuitweave.csharp-hls-atomic-receipt/v5" or
                    "circuitweave.csharp-hls-atomic-receipt/v6") ||
                !atomicReceipt.TryGetProperty("artifactId", out JsonElement atomicId) || atomicId.ValueKind != JsonValueKind.String ||
                atomicId.GetString() != "csharp-hls-atomic-receipt" ||
                !atomicReceipt.TryGetProperty("sha256", out JsonElement atomicSha) || atomicSha.ValueKind != JsonValueKind.String ||
                atomicSha.GetString() is not { } digest || !Regex.IsMatch(digest, @"\A[a-fA-F0-9]{64}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Core producer atomicReceipt pointer schema, artifact ID, or SHA-256 is invalid (schema='" +
                    (atomicReceipt.TryGetProperty("schema", out JsonElement diagnosticSchema) && diagnosticSchema.ValueKind == JsonValueKind.String
                        ? diagnosticSchema.GetString() : "<missing-or-non-string>") + "', artifactId='" +
                    (atomicReceipt.TryGetProperty("artifactId", out JsonElement diagnosticId) && diagnosticId.ValueKind == JsonValueKind.String
                        ? diagnosticId.GetString() : "<missing-or-non-string>") + "', sha256Length=" +
                    (atomicReceipt.TryGetProperty("sha256", out JsonElement diagnosticSha) && diagnosticSha.ValueKind == JsonValueKind.String
                        ? diagnosticSha.GetString()!.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) : "<missing-or-non-string>") + ").");
            atomicReceiptSha256 = digest;
        }
        byte[] receiptBytes = Encoding.UTF8.GetBytes(receipt.GetRawText());
        if (receiptBytes.Length is < 1 or > 512 * 1024)
            throw new InvalidDataException("Core producer receipt exceeds its byte bound.");
        return (receiptBytes, publication.GetString()!, atomicReceiptSha256);
    }

    private static JsonDocument ParseScalarCompilation(byte[] stdout)
    {
        if (stdout.Length is < 1 or > MaximumOutputBytesPerStream)
            throw new InvalidDataException("Core compilation result exceeds its byte bound.");
        try { return JsonDocument.Parse(stdout, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false }); }
        catch (JsonException ex) { throw new InvalidDataException("Malformed Core compilation result.", ex); }
    }

    internal static (byte[] Receipt, string Publication, string? AtomicReceiptSha256) ReadCompilationResultResponse(
        byte[] stdout, string expectedRequestSha256, string expectedProducerImageSha256,
        string expectedProducerSourceSnapshotSha256, string expectedProfileSourceSnapshotSha256)
    {
        using JsonDocument document = ParseScalarCompilation(stdout);
        return ReadCompilationResultResponse(document.RootElement, expectedRequestSha256, expectedProducerImageSha256,
            expectedProducerSourceSnapshotSha256, expectedProfileSourceSnapshotSha256);
    }

    private static void ValidateScalarRoots(JsonElement result, JsonElement receipt)
    {
        JsonElement index = receipt.GetProperty("designIndex");
        Dictionary<string, JsonElement> rows = result.GetProperty("roots").EnumerateArray()
            .ToDictionary(row => row.GetProperty("rootId").GetString()!, StringComparer.Ordinal);
        if (!JsonElement.DeepEquals(result.GetProperty("defaultRootId"), index.GetProperty("defaultRootId")) ||
            !JsonElement.DeepEquals(result.GetProperty("hwirSha256"), receipt.GetProperty("hwir").GetProperty("canonicalSha256")) ||
            rows.Count != index.GetProperty("roots").GetArrayLength())
            throw new InvalidDataException("Scalar result and receipt disagree on the selected design.");
        string[] fields = ["status", "code", "designArtifactId", "designArtifactSha256", "rtlStatus", "rtlArtifactId", "rtlArtifactSha256"];
        foreach (JsonElement item in index.GetProperty("roots").EnumerateArray())
        {
            if (!rows.Remove(item.GetProperty("rootId").GetString() ?? "", out JsonElement row))
                throw new InvalidDataException("Unexpected or duplicate scalar receipt root.");
            foreach (string field in fields)
            {
                JsonElement value = row.GetProperty(field);
                if (item.TryGetProperty(field, out JsonElement actual)
                    ? !JsonElement.DeepEquals(value, actual) : value.ValueKind != JsonValueKind.Null)
                    throw new InvalidDataException("Scalar result differs from the receipt root " + field + ".");
            }
        }
    }

    private static (byte[] Receipt, string Publication, string? AtomicReceiptSha256) ReadCompilationResultResponse(
        JsonElement root, string expectedRequestSha256, string expectedProducerImageSha256,
        string expectedProducerSourceSnapshotSha256, string expectedProfileSourceSnapshotSha256)
    {
        static string? Text(JsonElement obj, string name) => obj.TryGetProperty(name, out JsonElement value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (root.ValueKind != JsonValueKind.Object || Text(root, "schema") != "circuitweave.csharp-hls-compilation-result/v1" ||
            Text(root, "status") != "CandidateOnly" || Text(root, "code") != "CWHLS0000" ||
            Text(root, "profileId") != "hwp-scalar-v1" || Text(root, "policy") != "NotEstablished" ||
            Text(root, "verification") != "NotRun" || !root.TryGetProperty("independentlyVerified", out JsonElement verified) ||
            verified.ValueKind != JsonValueKind.False || Text(root, "requestSha256") is not { } requestSha ||
            !EqualDigest(requestSha, expectedRequestSha256) || Text(root, "snapshotSha256") is not { } snapshotSha ||
            !Regex.IsMatch(snapshotSha, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
            Text(root, "publication") != "/output/workspace/studio.project.json" ||
            Text(root, "producerImageSha256") is not { } imageSha || !EqualDigest(imageSha, expectedProducerImageSha256) ||
            Text(root, "producerSourceSnapshotSha256") is not { } sourceSha || !EqualDigest(sourceSha, expectedProducerSourceSnapshotSha256) ||
            !root.TryGetProperty("producerReceipt", out JsonElement receipt) || receipt.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core CompilationResult/v1 does not match the approved scalar run.");
        CSharpHlsTransitionResultReader.ValidateCompilationV1(root);
        ValidateScalarRoots(root, receipt);
        if (Text(root, "publicationStatus") != "CandidateOnly" ||
            Text(root, "captureSha256") != Text(receipt, "captureSha256") ||
            Text(root, "companionSha256") != Text(receipt, "companionSha256") ||
            Text(root, "producerImageSha256") != Text(receipt, "producerImageSha256") ||
            Text(root, "producerSourceSnapshotSha256") != Text(receipt, "producerSourceSnapshotSha256") ||
            !JsonElement.DeepEquals(root.GetProperty("profileId"), receipt.GetProperty("profileId")))
            throw new InvalidDataException("Scalar compilation and receipt describe different runs.");
        if (Text(receipt, "snapshotSha256") is not { } receiptSnapshotSha || !EqualDigest(receiptSnapshotSha, snapshotSha) ||
            Text(receipt, "requestSha256") is not { } receiptRequestSha || !EqualDigest(receiptRequestSha, expectedRequestSha256))
            throw new InvalidDataException("CompilationResult/v1 identity differs from its embedded producer receipt.");
        if (Text(receipt, "producerSourceSnapshotSha256") is not { } receiptSourceSha ||
            !EqualDigest(receiptSourceSha, expectedProfileSourceSnapshotSha256))
            throw new InvalidDataException("CompilationResult/v1 producer source snapshot differs from the pinned runtime profile.");
        if (Text(root, "manifestSha256") is not { } manifestSha || !Regex.IsMatch(manifestSha, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
            Text(root, "studioSnapshot") is not { } studioSnapshot || !Regex.IsMatch(studioSnapshot, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
            !string.Equals(Text(receipt, "manifestSha256"), manifestSha, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Text(receipt, "studioSnapshotSha256"), studioSnapshot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("CompilationResult/v1 publication identity differs from its embedded receipt.");
        string? atomicSha = null;
        if (!root.TryGetProperty("atomicReceipt", out JsonElement atomicReceipt) || atomicReceipt.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core CompilationResult/v1 is missing its atomic receipt pointer.");
        HashSet<string> pointerFields = new(StringComparer.Ordinal);
        foreach (JsonProperty property in atomicReceipt.EnumerateObject())
            if (!pointerFields.Add(property.Name) || property.Name is not ("schema" or "artifactId" or "sha256"))
                throw new InvalidDataException("Compilation result atomic receipt pointer has duplicate or unsupported fields.");
        if (pointerFields.Count != 3 || Text(atomicReceipt, "schema") != "circuitweave.csharp-hls-atomic-receipt/v5" ||
            Text(atomicReceipt, "artifactId") != "csharp-hls-atomic-receipt" || Text(atomicReceipt, "sha256") is not { } atomicDigest ||
            !Regex.IsMatch(atomicDigest, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Compilation result atomic receipt pointer is invalid.");
        if (!root.TryGetProperty("publicationEvidence", out JsonElement evidence) || evidence.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core CompilationResult/v1 is missing its publication evidence pointer.");
        HashSet<string> evidenceFields = new(StringComparer.Ordinal);
        foreach (JsonProperty property in evidence.EnumerateObject())
            if (!evidenceFields.Add(property.Name) || property.Name is not ("schema" or "artifactId" or "sha256"))
                throw new InvalidDataException("Compilation result publication evidence pointer has duplicate or unsupported fields.");
        if (evidenceFields.Count != 3 || Text(evidence, "schema") != "circuitweave.csharp-hls-publication-evidence/v3" ||
            Text(evidence, "artifactId") != "csharp-hls-publication-evidence" || Text(evidence, "sha256") is not { } evidenceDigest ||
            !Regex.IsMatch(evidenceDigest, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Compilation result publication evidence pointer is invalid.");
        atomicSha = atomicDigest;
        byte[] receiptBytes = Encoding.UTF8.GetBytes(receipt.GetRawText());
        if (receiptBytes.Length is < 1 or > 512 * 1024)
            throw new InvalidDataException("Embedded Core producer receipt exceeds its byte bound.");
        return (receiptBytes, Text(root, "publication")!, atomicSha);
    }

    internal static void ValidateProducerReceiptToolchain(ReadOnlySpan<byte> receiptBytes,
        ReadOnlySpan<byte> requestBytes, CSharpHlsProducerRuntimeProfile profile,
        string? expectedProducerImageSha256 = null, string? expectedSourceSnapshotSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        using JsonDocument request = JsonDocument.Parse(requestBytes.ToArray(), new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 32 });
        using JsonDocument receipt = JsonDocument.Parse(receiptBytes.ToArray(), new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement requestRoot = request.RootElement;
        JsonElement receiptRoot = receipt.RootElement;
        static string? Text(JsonElement element, string name) => element.TryGetProperty(name, out JsonElement value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (requestRoot.ValueKind != JsonValueKind.Object || receiptRoot.ValueKind != JsonValueKind.Object ||
            Text(receiptRoot, "schema") != "circuitweave.csharp-hls-receipt/v1" ||
            !requestRoot.TryGetProperty("toolchain", out JsonElement requestToolchain) ||
            requestToolchain.ValueKind != JsonValueKind.Object ||
            !receiptRoot.TryGetProperty("toolchain", out JsonElement receiptToolchain) ||
            receiptToolchain.ValueKind != JsonValueKind.Object ||
            !receiptRoot.TryGetProperty("rtl", out JsonElement rtl) || rtl.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core producer receipt is missing its versioned toolchain or RTL identity.");

        foreach (string field in new[] { "sdkVersion", "languageVersion", "roslynVersion", "backendId" })
        {
            string? requested = Text(requestToolchain, field);
            string? reported = Text(receiptToolchain, field);
            if (requested is null || !string.Equals(requested, reported, StringComparison.Ordinal))
                throw new InvalidDataException("Core producer receipt toolchain differs from the frozen request: " + field);
        }

        JsonElement firtoolVersionValue = receiptToolchain.TryGetProperty("firtoolVersion", out JsonElement versionValue)
            ? versionValue : throw new InvalidDataException("Core producer receipt is missing firtoolVersion.");
        JsonElement firtoolShaValue = receiptToolchain.TryGetProperty("firtoolSha256", out JsonElement shaValue)
            ? shaValue : throw new InvalidDataException("Core producer receipt is missing firtoolSha256.");
        string? reportedVersion = firtoolVersionValue.ValueKind == JsonValueKind.Null ? null :
            firtoolVersionValue.ValueKind == JsonValueKind.String ? firtoolVersionValue.GetString() :
            throw new InvalidDataException("Core producer receipt firtoolVersion is malformed.");
        string? reportedSha = firtoolShaValue.ValueKind == JsonValueKind.Null ? null :
            firtoolShaValue.ValueKind == JsonValueKind.String ? firtoolShaValue.GetString() :
            throw new InvalidDataException("Core producer receipt firtoolSha256 is malformed.");
        if ((reportedVersion is null) != (reportedSha is null) ||
            (reportedVersion is not null && (reportedVersion != profile.FirtoolVersion ||
                reportedSha is null || !Regex.IsMatch(reportedSha, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
                !EqualDigest(reportedSha, profile.FirtoolSha256!))))
            throw new InvalidDataException("Core producer receipt firtool identity differs from the pinned host runtime.");

        string? rtlStatus = Text(rtl, "status");
        JsonElement rtlFirtoolShaValue = rtl.TryGetProperty("firtoolSha256", out JsonElement rtlShaValue)
            ? rtlShaValue : throw new InvalidDataException("Core producer receipt RTL is missing firtoolSha256.");
        string? rtlFirtoolSha = rtlFirtoolShaValue.ValueKind == JsonValueKind.Null ? null :
            rtlFirtoolShaValue.ValueKind == JsonValueKind.String ? rtlFirtoolShaValue.GetString() :
            throw new InvalidDataException("Core producer receipt RTL firtoolSha256 is malformed.");
        if ((rtlStatus == "CandidateOnly" && (reportedVersion != profile.FirtoolVersion ||
                reportedSha is null || !EqualDigest(reportedSha, profile.FirtoolSha256!) ||
                rtlFirtoolSha is null || !Regex.IsMatch(rtlFirtoolSha, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
                !EqualDigest(rtlFirtoolSha, profile.FirtoolSha256!))) ||
            (rtlFirtoolSha is not null && (reportedSha is null ||
                !Regex.IsMatch(rtlFirtoolSha, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
                !EqualDigest(rtlFirtoolSha, reportedSha))))
            throw new InvalidDataException("Core producer RTL receipt is not bound to the pinned FIRTool identity.");
        string? expectedCaptureSha256 = Text(requestRoot, "captureSha256");
        if (Text(receiptRoot, "captureSha256") != expectedCaptureSha256 ||
            (expectedProducerImageSha256 is not null &&
                !EqualDigest(Text(receiptRoot, "producerImageSha256") ?? "", expectedProducerImageSha256)) ||
            (expectedSourceSnapshotSha256 is not null &&
                !EqualDigest(Text(receiptRoot, "producerSourceSnapshotSha256") ?? "", expectedSourceSnapshotSha256)))
            throw new InvalidDataException("Core producer receipt does not bind the exact capture and locked producer image/source snapshot.");
    }

    private static async Task CopyPinnedFilesAsync(string sourceRoot, string destinationRoot,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> pins, CancellationToken token)
    {
        foreach ((string relative, (long bytes, string sha)) in pins.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            string source = Path.Combine(sourceRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            string target = Path.Combine(destinationRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await CopyOnePinnedFileAsync(source, target, sha, bytes, token).ConfigureAwait(false);
        }
    }

    private static async Task CopyHashPinnedFilesAsync(string sourceRoot, string destinationRoot,
        IReadOnlyDictionary<string, string> pins, long maximumFileBytes, CancellationToken token)
    {
        foreach ((string relative, string sha) in pins.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            string source = Path.Combine(sourceRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            string target = Path.Combine(destinationRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            bool allowEmpty = relative.StartsWith("usr/share/yosys/", StringComparison.Ordinal);
            await CopyOnePinnedFileAsync(source, target, sha, maximumFileBytes, token, allowEmpty).ConfigureAwait(false);
        }
    }

    private static async Task CopyOnePinnedFileAsync(string source, string target, string expectedSha,
        long maximumBytes, CancellationToken token, bool allowEmpty = false)
    {
        SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if ((!allowEmpty && input.Length < 1) || input.Length > maximumBytes)
            throw new InvalidDataException("Pinned runtime file is outside its byte bound.");
        await using FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] buffer = new byte[65536];
        long copied = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            copied = checked(copied + read);
            if (copied > maximumBytes) throw new InvalidDataException("Pinned runtime copy exceeded its byte bound.");
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        await output.FlushAsync(token).ConfigureAwait(false);
        if (copied != input.Length || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(expectedSha)))
            throw new InvalidDataException("STALE: pinned runtime changed while it was staged.");
    }

    private static FileStream OpenReadLease(string path)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        FileStream stream = PinnedRuntimeLease.OpenPinnedInput(path);
        if (stream.Length is < 1 or > MaximumRequestBytes) { stream.Dispose(); throw new InvalidDataException("Staged request exceeds its byte bound."); }
        return stream;
    }

    private static string ToWslPath(string path)
    {
        string full = SafeToolPaths.RequireCanonicalAbsolute(path);
        string? drive = Path.GetPathRoot(full);
        if (drive is null || drive.Length != 3 || drive[1] != ':' || new DriveInfo(drive).DriveType != DriveType.Fixed)
            throw new InvalidDataException("Pinned Core host requires a local fixed Windows drive for private staging.");
        SafeToolPaths.CheckComponentsNoLinks(full, directory: true);
        return "/mnt/" + char.ToLowerInvariant(drive[0]) + "/" + full[3..].Replace('\\', '/');
    }

    // This is a version admission boundary, not a full Core request validator or execution grant.
    // Keep the exact legacy support range aligned with Studio's capture-scope reader.
    // A single document per trust boundary. No parsed graph survives the approval wait.
    private static (byte[] Semantic, string? Profile, bool RequiresAttestation) InspectRequest(
        byte[] request, CSharpHlsProducerRuntimeProfile profile, CancellationToken token, string? expectedCaptureSha256 = null)
    {
        token.ThrowIfCancellationRequested();
        using JsonDocument document = JsonDocument.Parse(request, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        byte[] semantic = UnwrapTransition(request, document.RootElement);
        JsonElement root = ReferenceEquals(request, semantic) ? document.RootElement : document.RootElement.GetProperty("request");
        ValidateLegacyRequestVersion(root);
        if (expectedCaptureSha256 is not null &&
            (!root.TryGetProperty("captureSha256", out JsonElement capture) || capture.ValueKind != JsonValueKind.String ||
             !EqualDigest(capture.GetString()!, expectedCaptureSha256)))
            throw new InvalidDataException("Core returned a request for a different capture.");
        ValidateRequestToolchain(root, profile);
        return (semantic, root.GetProperty("profileId").GetString(), RequestUsesGeneratorAttestation(root, token));
    }

    internal static string DescribeTransition(byte[] request)
    {
        byte[] inner = UnwrapTransition(request);
        if (ReferenceEquals(inner, request)) throw new InvalidDataException("Missing explicit transition envelope.");
        return "Explicit clocked transition · inner request " + Convert.ToHexStringLower(SHA256.HashData(inner)) +
            "\n" + StudioCSharpHlsRequestCaptureScope.DescribeApproval(inner);
    }

    private static byte[] UnwrapTransition(byte[] request)
    {
        using JsonDocument document = JsonDocument.Parse(request, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        return UnwrapTransition(request, document.RootElement);
    }

    private static byte[] UnwrapTransition(byte[] request, JsonElement root)
    {
        if (ReadUniqueSchema(root, "Core request") != "circuitweave.csharp-hls-transition-request/v1") return request;
        if (root.EnumerateObject().Count() != 4 || root.GetProperty("transition").ValueKind != JsonValueKind.Object ||
            root.GetProperty("request").ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Invalid explicit transition envelope.");
        byte[] inner = Encoding.UTF8.GetBytes(root.GetProperty("request").GetRawText());
        if (!EqualDigest(Convert.ToHexString(SHA256.HashData(inner)),root.GetProperty("requestSha256").GetString() ?? "") ||
            root.GetProperty("request").GetProperty("profileId").GetString() != "hwp-scalar-v1")
            throw new InvalidDataException("Explicit transition differs from the pinned scalar request.");
        return inner;
    }

    internal static void ValidateLegacyRequestVersion(ReadOnlyMemory<byte> requestBytes)
    {
        if (requestBytes.Length is < 1 or > MaximumRequestBytes)
            throw new InvalidDataException("Core request is empty or exceeds its byte bound.");
        using JsonDocument document = JsonDocument.Parse(requestBytes,
            new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        ValidateLegacyRequestVersion(document.RootElement);
    }

    private static void ValidateLegacyRequestVersion(JsonElement root)
    {
        int version = ReadSupportedVersion(root, "circuitweave.csharp-hls-request/v", 2, 17);
        ValidateProjectReferenceBounds(root);
        ValidateIncomingProperties(root, version == 17);
    }

    private static int ReadSupportedVersion(JsonElement root, string prefix, int first, int last)
    {
        string schema = ReadUniqueSchema(root, prefix);
        if (!schema.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(schema.AsSpan(prefix.Length), out int version) || version < first || version > last ||
            schema != prefix + version.ToString(System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidDataException("Unsupported schema version: " + schema);
        return version;
    }

    private static int ReadCaptureVersion(JsonElement root)
    {
        int version = ReadSupportedVersion(root, "circuitweave.csharp-hls-sdk-project-capture/v", 1, 11);
        ValidateProjectReferenceBounds(root);
        ValidateIncomingProperties(root, version == 11, requireNonEmptyEdge: version == 11);
        return version;
    }

    // Core counts the entire referenced closure, not each sibling array separately.
    private static void ValidateProjectReferenceBounds(JsonElement envelope)
    {
        if (!envelope.TryGetProperty("snapshot", out JsonElement snapshot) || snapshot.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected a compiler input snapshot.");
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        Visit(snapshot, 0);

        void Visit(JsonElement owner, int depth)
        {
            if (!owner.TryGetProperty("projectReferences", out JsonElement children) || children.ValueKind == JsonValueKind.Null)
            {
                if (depth != 0) throw new InvalidDataException("Missing nested ProjectReference inventory.");
                return;
            }
            if (children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > 64 - ids.Count ||
                depth >= 6 && children.GetArrayLength() != 0)
                throw new InvalidDataException("ProjectReference graph exceeds the Core depth or node budget.");
            foreach (JsonElement child in children.EnumerateArray())
            {
                if (child.ValueKind != JsonValueKind.Object || !child.TryGetProperty("projectId", out JsonElement id) ||
                    id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()) ||
                    !ids.Add(id.GetString()!) || ids.Count > 64)
                    throw new InvalidDataException("Missing or repeated ProjectReference identity or oversized graph.");
                Visit(child, depth + 1);
            }
        }
    }

    private static void ValidateIncomingProperties(JsonElement envelope, bool required, bool requireNonEmptyEdge = false)
    {
        const string field = "globalPropertiesToAdd";
        bool hasAddition = false;
        int occurrences = CountProfileFields(envelope, field);
        if (!required && occurrences == 0) return;
        if (!required || !envelope.TryGetProperty("snapshot", out JsonElement root) ||
            root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("projectReferences", out JsonElement children) ||
            children.ValueKind != JsonValueKind.Array || children.GetArrayLength() is < 1 or > 64 ||
            CountValidatedEdges(children) != occurrences || (requireNonEmptyEdge && !hasAddition))
            throw new InvalidDataException("Incoming global properties must match the version and ProjectReference graph.");

        int CountValidatedEdges(JsonElement children)
        {
            int count = 0;
            foreach (JsonElement child in children.EnumerateArray())
            {
                if (child.ValueKind != JsonValueKind.Object || !child.TryGetProperty(field, out JsonElement additions) ||
                    additions.ValueKind != JsonValueKind.Array || additions.GetArrayLength() > 8)
                    throw new InvalidDataException("Missing or oversized incoming global-property array.");
                string? previous = null;
                foreach (JsonElement pair in additions.EnumerateArray())
                {
                    if (pair.ValueKind != JsonValueKind.Object || pair.EnumerateObject().Count() != 2 ||
                        !pair.TryGetProperty("name", out JsonElement n) || n.ValueKind != JsonValueKind.String ||
                        !pair.TryGetProperty("value", out JsonElement v) || v.ValueKind != JsonValueKind.String ||
                        string.CompareOrdinal(previous, n.GetString()) >= 0 || !ValidProperty(n.GetString()!, v.GetString()!))
                        throw new InvalidDataException("Invalid incoming global-property name, value or order.");
                    hasAddition = true;
                    previous = n.GetString();
                }
                count++;
                if (!child.TryGetProperty("projectReferences", out JsonElement nested) ||
                    nested.ValueKind != JsonValueKind.Array || nested.GetArrayLength() > 64)
                    throw new InvalidDataException("Invalid nested ProjectReference graph.");
                count += CountValidatedEdges(nested);
            }
            return count;
        }

        static bool ValidProperty(string name, string value) => name switch
        {
            "LangVersion" => value is "13.0" or "15.0",
            "Nullable" or "ImplicitUsings" => value is "disable" or "enable",
            "OutputType" => value is "Library" or "Exe",
            "DefineConstants" => value.Length <= 512 && ValidSymbols(value.Split(';')),
            _ => false
        };

        static bool ValidSymbols(string[] symbols) => symbols.Length <= 32 &&
            symbols.All(s => s.Length is >= 1 and <= 128 && (char.IsAsciiLetter(s[0]) || s[0] == '_') &&
                s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) &&
            symbols.Distinct(StringComparer.OrdinalIgnoreCase).Count() == symbols.Length &&
            symbols.SequenceEqual(symbols.Order(StringComparer.Ordinal));
    }
    private static string ReadUniqueSchema(JsonElement root, string context)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException(context + " schema envelope must be an object.");
        JsonElement schema = default;
        int count = 0;
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (!property.NameEquals("schemaVersion")) continue;
            schema = property.Value;
            if (++count > 1)
                throw new InvalidDataException(context + " contains duplicate schemaVersion fields.");
        }
        if (count != 1 || schema.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(schema.GetString()))
            throw new InvalidDataException(context + " is missing its exact schemaVersion.");
        return schema.GetString()!;
    }

    private static bool RequestUsesGeneratorAttestation(JsonElement root, CancellationToken token)
    {
        int version = ReadSupportedVersion(root, "circuitweave.csharp-hls-request/v", 2, 17);
        if (version < 9) return false;
        if (version == 9) return true;
        if (!root.TryGetProperty("snapshot", out JsonElement snapshot) || snapshot.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Generator trust preflight requires the project snapshot.");
        // Mirror Core HasExactReceiptCoverage for capture-bound v10–v17.
        // Count every project, including siblings after the first signed node.
        // Signature, freshness and the binding to source bytes remain Core checks.
        HashSet<string> receipts = new(StringComparer.OrdinalIgnoreCase);
        int remaining = 64;
        Visit(snapshot, 0);
        return receipts.Count != 0;

        void Visit(JsonElement node, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (node.ValueKind != JsonValueKind.Object || depth > 6)
                throw new InvalidDataException("Invalid generator project node or depth.");
            bool analyzers = false;
            if (Present(node, "generatorInputs", out var inputs))
            {
                if (inputs.ValueKind != JsonValueKind.Object ||
                    !inputs.TryGetProperty("analyzers", out var list) || list.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("Invalid captured analyzer inventory.");
                analyzers = list.GetArrayLength() > 0;
            }
            int outputs = 0;
            if (Present(node, "generatedSources", out var sources))
            {
                if (sources.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("Invalid generated source inventory.");
                outputs = sources.GetArrayLength();
            }
            bool observed = Present(node, "generatorObservation", out var observation);
            bool signed = Present(node, "generatorAttestation", out var attestation);
            if (signed != analyzers || !analyzers && (outputs != 0 || observed))
                throw new InvalidDataException("Generator evidence does not cover the captured analyzer nodes.");
            if (signed && (!MatchesCount(attestation, outputs) ||
                !attestation.TryGetProperty("isolationReceiptSha256", out var digest) ||
                digest.ValueKind != JsonValueKind.String || digest.GetString() is not { Length: 64 } receipt ||
                !receipt.All(char.IsAsciiHexDigit) || !receipts.Add(receipt) ||
                (outputs == 0 ? !MatchesCount(observation, 0) : observed)))
                throw new InvalidDataException("Missing, inconsistent or duplicate generator execution receipt.");

            if (!Present(node, "projectReferences", out var children))
            {
                if (depth != 0) throw new InvalidDataException("Missing captured project child list.");
                return;
            }
            if (children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > remaining)
                throw new InvalidDataException("Invalid or oversized generator project graph.");
            remaining -= children.GetArrayLength();
            foreach (var child in children.EnumerateArray()) Visit(child, depth + 1);
        }

        static bool Present(JsonElement node, string name, out JsonElement value) =>
            node.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;

        static bool MatchesCount(JsonElement row, int expected) =>
            row.ValueKind == JsonValueKind.Object && row.TryGetProperty("generatedSourceCount", out var count) &&
            count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out int actual) && actual == expected;
    }

    private static void ValidateGeneratorAttestationTrust(CSharpHlsProducerRuntimeProfile profile, bool required)
    {
        bool supplied = profile.GeneratorAttestationPublicKeyPath is not null ||
            profile.GeneratorAttestationPublicKeySha256 is not null || profile.GeneratorAttestationKeyId is not null;
        if (required && !supplied)
            throw new InvalidDataException("Generator execution evidence requires a separately configured pinned generator attestation public key.");
        if (supplied && (profile.GeneratorAttestationPublicKeyPath is null ||
            profile.GeneratorAttestationPublicKeySha256 is not { Length: 64 } sha || !sha.All(Uri.IsHexDigit) ||
            profile.GeneratorAttestationKeyId is not { Length: > 0 and <= 128 } keyId ||
            keyId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-' or ':'))))
            throw new InvalidDataException("Generator attestation trust key path, SHA-256 and key ID must be configured together.");
    }

    private static void ValidateRequestToolchain(JsonElement root, CSharpHlsProducerRuntimeProfile profile)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("toolchain", out JsonElement toolchain) ||
            toolchain.ValueKind != JsonValueKind.Object ||
            !toolchain.TryGetProperty("circtExecutablePath", out JsonElement executablePath) ||
            executablePath.ValueKind != JsonValueKind.String ||
            !toolchain.TryGetProperty("circtExecutableSha256", out JsonElement executableSha) ||
            executableSha.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("Core request is missing its pinned firtool path or SHA-256.");

        string requestedPath = executablePath.GetString()!;
        if (!string.Equals(requestedPath, profile.FirtoolWslPath, StringComparison.Ordinal))
            throw new InvalidDataException("Core request firtool path '" + requestedPath +
                "' differs from the machine-local pinned WSL path '" + profile.FirtoolWslPath + "'.");
        if (!string.Equals(executableSha.GetString(), profile.FirtoolSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Core request firtool SHA-256 differs from the machine-local pinned WSL tool profile.");
    }

    internal static void ValidateWslPath(string? path)
    {
        if (path is null || path.Length is < 2 or > 4096 || path[0] != '/' ||
            !Regex.IsMatch(path, @"\A/(?:[A-Za-z0-9._+-]+/)*[A-Za-z0-9._+-]+\z", RegexOptions.CultureInvariant) ||
            path.Split('/').Any(segment => segment is "." or ".."))
            throw new InvalidDataException("Core firtool WSL path must be a canonical absolute path without traversal or shell characters.");
    }

    private static bool SafeRelative(string relative) => relative.Length is > 0 and <= 4096 &&
        Regex.IsMatch(relative, @"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z", RegexOptions.CultureInvariant) &&
        relative.Split('/').All(part => part is not ("." or ".."));

    private static string HashText(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static bool HasRamPrefixSchema(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("schema", out JsonElement schema) &&
                schema.ValueKind == JsonValueKind.String &&
                (schema.ValueEquals(StudioRamSearchPrefixV1.ResultSchema) ||
                 schema.ValueEquals(StudioRamSearchPrefixV1.ResultSchemaV2));
        }
        catch (JsonException) { return false; }
    }

    private static void ValidateFoldedStopCapability(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 4096) throw new InvalidDataException("Invalid folded stop capability size.");
        using JsonDocument capability = JsonDocument.Parse(bytes,
            new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
        JsonElement expected = JsonSerializer.SerializeToElement(new
        {
            schema = "circuitweave.ram-folded-search-stop-file-capabilities/v1",
            resultFormat = StudioRamFoldedSearchV1.FormatV2, option = "--ram-cooperative-stop-file",
            fileName = "ram-stop-request", status = "Cancelled", exitCode = 130, publication = "NotRun"
        });
        if (!JsonElement.DeepEquals(capability.RootElement, expected))
            throw new InvalidDataException("Incompatible folded stop capability.");
    }

    private static int GetInterruptedRamPrefixBudgetMs(TimeSpan approvedBudget)
    {
        long total = (long)Math.Floor(approvedBudget.TotalMilliseconds);
        long reserve = Math.Min(5000, Math.Max(1000, total / 10));
        long core = total - reserve;
        return core is > 0 and <= 300000 ? checked((int)core) : 0;
    }
    private static bool EqualDigest(string left, string right) => left.Length == 64 && right.Length == 64 &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left), Convert.FromHexString(right));

    private static IEnumerable<string> ParentDirectories(string path)
    {
        int slash = path.LastIndexOf('/');
        while (slash > 0)
        {
            yield return path[..slash];
            slash = path.LastIndexOf('/', slash - 1);
        }
    }

    private static IReadOnlyList<(string Path, string Sha256)> ExpandFirtoolBindDataSources(
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> files)
    {
        List<(string Path, string Sha256)> sources = new();
        HashSet<string> sharedObjectNames = new(StringComparer.Ordinal);
        foreach ((string relative, (long _, string sha)) in files)
        {
            string path = "/" + relative;
            sources.Add((path, sha));
            string fileName = relative[(relative.LastIndexOf('/') + 1)..];
            if (!Regex.IsMatch(fileName, @"\A.+\.so(?:\.[0-9]+)*\z", RegexOptions.CultureInvariant)) continue;
            if (!sharedObjectNames.Add(fileName))
                throw new InvalidDataException("Pinned firtool runtime contains colliding shared-library basenames.");
            sources.Add((path, sha));
        }
        if (sources.Count > WslCgroupProcessRunner.MaximumReadOnlyBindDataSources)
            throw new InvalidDataException("Pinned firtool bind-data closure exceeds the bounded descriptor limit.");
        return Array.AsReadOnly(sources.ToArray());
    }

    // Internal sequencing seam for the already-approved run only. It does not issue approval,
    // authorize preparation probes, or establish that a real process is isolated.
    internal readonly record struct ApprovedRuntimePins(string Producer, string Image, string Source,
        string System, string Firtool);

    internal static async Task VerifyApprovedRuntimeBeforeProbeAsync(ApprovedRuntimePins approved,
        ApprovedRuntimePins observed, Func<CancellationToken, Task> probe, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        static bool Matches(string? left, string? right) =>
            left is { Length: 64 } && right is { Length: 64 } &&
            left.All(Uri.IsHexDigit) && right.All(Uri.IsHexDigit) && EqualDigest(left, right);

        if (!Matches(approved.Producer, observed.Producer) ||
            !Matches(approved.Image, observed.Image) ||
            !Matches(approved.Source, observed.Source) ||
            !Matches(approved.System, observed.System) ||
            !Matches(approved.Firtool, observed.Firtool))
            throw new InvalidDataException("STALE: Core producer, WSL system, or firtool runtime changed after approval.");

        cancellationToken.ThrowIfCancellationRequested();
        await probe(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static async Task VerifyWslFirtoolRuntimeAsync(IToolProcessRunner runner,
        CSharpHlsProducerRuntimeProfile profile, CSharpHlsFirtoolRuntimeSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("Windows system root is unavailable.");
        string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
        SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
        string[] paths = snapshot.Files.Keys.Select(relative => "/" + relative).ToArray();
        ToolLaunchSpec launch = new(wslExe, snapshot.RuntimeDirectory,
            ["-d", profile.Distribution, "--user", "root", "--exec", "/usr/bin/sha256sum", "--", .. paths],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["SystemRoot"] = systemRoot,
                ["WINDIR"] = systemRoot,
                ["PATH"] = Path.Combine(systemRoot, "System32")
            }, 64 * 1024, "", 0);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeout.Token);
        ToolProcessResult result;
        try { result = await runner.RunAsync(launch, linked.Token).ConfigureAwait(false); }
        catch (OperationCanceledException ex) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        { throw new TimeoutException("WSL firtool runtime verification exceeded its 30 second budget.", ex); }
        if (result.ExitCode != 0 || result.OutputTruncated)
            throw new InvalidDataException("WSL firtool runtime files could not be verified against their lock.");
        Dictionary<string, string> actual = new(StringComparer.Ordinal);
        foreach (string line in result.StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length < 67 || !Regex.IsMatch(line[..64], @"\A[0-9A-Fa-f]{64}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("WSL firtool runtime verifier returned malformed output.");
            string path = line[66..].TrimEnd('\r');
            if (!actual.TryAdd(path, line[..64].ToUpperInvariant()))
                throw new InvalidDataException("WSL firtool runtime verifier returned duplicate paths.");
        }
        if (actual.Count != snapshot.Files.Count || snapshot.Files.Any(pair =>
                !actual.TryGetValue("/" + pair.Key, out string? sha) || !EqualDigest(sha, pair.Value.Sha256)))
            throw new InvalidDataException("STALE: a WSL firtool runtime file differs from its reviewed SHA-256 lock.");
    }

    internal static void RemoveStage(string root)
    {
        try
        {
            PrivateWindowsToolStage.RemoveOwned(root);
        }
        catch (Exception ex)
        { throw new ToolCleanupUnconfirmedException("Core C# HLS staging cleanup unconfirmed.", ex); }
    }

    private sealed record OutputFile(string RelativePath, long Bytes, string Sha256, byte[]? Manifest = null);

    private static JsonDocument ParseInspectedManifest(IReadOnlyList<OutputFile> files)
    {
        OutputFile manifest = files.Single(file => file.RelativePath == "studio.project.json");
        if (manifest.Manifest is not { } bytes || bytes.LongLength != manifest.Bytes)
            throw new InvalidDataException("Publication has no complete inspected manifest.");
        return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
    }
}

/// <summary>Validates every member of the Core self-contained Linux runtime lock before staging.</summary>
public sealed class CSharpHlsProducerRuntimeSnapshot
{
    public const int MaximumLockBytes = 2 * 1024 * 1024;
    public const int MaximumFileCount = 1024;
    public const long MaximumFileBytes = 128L * 1024 * 1024;
    public const long MaximumTotalBytes = 512L * 1024 * 1024;

    public string IdentitySha256 { get; }
    public string ImageIdentitySha256 { get; }
    public string SourceSnapshotSha256 { get; }
    public IReadOnlyDictionary<string, (long Bytes, string Sha256)> Files { get; }
    public long TotalBytes { get; }
    private CSharpHlsProducerRuntimeSnapshot(string identity, string imageIdentitySha256, string sourceSnapshotSha256,
        IReadOnlyDictionary<string, (long, string)> files, long total)
    { IdentitySha256 = identity; ImageIdentitySha256 = imageIdentitySha256;
        SourceSnapshotSha256 = sourceSnapshotSha256; Files = files; TotalBytes = total; }

    public static async Task<CSharpHlsProducerRuntimeSnapshot> CaptureAsync(
        CSharpHlsProducerRuntimeProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Distribution is not ("Ubuntu" or "Ubuntu-24.04" or "Ubuntu-26.04") ||
            !Regex.IsMatch(profile.SourceHead ?? "", @"\A[0-9a-fA-F]{40}\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.SourceSnapshotSha256 ?? "", @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.LockFileSha256 ?? "", @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
            profile.FirtoolVersion != "1.160.0" ||
            !Regex.IsMatch(profile.FirtoolSha256 ?? "", @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Core C# HLS runtime profile is not a supported pinned Linux x64 bundle.");
        string runtimeRoot = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeDirectory);
        string lockPath = SafeToolPaths.RequireCanonicalAbsolute(profile.LockFilePath);
        SafeToolPaths.CheckComponentsNoLinks(runtimeRoot, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(lockPath, directory: false);
        if (profile.BindDataLauncherPath is not { Length: > 0 } configuredLauncher ||
            profile.BindDataLauncherSha256 is not { Length: 64 } launcherSha ||
            !Regex.IsMatch(launcherSha, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Pinned bubblewrap bind-data launcher is required for the exact FIRTool closure.");
        string launcherPath = SafeToolPaths.RequireCanonicalAbsolute(configuredLauncher);
        SafeToolPaths.CheckComponentsNoLinks(launcherPath, directory: false);
        await using FileStream launcherStream = new(launcherPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (launcherStream.Length is < 1 or > 1024 * 1024 || !EqualDigest(
                Convert.ToHexString(await SHA256.HashDataAsync(launcherStream, cancellationToken).ConfigureAwait(false)),
                launcherSha))
            throw new InvalidDataException("STALE: bubblewrap bind-data launcher differs from its SHA-256 pin.");
        CSharpHlsProducerHost.ValidateWslPath(profile.FirtoolWslPath);
        byte[] lockBytes = await CSharpHlsProducerHost.ReadBoundedFileAsync(lockPath, MaximumLockBytes, cancellationToken).ConfigureAwait(false);
        if (lockBytes.Length is < 1 or > MaximumLockBytes || !EqualDigest(
                Convert.ToHexString(SHA256.HashData(lockBytes)), profile.LockFileSha256!))
            throw new InvalidDataException("Core producer runtime lock changed or exceeds its 2 MiB bound.");
        using JsonDocument document = JsonDocument.Parse(lockBytes, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
        string? lockSchema = GetText(root, "schema");
        bool lockV4 = lockSchema == CSharpHlsProducerHost.RuntimeLockSchemaV4;
        string[] expectedLockFields = lockSchema switch
        {
            CSharpHlsProducerHost.RuntimeLockSchema => ["schema", "producer", "rid", "selfContained", "sourceHead",
                "sourceSnapshotSha256", "fileCount", "totalBytes", "files"],
            CSharpHlsProducerHost.RuntimeLockSchemaV2 or CSharpHlsProducerHost.RuntimeLockSchemaV3 =>
                ["schema", "producer", "rid", "selfContained", "sourceHead", "sourceSnapshotSha256",
                 "buildToolchain", "fileCount", "totalBytes", "files"],
            CSharpHlsProducerHost.RuntimeLockSchemaV4 =>
                ["schema", "producer", "rid", "selfContained", "sourceHead", "sourceSnapshotSha256",
                 "producerImageSha256", "buildToolchain", "fileCount", "totalBytes", "files"],
            _ => []
        };
        if (root.ValueKind != JsonValueKind.Object || expectedLockFields.Length == 0 ||
            !root.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(expectedLockFields.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
            GetText(root, "producer") != "CircuitWeave.Cli csharp-hls" || GetText(root, "rid") != "linux-x64" ||
            !root.TryGetProperty("selfContained", out JsonElement selfContained) || selfContained.ValueKind != JsonValueKind.True ||
            GetText(root, "sourceHead") != profile.SourceHead ||
            GetText(root, "sourceSnapshotSha256") is not { } sourceSnapshotSha256 ||
            !Regex.IsMatch(sourceSnapshotSha256, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
            !EqualDigest(sourceSnapshotSha256, profile.SourceSnapshotSha256!) ||
            !root.TryGetProperty("fileCount", out JsonElement countElement) || !countElement.TryGetInt32(out int declaredCount) ||
            !root.TryGetProperty("totalBytes", out JsonElement bytesElement) || !bytesElement.TryGetInt64(out long declaredTotal) ||
            !root.TryGetProperty("files", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array ||
            entries.GetArrayLength() is < 1 or > MaximumFileCount || entries.GetArrayLength() != declaredCount)
            throw new InvalidDataException("Core producer runtime lock schema, RID, source revision, or file count is invalid.");
        if (lockSchema == CSharpHlsProducerHost.RuntimeLockSchemaV2)
            ValidateV2BuildToolchain(root.GetProperty("buildToolchain"));
        SortedDictionary<string, (long Bytes, string Sha256)> files = new(StringComparer.Ordinal);
        HashSet<string> folded = new(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (JsonElement entry in entries.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.ValueKind != JsonValueKind.Object ||
                lockSchema == CSharpHlsProducerHost.RuntimeLockSchemaV2 &&
                    !entry.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)
                        .SequenceEqual(new[] { "bytes", "path", "sha256" }, StringComparer.Ordinal) ||
                GetText(entry, "path") is not { } relative ||
                !SafeRuntimeRelative(relative) || !folded.Add(relative) ||
                !entry.TryGetProperty("bytes", out JsonElement lengthElement) || lengthElement.ValueKind != JsonValueKind.Number ||
                !lengthElement.TryGetInt64(out long length) ||
                length is < 1 or > MaximumFileBytes || GetText(entry, "sha256") is not { } sha ||
                !Regex.IsMatch(sha, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
                lockSchema == CSharpHlsProducerHost.RuntimeLockSchemaV2 && !sha.All(char.IsAsciiHexDigitLower) ||
                !files.TryAdd(relative, (length, sha.ToUpperInvariant())))
                throw new InvalidDataException("Core producer runtime lock contains an invalid file pin.");
            total = checked(total + length);
            if (total > MaximumTotalBytes) throw new InvalidDataException("Core producer runtime exceeds its total byte limit.");
            string path = Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length != length)
                throw new InvalidDataException("STALE: Core producer runtime file differs from its lock: " + relative);
            string actualSha = Convert.ToHexString(await SHA256.HashDataAsync(stream,
                cancellationToken).ConfigureAwait(false));
            if (stream.Length != length || !EqualDigest(actualSha, sha))
                throw new InvalidDataException("STALE: Core producer runtime file differs from its lock: " + relative);
        }
        if (total != declaredTotal || !files.ContainsKey(CSharpHlsProducerHost.Entrypoint))
            throw new InvalidDataException("Core producer total bytes or entrypoint does not match the runtime profile.");
        string fileInventory = string.Join('\n', files.Select(pair => pair.Key + "\t" +
            pair.Value.Bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + pair.Value.Sha256.ToLowerInvariant()));
        string imageIdentity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "circuitweave-csharp-hls-producer-image/v1\n" + sourceSnapshotSha256.ToUpperInvariant() + "\n" + fileInventory + "\n")));
        if (lockV4 && !EqualDigest(GetText(root, "producerImageSha256") ?? "", imageIdentity))
            throw new InvalidDataException("Core producer runtime lock producerImageSha256 differs from its source snapshot and file inventory.");
        string identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n',
            files.Select(pair => pair.Key + "\t" + pair.Value.Bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + pair.Value.Sha256)) +
            "\nsource-snapshot\t" + sourceSnapshotSha256.ToUpperInvariant() +
            "\nfirtool\t" + profile.FirtoolWslPath + "\t" + profile.FirtoolVersion + "\t" + profile.FirtoolSha256!.ToUpperInvariant() +
            "\nbind-data-launcher\t" + launcherPath + "\t" + launcherSha.ToUpperInvariant() + "\n")));
        return new(identity, imageIdentity, sourceSnapshotSha256.ToLowerInvariant(),
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, (long Bytes, string Sha256)>(files), total);
    }

    private static void ValidateV2BuildToolchain(JsonElement toolchain)
    {
        string[] fields = ["schema", "sdkVersion", "sdkTreeSha256", "sdkFileCount", "sdkTotalBytes",
            "sdkArchiveSha512Expected", "acquisitionManifestSha256Expected", "globalJsonSha256", "publishProfile"];
        static bool IsLowerHex(string? value, int length) =>
            value is not null && value.Length == length && value.All(char.IsAsciiHexDigitLower);
        if (toolchain.ValueKind != JsonValueKind.Object ||
            !toolchain.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(fields.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
            GetText(toolchain, "schema") != "circuitweave.csharp-hls-build-toolchain/v1" ||
            GetText(toolchain, "sdkVersion") is not ("11.0.100" or "11.0.101") ||
            !IsLowerHex(GetText(toolchain, "sdkTreeSha256"), 64) ||
            !IsLowerHex(GetText(toolchain, "sdkArchiveSha512Expected"), 128) ||
            !IsLowerHex(GetText(toolchain, "acquisitionManifestSha256Expected"), 64) ||
            !IsLowerHex(GetText(toolchain, "globalJsonSha256"), 64) ||
            GetText(toolchain, "publishProfile") != "release-linux-x64-self-contained-v1" ||
            toolchain.GetProperty("sdkFileCount").ValueKind != JsonValueKind.Number ||
            toolchain.GetProperty("sdkTotalBytes").ValueKind != JsonValueKind.Number ||
            !toolchain.GetProperty("sdkFileCount").TryGetInt32(out int count) || count is < 1 or > 30000 ||
            !toolchain.GetProperty("sdkTotalBytes").TryGetInt64(out long bytes) || bytes is < 1 or > 4294967296L)
            throw new InvalidDataException("Core producer v2 build toolchain metadata is invalid.");
    }

    private static string? GetText(JsonElement element, string name) => element.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static bool SafeRuntimeRelative(string value) => value.Length is > 0 and <= 4096 &&
        Regex.IsMatch(value, @"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z", RegexOptions.CultureInvariant) &&
        value.Split('/').All(part => part is not ("." or ".."));
    private static bool EqualDigest(string left, string right) => left.Length == 64 && right.Length == 64 &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left), Convert.FromHexString(right));
}

/// <summary>Validates the exact Linux dynamic-loader closure for firtool and the self-contained apphost.</summary>
public sealed class CSharpHlsFirtoolRuntimeSnapshot
{
    public const string LockSchema = "circuitweave.studio.csharp-hls-linux-runtime-lock/v1";
    public const int MaximumLockBytes = 1024 * 1024;
    public const int MaximumFileCount = 256;
    public const long MaximumFileBytes = 128L * 1024 * 1024;
    public const long MaximumTotalBytes = 256L * 1024 * 1024;
    private const string FirtoolEntryPath = "usr/local/bin/cw-firtool-1.160.0";

    public string RuntimeDirectory { get; }
    public string IdentitySha256 { get; }
    public IReadOnlyDictionary<string, (long Bytes, string Sha256)> Files { get; }
    public long TotalBytes { get; }

    private CSharpHlsFirtoolRuntimeSnapshot(string runtimeDirectory, string identity,
        IReadOnlyDictionary<string, (long Bytes, string Sha256)> files, long totalBytes)
    {
        RuntimeDirectory = runtimeDirectory;
        IdentitySha256 = identity;
        Files = files;
        TotalBytes = totalBytes;
    }

    public static async Task<CSharpHlsFirtoolRuntimeSnapshot> CaptureAsync(
        CSharpHlsProducerRuntimeProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.FirtoolRuntimeDirectory is not { Length: > 0 } configuredRoot ||
            profile.FirtoolRuntimeLockPath is not { Length: > 0 } configuredLock ||
            profile.FirtoolRuntimeLockSha256 is not { Length: 64 } expectedLockSha ||
            !expectedLockSha.All(Uri.IsHexDigit))
            throw new InvalidDataException("Pinned firtool runtime lock and mirror directory are required.");
        string runtimeRoot = SafeToolPaths.RequireCanonicalAbsolute(configuredRoot);
        string lockPath = SafeToolPaths.RequireCanonicalAbsolute(configuredLock);
        SafeToolPaths.CheckComponentsNoLinks(runtimeRoot, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(lockPath, directory: false);
        byte[] lockBytes = await CSharpHlsProducerHost.ReadBoundedFileAsync(lockPath, MaximumLockBytes, cancellationToken).ConfigureAwait(false);
        string lockSha = Convert.ToHexString(SHA256.HashData(lockBytes));
        if (lockBytes.Length is < 1 or > MaximumLockBytes || !EqualDigest(lockSha, expectedLockSha))
            throw new InvalidDataException("Pinned firtool runtime lock changed or exceeds its 1 MiB bound.");

        using JsonDocument document = JsonDocument.Parse(lockBytes, new JsonDocumentOptions { MaxDepth = 12 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            GetText(root, "schema") != LockSchema || GetText(root, "rid") != "linux-x64" ||
            GetText(root, "firtoolVersion") != profile.FirtoolVersion ||
            !root.TryGetProperty("fileCount", out JsonElement countElement) || !countElement.TryGetInt32(out int declaredCount) ||
            !root.TryGetProperty("totalBytes", out JsonElement totalElement) || !totalElement.TryGetInt64(out long declaredTotal) ||
            !root.TryGetProperty("files", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array ||
            entries.GetArrayLength() is < 1 or > MaximumFileCount || entries.GetArrayLength() != declaredCount)
            throw new InvalidDataException("Pinned firtool runtime lock schema, version, or file count is invalid.");
        RequireExactProperties(root, ["schema", "rid", "firtoolVersion", "fileCount", "totalBytes", "files"]);

        SortedDictionary<string, (long Bytes, string Sha256)> files = new(StringComparer.Ordinal);
        HashSet<string> folded = new(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (JsonElement entry in entries.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Pinned firtool runtime file row is not an object.");
            RequireExactProperties(entry, ["path", "bytes", "sha256"]);
            string? relative = GetText(entry, "path");
            string? sha = GetText(entry, "sha256");
            if (relative is null || !SafeRuntimeRelative(relative) ||
                !(relative.StartsWith("usr/lib/x86_64-linux-gnu/", StringComparison.Ordinal) ||
                  relative.StartsWith("usr/local/", StringComparison.Ordinal)))
                throw new InvalidDataException("Pinned firtool runtime lock contains an invalid relative path: " + relative);
            if (!folded.Add(relative) || !entry.TryGetProperty("bytes", out JsonElement lengthElement) ||
                !lengthElement.TryGetInt64(out long length) || length is < 1 or > MaximumFileBytes || sha is null ||
                !Regex.IsMatch(sha, @"\A[A-Fa-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
                !files.TryAdd(relative, (length, sha.ToUpperInvariant())))
                throw new InvalidDataException("Pinned firtool runtime lock contains an invalid pin: " + relative);
            total = checked(total + length);
            if (total > MaximumTotalBytes)
                throw new InvalidDataException("Pinned firtool dependency closure exceeds its 256 MiB bound.");
            string path = Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length != length)
                throw new InvalidDataException("STALE: firtool runtime file differs from its lock: " + relative);
            string actualSha = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
            if (stream.Length != length || !EqualDigest(actualSha, sha))
                throw new InvalidDataException("STALE: firtool runtime file differs from its lock: " + relative);
        }
        string configuredExecutable = profile.FirtoolWslPath.TrimStart('/');
        if (total != declaredTotal || !files.TryGetValue(FirtoolEntryPath, out (long Bytes, string Sha256) executablePin) ||
            !EqualDigest(executablePin.Sha256, profile.FirtoolSha256) ||
            !files.TryGetValue(configuredExecutable, out (long Bytes, string Sha256) configuredExecutablePin) ||
            !EqualDigest(configuredExecutablePin.Sha256, profile.FirtoolSha256))
            throw new InvalidDataException("Firtool runtime lock does not pin both the standard and configured executable paths to the expected profile SHA.");

        string identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            lockSha.ToUpperInvariant() + "\n" + profile.FirtoolVersion + "\n" + profile.FirtoolWslPath + "\n" +
            string.Join('\n', files.Select(pair => pair.Key + "\t" +
                pair.Value.Bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + pair.Value.Sha256)) + "\n")));
        return new(runtimeRoot, identity,
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, (long Bytes, string Sha256)>(files), total);
    }

    private static string? GetText(JsonElement element, string name) => element.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static void RequireExactProperties(JsonElement value, IReadOnlyCollection<string> names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal);
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!expected.Contains(property.Name) || !seen.Add(property.Name))
                throw new InvalidDataException("Pinned firtool runtime lock has a duplicate or unsupported field.");
        if (!seen.SetEquals(expected))
            throw new InvalidDataException("Pinned firtool runtime lock is missing a required field.");
    }

    private static bool SafeRuntimeRelative(string value) => value.Length is > 0 and <= 4096 &&
        Regex.IsMatch(value, @"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z", RegexOptions.CultureInvariant) &&
        value.Split('/').All(part => part is not ("." or ".."));

    private static bool EqualDigest(string left, string right) => left.Length == 64 && right.Length == 64 &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left), Convert.FromHexString(right));
}
