using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

/// <summary>Separate candidate identities for an opt-in folded search.</summary>
public sealed record StudioRamFoldedSearchV1(string Schema, StudioRamStructuralV5 Baseline,
    ImmutableArray<StudioRamFoldedAlternativeV1> Alternatives, string Publication, string Verification)
{
    public const string Format = "ram-folded-search-v1";
    public const string ResultSchema = "circuitweave.ram-folded-search/v1";
    public const string FormatV2 = "ram-folded-search-v2";
    public const string ResultSchemaV2 = "circuitweave.ram-folded-search/v2";
    public string? Status { get; init; }
    public int? CompletedCount { get; init; }
    public int? TotalCount { get; init; }
    public bool IsPartial => Status is "SearchExhausted" or "Cancelled";

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 32,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed record Envelope(string Schema, JsonElement Baseline,
        ImmutableArray<StudioRamFoldedAlternativeV1> Alternatives, string Publication, string Verification);
    private sealed record EnvelopeV2(string Schema, JsonElement Baseline,
        ImmutableArray<StudioRamFoldedAlternativeV1> Alternatives, string Publication, string Verification,
        string Status, int CompletedCount, int TotalCount);

    public static void ValidateCapability(ReadOnlyMemory<byte> bytes, bool v2 = false)
    {
        if (bytes.Length is <= 0 or > 4096) throw new InvalidDataException("Invalid folded RAM capability size.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            JsonNode? expected = JsonSerializer.SerializeToNode(new
            {
                schema = "circuitweave.ram-folded-search-capabilities/v" + (v2 ? "2" : "1"),
                resultSchema = v2 ? ResultSchemaV2 : ResultSchema,
                resultFormat = v2 ? FormatV2 : Format, baseResultFormat = StudioRamStructuralV5.Format, stopAfter = "hwir",
                searchResume = "Bir", maximumBytes = 8388608, maximumSeconds = 300,
                replayPins = new[] { "certificate", "hwir", "mapping" }, publication = "NotRun", verification = "NotRun"
            });
            if (v2)
            {
                expected!["budgetOption"] = "--ram-prefix-budget-ms";
                expected["partialStatus"] = "SearchExhausted";
            }
            if (!JsonElement.DeepEquals(doc.RootElement, JsonSerializer.SerializeToElement(expected)))
                throw new InvalidDataException("Incompatible folded RAM capability.");
        }
        catch (JsonException exception) { throw new InvalidDataException("Invalid folded RAM capability.", exception); }
    }

    public static void ValidateCancellationCapability(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is <= 0 or > 4096) throw new InvalidDataException("Invalid folded RAM cancellation capability size.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            JsonElement expected = JsonSerializer.SerializeToElement(new
            {
                schema = "circuitweave.ram-folded-search-cancellation-capabilities/v1",
                resultFormat = FormatV2, resultSchema = ResultSchemaV2, status = "Cancelled",
                exitCode = 130, transport = "Cooperative", publication = "NotRun"
            });
            if (!JsonElement.DeepEquals(doc.RootElement, expected))
                throw new InvalidDataException("Incompatible folded RAM cancellation capability.");
        }
        catch (JsonException exception) { throw new InvalidDataException("Invalid folded RAM cancellation capability.", exception); }
    }

    public static StudioRamFoldedSearchV1 Read(ReadOnlyMemory<byte> bytes, string request, string snapshot,
        string checkpoint, StudioRamIntent intent, int exitCode, bool v2 = false, bool allowCancellation = false)
    {
        if (bytes.Length is <= 0 or > 8388608)
            throw new InvalidDataException("Invalid folded RAM search size.");
        try
        {
            EnvelopeV2? extended = v2 ? JsonSerializer.Deserialize<EnvelopeV2>(bytes.Span, Wire) : null;
            Envelope? envelope = v2
                ? extended is null ? null : new Envelope(extended.Schema, extended.Baseline, extended.Alternatives,
                    extended.Publication, extended.Verification)
                : JsonSerializer.Deserialize<Envelope>(bytes.Span, Wire);
            if (envelope is null || envelope.Schema != (v2 ? ResultSchemaV2 : ResultSchema) ||
                envelope.Publication != "NotRun" || envelope.Verification != "NotRun" ||
                envelope.Baseline.ValueKind != JsonValueKind.Object || envelope.Alternatives.IsDefault)
                throw new InvalidDataException("Invalid folded RAM search envelope.");
            if (extended is not null &&
                (extended.Status is not ("Completed" or "SearchExhausted") && !(allowCancellation && extended.Status == "Cancelled") ||
                 extended.CompletedCount < 0 || extended.TotalCount < extended.CompletedCount ||
                 extended.CompletedCount != extended.Alternatives.Length ||
                 (extended.Status == "Cancelled" ? exitCode != 130 :
                  extended.Status == "SearchExhausted" ? exitCode != 2 || extended.CompletedCount >= extended.TotalCount :
                    extended.CompletedCount != extended.TotalCount || exitCode == 130)))
                throw new InvalidDataException("Invalid folded RAM search progress.");
            StudioRamStructuralV5 baseline = StudioRamStructuralV5.Read(Encoding.UTF8.GetBytes(envelope.Baseline.GetRawText()),
                request, snapshot, checkpoint, intent, extended?.Status is "SearchExhausted" or "Cancelled"
                    ? (extended.TotalCount > 0 ? 0 : 2) : exitCode);
            if (extended is not null && extended.TotalCount != baseline.Rows.Length ||
                extended is null && envelope.Alternatives.Length != baseline.Rows.Length ||
                envelope.Alternatives.Length > baseline.Rows.Length)
                throw new InvalidDataException("Folded RAM alternative count differs from the baseline.");
            for (int i = 0; i < envelope.Alternatives.Length; i++)
            {
                StudioRamFoldedAlternativeV1? row = envelope.Alternatives[i];
                StudioRamStructuralIdentityRow parent = baseline.Rows[i];
                if (row is null || row.Selection != parent.Selection ||
                    row.ParentArchitectureCheckpointSha256 != parent.ArchitectureCheckpointSha256 ||
                    row.ParentHwirCheckpointSha256 != parent.HwirCheckpointSha256 || row.ParentHwirSha256 != parent.HwirSha256 ||
                    !IsPin(row.ParentArchitectureCheckpointSha256) || !IsPin(row.ParentHwirCheckpointSha256) ||
                    !IsPin(row.ParentHwirSha256))
                    throw new InvalidDataException("Folded RAM alternative differs from its ordered parent.");
                row.Validate();
            }
            return new(envelope.Schema, baseline, envelope.Alternatives, envelope.Publication, envelope.Verification)
                { Status = extended?.Status, CompletedCount = extended?.CompletedCount, TotalCount = extended?.TotalCount };
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Invalid folded RAM search.", exception);
        }
    }

    private static bool IsPin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
}

public sealed record StudioRamFoldedScheduleRefusalV1(string Outcome, int InitiationInterval,
    int ResourceMinimumII, long? RecurrenceMinimumII);

public sealed record StudioRamFoldedAlternativeV1(string Selection, string ParentHwirCheckpointSha256,
    string ParentHwirSha256, string ParentArchitectureCheckpointSha256, string Disposition,
    StudioRamFoldedScheduleRefusalV1? ScheduleRefusal, string? CertificateSha256, string? LoweredHwirSha256,
    string? MappingSha256, int? CertifiedInitiationInterval, int? ParentInitiationInterval)
{
    private static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private static bool Interval(int? value) => value is >= 1 and <= 1024;

    internal void Validate()
    {
        if (Disposition == "CandidateOnly")
        {
            if (ScheduleRefusal is not null || !Pin(CertificateSha256) || !Pin(LoweredHwirSha256) ||
                LoweredHwirSha256 == ParentHwirSha256 || !Pin(MappingSha256) ||
                !Interval(CertifiedInitiationInterval) || !Interval(ParentInitiationInterval) ||
                CertifiedInitiationInterval is not >= 2 || CertifiedInitiationInterval != ParentInitiationInterval - 1)
                throw new InvalidDataException("Incomplete folded RAM candidate identity.");
            return;
        }
        if (Disposition is not ("UnsupportedAllocation" or "UnsupportedLoop" or "ScheduleRefused" or "MaterializationRefused" or "NodeBudgetRefused" or "ProfileLimitRefused") ||
            CertificateSha256 is not null || LoweredHwirSha256 is not null || MappingSha256 is not null ||
            CertifiedInitiationInterval is not null ||
            (Disposition == "ScheduleRefused" ? !Interval(ParentInitiationInterval) : ParentInitiationInterval is not null) ||
            (Disposition == "ScheduleRefused") != (ScheduleRefusal is not null))
            throw new InvalidDataException("Invalid folded RAM refusal.");
        if (ScheduleRefusal is not { } refusal) return;
        if (!Enum.TryParse(refusal.Outcome, out StudioRamWritebackScheduleOutcome outcome) ||
            !Enum.IsDefined(outcome) || outcome.ToString() != refusal.Outcome ||
            !Interval(refusal.InitiationInterval) ||
            (refusal.InitiationInterval != ParentInitiationInterval && refusal.InitiationInterval != ParentInitiationInterval - 1) ||
            refusal.ResourceMinimumII < 1 || refusal.RecurrenceMinimumII is < 1 ||
            !(outcome switch
            {
                StudioRamWritebackScheduleOutcome.RecurrenceBound => refusal.RecurrenceMinimumII is null ||
                    refusal.RecurrenceMinimumII > refusal.InitiationInterval,
                StudioRamWritebackScheduleOutcome.ResourceBound => refusal.RecurrenceMinimumII <= refusal.InitiationInterval &&
                    refusal.ResourceMinimumII > refusal.InitiationInterval,
                _ => refusal.RecurrenceMinimumII <= refusal.InitiationInterval && refusal.ResourceMinimumII <= refusal.InitiationInterval
            }))
            throw new InvalidDataException("Invalid folded RAM schedule refusal.");
    }
}
