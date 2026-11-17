using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>
/// One worker-owned page of a published catalog. Search never scans the
/// (potentially 100k signal) catalog inside WinUI/Reactor Render.
/// </summary>
public sealed record WaveformSignalSearchPage(
    IReadOnlyList<StudioSignalDescription> Signals, int Page, bool HasNext);

/// <summary>
/// A deterministic, cancellable, capped search over admitted signal identities.
/// Scope filtering is ordinal; names can be searched case-insensitively for UX,
/// but an exact VCD code always uses ordinal equality, never substring joins.
/// </summary>
public static class WaveformSignalSearch
{
    public const int PageSize = 6;
    public const int MaxCatalogSignals = 100_000;

    public static WaveformSignalSearchPage Find(StudioSignalCatalog catalog,
        string scope, string query, int page, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(query);
        if (catalog.Signals.Count > MaxCatalogSignals || page < 0 ||
            (long)page * PageSize > MaxCatalogSignals ||
            scope.Length > 1024 || query.Length > 256)
            throw new InvalidDataException("Signal browser request exceeds bounded catalog limits.");

        string term = query.Trim();
        bool codeOnly = term.StartsWith("code:", StringComparison.OrdinalIgnoreCase);
        string code = codeOnly ? term[5..] : term;
        string prefix = scope.Length == 0 ? "" : scope + ".";
        int skip = page * PageSize;
        int matched = 0;
        List<StudioSignalDescription> rows = new(PageSize);
        bool hasNext = false;

        foreach (StudioSignalDescription signal in catalog.Signals)
        {
            if ((matched & 63) == 0) token.ThrowIfCancellationRequested();
            if (scope.Length != 0 &&
                !signal.HierarchicalName.StartsWith(prefix, StringComparison.Ordinal))
                continue;
            if (term.Length > 0 && !(string.Equals(signal.VcdCode, code, StringComparison.Ordinal) ||
                (!codeOnly && signal.HierarchicalName.Contains(term, StringComparison.OrdinalIgnoreCase))))
                continue;
            if (matched >= skip + PageSize) { hasNext = true; break; }
            if (matched >= skip) rows.Add(signal);
            matched++;
        }

        token.ThrowIfCancellationRequested();
        return new(rows.ToArray(), page, hasNext);
    }
}
