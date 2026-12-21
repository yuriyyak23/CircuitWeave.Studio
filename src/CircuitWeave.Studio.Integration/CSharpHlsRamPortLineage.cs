using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamPortOrigin(string FileId, int SpanStart, int SpanLength, string SourceSha256);
public sealed record StudioRamPortRow(string InstancePathId, string LogicalNodeId, StudioRamPortOrigin SourceOrigin,
    int Bank, int Phase, int Order, string PhysicalResourceId, string PortId, string BackingId,
    int InputVersion, int? OutputVersion, string SelectionId, string TimingUnit, int Cycle,
    int LatencyCycles, int OccupancyCycles, int IssueIntervalCycles);
public sealed record StudioRamPortMapping(string SelectionId, string ArchitectureCheckpointSha256,
    string HwirCheckpointSha256, string HwirSha256, string Disposition, string? Reason,
    string? ScheduleSha256, JsonElement? Schedule, ImmutableArray<StudioRamPortRow> Rows);
public sealed record StudioRamPortScheduleAccess(int Bank, string Region, int Phase, int Order,
    string Address, string Data, string? Guard, int InputVersion, int? OutputVersion, int Cycle, int Lane);
public sealed record StudioRamPortSchedulePolicy(int WritePorts);
public sealed record StudioRamPortDependency(int From, int To, int Hazard, bool AcrossIteration);
public sealed record StudioRamPortSchedule(StudioRamPortSchedulePolicy Policy,
    ImmutableArray<StudioRamPortScheduleAccess> Accesses, ImmutableArray<StudioRamPortDependency> Dependencies);
public sealed record StudioRetainedRamPortMapping(string RequestSha256, string SnapshotSha256,
    StudioRamPhysicalPins Physical, string ParentIntentSha256, string ReportSha256,
    StudioRamPortMapping Mapping, string MappingSha256)
{
    public static StudioRetainedRamPortMapping Create(string request, string snapshot, StudioRamPhysicalPins physical,
        string parentIntentSha256, string reportSha256, StudioRamPortMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        mapping = mapping with { Schedule = mapping.Schedule?.Clone() };
        StudioRetainedRamPortMapping result = new StudioRetainedRamPortMapping(request, snapshot, physical, parentIntentSha256,
            reportSha256, mapping, StudioRamPortLineage.MappingDigest(mapping));
        result.ValidateIdentity(request, snapshot, physical);
        return result;
    }

    public void ValidateIdentity(string request, string snapshot, StudioRamPhysicalPins physical)
    {
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        if (!Pin(request) || !Pin(snapshot) || !Pin(ParentIntentSha256) || !Pin(ReportSha256) ||
            !Pin(MappingSha256) || physical is null || Physical != physical ||
            !Pin(physical.BirSha256) || !Pin(physical.BirCheckpointSha256) ||
            !Pin(physical.ArchitectureCheckpointSha256) || !Pin(physical.HwirCheckpointSha256) ||
            !Pin(physical.HwirSha256) || string.IsNullOrWhiteSpace(physical.Selection) ||
            RequestSha256 != request || SnapshotSha256 != snapshot || Mapping is null ||
            Mapping.Disposition != "Mapped" || Mapping.SelectionId != physical.Selection ||
            Mapping.ArchitectureCheckpointSha256 != physical.ArchitectureCheckpointSha256 ||
            Mapping.HwirCheckpointSha256 != physical.HwirCheckpointSha256 || Mapping.HwirSha256 != physical.HwirSha256 ||
            MappingSha256 != StudioRamPortLineage.MappingDigest(Mapping))
            throw new InvalidDataException("Retained RAM port mapping identity differs.");
        StudioRamPortLineage.ValidateMappedRows(Mapping);
    }
}
public sealed record StudioRamPortLineage(string Schema, string ParentIntentSha256,
    StudioRamStructuralReportV3 Report, ImmutableArray<StudioRamPortMapping> Mappings)
{
    public const string Format = "ram-structural-v4";
    public const string ResultSchema = "circuitweave.ram-structural-exploration/v4";

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 32,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private static readonly JsonSerializerOptions RetainedWire = new(Wire) { PropertyNamingPolicy = null };

    internal static string MappingDigest(StudioRamPortMapping mapping) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(mapping, Wire)));

    private static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);

    private static StudioRamPortSchedule ReadMappedSchedule(StudioRamPortMapping mapping)
    {
        Require(mapping is { Disposition: "Mapped", Reason: null, Schedule.ValueKind: JsonValueKind.Object } &&
            Pin(mapping.ScheduleSha256) && Pin(mapping.ArchitectureCheckpointSha256) &&
            Pin(mapping.HwirCheckpointSha256) && Pin(mapping.HwirSha256) &&
            !string.IsNullOrWhiteSpace(mapping.SelectionId) && !mapping.Rows.IsDefault);
        JsonElement element = mapping.Schedule.Value;
        StudioRamPortSchedule? typed = element.Deserialize<StudioRamPortSchedule>(Wire);
        Require(typed is not null && typed.Policy is { WritePorts: >= 1 and <= 4 } &&
            StudioRamStagedPolicy.Parse(mapping.SelectionId)?.WritePorts == typed.Policy.WritePorts &&
            !typed.Accesses.IsDefault && typed.Accesses.Length is > 0 and <= 512 &&
            !typed.Dependencies.IsDefault && typed.Dependencies.Length <= 16384 &&
            mapping.Rows.Length == typed.Accesses.Length);
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(typed, Wire);
        Require(Convert.ToHexStringLower(SHA256.HashData(canonical)) == mapping.ScheduleSha256 &&
            element.GetRawText() == Encoding.UTF8.GetString(canonical));
        return typed;
    }

    internal static void ValidateMappedRows(StudioRamPortMapping mapping)
    {
        StudioRamPortSchedule schedule = ReadMappedSchedule(mapping);
        string? path = mapping.Rows[0]?.InstancePathId;
        Require(!string.IsNullOrWhiteSpace(path));
        (int Phase, int Order) previous = (0, -1);
        for (int i = 0; i < schedule.Accesses.Length; i++)
        {
            StudioRamPortScheduleAccess? a = schedule.Accesses[i];
            StudioRamPortRow? row = mapping.Rows[i];
            Require(a is not null && row is not null && a.Bank is >= 0 and < 4 &&
            a.Phase is >= 1 and <= 64 && a.Order >= 0 && a.Cycle is >= 0 and < 128 &&
                !string.IsNullOrWhiteSpace(a.Region) && !string.IsNullOrWhiteSpace(a.Address) &&
                !string.IsNullOrWhiteSpace(a.Data) && a.InputVersion >= 0 &&
                (a.OutputVersion is null || a.OutputVersion >= 0) &&
                a.Lane >= 0 && a.Lane < (a.OutputVersion.HasValue ? schedule.Policy.WritePorts : 1) &&
                previous.CompareTo((a.Phase, a.Order)) < 0);
            previous = (a.Phase, a.Order);
            bool write = a.OutputVersion.HasValue;
            string resource = (write ? "write/" : "read/") + a.Region;
            Require(row.InstancePathId == path && row.SelectionId == mapping.SelectionId &&
                row.LogicalNodeId == FormattableString.Invariant($"memory:{a.Bank}:{a.Phase}:{a.Order}") &&
                row.Bank == a.Bank && row.Phase == a.Phase && row.Order == a.Order &&
                row.PhysicalResourceId == resource && row.PortId == FormattableString.Invariant($"{resource}#{a.Lane}") &&
                row.BackingId == a.Region && row.InputVersion == a.InputVersion && row.OutputVersion == a.OutputVersion &&
                row.TimingUnit == "enabledEdges" && row.Cycle == a.Cycle && row.LatencyCycles == (write ? 0 : 1) &&
                row.OccupancyCycles == 1 && row.IssueIntervalCycles == 1 &&
                row.SourceOrigin is { SpanStart: >= 0, SpanLength: > 0 } origin &&
                !string.IsNullOrWhiteSpace(origin.FileId) && (long)origin.SpanStart + origin.SpanLength <= int.MaxValue &&
                Pin(origin.SourceSha256));
        }
        (int From, int To, bool AcrossIteration) previousDependency = (-1, -1, false);
        foreach (StudioRamPortDependency? d in schedule.Dependencies)
        {
            Require(d is not null && d.From >= 0 && d.From < schedule.Accesses.Length &&
                d.To >= 0 && d.To < schedule.Accesses.Length && d.Hazard is >= 0 and <= 2 &&
                previousDependency.CompareTo((d.From, d.To, d.AcrossIteration)) < 0);
            previousDependency = (d.From, d.To, d.AcrossIteration);
        }
    }

    private sealed record Envelope(string Schema, string ParentIntentSha256, JsonElement Report,
        ImmutableArray<StudioRamPortMapping> Mappings);

    private sealed record Capability(string Schema, string ResultSchema, string ResultFormat, string BaseResultFormat,
        string StopAfter, int MaximumBytes, int MaximumSeconds, string SearchResume, string MappingScope,
        string Publication);

    public static void ValidateCapability(ReadOnlyMemory<byte> bytes)
    {
        Require(bytes.Length is > 0 and <= 4096);
        Capability expected = new Capability("circuitweave.ram-structural-capabilities/v4", ResultSchema, Format,
            "ram-structural-v3", "hwir", 8388608, 300, "Bir", "RegisterBankPorts", "NotRun");
        Require(JsonSerializer.Deserialize<Capability>(bytes.Span, Wire) == expected);
    }

    public static void ValidateRetainedMapping(StudioRamPortMapping mapping, JsonElement schedule, string? topModule)
    {
        if (mapping.Disposition == "Unmapped") return;
        ValidateMappedRows(mapping);
        Require(mapping.Schedule is { ValueKind: JsonValueKind.Object } && schedule.ValueKind == JsonValueKind.Object &&
            !string.IsNullOrWhiteSpace(topModule) && mapping.Rows.All(row => row.InstancePathId == topModule));
        StudioRamPortSchedule? projected = mapping.Schedule.Value.Deserialize<StudioRamPortSchedule>(Wire);
        StudioRamPortSchedule? retained = schedule.Deserialize<StudioRamPortSchedule>(RetainedWire);
        Require(projected is not null && retained is not null && projected.Policy == retained.Policy &&
            !retained.Accesses.IsDefault && !retained.Dependencies.IsDefault &&
            projected.Accesses.SequenceEqual(retained.Accesses) && projected.Dependencies.SequenceEqual(retained.Dependencies));
    }

    private static void Require([DoesNotReturnIf(false)] bool valid)
    {
        if (!valid) throw new InvalidDataException("RAM port lineage differs from its pinned report or capability.");
    }

    public static StudioRamPortLineage Read(ReadOnlyMemory<byte> bytes, string request, string snapshot,
        string checkpoint, StudioRamIntent intent, int exitCode)
    {
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        Require(bytes.Length is > 0 and <= 8388608);
        try
        {
            Envelope envelope = JsonSerializer.Deserialize<Envelope>(bytes.Span, Wire)
                ?? throw new InvalidDataException("Missing RAM port lineage.");
            Require(envelope.Schema == ResultSchema &&
                envelope.ParentIntentSha256 == intent.IntentSha256() && !envelope.Mappings.IsDefault);
            StudioRamStructuralReportV3 report = StudioRamStructuralReportV3.Read(Encoding.UTF8.GetBytes(envelope.Report.GetRawText()),
                request, checkpoint, intent, exitCode);
            Require(Pin(snapshot) && report.SnapshotSha256 == snapshot && envelope.Mappings.Length == report.Variants.Length);
            for (int i = 0; i < envelope.Mappings.Length; i++)
            {
                StudioRamPortMapping? mapping = envelope.Mappings[i];
                StudioRamStructuralReport.Variant variant = report.Variants[i];
                Require(mapping is not null && mapping.SelectionId == variant.Selection &&
                    mapping.ArchitectureCheckpointSha256 == variant.ArchitectureCheckpointSha256 &&
                    mapping.HwirCheckpointSha256 == variant.HwirCheckpointSha256 &&
                    mapping.HwirSha256 == variant.HwirSha256 && !mapping.Rows.IsDefault);
                int? writePorts = StudioRamStagedPolicy.Parse(mapping.SelectionId)?.WritePorts;
                if (mapping.Disposition == "Unmapped")
                {
                    Require(mapping.Reason == (writePorts is null ? "NoPortSchedule" : "SourceOriginUnavailable") &&
                        mapping.Schedule is null && mapping.ScheduleSha256 is null && mapping.Rows.IsEmpty);
                    continue;
                }
                Require(mapping.Disposition == "Mapped" && mapping.Reason is null &&
                    mapping.Schedule is { ValueKind: JsonValueKind.Object } && Pin(mapping.ScheduleSha256));
                string raw = mapping.Schedule!.Value.GetRawText();
                Require(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw))) == mapping.ScheduleSha256);
                StudioRamPortSchedule schedule = JsonSerializer.Deserialize<StudioRamPortSchedule>(raw, Wire)
                    ?? throw new InvalidDataException("Missing RAM schedule.");
                Require(schedule.Policy is { WritePorts: >= 1 and <= 4 } && !schedule.Accesses.IsDefault &&
                    !schedule.Dependencies.IsDefault && schedule.Accesses.Length <= 512 &&
                    schedule.Policy.WritePorts == writePorts && schedule.Dependencies.Length <= 16384 &&
                    mapping.Rows.Length == schedule.Accesses.Length &&
                    schedule.Accesses.Length == report.Banks.Sum(bank => bank.Accesses.Length));
                (int From, int To, bool AcrossIteration) previousDependency = (-1, -1, false);
                foreach (StudioRamPortDependency? dependency in schedule.Dependencies)
                {
                    Require(dependency is not null && dependency.From >= 0 && dependency.From < schedule.Accesses.Length &&
                        dependency.To >= 0 && dependency.To < schedule.Accesses.Length && dependency.Hazard is >= 0 and <= 2 &&
                        previousDependency.CompareTo((dependency.From, dependency.To, dependency.AcrossIteration)) < 0);
                    previousDependency = (dependency.From, dependency.To, dependency.AcrossIteration);
                }
                HashSet<(int Bank, int Phase, int Order)> seen = new HashSet<(int Bank, int Phase, int Order)>();
                (int Phase, int Order) previousAccess = (0, -1);
                string? instancePathId = null;
                for (int j = 0; j < mapping.Rows.Length; j++)
                {
                    StudioRamPortRow? row = mapping.Rows[j];
                    StudioRamPortScheduleAccess? access = schedule.Accesses[j];
                    Require(row is not null && access is not null && access.Bank >= 0 && access.Bank < report.Banks.Length &&
                        access.Phase > 0 && access.Phase <= report.Loop.Phases.Length && access.Order >= 0 &&
                        access.Cycle >= 0 && access.Cycle < report.StructuralRows[i].PhysicalPhases && access.Lane >= 0 &&
                        previousAccess.CompareTo((access.Phase, access.Order)) < 0 && seen.Add((access.Bank, access.Phase, access.Order)));
                    previousAccess = (access.Phase, access.Order);
                    instancePathId ??= row.InstancePathId;
                    StudioRamStructuralReport.Bank bank = report.Banks[access.Bank];
                    StudioRamStructuralReport.Access? source = bank.Accesses.SingleOrDefault(a => a.Phase == access.Phase && a.Order == access.Order);
                    bool write = access.OutputVersion.HasValue;
                    string resource = (write ? "write/" : "read/") + access.Region;
                    Require(source is not null && access.Region == bank.BackingRegion &&
                        source.IndexValue == access.Address && source.DataValue == access.Data &&
                        source.InputVersion == access.InputVersion && source.OutputVersion == access.OutputVersion &&
                        access.Lane < (write ? schedule.Policy.WritePorts : 1) &&
                        row.Bank == access.Bank && row.Phase == access.Phase && row.Order == access.Order &&
                        row.LogicalNodeId == FormattableString.Invariant($"memory:{access.Bank}:{access.Phase}:{access.Order}") &&
                        !string.IsNullOrWhiteSpace(instancePathId) && row.InstancePathId == instancePathId && row.SelectionId == variant.Selection &&
                        row.PhysicalResourceId == resource && row.PortId == FormattableString.Invariant($"{resource}#{access.Lane}") &&
                        row.BackingId == access.Region && row.InputVersion == access.InputVersion &&
                        row.OutputVersion == access.OutputVersion && row.TimingUnit == "enabledEdges" &&
                        row.Cycle == access.Cycle && row.LatencyCycles == (write ? 0 : 1) &&
                        row.OccupancyCycles == 1 && row.IssueIntervalCycles == 1 &&
                        row.SourceOrigin is { SpanStart: >= 0, SpanLength: > 0 } origin &&
                        (long)origin.SpanStart + origin.SpanLength <= int.MaxValue &&
                        !string.IsNullOrWhiteSpace(origin.FileId) && Pin(origin.SourceSha256));
                }
            }
            return new(envelope.Schema, envelope.ParentIntentSha256, report, envelope.Mappings);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Invalid RAM port lineage.", exception);
        }
    }
}
