using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public enum StudioCSharpHlsTransitionProfile { ExplicitClocked, DirectPacked, Scheduled, Ram, TransactionFsm }
public enum StudioCSharpHlsTransitionPublicationStatus { Blocked, CandidateOnly }
public enum StudioCSharpHlsTransitionEvidenceStatus { StdoutOnly, ProvenancePinsMatched }
public enum StudioCSharpHlsTransitionRtlReport { NotRun, ManagedCandidateReported }

// Typed diagnostic contract for a bounded, variable-latency Transaction FSM.
// It is descriptive evidence only and never grants publication admission.
public sealed record StudioCSharpHlsTransactionCompletionV1(
    string Schema, string Kind, int MinimumCompletionEnabledEdges,
    int MaximumCompletionEnabledEdges, string ClockDomain, string StartPolicy,
    string CompletionSignal, string EnableSignal, string StallSemantics);

// Independent run-context pins, never derived from the untrusted stdout/provenance.
// CoreSnapshotSha256 is the Core semantic digest, not the HB snapshot digest.
public sealed record StudioCSharpHlsTransitionExpectedV1(
    StudioCSharpHlsTransitionProfile Profile, string RequestSha256, string CoreSnapshotSha256,
    string CompanionSha256, string ProducerImageSha256, string ProducerSourceSnapshotSha256,
    string? CaptureSha256, string? CaptureReceiptBytesSha256, string? PackedStateSelectionBytesSha256,
    bool ManagedRtlRequested)
{
    public StudioRamPhysicalPins? Physical { get; init; }
    public string? ScheduleSha256 { get; init; }
    public string? MemoryBirCheckpointSha256 { get; init; }
    public ReadOnlyMemory<byte> RetainedSchedule { get; init; }
    public ReadOnlyMemory<byte> PackedCompanion { get; init; }
}

// This is a diagnostic observation, not a Studio producer receipt or a loaded
// publication. No path is opened, no artifact is admitted, no verification or
// execution mode is inferred. Even matched provenance cannot lift this gate.
public sealed record StudioCSharpHlsTransitionResultV1(
    StudioCSharpHlsTransitionProfile Profile, StudioCSharpHlsTransitionPublicationStatus PublicationStatus,
    StudioCSharpHlsTransitionEvidenceStatus EvidenceStatus, string StdoutBytesSha256,
    string RequestSha256, string CoreSnapshotSha256, string StudioSnapshotSha256,
    string HwirSha256, string ProvenanceSha256, string? ValidatorDigest,
    StudioCSharpHlsTransitionRtlReport ManagedRtl, string? RtlSha256)
{
    public StudioScheduledLineage? Lineage { get; internal init; }
    public StudioCSharpHlsTransactionCompletionV1? TransactionCompletion { get; init; }
    public bool CanAdmitPublication => false;
    public StudioRamPhysicalPins? Physical { get; init; }
    public string? ScheduleSha256 { get; init; }
    public int? LatencyCycles { get; init; }
    public bool IndependentlyVerified => false;
    public const string AdmissionBlocker = "Transition stdout lacks a versioned publication receipt, manifest byte pin and toolchain identity. Atomic publication/policy binding and artifact read-at-use are not established.";
}

// Mirrors Core PublishTransition stdout and versioned candidate provenance.
// Deliberately separate from CSharpHlsProducerReceiptReader (scalar v1).
public static partial class CSharpHlsTransitionResultReader
{
    public const int MaximumStdoutBytes = 512 * 1024;
    public const int MaximumProvenanceBytes = 512 * 1024;
    public const string ClockedSchema = "circuitweave.csharp-hls-transition-candidate/v1";
    public const string PackedSchema = "circuitweave.csharp-hls-packed-transition-candidate/v1";
    public const string ClockedProfile = "hwp-clocked-sync-enable-v1";
    public const string PackedProfile = "hwp-packed-transition-v1";
    private const string ManagedEmitter = "managed-clocked-systemverilog/v1";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static StudioCSharpHlsTransitionResultV1 Read(
        int exitCode, ReadOnlySpan<byte> stdout, ReadOnlySpan<byte> provenance,
        StudioCSharpHlsTransitionExpectedV1 expected)
        => ReadCore(exitCode, stdout, provenance, expected, null);

    internal static StudioCSharpHlsTransitionResultV1 ReadCore(
        int exitCode, ReadOnlySpan<byte> stdout, ReadOnlySpan<byte> provenance,
        StudioCSharpHlsTransitionExpectedV1 expected,
        (string Provenance, string? Rtl)? validated)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (exitCode != 0)
            throw new InvalidDataException("A failed producer process cannot report a transition candidate.");
        ValidateExpected(expected);
        try
        {
            byte[] stdoutBytes = Freeze(stdout, MaximumStdoutBytes);
            using JsonDocument document = Parse(stdoutBytes);
            JsonElement root = document.RootElement;
            if (validated is null && root.TryGetProperty("schema", out _))
            {
                if (provenance.IsEmpty) throw new InvalidDataException("Missing v1 provenance.");
                validated = ReadClockedResult(root, expected);
            }
            if (validated is null && (expected.Physical is not null || expected.Profile == StudioCSharpHlsTransitionProfile.Ram))
                throw new InvalidDataException("RAM requires a versioned candidate.");
            if (expected.Profile == StudioCSharpHlsTransitionProfile.TransactionFsm && validated is null)
                throw new InvalidDataException("Transaction FSM requires a versioned candidate and pinned provenance.");
            if (validated is null) Fields(root, ["status", "code", "publication", "studioSnapshot", "snapshotDigest", "hwirSha256",
                "requestSha256", "publicationStatus", "provenanceSha256", "rtlEmitted", "rtlSha256",
                "independentlyVerified"], optionalField: "scheduleSha256", secondOptional: "constraintsSha256", thirdOptional: "transactionCompletion", fourthOptional: "transactionTiming", fifthOptional: "timingSemantics", sixthOptional: "completionSignal");
            StudioCSharpHlsTransactionCompletionV1? transactionCompletion =
                ReadTransactionCompletion(root, expected.Profile);
            ValidateTransactionTiming(root, transactionCompletion, expected.Profile);
            // CompilationResult/v1 carries transactionTiming and transactionCompletion.
            // The ceiling explanation and completionSignal belong to pinned provenance.
            if (validated is null || root.TryGetProperty("timingSemantics", out _) ||
                root.TryGetProperty("completionSignal", out _))
                ValidateLegacyTiming(root, expected.Profile);
            bool scheduled = expected.Profile == StudioCSharpHlsTransitionProfile.Scheduled;
            int latency = scheduled ? ReadScheduleLatency(expected,
                validated is null ? null : root.GetProperty("scheduledArchitecture").GetProperty("timing")) :
                transactionCompletion?.MaximumCompletionEnabledEdges ?? 1;
            string? constraints = root.TryGetProperty("constraintsSha256", out _) ? NullableHash(root, "constraintsSha256") : null;
            if (constraints is not null && (!scheduled || validated is null))
                throw new InvalidDataException("Constraints require a validated scheduled inventory.");
            if (scheduled && provenance.IsEmpty)
                throw new InvalidDataException("A scheduled result requires its pinned provenance.");
            Match(root.TryGetProperty("scheduleSha256", out _) ? NullableHash(root, "scheduleSha256") : null,
                expected.ScheduleSha256, "stdout schedule");
            Match(Text(root, "status", 32), "CandidateOnly", "stdout status");
            Match(Text(root, "code", 32), "CWHLS0000", "stdout code");
            // Path is untrusted display metadata. Validate bounded text and discard;
            // it is never returned as an openable path or used as a loader input.
            _ = Text(root, "publication", 4096);
            RequireFalse(root, "independentlyVerified");
            string request = Hash(root, "requestSha256");
            string snapshot = Hash(root, validated is null ? "snapshotDigest" : "snapshotSha256");
            Match(request, expected.RequestSha256, "request");
            Match(snapshot, expected.CoreSnapshotSha256, "Core semantic snapshot");
            string studioSnapshot = Hash(root, "studioSnapshot");
            string hwir = Hash(root, "hwirSha256");
            string provenancePin = validated?.Provenance ?? Hash(root, "provenanceSha256");
            StudioCSharpHlsTransitionPublicationStatus publication = Text(root, "publicationStatus", 32) switch
            {
                "Blocked" => StudioCSharpHlsTransitionPublicationStatus.Blocked,
                "CandidateOnly" => StudioCSharpHlsTransitionPublicationStatus.CandidateOnly,
                _ => throw new InvalidDataException("Unknown or promoted transition publication status.")
            };
            bool emitted = validated is null ? root.GetProperty("rtlEmitted").GetBoolean() : validated.Value.Rtl is not null;
            string? rtl = validated is null ? NullableHash(root, "rtlSha256") : validated.Value.Rtl;
            if (emitted != (rtl is not null) || emitted != expected.ManagedRtlRequested)
                throw new InvalidDataException("Transition managed RTL report contradicts the request or pin.");
            StudioCSharpHlsTransitionRtlReport rtlReport = emitted ? StudioCSharpHlsTransitionRtlReport.ManagedCandidateReported
                : StudioCSharpHlsTransitionRtlReport.NotRun;

            string? validator = null;
            StudioCSharpHlsTransitionEvidenceStatus evidence = StudioCSharpHlsTransitionEvidenceStatus.StdoutOnly;
            if (!provenance.IsEmpty)
            {
                byte[] evidenceBytes = Freeze(provenance, MaximumProvenanceBytes);
                Match(Sha(evidenceBytes), provenancePin, "provenance raw bytes");
                using JsonDocument provenanceDocument = Parse(evidenceBytes);
                JsonElement record = provenanceDocument.RootElement;
                Fields(record, ["schema", "status", "requestSha256", "snapshotSha256", "captureSha256",
                    "companionSha256", "producerImageSha256", "producerSourceSnapshotSha256",
                    "captureReceiptSha256", "matchedPackedStateSha256", "profileId", "transition", "writes",
                    "latencyCycles", "initiationInterval", "hwirSha256", "validatorDigest",
                    "rtl", "rtlSha256", "emitter", "verification", "independentlyVerified"], optionalField: "scheduleSha256", secondOptional: "constraintsSha256", thirdOptional: "transactionCompletion", fourthOptional: "transactionTiming", fifthOptional: "timingSemantics", sixthOptional: "completionSignal", seventhOptional: "memoryBirCheckpointSha256");
                Match(record.TryGetProperty("scheduleSha256", out _) ? NullableHash(record, "scheduleSha256") : null,
                    expected.ScheduleSha256, "provenance schedule");
                Match(record.TryGetProperty("constraintsSha256", out _) ? NullableHash(record, "constraintsSha256") : null,
                    constraints, "provenance constraints");
                bool packed = expected.Profile == StudioCSharpHlsTransitionProfile.DirectPacked;
                Match(Text(record, "schema", 96), scheduled ? "circuitweave.csharp-hls-scheduled-candidate/v1" :
                    expected.Profile == StudioCSharpHlsTransitionProfile.TransactionFsm ? "circuitweave.csharp-hls-ram-transaction-fsm-candidate/v1" :
                    expected.Profile == StudioCSharpHlsTransitionProfile.Ram ? "circuitweave.csharp-hls-ram-candidate/v1" : packed ? PackedSchema : ClockedSchema, "provenance schema");
                Match(Text(record, "profileId", 96), scheduled ? "hwp-clocked-fixed-pipeline-v1" :
                    expected.Profile == StudioCSharpHlsTransitionProfile.Ram ? RamProfile :
                    expected.Profile == StudioCSharpHlsTransitionProfile.TransactionFsm ? TransactionFsmProfile :
                    packed ? PackedProfile : ClockedProfile, "transition profile");
                Match(Text(record, "status", 32), "CandidateOnly", "provenance status");
                Match(Hash(record, "requestSha256"), request, "provenance request");
                Match(Hash(record, "snapshotSha256"), snapshot, "provenance Core snapshot");
                Match(NullableHash(record, "captureSha256"), expected.CaptureSha256, "capture");
                Match(Hash(record, "companionSha256"), expected.CompanionSha256, "companion");
                Match(Hash(record, "producerImageSha256"), expected.ProducerImageSha256, "producer image");
                Match(Hash(record, "producerSourceSnapshotSha256"), expected.ProducerSourceSnapshotSha256, "producer source");
                Match(NullableHash(record, "captureReceiptSha256"), expected.CaptureReceiptBytesSha256, "capture receipt bytes");
                Match(NullableHash(record, "matchedPackedStateSha256"), expected.PackedStateSelectionBytesSha256, "packed-state selection bytes");
                Match(Hash(record, "hwirSha256"), hwir, "provenance HWIR");
                bool memoryProfile = expected.Profile is StudioCSharpHlsTransitionProfile.Ram or StudioCSharpHlsTransitionProfile.TransactionFsm;
                bool hasMemoryBirCheckpoint = record.TryGetProperty("memoryBirCheckpointSha256", out _);
                if (hasMemoryBirCheckpoint && !memoryProfile)
                    throw new InvalidDataException("Memory BIR checkpoint pin is only valid for RAM and Transaction FSM profiles.");
                if (hasMemoryBirCheckpoint)
                {
                    string memoryBirCheckpointSha256 = Hash(record, "memoryBirCheckpointSha256");
                    if (expected.MemoryBirCheckpointSha256 is not null)
                        Match(memoryBirCheckpointSha256, expected.MemoryBirCheckpointSha256, "memory BIR checkpoint");
                }
                else if (expected.MemoryBirCheckpointSha256 is not null)
                    throw new InvalidDataException("Expected memory BIR checkpoint pin is missing from provenance.");
                validator = Hash(record, "validatorDigest");
                Match(NullableHash(record, "rtlSha256"), rtl, "provenance RTL");
                Match(Text(record, "rtl", 32), emitted ? "CandidateOnly" : "NotRun", "managed RTL status");
                Match(NullableText(record, "emitter", 96), emitted ? ManagedEmitter : null, "managed emitter");
                Match(Text(record, "verification", 32), "NotRun", "verification");
                RequireFalse(record, "independentlyVerified");
                StudioCSharpHlsTransactionCompletionV1? provenanceCompletion =
                    ReadTransactionCompletion(record, expected.Profile);
                if (provenanceCompletion != transactionCompletion)
                    throw new InvalidDataException("Transaction completion contract differs between stdout and provenance.");
                ValidateTransactionTiming(record, provenanceCompletion, expected.Profile);
                ValidateLegacyTiming(record, expected.Profile);
                int expectedInitiationInterval = expected.Profile == StudioCSharpHlsTransitionProfile.TransactionFsm ? latency : 1;
                if (record.GetProperty("latencyCycles").GetInt32() != latency ||
                    record.GetProperty("initiationInterval").GetInt32() != expectedInitiationInterval)
                    throw new InvalidDataException("Unexpected transition timing claim.");
                // Opaque semantic payloads: validate only the bounded structural
                // containers. Core owns all clock/state/write semantics.
                if (record.GetProperty("transition").ValueKind != (scheduled ? JsonValueKind.Null : JsonValueKind.Object) ||
                    record.GetProperty("writes").ValueKind != JsonValueKind.Array ||
                    scheduled && record.GetProperty("writes").GetArrayLength() != 0)
                    throw new InvalidDataException("Malformed transition provenance containers.");
                if ((expected.Profile is StudioCSharpHlsTransitionProfile.Ram or StudioCSharpHlsTransitionProfile.TransactionFsm) &&
                    (record.GetProperty("writes").GetArrayLength() != 0 ||
                     Text(record.GetProperty("transition"), "schema", 96) != "circuitweave.ram-transition/v1"))
                    throw new InvalidDataException("Invalid RAM transition.");
                if (packed)
                {
                    JsonElement descriptor = record.GetProperty("transition");
                    ValidatePackedDescriptor(descriptor);
                    if (!expected.PackedCompanion.IsEmpty)
                    {
                        byte[] companion = Freeze(expected.PackedCompanion.Span, 65536);
                        Match(Sha(companion), expected.CompanionSha256, "packed companion bytes");
                        using JsonDocument companionDocument = Parse(companion);
                        if (!JsonElement.DeepEquals(descriptor, companionDocument.RootElement))
                            throw new InvalidDataException("Packed provenance descriptor differs from the approved companion.");
                    }
                }
                evidence = StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched;
            }
            return new(expected.Profile, publication, evidence, Sha(stdoutBytes), request, snapshot,
                studioSnapshot, hwir, provenancePin, validator, rtlReport, rtl)
                { ScheduleSha256 = expected.ScheduleSha256, Physical = expected.Physical,
                    LatencyCycles = provenance.IsEmpty || expected.Profile == StudioCSharpHlsTransitionProfile.TransactionFsm ? null : latency,
                    TransactionCompletion = transactionCompletion };
        }
        catch (KeyNotFoundException ex) { throw new InvalidDataException("Missing required transition field.", ex); }
        catch (JsonException ex) { throw new InvalidDataException("Malformed transition JSON.", ex); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("Malformed transition UTF-8.", ex); }
        catch (InvalidOperationException ex) { throw new InvalidDataException("Malformed transition JSON value.", ex); }
        catch (FormatException ex) { throw new InvalidDataException("Malformed transition numeric value.", ex); }
    }

    private const string RamProfile = "hwp-bounded-ram-1r1w-v1";
    private const string TransactionFsmProfile = "hwp-clocked-transaction-fsm-v1";

    private static (string Provenance, string? Rtl) ReadClockedResult(JsonElement root, StudioCSharpHlsTransitionExpectedV1 expected)
    {
        if (expected.Physical is { } physical)
        {
            if (expected.Profile != StudioCSharpHlsTransitionProfile.TransactionFsm || !expected.ManagedRtlRequested ||
                expected.MemoryBirCheckpointSha256 != physical.BirCheckpointSha256)
                throw new InvalidDataException("Physical publication requires the approved transaction FSM and BIR.");
            ValidateRamV2(root, physical);
        }
        else
        {
            ValidateCompilationV1(root);

        }
        Match(Text(root,"profileId",96), expected.Profile switch
        {
            StudioCSharpHlsTransitionProfile.DirectPacked => PackedProfile,
            StudioCSharpHlsTransitionProfile.ExplicitClocked => ClockedProfile,
            StudioCSharpHlsTransitionProfile.Ram => RamProfile,
            StudioCSharpHlsTransitionProfile.TransactionFsm => TransactionFsmProfile,
            _ => throw new InvalidDataException("Scheduled results require catalog validation.")
        }, "profile");
        Match(Text(root,"verification",32), "NotRun", "verification");
        Match(Text(root,"policy",32), "NotEstablished", "policy");
        Match(Hash(root,"producerImageSha256"),expected.ProducerImageSha256,"image");
        Match(Hash(root,"producerSourceSnapshotSha256"),expected.ProducerSourceSnapshotSha256,"source");
        Match(Hash(root,"companionSha256"),expected.CompanionSha256,"companion");
        Match(NullableHash(root,"captureSha256"),expected.CaptureSha256,"capture");
        _ = Hash(root,"manifestSha256");
        foreach (string key in new[]{"scheduleSha256","constraintsSha256","producerReceipt","publicationEvidence","atomicReceipt","scheduledArchitecture"})
            if (root.GetProperty(key).ValueKind != JsonValueKind.Null) throw new InvalidDataException("Unexpected clocked extension.");
        Dictionary<string, string> pins = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (JsonElement row in root.GetProperty("artifacts").EnumerateArray())
            if (!pins.TryAdd(Text(row,"id",256),Hash(row,"sha256"))) throw new InvalidDataException("Duplicate artifact.");
        Match(pins["transition-design"],Hash(root,"hwirSha256"),"design");
        if (expected.Profile is StudioCSharpHlsTransitionProfile.Ram or StudioCSharpHlsTransitionProfile.TransactionFsm)
            Match(pins["ram-transition"],expected.CompanionSha256,"RAM");
        if (expected.Profile == StudioCSharpHlsTransitionProfile.DirectPacked) Match(pins["packed-transition"],expected.CompanionSha256,"packed");
        return (pins["transition-provenance"],pins.GetValueOrDefault("transition-rtl"));
    }

    // Shared wire inventory for the Core CLI serializer. The caller still verifies
    // profile-specific pins, artifact bytes, publication receipts and provenance.
    public static void ValidateCompilationV1(JsonElement root)
    {
        Fields(root, ["schema", "status", "code", "profileId", "requestSha256", "snapshotSha256",
            "captureSha256", "companionSha256", "producerImageSha256", "producerSourceSnapshotSha256",
            "toolchain", "policy", "verification", "independentlyVerified", "publication", "manifestSha256",
            "studioSnapshot", "publicationStatus", "defaultRootId", "hwirSha256", "scheduleSha256",
            "producerReceipt", "publicationEvidence", "atomicReceipt", "roots", "stages", "artifacts"],
            "constraintsSha256", "scheduledArchitecture", "transactionCompletion", "transactionTiming");
        Match(Text(root, "schema", 96), "circuitweave.csharp-hls-compilation-result/v1", "schema");
        string profile = Text(root, "profileId", 96);
        if (profile is not ("hwp-scalar-v1" or ClockedProfile or PackedProfile or RamProfile or
            TransactionFsmProfile or "hwp-clocked-fixed-pipeline-v1"))
            throw new InvalidDataException("Unknown compilation profile.");
        if (profile != TransactionFsmProfile && (root.TryGetProperty("transactionTiming", out _) ||
            root.TryGetProperty("transactionCompletion", out JsonElement completion) && completion.ValueKind != JsonValueKind.Null))
            throw new InvalidDataException("Transaction timing belongs to a different profile.");
        JsonElement roots = root.GetProperty("roots");
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        bool emitted = false, refused = false;
        if (roots.GetArrayLength() is < 1 or > 60) throw new InvalidDataException("Invalid compilation root count.");
        foreach (JsonElement row in roots.EnumerateArray())
        {
            Fields(row, ["rootId", "status", "code", "symbolIdentitySha256", "designArtifactId",
                "designArtifactSha256", "rtlStatus", "rtlArtifactId", "rtlArtifactSha256"]);
            string rtl = Text(row, "rtlStatus", 32);
            if (!ids.Add(Text(row, "rootId", 256)) || rtl is not ("CandidateOnly" or "Refused" or "NotRun") ||
                Text(row, "status", 64) is not ("CandidateHwirPublished" or "NeedsContract" or "Refused"))
                throw new InvalidDataException("Ambiguous compilation root or unsupported status.");
            emitted |= rtl == "CandidateOnly";
            refused |= rtl == "Refused";
        }
        if (!ids.Contains(Text(root, "defaultRootId", 256)))
            throw new InvalidDataException("Unknown compilation default root.");
        ValidateStageRows(root, profile, emitted ? "Completed" : refused ? "Refused" : "NotRun");
        string? previous = null;
        HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement row in root.GetProperty("artifacts").EnumerateArray())
        {
            Fields(row, ["id", "kind", "relativePath", "byteLength", "sha256"]);
            string id = Text(row, "id", 256);
            string path = Text(row, "relativePath", 4096);
            if (string.CompareOrdinal(previous, id) >= 0 || !paths.Add(path) ||
                path.Contains(':') || path.Contains('\\') || path.Split('/').Any(s => s is "" or "." or "..") ||
                row.GetProperty("byteLength").GetInt64() < 0)
                throw new InvalidDataException("Invalid compilation artifact order, path or size.");
            _ = Text(row, "kind", 128);
            _ = Hash(row, "sha256");
            previous = id;
        }
        if (previous is null) throw new InvalidDataException("Missing compilation artifacts.");
    }

    private static void ValidateStageRows(JsonElement root, string profile, string rtlStatus)
    {
        string[] names = ["BindingAuthorization", "SymbolResolution", "SourceAdmission",
            "HardwareIrValidation", "RtlEmission", "IndependentVerification", "EvidencePromotion"];
        JsonElement stages = root.GetProperty("stages");
        if (stages.GetArrayLength() != names.Length) throw new InvalidDataException("Invalid compilation stage count.");
        for (int i = 0; i < names.Length; i++)
        {
            JsonElement stage = stages[i];
            Fields(stage, ["stage", "status", "message"]);
            Match(Text(stage, "stage", 64), names[i], "stage order");
            string status = Text(stage, "status", 32);
            bool valid = names[i] switch
            {
                "IndependentVerification" or "EvidencePromotion" => status == "NotRun",
                "BindingAuthorization" => profile switch
                {
                    "hwp-scalar-v1" => status == "Completed",
                    ClockedProfile => status is "Completed" or "NotRun",
                    _ => status == "NotRun"
                },
                "RtlEmission" => status == rtlStatus,
                _ => status == "Completed"
            };
            if (!valid || stage.GetProperty("message").GetString() is not { Length: > 0 and <= 4096 })
                throw new InvalidDataException("Unexpected candidate stage or evidence claim.");
        }
    }

    private static void ValidateExpected(StudioCSharpHlsTransitionExpectedV1 expected)
    {
        if (!Enum.IsDefined(expected.Profile) ||
            !Digest(expected.RequestSha256) || !Digest(expected.CoreSnapshotSha256) ||
            !Digest(expected.CompanionSha256) || !Digest(expected.ProducerImageSha256) ||
            !Digest(expected.ProducerSourceSnapshotSha256) ||
            !OptionalDigest(expected.CaptureSha256) || !OptionalDigest(expected.CaptureReceiptBytesSha256) ||
            !OptionalDigest(expected.MemoryBirCheckpointSha256) ||
            expected.Physical is not null && expected.Profile != StudioCSharpHlsTransitionProfile.TransactionFsm ||
            !OptionalDigest(expected.PackedStateSelectionBytesSha256) ||
            (expected.CaptureReceiptBytesSha256 is not null && expected.CaptureSha256 is null) ||
            (expected.Profile == StudioCSharpHlsTransitionProfile.Scheduled
                ? !Digest(expected.ScheduleSha256) || expected.RetainedSchedule.IsEmpty
                : expected.ScheduleSha256 is not null || !expected.RetainedSchedule.IsEmpty) ||
            (expected.Profile != StudioCSharpHlsTransitionProfile.ExplicitClocked &&
                expected.PackedStateSelectionBytesSha256 is not null) ||
            (expected.Profile is not (StudioCSharpHlsTransitionProfile.Ram or StudioCSharpHlsTransitionProfile.TransactionFsm) &&
                expected.MemoryBirCheckpointSha256 is not null))
            throw new InvalidDataException("Transition expected context is invalid.");
    }

    private static int ReadScheduleLatency(StudioCSharpHlsTransitionExpectedV1 expected, JsonElement? publishedTiming)
    {
        byte[] bytes = Freeze(expected.RetainedSchedule.Span, 1024 * 1024);
        Match(Sha(bytes), expected.ScheduleSha256, "retained schedule bytes");
        using JsonDocument document = Parse(bytes);
        JsonElement root = document.RootElement;
        Fields(root, ["schema", "requestSha256", "moduleName", "clockPort", "resetPort", "enablePort",
            "outputResetBits", "periodPicoseconds", "timing", "resources", "certificate"], "additionalResults", "dedicatedForwarding");
        if (root.TryGetProperty("dedicatedForwarding", out JsonElement allocation)) _ = allocation.GetBoolean();
        if (root.TryGetProperty("additionalResults", out JsonElement extra))
        {
            if (extra.GetArrayLength() is < 1 or > 15)
                throw new InvalidDataException("Invalid scheduled result count.");
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> ports = new HashSet<string>(StringComparer.Ordinal) { "out_valid" };
            foreach (JsonElement row in extra.EnumerateArray())
            {
                Fields(row, ["rootId", "outputPort", "resetBits"]);
                string port = Text(row, "outputPort", 128);
                if (!ids.Add(Text(row, "rootId", 128)) || !PortName(port) || !ports.Add(port) ||
                    Text(row, "resetBits", 64).Any(bit => bit is not ('0' or '1')))
                    throw new InvalidDataException("Invalid additional scheduled result.");
            }
        }
        Match(Text(root, "schema", 96), "circuitweave.retained-schedule/v1", "schedule schema");
        Match(Hash(root, "requestSha256"), expected.RequestSha256, "scheduled request");
        JsonElement certificate = root.GetProperty("certificate");
        Fields(certificate, ["problemDigest", "assignments"]);
        _ = Hash(certificate, "problemDigest");
        JsonElement assignments = certificate.GetProperty("assignments");
        if (root.GetProperty("periodPicoseconds").GetInt64() <= 0 ||
            root.GetProperty("timing").GetArrayLength() is < 1 or > 128 ||
            root.GetProperty("resources").GetArrayLength() is < 1 or > 32 ||
            assignments.GetArrayLength() is < 1 or > 128)
            throw new InvalidDataException("Invalid fixed schedule bounds.");
        Dictionary<string, int> timingBySignature = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, (int Min, int Max)> latencyByResource = new Dictionary<string, (int Min, int Max)>(StringComparer.Ordinal);
        foreach (JsonElement timing in root.GetProperty("timing").EnumerateArray())
        {
            Fields(timing, ["signature", "resultLatencyCycles", "combinationalDelayPicoseconds",
                "resourceModelKnown", "requiredResourceId", "resourceOccupancyCycles"]);
            string signature = Text(timing, "signature", 512);
            int resultLatency = timing.GetProperty("resultLatencyCycles").GetInt32();
            if (resultLatency is < 0 or > 64 ||
                timing.GetProperty("resourceOccupancyCycles").GetInt32() != 1 ||
                timing.GetProperty("combinationalDelayPicoseconds").GetInt64() < 0 ||
                !timing.GetProperty("resourceModelKnown").GetBoolean() ||
                !timingBySignature.TryAdd(signature, resultLatency))
                throw new InvalidDataException("Invalid or duplicate schedule timing binding.");
            if (timing.GetProperty("requiredResourceId").GetString() is { } resource)
                latencyByResource[resource] = latencyByResource.TryGetValue(resource, out (int Min, int Max) range)
                    ? (Math.Min(range.Min, resultLatency), Math.Max(range.Max, resultLatency))
                    : (resultLatency, resultLatency);
        }
        int earliestCommit = 0, latestCommit = 0;
        Dictionary<string, int> starts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (JsonElement assignment in assignments.EnumerateArray())
        {
            int start = assignment.GetProperty("startCycle").GetInt32();
            string operationId = Text(assignment, "operationId", 512);
            if (start is < 0 or >= 64 || !starts.TryAdd(operationId, start))
                throw new InvalidDataException("Invalid fixed pipeline assignment.");
            if (!operationId.StartsWith("op_", StringComparison.Ordinal))
                throw new InvalidDataException("Schedule operation identity is malformed.");
            if (publishedTiming is not null)
            {
                if (assignment.GetProperty("resourceId").GetString() is not { } resource ||
                    !latencyByResource.TryGetValue(resource, out (int Min, int Max) range))
                    throw new InvalidDataException("Scheduled assignment has no retained resource timing.");
                earliestCommit = Math.Max(earliestCommit, start + range.Min);
                latestCommit = Math.Max(latestCommit, start + range.Max);
            }
        }
        int issueBoundary = starts.Values.Max() + 1;
        if (publishedTiming is not { } timingClaim) return issueBoundary;
        // A signature is not an operation id. Accept a later commit only when the
        // retained bindings determine it uniquely, without guessing a mapping.
        int commit = Math.Max(issueBoundary, earliestCommit);
        if (commit > 64 || commit != Math.Max(issueBoundary, latestCommit) ||
            timingClaim.GetProperty("latencyCycles").GetInt32() != commit ||
            timingClaim.GetProperty("initiationInterval").GetInt32() != 1 ||
            timingClaim.GetProperty("clockDomain").GetString() != root.GetProperty("clockPort").GetString())
            throw new InvalidDataException("Fixed pipeline commit is ambiguous or differs from retained timing.");
        return commit;
    }

    private static void ValidatePackedDescriptor(JsonElement descriptor)
    {
        Fields(descriptor, ["schema", "moduleName", "semanticId", "clockPort", "resetPort", "resetBits",
            "enablePort", "selection", "outputPorts"], optionalField: "registerControls", secondOptional: "returnPort");
        string schema = Text(descriptor, "schema", 96);
        if (descriptor.TryGetProperty("returnPort", out _) &&
            (schema != "circuitweave.packed-transition/v3" || !PortName(Text(descriptor, "returnPort", 128))))
            throw new InvalidDataException("Unexpected packed method result port.");
        bool mixedWidth = schema switch
        {
            "circuitweave.packed-transition/v1" => false,
            "circuitweave.packed-transition/v2" or "circuitweave.packed-transition/v3" => true,
            _ => throw new InvalidDataException("Unknown packed transition descriptor schema.")
        };
        JsonElement selection = descriptor.GetProperty("selection");
        Fields(selection, ["assemblyName", "sourcePath", "sourceSha256", "methodDocumentationId",
            "stateOrdinal", "stateRefKind", "packedWidth", "fields"], optionalField: "receiverDomain");
        if (schema == "circuitweave.packed-transition/v3")
            Match(Text(selection, "receiverDomain", 32), "NonNullSelectedPaths", "receiver domain");
        else if (selection.TryGetProperty("receiverDomain", out _))
            throw new InvalidDataException("A legacy packed descriptor cannot specify an object receiver domain.");
        _ = Hash(selection, "sourceSha256");
        _ = Text(selection, "assemblyName", 512);
        _ = Text(selection, "sourcePath", 4096);
        _ = Text(selection, "methodDocumentationId", 2048);
        Match(Text(selection, "stateRefKind", 16),
            schema == "circuitweave.packed-transition/v3" ? "None" : "Ref", "packed state reference");
        int width = selection.GetProperty("packedWidth").GetInt32();
        if (width is < 1 or > 4096 || selection.GetProperty("stateOrdinal").GetInt32() < 0)
            throw new InvalidDataException("Invalid packed state dimensions.");
        JsonElement fields = selection.GetProperty("fields");
        JsonElement outputs = descriptor.GetProperty("outputPorts");
        bool hasControls = descriptor.TryGetProperty("registerControls", out JsonElement controls) &&
            controls.ValueKind != JsonValueKind.Null;
        if (fields.ValueKind != JsonValueKind.Array || fields.GetArrayLength() is < 1 or > 16 ||
            outputs.ValueKind != JsonValueKind.Object || outputs.EnumerateObject().Count() != fields.GetArrayLength() ||
            hasControls != mixedWidth)
            throw new InvalidDataException("Invalid packed state layout.");
        string? sharedReset = NullableText(descriptor, "resetBits", 64);
        if (mixedWidth && sharedReset is not null || !mixedWidth && sharedReset is null)
            throw new InvalidDataException("Invalid packed reset representation.");
        if (hasControls && (controls.ValueKind != JsonValueKind.Object ||
            controls.EnumerateObject().Count() != fields.GetArrayLength()))
            throw new InvalidDataException("Invalid packed register controls.");
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> ports = new HashSet<string>(StringComparer.Ordinal);
        void ReservePort(string port)
        {
            if (!PortName(port) || !ports.Add(port))
                throw new InvalidDataException("Invalid or colliding packed port.");
        }
        ReservePort(Text(descriptor, "clockPort", 128));
        ReservePort(Text(descriptor, "resetPort", 128));
        string sharedEnable = Text(descriptor, "enablePort", 128);
        ReservePort(sharedEnable);
        HashSet<string> enables = new HashSet<string>(StringComparer.Ordinal) { sharedEnable };
        if (descriptor.TryGetProperty("returnPort", out _))
            ReservePort(Text(descriptor, "returnPort", 128));
        bool[] occupied = new bool[width];
        foreach (JsonElement field in fields.EnumerateArray())
        {
            Fields(field, ["fieldName", "leastSignificantBit", "width"]);
            string name = Text(field, "fieldName", 128);
            if (!name.Split('.').All(PortName))
                throw new InvalidDataException("Invalid packed storage path.");
            ReservePort(name.Replace(".", "__", StringComparison.Ordinal));
            int start = field.GetProperty("leastSignificantBit").GetInt32();
            int size = field.GetProperty("width").GetInt32();
            if (!names.Add(name) || start < 0 || size < 1 || size > 64 || start > width - size ||
                !outputs.TryGetProperty(name, out _))
                throw new InvalidDataException("Invalid packed field.");
            for (int bit = start; bit < start + size; bit++)
            {
                if (occupied[bit]) throw new InvalidDataException("Overlapping packed fields.");
                occupied[bit] = true;
            }
            ReservePort(Text(outputs, name, 128));
            string? reset = sharedReset;
            if (hasControls)
            {
                if (!controls.TryGetProperty(name, out JsonElement control))
                    throw new InvalidDataException("Missing packed register control.");
                Fields(control, ["resetBits", "enablePort"]);
                reset = Text(control, "resetBits", 64);
                string? enable = NullableText(control, "enablePort", 128);
                if (enable is not null && enables.Add(enable)) ReservePort(enable);
            }
            if (reset is null || reset.Length != size || reset.Any(bit => bit is not ('0' or '1')))
                throw new InvalidDataException("Invalid packed register reset.");
        }
    }

    private static bool PortName(string? value) => value is { Length: > 0 and <= 128 } &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static byte[] Freeze(ReadOnlySpan<byte> bytes, int limit)
    {
        if (bytes.Length < 1 || bytes.Length > limit)
            throw new InvalidDataException("Transition payload exceeds its fixed byte bound.");
        byte[] frozen = bytes.ToArray();
        _ = StrictUtf8.GetCharCount(frozen);
        return frozen;
    }
    private static JsonDocument Parse(byte[] bytes) => JsonDocument.Parse(bytes,
        new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false,
            AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });

    private static StudioCSharpHlsTransactionCompletionV1? ReadTransactionCompletion(
        JsonElement root, StudioCSharpHlsTransitionProfile profile)
    {
        bool required = profile == StudioCSharpHlsTransitionProfile.TransactionFsm;
        if (!root.TryGetProperty("transactionCompletion", out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            if (required) throw new InvalidDataException("Transaction FSM completion contract is missing.");
            return null;
        }
        if (!required) throw new InvalidDataException("Transaction completion contract is only valid for the Transaction FSM profile.");
        Fields(value, ["schema", "kind", "minimumCompletionEnabledEdges", "maximumCompletionEnabledEdges",
            "clockDomain", "startPolicy", "completionSignal", "enableSignal", "stallSemantics"]);
        int minimum = value.GetProperty("minimumCompletionEnabledEdges").GetInt32();
        int maximum = value.GetProperty("maximumCompletionEnabledEdges").GetInt32();
        if (minimum is < 1 || maximum is < 2 or > 65536 || minimum > maximum)
            throw new InvalidDataException("Transaction completion bounds are outside the supported range.");
        StudioCSharpHlsTransactionCompletionV1 contract = new StudioCSharpHlsTransactionCompletionV1(
            Text(value, "schema", 96), Text(value, "kind", 32), minimum, maximum,
            Text(value, "clockDomain", 128), Text(value, "startPolicy", 64),
            Text(value, "completionSignal", 128), Text(value, "enableSignal", 128),
            Text(value, "stallSemantics", 64));
        Match(contract.Schema, "circuitweave.bounded-transaction-completion/v1", "transaction completion schema");
        Match(contract.Kind, "BoundedVariable", "transaction completion kind");
        Match(contract.StartPolicy, "AutomaticFromIdleOnEnabledEdge", "transaction start policy");
        Match(contract.CompletionSignal, "out_valid", "transaction completion signal");
        Match(contract.EnableSignal, "enable", "transaction enable signal");
        Match(contract.StallSemantics, "HoldWhenDisabledResetDominates", "transaction stall semantics");
        return contract;
    }

    private static void ValidateTransactionTiming(JsonElement root,
        StudioCSharpHlsTransactionCompletionV1? completion, StudioCSharpHlsTransitionProfile profile)
    {
        bool required = profile == StudioCSharpHlsTransitionProfile.TransactionFsm;
        if (!root.TryGetProperty("transactionTiming", out JsonElement timing))
        {
            if (required) throw new InvalidDataException("Transaction FSM timing authority is missing.");
            return;
        }
        if (!required || completion is null)
            throw new InvalidDataException("Transaction timing authority is only valid for the Transaction FSM profile.");
        Fields(timing, ["minimumEnabledEdges", "maximumEnabledEdges", "clockPort", "enablePort",
            "completionPort", "timingKind", "launchPolicy", "completionProtocol", "stallPolicy"]);
        if (timing.GetProperty("minimumEnabledEdges").GetInt32() != completion.MinimumCompletionEnabledEdges ||
            timing.GetProperty("maximumEnabledEdges").GetInt32() != completion.MaximumCompletionEnabledEdges)
            throw new InvalidDataException("Transaction timing bounds differ from the completion contract.");
        Match(Text(timing, "clockPort", 128), completion.ClockDomain, "transaction clock port");
        Match(Text(timing, "enablePort", 128), completion.EnableSignal, "transaction enable port");
        Match(Text(timing, "completionPort", 128), completion.CompletionSignal, "transaction completion port");
        Match(Text(timing, "timingKind", 32), "BoundedVariable", "transaction timing kind");
        Match(Text(timing, "launchPolicy", 64), "WhenIdleOnEnabledEdge", "transaction launch policy");
        Match(Text(timing, "completionProtocol", 32), "RegisteredValid", "transaction completion protocol");
        Match(Text(timing, "stallPolicy", 64), "HoldUnlessReset", "transaction stall policy");
    }

    private static void ValidateLegacyTiming(JsonElement root, StudioCSharpHlsTransitionProfile profile)
    {
        bool variable = profile == StudioCSharpHlsTransitionProfile.TransactionFsm;
        bool hasSemantics = root.TryGetProperty("timingSemantics", out JsonElement semantics);
        bool hasSignal = root.TryGetProperty("completionSignal", out JsonElement signal);
        if (variable && (!hasSemantics || !hasSignal))
            throw new InvalidDataException("Transaction FSM legacy timing fields are missing.");
        if (!hasSemantics && !hasSignal)
        {
            return;
        }
        if (!hasSemantics || !hasSignal)
            throw new InvalidDataException("Incomplete legacy transaction timing fields.");
        if (variable)
        {
            if (semantics.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(semantics.GetString()) || semantics.GetString()!.Length > 512 ||
                semantics.GetString()!.Any(char.IsControl))
                throw new InvalidDataException("Invalid legacy transaction timing semantics.");
            Match(signal.ValueKind == JsonValueKind.Null ? null : Text(root, "completionSignal", 128),
                "out_valid", "legacy transaction completion signal");
        }
        else if (semantics.ValueKind != JsonValueKind.Null || signal.ValueKind != JsonValueKind.Null)
            throw new InvalidDataException("Legacy transaction timing fields are only valid for the Transaction FSM profile.");
    }

    private static void Fields(JsonElement root, string[] fields, string? optionalField = null,
        string? secondOptional = null, string? thirdOptional = null, string? fourthOptional = null,
        string? fifthOptional = null, string? sixthOptional = null, string? seventhOptional = null)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected transition object.");
        HashSet<string> missing = new HashSet<string>(fields, StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
            if (!missing.Remove(property.Name) && property.Name != optionalField && property.Name != secondOptional &&
                property.Name != thirdOptional && property.Name != fourthOptional && property.Name != fifthOptional &&
                property.Name != sixthOptional && property.Name != seventhOptional)
                throw new InvalidDataException("Unknown or duplicate transition field.");
        if (missing.Count != 0) throw new InvalidDataException("Missing transition field.");
    }

    private static string Text(JsonElement root, string key, int limit)
    {
        string? value = root.GetProperty(key).GetString();
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl))
            throw new InvalidDataException("Invalid bounded transition text: " + key);
        return value;
    }
    private static string? NullableText(JsonElement root, string key, int limit) =>
        root.GetProperty(key).ValueKind == JsonValueKind.Null ? null : Text(root, key, limit);
    private static string Hash(JsonElement root, string key)
    {
        string value = Text(root, key, 64);
        if (!Digest(value)) throw new InvalidDataException("Invalid transition digest: " + key);
        return value;
    }
    private static string? NullableHash(JsonElement root, string key) =>
        root.GetProperty(key).ValueKind == JsonValueKind.Null ? null : Hash(root, key);
    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool OptionalDigest(string? value) => value is null || Digest(value);
    private static string Sha(ReadOnlySpan<byte> value) => Convert.ToHexStringLower(SHA256.HashData(value));
    private static void Match(string? actual, string? expected, string domain)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new InvalidDataException("Transition identity mismatch: " + domain);
    }
    private static void RequireFalse(JsonElement root, string key)
    {
        if (root.GetProperty(key).ValueKind != JsonValueKind.False)
            throw new InvalidDataException("Transition response attempted independent verification promotion.");
    }
}
