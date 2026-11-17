using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// UI-only, bounded hierarchy of published flattened hierarchical names.
/// Dots are a display convention, not proof of an independent VCD scope identity.
/// Prepared off the UI dispatcher and scoped to one accepted workspace instance.
/// </summary>
internal sealed class WaveformSignalHierarchy
{
    // A legal 100k-signal catalog can have 64 scope levels each: refuse to
    // materialize millions of visual nodes solely to browse flattened names.
    public const int MaxScopeNodes = 65536;
    private readonly IReadOnlyDictionary<string, string[]> _children;
    private readonly IReadOnlyDictionary<string, string> _aliases;

    public IReadOnlyDictionary<string, StudioSignalDescription> UniqueSignals { get; }
    public IReadOnlyList<string> ScopePaths { get; }
    public bool ScopeTruncated { get; }

    private WaveformSignalHierarchy(
        IReadOnlyDictionary<string, StudioSignalDescription> unique,
        IReadOnlyDictionary<string, string[]> children,
        IReadOnlyDictionary<string, string> aliases,
        IReadOnlyList<string> scopes, bool truncated)
    {
        UniqueSignals = unique;
        _children = children;
        _aliases = aliases;
        ScopePaths = scopes;
        ScopeTruncated = truncated;
    }

    public static WaveformSignalHierarchy Build(StudioSignalCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        Dictionary<string, StudioSignalDescription> unique =
            new(StringComparer.Ordinal);
        HashSet<string> duplicates = new(StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> children = new(StringComparer.Ordinal);
        Dictionary<string, List<string>> aliases = new(StringComparer.Ordinal);
        HashSet<string> paths = new(StringComparer.Ordinal);
        bool scopeTruncated = false;
        foreach (StudioSignalDescription signal in catalog.Signals)
        {
            if (!duplicates.Contains(signal.HierarchicalName) &&
                !unique.TryAdd(signal.HierarchicalName, signal))
            {
                unique.Remove(signal.HierarchicalName);
                duplicates.Add(signal.HierarchicalName);
            }
            if (!aliases.TryGetValue(signal.VcdCode, out List<string>? names))
            {
                names = new List<string>();
                aliases.Add(signal.VcdCode, names);
            }
            if (names.Count < 12) names.Add(signal.HierarchicalName);

            string parent = "";
            int start = 0;
            while (start < signal.HierarchicalName.Length)
            {
                int delimiter = signal.HierarchicalName.IndexOf('.', start);
                if (delimiter < 0) break;
                if (delimiter == start) { start++; continue; }
                string current = signal.HierarchicalName[..delimiter];
                if (current.Length > 1024) break;
                if (!paths.Contains(current) && paths.Count >= MaxScopeNodes)
                {
                    scopeTruncated = true;
                    break; // keep the already admitted prefix tree, not fake depth
                }
                paths.Add(current);
                if (!children.TryGetValue(parent, out HashSet<string>? entries))
                {
                    entries = new HashSet<string>(StringComparer.Ordinal);
                    children.Add(parent, entries);
                }
                entries.Add(current);
                parent = current;
                start = delimiter + 1;
            }
        }
        return new WaveformSignalHierarchy(
            unique,
            children.ToDictionary(pair => pair.Key,
                pair => pair.Value.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal),
            aliases.ToDictionary(pair => pair.Key,
                pair => string.Join(", ", pair.Value), StringComparer.Ordinal),
            paths.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            scopeTruncated);
    }

    public IReadOnlyList<string> Children(string? parent) =>
        _children.TryGetValue(parent ?? "", out string[]? nodes) ? nodes : Array.Empty<string>();

    public string AliasNotice(string code) =>
        _aliases.TryGetValue(code, out string? names)
            ? "Same VCD code aliases: " + names + " (at most 12 shown; no inferred net relation)"
            : "Aliases unavailable; no inferred net relation";

    public static string? Parent(string? scope)
    {
        if (string.IsNullOrWhiteSpace(scope) || scope == "(root)") return null;
        int dot = scope.LastIndexOf('.');
        return dot < 0 ? null : scope[..dot];
    }
}
