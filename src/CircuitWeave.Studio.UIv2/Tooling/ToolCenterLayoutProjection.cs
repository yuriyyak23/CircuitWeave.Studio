using CircuitWeave.Studio.ToolProviders.External;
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

internal enum ToolCatalogSort { Catalog, Name, Readiness, Observation }

// Display-only join, not a registry or permission to execute.
internal sealed record ToolCatalogRow(string Key, ToolRouteDefinition? Route,
    string ComponentId, ToolProfileRow? Pin, ToolReadiness Readiness, string ReasonCode)
{
    internal string Name => Route?.Name ?? ComponentId;
    internal string Stages => Route?.Stages ?? "Not mapped";
    internal string Policy => Route?.Policy ?? "Profile-only component; no catalog route established";
    internal ToolExecutableDiagnostic? Observation =>
        Readiness != ToolReadiness.Stale && Pin?.ExecutableDiagnostic is { } observation &&
        string.Equals(observation.Id, Pin.Id, StringComparison.Ordinal) ? observation : null;
    internal ToolExecutableOutcome Outcome => Observation?.Outcome ?? ToolExecutableOutcome.NotRun;
    internal string Guidance => Readiness == ToolReadiness.Stale ? "Refresh the current local profile; old observations are not current."
        : ReasonCode == "TOOL_PIN_AMBIGUOUS" ? "Correct duplicate component IDs in the local profile; no action is offered."
        : ReasonCode == "TOOL_PIN_NOT_OBSERVED_IN_BOUNDED_SNAPSHOT" ? "Review the bounded profile inventory; this component is unknown."
        : Pin is null ? "No current executable pin observed; review setup or the producer-owned route. This is not proof of absence."
        : Outcome switch
        {
            ToolExecutableOutcome.Matched => "SHA/PE matched; runtime, CLI behavior and approval are separate.",
            ToolExecutableOutcome.IdentityMismatch => "Review the exact pinned file and trusted setup source; do not silently replace the pin.",
            ToolExecutableOutcome.UnsupportedPe => "Review the declared executable platform; Windows x64 PE was not established.",
            ToolExecutableOutcome.NotFound => "Review the configured file path and installation.",
            ToolExecutableOutcome.AccessDenied => "Review read permissions on the configured file and directories.",
            ToolExecutableOutcome.ReadFailed => "Review file readability, size and validation diagnostics.",
            ToolExecutableOutcome.TimedOut => "Review local storage responsiveness; retry only after the previous reader drains.",
            ToolExecutableOutcome.Cancelled => "The observation was cancelled; retry explicitly when idle.",
            _ => "Inspect the pinned executable when the existing inspection action is available."
        };
}

// Reactor memo equality is exact object identity, never record/value equality or path equality.
internal sealed class ToolCatalogMemoKey(ToolProfileSnapshot snapshot) : IEquatable<ToolCatalogMemoKey>
{
    internal ToolProfileSnapshot Snapshot { get; } = snapshot;
    public bool Equals(ToolCatalogMemoKey? other) => other is not null &&
        ReferenceEquals(Snapshot, other.Snapshot);
    public override bool Equals(object? other) => other is ToolCatalogMemoKey key && Equals(key);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Snapshot);
}

internal sealed record ToolInventoryCoverage(int Rows, int PinnedRows, int Matched, int Refused,
    int NotRun, int Stale, int UnpinnedOrAmbiguous, DateTimeOffset? LatestObservationUtc)
{
    internal static ToolInventoryCoverage From(IReadOnlyList<ToolCatalogRow> rows)
    {
        ToolCatalogRow[] current = rows.Where(row => row.Readiness != ToolReadiness.Stale && row.Pin is not null).ToArray();
        int matched = current.Count(row => row.Outcome == ToolExecutableOutcome.Matched);
        int notRun = current.Count(row => row.Outcome == ToolExecutableOutcome.NotRun);
        return new(rows.Count, current.Length, matched, current.Length - matched - notRun, notRun,
            rows.Count(row => row.Readiness == ToolReadiness.Stale),
            rows.Count(row => row.Readiness != ToolReadiness.Stale && row.Pin is null),
            current.Select(row => row.Observation?.CheckedUtc).Max());
    }
}

internal enum ToolWslDeclarationState { NoCurrentProfile, NotDeclared, Declared }

// A typed profile declaration, never an observation of WSL availability, lock bytes, or a Linux process.
internal sealed record ToolWslDeclaration(string Id, string Name, ToolWslDeclarationState State,
    string? Distribution, string? Directory, string? DeclaredVersion,
    string? IdentitySha256, string? LockPath, string? LockSha256, int? DeclaredFileCount);

internal static class ToolWslInventory
{
    internal static IReadOnlyList<ToolWslDeclaration> From(ToolProfileSnapshot snapshot)
    {
        ExternalToolProfile? profile = snapshot.CurrentSettings?.Profile;
        ToolWslDeclaration Absent(string id, string name) => new(id, name,
            profile is null ? ToolWslDeclarationState.NoCurrentProfile : ToolWslDeclarationState.NotDeclared,
            null, null, null, null, null, null, null);
        return
        [
            profile?.YosysWslRuntime is { } yosys
                ? new("yosys-wsl", "Yosys / WSL", ToolWslDeclarationState.Declared, yosys.Distribution,
                    yosys.RuntimeDirectory, yosys.ExpectedVersionOutput, yosys.IdentitySha256,
                    null, null, yosys.FileSha256.Count)
                : Absent("yosys-wsl", "Yosys / WSL"),
            profile?.NextpnrWslRuntime is { } nextpnr
                ? new("nextpnr-wsl", "nextpnr / WSL", ToolWslDeclarationState.Declared, null,
                    nextpnr.RuntimeDirectory, nextpnr.ExpectedVersion, nextpnr.IdentitySha256,
                    nextpnr.LockFilePath, nextpnr.LockFileSha256, null)
                : Absent("nextpnr-wsl", "nextpnr / WSL"),
            profile?.OpenRoadWslRuntime is { } road
                ? new("openroad-wsl", "OpenROAD / WSL", ToolWslDeclarationState.Declared, road.Distribution,
                    road.RuntimeDirectory, road.ExpectedVersion, road.IdentitySha256,
                    road.LockFilePath, road.LockFileSha256, null)
                : Absent("openroad-wsl", "OpenROAD / WSL"),
            profile?.OpenStaWslRuntime is { } sta
                ? new("opensta-wsl", "OpenSTA / WSL", ToolWslDeclarationState.Declared, sta.Distribution,
                    sta.RuntimeDirectory, sta.ExpectedVersion, sta.IdentitySha256,
                    sta.LockFilePath, sta.LockFileSha256, null)
                : Absent("opensta-wsl", "OpenSTA / WSL")
        ];
    }
}

internal static class ToolCatalogProjection
{
    internal const int MaximumQuery = 128;

    internal static IReadOnlyList<ToolCatalogRow> Build(ToolProfileSnapshot snapshot)
    {
        Dictionary<string, ToolProfileRow[]> pins = snapshot.Pins.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        HashSet<string> consumed = new(StringComparer.OrdinalIgnoreCase);
        List<ToolCatalogRow> rows = [];
        bool incomplete = (snapshot.Settings?.Profile?.Tools.Count ?? 0) > snapshot.Pins.Count;
        bool stale = snapshot.Readiness == ToolReadiness.Stale;

        void Add(ToolRouteDefinition? route, string id)
        {
            consumed.Add(id);
            string key = (route is null ? "profile:" : "catalog:" + route.Id + ":") + id.ToLowerInvariant();
            if (pins.TryGetValue(id, out ToolProfileRow[]? matches))
            {
                if (matches.Length != 1)
                {
                    rows.Add(new(key, route, id, null, ToolReadiness.Blocked, "TOOL_PIN_AMBIGUOUS"));
                    return;
                }
                ToolProfileRow pin = matches[0];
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

    // Same existing manual-action gates, with exact unique current pin and profile identity.
    // The SHELL callback still owns actual admission and revalidation.
    internal static bool CanInspect(ToolProfileSnapshot snapshot, ToolProfileRow? pin,
        bool loading, bool inspecting)
    {
        if (loading || inspecting || pin is null || snapshot.Readiness != ToolReadiness.Configured ||
            snapshot.CurrentSettings?.Profile is not { } profile ||
            pin.Readiness is not (ToolReadiness.Configured or ToolReadiness.Inspected or ToolReadiness.Blocked) ||
            snapshot.Pins.Count(row => string.Equals(row.Id, pin.Id, StringComparison.OrdinalIgnoreCase)) != 1 ||
            !snapshot.Pins.Any(row => ReferenceEquals(row, pin)))
            return false;
        ExternalToolProfileEntry[] entries = profile.Tools.Where(entry =>
            string.Equals(entry.Id, pin.Id, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return entries.Length == 1 && string.Equals(entries[0].Id, pin.Id, StringComparison.Ordinal) &&
            string.Equals(entries[0].ExecutablePath, pin.ExecutablePath, StringComparison.Ordinal) &&
            string.Equals(entries[0].ExecutableSha256, pin.ExecutableSha256, StringComparison.Ordinal) &&
            string.Equals(entries[0].Version, pin.Version, StringComparison.Ordinal);
    }

    internal static IReadOnlyList<ToolCatalogRow> Apply(IReadOnlyList<ToolCatalogRow> rows,
        string query, ToolReadiness? readiness, ToolCatalogSort sort, ToolExecutableOutcome? outcome = null)
    {
        string needle = BoundQuery(query).Trim();
        bool Match(string? value) => value?.Contains(needle, StringComparison.OrdinalIgnoreCase) == true;
        IEnumerable<ToolCatalogRow> result = rows.Where(row =>
            (readiness is null || row.Readiness == readiness) &&
            (outcome is null || row.Outcome == outcome) &&
            (needle.Length == 0 || Match(row.Name) || Match(row.ComponentId) ||
             Match(row.Stages) || Match(row.Policy) || Match(row.ReasonCode) ||
             Match(row.Readiness.ToString()) || Match(row.Pin?.Version) ||
             Match(row.Outcome.ToString()) || Match(row.Observation?.ReasonCode)));
        if (sort == ToolCatalogSort.Name)
            result = result.OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.ComponentId, StringComparer.OrdinalIgnoreCase);
        else if (sort == ToolCatalogSort.Readiness)
            result = result.OrderBy(row => row.Readiness)
                .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.ComponentId, StringComparer.OrdinalIgnoreCase);
        else if (sort == ToolCatalogSort.Observation)
            result = result.OrderBy(row => row.Outcome)
                .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.ComponentId, StringComparer.OrdinalIgnoreCase);
        return result.ToArray();
    }
}
