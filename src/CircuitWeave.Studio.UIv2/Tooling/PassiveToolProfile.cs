using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Tooling;

/// <summary>Machine-local presentation snapshot. Not project evidence or host approval.</summary>
public sealed record ToolProfileRow(
    string Id, string Version, string ExecutablePath, string ExecutableSha256,
    ToolReadiness Readiness, string ReasonCode,
    string? RuntimeDirectory, string? RuntimeIdentity,
    IReadOnlyList<KeyValuePair<string, string>> RuntimePins);

public sealed record ToolProfileSnapshot(
    ExternalToolStartupSettings? Settings, ToolReadiness Readiness, string ReasonCode,
    IReadOnlyList<ToolProfileRow> Pins, string Guidance)
{
    public static ToolProfileSnapshot NotLoaded { get; } =
        new(null, ToolReadiness.NotInspected, "TOOL_NOT_RUN", [], "Open Tool Center to inspect local setup.");
    public ExternalToolStartupSettings? CurrentSettings =>
        Readiness == ToolReadiness.Stale ? null : Settings;

    // This UI has no approved-host adapter. A matching SHA never supplies consent.
    public string Approval => "NotRun";
    public bool CanApproveOrRun => false;
}

internal sealed record ToolProfileDetailsSelection(
    ExternalToolStartupSettings Settings, string ToolId, int Page = 0)
{
    public const int PageSize = 16;

    public ToolProfileRow? Resolve(ToolProfileSnapshot snapshot) =>
        ReferenceEquals(Settings, snapshot.Settings) && snapshot.Readiness != ToolReadiness.Stale
            ? snapshot.Pins.FirstOrDefault(row =>
                string.Equals(row.Id, ToolId, StringComparison.OrdinalIgnoreCase))
            : null;

    public static int LastPage(ToolProfileRow row) =>
        Math.Max(0, (row.RuntimePins.Count - 1) / PageSize);

    public static IReadOnlyList<KeyValuePair<string, string>> RuntimePage(ToolProfileRow row,
        int page) => row.RuntimePins.Skip(Math.Clamp(page, 0, LastPage(row)) * PageSize)
            .Take(PageSize).ToArray();
}

/// <summary>
/// Only projects public ToolProviders contracts. No profile JSON parsing, process,
/// host registration, filesystem traversal, or caller-supplied execution limits.
/// </summary>
public static class PassiveToolProfile
{
    public static ToolProfileSnapshot FromSettings(ExternalToolStartupSettings settings,
        bool profileFileExists)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Profile is null)
            return new(settings, profileFileExists ? ToolReadiness.Blocked : ToolReadiness.NotFound,
                profileFileExists ? "TOOL_PROFILE_REFUSED" : "TOOL_PROFILE_NOT_FOUND", [],
                ExternalToolSetupGuidance.BuildMessage(AppContext.BaseDirectory, settings));

        ToolReadiness state = settings.Problem is null
            ? ToolReadiness.Configured : ToolReadiness.Blocked;
        ToolProfileRow[] pins = settings.Profile.Tools.Take(32).Select(pin =>
        {
            (string? directory, string? identity, IReadOnlyList<KeyValuePair<string, string>> files) =
                Runtime(settings.Profile, pin.Id);
            return new ToolProfileRow(pin.Id, pin.Version, pin.ExecutablePath,
                pin.ExecutableSha256, state,
                settings.Problem is null ? "TOOL_PIN_CONFIGURED_NOT_INSPECTED" : "TOOL_SETUP_BLOCKED",
                directory, identity, files);
        }).ToArray();
        return new(settings, state, settings.Problem is null
            ? "TOOL_PROFILE_CONFIGURED_NOT_APPROVED" : "TOOL_PROFILE_BLOCKED", pins,
            settings.NeedsSetup
                ? ExternalToolSetupGuidance.BuildMessage(AppContext.BaseDirectory, settings)
                : "Configured pins are only local observations; explicit SHA inspection and separate host approval are required.");
    }

    public static ToolProfileSnapshot MarkStale(ToolProfileSnapshot current) =>
        current.Settings is null ? current : current with
        {
            Readiness = ToolReadiness.Stale,
            ReasonCode = "TOOL_PROFILE_REFRESH_PENDING",
            Pins = current.Pins.Select(p => p with
            {
                Readiness = ToolReadiness.Stale,
                ReasonCode = "TOOL_PIN_STALE"
            }).ToArray()
        };

    public static ToolProfileSnapshot RecordInspection(ToolProfileSnapshot current,
        string id, DeclaredExecutableObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (current.Readiness != ToolReadiness.Configured ||
            current.Settings?.Profile is not { } profile) return current;
        ToolProfileRow? row = current.Pins.SingleOrDefault(x =>
            string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        ExternalToolProfileEntry? pin = profile.Tools.SingleOrDefault(x =>
            string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        if (row is null || pin is null) return current;
        bool matches = observation.WindowsX64Pe &&
            ExternalToolProfileReader.MatchesObservation(pin, pin.Id, observation);
        return ReplaceRow(current, row with
        {
            Readiness = matches ? ToolReadiness.Inspected : ToolReadiness.Blocked,
            ReasonCode = matches ? "TOOL_SHA_PE_INSPECTED_NO_APPROVAL" : "TOOL_SHA_OR_PE_MISMATCH"
        });
    }

    public static ToolProfileSnapshot RefuseInspection(ToolProfileSnapshot current,
        string id, string reasonCode)
    {
        if (current.Readiness != ToolReadiness.Configured) return current;
        ToolProfileRow? row = current.Pins.SingleOrDefault(x =>
            string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        return row is null ? current : ReplaceRow(current, row with
        {
            Readiness = ToolReadiness.Blocked, ReasonCode = reasonCode
        });
    }

    private static ToolProfileSnapshot ReplaceRow(ToolProfileSnapshot snapshot, ToolProfileRow replacement) =>
        snapshot with
        {
            Pins = snapshot.Pins.Select(row =>
                string.Equals(row.Id, replacement.Id, StringComparison.OrdinalIgnoreCase)
                    ? replacement : row).ToArray()
        };

    private static (string?, string?, IReadOnlyList<KeyValuePair<string, string>>) Runtime(
        ExternalToolProfile profile, string id)
    {
        // Only typed direct-DLL/profile inventories, never a guessed loader closure.
        return id.ToLowerInvariant() switch
        {
            "gtkwave" when profile.GtkWaveRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray()),
            "oss-cad-suite" when profile.YosysRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray()),
            "circt" when profile.CirctRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray()),
            "circt-firtool" when profile.CirctFirtoolRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray()),
            "graphviz" when profile.GraphvizRuntime is { } r =>
                (r.PluginDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray()),
            "vvp" when profile.VvpRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray()),
            "iverilog" when profile.IverilogRuntime is { } r =>
                (r.SuiteRoot, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray()),
            "verilator" when profile.VerilatorRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray()),
            _ => (null, null, Array.Empty<KeyValuePair<string, string>>())
        };
    }
}
