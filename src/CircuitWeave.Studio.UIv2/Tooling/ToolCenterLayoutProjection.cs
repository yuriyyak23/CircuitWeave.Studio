using CircuitWeave.Studio.UIv2.Integrations;

namespace CircuitWeave.Studio.UIv2.Tooling;

internal enum ToolCenterLayoutMode { Wide, Compact }

internal static class ToolCenterLayoutProjection
{
    internal const double CompactWidthDip = 760;

    internal static ToolCenterLayoutMode ForWidth(double widthDip) =>
        double.IsFinite(widthDip) && widthDip < CompactWidthDip
            ? ToolCenterLayoutMode.Compact
            : ToolCenterLayoutMode.Wide;
}

internal enum ToolCatalogSort { Catalog, Name, Readiness }

// Display-only join, not a registry or permission to execute.
internal sealed record ToolCatalogRow(string Key, ToolRouteDefinition? Route,
    string ComponentId, ToolProfileRow? Pin, ToolReadiness Readiness, string ReasonCode)
{
    internal string Name => Route?.Name ?? ComponentId;
    internal string Stages => Route?.Stages ?? "Not mapped";
    internal string Policy => Route?.Policy ?? "Profile-only component; no catalog route established";
}

internal static class ToolCatalogProjection
{
    internal const int MaximumQuery = 128;

    internal static IReadOnlyList<ToolCatalogRow> Build(ToolProfileSnapshot snapshot)
    {
        var pins = snapshot.Pins.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        HashSet<string> consumed = new(StringComparer.OrdinalIgnoreCase);
        List<ToolCatalogRow> rows = [];
        bool incomplete = (snapshot.Settings?.Profile?.Tools.Count ?? 0) > snapshot.Pins.Count;
        bool stale = snapshot.Readiness == ToolReadiness.Stale;

        void Add(ToolRouteDefinition? route, string id)
        {
            consumed.Add(id);
            string key = (route is null ? "profile:" : "catalog:" + route.Id + ":") + id.ToLowerInvariant();
            if (pins.TryGetValue(id, out var matches))
            {
                if (matches.Length != 1)
                {
                    rows.Add(new(key, route, id, null, ToolReadiness.Blocked, "TOOL_PIN_AMBIGUOUS"));
                    return;
                }
                var pin = matches[0];
                rows.Add(new(key, route, pin.Id, pin, stale ? ToolReadiness.Stale : pin.Readiness,
                    stale ? "TOOL_PIN_STALE" : pin.ReasonCode));
                return;
            }

            // Missing pin is not evidence that an executable or a producer is absent.
            string reason = stale ? "TOOL_PROFILE_REFRESH_PENDING"
                : incomplete ? "TOOL_PIN_NOT_OBSERVED_IN_BOUNDED_SNAPSHOT"
                : snapshot.CurrentSettings?.Profile is not null ? "TOOL_NO_LOCAL_PIN_CONFIGURED"
                : "TOOL_NO_CURRENT_PIN_OBSERVED";
            rows.Add(new(key, route, id, null,
                stale ? ToolReadiness.Stale : ToolReadiness.NotInspected, reason));
        }

        foreach (ToolRouteDefinition route in ToolRouteCatalog.All)
        {
            // Known profile component IDs from existing ToolProviders contracts.
            switch (route.Id)
            {
                case "circt": Add(route, "circt"); Add(route, "circt-firtool"); break;
                case "iverilog": Add(route, "iverilog"); Add(route, "vvp"); break;
                case "verible": Add(route, "verible"); Add(route, "verible-format"); break;
                case "yosys":
                    Add(route, "oss-cad-suite");
                    if (pins.ContainsKey(route.Id)) Add(route, route.Id);
                    break;
                default: Add(route, route.Id); break;
            }
        }
        foreach (string id in pins.Keys.Where(id => !consumed.Contains(id))
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase))
            Add(null, id);
        return rows.ToArray();
    }

    internal static string BoundQuery(string query) => query[..Math.Min(query.Length, MaximumQuery)];

    internal static IReadOnlyList<ToolCatalogRow> Apply(IReadOnlyList<ToolCatalogRow> rows,
        string query, ToolReadiness? readiness, ToolCatalogSort sort)
    {
        string needle = BoundQuery(query).Trim();
        bool Match(string? value) => value?.Contains(needle, StringComparison.OrdinalIgnoreCase) == true;
        IEnumerable<ToolCatalogRow> result = rows.Where(row =>
            (readiness is null || row.Readiness == readiness) &&
            (needle.Length == 0 || Match(row.Name) || Match(row.ComponentId) ||
             Match(row.Stages) || Match(row.Policy) || Match(row.ReasonCode) ||
             Match(row.Readiness.ToString()) || Match(row.Pin?.Version)));
        if (sort == ToolCatalogSort.Name)
            result = result.OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.ComponentId, StringComparer.OrdinalIgnoreCase);
        else if (sort == ToolCatalogSort.Readiness)
            result = result.OrderBy(row => row.Readiness)
                .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.ComponentId, StringComparer.OrdinalIgnoreCase);
        return result.ToArray();
    }
}
