using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public enum StudioCSharpHlsTransitionProfile { ExplicitClocked, DirectPacked, BoundedRam, RetainedSchedule }
public enum StudioCSharpHlsTransitionPublicationStatus { Blocked, CandidateOnly }
public enum StudioCSharpHlsTransitionEvidenceStatus { StdoutOnly, ProvenancePinsMatched }
public enum StudioCSharpHlsTransitionRtlReport { NotRun, ManagedCandidateReported }

// Independent run-context pins, never derived from the untrusted stdout/provenance.
// CoreSnapshotSha256 is the Core semantic digest, not the HB snapshot digest.
public sealed record StudioCSharpHlsTransitionExpectedV1(
    StudioCSharpHlsTransitionProfile Profile, string RequestSha256, string CoreSnapshotSha256,
    string CompanionSha256, string ProducerImageSha256, string ProducerSourceSnapshotSha256,
    string? CaptureSha256, string? CaptureReceiptBytesSha256, string? PackedStateSelectionBytesSha256,
    bool ManagedRtlRequested,
    string? RetainedScheduleBytesSha256 = null, int ExpectedLatencyCycles = 1);

// This is a diagnostic observation, not a Studio producer receipt or a loaded
// publication. No path is opened, no artifact is admitted, no verification or
// execution mode is inferred. Even matched provenance cannot lift this gate.
public sealed record StudioCSharpHlsTransitionResultV1(
    StudioCSharpHlsTransitionProfile Profile, StudioCSharpHlsTransitionPublicationStatus PublicationStatus,
    StudioCSharpHlsTransitionEvidenceStatus EvidenceStatus, string StdoutBytesSha256,
    string RequestSha256, string CoreSnapshotSha256, string StudioSnapshotSha256,
    string HwirSha256, string ProvenanceSha256, string? ValidatorDigest,
    StudioCSharpHlsTransitionRtlReport ManagedRtl, string? RtlSha256,
    string? RetainedScheduleBytesSha256 = null, int? ReportedLatencyCycles = null, int? ReportedInitiationInterval = null)
{
    // Stdout carries no schema/profile, schedule or timing. Profile is the
    // requested form until independently pinned provenance has been matched.
    public bool ProfileProvenanceMatched => EvidenceStatus == StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched;
    public bool CanAdmitPublication => false;
    public bool IndependentlyVerified => false;
    public const string AdmissionBlocker = "Transition stdout lacks a versioned publication receipt, manifest byte pin and toolchain identity. Atomic publication/policy binding and artifact read-at-use are not established.";
}

// Mirrors the unversioned stdout emitted by Core PublishTransition at the
// reviewed upstream revision and the four versioned candidate provenance records.
// Legacy clocked/packed provenance and the new explicit-null schedule member
// are exact alternatives, not an open-ended field compatibility rule.
// Deliberately separate from CSharpHlsProducerReceiptReader (scalar v1).
public static class CSharpHlsTransitionResultReader
{
    public const int MaximumStdoutBytes = 512 * 1024;
    public const int MaximumProvenanceBytes = 512 * 1024;
    public const string ClockedSchema = "circuitweave.csharp-hls-transition-candidate/v1";
    public const string PackedSchema = "circuitweave.csharp-hls-packed-transition-candidate/v1";
    public const string ClockedProfile = "hwp-clocked-sync-enable-v1";
    public const string PackedProfile = "hwp-packed-transition-v1";
    public const string RamSchema = "circuitweave.csharp-hls-ram-candidate/v1";
    public const string RamProfile = "hwp-bounded-ram-1r1w-v1";
    public const string ScheduledSchema = "circuitweave.csharp-hls-scheduled-candidate/v1";
    public const string ScheduledProfile = "hwp-clocked-fixed-pipeline-v1";
    private const string ManagedEmitter = "managed-clocked-systemverilog/v1";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static StudioCSharpHlsTransitionResultV1 Read(
        int exitCode, ReadOnlySpan<byte> stdout, ReadOnlySpan<byte> provenance,
        StudioCSharpHlsTransitionExpectedV1 expected)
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
            Fields(root, ["status", "code", "publication", "studioSnapshot", "snapshotDigest", "hwirSha256",
                "requestSha256", "publicationStatus", "provenanceSha256", "rtlEmitted", "rtlSha256",
                "independentlyVerified"]);
            Match(Text(root, "status", 32), "CandidateOnly", "stdout status");
            Match(Text(root, "code", 32), "CWHLS0000", "stdout code");
            // Path is untrusted display metadata. Validate bounded text and discard;
            // it is never returned as an openable path or used as a loader input.
            _ = Text(root, "publication", 4096);
            RequireFalse(root, "independentlyVerified");
            string request = Hash(root, "requestSha256");
            string snapshot = Hash(root, "snapshotDigest");
            Match(request, expected.RequestSha256, "request");
            Match(snapshot, expected.CoreSnapshotSha256, "Core semantic snapshot");
            string studioSnapshot = Hash(root, "studioSnapshot");
            string hwir = Hash(root, "hwirSha256");
            string provenancePin = Hash(root, "provenanceSha256");
            var publication = Text(root, "publicationStatus", 32) switch
            {
                "Blocked" => StudioCSharpHlsTransitionPublicationStatus.Blocked,
                "CandidateOnly" => StudioCSharpHlsTransitionPublicationStatus.CandidateOnly,
                _ => throw new InvalidDataException("Unknown or promoted transition publication status.")
            };
            bool emitted = root.GetProperty("rtlEmitted").GetBoolean();
            string? rtl = NullableHash(root, "rtlSha256");
            if (emitted != (rtl is not null) || emitted != expected.ManagedRtlRequested)
                throw new InvalidDataException("Transition managed RTL report contradicts the request or pin.");
            var rtlReport = emitted ? StudioCSharpHlsTransitionRtlReport.ManagedCandidateReported
                : StudioCSharpHlsTransitionRtlReport.NotRun;

            string? validator = null, schedulePin = null;
            int? latency = null, initiationInterval = null;
            var evidence = StudioCSharpHlsTransitionEvidenceStatus.StdoutOnly;
            if (!provenance.IsEmpty)
            {
                byte[] evidenceBytes = Freeze(provenance, MaximumProvenanceBytes);
                Match(Sha(evidenceBytes), provenancePin, "provenance raw bytes");
                using JsonDocument provenanceDocument = Parse(evidenceBytes);
                JsonElement record = provenanceDocument.RootElement;
                string[] required = ["schema", "status", "requestSha256", "snapshotSha256", "captureSha256",
                    "companionSha256", "producerImageSha256", "producerSourceSnapshotSha256",
                    "captureReceiptSha256", "matchedPackedStateSha256", "profileId", "transition", "writes",
                    "latencyCycles", "initiationInterval", "hwirSha256", "validatorDigest",
                    "rtl", "rtlSha256", "emitter", "verification", "independentlyVerified"];
                bool scheduled = expected.Profile == StudioCSharpHlsTransitionProfile.RetainedSchedule;
                bool ram = expected.Profile == StudioCSharpHlsTransitionProfile.BoundedRam;
                bool hasScheduleField = record.ValueKind == JsonValueKind.Object &&
                    record.TryGetProperty("scheduleSha256", out _);
                // Only legacy clocked/packed may omit this field. Current Core
                // emits it for every profile; unscheduled forms must pin null.
                if (scheduled || ram || hasScheduleField)
                    Fields(record, [.. required, "scheduleSha256"]);
                else Fields(record, required);
                var (schema, profile) = expected.Profile switch
                {
                    StudioCSharpHlsTransitionProfile.ExplicitClocked => (ClockedSchema, ClockedProfile),
                    StudioCSharpHlsTransitionProfile.DirectPacked => (PackedSchema, PackedProfile),
                    StudioCSharpHlsTransitionProfile.BoundedRam => (RamSchema, RamProfile),
                    StudioCSharpHlsTransitionProfile.RetainedSchedule => (ScheduledSchema, ScheduledProfile),
                    _ => throw new InvalidDataException("Unknown expected transition profile.")
                };
                Match(Text(record, "schema", 96), schema, "provenance schema");
                Match(Text(record, "profileId", 96), profile, "transition profile");
                schedulePin = hasScheduleField ? NullableHash(record, "scheduleSha256") : null;
                Match(schedulePin, expected.RetainedScheduleBytesSha256, "retained schedule raw bytes");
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
                validator = Hash(record, "validatorDigest");
                Match(NullableHash(record, "rtlSha256"), rtl, "provenance RTL");
                Match(Text(record, "rtl", 32), emitted ? "CandidateOnly" : "NotRun", "managed RTL status");
                Match(NullableText(record, "emitter", 96), emitted ? ManagedEmitter : null, "managed emitter");
                Match(Text(record, "verification", 32), "NotRun", "verification");
                RequireFalse(record, "independentlyVerified");
                latency = record.GetProperty("latencyCycles").GetInt32();
                initiationInterval = record.GetProperty("initiationInterval").GetInt32();
                if (latency != expected.ExpectedLatencyCycles || initiationInterval != 1)
                    throw new InvalidDataException("Unexpected transition timing claim.");
                // No semantic interpretation. Current Core emits a null transition
                // and empty writes for a schedule, and an object with empty writes
                // for RAM. Neither may masquerade as an ordinary clocked equation.
                JsonElement writes = record.GetProperty("writes");
                if (record.GetProperty("transition").ValueKind != (scheduled ? JsonValueKind.Null : JsonValueKind.Object) ||
                    writes.ValueKind != JsonValueKind.Array ||
                    ((scheduled || ram) && writes.GetArrayLength() != 0))
                    throw new InvalidDataException("Malformed or mixed transition provenance containers.");
                evidence = StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched;
            }
            return new(expected.Profile, publication, evidence, Sha(stdoutBytes), request, snapshot,
                studioSnapshot, hwir, provenancePin, validator, rtlReport, rtl, schedulePin, latency, initiationInterval);
        }
        catch (JsonException ex) { throw new InvalidDataException("Malformed transition JSON.", ex); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("Malformed transition UTF-8.", ex); }
        catch (InvalidOperationException ex) { throw new InvalidDataException("Malformed transition JSON value.", ex); }
        catch (FormatException ex) { throw new InvalidDataException("Malformed transition numeric value.", ex); }
    }

    private static void ValidateExpected(StudioCSharpHlsTransitionExpectedV1 expected)
    {
        if (!Enum.IsDefined(expected.Profile) ||
            !Digest(expected.RequestSha256) || !Digest(expected.CoreSnapshotSha256) ||
            !Digest(expected.CompanionSha256) || !Digest(expected.ProducerImageSha256) ||
            !Digest(expected.ProducerSourceSnapshotSha256) ||
            !OptionalDigest(expected.CaptureSha256) || !OptionalDigest(expected.CaptureReceiptBytesSha256) ||
            !OptionalDigest(expected.PackedStateSelectionBytesSha256) ||
            (expected.CaptureReceiptBytesSha256 is not null && expected.CaptureSha256 is null) ||
            (expected.Profile != StudioCSharpHlsTransitionProfile.ExplicitClocked &&
                expected.PackedStateSelectionBytesSha256 is not null) ||
            !OptionalDigest(expected.RetainedScheduleBytesSha256) ||
            (expected.Profile == StudioCSharpHlsTransitionProfile.RetainedSchedule) !=
                (expected.RetainedScheduleBytesSha256 is not null) ||
            (expected.Profile == StudioCSharpHlsTransitionProfile.RetainedSchedule
                ? expected.ExpectedLatencyCycles is < 1 or > 64
                : expected.ExpectedLatencyCycles != 1))
            throw new InvalidDataException("Transition expected context is invalid.");
    }

    private static byte[] Freeze(ReadOnlySpan<byte> bytes, int limit)
    {
        if (bytes.Length < 1 || bytes.Length > limit)
            throw new InvalidDataException("Transition payload exceeds its fixed byte bound.");
        byte[] frozen = bytes.ToArray();
        _ = StrictUtf8.GetString(frozen);
        return frozen;
    }
    private static JsonDocument Parse(byte[] bytes) => JsonDocument.Parse(bytes,
        new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false,
            AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });

    private static void Fields(JsonElement root, string[] fields)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected transition object.");
        var missing = new HashSet<string>(fields, StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
            if (!missing.Remove(property.Name))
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
