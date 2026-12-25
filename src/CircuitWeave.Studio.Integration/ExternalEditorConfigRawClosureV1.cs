using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CircuitWeave.Studio.Integration;

/// <summary>Independent Host pin and raw bytes for one file-bearing response input.</summary>
public sealed record StudioExternalEditorConfigRawInputV1(
    int InputOrdinal, string Kind, string Path, long ByteLength, string Sha256, ImmutableArray<byte> Bytes)
{
    /// <summary>Optional zero-based token index in the pinned response-expanded argv.</summary>
    public int? ArgumentIndex { get; init; }
}

/// <summary>
/// Owns the stage lease and verified in-memory input bytes. The full-closure path
/// stages each distinct raw file and holds its read handle. No execution authority is granted.
/// </summary>
public sealed class StudioExternalEditorConfigRawClosurePlanV1 : IDisposable
{
    private readonly StudioExternalEditorConfigCompilerProjectionV1 _projection;
    public ImmutableArray<StudioExternalEditorConfigRawInputV1> OrderedRawInputs { get; }
    public ImmutableArray<string> PlannedArguments => _projection.PlannedArguments;
    public string WorkingDirectory => _projection.WorkingDirectory;
    public int RequiredDirectoryHandles => _projection.RequiredDirectoryHandles;
    public bool CanAuthorizeCompilerExecution => false;
    internal StudioExternalEditorConfigRawClosurePlanV1(StudioExternalEditorConfigCompilerProjectionV1 projection,
        ImmutableArray<StudioExternalEditorConfigRawInputV1> inputs) =>
        (_projection, OrderedRawInputs) = (projection, inputs);
    public void Dispose() => _projection.Dispose();
}

public static class ExternalEditorConfigRawClosureV1
{
    public const int MaximumInputs = 512;
    public const int MaximumFileBytes = 64 * 1024 * 1024;
    public const long MaximumAggregateBytes = 256L * 1024 * 1024;

    /// <summary>
    /// Verifies the independently supplied raw closure before creating a private stage.
    /// The scope pins must join the same ordered inputs. Host owns cleanup or quarantine
    /// after success or partial failure; disposal releases handles only.
    /// </summary>
    public static StudioExternalEditorConfigRawClosurePlanV1 StageAndPlan(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioExternalEditorConfigRawInputV1> orderedInputs, CancellationToken token = default) =>
        StageAndPlanWithPreflight(capture, expected, responseBytes, expectedResponseSha256, orderedInputs, token, null);

    internal static StudioExternalEditorConfigRawClosurePlanV1 StageAndPlanWithPreflight(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioExternalEditorConfigRawInputV1> orderedInputs, CancellationToken token,
        Action<ImmutableArray<string>>? preflight) =>
        StageAndPlanCore(capture, expected, responseBytes, expectedResponseSha256, orderedInputs,
            token, preflight, requireArgumentIndices: false);

    /// <summary>
    /// Opt-in raw-closure planning that requires each row's ArgumentIndex to identify the
    /// exact token in the response-expanded argv. Legacy StageAndPlan callers remain valid.
    /// </summary>
    public static StudioExternalEditorConfigRawClosurePlanV1 StageAndPlanIndexedV1(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioExternalEditorConfigRawInputV1> orderedInputs, CancellationToken token = default) =>
        StageAndPlanCore(capture, expected, responseBytes, expectedResponseSha256, orderedInputs,
            token, null, requireArgumentIndices: true);

    private static StudioExternalEditorConfigRawClosurePlanV1 StageAndPlanCore(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioExternalEditorConfigRawInputV1> orderedInputs, CancellationToken token,
        Action<ImmutableArray<string>>? preflight, bool requireArgumentIndices)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(orderedInputs);
        ArgumentNullException.ThrowIfNull(expected.OrderedSources);
        ArgumentNullException.ThrowIfNull(expected.OrderedAnalyzerConfigs);
        int count = orderedInputs.Count;
        int sourceCount = expected.OrderedSources.Count;
        int configCount = expected.OrderedAnalyzerConfigs.Count;
        if (count is < 1 or > MaximumInputs || sourceCount is < 1 or > MaximumInputs ||
            configCount is < 1 or > 256 || sourceCount + configCount > count)
            throw Refuse("Raw closure or scope inventory exceeds the bound.");

        var inputs = ImmutableArray.CreateBuilder<StudioExternalEditorConfigRawInputV1>(count);
        var pins = new StudioCompilerInputProjectionPinV1[count];
        long total = 0;
        int previousArgumentIndex = -1;
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var row = orderedInputs[i] ?? throw Refuse("Missing raw input.");
            if (row.InputOrdinal != i || row.Kind is not ("source" or "analyzerConfig" or "embeddedFile" or
                    "metadataReference" or "analyzer" or "additionalFile" or "sourceLink") ||
                row.ByteLength is < 0 or > MaximumFileBytes || row.Bytes.IsDefault ||
                row.Bytes.Length != row.ByteLength || row.ByteLength > MaximumAggregateBytes - total)
                throw Refuse("Raw input ordinal, role or byte bound is invalid.");
            if (requireArgumentIndices)
            {
                if (row.ArgumentIndex is not int argumentIndex || argumentIndex < 0 || argumentIndex <= previousArgumentIndex)
                    throw Refuse("Indexed raw closure requires unique increasing response token indices.");
                previousArgumentIndex = argumentIndex;
            }
            else if (row.ArgumentIndex is not null)
                throw Refuse("ArgumentIndex requires the explicit indexed raw-closure entry point.");
            _ = ExternalEditorConfigCaptureV1Reader.AbsoluteFilePath(row.Path, "raw input path");
            if (row.Sha256 is not { Length: 64 } ||
                !ExternalEditorConfigCscInputProjectionV1Reader.Sha256WithCancellation(
                    row.Bytes.AsSpan(), token).Equals(row.Sha256, StringComparison.Ordinal))
                throw Refuse("Raw input SHA-256 differs from its independent pin.");
            total += row.ByteLength;
            inputs.Add(row);
            pins[i] = new(row.Kind, row.Path) { ArgumentIndex = row.ArgumentIndex };
        }
        var frozen = inputs.MoveToImmutable();
        ValidatePathRoles(frozen);
        var sources = new StudioExternalEditorConfigScopeSourcePinV1[sourceCount];
        var configs = new StudioExternalEditorConfigScopeConfigPinV1[configCount];
        var sourceBytes = new StudioExternalEditorConfigScopeSourceBytesV1[sourceCount];
        for (int i = 0; i < sourceCount; i++)
        {
            var pin = expected.OrderedSources[i] ?? throw Refuse("Missing source pin.");
            var row = Match(frozen, pin.InputOrdinal, "source", pin.Path, pin.ByteLength, pin.Sha256);
            sources[i] = pin;
            sourceBytes[i] = new(pin.InputOrdinal, pin.Path, row.Bytes);
        }
        for (int i = 0; i < configCount; i++)
        {
            var pin = expected.OrderedAnalyzerConfigs[i] ?? throw Refuse("Missing config pin.");
            var row = Match(frozen, pin.InputOrdinal, "analyzerConfig", pin.Path, pin.ByteLength, pin.Sha256);
            if (pin.Bytes.IsDefault || !row.Bytes.AsSpan().SequenceEqual(pin.Bytes.AsSpan()))
                throw Refuse("Config material differs from the raw closure.");
            configs[i] = pin;
        }
        int sourceRows = frozen.Count(row => row.Kind == "source");
        int configRows = frozen.Count(row => row.Kind == "analyzerConfig");
        if (sourceRows != sourceCount || configRows != configCount)
            throw Refuse("Scope inventories do not cover the raw source and config rows.");
        var frozenExpected = expected with { OrderedSources = sources, OrderedAnalyzerConfigs = configs };
        ImmutableArray<int> argumentIndices = requireArgumentIndices
            ? ImmutableArray.CreateRange(frozen.Select(row => row.ArgumentIndex!.Value))
            : default;
        var projection = ExternalEditorConfigCompilerProjectionV1.StageAndPlanCore(capture, frozenExpected,
            sourceBytes, responseBytes, expectedResponseSha256, pins, frozen, argumentIndices, token, preflight);
        return new(projection, frozen);
    }

    private static void ValidatePathRoles(ImmutableArray<StudioExternalEditorConfigRawInputV1> inputs)
    {
        var paths = new Dictionary<string, StudioExternalEditorConfigRawInputV1>(StringComparer.OrdinalIgnoreCase);
        var embedded = new Dictionary<string, StudioExternalEditorConfigRawInputV1>(StringComparer.OrdinalIgnoreCase);
        var logicalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int sourceLinks = 0;
        foreach (var row in inputs)
        {
            if (row.Kind == "sourceLink" && ++sourceLinks > 1)
                throw Refuse("The packed profile permits exactly one SourceLink input.");
            if (row.Kind == "embeddedFile")
            {
                string name = row.Path[(row.Path.LastIndexOf('\\') + 1)..];
                if (!embedded.TryAdd(row.Path, row) || !logicalNames.Add(name))
                    throw Refuse("Embedded paths and logical file names must be unique.");
                continue;
            }
            if (paths.TryAdd(row.Path, row)) continue;
            var prior = paths[row.Path];
            // HB permits repeated analyzers only. All other primary roles must be unique.
            if (prior.Kind != "analyzer" || row.Kind != "analyzer" || !SameRaw(prior, row))
                throw Refuse("A canonical path has conflicting or repeated compiler roles.");
        }
        if (embedded.Count != 0 && sourceLinks != 1)
            throw Refuse("Embedded source roles require the packed SourceLink profile.");
        foreach (var row in embedded.Values)
        {
            if (!paths.TryGetValue(row.Path, out var source) || source.Kind != "source" || !SameRaw(source, row))
                throw Refuse("Embedded input does not match an independently pinned source.");
        }
    }

    private static bool SameRaw(StudioExternalEditorConfigRawInputV1 left, StudioExternalEditorConfigRawInputV1 right) =>
        left.ByteLength == right.ByteLength && left.Sha256 == right.Sha256 &&
        left.Bytes.AsSpan().SequenceEqual(right.Bytes.AsSpan());

    private static StudioExternalEditorConfigRawInputV1 Match(
        ImmutableArray<StudioExternalEditorConfigRawInputV1> inputs, int ordinal, string kind,
        string path, long length, string sha)
    {
        if ((uint)ordinal >= (uint)inputs.Length) throw Refuse("Scope ordinal is outside the raw closure.");
        var row = inputs[ordinal];
        if (row.Kind != kind || !row.Path.Equals(path, StringComparison.OrdinalIgnoreCase) ||
            row.ByteLength != length || row.Sha256 != sha)
            throw Refuse("Scope pin differs from the ordered raw closure.");
        return row;
    }

    private static InvalidDataException Refuse(string message) => new(message);
}
