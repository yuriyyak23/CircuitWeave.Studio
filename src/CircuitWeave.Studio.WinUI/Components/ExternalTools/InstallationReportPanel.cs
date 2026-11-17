using CircuitWeave.Studio.ToolProviders.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class InstallationReportPanelAutomationNames
{
    internal const string ProfilePath = "Local external-tools profile path";
    internal const string LoadProfile = "Load local tool profile without launching tools";
    internal const string ReportPath = "Installation report path";
    internal const string ReadReport = "Read installation report declarations";
    internal const string Cancel = "Cancel installation report operation";
    internal const string DownloadReportPath = "Downloaded artifacts report path";
    internal const string ReadDownloadReport = "Read downloaded-artifact report metadata only";
    internal const string Status = "Installation report inspection status";
    internal const string ConfigureSlang = "Use inspected Slang executable to configure its local pin";
    internal const string ConfigureVerible = "Use inspected Verible executable to configure its local pin";
    internal const string ConfigureYosys = "Use inspected Yosys executable to configure its local pin";
    internal const string ConfigureGtkWave = "Use inspected GTKWave executable to configure its local pin";
    internal const string BackToWorkspace = "Return from external-tool setup inventory to workspace";
    internal const string SetupGuidance = "External-tool first-run setup guidance";

    internal static IReadOnlyList<string> All =>
        [ProfilePath, LoadProfile, ReportPath, ReadReport, Cancel, DownloadReportPath,
            ReadDownloadReport, Status, ConfigureSlang, ConfigureVerible, ConfigureYosys, ConfigureGtkWave,
            BackToWorkspace, SetupGuidance];

    internal static string InspectConfigured(string id) => "Inspect configured " + SafeToolId(id) + " executable against its local SHA-256 pin";
    internal static string InspectDeclared(string id) => "Inspect declared executable for " + SafeToolId(id) + " without launching it";
    internal static string InspectGtkWaveCandidate(string id) => "Inspect GTKWave executable candidate from " + SafeToolId(id) + " installation";

    private static string SafeToolId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "unknown tool";
        string safe = new string(id.Take(64).Select(character =>
            char.IsAsciiLetterOrDigit(character) || "-_.".Contains(character) ? character : '?').ToArray()).Trim('.');
        return safe.Length == 0 || !safe.Any(char.IsAsciiLetterOrDigit) ? "unknown tool" : safe;
    }
}

internal sealed record InstallationReportPanelProps(Action<DeclaredExecutableObservation> ConfigureSlang,
    Action<DeclaredExecutableObservation> ConfigureVerible, Action<DeclaredExecutableObservation> ConfigureYosys,
    Action<DeclaredExecutableObservation> ConfigureGtkWave, ExternalToolStartupSettings? Startup,
    string? SetupGuidance, Action Close);

internal sealed class InstallationReportPanel : Component<InstallationReportPanelProps>
{
    private CancellationTokenSource? operation;

    private static string DownloadReportSummary(ExternalToolStartupSettings startup) =>
        startup.DownloadReportState switch
        {
            ExternalDownloadReportState.NotFound => "downloader report not found · no metadata loaded",
            ExternalDownloadReportState.Blocked => "downloader report could not be loaded",
            ExternalDownloadReportState.Loaded =>
                $"{startup.DownloadedArtifacts.Count} untrusted download records loaded",
            _ => "downloader report state unavailable"
        };

    public override Element Render()
    {
        (string? path, Action<string>? setPath) = UseState(Props.Startup?.ReportPath ?? InstallationReportPathHint.Find());
        (string? profilePath, Action<string>? setProfilePath) = UseState(Props.Startup?.ProfilePath ?? InstallationReportPathHint.FindProfile());
        (string? downloadPath, Action<string>? setDownloadPath) = UseState(Props.Startup?.DownloadReportPath ?? ExternalDownloadReportPathHint.Find());
        (IReadOnlyList<InstalledToolDeclaration>? items, Action<IReadOnlyList<InstalledToolDeclaration>>? setItems) = UseState<IReadOnlyList<InstalledToolDeclaration>>(Props.Startup?.Declarations ?? Array.Empty<InstalledToolDeclaration>());
        (IReadOnlyList<ExternalToolProfileEntry>? profileItems, Action<IReadOnlyList<ExternalToolProfileEntry>>? setProfileItems) = UseState<IReadOnlyList<ExternalToolProfileEntry>>(Props.Startup?.Profile?.Tools ?? Array.Empty<ExternalToolProfileEntry>());
        (IReadOnlyList<DownloadedExternalArtifact>? downloadedItems, Action<IReadOnlyList<DownloadedExternalArtifact>>? setDownloadedItems) = UseState<IReadOnlyList<DownloadedExternalArtifact>>(Props.Startup?.DownloadedArtifacts ?? Array.Empty<DownloadedExternalArtifact>());
        (bool showStartupDownloadProblem, Action<bool>? setShowStartupDownloadProblem) = UseState(Props.Startup?.DownloadReportProblem is not null);
        (string? message, Action<string>? setMessage) = UseState(Props.Startup?.Problem is { } startupProblem
            ? "Startup settings: " + WorkbenchPreview.Text(startupProblem, 512) + " No tools were launched."
            : Props.Startup is { } startup
                ? $"Startup loaded {startup.Profile?.Tools.Count ?? 0} local pins and {startup.Declarations.Count} installation declarations; {DownloadReportSummary(startup)} · no launch permission."
                : "Startup settings unavailable · choose local JSON files. No tools will be launched.");
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (DeclaredExecutableObservation? observation, Action<DeclaredExecutableObservation?>? setObservation) = UseState<DeclaredExecutableObservation?>(null);
        async Task ReadAsync()
        {
            if (operation is not null) return;
            if (string.IsNullOrWhiteSpace(path))
            { setMessage("Choose the installation-report.json path first."); return; }
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true); setItems([]); setObservation(null);
            try
            {
                IReadOnlyList<InstalledToolDeclaration> result = await Task.Run(() => InstallationReportReader.ReadAsync(path.Trim(), run.Token), run.Token);
                if (!run.IsCancellationRequested) { setItems(result); setMessage($"{result.Count} declared entries · not verified · no launch permission."); }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException or InvalidDataException or NotSupportedException)
            { if (!run.IsCancellationRequested) setMessage(ExternalToolSetupDiagnostics.DescribeInstallationReportFailure(ex)); }
            finally { if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        async Task ReadProfileAsync()
        {
            if (operation is not null) return;
            if (string.IsNullOrWhiteSpace(profilePath))
            { setMessage("Choose the external-tools.local.json path first."); return; }
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true); setObservation(null); setProfileItems([]); setItems([]);
            try
            {
                ExternalToolProfile profile = await Task.Run(() => ExternalToolProfileReader.ReadAsync(profilePath.Trim(), run.Token), run.Token);
                if (!run.IsCancellationRequested)
                {
                    setPath(profile.InstallationReportPath);
                    setProfileItems(profile.Tools);
                    setMessage($"{profile.Tools.Count} local tool pins loaded · inspect a binary before using it · no launch permission.");
                }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException or InvalidDataException or NotSupportedException)
            { if (!run.IsCancellationRequested) setMessage(ExternalToolSetupDiagnostics.DescribeExecutableFailure(ex)); }
            finally { if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        async Task ReadDownloadReportAsync()
        {
            if (operation is not null) return;
            if (string.IsNullOrWhiteSpace(downloadPath))
            { setMessage("Enter the adjacent download-report.json path first."); return; }
            setShowStartupDownloadProblem(false);
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true); setDownloadedItems([]);
            try
            {
                IReadOnlyList<DownloadedExternalArtifact> result = await Task.Run(
                    () => ExternalDownloadReportReader.ReadAsync(downloadPath.Trim(), run.Token), run.Token);
                if (!run.IsCancellationRequested)
                {
                    setDownloadedItems(result);
                    setMessage($"{result.Count} download-report records · metadata only · no install or launch approval.");
                }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException or
                System.Text.Json.JsonException or InvalidDataException or NotSupportedException)
            { if (!run.IsCancellationRequested) setMessage(ExternalToolSetupDiagnostics.DescribeDownloadReportFailure(ex)); }
            finally { if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        async Task InspectAsync(string selected, string? expectedSha256 = null)
        {
            if (operation is not null) return;
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true); setObservation(null);
            try
            {
                DeclaredExecutableObservation result = await Task.Run(() => expectedSha256 is null
                    ? DeclaredExecutableInspector.InspectAsync(selected, run.Token)
                    : DeclaredExecutableInspector.InspectPinnedAsync(selected, expectedSha256, run.Token), run.Token);
                if (!run.IsCancellationRequested)
                {
                    setObservation(result);
                    setMessage(expectedSha256 is null ? "File inspected · version NotRun · no launch permission." :
                        "Profile SHA-256 matched inspected bytes · version NotRun · no launch permission.");
                }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException)
            { if (!run.IsCancellationRequested) setMessage(ExternalToolSetupDiagnostics.DescribeProfileFailure(ex)); }
            finally { if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        UseEffect(() => () => { operation?.Cancel(); operation = null; }, Array.Empty<object>());
        return ScrollView(VStack(8,
            TextBlock("Installation report · untrusted declarations").Bold().FontSize(20),
            string.IsNullOrWhiteSpace(Props.SetupGuidance) ? Empty() : VStack(6,
                TextBlock(Props.SetupGuidance)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    .AutomationName(InstallationReportPanelAutomationNames.SetupGuidance),
                Button("Back to workspace", Props.Close)
                    .AutomationName(InstallationReportPanelAutomationNames.BackToWorkspace)),
            TextBlock("Report paths, versions and archive hashes are not proof of executable identity or permission to run."),
            Props.Startup?.CreatedProfile == true ? TextBlock("Studio created a machine-local profile with no tool pins. Follow the setup instructions to configure tools; nothing runs automatically.") : Empty(),
            TextBox(profilePath, value => { operation?.Cancel(); setProfilePath(value); setProfileItems([]); },
                placeholderText: "Local external-tools profile (optional)").AutomationName(InstallationReportPanelAutomationNames.ProfilePath),
            HStack(6, Button("Load local tool profile", () => _ = ReadProfileAsync()).AutomationName(InstallationReportPanelAutomationNames.LoadProfile).IsEnabled(!busy),
                TextBlock("Machine-local settings · loading this profile does not verify or launch tools.")),
            TextBox(path, value => { operation?.Cancel(); setPath(value); setItems([]); setObservation(null); setMessage("Selection changed · NotRun."); },
                placeholderText: "Absolute path to installation-report.json").AutomationName(InstallationReportPanelAutomationNames.ReportPath),
            HStack(6, Button("Read installation report", () => _ = ReadAsync()).AutomationName(InstallationReportPanelAutomationNames.ReadReport).IsEnabled(!busy),
                Button("Cancel", () => operation?.Cancel()).AutomationName(InstallationReportPanelAutomationNames.Cancel).IsEnabled(busy)),
            TextBlock("Downloaded artifacts · report metadata only. These entries are not installations or executable pins; reported hashes are not rechecked here."),
            TextBox(downloadPath, value =>
                {
                    operation?.Cancel(); setDownloadPath(value); setDownloadedItems([]);
                    setShowStartupDownloadProblem(false); setMessage("Selection changed · report metadata not loaded.");
                },
                placeholderText: "Optional adjacent download-report.json").AutomationName(InstallationReportPanelAutomationNames.DownloadReportPath),
            HStack(6, Button("Read downloaded-artifact report", () => _ = ReadDownloadReportAsync()).AutomationName(InstallationReportPanelAutomationNames.ReadDownloadReport).IsEnabled(!busy),
                showStartupDownloadProblem && Props.Startup?.DownloadReportProblem is { } downloadProblem
                    ? TextBlock("Startup inventory: " + WorkbenchPreview.Text(downloadProblem, 512)) : Empty()),
            ForEach(downloadedItems.Select((item, index) => (item, index)), row =>
                VStack(2,
                    TextBlock(WorkbenchPreview.Text(row.item.Id, 128) + " · " +
                        WorkbenchPreview.Text(row.item.Status, 64) + " · download metadata only").Bold(),
                    TextBlock("Group/platform/kind: " + WorkbenchPreview.Text(row.item.Group, 64) + " / " +
                        WorkbenchPreview.Text(row.item.Platform, 64) + " / " + WorkbenchPreview.Text(row.item.Kind, 64)),
                    TextBlock("Reported version/artifact: " + WorkbenchPreview.Text(row.item.Version, 256) + " / " +
                        WorkbenchPreview.Text(row.item.FileName, 256)),
                    TextBlock("Reported local artifact path: " + WorkbenchPreview.Text(row.item.LocalPath, 512)),
                    TextBlock("Reported SHA-256: " + WorkbenchPreview.Text(row.item.Sha256, 64) +
                        $" · upstream hash matched in downloader report: {row.item.UpstreamVerified} · bytes: {row.item.Bytes}"))
                .WithKey("downloaded-tool-" + row.index)),
            TextBlock(message).AutomationName(InstallationReportPanelAutomationNames.Status),
            observation is null ? Empty() : VStack(2,
                TextBlock("Inspected file: " + WorkbenchPreview.Text(observation.Path, 512)),
                TextBlock("SHA-256: " + observation.Sha256),
                TextBlock($"Size: {observation.Bytes} bytes · Windows x64 PE: {observation.WindowsX64Pe} · version NotRun · untrusted"),
                Button("Use inspected file for slang-server setup", () => Props.ConfigureSlang(observation))
                    .AutomationName(InstallationReportPanelAutomationNames.ConfigureSlang)
                    .IsEnabled(!busy && observation.WindowsX64Pe &&
                        string.Equals(Path.GetFileName(observation.Path), "slang-server.exe", StringComparison.OrdinalIgnoreCase) &&
                        (profileItems.Any(x => ExternalToolProfileReader.MatchesObservation(x, "slang-server", observation)) ||
                         items.Any(x => x.Id == "slang-server" && string.Equals(x.DeclaredExecutable, observation.Path, StringComparison.OrdinalIgnoreCase)))),
                Button("Use inspected file for Verible setup", () => Props.ConfigureVerible(observation))
                    .AutomationName(InstallationReportPanelAutomationNames.ConfigureVerible)
                    .IsEnabled(!busy && observation.WindowsX64Pe &&
                        string.Equals(Path.GetFileName(observation.Path), "verible-verilog-lint.exe", StringComparison.OrdinalIgnoreCase) &&
                        (profileItems.Any(x => ExternalToolProfileReader.MatchesObservation(x, "verible", observation)) ||
                         items.Any(x => x.Id == "verible" && string.Equals(x.DeclaredExecutable, observation.Path, StringComparison.OrdinalIgnoreCase)))),
                Button("Use inspected file for Yosys setup", () => Props.ConfigureYosys(observation))
                    .AutomationName(InstallationReportPanelAutomationNames.ConfigureYosys)
                    .IsEnabled(!busy && observation.WindowsX64Pe &&
                        string.Equals(Path.GetFileName(observation.Path), "yosys.exe", StringComparison.OrdinalIgnoreCase) &&
                        (profileItems.Any(x => ExternalToolProfileReader.MatchesObservation(x, "oss-cad-suite", observation)) ||
                         items.Any(x => x.Id == "oss-cad-suite" && string.Equals(x.DeclaredExecutable, observation.Path, StringComparison.OrdinalIgnoreCase)))),
                Button("Use inspected file for GTKWave setup", () => Props.ConfigureGtkWave(observation))
                    .AutomationName(InstallationReportPanelAutomationNames.ConfigureGtkWave)
                    .IsEnabled(!busy && observation.WindowsX64Pe &&
                        string.Equals(Path.GetFileName(observation.Path), "gtkwave.exe", StringComparison.OrdinalIgnoreCase) &&
                        (profileItems.Any(x => ExternalToolProfileReader.MatchesObservation(x, "gtkwave", observation)) ||
                         items.Any(x => string.Equals(InstallationReportReader.SuiteGtkWaveCandidate(x), observation.Path, StringComparison.OrdinalIgnoreCase))))),
            profileItems.Count == 0 ? Empty() : VStack(4,
                TextBlock("Local configured executable pins · still unverified until inspected").Bold(),
                ForEach(profileItems.Select((item, index) => (item, index)), row =>
                    VStack(2,
                        TextBlock(row.item.Id + " · expected " + row.item.Version).Bold(),
                        TextBlock("Configured path: " + WorkbenchPreview.Text(row.item.ExecutablePath, 512)),
                        TextBlock("Configured SHA-256: " + row.item.ExecutableSha256),
                        Button("Inspect configured program", () => _ = InspectAsync(row.item.ExecutablePath, row.item.ExecutableSha256))
                            .AutomationName(InstallationReportPanelAutomationNames.InspectConfigured(row.item.Id))
                            .IsEnabled(!busy))
                    .WithKey("configured-tool-" + row.index))),
            ForEach(items.Select((item, index) => (item, index)), row =>
                VStack(2,
                    TextBlock(WorkbenchPreview.Text(row.item.Id, 128) + " · " + WorkbenchPreview.Text(row.item.Kind, 128) + " · " + WorkbenchPreview.Text(row.item.Status, 128)).Bold(),
                    TextBlock("Declared version: " + WorkbenchPreview.Text(row.item.Version, 256)),
                    TextBlock("Declared location: " + WorkbenchPreview.Text(row.item.DeclaredPath, 512)),
                    TextBlock("Declared program: " + WorkbenchPreview.Text(row.item.DeclaredExecutable, 512)),
                    TextBlock("Declared packages: " + WorkbenchPreview.Text(row.item.Requirements, 512)),
                    Button("Inspect declared program", () => _ = InspectAsync(row.item.DeclaredExecutable))
                        .AutomationName(InstallationReportPanelAutomationNames.InspectDeclared(row.item.Id))
                        .IsEnabled(!busy && row.item.DeclaredExecutable.Length > 0),
                    InstallationReportReader.SuiteGtkWaveCandidate(row.item) is { } candidate ?
                        Button("Inspect GTKWave candidate in suite bin", () => _ = InspectAsync(candidate))
                            .AutomationName(InstallationReportPanelAutomationNames.InspectGtkWaveCandidate(row.item.Id))
                            .IsEnabled(!busy) : Empty())
                    .WithKey("tool-" + row.index))
        ).Padding(12));
    }
}
