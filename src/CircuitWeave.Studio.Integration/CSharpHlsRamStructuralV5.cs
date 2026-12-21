using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamStructuralIdentityRow(string Selection, string ArchitectureCheckpointSha256,
    string HwirCheckpointSha256, string HwirSha256, string? ScheduleSha256, string? RtlSha256);

public sealed record StudioRamStructuralV5(string Schema, StudioRamPortLineage Lineage,
    ImmutableArray<StudioRamStructuralIdentityRow> Rows)
{
    public const string Format = "ram-structural-v5";
    public const string ResultSchema = "circuitweave.ram-structural-exploration/v5";
    public const string CapabilitySchema = "circuitweave.ram-structural-capabilities/v5";

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 32,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed record Envelope(string Schema, JsonElement Lineage,
        ImmutableArray<StudioRamStructuralIdentityRow> Rows);
    private sealed record Capability(string Schema, string ResultSchema, string ResultFormat, string BaseResultFormat,
        string StopAfter, int MaximumBytes, int MaximumSeconds, string SearchResume, string MappingScope,
        string Publication);

    public static void ValidateCapability(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is <= 0 or > 4096)
            throw new InvalidDataException("Invalid RAM structural capability size.");
        Capability expected = new Capability(CapabilitySchema, ResultSchema, Format,
            "ram-structural-v3", "hwir", 8388608, 300, "Bir", "RegisterBankPorts", "NotRun");
        try
        {
            if (JsonSerializer.Deserialize<Capability>(bytes.Span, Wire) != expected)
                throw new InvalidDataException("Unexpected RAM structural capability.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Invalid RAM structural capability.", exception);
        }
    }

    public static void ValidateRetainedSchedule(JsonElement schedule, string? expectedSha256)
    {
        if (expectedSha256 is not null && (expectedSha256.Length != 64 || !expectedSha256.All(char.IsAsciiHexDigitLower)))
            throw new InvalidDataException("Invalid retained RAM schedule identity.");
        if (ComputeRetainedScheduleDigest(schedule) != expectedSha256)
            throw new InvalidDataException("Retained RAM schedule differs from the selected identity.");
    }

    public static string? ComputeRetainedScheduleDigest(JsonElement schedule)
    {
        if (schedule.ValueKind == JsonValueKind.Undefined) return null;
        if (schedule.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Invalid retained RAM schedule identity.");
        try
        {
            JsonSerializerOptions retainedOptions = new JsonSerializerOptions(Wire) { PropertyNamingPolicy = null };
            StudioRamPortSchedule retained = schedule.Deserialize<StudioRamPortSchedule>(retainedOptions)
                ?? throw new InvalidDataException("Missing retained RAM schedule.");
            byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(retained, Wire);
            return Convert.ToHexStringLower(SHA256.HashData(canonical));
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Invalid retained RAM schedule.", exception);
        }
    }

    public static StudioRamStructuralV5 Read(ReadOnlyMemory<byte> bytes, string request, string snapshot,
        string checkpoint, StudioRamIntent intent, int exitCode)
    {
        if (bytes.Length is <= 0 or > 8388608)
            throw new InvalidDataException("Invalid RAM structural report size.");
        try
        {
            Envelope? envelope = JsonSerializer.Deserialize<Envelope>(bytes.Span, Wire);
            if (envelope is null || envelope.Schema != ResultSchema ||
                envelope.Lineage.ValueKind != JsonValueKind.Object || envelope.Rows.IsDefault)
                throw new InvalidDataException("Invalid RAM structural report.");
            StudioRamPortLineage lineage = StudioRamPortLineage.Read(Encoding.UTF8.GetBytes(envelope.Lineage.GetRawText()),
                request, snapshot, checkpoint, intent, exitCode);
            if (envelope.Rows.Length != lineage.Report.Variants.Length)
                throw new InvalidDataException("RAM structural identity count differs.");
            for (int i = 0; i < envelope.Rows.Length; i++)
            {
                StudioRamStructuralIdentityRow? row = envelope.Rows[i];
                StudioRamStructuralReport.Variant variant = lineage.Report.Variants[i];
                StudioRamPortMapping mapping = lineage.Mappings[i];
                bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
                if (row is null || row.Selection != variant.Selection ||
                    row.ArchitectureCheckpointSha256 != variant.ArchitectureCheckpointSha256 ||
                    row.HwirCheckpointSha256 != variant.HwirCheckpointSha256 || row.HwirSha256 != variant.HwirSha256 ||
                    (row.ScheduleSha256 is not null && !Pin(row.ScheduleSha256)) ||
                    (mapping.Disposition == "Mapped" && row.ScheduleSha256 != mapping.ScheduleSha256) ||
                    (mapping.Reason == "NoPortSchedule" && row.ScheduleSha256 is not null) ||
                    (mapping.Reason == "SourceOriginUnavailable" && !Pin(row.ScheduleSha256)) ||
                    (row.RtlSha256 is not null && !Pin(row.RtlSha256)) || row.RtlSha256 != variant.RtlSha256)
                    throw new InvalidDataException("RAM structural identity differs from its pinned variant.");
            }
            return new(envelope.Schema, lineage, envelope.Rows);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Invalid RAM structural report.", exception);
        }
    }
}
