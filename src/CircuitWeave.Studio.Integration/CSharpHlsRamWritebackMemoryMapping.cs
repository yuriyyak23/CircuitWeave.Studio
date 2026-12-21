using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamWritebackSourceOrigin(string FileId, int SpanStart, int SpanLength, string SourceSha256);
public sealed record StudioRamWritebackAccessPin(int Bank, int Phase, int Order, string BackingId,
    int InputVersion, int? OutputVersion, StudioRamWritebackSourceOrigin? SourceOrigin);
public sealed record StudioRamWritebackPlacement(string OperationId, string ResourceId, string PortId, int Cycle,
    int LatencyCycles, int OccupancyCycles, int IssueIntervalCycles);
public sealed record StudioRamWritebackMemoryRow(string InstancePathId, string LogicalNodeId, int Bank, int Phase,
    int Order, string BackingId, int InputVersion, int? OutputVersion, StudioRamWritebackSourceOrigin? SourceOrigin,
    string Disposition, string? Reason, StudioRamWritebackPlacement? Image, StudioRamWritebackPlacement? Capture,
    StudioRamWritebackPlacement? Commit);
public sealed record StudioRamWritebackMemoryMapping(string Schema, string RequestSha256, string SnapshotSha256,
    string BirSha256, string PlanSha256, string CertificateSha256, string HwirSha256, string SelectionId,
    string Scope, string TimingUnit, IReadOnlyList<StudioRamWritebackMemoryRow> Rows);

public static partial class CSharpHlsRamWritebackReader
{
    public static void ReadHeaderFusionMappingCapabilities(ReadOnlyMemory<byte> bytes) =>
        ReadCapabilitiesCore(bytes, "v7", "dedicated");

    public static void ReadSharedHeaderFusionMappingCapabilities(ReadOnlyMemory<byte> bytes) =>
        ReadCapabilitiesCore(bytes, "v9", "combinationalShared");

    public static StudioRamWritebackStage ReadSharedHeaderFusionMappingStage(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        return ReadStageCore(bytes, pins, true, allocation, fullBir: true, headerFusion: true,
            token: token, memoryMapping: true, sharedFusion: true);
    }

    public static StudioRamWritebackStage? TryReadSharedHeaderFusionMappingBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token) =>
        TryReadAllocationBackendFailure(bytes, pins, allocation, fullBir: true, dedicatedFullBir: false,
            token: token, headerFusion: true, memoryMapping: true, sharedFusion: true);

    public static StudioRamWritebackStage ReadHeaderFusionMappingStage(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        return ReadStageCore(bytes, pins, true, allocation, fullBir: true, dedicatedFullBir: true,
            headerFusion: true, token: token, memoryMapping: true);
    }

    public static StudioRamWritebackStage? TryReadHeaderFusionMappingBackendFailure(ReadOnlyMemory<byte> bytes,
        StudioRamWritebackPins pins, StudioRamAllocation allocation, CancellationToken token) =>
        TryReadAllocationBackendFailure(bytes, pins, allocation, fullBir: true, dedicatedFullBir: true,
            token: token, headerFusion: true, memoryMapping: true);

    private static StudioRamWritebackStage ReadMemoryMapping(StudioRamWritebackStage stage, byte[] bytes,
        string? pin, IReadOnlyList<StudioRamWritebackAccessPin>? expected, CancellationToken token,
        string? sharedSelection = null)
    {
        token.ThrowIfCancellationRequested();
        if (!Digest(pin) || expected is not { Count: > 0 and <= 512 }) throw Invalid();
        if (Sha(bytes) != pin) throw Invalid();
        StudioRamWritebackMemoryMapping wire = JsonSerializer.Deserialize<StudioRamWritebackMemoryMapping>(bytes, Wire) ?? throw Invalid();
        if (wire.Schema != "circuitweave.ram-writeback-memory-mapping/" + (sharedSelection is null ? "v1" : "v2") || wire.RequestSha256 != stage.RequestSha256 ||
            wire.SnapshotSha256 != stage.SnapshotSha256 || wire.BirSha256 != stage.Plan.BirSha256 ||
            wire.PlanSha256 != stage.PlanSha256 || wire.CertificateSha256 != stage.CertificateSha256 ||
            wire.HwirSha256 != stage.HwirSha256 || wire.SelectionId != (sharedSelection ?? "dedicated") ||
            wire.Scope != "PeriodicBankImages" || wire.TimingUnit != "enabledEdges" || wire.Rows?.Count != expected.Count)
            throw Invalid();

        using JsonDocument document = JsonDocument.Parse(stage.Hwir, new JsonDocumentOptions { MaxDepth = 48 });
        string? top = document.RootElement.GetProperty("topModule").GetString();
        if (string.IsNullOrWhiteSpace(top)) throw Invalid();
        string path = "instance-path:" + Sha(JsonSerializer.SerializeToUtf8Bytes(new[] { top }));
        Dictionary<string, StudioRamWritebackAssignment> assignments = stage.Certificate.Schedule.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        StudioRamWritebackAccessPin[] inventory = expected.OrderBy(row => row.Bank).ThenBy(row => row.Phase).ThenBy(row => row.Order).ToArray();
        HashSet<(int Phase, int Order)> identities = new HashSet<(int Phase, int Order)>();
        for (int i = 0; i < inventory.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            StudioRamWritebackAccessPin input = inventory[i];
            StudioRamWritebackMemoryRow? row = wire.Rows[i];
            string logical = FormattableString.Invariant($"bir:{input.Phase}:{input.Order}");
            if (input.Bank is < 0 or > 3 || input.Phase < 1 || input.Order < 0 || input.InputVersion < 0 ||
                input.OutputVersion is < 0 || string.IsNullOrWhiteSpace(input.BackingId) ||
                !identities.Add((input.Phase, input.Order)) || row is null || row.InstancePathId != path ||
                row.LogicalNodeId != logical || row.Bank != input.Bank || row.Phase != input.Phase || row.Order != input.Order ||
                row.BackingId != input.BackingId || row.InputVersion != input.InputVersion || row.OutputVersion != input.OutputVersion ||
                row.SourceOrigin != input.SourceOrigin)
                throw Invalid();
            if (input.SourceOrigin is { } origin && (string.IsNullOrWhiteSpace(origin.FileId) || origin.SpanStart < 0 ||
                origin.SpanLength <= 0 || (long)origin.SpanStart + origin.SpanLength > int.MaxValue || !Digest(origin.SourceSha256)))
                throw Invalid();

            bool periodic = input.Phase != stage.Plan.HeaderPhase &&
                assignments.ContainsKey(FormattableString.Invariant($"phase:{input.Phase}"));
            string? reason = !periodic ? "OutsidePeriodicSchedule" : input.SourceOrigin is null ? "SourceOriginUnavailable" : null;
            if (row.Reason != reason || row.Disposition != (reason is null ? "Mapped" : "Unmapped")) throw Invalid();
            if (reason is not null)
            {
                if (row.Image is not null || row.Capture is not null || row.Commit is not null) throw Invalid();
                continue;
            }
            string image = FormattableString.Invariant($"read:{input.Bank}");
            string capture = FormattableString.Invariant($"capture:{input.Bank}");
            string commit = FormattableString.Invariant($"commit:{input.Bank}");
            bool written = assignments.ContainsKey(capture);
            if (!assignments.ContainsKey(logical) ||
                !Matches(row.Image, FormattableString.Invariant($"{image}:{input.Phase}"), image, 0) ||
                (written ? !Matches(row.Capture, capture, capture, 1) || !Matches(row.Commit, commit, commit, 1)
                    : row.Capture is not null || row.Commit is not null)) throw Invalid();
        }
        return stage with { MemoryMapping = wire with { Rows = Array.AsReadOnly(wire.Rows.ToArray()) }, MemoryMappingSha256 = pin };

        bool Matches(StudioRamWritebackPlacement? row, string operation, string resource, int latency) =>
            row is not null && assignments.TryGetValue(operation, out StudioRamWritebackAssignment? assignment) && assignment.ResourceId == resource &&
            assignment.ResourceInstance == 0 && row.OperationId == operation && row.ResourceId == resource &&
            row.PortId == resource + "#0" && row.Cycle == assignment.StartCycle && row.LatencyCycles == latency &&
            row.OccupancyCycles == 1 && row.IssueIntervalCycles == 1;
    }
}
