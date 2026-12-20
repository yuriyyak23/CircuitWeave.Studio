using System.Security.Cryptography;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamWritebackPins(string RequestSha256, string SnapshotSha256,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string BirSha256,
    string ParentArchitectureSha256, string ParentCheckpointSha256, string ParentHwirSha256,
    string? CertificateSha256, string Stage)
{
    public IReadOnlySet<(int Bank, int Phase)>? BankImages { get; init; }
    public IReadOnlySet<(int Phase, int Order)>? BirOperations { get; init; }
    public IReadOnlyDictionary<string, string>? ParentLatchImages { get; init; }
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
}

public static class CSharpHlsRamWritebackReader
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

    private static void ReadCapabilitiesCore(ReadOnlyMemory<byte> bytes, string version, string allocation)
    {
        if (bytes.Length is < 1 or > 4096) throw Invalid();
        var c = JsonSerializer.Deserialize<Capabilities>(bytes.Span, Wire) ?? throw Invalid();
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
        StudioRamAllocation allocation, bool fullBir)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        return ReadStageCore(bytes, pins, true, allocation, fullBir: fullBir);
    }

    public static StudioRamWritebackStage ReadDedicatedFullBirStage(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        return ReadStageCore(bytes, pins, true, allocation, fullBir: true, dedicatedFullBir: true);
    }

    // A failed RTL request may retain a certified HWIR candidate. It cannot
    // satisfy the normal stage reader or authorize publication.
    public static StudioRamWritebackStage? TryReadSharedBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation) =>
        TryReadSharedBackendFailure(bytes, pins, allocation, false);

    public static StudioRamWritebackStage? TryReadSharedBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, bool fullBir) =>
        TryReadAllocationBackendFailure(bytes, pins, allocation, fullBir, dedicatedFullBir: false);

    public static StudioRamWritebackStage? TryReadDedicatedFullBirBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation) =>
        TryReadAllocationBackendFailure(bytes, pins, allocation, fullBir: true, dedicatedFullBir: true);

    private static StudioRamWritebackStage? TryReadAllocationBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, bool fullBir, bool dedicatedFullBir)
    {
        ArgumentNullException.ThrowIfNull(pins);
        ArgumentNullException.ThrowIfNull(allocation);
        if (bytes.Length is < 1 or > 8 * 1024 * 1024) return null;
        JsonDocument parsed;
        try { parsed = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 20 }); }
        catch (JsonException) { return null; }
        using var doc = parsed;
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.String ||
            schema.GetString() != "circuitweave.ram-writeback-stage-result/" + (dedicatedFullBir ? "v5" : fullBir ? "v4" : "v3") ||
            !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String ||
            status.GetString() != "BackendFailed") return null;
        if (pins.Stage != "Rtl") throw Invalid();
        return ReadStageCore(bytes, pins, true, allocation, backendFailure: true, fullBir: fullBir,
            dedicatedFullBir: dedicatedFullBir);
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
        bool dedicatedFullBir = false)
    {
        ArgumentNullException.ThrowIfNull(pins);
        if (bytes.Length is < 1 or > 8 * 1024 * 1024 ||
            !new[] { pins.RequestSha256, pins.SnapshotSha256, pins.ProducerImageSha256,
                pins.ProducerSourceSnapshotSha256, pins.BirSha256, pins.ParentArchitectureSha256,
                pins.ParentCheckpointSha256, pins.ParentHwirSha256 }.All(Digest) ||
            pins.CertificateSha256 is not null && !Digest(pins.CertificateSha256) ||
            pins.Stage is not ("Hwir" or "Rtl")) throw Invalid();
        string selection = "dedicated";
        StageWire s;
        if (allocation is not null)
        {
            // Validate duplicate names before removing the allocation selection member.
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 20, AllowDuplicateProperties = false });
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("selection", out var selected) ||
                selected.ValueKind != JsonValueKind.String)
                throw Invalid();
            string? selectedPolicy = selected.GetString();
            if (allocation.BirSha256 != pins.BirSha256 || (dedicatedFullBir
                ? selectedPolicy != "dedicated" || allocation.Opcode is not null || allocation.Units.Count != 0
                : string.IsNullOrEmpty(selectedPolicy) || selectedPolicy != allocation.Opcode ||
                  !CSharpHlsRamAllocationReader.SupportsPhysicalPolicy(selectedPolicy) ||
                  StudioRamStagedPolicy.Parse(selectedPolicy) is not null || selectedPolicy == "mul3" ||
                  allocation.Units.Count == 0 || allocation.Units.Any(u => u is null || u.Timing is not null || u.Uses.Count == 0)))
                throw Invalid();
            selection = selectedPolicy!;
            var node = System.Text.Json.Nodes.JsonNode.Parse(bytes.Span)!.AsObject();
            node.Remove("selection");
            s = node.Deserialize<StageWire>(Wire) ?? throw Invalid();
        }
        else s = JsonSerializer.Deserialize<StageWire>(bytes.Span, Wire) ?? throw Invalid();
        var p = s.Plan;
        var c = s.Certificate;
        string version = dedicatedFullBir ? "v5" : fullBir ? "v4" : allocation is not null ? "v3" : birBound ? "v2" : "v1";
        if (s.Schema != "circuitweave.ram-writeback-stage-result/" + version ||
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
                ? MatchesFullBirPlacement(p, c, allocation, pins)
                : MatchesSharedPlacement(p, c, allocation, pins.BankImages)) ||
            !Digest(s.CertificateSha256) || pins.CertificateSha256 is not null && s.CertificateSha256 != pins.CertificateSha256 ||
            s.CertificateSha256 != Hash(
                "circuitweave.ram-writeback-certificate/" + version, new
                { s.RequestSha256, s.SnapshotSha256, Selection = selection, Certificate = c }) ||
            s.Hwir is not { Length: > 0 } || !Digest(s.HwirSha256) || Sha(s.Hwir) != s.HwirSha256 ||
            (!backendFailure && pins.Stage == "Rtl" ? s.Rtl is not { Length: > 0 } || !Digest(s.RtlSha256) || Sha(s.Rtl!) != s.RtlSha256
                : s.Rtl is not null || s.RtlSha256 is not null) ||
            (long)s.Hwir.Length + (s.Rtl?.Length ?? 0) > 5 * 1024 * 1024) throw Invalid();
        if (dedicatedFullBir && (pins.ParentLatchImages is not { } expectedImages ||
            expectedImages.Count != p.Registers.Length || p.Registers.Any(id => !expectedImages.ContainsKey(id))))
            throw Invalid();
        if (birBound && !MatchesBirBoundLowering(s.Hwir, p, dedicatedFullBir ? pins.ParentLatchImages : null))
            throw new InvalidDataException("Writeback HWIR differs from the certified capture and commit wiring.");
        return new(s.Invocation, s.Stage, s.RequestSha256, s.SnapshotSha256, p, s.PlanSha256,
            c, s.CertificateSha256, s.HwirSha256, s.Hwir, s.RtlSha256, s.Rtl)
        { Format = "ram-writeback-" + version, IsPartialHwir = backendFailure };
    }

    private static string Hash(string domain, object value) =>
        Sha(JsonSerializer.SerializeToUtf8Bytes(new { Contract = "cw/compiler-stage/v1", Domain = domain, Value = value }));
    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private static bool MatchesPlacement(StudioRamWritebackPlan plan, StudioRamWritebackCertificate certificate, bool birBound)
    {
        var banks = new SortedSet<int>();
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
        var assignments = certificate.Schedule.Assignments;
        if (birBound)
        {
            var pending = new Dictionary<string, StudioRamWritebackAssignment>(StringComparer.Ordinal);
            foreach (var assignment in assignments)
                if (assignment is null || string.IsNullOrEmpty(assignment.OperationId) ||
                    !pending.TryAdd(assignment.OperationId, assignment)) return false;
            foreach (int bank in banks)
            {
                string b = bank.ToString(CultureInfo.InvariantCulture);
                if (!pending.Remove("capture:" + b, out var capture) ||
                    !Matches(capture, "capture:" + b, certificate.InitiationInterval - 1, "capture:" + b) ||
                    !pending.Remove("commit:" + b, out var commit) ||
                    !Matches(commit, "commit:" + b, certificate.InitiationInterval, "commit:" + b))
                    return false;
            }
            var reads = new HashSet<(int Bank, int Cycle)>();
            foreach (var read in pending.Values)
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
                FormattableString.Invariant($"read:{bank}:{plan.LatchPhase}"), out var read) &&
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
        StudioRamWritebackCertificate certificate, StudioRamAllocation allocation, StudioRamWritebackPins pins)
    {
        if (pins.BirOperations is not { Count: > 0 and <= 1024 } operations) return false;
        var phases = new Dictionary<int, StudioRamControlPhase>();
        var blocks = new Dictionary<string, StudioRamControlPhase>(StringComparer.Ordinal);
        foreach (var phase in allocation.ControlPhases)
            if (phase is null || !phases.TryAdd(phase.Phase, phase) || !blocks.TryAdd(phase.Block, phase)) return false;
        if (!phases.TryGetValue(plan.HeaderPhase, out var header) || header.TrueTarget is null ||
            header.FalseTarget is null || !phases.TryGetValue(plan.LatchPhase, out var latch) ||
            latch.TrueTarget != header.Block || latch.FalseTarget is not null) return false;
        var offsets = new Dictionary<int, int> { [header.Phase] = 0 };
        string? current = header.TrueTarget;
        while (current != latch.Block)
        {
            if (current is null || !blocks.TryGetValue(current, out var phase) || phase.FalseTarget is not null ||
                !offsets.TryAdd(phase.Phase, offsets.Count)) return false;
            current = phase.TrueTarget;
        }
        if (!offsets.TryAdd(latch.Phase, offsets.Count) || offsets.Count != certificate.InitiationInterval ||
            !blocks.TryGetValue(header.FalseTarget, out var exit) || offsets.ContainsKey(exit.Phase) ||
            operations.Any(op => op.Order < 0 || !offsets.ContainsKey(op.Phase))) return false;

        var expected = offsets.OrderBy(pair => pair.Value)
            .Select(pair => new StudioRamWritebackAssignment(FormattableString.Invariant($"phase:{pair.Key}"),
                pair.Value, null, null))
            .Concat(operations.OrderBy(operation => offsets[operation.Phase]).ThenBy(operation => operation.Order)
                .Select(operation => new StudioRamWritebackAssignment(
                    FormattableString.Invariant($"bir:{operation.Phase}:{operation.Order}"),
                    offsets[operation.Phase], null, null))).ToArray();
        var assignments = certificate.Schedule.Assignments;
        int sharedCount = assignments.Length - expected.Length;
        if (sharedCount <= 0 || !assignments.AsSpan(sharedCount).SequenceEqual(expected)) return false;
        var sharedCertificate = certificate with
        {
            Schedule = certificate.Schedule with { Assignments = assignments[..sharedCount] }
        };
        return MatchesSharedPlacement(plan, sharedCertificate, allocation, pins.BankImages, requireCanonicalOrder: true);
    }

    private static bool MatchesSharedPlacement(StudioRamWritebackPlan plan,
        StudioRamWritebackCertificate certificate, StudioRamAllocation allocation,
        IReadOnlySet<(int Bank, int Phase)>? expectedImages, bool requireCanonicalOrder = false)
    {
        var phases = new Dictionary<int, StudioRamControlPhase>();
        var blocks = new Dictionary<string, StudioRamControlPhase>(StringComparer.Ordinal);
        foreach (var phase in allocation.ControlPhases)
            if (phase is null || !phases.TryAdd(phase.Phase, phase) || !blocks.TryAdd(phase.Block, phase)) return false;
        if (!phases.TryGetValue(plan.HeaderPhase, out var header) || header.TrueTarget is null ||
            header.FalseTarget is null || !phases.TryGetValue(plan.LatchPhase, out var latch) ||
            latch.TrueTarget != header.Block || latch.FalseTarget is not null) return false;
        var offsets = new Dictionary<int, int> { [header.Phase] = 0 };
        string? current = header.TrueTarget;
        while (current != latch.Block)
        {
            if (current is null || !blocks.TryGetValue(current, out var phase) || phase.FalseTarget is not null ||
                !offsets.TryAdd(phase.Phase, offsets.Count)) return false;
            current = phase.TrueTarget;
        }
        if (!offsets.TryAdd(latch.Phase, offsets.Count) || offsets.Count != certificate.InitiationInterval ||
            !blocks.TryGetValue(header.FalseTarget, out var exit) || offsets.ContainsKey(exit.Phase)) return false;

        var banks = new HashSet<int>();
        foreach (string register in plan.Registers)
        {
            if (register is null) return false;
            var parts = register.Split('_');
            if (parts.Length != 4 || parts[0] != "cw" || parts[1] != "mem" ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int bank) ||
                !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                bank < 0 || bank >= allocation.Banks.Count || index < 0 ||
                index >= allocation.Banks[bank].Elements ||
                register != FormattableString.Invariant($"cw_mem_{bank}_{index}")) return false;
            banks.Add(bank);
        }
        if (banks.Count > 4) return false;
        var pending = new Dictionary<string, StudioRamWritebackAssignment>(StringComparer.Ordinal);
        foreach (var a in certificate.Schedule.Assignments)
            if (a is null || string.IsNullOrEmpty(a.OperationId) || !pending.TryAdd(a.OperationId, a)) return false;
        int ii = certificate.InitiationInterval;
        foreach (int bank in banks)
        {
            string b = bank.ToString(CultureInfo.InvariantCulture);
            if (!Take("capture:" + b, ii - 1, "capture:" + b, 0) ||
                !Take("commit:" + b, ii, "commit:" + b, 0)) return false;
        }
        var groups = allocation.Units.GroupBy(u => (Opcode: u.Opcode ?? allocation.Opcode, u.Width, u.Signed));
        var lanes = new Dictionary<string, (string Resource, int Lane)>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (string.IsNullOrEmpty(group.Key.Opcode)) return false;
            string resource = FormattableString.Invariant($"{group.Key.Opcode}/{group.Key.Width}/{(group.Key.Signed ? "s" : "u")}");
            int lane = 0;
            foreach (var unit in group)
                if (string.IsNullOrEmpty(unit.Id) || !lanes.TryAdd(unit.Id, (resource, lane++))) return false;
        }
        int issue = 0, periodic = 0;
        var periodicIssues = requireCanonicalOrder ? new List<string>() : null;
        foreach (var unit in allocation.Units)
            foreach (var use in unit.Uses)
            {
                string id = FormattableString.Invariant($"fu:{issue++}");
                if (use is null || use.IssueOffset != 0 || !phases.ContainsKey(use.Phase)) return false;
                if (!offsets.TryGetValue(use.Phase, out int offset)) continue;
                var lane = lanes[unit.Id];
                if (!Take(id, offset, lane.Resource, lane.Lane)) return false;
                periodicIssues?.Add(id);
                periodic++;
            }
        if (periodic == 0 && allocation.Units.Count != 0) return false;
        var occupied = new HashSet<(string Resource, int Lane, int Cycle)>();
        var demand = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var a in certificate.Schedule.Assignments)
        {
            if (a.ResourceId is null || a.ResourceInstance is not int lane || a.StartCycle < 0 || a.StartCycle > ii ||
                !occupied.Add((a.ResourceId, lane, a.StartCycle % ii))) return false;
            demand[a.ResourceId] = demand.GetValueOrDefault(a.ResourceId) + 1;
        }
        // Remaining entries must be bank images at the actual phase offset.
        var reads = new HashSet<(int Bank, int Phase)>();
        foreach (var read in pending.Values)
        {
            var parts = read.OperationId.Split(':');
            if (parts.Length != 3 || parts[0] != "read" ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int bank) ||
                bank < 0 || bank >= allocation.Banks.Count || bank > 3 ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int phase) ||
                read.OperationId != FormattableString.Invariant($"read:{bank}:{phase}") ||
                read.ResourceId != FormattableString.Invariant($"read:{bank}") || read.ResourceInstance != 0 ||
                !offsets.TryGetValue(phase, out int offset) || read.StartCycle != offset ||
                !reads.Add((bank, phase))) return false;
        }
        if (banks.Any(bank => !reads.Contains((bank, plan.LatchPhase))) ||
            expectedImages is null ||
                (expectedImages.Count is < 1 or > 128 ||
                 expectedImages.Any(image => image.Bank < 0 || image.Bank >= allocation.Banks.Count ||
                     !phases.ContainsKey(image.Phase)) ||
                 !reads.SetEquals(expectedImages.Where(image => offsets.ContainsKey(image.Phase)))))
            return false;
        if (periodicIssues is not null)
        {
            var bankOperations = new List<string>();
            for (int bank = 0; bank < allocation.Banks.Count; bank++)
            {
                foreach (var (_, phase) in reads.Where(row => row.Bank == bank).OrderBy(row => offsets[row.Phase]))
                    bankOperations.Add(FormattableString.Invariant($"read:{bank}:{phase}"));
                if (!banks.Contains(bank)) continue;
                bankOperations.Add(FormattableString.Invariant($"capture:{bank}"));
                bankOperations.Add(FormattableString.Invariant($"commit:{bank}"));
            }
            if (!certificate.Schedule.Assignments.Select(assignment => assignment.OperationId)
                .SequenceEqual(bankOperations.Concat(periodicIssues), StringComparer.Ordinal)) return false;
        }
        int minimum = 1;
        var capacities = allocation.Units.GroupBy(u => (Opcode: u.Opcode ?? allocation.Opcode, u.Width, u.Signed))
            .ToDictionary(g => FormattableString.Invariant($"{g.Key.Opcode}/{g.Key.Width}/{(g.Key.Signed ? "s" : "u")}"),
                g => g.Count(), StringComparer.Ordinal);
        foreach (var (resource, count) in demand)
        {
            int capacity = capacities.GetValueOrDefault(resource, 1);
            minimum = Math.Max(minimum, (count + capacity - 1) / capacity);
        }
        return minimum == certificate.ResourceMinimumII;

        bool Take(string id, int cycle, string resource, int lane)
        {
            return pending.Remove(id, out var a) && a.StartCycle == cycle &&
                a.ResourceId == resource && a.ResourceInstance == lane;
        }
    }

    private static bool MatchesBirBoundLowering(byte[] hwir, StudioRamWritebackPlan plan,
        IReadOnlyDictionary<string, string>? parentLatchImages)
    {
        using var document = JsonDocument.Parse(hwir, new JsonDocumentOptions
            { MaxDepth = 32, AllowDuplicateProperties = false });
        var root = document.RootElement;
        if (Text(root, "schemaVersion") != "hwir/v0.1" ||
            !root.TryGetProperty("modules", out var modules) ||
            modules.ValueKind != JsonValueKind.Array || modules.GetArrayLength() != 1 ||
            modules[0].ValueKind != JsonValueKind.Object ||
            !modules[0].TryGetProperty("nodes", out var moduleNodes) || moduleNodes.ValueKind != JsonValueKind.Array)
            return false;
        var nodes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var node in moduleNodes.EnumerateArray())
            if (Text(node, "id") is not { } id || !nodes.TryAdd(id, node)) return false;

        const string pendingId = "cw_wb_pending";
        string latchId = FormattableString.Invariant($"cw_pc_{plan.LatchPhase}");
        var pending = nodes.GetValueOrDefault(pendingId);
        var latch = nodes.GetValueOrDefault(latchId);
        if (!SameRegisterControl(pending, latch) || Text(pending, "nextValue") != latchId ||
            !SameField(pending, latch, "reset"))
            return false;

        foreach (string bankRegister in plan.Registers)
        {
            string dataId = "cw_wb_data_" + bankRegister;
            string captureId = "cw_wb_capture_" + bankRegister;
            string visibleId = "cw_wb_visible_" + bankRegister;
            string commitId = "cw_wb_commit_" + bankRegister;
            var bank = nodes.GetValueOrDefault(bankRegister);
            var data = nodes.GetValueOrDefault(dataId);
            var capture = nodes.GetValueOrDefault(captureId);
            var visible = nodes.GetValueOrDefault(visibleId);
            var commit = nodes.GetValueOrDefault(commitId);
            if (!SameRegisterControl(bank, data) || !SameField(bank, data, "reset") ||
                !SameField(bank, latch, "clock") || !SameField(bank, latch, "enable") ||
                !SameField(bank, latch, "enablePolicy") ||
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

        static string? Text(JsonElement node, string key) =>
            node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        static bool SameField(JsonElement first, JsonElement second, string key, string? otherKey = null) =>
            first.ValueKind == JsonValueKind.Object && second.ValueKind == JsonValueKind.Object &&
            first.TryGetProperty(key, out var left) && second.TryGetProperty(otherKey ?? key, out var right) &&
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
