using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamWritebackPhiTransfer(int ProducerPhase, int ConsumerPhase, int ArgumentOrdinal);

public enum StudioRamWritebackScheduleOutcome { FixedPlacementConflict, ResourceBound, RecurrenceBound, TimingBound, SearchExhausted }

public sealed record StudioRamWritebackScheduleRefusal(StudioRamWritebackScheduleOutcome Outcome,
    int InitiationInterval, int ResourceMinimumII, long? RecurrenceMinimumII)
{
    public static bool TryRead(JsonElement root, out StudioRamWritebackScheduleRefusal? refusal)
    {
        refusal = null;
        static bool Text(JsonElement obj, string name, string expected) =>
            obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.ValueEquals(expected);
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 9 ||
            !Text(root, "status", "Refused") || !Text(root, "code", "CWHLS2003") ||
            !Text(root, "publication", "NotRun") || !Text(root, "verification", "NotRun") ||
            !root.TryGetProperty("message", out JsonElement message) || message.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("reasonCode", out JsonElement reason) || reason.ValueKind != JsonValueKind.String ||
            !Enum.TryParse(reason.GetString(), out StudioRamWritebackScheduleOutcome outcome) ||
            !reason.ValueEquals(outcome.ToString()) || !Enum.IsDefined(outcome) ||
            !root.TryGetProperty("initiationInterval", out JsonElement interval) || interval.ValueKind != JsonValueKind.Number ||
            !interval.TryGetInt32(out int ii) || ii is < 1 or > 1024 ||
            !root.TryGetProperty("resourceMinimumII", out JsonElement resource) || resource.ValueKind != JsonValueKind.Number ||
            !resource.TryGetInt32(out int resourceMinimum) || resourceMinimum < 1 ||
            !root.TryGetProperty("recurrenceMinimumII", out JsonElement recurrence)) return false;

        long? recurrenceMinimum = null;
        if (recurrence.ValueKind != JsonValueKind.Null)
        {
            if (recurrence.ValueKind != JsonValueKind.Number || !recurrence.TryGetInt64(out long value) || value < 1)
                return false;
            recurrenceMinimum = value;
        }
        bool matches = outcome switch
        {
            StudioRamWritebackScheduleOutcome.RecurrenceBound => recurrenceMinimum is null || recurrenceMinimum > ii,
            StudioRamWritebackScheduleOutcome.ResourceBound => recurrenceMinimum <= ii && resourceMinimum > ii,
            _ => recurrenceMinimum <= ii && resourceMinimum <= ii
        };
        if (!matches) return false;
        refusal = new(outcome, ii, resourceMinimum, recurrenceMinimum);
        return true;
    }
}

public sealed record StudioRamWritebackPins(string RequestSha256, string SnapshotSha256,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string BirSha256,
    string ParentArchitectureSha256, string ParentCheckpointSha256, string ParentHwirSha256,
    string? CertificateSha256, string Stage)
{
    public IReadOnlySet<(int Bank, int Phase)>? BankImages { get; init; }
    public IReadOnlySet<(int Phase, int Order)>? BirOperations { get; init; }
    public IReadOnlyDictionary<string, string>? ParentLatchImages { get; init; }
    public ReadOnlyMemory<byte> ParentHwir { get; init; }
    public IReadOnlyList<StudioRamWritebackPhiTransfer>? HeaderFusionTransfers { get; init; }
    public string? ApprovedLoweredHwirSha256 { get; init; }
    public string? ApprovedMemoryMappingSha256 { get; init; }
    public IReadOnlyList<StudioRamWritebackAccessPin>? MemoryMappingAccesses { get; init; }
}

public sealed record StudioRamWritebackPlan(string BirSha256, string ParentArchitectureSha256,
    string ParentCheckpointSha256, string ParentHwirSha256, int LatchPhase, int HeaderPhase,
    string[] Registers, string Schema, int DelayEnabledEdges, string Forwarding);

public sealed record StudioRamWritebackAssignment(string OperationId, int StartCycle,
    string? ResourceId, int? ResourceInstance);
public sealed record StudioRamWritebackSchedule(string ProblemDigest, StudioRamWritebackAssignment[] Assignments);
public sealed record StudioRamWritebackCertificate(string PlanSha256, int InitiationInterval,
    StudioRamWritebackSchedule Schedule, int ResourceMinimumII, int RecurrenceMinimumII);

/// <summary>Candidate bytes and structural binding only. No publication or independent verification.</summary>
public sealed record StudioRamWritebackStage(Guid Invocation, string Stage, string RequestSha256,
    string SnapshotSha256, StudioRamWritebackPlan Plan, string PlanSha256,
    StudioRamWritebackCertificate Certificate, string CertificateSha256,
    string HwirSha256, byte[] Hwir, string? RtlSha256, byte[]? Rtl)
{
    public string Format { get; internal init; } = "ram-writeback-v1";
    public bool IsPartialHwir { get; internal init; }
    public StudioRamWritebackMemoryMapping? MemoryMapping { get; internal init; }
    public string? MemoryMappingSha256 { get; internal init; }
    public string? BackendDiagnostic { get; internal init; }
}

public static partial class CSharpHlsRamWritebackReader
{
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 20,
        AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed record Capabilities(string Schema, string ResultSchema, string Allocation, string TimeDomain,
        bool ExactHwirParent, string Loop, string ReplayPin, string[] StopAfter, string Publication, string Verification);
    private sealed record StageWire(string Schema, string Status, string Stage, Guid Invocation,
        string RequestSha256, string SnapshotSha256, string ProducerImageSha256,
        string ProducerSourceSnapshotSha256, StudioRamWritebackPlan Plan, string PlanSha256,
        StudioRamWritebackCertificate Certificate, string CertificateSha256, string HwirSha256,
        byte[] Hwir, string? RtlSha256, byte[]? Rtl, bool PartialHwir, JsonElement Diagnostics,
        string Publication, string Verification);

    public static void ReadSharedCapabilities(ReadOnlyMemory<byte> bytes) => ReadSharedCapabilities(bytes, false);

    public static void ReadSharedCapabilities(ReadOnlyMemory<byte> bytes, bool fullBir) =>
        ReadCapabilitiesCore(bytes, fullBir ? "v4" : "v3", "combinationalShared");

    public static void ReadDedicatedFullBirCapabilities(ReadOnlyMemory<byte> bytes) =>
        ReadCapabilitiesCore(bytes, "v5", "dedicated");

    public static void ReadHeaderFusionCapabilities(ReadOnlyMemory<byte> bytes) =>
        ReadCapabilitiesCore(bytes, "v6", "dedicated");

    public static void ReadSharedHeaderFusionCapabilities(ReadOnlyMemory<byte> bytes) =>
        ReadCapabilitiesCore(bytes, "v8", "combinationalShared");

    public static StudioRamWritebackStage ReadSharedHeaderFusionStage(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        return ReadStageCore(bytes, pins, true, allocation, fullBir: true, headerFusion: true,
            sharedFusion: true, token: token);
    }

    public static StudioRamWritebackStage? TryReadSharedHeaderFusionBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token) =>
        TryReadAllocationBackendFailure(bytes, pins, allocation, fullBir: true, dedicatedFullBir: false,
            token: token, headerFusion: true, sharedFusion: true);

    private static void ReadCapabilitiesCore(ReadOnlyMemory<byte> bytes, string version, string allocation)
    {
        if (bytes.Length is < 1 or > 4096) throw Invalid();
        Capabilities c = JsonSerializer.Deserialize<Capabilities>(bytes.Span, Wire) ?? throw Invalid();
        if (c.Schema != "circuitweave.ram-writeback-capabilities/" + version ||
            c.ResultSchema != "circuitweave.ram-writeback-stage-result/" + version || c.Allocation != allocation ||
            c.TimeDomain != "EnabledCycles" || !c.ExactHwirParent ||
            c.Loop != "single-deterministic-body-unconditional-latch" ||
            c.ReplayPin != "--writeback-certificate-sha256" ||
            c.StopAfter is null || !c.StopAfter.SequenceEqual(["hwir", "rtl"], StringComparer.Ordinal) ||
            c.Publication != "NotRun" || c.Verification != "NotRun") throw Invalid();
    }

    public static StudioRamWritebackStage ReadSharedStage(ReadOnlyMemory<byte> bytes, StudioRamWritebackPins pins,
        StudioRamAllocation allocation) => ReadSharedStage(bytes, pins, allocation, false);

    public static StudioRamWritebackStage ReadSharedStage(ReadOnlyMemory<byte> bytes, StudioRamWritebackPins pins,
        StudioRamAllocation allocation, bool fullBir) => ReadSharedStage(bytes, pins, allocation, fullBir, default);

    public static StudioRamWritebackStage ReadSharedStage(ReadOnlyMemory<byte> bytes, StudioRamWritebackPins pins,
        StudioRamAllocation allocation, bool fullBir, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        return ReadStageCore(bytes, pins, true, allocation, fullBir: fullBir, token: token);
    }

    public static StudioRamWritebackStage ReadDedicatedFullBirStage(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation) =>
        ReadDedicatedFullBirStage(bytes, pins, allocation, default);

    public static StudioRamWritebackStage ReadDedicatedFullBirStage(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        return ReadStageCore(bytes, pins, true, allocation, fullBir: true, dedicatedFullBir: true, token: token);
    }

    public static StudioRamWritebackStage ReadHeaderFusionStage(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation) =>
        ReadHeaderFusionStage(bytes, pins, allocation, default);

    public static StudioRamWritebackStage ReadHeaderFusionStage(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        return ReadStageCore(bytes, pins, true, allocation, fullBir: true, dedicatedFullBir: true,
            headerFusion: true, token: token);
    }

    public static StudioRamWritebackStage? TryReadHeaderFusionBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation) =>
        TryReadHeaderFusionBackendFailure(bytes, pins, allocation, default);

    public static StudioRamWritebackStage? TryReadHeaderFusionBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token) =>
        TryReadAllocationBackendFailure(bytes, pins, allocation, fullBir: true, dedicatedFullBir: true,
            token: token, headerFusion: true);

    // A failed RTL request may retain a certified HWIR candidate. It cannot
    // satisfy the normal stage reader or authorize publication.
    public static StudioRamWritebackStage? TryReadSharedBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation) =>
        TryReadSharedBackendFailure(bytes, pins, allocation, false);

    public static StudioRamWritebackStage? TryReadSharedBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, bool fullBir) =>
        TryReadSharedBackendFailure(bytes, pins, allocation, fullBir, default);

    public static StudioRamWritebackStage? TryReadSharedBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, bool fullBir, CancellationToken token) =>
        TryReadAllocationBackendFailure(bytes, pins, allocation, fullBir, dedicatedFullBir: false, token);

    public static StudioRamWritebackStage? TryReadDedicatedFullBirBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation) =>
        TryReadDedicatedFullBirBackendFailure(bytes, pins, allocation, default);

    public static StudioRamWritebackStage? TryReadDedicatedFullBirBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token) =>
        TryReadAllocationBackendFailure(bytes, pins, allocation, fullBir: true, dedicatedFullBir: true, token);

    private static StudioRamWritebackStage? TryReadAllocationBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, bool fullBir, bool dedicatedFullBir,
        CancellationToken token, bool headerFusion = false, bool memoryMapping = false, bool sharedFusion = false)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pins);
        ArgumentNullException.ThrowIfNull(allocation);
        if (bytes.Length is < 1 or > 8 * 1024 * 1024) return null;
        JsonDocument parsed;
        try { parsed = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 20 }); }
        catch (JsonException) { return null; }
        using JsonDocument doc = parsed;
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schema", out JsonElement schema) || schema.ValueKind != JsonValueKind.String ||
            schema.GetString() != "circuitweave.ram-writeback-stage-result/" + (sharedFusion && memoryMapping ? "v9" : sharedFusion ? "v8" : memoryMapping ? "v7" : headerFusion ? "v6" : dedicatedFullBir ? "v5" : fullBir ? "v4" : "v3") ||
            !root.TryGetProperty("status", out JsonElement status) || status.ValueKind != JsonValueKind.String ||
            status.GetString() != "BackendFailed") return null;
        if (pins.Stage != "Rtl") throw Invalid();
        return ReadStageCore(bytes, pins, true, allocation, backendFailure: true, fullBir: fullBir,
            dedicatedFullBir: dedicatedFullBir, headerFusion: headerFusion, token: token, memoryMapping: memoryMapping, sharedFusion: sharedFusion);
    }

    public static void ReadCapabilities(ReadOnlyMemory<byte> bytes) => ReadCapabilities(bytes, false);

    public static void ReadCapabilities(ReadOnlyMemory<byte> bytes, bool birBound) =>
        ReadCapabilitiesCore(bytes, birBound ? "v2" : "v1", "dedicated");

    // Pins must come from the frozen request, retained parent and independently approved replay certificate.
    public static StudioRamWritebackStage ReadStage(ReadOnlyMemory<byte> bytes, StudioRamWritebackPins pins) =>
        ReadStage(bytes, pins, false);

    public static StudioRamWritebackStage ReadStage(ReadOnlyMemory<byte> bytes, StudioRamWritebackPins pins, bool birBound) =>
        ReadStageCore(bytes, pins, birBound, null);

    private static StudioRamWritebackStage ReadStageCore(ReadOnlyMemory<byte> bytes, StudioRamWritebackPins pins,
        bool birBound, StudioRamAllocation? allocation, bool backendFailure = false, bool fullBir = false,
        bool dedicatedFullBir = false, bool headerFusion = false, CancellationToken token = default, bool memoryMapping = false,
        bool sharedFusion = false)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pins);
        if (bytes.Length is < 1 or > 8 * 1024 * 1024 ||
            !new[] { pins.RequestSha256, pins.SnapshotSha256, pins.ProducerImageSha256,
                pins.ProducerSourceSnapshotSha256, pins.BirSha256, pins.ParentArchitectureSha256,
                pins.ParentCheckpointSha256, pins.ParentHwirSha256 }.All(Digest) ||
            pins.CertificateSha256 is not null && !Digest(pins.CertificateSha256) ||
            pins.ApprovedMemoryMappingSha256 is { } approvedMapping &&
                (!memoryMapping || !Digest(approvedMapping) || pins.CertificateSha256 is null ||
                 !Digest(pins.ApprovedLoweredHwirSha256)) ||
            pins.Stage is not ("Hwir" or "Rtl")) throw Invalid();
        string selection = "dedicated";
        byte[]? mapping = null;
        string? mappingPin = null;
        StageWire s;
        if (allocation is not null)
        {
            // Validate and consume the same bounded JSON parse.
            JsonDocumentOptions options = new JsonDocumentOptions { MaxDepth = 20, AllowDuplicateProperties = false };
            using JsonDocument document = JsonDocument.Parse(bytes, options);
            if (document.RootElement.ValueKind != JsonValueKind.Object || JsonObject.Create(document.RootElement) is not { } node ||
                node["selection"] is not JsonValue selected || !selected.TryGetValue<string>(out string? selectedPolicy))
                throw Invalid();
            // Full BIR permits at most 1024 instructions, with at least two
            // distinct uses per combinational unit (including boundary uses).
            if (fullBir && (allocation.ControlPhases is not { Count: >= 2 and <= 32 } ||
                allocation.Units is not { Count: <= 512 } || allocation.Banks is not { Count: >= 1 and <= 4 }))
                throw Invalid();
            if (allocation.BirSha256 != pins.BirSha256 || (dedicatedFullBir
                ? selectedPolicy != "dedicated" || allocation.Opcode is not null || allocation.Units.Count != 0
                : string.IsNullOrEmpty(selectedPolicy) || selectedPolicy != allocation.Opcode ||
                  !CSharpHlsRamAllocationReader.SupportsPhysicalPolicy(selectedPolicy) ||
                  StudioRamStagedPolicy.Parse(selectedPolicy) is not null || selectedPolicy == "mul3" ||
                  allocation.Units.Count == 0 || allocation.Units.Any(u => u is null || u.Timing is not null || u.Uses is not { Count: > 0 })))
                throw Invalid();
            selection = selectedPolicy!;
            node.Remove("selection");
            if (memoryMapping)
            {
                if (!document.RootElement.TryGetProperty("memoryMapping", out JsonElement mappingJson) ||
                    mappingJson.ValueKind != JsonValueKind.Object ||
                    node["memoryMappingSha256"] is not JsonValue digest || !digest.TryGetValue(out mappingPin)) throw Invalid();
                if (pins.ApprovedMemoryMappingSha256 is { } expectedMapping && mappingPin != expectedMapping)
                    throw new InvalidDataException("Writeback differs from the approved memory mapping replay pin.");
                mapping = Encoding.UTF8.GetBytes(mappingJson.GetRawText());
                node.Remove("memoryMapping");
                node.Remove("memoryMappingSha256");
            }
            s = node.Deserialize<StageWire>(Wire) ?? throw Invalid();
        }
        else s = JsonSerializer.Deserialize<StageWire>(bytes.Span, Wire) ?? throw Invalid();
        StudioRamWritebackPlan? p = s.Plan;
        StudioRamWritebackCertificate? c = s.Certificate;
        string version = sharedFusion ? "v8" : headerFusion ? "v6" : dedicatedFullBir ? "v5" : fullBir ? "v4" : allocation is not null ? "v3" : birBound ? "v2" : "v1";
        string resultVersion = sharedFusion && memoryMapping ? "v9" : memoryMapping ? "v7" : version;
        if (s.Schema != "circuitweave.ram-writeback-stage-result/" + resultVersion ||
            s.Status != (backendFailure ? "BackendFailed" : "CandidateOnly") ||
            s.Stage != (backendFailure ? "Hwir" : pins.Stage) || s.Invocation == Guid.Empty || s.PartialHwir != backendFailure ||
            s.Publication != "NotRun" || s.Verification != "NotRun" ||
            s.RequestSha256 != pins.RequestSha256 || s.SnapshotSha256 != pins.SnapshotSha256 ||
            s.ProducerImageSha256 != pins.ProducerImageSha256 ||
            s.ProducerSourceSnapshotSha256 != pins.ProducerSourceSnapshotSha256 ||
            p is null || c is null || p.Schema != "circuitweave.ram-writeback/v1" ||
            p.BirSha256 != pins.BirSha256 || p.ParentArchitectureSha256 != pins.ParentArchitectureSha256 ||
            p.ParentCheckpointSha256 != pins.ParentCheckpointSha256 || p.ParentHwirSha256 != pins.ParentHwirSha256 ||
            p.DelayEnabledEdges != 1 || p.Forwarding != "PendingBankImage" ||
            p.LatchPhase < 1 || p.HeaderPhase < 1 || p.LatchPhase == p.HeaderPhase ||
            p.Registers is not { Length: > 0 and <= 256 } ||
            p.Registers.Any(r => string.IsNullOrEmpty(r) || r.Length > 64) ||
            p.Registers.Distinct(StringComparer.Ordinal).Count() != p.Registers.Length ||
            s.PlanSha256 != Hash("circuitweave.ram-writeback/v1", p) || c.PlanSha256 != s.PlanSha256 ||
            c.InitiationInterval is < 2 or > 1024 ||
            (birBound ? c.ResourceMinimumII < 1 || c.ResourceMinimumII > c.InitiationInterval :
                c.ResourceMinimumII != 1) || c.RecurrenceMinimumII != (fullBir ? c.InitiationInterval : 2) ||
            c.Schedule is null || !Digest(c.Schedule.ProblemDigest) ||
            c.Schedule.Assignments is not { Length: > 0 } ||
            c.Schedule.Assignments.Length > (allocation is not null ? 1024 : birBound ? 136 : 12) ||
            !(allocation is null ? MatchesPlacement(p, c, birBound) : fullBir
                ? MatchesFullBirPlacement(p, c, allocation, pins, token, headerFusion)
                : MatchesSharedPlacement(p, c, allocation, pins.BankImages)) ||
            !Digest(s.CertificateSha256) || pins.CertificateSha256 is not null && s.CertificateSha256 != pins.CertificateSha256 ||
            s.CertificateSha256 != Hash(
                "circuitweave.ram-writeback-certificate/" + version, new
                { s.RequestSha256, s.SnapshotSha256, Selection = selection, Certificate = c }) ||
            s.Hwir is not { Length: > 0 } || !Digest(s.HwirSha256) || Sha(s.Hwir) != s.HwirSha256 ||
            (!backendFailure && pins.Stage == "Rtl" ? s.Rtl is not { Length: > 0 } || !Digest(s.RtlSha256) || Sha(s.Rtl!) != s.RtlSha256
                : s.Rtl is not null || s.RtlSha256 is not null) ||
            (long)s.Hwir.Length + (s.Rtl?.Length ?? 0) > 5 * 1024 * 1024) throw Invalid();
        if (headerFusion && (pins.HeaderFusionTransfers is not { Count: <= 16384 } ||
            pins.HeaderFusionTransfers.Any(t => t is null || t.ProducerPhase < 1 || t.ConsumerPhase < 1 || t.ArgumentOrdinal < 0) ||
            pins.HeaderFusionTransfers.Distinct().Count() != pins.HeaderFusionTransfers.Count ||
            (pins.CertificateSha256 is null) != (pins.ApprovedLoweredHwirSha256 is null) ||
            pins.ApprovedLoweredHwirSha256 is not null && (!Digest(pins.ApprovedLoweredHwirSha256) ||
                pins.ApprovedLoweredHwirSha256 != s.HwirSha256) ||
            pins.Stage == "Rtl" && pins.CertificateSha256 is null))
            throw Invalid();
        if (sharedFusion && (allocation is null || allocation.Units.SelectMany(unit => unit.Uses)
            .Any(use => use.Phase == p.HeaderPhase) || pins.ParentHwir.IsEmpty ||
            (pins.CertificateSha256 is null) != (pins.ApprovedLoweredHwirSha256 is null))) throw Invalid();
        if ((dedicatedFullBir || sharedFusion) && (pins.ParentLatchImages is not { } expectedImages ||
            expectedImages.Count != p.Registers.Length || p.Registers.Any(id => !expectedImages.ContainsKey(id))))
            throw Invalid();
        token.ThrowIfCancellationRequested();
        if (birBound && !headerFusion && !MatchesBirBoundLowering(s.Hwir, p, dedicatedFullBir ? pins.ParentLatchImages : null, token))
            throw new InvalidDataException("Writeback HWIR differs from the certified capture and commit wiring.");
        // The live v4 host supplies the exact parent. Older callers of the
        // standalone shared reader can still inspect v4 structural receipts.
        if ((dedicatedFullBir || fullBir && !pins.ParentHwir.IsEmpty) && !MatchesParentRewrite(pins.ParentHwir, s.Hwir, p, token, headerFusion ? allocation : null, headerFusion ? pins.HeaderFusionTransfers : null, headerFusion ? pins.ParentLatchImages : null))
            throw new InvalidDataException("Writeback HWIR contains changes outside the certified parent rewrite.");
        token.ThrowIfCancellationRequested();
        StudioRamWritebackStage stage = new StudioRamWritebackStage(s.Invocation, s.Stage, s.RequestSha256, s.SnapshotSha256, p, s.PlanSha256,
            c, s.CertificateSha256, s.HwirSha256, s.Hwir, s.RtlSha256, s.Rtl)
        {
            Format = "ram-writeback-" + resultVersion, IsPartialHwir = backendFailure,
            BackendDiagnostic = backendFailure ? ReadBackendDiagnostic(s.Diagnostics) : null
        };
        return memoryMapping ? ReadMemoryMapping(stage, mapping!, mappingPin, pins.MemoryMappingAccesses,
            token, sharedFusion ? selection : null) : stage;
    }

    private static string? ReadBackendDiagnostic(JsonElement diagnostics)
    {
        if (diagnostics.ValueKind != JsonValueKind.Array || diagnostics.GetArrayLength() is < 1 or > 256)
            return null;
        JsonElement terminal = diagnostics[diagnostics.GetArrayLength() - 1];
        if (terminal.ValueKind != JsonValueKind.Object ||
            !terminal.TryGetProperty("code", out JsonElement code) || code.ValueKind != JsonValueKind.String ||
            !code.ValueEquals("HWI0304") || !terminal.TryGetProperty("message", out JsonElement message) ||
            message.ValueKind != JsonValueKind.String || message.GetString() is not { Length: > 0 } text)
            return null;
        const int maximumCharacters = 512;
        string excerpt = text.Length > maximumCharacters ? text[..maximumCharacters] : text;
        return "HWI0304 · " + string.Concat(excerpt.Select(c => char.IsControl(c) ? ' ' : c));
    }

    private static string Hash(string domain, object value) =>
        Sha(JsonSerializer.SerializeToUtf8Bytes(new { Contract = "cw/compiler-stage/v1", Domain = domain, Value = value }));
    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private static bool MatchesPlacement(StudioRamWritebackPlan plan, StudioRamWritebackCertificate certificate, bool birBound)
    {
        SortedSet<int> banks = new SortedSet<int>();
        foreach (string register in plan.Registers)
        {
            string[] parts = register.Split('_');
            if (parts.Length != 4 || parts[0] != "cw" || parts[1] != "mem" ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int bank) ||
                !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                bank < 0 || index < 0 || register != FormattableString.Invariant($"cw_mem_{bank}_{index}"))
                return false;
            banks.Add(bank);
            if (banks.Count > 4) return false;
        }
        StudioRamWritebackAssignment[] assignments = certificate.Schedule.Assignments;
        if (birBound)
        {
            Dictionary<string, StudioRamWritebackAssignment> pending = new Dictionary<string, StudioRamWritebackAssignment>(StringComparer.Ordinal);
            foreach (StudioRamWritebackAssignment? assignment in assignments)
                if (assignment is null || string.IsNullOrEmpty(assignment.OperationId) ||
                    !pending.TryAdd(assignment.OperationId, assignment)) return false;
            foreach (int bank in banks)
            {
                string b = bank.ToString(CultureInfo.InvariantCulture);
                if (!pending.Remove("capture:" + b, out StudioRamWritebackAssignment? capture) ||
                    !Matches(capture, "capture:" + b, certificate.InitiationInterval - 1, "capture:" + b) ||
                    !pending.Remove("commit:" + b, out StudioRamWritebackAssignment? commit) ||
                    !Matches(commit, "commit:" + b, certificate.InitiationInterval, "commit:" + b))
                    return false;
            }
            HashSet<(int Bank, int Cycle)> reads = new HashSet<(int Bank, int Cycle)>();
            foreach (StudioRamWritebackAssignment read in pending.Values)
            {
                string[] parts = read.OperationId.Split(':');
                if (parts.Length != 3 || parts[0] != "read" ||
                    !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int bank) || bank is < 0 or > 3 ||
                    !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int phase) || phase is < 1 or > 32 ||
                    read.OperationId != FormattableString.Invariant($"read:{bank}:{phase}") ||
                    read.ResourceId != FormattableString.Invariant($"read:{bank}") || read.ResourceInstance != 0 ||
                    read.StartCycle < 0 || read.StartCycle >= certificate.InitiationInterval ||
                    !reads.Add((bank, read.StartCycle))) return false;
            }
            return reads.GroupBy(read => read.Bank).Select(group => group.Count()).DefaultIfEmpty(1).Max() ==
                certificate.ResourceMinimumII && banks.All(bank => pending.TryGetValue(
                FormattableString.Invariant($"read:{bank}:{plan.LatchPhase}"), out StudioRamWritebackAssignment? read) &&
                read.StartCycle == certificate.InitiationInterval - 1);
        }
        if (assignments.Length != banks.Count * 3) return false;
        int i = 0;
        foreach (int bank in banks)
        {
            string b = bank.ToString(CultureInfo.InvariantCulture);
            if (!Matches(assignments[i++], "header:" + b, 0, "read:" + b) ||
                !Matches(assignments[i++], "capture:" + b, certificate.InitiationInterval - 1, "capture:" + b) ||
                !Matches(assignments[i++], "commit:" + b, certificate.InitiationInterval, "commit:" + b))
                return false;
        }
        return true;

        static bool Matches(StudioRamWritebackAssignment? a, string op, int cycle, string resource) =>
            a is not null && a.OperationId == op && a.StartCycle == cycle &&
            a.ResourceId == resource && a.ResourceInstance == 0;
    }
    private static bool MatchesFullBirPlacement(StudioRamWritebackPlan plan,
        StudioRamWritebackCertificate certificate, StudioRamAllocation allocation, StudioRamWritebackPins pins, CancellationToken token, bool headerFusion = false)
    {
        if (pins.BirOperations is not { Count: > 0 and <= 1024 } operations) return false;
        int phaseNumber = 0;
        foreach (StudioRamControlPhase? phase in allocation.ControlPhases)
            if (phase is null || phase.Phase != ++phaseNumber || string.IsNullOrEmpty(phase.Block)) return false;
        Dictionary<int, StudioRamControlPhase> phases = new Dictionary<int, StudioRamControlPhase>();
        Dictionary<string, StudioRamControlPhase> blocks = new Dictionary<string, StudioRamControlPhase>(StringComparer.Ordinal);
        foreach (StudioRamControlPhase? phase in allocation.ControlPhases)
            if (phase is null || !phases.TryAdd(phase.Phase, phase) || !blocks.TryAdd(phase.Block, phase)) return false;
        if (!phases.TryGetValue(plan.HeaderPhase, out StudioRamControlPhase? header) || header.TrueTarget is null ||
            header.FalseTarget is null || !phases.TryGetValue(plan.LatchPhase, out StudioRamControlPhase? latch) ||
            latch.TrueTarget != header.Block || latch.FalseTarget is not null) return false;
        Dictionary<int, int> offsets = new Dictionary<int, int> { [header.Phase] = 0 };
        string? current = header.TrueTarget;
        while (current != latch.Block)
        {
            if (current is null || !blocks.TryGetValue(current, out StudioRamControlPhase? phase) || phase.FalseTarget is not null ||
                !offsets.TryAdd(phase.Phase, offsets.Count)) return false;
            current = phase.TrueTarget;
        }
        if (!offsets.TryAdd(latch.Phase, offsets.Count) ||
            offsets.Count != certificate.InitiationInterval + (headerFusion ? 1 : 0) ||
            !blocks.TryGetValue(header.FalseTarget, out StudioRamControlPhase? exit) || offsets.ContainsKey(exit.Phase) ||
            operations.Any(op => op.Order < 0 || !offsets.ContainsKey(op.Phase))) return false;

        int Cycle(int offset) => headerFusion ? (offset + certificate.InitiationInterval - 1) % certificate.InitiationInterval : offset;
        // Boundary uses belong to the parent datapath. Only periodic uses must
        // also name an operation in the retained loop inventory.
        HashSet<string> results = new(StringComparer.Ordinal);
        HashSet<string> originals = new(StringComparer.Ordinal);
        bool combined = allocation.Opcode == "add,mul" || StudioRamChannelCapacity.Parse(allocation.Opcode) is not null;
        foreach (StudioRamSharedUnit unit in allocation.Units)
        {
            token.ThrowIfCancellationRequested();
            if (unit.Width is < 1 or > 64 || unit.Uses.Count < 2 || unit.Uses.Count > phases.Count ||
                (combined ? unit.Opcode is not ("add" or "mul") :
                    unit.Opcode is not null && unit.Opcode != allocation.Opcode)) return false;
            int previous = 0;
            foreach (StudioRamUnitUse? use in unit.Uses)
            {
                if (use is null || use.Phase <= previous || !phases.ContainsKey(use.Phase) ||
                    use.IssueOffset != 0 || use.ReadyAfter is not null ||
                    string.IsNullOrEmpty(use.Result) || string.IsNullOrEmpty(use.Left) || string.IsNullOrEmpty(use.Right) ||
                    results.Count >= 1024 || !results.Add(use.Result) ||
                    use.OriginalNode is not { Length: > 0 and <= 32 } original || !originals.Add(original))
                    return false;
                string prefix = FormattableString.Invariant($"cw_alloc_{use.Phase}_");
                if (!original.StartsWith(prefix, StringComparison.Ordinal) ||
                    !int.TryParse(original.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int order) ||
                    original != FormattableString.Invariant($"cw_alloc_{use.Phase}_{order}") ||
                    offsets.ContainsKey(use.Phase) && !operations.Contains((use.Phase, order)))
                    return false;
                previous = use.Phase;
            }
        }
        StudioRamWritebackAssignment[] expected = offsets.OrderBy(pair => pair.Value)
            .Select(pair => new StudioRamWritebackAssignment(FormattableString.Invariant($"phase:{pair.Key}"),
                Cycle(pair.Value), null, null))
            .Concat(operations.OrderBy(operation => offsets[operation.Phase]).ThenBy(operation => operation.Order)
                .Select(operation => new StudioRamWritebackAssignment(
                    FormattableString.Invariant($"bir:{operation.Phase}:{operation.Order}"),
                    Cycle(offsets[operation.Phase]), null, null))).ToArray();
        StudioRamWritebackAssignment[] assignments = certificate.Schedule.Assignments;
        int sharedCount = assignments.Length - expected.Length;
        if (sharedCount <= 0 || !assignments.AsSpan(sharedCount).SequenceEqual(expected)) return false;
        StudioRamWritebackCertificate sharedCertificate = certificate with
        {
            Schedule = certificate.Schedule with { Assignments = assignments[..sharedCount] }
        };
        return MatchesSharedPlacement(plan, sharedCertificate, allocation, pins.BankImages, requireCanonicalOrder: true,
            headerFusion: headerFusion, hasParentHwir: !pins.ParentHwir.IsEmpty);
    }

    private static bool MatchesSharedPlacement(StudioRamWritebackPlan plan,
        StudioRamWritebackCertificate certificate, StudioRamAllocation allocation,
        IReadOnlySet<(int Bank, int Phase)>? expectedImages, bool requireCanonicalOrder = false, bool headerFusion = false,
        bool hasParentHwir = false)
    {
        Dictionary<int, StudioRamControlPhase> phases = new Dictionary<int, StudioRamControlPhase>();
        Dictionary<string, StudioRamControlPhase> blocks = new Dictionary<string, StudioRamControlPhase>(StringComparer.Ordinal);
        foreach (StudioRamControlPhase? phase in allocation.ControlPhases)
            if (phase is null || !phases.TryAdd(phase.Phase, phase) || !blocks.TryAdd(phase.Block, phase)) return false;
        if (!phases.TryGetValue(plan.HeaderPhase, out StudioRamControlPhase? header) || header.TrueTarget is null ||
            header.FalseTarget is null || !phases.TryGetValue(plan.LatchPhase, out StudioRamControlPhase? latch) ||
            latch.TrueTarget != header.Block || latch.FalseTarget is not null) return false;
        Dictionary<int, int> offsets = new Dictionary<int, int> { [header.Phase] = 0 };
        string? current = header.TrueTarget;
        while (current != latch.Block)
        {
            if (current is null || !blocks.TryGetValue(current, out StudioRamControlPhase? phase) || phase.FalseTarget is not null ||
                !offsets.TryAdd(phase.Phase, offsets.Count)) return false;
            current = phase.TrueTarget;
        }
        if (!offsets.TryAdd(latch.Phase, offsets.Count) ||
            offsets.Count != certificate.InitiationInterval + (headerFusion ? 1 : 0) ||
            !blocks.TryGetValue(header.FalseTarget, out StudioRamControlPhase? exit) || offsets.ContainsKey(exit.Phase)) return false;

        int Cycle(int offset) => headerFusion ? (offset + certificate.InitiationInterval - 1) % certificate.InitiationInterval : offset;
        HashSet<int> banks = new HashSet<int>();
        foreach (string register in plan.Registers)
        {
            if (register is null) return false;
            string[] parts = register.Split('_');
            if (parts.Length != 4 || parts[0] != "cw" || parts[1] != "mem" ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int bank) ||
                !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                bank < 0 || bank >= allocation.Banks.Count || index < 0 ||
                index >= allocation.Banks[bank].Elements ||
                register != FormattableString.Invariant($"cw_mem_{bank}_{index}")) return false;
            banks.Add(bank);
        }
        if (banks.Count > 4) return false;
        Dictionary<string, StudioRamWritebackAssignment> pending = new Dictionary<string, StudioRamWritebackAssignment>(StringComparer.Ordinal);
        foreach (StudioRamWritebackAssignment? a in certificate.Schedule.Assignments)
            if (a is null || string.IsNullOrEmpty(a.OperationId) || !pending.TryAdd(a.OperationId, a)) return false;
        int ii = certificate.InitiationInterval;
        foreach (int bank in banks)
        {
            string b = bank.ToString(CultureInfo.InvariantCulture);
            if (!Take("capture:" + b, ii - 1, "capture:" + b, 0) ||
                !Take("commit:" + b, ii, "commit:" + b, 0)) return false;
        }
        IEnumerable<IGrouping<(string? Opcode, int Width, bool Signed), StudioRamSharedUnit>> groups = allocation.Units.GroupBy(u => (Opcode: u.Opcode ?? allocation.Opcode, u.Width, u.Signed));
        Dictionary<string, (string Resource, int Lane)> lanes = new Dictionary<string, (string Resource, int Lane)>(StringComparer.Ordinal);
        foreach (IGrouping<(string? Opcode, int Width, bool Signed), StudioRamSharedUnit> group in groups)
        {
            if (string.IsNullOrEmpty(group.Key.Opcode)) return false;
            string resource = FormattableString.Invariant($"{group.Key.Opcode}/{group.Key.Width}/{(group.Key.Signed ? "s" : "u")}");
            int lane = 0;
            foreach (StudioRamSharedUnit? unit in group)
                if (string.IsNullOrEmpty(unit.Id) || !lanes.TryAdd(unit.Id, (resource, lane++))) return false;
        }
        int issue = 0, periodic = 0;
        List<string>? periodicIssues = requireCanonicalOrder ? new List<string>() : null;
        foreach (StudioRamSharedUnit unit in allocation.Units)
            foreach (StudioRamUnitUse? use in unit.Uses)
            {
                string id = FormattableString.Invariant($"fu:{issue++}");
                if (use is null || use.IssueOffset != 0 || !phases.ContainsKey(use.Phase)) return false;
                if (!offsets.TryGetValue(use.Phase, out int offset)) continue;
                (string Resource, int Lane) lane = lanes[unit.Id];
                if (!Take(id, Cycle(offset), lane.Resource, lane.Lane)) return false;
                periodicIssues?.Add(id);
                periodic++;
            }
        if (periodic == 0 && allocation.Units.Count != 0)
        {
            // Only full BIR also checks the unchanged parent datapath. The two
            // boundary phases consume no slots in the repeating calendar.
            if (!requireCanonicalOrder || !hasParentHwir || phases.Count != offsets.Count + 2 ||
                exit.TrueTarget is not null || exit.FalseTarget is not null ||
                !phases.TryGetValue(1, out var entry) || offsets.ContainsKey(entry.Phase) ||
                entry.Phase == exit.Phase || entry.TrueTarget != header.Block || entry.FalseTarget is not null ||
                allocation.Units.Any(unit => unit.Uses.Count != 2 || unit.Uses[0].Phase != entry.Phase ||
                    unit.Uses[1].Phase != exit.Phase || unit.Uses.Any(use => use.ReadyAfter is not null)))
                return false;
        }
        HashSet<(string Resource, int Lane, int Cycle)> occupied = new HashSet<(string Resource, int Lane, int Cycle)>();
        Dictionary<string, int> demand = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (StudioRamWritebackAssignment a in certificate.Schedule.Assignments)
        {
            if (a.ResourceId is null || a.ResourceInstance is not int lane || a.StartCycle < 0 || a.StartCycle > ii ||
                !occupied.Add((a.ResourceId, lane, a.StartCycle % ii))) return false;
            demand[a.ResourceId] = demand.GetValueOrDefault(a.ResourceId) + 1;
        }
        // Remaining entries must be bank images at the actual phase offset.
        HashSet<(int Bank, int Phase)> reads = new HashSet<(int Bank, int Phase)>();
        foreach (StudioRamWritebackAssignment read in pending.Values)
        {
            string[] parts = read.OperationId.Split(':');
            if (parts.Length != 3 || parts[0] != "read" ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int bank) ||
                bank < 0 || bank >= allocation.Banks.Count || bank > 3 ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int phase) ||
                read.OperationId != FormattableString.Invariant($"read:{bank}:{phase}") ||
                read.ResourceId != FormattableString.Invariant($"read:{bank}") || read.ResourceInstance != 0 ||
                !offsets.TryGetValue(phase, out int offset) || headerFusion && phase == plan.HeaderPhase || read.StartCycle != Cycle(offset) ||
                !reads.Add((bank, phase))) return false;
        }
        if (banks.Any(bank => !reads.Contains((bank, plan.LatchPhase))) ||
            expectedImages is null ||
                (expectedImages.Count < 1 || expectedImages.Count > (headerFusion ? 1024 : 128) ||
                 expectedImages.Any(image => image.Bank < 0 || image.Bank >= allocation.Banks.Count ||
                     !phases.ContainsKey(image.Phase) || headerFusion && image.Phase == plan.HeaderPhase) ||
                 !reads.SetEquals(expectedImages.Where(image => offsets.ContainsKey(image.Phase)))))
            return false;
        if (periodicIssues is not null)
        {
            List<string> bankOperations = new List<string>();
            for (int bank = 0; bank < allocation.Banks.Count; bank++)
            {
                foreach ((int _, int phase) in reads.Where(row => row.Bank == bank).OrderBy(row => offsets[row.Phase]))
                    bankOperations.Add(FormattableString.Invariant($"read:{bank}:{phase}"));
                if (!banks.Contains(bank)) continue;
                bankOperations.Add(FormattableString.Invariant($"capture:{bank}"));
                bankOperations.Add(FormattableString.Invariant($"commit:{bank}"));
            }
            if (!certificate.Schedule.Assignments.Select(assignment => assignment.OperationId)
                .SequenceEqual(bankOperations.Concat(periodicIssues), StringComparer.Ordinal)) return false;
        }
        int minimum = 1;
        Dictionary<string, int> capacities = allocation.Units.GroupBy(u => (Opcode: u.Opcode ?? allocation.Opcode, u.Width, u.Signed))
            .ToDictionary(g => FormattableString.Invariant($"{g.Key.Opcode}/{g.Key.Width}/{(g.Key.Signed ? "s" : "u")}"),
                g => g.Count(), StringComparer.Ordinal);
        foreach ((string? resource, int count) in demand)
        {
            int capacity = capacities.GetValueOrDefault(resource, 1);
            minimum = Math.Max(minimum, (count + capacity - 1) / capacity);
        }
        return minimum == certificate.ResourceMinimumII;

        bool Take(string id, int cycle, string resource, int lane)
        {
            return pending.Remove(id, out StudioRamWritebackAssignment? a) && a.StartCycle == cycle &&
                a.ResourceId == resource && a.ResourceInstance == lane;
        }
    }

    private static bool MatchesParentRewrite(ReadOnlyMemory<byte> parentHwir, byte[] loweredHwir,
        StudioRamWritebackPlan plan, CancellationToken token, StudioRamAllocation? allocation = null,
        IReadOnlyList<StudioRamWritebackPhiTransfer>? transfers = null,
        IReadOnlyDictionary<string, string>? parentLatchImages = null)
    {
        token.ThrowIfCancellationRequested();
        if (parentHwir.Length is < 1 or > 8 * 1024 * 1024)
            return false;
        byte[] parentBytes = parentHwir.ToArray();
        if (Sha(parentBytes) != plan.ParentHwirSha256)
            return false;
        JsonDocumentOptions options = new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false };
        JsonObject parent = JsonNode.Parse(parentBytes, documentOptions: options)?.AsObject() ?? throw Invalid();
        JsonObject lowered = JsonNode.Parse(loweredHwir, documentOptions: options)?.AsObject() ?? throw Invalid();
        if (parent["modules"] is not JsonArray { Count: 1 } parentModules ||
            lowered["modules"] is not JsonArray { Count: 1 } loweredModules ||
            parentModules[0] is not JsonObject parentModule || loweredModules[0] is not JsonObject loweredModule ||
            parentModule["nodes"] is not JsonArray parentNodes || loweredModule["nodes"] is not JsonArray loweredNodes ||
            parentNodes.Count > 4096 || loweredNodes.Count > 4096)
            return false;

        HashSet<string> targets = plan.Registers.ToHashSet(StringComparer.Ordinal);
        string Read(string id) => targets.Contains(id) ? "cw_wb_visible_" + id : id;
        string latch = FormattableString.Invariant($"cw_pc_{plan.LatchPhase}");
        const string pending = "cw_wb_pending";
        SortedDictionary<string, JsonObject> expected = new SortedDictionary<string, JsonObject>(StringComparer.Ordinal);
        void Add(JsonObject node) => expected.Add(node["id"]!.GetValue<string>(), node);
        foreach (JsonNode? item in parentNodes)
        {
            token.ThrowIfCancellationRequested();
            JsonObject node = item?.DeepClone().AsObject() ?? throw Invalid();
            string id = node["id"]!.GetValue<string>();
            string kind = node["kind"]!.GetValue<string>();
            if (id == latch && kind == "register")
                Add(Register(node, pending, latch));
            if (targets.Contains(id))
            {
                if (kind != "register" || allocation is not null &&
                    (parentLatchImages is null || !parentLatchImages.TryGetValue(id, out string? image) ||
                     image != node["nextValue"]?.GetValue<string>())) return false;
                string data = "cw_wb_data_" + id, capture = "cw_wb_capture_" + id, commit = "cw_wb_commit_" + id;
                Add(Register(node, data, capture));
                Add(Mux(capture, latch, node["nextValue"]!.GetValue<string>(), data, node["type"]));
                Add(Mux(Read(id), pending, data, id, node["type"]));
                Add(Mux(commit, pending, data, id, node["type"]));
                node["nextValue"] = commit;
            }
            else
            {
                switch (kind)
                {
                    case "op":
                        JsonArray operands = node["operands"]!.AsArray();
                        for (int i = 0; i < operands.Count; i++)
                            operands[i] = Read(operands[i]!.GetValue<string>());
                        break;
                    case "mux":
                        Rewrite("condition");
                        Rewrite("whenTrue");
                        Rewrite("whenFalse");
                        break;
                    case "register":
                        Rewrite("nextValue");
                        break;
                    case "romRead":
                        Rewrite("address");
                        break;
                    case "drive" when !targets.Contains(node["value"]!.GetValue<string>()):
                    case "const":
                        break;
                    default:
                        return false;
                }
            }
            Add(node);

            void Rewrite(string name) => node[name] = Read(node[name]!.GetValue<string>());
        }
        parentModule["nodes"] = new JsonArray(expected.Values.ToArray());
        parent["evidence"] = new JsonArray();
        return allocation is not null
            ? transfers is not null && StudioRamFoldedWritebackRewrite.Matches(parent, lowered, plan, allocation, transfers, token)
            : JsonNode.DeepEquals(parent, lowered);

        static JsonObject Register(JsonObject source, string id, string next)
        {
            JsonObject copy = source.DeepClone().AsObject();
            copy["id"] = id;
            copy["nextValue"] = next;
            return copy;
        }

        static JsonObject Mux(string id, string condition, string yes, string no, JsonNode? type) => new()
        {
            ["kind"] = "mux", ["id"] = id, ["condition"] = condition, ["whenTrue"] = yes, ["whenFalse"] = no,
            ["resultType"] = type?.DeepClone(), ["origin"] = null
        };
    }

    private static bool MatchesBirBoundLowering(byte[] hwir, StudioRamWritebackPlan plan,
        IReadOnlyDictionary<string, string>? parentLatchImages, CancellationToken token)
    {
        using JsonDocument document = JsonDocument.Parse(hwir, new JsonDocumentOptions
            { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
        if (Text(root, "schemaVersion") != "hwir/v0.1" ||
            !root.TryGetProperty("modules", out JsonElement modules) ||
            modules.ValueKind != JsonValueKind.Array || modules.GetArrayLength() != 1 ||
            modules[0].ValueKind != JsonValueKind.Object ||
            !modules[0].TryGetProperty("nodes", out JsonElement moduleNodes) || moduleNodes.ValueKind != JsonValueKind.Array)
            return false;
        Dictionary<string, JsonElement> nodes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonElement node in moduleNodes.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (Text(node, "id") is not { } id || !nodes.TryAdd(id, node)) return false;
        }

        const string pendingId = "cw_wb_pending";
        string latchId = FormattableString.Invariant($"cw_pc_{plan.LatchPhase}");
        JsonElement pending = nodes.GetValueOrDefault(pendingId);
        JsonElement latch = nodes.GetValueOrDefault(latchId);
        JsonElement header = nodes.GetValueOrDefault(FormattableString.Invariant($"cw_pc_{plan.HeaderPhase}"));
        if (!SameRegisterControl(pending, latch) || Text(pending, "nextValue") != latchId ||
            Text(latch, "clock") is not { Length: > 0 } || Text(latch, "enable") is not { Length: > 0 } ||
            Text(latch, "enablePolicy") != "ResetDominatesHold" ||
            !latch.TryGetProperty("reset", out JsonElement latchReset) ||
            Text(latchReset, "kind") != "Synchronous" || Text(latchReset, "polarity") != "ActiveHigh" ||
            Text(latchReset, "signal") is not { Length: > 0 } || Text(latchReset, "value") != "0" ||
            Text(header, "kind") != "register" || !SameTransactionControl(header) ||
            !SameField(pending, latch, "reset"))
            return false;

        foreach (string bankRegister in plan.Registers)
        {
            string dataId = "cw_wb_data_" + bankRegister;
            string captureId = "cw_wb_capture_" + bankRegister;
            string visibleId = "cw_wb_visible_" + bankRegister;
            string commitId = "cw_wb_commit_" + bankRegister;
            JsonElement bank = nodes.GetValueOrDefault(bankRegister);
            JsonElement data = nodes.GetValueOrDefault(dataId);
            JsonElement capture = nodes.GetValueOrDefault(captureId);
            JsonElement visible = nodes.GetValueOrDefault(visibleId);
            JsonElement commit = nodes.GetValueOrDefault(commitId);
            if (!SameRegisterControl(bank, data) || !SameField(bank, data, "reset") ||
                !SameTransactionControl(bank) ||
                Text(data, "nextValue") != captureId || Text(bank, "nextValue") != commitId ||
                Text(capture, "whenTrue") is not { } latchImage ||
                parentLatchImages is not null && latchImage != parentLatchImages[bankRegister] ||
                !IsMux(capture, latchId, latchImage, dataId) ||
                !IsMux(nodes.GetValueOrDefault(latchImage), latchId, null, visibleId) ||
                !IsMux(visible, pendingId, dataId, bankRegister) || !IsMux(commit, pendingId, dataId, bankRegister) ||
                !SameField(bank, capture, "type", "resultType") || !SameField(bank, visible, "type", "resultType") ||
                !SameField(bank, commit, "type", "resultType"))
                return false;
        }
        return nodes.Keys.Count(id => id.StartsWith("cw_wb_", StringComparison.Ordinal)) == 1 + 4 * plan.Registers.Length;

        bool SameTransactionControl(JsonElement register) =>
            SameField(register, latch, "clock") && SameField(register, latch, "enable") &&
            SameField(register, latch, "enablePolicy") && register.TryGetProperty("reset", out JsonElement reset) &&
            SameField(reset, latchReset, "signal") && SameField(reset, latchReset, "kind") &&
            SameField(reset, latchReset, "polarity");

        static string? Text(JsonElement node, string key) =>
            node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out JsonElement value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        static bool SameField(JsonElement first, JsonElement second, string key, string? otherKey = null) =>
            first.ValueKind == JsonValueKind.Object && second.ValueKind == JsonValueKind.Object &&
            first.TryGetProperty(key, out JsonElement left) && second.TryGetProperty(otherKey ?? key, out JsonElement right) &&
            JsonElement.DeepEquals(left, right);
        static bool SameRegisterControl(JsonElement first, JsonElement second) =>
            Text(first, "kind") == "register" && Text(second, "kind") == "register" &&
            SameField(first, second, "type") && SameField(first, second, "clock") &&
            SameField(first, second, "enable") && SameField(first, second, "enablePolicy");
        static bool IsMux(JsonElement node, string condition, string? whenTrue, string whenFalse) =>
            Text(node, "kind") == "mux" && Text(node, "condition") == condition &&
            Text(node, "whenFalse") == whenFalse && (whenTrue is null || Text(node, "whenTrue") == whenTrue);
    }

    private static InvalidDataException Invalid() => new("Unsupported or mismatched RAM writeback receipt.");
}
