using System.Collections.Immutable;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamSearchPrefixRowV1(string Selection,
    string ArchitectureCheckpointSha256, string HwirCheckpointSha256,
    string HwirSha256, string? ScheduleSha256, string? RtlSha256);

/// <summary>
/// Bounded, non-publishable observations from a RAM search interrupted before
/// a complete structural report was available.
/// </summary>
public sealed record StudioRamSearchPrefixV1(string Schema, string Status, string ReasonCode,
    string RequestSha256, string SnapshotSha256, string BirCheckpointSha256, string BirSha256,
    string ParentIntentSha256, ImmutableArray<string> RequestedSelections,
    int CompletedSelectionCount, ImmutableArray<StudioRamSearchPrefixRowV1> Rows,
    string Publication, string Verification)
{
    public const string ResultSchema = "circuitweave.ram-structural-prefix/v1";
    public const string CapabilitySchema = "circuitweave.ram-structural-prefix-capabilities/v1";
    public const string ResultSchemaV2 = "circuitweave.ram-structural-prefix/v2";
    public const string CapabilitySchemaV2 = "circuitweave.ram-structural-prefix-capabilities/v2";
    public const int MaximumBytes = 8 * 1024 * 1024;
    public const int MaximumBudgetMilliseconds = 300_000;

    public static StudioRamSearchPrefixV1 Read(ReadOnlyMemory<byte> bytes, string request,
        string snapshot, string birCheckpoint, string bir, StudioRamIntent intent, int exitCode)
        => Read(bytes, request, snapshot, birCheckpoint, bir, intent, exitCode, false);

    public static StudioRamSearchPrefixV1 Read(ReadOnlyMemory<byte> bytes, string request,
        string snapshot, string birCheckpoint, string bir, StudioRamIntent intent, int exitCode, bool includeSchedule)
        => Read(bytes, request, snapshot, birCheckpoint, bir, intent, exitCode, includeSchedule, CancellationToken.None);

    public static StudioRamSearchPrefixV1 Read(ReadOnlyMemory<byte> bytes, string request,
        string snapshot, string birCheckpoint, string bir, StudioRamIntent intent, int exitCode,
        bool includeSchedule, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(intent);
        intent.Validate();
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("RAM search prefix exceeds its byte limit.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            MaxDepth = 16,
            AllowDuplicateProperties = false
        });
        token.ThrowIfCancellationRequested();
        JsonElement root = document.RootElement;
        Fields(root, "schema", "status", "reasonCode", "requestSha256", "snapshotSha256",
            "birCheckpointSha256", "birSha256", "parentIntentSha256", "requestedSelections",
            "completedSelectionCount", "rows", "publication", "verification");
        string status = Text(root, "status");
        string reason = Text(root, "reasonCode");
        if (status is not ("SearchExhausted" or "Cancelled") ||
            reason != (status == "Cancelled" ? "callerCancelled" : "timeBudgetExceeded") ||
            exitCode != (status == "Cancelled" ? 130 : 2) ||
            Text(root, "schema") != (includeSchedule ? ResultSchemaV2 : ResultSchema) ||
            Text(root, "publication") != "NotRun" || Text(root, "verification") != "NotRun")
            throw new InvalidDataException("Invalid RAM search prefix status.");

        MatchHash(Text(root, "requestSha256"), request, "request");
        MatchHash(Text(root, "snapshotSha256"), snapshot, "snapshot");
        MatchHash(Text(root, "birCheckpointSha256"), birCheckpoint, "BIR checkpoint");
        MatchHash(Text(root, "birSha256"), bir, "BIR");
        MatchHash(Text(root, "parentIntentSha256"), intent.IntentSha256(), "parent intent");

        JsonElement selectionsElement = root.GetProperty("requestedSelections");
        if (selectionsElement.ValueKind != JsonValueKind.Array ||
            selectionsElement.GetArrayLength() != intent.Policies.Length)
            throw new InvalidDataException("RAM prefix selection inventory differs from the approved intent.");
        ImmutableArray<string>.Builder selections = ImmutableArray.CreateBuilder<string>(selectionsElement.GetArrayLength());
        foreach (JsonElement element in selectionsElement.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (element.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Invalid RAM prefix selection.");
            selections.Add(element.GetString()!);
        }
        ImmutableArray<string> requested = selections.MoveToImmutable();
        if (!requested.SequenceEqual(intent.Policies))
            throw new InvalidDataException("RAM prefix selection order differs from the approved intent.");

        JsonElement countElement = root.GetProperty("completedSelectionCount");
        if (countElement.ValueKind != JsonValueKind.Number || !countElement.TryGetInt32(out int completed) ||
            completed < 0 || completed > requested.Length)
            throw new InvalidDataException("Invalid RAM prefix completed selection count.");
        JsonElement rowsElement = root.GetProperty("rows");
        if (rowsElement.ValueKind != JsonValueKind.Array ||
            rowsElement.GetArrayLength() > completed || rowsElement.GetArrayLength() > requested.Length)
            throw new InvalidDataException("Invalid or oversized RAM prefix rows.");

        ImmutableArray<StudioRamSearchPrefixRowV1>.Builder rows = ImmutableArray.CreateBuilder<StudioRamSearchPrefixRowV1>(rowsElement.GetArrayLength());
        HashSet<string> seenSelections = new HashSet<string>(StringComparer.Ordinal);
        int previousOrdinal = -1;
        foreach (JsonElement rowElement in rowsElement.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            Fields(rowElement, "selection", "architectureCheckpointSha256", "hwirCheckpointSha256",
                "hwirSha256", "scheduleSha256", "rtlSha256");
            string selection = Text(rowElement, "selection");
            int ordinal = requested.IndexOf(selection);
            if (ordinal <= previousOrdinal || ordinal >= completed || !seenSelections.Add(selection))
                throw new InvalidDataException("RAM prefix rows are not an ordered completed-selection subsequence.");
            previousOrdinal = ordinal;
            string architecture = Text(rowElement, "architectureCheckpointSha256");
            string hwirCheckpoint = Text(rowElement, "hwirCheckpointSha256");
            string hwir = Text(rowElement, "hwirSha256");
            RequireHash(architecture, "architecture checkpoint");
            RequireHash(hwirCheckpoint, "HWIR checkpoint");
            RequireHash(hwir, "HWIR");
            JsonElement scheduleElement = rowElement.GetProperty("scheduleSha256");
            string? schedule = scheduleElement.ValueKind == JsonValueKind.String ? scheduleElement.GetString() : null;
            bool requiresSchedule = includeSchedule && StudioRamStagedPolicy.Parse(selection)?.WritePorts is not null;
            if (requiresSchedule)
                RequireHash(schedule ?? string.Empty, "schedule");
            if (architecture == hwirCheckpoint ||
                (!requiresSchedule && scheduleElement.ValueKind != JsonValueKind.Null) ||
                rowElement.GetProperty("rtlSha256").ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("RAM prefix contains invalid stage identities.");
            rows.Add(new(selection, architecture, hwirCheckpoint, hwir, schedule, null));
        }
        token.ThrowIfCancellationRequested();
        return new(includeSchedule ? ResultSchemaV2 : ResultSchema, status, reason, request, snapshot, birCheckpoint, bir,
            intent.IntentSha256(), requested, completed, rows.MoveToImmutable(), "NotRun", "NotRun");
    }

    public static void ValidateCapability(ReadOnlyMemory<byte> bytes)
        => ValidateCapability(bytes, false);

    public static void ValidateCapability(ReadOnlyMemory<byte> bytes, bool includeSchedule)
    {
        if (bytes.Length is < 1 or > 4096)
            throw new InvalidDataException("Invalid RAM search prefix capability size.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            MaxDepth = 4,
            AllowDuplicateProperties = false
        });
        JsonElement root = document.RootElement;
        Fields(root, "schema", "option", "resultSchema", "maximumBudgetMilliseconds");
        if (Text(root, "schema") != (includeSchedule ? CapabilitySchemaV2 : CapabilitySchema) ||
            Text(root, "option") != "--ram-prefix-budget-ms" ||
            Text(root, "resultSchema") != (includeSchedule ? ResultSchemaV2 : ResultSchema) ||
            !root.GetProperty("maximumBudgetMilliseconds").TryGetInt32(out int maximum) ||
            maximum != MaximumBudgetMilliseconds)
            throw new InvalidDataException("Unsupported RAM search prefix capability.");
    }

    private static void Fields(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            element.EnumerateObject().Count() != names.Length ||
            !element.EnumerateObject().Select(property => property.Name)
                .ToHashSet(StringComparer.Ordinal).SetEquals(names))
            throw new InvalidDataException("Unexpected RAM search prefix fields.");
    }

    private static string Text(JsonElement element, string property) =>
        element.GetProperty(property).ValueKind == JsonValueKind.String
            ? element.GetProperty(property).GetString() ?? string.Empty
            : throw new InvalidDataException("Invalid RAM search prefix text field.");

    private static void MatchHash(string actual, string expected, string name)
    {
        RequireHash(actual, name);
        RequireHash(expected, name);
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new InvalidDataException($"RAM search prefix {name} identity mismatch.");
    }

    private static void RequireHash(string value, string name)
    {
        if (value is not { Length: 64 } || !value.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException($"Invalid RAM search prefix {name} digest.");
    }
}
