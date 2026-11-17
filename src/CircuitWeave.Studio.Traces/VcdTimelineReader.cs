using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.Traces;

/// <summary>Value changes in VCD ticks, with vector values expanded to declared width; not hardware evidence.</summary>
public sealed record StudioVcdTransition(
    ulong Timestamp, string HierarchicalName, string VcdCode, string Value);

public sealed record StudioVcdTimeline(
    string SchemaVersion, StudioSignalCatalog Catalog,
    IReadOnlyList<StudioVcdTransition> Transitions, ulong LastTimestamp,
    bool Truncated = false);

/// <summary>
/// Backward-compatible bounded preview plus a public, separately paged streaming VCD index.
/// There is no full-file ReadAllLines call and no event-count-sized index allocation.
/// </summary>
public sealed class VcdTimelineReader
{
    private readonly VcdIndexedReader _reader = new();
    private readonly IVcdSignalCatalogReader? _catalogReader;
    public const string Schema = "cwstudio.vcd-timeline/v1";
    public const int MaxPreviewTransitions = 100_000;

    // Indexing is always validated by its own single-pass parser. A caller-supplied
    // header reader is honored only in the legacy preview, after exact cross-check
    // against the indexed file's declarations; mismatches fail closed.
    public VcdTimelineReader(IVcdSignalCatalogReader? catalogReader = null)
    {
        _catalogReader = catalogReader;
    }

    public Task<StudioLoadResult<VcdTimelineIndex>> BuildIndexAsync(
        string path, CancellationToken cancellationToken = default) =>
        _reader.BuildIndexAsync(path, cancellationToken);

    /// <summary>
    /// Inclusive [start,end] ticks. exactSignalId is ordinal, full hierarchy; aliases
    /// select their shared VCD code while retaining the requested name in the result.
    /// A page contains <= 4096 transitions. Cursor is valid only for the same index/range.
    /// </summary>
    public Task<StudioLoadResult<VcdRangePage>> ReadRangeAsync(
        VcdTimelineIndex index, ulong start, ulong end, string? exactSignalId = null,
        int pageSize = 1024, VcdRangeCursor? cursor = null,
        CancellationToken cancellationToken = default) =>
        _reader.ReadRangeAsync(index, start, end, exactSignalId, pageSize, cursor,
            cancellationToken);

    /// <summary>
    /// Legacy preview is capped at 100000 transition objects; use BuildIndexAsync and
    /// ReadRangeAsync for large files. Truncated means preview is not the complete waveform.
    /// </summary>
    public async Task<StudioLoadResult<StudioVcdTimeline>> ReadAsync(
        string path, CancellationToken cancellationToken = default)
    {
        StudioLoadResult<VcdTimelineIndex> built = await BuildIndexAsync(path, cancellationToken).ConfigureAwait(false);
        if (!built.Success || built.Value is null)
            return new(null, built.Error ?? "VCD indexing failed.");
        VcdTimelineIndex index = built.Value;
        StudioSignalCatalog catalog = index.Catalog;
        if (_catalogReader is not null)
        {
            StudioLoadResult<StudioSignalCatalog> read = await _catalogReader.ReadHeaderAsync(path, cancellationToken)
                .ConfigureAwait(false);
            if (!read.Success || read.Value is null)
                return new(null, read.Error ?? "Injected VCD catalog reader failed.");
            if (read.Value.SchemaVersion != index.Catalog.SchemaVersion ||
                !read.Value.Signals.SequenceEqual(index.Catalog.Signals))
                return new(null, "Injected VCD catalog mismatches indexed declarations.");
            catalog = read.Value;
        }
        List<StudioVcdTransition> changes = new List<StudioVcdTransition>(
            (int)Math.Min(index.EventCount, MaxPreviewTransitions));
        VcdRangeCursor? cursor = null;
        while (changes.Count < MaxPreviewTransitions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int size = Math.Min(VcdIndexedReader.MaxPageSize,
                MaxPreviewTransitions - changes.Count);
            StudioLoadResult<VcdRangePage> page = await ReadRangeAsync(index, 0, ulong.MaxValue,
                pageSize: size, cursor: cursor, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (!page.Success || page.Value is null)
                return new(null, page.Error ?? "VCD preview range query failed.");
            changes.AddRange(page.Value.Transitions);
            cursor = page.Value.NextCursor;
            if (cursor is null) break;
        }
        return new(new StudioVcdTimeline(Schema, catalog, changes,
            index.LastTimestamp, index.EventCount > MaxPreviewTransitions), null);
    }
}
