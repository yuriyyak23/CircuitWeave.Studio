using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

// Inventory is a projection of host-loaded operator data, never a registry, executor or verification authority.
internal enum ToolCenterStage
{
    Unsupported,
    DownloadMetadata,
    SourceCheckout,
    ReportedInstallation,
    Configured,
    InspectedBinary,
    ObservedUnpinned,
    HostAvailable,
    Blocked
}

internal sealed record ToolCenterDefinition(
    string Id, string Title, string Group, string Capability, string Operation,
    string Constraints, string? LegacyPanel, string Documentation, string FixedArguments,
    IReadOnlyList<string>? AdditionalWorkflows = null);

internal sealed record ToolCenterItem(
    ToolCenterDefinition Definition, ToolCenterStage Stage, string Reason,
    ExternalToolProfileEntry? Pin, InstalledToolDeclaration? Declaration,
    DownloadedExternalArtifact? Download, ExternalToolView? Host = null)
{
    internal string Label => Stage switch
    {
        ToolCenterStage.Unsupported => "Unsupported / no qualified provider",
        ToolCenterStage.DownloadMetadata => "Download metadata only",
        ToolCenterStage.SourceCheckout => "Source-only checkout",
        ToolCenterStage.ReportedInstallation => "Reported installation · uninspected",
        ToolCenterStage.Configured => "Configured pin · not inspected",
        ToolCenterStage.InspectedBinary => "Pinned executable bytes inspected · unqualified",
        ToolCenterStage.ObservedUnpinned => "Unpinned reported file observed · unqualified",
        ToolCenterStage.HostAvailable => "Host-inspected capability available · approval required",
        ToolCenterStage.Blocked => "Blocked",
        _ => "Unknown / NOT RUN"
    };
}

internal static class ToolCenterProjection
{
    internal static string? HostInspectBlockReason(bool hasSelection, bool hasHostCapability,
        bool acceptedWorkspace, bool hostBusy, bool fileInspectionBusy, string? startupProblem,
        bool startupAvailable, bool hasProfile)
    {
        if (!hasSelection) return "Select a pinned host tool to inspect its runtime.";
        if (!hasHostCapability) return "This catalog entry has no passive host inspection action.";
        if (!acceptedWorkspace) return "Accept a current workspace revision before host inspection.";
        if (hostBusy) return "A host operation is already running.";
        if (fileInspectionBusy) return "Wait for the passive file inspection to finish or cancel it.";
        if (!string.IsNullOrWhiteSpace(startupProblem)) return "Resolve the local profile problem before inspection.";
        if (!startupAvailable) return "Load local tool settings before host inspection.";
        if (!hasProfile) return "Load a local pinned profile before host inspection.";
        return null;
    }

    internal static bool MayOpenFromWorkspace(
        long expectedRevision, long currentRevision, bool acceptedEpochCurrent,
        bool hasStaleWarning, bool hasAcceptedWorkspace, bool workspaceBusy) =>
        hasAcceptedWorkspace && acceptedEpochCurrent && !hasStaleWarning &&
        !workspaceBusy && expectedRevision == currentRevision;

    internal static string SetupGuidance(ExternalToolStartupSettings? startup)
    {
        if (startup is null)
            return "Local tool settings are unavailable. Open setup and inventory to choose local files; nothing runs automatically.";
        if (startup.Problem is { } problem)
            return "Setup is blocked: " + Safe(problem) + " Open setup and inventory to correct the profile or installation-report path. No tools were launched.";
        if (startup.NeedsSetup)
            return "No executable pins are configured. Installation reports describe local declarations; download reports describe downloads. Neither is proof of installed bytes or permission to run. Use setup and inventory to configure a local profile.";
        if (startup.DownloadReportState == ExternalDownloadReportState.Blocked)
            return "The optional download metadata report could not be read. Check its path or permissions in setup and inventory; this does not change installation or launch status.";
        if (startup.DownloadReportState == ExternalDownloadReportState.NotFound)
            return "No optional download metadata report was found. This does not mean tools are missing; setup status comes from the local profile and installation report.";
        return "Local profile loaded. Pins still require explicit runtime inspection and approval; download records remain metadata only.";
    }

    // Host-owned capability names/routes only. This does not register a provider or enable an action.
    internal static readonly ToolCenterDefinition[] Known =
    [
        new("slang-server", "Slang definitions", "HDL", "Definition lookup", "Inspect selected HDL / definition request",
            "Source execution and sandbox policy remain enforced by the existing panel.", "definitions",
            "docs/implementation/EXT01_Lsp.md", "Host-owned; not editable here"),
        new("verible", "Verible lint", "HDL", "HDL diagnostics", "Inspect / explicit lint request",
            "One-use consent, input staging and sandbox remain the responsibility of the existing panel.", "diagnostics",
            "docs/architecture/EXTERNAL_TOOL_SETUP.md", "Host-owned; not editable here"),
        new("verible-format", "Verible formatter", "HDL", "Formatting candidate", "Explicit formatting workflow",
            "No replacement of published source or implicit formatter launch.", "diagnostics",
            "docs/roadmap/External_Tools_Refactor_Plan.md", "Host-owned; not editable here"),
        new("oss-cad-suite", "Yosys / OSS CAD Suite", "HDL", "Netlist inspection", "Read published netlist / bounded action",
            "Yosys source execution remains gated; no unapproved process invocation.", "yosys",
            "docs/architecture/EXTERNAL_TOOL_SETUP.md", "Host-owned; not editable here"),
        new("iverilog", "Icarus Verilog compiler", "HDL", "Version observation", "Inspect the pinned fixed version action",
            "Fixed -V only through the copied package support tree and explicit one-use approval. Compilation and simulation remain Blocked.", null,
            "docs/implementation/EXT10_ToolPanels.md", "version: -V (no source arguments)"),
        new("vvp", "Icarus vvp runtime", "HDL", "Version observation", "Pinned version inspection",
            "Fixed -V only; simulation/source execution remains Blocked.", null,
            "docs/implementation/EXT10_ToolPanels.md", "version: -V (no source arguments)"),
        new("verilator", "Verilator", "HDL", "Version observation", "Inspect the pinned fixed version action",
            "Version-only `--version` uses a profile-pinned suite DLL inventory and explicit one-use approval. Compilation and simulation remain Blocked; the inventory is not complete loader closure.", null,
            "docs/implementation/EXT10_ToolPanels.md", "version: --version (no source arguments)"),
        new("gtkwave", "GTKWave", "Viewers", "Waveform viewing", "Inspect waveform / explicit handoff",
            "Requires exact runtime dependency map and viewer-specific approval.", "waveviewer",
            "docs/implementation/EXT10_ToolPanels.md", "Host-owned; not editable here"),
        new("wavecrux", "WaveCrux", "Viewers", "Waveform CSV import", "Inspect and explicitly import a local CSV against an indexed VCD",
            "WaveCrux is a separate project; this route imports selected CSV bytes offline and does not launch its decoder.", "waveviewer",
            "docs/implementation/EXT03_Viewers.md", "No executable action"),
        new("surfer", "Surfer", "Viewers", "Viewer inventory", "Inspect local declaration only",
            "No pinned Surfer executable or approved handoff is available; the trace preview and GTKWave route are separate.", null,
            "docs/implementation/ST_EXT00_01_Windows_Checkpoint.md", "No executable action"),
        new("graphviz", "Graphviz", "Viewers", "Graph layout candidate", "Pinned version inspection",
            "Render must use sanitized GraphvizApprovedHost; this center does not invoke it.", null,
            "docs/implementation/EXT10_ToolPanels.md", "version: -V (fixed action); render: -Tsvg via separate sanitized host"),
        new("circt", "CIRCT", "HDL", "CIRCT version observation", "Pinned version inspection",
            "Version output is not a compiler result or semantic qualification.", null,
            "docs/implementation/EXT10_ToolPanels.md", "version: --version (fixed action only)"),
        new("circt-firtool", "CIRCT firtool", "HDL", "firtool version observation", "Pinned version inspection",
            "Separate executable/runtime pin; version output is not a compiler result or semantic qualification.", null,
            "docs/implementation/EXT10_ToolPanels.md", "version: --version (fixed action only)"),
        new("sby", "Formal / SymbiYosys", "Verification", "Formal report review", "Inspect existing formal report",
            "Only independent, admitted evidence can establish proof; raw report is not Verified.", "formal",
            "src/CircuitWeave.Studio.ToolProviders/SECURITY.md", "No executable action exposed here"),
        new("eqy", "EQY", "Verification", "Equivalence report review", "Inspect explicitly selected EQY report files",
            "Report-only bounded reader; EQY is not launched and native PASS is not equivalence evidence.", "formal-eqy",
            "src/CircuitWeave.Studio.EvidenceExplorer/External/README.md", "No executable action"),
        new("mcy", "MCY", "Verification", "Mutation report review", "Inspect explicitly selected MCY report files",
            "Report-only bounded reader; MCY is not launched and mutation summaries do not qualify RTL.", "formal-mcy",
            "src/CircuitWeave.Studio.EvidenceExplorer/External/README.md", "No executable action"),
        new("ip-binding", "CircuitWeave IP binding", "IP", "Binding declaration review", "Read selected binding JSON",
            "Typed declarations are unqualified metadata; reading does not validate behavior or execute a provider.", "ipbinding",
            "docs/implementation/EXT07_IpViews.md", "No executable action"),
        new("openroad", "OpenROAD", "Physical", "Physical results", "Inspect separately published reports",
            "Opens the read-only Physical Dashboard for existing reports; no OpenROAD executable is registered or launched, and no signoff is inferred.", null,
            "docs/implementation/EXT13_Physical.md", "No executable action"),
        new("opensta", "OpenSTA", "Physical", "Static timing reports", "Read trusted physical report",
            "Opens the read-only Physical Dashboard for existing reports; target, constraints, corner and provenance require independent validation.", null,
            "docs/implementation/EXT13_Physical.md", "No executable action"),
        new("klayout", "KLayout", "Physical", "Layout tool inventory", "Inspect local declaration only",
            "No pinned KLayout executable or layout-database workflow is available in the modernized Workbench.", null,
            "docs/implementation/ST_EXT00_01_Windows_Checkpoint.md", "No executable action"),
        new("fusesoc", "FuseSoC", "IP", "IP core inventory", "Inspect selected core declaration",
            "Inventory is not a qualified provider or accepted RTL.", "fusesoc",
            "docs/roadmap/External_Tools_Refactor_Plan.md", "No generic shell action"),
        new("bender", "Bender", "IP", "Manifest / lock review", "Read selected Bender.yml or Bender.lock",
            "Raw bounded text only; dependencies, scripts, downloads and hooks are not evaluated.", "bender",
            "docs/implementation/EXT07_IpViews.md", "No executable action"),
        new("pulp-axi", "PULP AXI source", "IP", "Source checkout inventory", "Review selected Bender manifest / lock",
            "Source checkout only; select files explicitly in the bounded reader. No resolver, hooks, download or tool launch.", "bender",
            "docs/implementation/EXT07_IpViews.md", "No executable action", ["fusesoc"]),
        new("pulp-common-cells", "PULP common-cells source", "IP", "Source checkout inventory", "Review selected Bender manifest",
            "Source checkout only; select files explicitly in the bounded reader. No resolver, hooks, download or tool launch.", "bender",
            "docs/implementation/EXT07_IpViews.md", "No executable action", ["fusesoc"]),
        new("edalize", "Edalize", "IP", "Backend config review", "Read selected .eda.yml / .eda.yaml",
            "Raw bounded text only; backend discovery, dependency resolution and execution are not triggered.", "edalize",
            "docs/implementation/EXT07_IpViews.md", "No executable action"),
        new("peakrdl", "PeakRDL", "CSR", "CSR diagnostics", "Inspect selected local dump",
            "No generated source is overwritten by this center.", "peakrdl",
            "docs/roadmap/External_Tools_Refactor_Plan.md", "No generic shell action"),
        new("systemrdl", "SystemRDL", "CSR", "CSR source review", "Inspect local source",
            "Untrusted source does not grant executable capabilities.", "systemrdl",
            "docs/roadmap/External_Tools_Refactor_Plan.md", "No generic shell action"),
        new("python", "Python runtime", "IP", "Python environment inspection", "Inspect local interpreter",
            "Python package inventory is not EDA execution permission.", "python",
            "docs/architecture/EXTERNAL_TOOL_SETUP.md", "No generic shell action"),
        new("python-eda", "Python EDA environment", "IP", "Package metadata comparison", "Compare declared packages with selected venv snapshot",
            "Development environment metadata only; no Python import, script, resolver, hook or process launch.", "python",
            "docs/architecture/EXTERNAL_TOOL_SETUP.md", "No executable action"),
        new("rohd-schematic-viewer", "ROHD Schematic source", "Source projects", "Source checkout inventory", "Inspect declared source status",
            "Flutter project source only; this is not a WinUI control, built viewer, installed app or launch target.", null,
            "docs/implementation/ST_EXT00_01_Windows_Checkpoint.md", "No executable action"),
        new("rohd-wave-viewer", "ROHD Wave source", "Source projects", "Source checkout inventory", "Inspect declared source status",
            "Flutter project source only; no installed viewer or launch target is registered.", null,
            "docs/implementation/ST_EXT00_01_Windows_Checkpoint.md", "No executable action"),
        new("wellen", "wellen Rust library", "Libraries", "Library source inventory", "Inspect declared source status",
            "Rust parser source is not a ready .NET binary or installed tool; the existing VCD reader remains the fallback.", null,
            "docs/implementation/ST_EXT00_01_Windows_Checkpoint.md", "No executable action")
    ];

    /// <summary>
    /// Maps an inventory ID to a fixed host capability identity. This is only a
    /// name mapping; it does not create a provider, register an action or grant consent.
    /// </summary>
    internal static (string ProviderId, string CapabilityId)? HostCapability(string toolId) => toolId switch
    {
        "graphviz" => ("graphviz", "graphviz-version"),
        "circt" => ("circt", "circt-version"),
        "circt-firtool" => ("circt-firtool", "circt-firtool-version"),
        "oss-cad-suite" => ("yosys", "yosys-version"),
        "slang-server" => ("slang-server", "slang-version"),
        "verible" => ("verible", "verible-version"),
        "verible-format" => ("verible-format", "verible-format-version"),
        "vvp" => ("vvp", "vvp-version"),
        "iverilog" => ("iverilog", "iverilog-version"),
        "verilator" => ("verilator", "verilator-version"),
        _ => null
    };

    // Fixed version-only IDs exposed by the modernized Tool Center. GTKWave has a
    // distinct preview-token handoff.
    internal static IReadOnlyList<string> HostVersionToolIds { get; } = Array.AsReadOnly(
        new[] { "graphviz", "circt", "circt-firtool", "oss-cad-suite", "slang-server",
            "verible", "verible-format", "vvp", "iverilog", "verilator" });

    internal static bool HasPhysicalDashboardWorkflow(string toolId) =>
        toolId is "openroad" or "opensta";

    internal static string FormalToolForWorkflow(string workflow) => workflow switch
    {
        "formal-eqy" => "eqy",
        "formal-mcy" => "mcy",
        _ => "sby"
    };

    private static string? HostVersionPin(ExternalToolStartupSettings? startup, string toolId,
        ExternalToolProfileEntry pin) => toolId switch
    {
        "oss-cad-suite" => startup?.Profile?.YosysRuntime?.ExpectedVersion,
        _ => pin.Version
    };

    internal static string? ExpectedVersion(ExternalToolStartupSettings? startup,
        string toolId, ExternalToolProfileEntry? pin) => toolId switch
    {
        "oss-cad-suite" => startup?.Profile?.YosysRuntime?.ExpectedVersion ?? pin?.Version,
        "vvp" => startup?.Profile?.VvpRuntime?.ExpectedVersion ?? pin?.Version,
        "iverilog" => startup?.Profile?.IverilogRuntime?.ExpectedVersion ?? pin?.Version,
        "verilator" => startup?.Profile?.VerilatorRuntime?.ExpectedVersion ?? pin?.Version,
        _ => pin?.Version
    };

    internal static IReadOnlyList<ToolCenterItem> Build(ExternalToolStartupSettings? startup,
        string? snapshotWarning = null, string? inspectedId = null,
        DeclaredExecutableObservation? inspection = null)
    {
        ExternalToolProfile? profile = startup?.Profile;
        IReadOnlyList<ExternalToolProfileEntry> pins = profile?.Tools ?? [];
        IReadOnlyList<InstalledToolDeclaration> declared = startup?.Declarations ?? [];
        // Downloader metadata is untrusted display data. A case-insensitive collision
        // must not make the catalog join depend on source ordering or impersonate a
        // canonical known tool ID (for example, `GTKWAVE` claiming to be GTKWave).
        IReadOnlyList<DownloadedExternalArtifact> rawDownloads = startup?.DownloadedArtifacts ?? [];
        HashSet<string> knownIds = Known.Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        DownloadedExternalArtifact[] downloads = rawDownloads
            .GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1)
            .Select(group => group.Single())
            .Where(item => !knownIds.Contains(item.Id) ||
                Known.Any(known => string.Equals(known.Id, item.Id, StringComparison.Ordinal)))
            .ToArray();
        // Inventory input is bounded by the upstream readers; do not infer new capabilities for extra IDs.
        List<ToolCenterDefinition> definitions = new List<ToolCenterDefinition>(Known);
        HashSet<string> known = new HashSet<string>(Known.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);
        foreach (string id in pins.Select(x => x.Id).Concat(declared.Select(x => x.Id))
                     .Concat(downloads.Select(x => x.Id)).Distinct(StringComparer.OrdinalIgnoreCase).Take(256))
        {
            if (string.IsNullOrWhiteSpace(id) || !known.Add(id)) continue;
            DownloadedExternalArtifact? download = downloads.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            string group = download is not null ? CatalogGroup(download.Group) : "Unsupported";
            definitions.Add(new(id, DisplayCatalogId(id), group, "External tool inventory",
                "Review declared installation / download metadata", "Untrusted inventory only; no WinUI host capability or executable action is advertised.", null,
                "docs/architecture/EXTERNAL_TOOL_SETUP.md", "No executable action"));
        }

        List<ToolCenterItem> items = new List<ToolCenterItem>(definitions.Count);
        foreach (ToolCenterDefinition definition in definitions)
        {
            ExternalToolProfileEntry? pin = pins.FirstOrDefault(x => string.Equals(x.Id, definition.Id, StringComparison.OrdinalIgnoreCase));
            InstalledToolDeclaration? declaration = declared.FirstOrDefault(x => string.Equals(x.Id, definition.Id, StringComparison.OrdinalIgnoreCase));
            DownloadedExternalArtifact? download = downloads.FirstOrDefault(x => string.Equals(x.Id, definition.Id, StringComparison.OrdinalIgnoreCase));
            bool sourceOnly = declaration is not null &&
                (declaration.Kind.Contains("source", StringComparison.OrdinalIgnoreCase) ||
                 declaration.Status.Contains("source", StringComparison.OrdinalIgnoreCase));
            ToolCenterStage stage;
            string reason;
            if (pin is not null && startup?.Problem is not null)
            {
                stage = ToolCenterStage.Blocked;
                reason = "Startup profile/report validation failed: " + startup.Problem;
            }
            else if (pin is not null && declaration is not null &&
                     (declaration.Status.Contains("block", StringComparison.OrdinalIgnoreCase) ||
                      declaration.Status.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
                      declaration.Status.Contains("error", StringComparison.OrdinalIgnoreCase)))
            {
                stage = ToolCenterStage.Blocked;
                reason = "Installation report declares failure; the separate pin cannot override a blocked setup.";
            }
            else if (pin is not null && sourceOnly)
            {
                stage = ToolCenterStage.Blocked;
                reason = "Conflicting executable pin and source-only declaration; inspect operator configuration.";
            }
            else if (pin is not null && string.Equals(inspectedId, definition.Id, StringComparison.OrdinalIgnoreCase) &&
                     inspection is not null)
            {
                if (inspection.WindowsX64Pe && ExternalToolProfileReader.MatchesObservation(pin, definition.Id, inspection))
                {
                    stage = ToolCenterStage.InspectedBinary;
                    reason = "Exact executable bytes matched this local pin. Version NOT RUN; runtime DLLs and approval NOT VERIFIED.";
                }
                else
                {
                    stage = ToolCenterStage.Blocked;
                    reason = "Selected file is not a matching native Windows x64 executable; no runtime approval.";
                }
            }
            else if (pin is null && sourceOnly)
            {
                stage = ToolCenterStage.SourceCheckout;
                reason = "Source-only checkout remains source-only even if an unrelated file is inspected.";
            }
            else if (pin is null && declaration is not null &&
                     (declaration.Status.Contains("block", StringComparison.OrdinalIgnoreCase) ||
                      declaration.Status.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
                      declaration.Status.Contains("error", StringComparison.OrdinalIgnoreCase)))
            {
                stage = ToolCenterStage.Blocked;
                reason = "Installation report declares failure: " + Safe(declaration.Status) +
                    "; a file inspection cannot promote it to a configured provider.";
            }
            else if (pin is null && string.Equals(inspectedId, definition.Id, StringComparison.OrdinalIgnoreCase) &&
                     inspection is not null && declaration is not null)
            {
                // Untrusted report bytes can be observed on explicit user request, but cannot
                // be presented as an installed, pinned or provider-qualified runtime.
                bool exact = string.Equals(inspection.Path, declaration.DeclaredExecutable,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
                stage = exact && inspection.WindowsX64Pe
                    ? ToolCenterStage.ObservedUnpinned : ToolCenterStage.Blocked;
                reason = stage == ToolCenterStage.ObservedUnpinned
                    ? "Explicitly inspected report-declared file; NO trusted pin, runtime identity, version or approval."
                    : "Observed bytes do not match the declared executable identity or native x64 format.";
            }
            else if (pin is not null)
            {
                stage = ToolCenterStage.Configured;
                reason = "Local operator pin only; executable bytes and runtime still need inspection.";
            }
            else if (sourceOnly)
            {
                stage = ToolCenterStage.SourceCheckout;
                reason = "Source-only / not a built, inspected or approved executable.";
            }
            else if (declaration is not null && (declaration.Status.Contains("block", StringComparison.OrdinalIgnoreCase) ||
                     declaration.Status.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
                     declaration.Status.Contains("error", StringComparison.OrdinalIgnoreCase)))
            {
                stage = ToolCenterStage.Blocked;
                reason = "Installation report declares failure: " + Safe(declaration.Status) + "; no executable readiness.";
            }
            else if (declaration is not null)
            {
                stage = ToolCenterStage.ReportedInstallation;
                reason = "Untrusted installation-report declaration (" + Safe(declaration.Status) +
                    "); installed bytes, dependencies and native isolation NOT INSPECTED.";
            }
            else if (download is not null)
            {
                stage = ToolCenterStage.DownloadMetadata;
                reason = "Downloader metadata only (" + Safe(download.Status) +
                    "); downloaded bytes are not installed or configured runtime.";
            }
            else
            {
                stage = ToolCenterStage.Unsupported;
                reason = "No host-loaded installation, profile pin or runtime-inspected provider.";
            }

            if (!string.IsNullOrWhiteSpace(snapshotWarning))
                reason += " Workspace snapshot is stale or loading; do not associate old tool output with a new revision.";
            items.Add(new(definition, stage, reason, pin, declaration, download));
        }
        return items.AsReadOnly();
    }

    /// <summary>
    /// Only actual host-owned passive inspection can promote a mapped pinned tool
    /// capability to Available; metadata, source checkouts and unrelated identities cannot.
    /// The result is action-readiness state, never hardware evidence.
    /// </summary>
    internal static IReadOnlyList<ToolCenterItem> WithHostInspection(
        IReadOnlyList<ToolCenterItem> inventory, ExternalToolView? hostView, bool current,
        ExternalToolStartupSettings? startup = null)
    {
        if (!current || hostView is null) return inventory;
        string? toolId = Known.Select(x => x.Id).FirstOrDefault(id =>
        {
            (string ProviderId, string CapabilityId)? mapping = HostCapability(id);
            return mapping is { } expected &&
                expected.ProviderId == hostView.ProviderId &&
                expected.CapabilityId == hostView.CapabilityId;
        });
        if (toolId is null) return inventory;
        return inventory.Select(item =>
        {
            if (!string.Equals(item.Definition.Id, toolId, StringComparison.OrdinalIgnoreCase) || item.Pin is null ||
                item.Stage is not (ToolCenterStage.Configured or ToolCenterStage.InspectedBinary) ||
                hostView.VersionPin != HostVersionPin(startup, toolId, item.Pin) ||
                !string.Equals(hostView.ExecutableSha256, item.Pin.ExecutableSha256,
                    StringComparison.OrdinalIgnoreCase))
                return item;
            return hostView.Availability switch
            {
                ExternalToolAvailability.Available => item with
                {
                    Stage = ToolCenterStage.HostAvailable, Host = hostView,
                    Reason = "Trusted host inspected pinned executable and its fixed runtime map. " +
                        "Exact one-use approval is still required; semantic correctness is NOT VERIFIED."
                },
                ExternalToolAvailability.Blocked or ExternalToolAvailability.NotInstalled =>
                    item with
                    {
                        Stage = ToolCenterStage.Blocked, Host = hostView,
                        Reason = "Host inspection refused: " + Safe(hostView.Diagnostic)
                    },
                _ => item
            };
        }).ToArray();
    }

    internal static bool Matches(ToolCenterItem item, string? query, string group)
    {
        if (group != "All" && !string.Equals(group, item.Definition.Group, StringComparison.Ordinal))
            return false;
        if (string.IsNullOrWhiteSpace(query)) return true;
        return new[] { item.Definition.Id, item.Definition.Title, item.Definition.Capability,
                item.Definition.Operation, item.Definition.Group }
            .Any(x => x.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    internal static IReadOnlyList<KeyValuePair<string, string>> RuntimePins(
        ExternalToolStartupSettings? startup, string id)
    {
        IReadOnlyDictionary<string, string>? files = id switch
        {
            "gtkwave" => startup?.Profile?.GtkWaveRuntime?.FileSha256,
            "oss-cad-suite" => startup?.Profile?.YosysRuntime?.FileSha256,
            "circt" => startup?.Profile?.CirctRuntime?.FileSha256,
            "circt-firtool" => startup?.Profile?.CirctFirtoolRuntime?.FileSha256,
            "graphviz" => startup?.Profile?.GraphvizRuntime?.FileSha256,
            "vvp" => startup?.Profile?.VvpRuntime?.FileSha256,
            "verilator" => startup?.Profile?.VerilatorRuntime?.FileSha256,
            _ => null
        };
        return files is null ? [] : files.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray();
    }

    internal static (string? Directory, string? IdentitySha256) RuntimeIdentity(
        ExternalToolStartupSettings? startup, string id) => id switch
    {
        "gtkwave" => (startup?.Profile?.GtkWaveRuntime?.LibraryDirectory,
                      startup?.Profile?.GtkWaveRuntime?.IdentitySha256),
        "oss-cad-suite" => (startup?.Profile?.YosysRuntime?.LibraryDirectory,
                            startup?.Profile?.YosysRuntime?.IdentitySha256),
        "circt" => (startup?.Profile?.CirctRuntime?.LibraryDirectory,
                     startup?.Profile?.CirctRuntime?.IdentitySha256),
        "circt-firtool" => (startup?.Profile?.CirctFirtoolRuntime?.LibraryDirectory,
                             startup?.Profile?.CirctFirtoolRuntime?.IdentitySha256),
        "graphviz" => (startup?.Profile?.GraphvizRuntime?.PluginDirectory,
                        startup?.Profile?.GraphvizRuntime?.IdentitySha256),
        "vvp" => (startup?.Profile?.VvpRuntime?.LibraryDirectory,
                  startup?.Profile?.VvpRuntime?.IdentitySha256),
        "verilator" => (startup?.Profile?.VerilatorRuntime?.BinDirectory,
                        startup?.Profile?.VerilatorRuntime?.IdentitySha256),
        _ => (null, null)
    };

    // External process output is display-only, never markup. Neutralize control and
    // direction-format characters so malicious stdout cannot spoof trust labels.
    internal static string SafeToolOutput(string? output, int limit = 512)
    {
        if (string.IsNullOrEmpty(output)) return "(empty)";
        char[] clipped = output.Take(limit + 16).Select(ch =>
            (char.IsControl(ch) && ch is not ('\n' or '\r' or '\t')) ||
            char.IsSurrogate(ch) ||
            System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) is
                System.Globalization.UnicodeCategory.Format
                ? '\uFFFD' : ch).ToArray();
        return WorkbenchPreview.Text(new string(clipped), limit);
    }

    // Report fields are already bounded/validated by the upstream readers; never render raw metadata unbounded.
    internal static string Safe(string? text) => WorkbenchPreview.Text(text, 256);

    internal static string DownloadVersionLabel(DownloadedExternalArtifact? download) =>
        "Download version (metadata only; not installed runtime or executable pin): " +
        Safe(string.IsNullOrWhiteSpace(download?.Version) ? "(unspecified)" : download?.Version);

    private static string DisplayCatalogId(string value)
    {
        // IDs are machine keys rather than presentation names. Render an ASCII-only
        // fallback without treating the untrusted catalog value as markup or authority.
        string[] parts = value.Split(['-', '_', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => new string(part.Select(ch => char.IsAsciiLetterOrDigit(ch) ? ch : '?').ToArray()))
            .Where(part => part.Length > 0).ToArray();
        if (parts.Length == 0) return "External tool";
        return string.Join(' ', parts.Select(part =>
            part.Length <= 4 && part.All(char.IsAsciiLetterOrDigit)
                ? part.ToUpperInvariant()
                : char.ToUpperInvariant(part[0]) + part[1..]));
    }

    private static string CatalogGroup(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "baseline" => "HDL",
        "verification" => "Verification",
        "viewers" => "Viewers",
        "physical" or "asic" => "Physical",
        "analog" => "Analog",
        "fpga" => "FPGA",
        "multiphysics" => "Multiphysics",
        "pdk" => "PDK",
        _ => "Unsupported"
    };
}
