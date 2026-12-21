using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Tooling;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>Bounded local setup inspector; no host adapter, approval or EDA launch.</summary>
internal sealed class ToolCenterWorkspacePage : Component<ToolCenterPageProps>
{
    public override Element Render()
    {
        (double viewportWidth, Action<double> setViewportWidth) = UseState(1000d);
        bool compact = ToolCenterLayoutProjection.ForWidth(viewportWidth) == ToolCenterLayoutMode.Compact;
        (ToolProfileDetailsSelection? selection, Action<ToolProfileDetailsSelection?> setSelection) =
            UseState<ToolProfileDetailsSelection?>(null);
        (string? query, Action<string>? setQuery) = UseState("");
        (int statusFilter, Action<int>? setStatusFilter) = UseState(0);
        (int sortIndex, Action<int>? setSortIndex) = UseState(0);
        (int outcomeFilter, Action<int>? setOutcomeFilter) = UseState(0);
        (bool showWsl, Action<bool>? setShowWsl) = UseState(false);
        ToolReadiness[] statuses = Enum.GetValues<ToolReadiness>();
        string[] statusLabels = ["All readiness states", .. statuses.Select(s => s.ToString())];
        ToolExecutableOutcome[] outcomes = Enum.GetValues<ToolExecutableOutcome>();
        string[] outcomeLabels = ["All executable observations", .. outcomes.Select(s => s.ToString())];
        string[] sortLabels = ["Catalog order", "Tool name", "Readiness", "Executable observation"];
        ToolReadiness? readiness = statusFilter > 0 && statusFilter <= statuses.Length
            ? statuses[statusFilter - 1] : null;
        ToolProfileSnapshot snapshot = Props.Profile;
        ToolExecutableOutcome? outcome = outcomeFilter > 0 && outcomeFilter <= outcomes.Length
            ? outcomes[outcomeFilter - 1] : null;
        ToolCatalogMemoKey memoKey = new ToolCatalogMemoKey(snapshot);
        (IReadOnlyList<ToolCatalogRow> Rows, ToolInventoryCoverage Coverage, IReadOnlyList<ToolWslDeclaration> Wsl) inventory = UseMemo(() =>
        {
            IReadOnlyList<ToolCatalogRow> rows = ToolCatalogProjection.Build(snapshot);
            return (Rows: rows, Coverage: ToolInventoryCoverage.From(rows), Wsl: ToolWslInventory.From(snapshot));
        }, new object[] { memoKey });
        IReadOnlyList<ToolCatalogRow> catalog = inventory.Rows;
        ToolInventoryCoverage coverage = inventory.Coverage;
        IReadOnlyList<ToolCatalogRow> visible = UseMemo(() => ToolCatalogProjection.Apply(catalog, query, readiness,
            (ToolCatalogSort)Math.Clamp(sortIndex, 0, sortLabels.Length - 1), outcome),
            new object[] { memoKey, query, statusFilter, sortIndex, outcomeFilter });
        ExternalToolStartupSettings? settings = snapshot.CurrentSettings;
        ToolProfileRow? selected = selection?.Resolve(snapshot);
        if (selected is not null && !catalog.Any(row => ReferenceEquals(row.Pin, selected) &&
            row.Readiness != ToolReadiness.Stale))
            selected = null; // ambiguous/unavailable rows must not expose an actionable old selection.
        int lastPage = selected is null ? 0 : ToolProfileDetailsSelection.LastPage(selected);
        int page = Math.Clamp(selection?.Page ?? 0, 0, lastPage);
        string installRoot = !string.IsNullOrWhiteSpace(settings?.ReportPath)
            ? Path.GetDirectoryName(settings.ReportPath) ?? "(unknown)" : "(unknown)";
        string PathText(string? value) => UiSafetyPolicy.Preview(
            string.IsNullOrWhiteSpace(value) ? "(not found / not selected)" : value, 200);

        Element Details() => selected is null ? TextBlock("Choose Details on a configured tool to review fixed pins.")
            .FontSize(12).Opacity(0.7)
            : VStack(5,
                TextBlock("Selected profile pin · " + PathText(selected.Id)).Bold(),
                Button("Recheck selected SHA", () => Props.Inspect(selected.Id))
                    .IsEnabled(ToolCatalogProjection.CanInspect(snapshot, selected, Props.Loading, Props.Inspecting))
                    .AutomationName("Recheck selected pinned executable " + selected.Id),
                TextBlock("Executable: " + PathText(selected.ExecutablePath)).FontSize(12),
                TextBlock("Declared version: " + PathText(selected.Version)).FontSize(12),
                TextBlock("Declared executable SHA-256: " + selected.ExecutableSha256).FontSize(11),
                TextBlock("Observed CLI version: NotRun in passive inspection").FontSize(12),
                selected.ExecutableDiagnostic is { } observation &&
                string.Equals(observation.Id, selected.Id, StringComparison.Ordinal)
                    ? VStack(3,
                        TextBlock("Executable observation: " + observation.Outcome + " · " +
                            observation.ReasonCode).FontSize(12),
                        TextBlock("Last check (UTC): " + (observation.CheckedUtc?.ToString("u") ?? "NotRun")).FontSize(12),
                        TextBlock("Observed SHA-256: " + PathText(observation.ObservedSha256)).FontSize(11),
                        TextBlock("Windows x64 PE: " + (observation.WindowsX64Pe?.ToString() ?? "NotRun") +
                            " · bytes: " + (observation.ObservedBytes?.ToString() ?? "NotRun")).FontSize(12))
                    : TextBlock("Executable observation: NotRun").FontSize(12),
                TextBlock("Runtime directory: " + PathText(selected.RuntimeDirectory)).FontSize(12),
                TextBlock("Runtime identity SHA-256: " + PathText(selected.RuntimeIdentity)).FontSize(11),
                selected.EmbeddedRuntimeSummary is { } embeddedRuntime
                    ? TextBlock("Embedded runtime: " + UiSafetyPolicy.Preview(embeddedRuntime, 240)).FontSize(12)
                    : Empty(),
                selected.TargetDataIdentity is { } targetDataIdentity
                    ? VStack(3,
                        TextBlock("Declared target-data identity SHA-256: " +
                            UiSafetyPolicy.Preview(targetDataIdentity, 64)).FontSize(11),
                        TextBlock("Declared target-data pins: " +
                            (selected.TargetDataPins?.Count ?? 0) +
                            " · separate from runtime identity; not target admission").FontSize(12),
                        ForEach(selected.TargetDataPins ?? [], (pin, i) =>
                            TextBlock(PathText(pin.Key) + " · " + UiSafetyPolicy.Preview(pin.Value, 64))
                                .FontSize(11).WithKey("target-data-" + i)))
                    : Empty(),
                TextBlock("Typed direct-runtime pins: " + selected.RuntimePins.Count +
                    " · inventory only, not loader closure").FontSize(12),
                ForEach(ToolProfileDetailsSelection.RuntimePage(selected, page), (pin, i) =>
                    TextBlock(PathText(pin.Key) + " · " + UiSafetyPolicy.Preview(pin.Value, 64))
                        .FontSize(11).WithKey(i.ToString())),
                lastPage > 0
                    ? HStack(8,
                        Button("Previous", () => setSelection(selection! with { Page = page - 1 }))
                            .IsEnabled(page > 0)
                            .AutomationName("Previous page of declared runtime pins"),
                        TextBlock($"Page {page + 1} of {lastPage + 1}").FontSize(12),
                        Button("Next", () => setSelection(selection! with { Page = page + 1 }))
                            .IsEnabled(page < lastPage)
                            .AutomationName("Next page of declared runtime pins"))
                    : Empty(),
                TextBlock("Approval: NotRun for passive inspection · active actions require separate existing host approval.")
                    .Bold().FontSize(12));

        Element ChooseProfile = Button("Choose profile JSON…", Props.BrowseProfile)
            .IsEnabled(!Props.Loading && !Props.Inspecting)
            .AutomationName("Choose and save local external tool profile path for passive inspection");
        Element Refresh = Button("Refresh passive inventory", Props.Refresh)
            .IsEnabled(!Props.Loading && !Props.Inspecting)
            .AutomationName("Refresh local tool setup without starting processes");
        Element CheckAll = Button("Check all · passive SHA", () => Props.InspectAll?.Invoke())
            .IsEnabled(Props.InspectAll is not null && !Props.Loading && !Props.Inspecting)
            .AutomationName("Check all configured executable pins without starting processes");
        Element OpenSetup = Button("Settings & Setup", Props.OpenSetup)
            .AutomationName("Open setup wizard and recent publications");
        Element CancelInspection = Button("Cancel inspection", Props.CancelInspection)
            .IsEnabled(Props.Inspecting)
            .AutomationName("Cancel executable SHA inspection; no approval is granted");

        Element Toolbar = compact
            ? VStack(6, ChooseProfile, Refresh, CheckAll, CancelInspection, OpenSetup)
            : VStack(6, HStack(9, ChooseProfile, Refresh, OpenSetup),
                HStack(9, CheckAll, CancelInspection));

        Element Search() => TextBox(query,
            text => setQuery(ToolCatalogProjection.BoundQuery(text)),
            placeholderText: "Search tool, stage, status or diagnostic")
            .AutomationName("Search Tool Center inventory");
        Element Filter() => ComboBox(statusLabels, Math.Clamp(statusFilter, 0, statusLabels.Length - 1),
            i => setStatusFilter(Math.Clamp(i, 0, statusLabels.Length - 1)))
            .AutomationName("Filter passive tool readiness");
        Element Sort() => ComboBox(sortLabels, Math.Clamp(sortIndex, 0, sortLabels.Length - 1),
            i => setSortIndex(Math.Clamp(i, 0, sortLabels.Length - 1)))
            .AutomationName("Sort Tool Center inventory");
        Element ObservationFilter() => ComboBox(outcomeLabels, Math.Clamp(outcomeFilter, 0, outcomeLabels.Length - 1),
            i => setOutcomeFilter(Math.Clamp(i, 0, outcomeLabels.Length - 1)))
            .AutomationName("Filter actual executable observations");
        Element ClearFilters() => Button("Clear filters", () =>
        {
            setQuery("");
            setStatusFilter(0);
            setOutcomeFilter(0);
            setSortIndex(0);
        }).AutomationName("Clear Tool Center search and filters");
        Element filters = compact ? VStack(6, Search(), Filter(), ObservationFilter(), Sort(), ClearFilters())
            : VStack(6, HStack(UiTokens.Gap, Search(), Filter()),
                HStack(UiTokens.Gap, ObservationFilter(), Sort(), ClearFilters()));

        Element PinActions(ToolProfileRow pin)
        {
            Element details = Button("Details", () =>
                {
                    if (settings is not null)
                        setSelection(new ToolProfileDetailsSelection(settings, pin.Id));
                }).IsEnabled(settings is not null && snapshot.Readiness != ToolReadiness.Stale)
                .AutomationName("Show pinned identity and runtime files for " + pin.Id);
            Element inspect = Button("Inspect SHA", () => Props.Inspect(pin.Id))
                .IsEnabled(ToolCatalogProjection.CanInspect(snapshot, pin, Props.Loading, Props.Inspecting))
                .AutomationName("Explicitly hash pinned executable for " + pin.Id);
            Element version = string.Equals(pin.Id, "nextpnr-ice40", StringComparison.OrdinalIgnoreCase) &&
                settings?.Profile?.NextpnrIce40Runtime is not null
                ? Button("Run --version once", () => Props.InspectNextpnrVersion(pin.Id))
                    .IsEnabled(!Props.Loading && !Props.Inspecting &&
                        snapshot.Readiness == ToolReadiness.Configured &&
                        pin.Readiness is ToolReadiness.Configured or ToolReadiness.Inspected)
                    .AutomationName("Explicitly run pinned nextpnr-ice40 with fixed --version arguments once")
                : Empty();

            return compact ? VStack(5, details, inspect, version)
                : HStack(UiTokens.Gap, details, inspect, version);
        }

        Element CatalogRow(ToolCatalogRow row)
        {
            string component = PathText(row.ComponentId);
            string version = row.Pin is null ? "(no observed pin)" : PathText(row.Pin.Version);
            Element actions = row.Pin is { } pin ? PinActions(pin) : Empty();
            Element summary = compact
                ? VStack(3,
                    TextBlock(PathText(row.Name) + " · " + component).Bold()
                        .AutomationName("Tool inventory " + component),
                    TextBlock("Stage: " + row.Stages).FontSize(12),
                    TextBlock("Declared version: " + version).FontSize(12),
                    TextBlock("Readiness: " + row.Readiness).FontSize(12))
                : HStack(UiTokens.Gap,
                    TextBlock(PathText(row.Name)).Width(150).Bold(),
                    TextBlock(component).Width(128).FontSize(12),
                    TextBlock(row.Stages).Width(105).FontSize(12),
                    TextBlock(version).Width(110).FontSize(12),
                    TextBlock(row.Readiness.ToString()).FontSize(12));
            return Border(VStack(4,
                summary,
                TextBlock("Diagnostic: " + PathText(row.ReasonCode)).FontSize(12),
                row.Observation is { } diagnostic
                    ? TextBlock("Executable: " + diagnostic.Outcome + " · " +
                        (diagnostic.CheckedUtc?.ToString("u") ?? "NotRun")).FontSize(12)
                    : TextBlock("Executable observation: NotRun").FontSize(12),
                TextBlock("Route (descriptive): " + row.Policy).FontSize(12).Opacity(0.7),
                TextBlock("Next step: " + row.Guidance).FontSize(12),
                actions).Padding(6)).Background(Theme.CardBackground).WithKey(row.Key);
        }

        string DeclaredText(string? value) => string.IsNullOrWhiteSpace(value)
            ? "(not declared)" : UiSafetyPolicy.Preview(value, 200);
        Element WslRow(ToolWslDeclaration declaration) => Border(VStack(4,
            TextBlock(declaration.Name + " · " + declaration.State).Bold()
                .AutomationName("WSL profile declaration " + declaration.Id),
            declaration.State == ToolWslDeclarationState.Declared
                ? VStack(3,
                    TextBlock("Declared distribution: " + DeclaredText(declaration.Distribution)).FontSize(12),
                    TextBlock("Declared runtime: " + DeclaredText(declaration.Directory)).FontSize(12),
                    TextBlock("Declared version: " + DeclaredText(declaration.DeclaredVersion)).FontSize(12),
                    TextBlock("Declared identity SHA-256: " + DeclaredText(declaration.IdentitySha256)).FontSize(11),
                    declaration.LockPath is not null
                        ? VStack(3, TextBlock("Declared lock: " + DeclaredText(declaration.LockPath)).FontSize(12),
                            TextBlock("Declared lock SHA-256: " + DeclaredText(declaration.LockSha256)).FontSize(11))
                        : Empty(),
                    declaration.DeclaredFileCount is { } count
                        ? TextBlock("Declared file pins: " + count).FontSize(12) : Empty())
                : TextBlock("No current declaration; installation and availability unknown.").FontSize(12),
            TextBlock("WSL launch / actual version / runtime closure: NotRun in this view.").FontSize(12)
        ).Padding(6)).Background(Theme.CardBackground).WithKey(declaration.Id);

        return VStack(7,
            WorkspaceChrome.Header("Tool Center", "Machine-local profile & passive capability inspection", false),
            Toolbar,
            TextBlock(settings is null
                ? "Setup inventory: no current profile capture."
                : "Download report entries " + settings.DownloadedArtifacts.Count +
                    " · Downloaded " + settings.DownloadedArtifacts.Count(x => x.Status == "downloaded") +
                    " · Errors " + settings.DownloadedArtifacts.Count(x => x.Status == "error") +
                  " · Declared " + settings.Declarations.Count +
                  " · Configured " + (settings.Profile?.Tools.Count ?? 0)).FontSize(12),
            TextBlock("Profile: " + snapshot.Readiness + " · " + snapshot.ReasonCode +
                " · approval " + snapshot.Approval +
                (Props.Loading ? " · reading…" : Props.Inspecting ? " · checking SHA…" : ""))
                .Bold().Padding(5),
            Props.PassiveBatchStatus is { } batch
                ? TextBlock(batch).FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    .AutomationName("Passive executable inspection progress")
                : Empty(),
            ScrollView(VStack(8,
                TextBlock("Profile JSON (local, not project): " + PathText(settings?.ProfilePath)).FontSize(12),
                TextBlock("Profile path is saved as an untrusted local hint; approval and runtime pins are never saved here.")
                    .FontSize(11).Opacity(0.7),
                TextBlock("Installed root (report parent, not downloader): " + PathText(installRoot)).FontSize(12),
                TextBlock("Installation report (untrusted declarations): " + PathText(settings?.ReportPath)).FontSize(12),
                TextBlock("Download inventory (not installed/approved): " +
                    PathText(settings?.DownloadReportPath) + " · " +
                    (settings?.DownloadReportState.ToString() ?? "NotFound")).FontSize(12),
                TextBlock("Startup diagnostics: " + UiSafetyPolicy.Preview(
                    settings?.Problem ?? "None", 300)).FontSize(12),
                TextBlock("Configured pins: " + snapshot.Pins.Count +
                " · executable observations " + snapshot.Pins.Count(pin => pin.ExecutableDiagnostic is not null) +
                " · active probes require a separate explicit action").Bold().FontSize(12),
                TextBlock("Tool inventory · catalog and local pins").Bold(),
                TextBlock("Current unique pins " + coverage.PinnedRows + " · SHA/PE matched " + coverage.Matched +
                    " · non-match / refused " + coverage.Refused + " · not run " + coverage.NotRun).FontSize(12),
                TextBlock("Stale rows " + coverage.Stale + " · unpinned / ambiguous rows " + coverage.UnpinnedOrAmbiguous +
                    " · latest observation (UTC) " + (coverage.LatestObservationUtc?.ToString("u") ?? "NotRun"))
                    .FontSize(12),
                TextBlock("Coverage is not run progress or approval; manual activity is shown above.")
                    .FontSize(11).Opacity(0.7),
                filters,
                TextBlock("Showing " + visible.Count + " of " + catalog.Count +
                    " component rows · missing pin is not proof of missing installation").FontSize(12),
                (snapshot.Settings?.Profile?.Tools.Count ?? 0) > snapshot.Pins.Count
                    ? TextBlock("Profile exceeds the displayed pin limit; unprojected entries are unknown.")
                        .FontSize(12).Bold()
                    : Empty(),
                !compact ? HStack(UiTokens.Gap,
                    TextBlock("Tool").Width(150).Bold(),
                    TextBlock("Profile component").Width(128).Bold(),
                    TextBlock("Stage").Width(105).Bold(),
                    TextBlock("Declared version").Width(110).Bold(),
                    TextBlock("Readiness").Bold()).Padding(6) : Empty(),
                Details(),
                visible.Count == 0 ? TextBlock("No matching inventory rows. Clear the search or filter.").FontSize(12) : Empty(),
                ForEach(visible, CatalogRow),
                Button(showWsl ? "Hide WSL declarations" : "Show WSL declarations", () => setShowWsl(!showWsl))
                    .AutomationName("Toggle typed WSL runtime declarations"),
                showWsl ? VStack(5,
                    TextBlock("Declared WSL runtime inventory · no WSL process or filesystem probe").Bold(),
                    ForEach(inventory.Wsl, WslRow),
                    TextBlock("SDK/host availability: NotRun in Tool Center; no inferred SDK or distribution state.")
                        .FontSize(12)) : Empty(),
                TextBlock("Setup guidance · commands for operator, not executable buttons").Bold(),
                TextBlock("First run Install-ExternalTools.ps1 -Profile core (plan-only). " +
                    "Use -Install only as an explicit external operator action. Then run " +
                    "New-ExternalToolProfile.ps1 -OutputPath <chosen profile> (hashes files; does not launch EDA).")
                    .FontSize(12),
                TextBlock(UiSafetyPolicy.Preview(snapshot.Guidance, 1700)).FontSize(12),
                TextBlock("Reference: docs/architecture/EXTERNAL_TOOL_SETUP.md · standalone publish may have no checkout scripts.")
                    .FontSize(12),
                TextBlock("Capability gates: pinned executable + runtime identity, separate host inspection, " +
                    "one-use approval, fixed argv, cancellation. Verible lint/format, Yosys, Slang, CIRCT, " +
                    "Graphviz and GTKWave remain no-launch here; HDL source execution is Blocked.")
                    .FontSize(12),
                WorkspaceChrome.Disclaimer()
            ).Padding(12))
        ).OnSizeChanged((_, args) =>
        {
            double nextWidth = args.NewSize.Width;
            if (double.IsFinite(nextWidth) && Math.Abs(nextWidth - viewportWidth) >= 1)
                setViewportWidth(nextWidth);
        });
    }
}
