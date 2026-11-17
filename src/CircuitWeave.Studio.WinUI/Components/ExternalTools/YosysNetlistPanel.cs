using CircuitWeave.Studio.Schematic;
using CircuitWeave.Studio.Schematic.External;
using CircuitWeave.Studio.ToolProviders.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class YosysNetlistPanelAutomationNames
{
    internal const string ExecutablePath = "Yosys executable path";
    internal const string LibraryPath = "Yosys suite library directory";
    internal const string SuggestLibrary = "Suggest the Yosys suite library directory from its executable path";
    internal const string CheckInstallation = "Inspect Yosys executable and runtime file identity without launching Yosys";
    internal const string InstallationStatus = "Yosys installation identity and source execution status";
    internal const string ExpectedVersion = "Expected Yosys version for the explicit source inspection action";
    internal const string RtlPath = "Standalone Verilog or SystemVerilog source path";
    internal const string SourceRoot = "Multi-file HDL source root directory";
    internal const string ChooseSources = "Choose HDL files under the selected source root";
    internal const string PathList = "Plain UTF-8 ordered HDL path list";
    internal const string ImportPathList = "Import the selected ordered HDL path list";
    internal const string SourceFiles = "Selected ordered relative HDL source files";
    internal const string IncludeDirectories = "Relative HDL include directories";
    internal const string Defines = "HDL NAME equals VALUE preprocessor definitions";
    internal const string BlockedRun = "Yosys source inspection disabled while isolation is blocked";
    internal const string NetlistPath = "Existing Yosys write_json netlist path";
    internal const string TopModule = "Optional netlist top module filter";
    internal const string BrowseNetlist = "Choose an existing Yosys JSON netlist file";
    internal const string LoadNetlist = "Load bounded existing Yosys JSON netlist without running Yosys";
    internal const string Recheck = "Recheck captured netlist or source bytes for changes";
    internal const string Cancel = "Cancel current Yosys inspection or file selection";
    internal const string Status = "Yosys netlist inspection status and qualification limits";
    internal const string BitLookup = "Look up a numeric netlist bit ID in the selected module";
    internal const string NameFilter = "Filter net names and cell names or types in the selected module";
    internal const string SelectModule = "Select Yosys netlist module";
    internal const string SelectCell = "Select Yosys netlist cell";
    internal const string OpenDeclaration = "Open referenced module declaration from selected netlist cell";

    internal static IReadOnlyList<string> All =>
        [ExecutablePath, LibraryPath, SuggestLibrary, CheckInstallation, InstallationStatus,
            ExpectedVersion, RtlPath, SourceRoot, ChooseSources, PathList, ImportPathList,
            SourceFiles, IncludeDirectories, Defines, BlockedRun, NetlistPath, TopModule,
            BrowseNetlist, LoadNetlist, Recheck, Cancel, Status, BitLookup, NameFilter,
            SelectModule, SelectCell, OpenDeclaration];
}

internal sealed record YosysNetlistPanelProps(DeclaredExecutableObservation? SuggestedExecutable,
    ExternalToolProfileEntry? ProfilePin, YosysRuntimeProfile? RuntimePin);

internal sealed class YosysNetlistPanel : Component<YosysNetlistPanelProps>
{
    private CancellationTokenSource? _operation;
    private YosysObservationMonitor? _monitor;

    public override Element Render()
    {
        (string? path, Action<string>? setPath) = UseState("");
        (string? top, Action<string>? setTop) = UseState("");
        (YosysFileObservation? observation, Action<YosysFileObservation?>? setObservation) = UseState<YosysFileObservation?>(null);
        (string? moduleName, Action<string>? setModuleName) = UseState("");
        (string? cellId, Action<string>? setCellId) = UseState("");
        (int? selectedBit, Action<int?>? setSelectedBit) = UseState<int?>(null);
        (string? nameFilter, Action<string>? setNameFilter) = UseState("");
        (string? bitText, Action<string>? setBitText) = UseState("");
        (string? message, Action<string>? setMessage) = UseState("Choose a local Yosys write_json file.");
        (bool busy, Action<bool>? setBusy) = UseState(false);
        ExternalToolProfileEntry? configuredYosys = Props.ProfilePin;
        (string? yosysPath, Action<string>? setYosysPath) = UseState(Props.SuggestedExecutable?.Path ?? configuredYosys?.ExecutablePath ?? "");
        (string? libraryPath, Action<string>? setLibraryPath) = UseState(Props.RuntimePin?.LibraryDirectory ?? "");
        (YosysWindowsInstallation? installation, Action<YosysWindowsInstallation?>? setInstallation) = UseState<YosysWindowsInstallation?>(null);
        (string? installationMessage, Action<string>? setInstallationMessage) = UseState(Props.SuggestedExecutable is null
            ? "Optional: inspect a local installation's identity. Source execution is blocked; an existing JSON netlist can be loaded below."
            : "NotRun · executable suggested; identity inspection does not enable source execution. An existing JSON netlist can be loaded below.");
        (string? yosysVersion, Action<string>? setYosysVersion) = UseState(Props.RuntimePin?.ExpectedVersion ?? "");
        (string? rtlPath, Action<string>? setRtlPath) = UseState("");
        (string? sourceRoot, Action<string>? setSourceRoot) = UseState("");
        (string? sourceFiles, Action<string>? setSourceFiles) = UseState("");
        (string? listPath, Action<string>? setListPath) = UseState("");
        (string? includeDirs, Action<string>? setIncludeDirs) = UseState("");
        (string? defineText, Action<string>? setDefineText) = UseState("");
        (YosysSourceSet? sourceSet, Action<YosysSourceSet?>? setSourceSet) = UseState<YosysSourceSet?>(null);

        async Task ArmMonitorAsync(YosysFileObservation captured, YosysSourceSet? sources, CancellationToken token)
        {
            _monitor?.Dispose(); _monitor = null;
            string root = sources is null ? Path.GetDirectoryName(captured.AbsolutePath)! : captured.AbsolutePath;
            string[] files = sources is null ? new[] { Path.GetFileName(captured.AbsolutePath) } :
                sources.Files.Select(f => f.RelativePath.Replace('/', Path.DirectorySeparatorChar)).ToArray();
            YosysObservationMonitor monitor = await YosysObservationMonitor.StartAsync(root, files, async ct =>
            {
                if (sources is not null) await sources.RequireCurrentAsync(ct);
                else if (!await new YosysFileInspection().IsCurrentAsync(captured, ct))
                    throw new InvalidDataException("STALE: selected source changed.");
            }, token);
            _monitor = monitor;
            _ = ObserveChangesAsync(monitor);
        }

        async Task ObserveChangesAsync(YosysObservationMonitor monitor)
        {
            YosysObservationCompletion completion = await monitor.Completion;
            string reason = completion.Reason;
            if (!ReferenceEquals(_monitor, monitor)) return;
            _monitor = null; monitor.Dispose();
            _operation?.Cancel(); setObservation(null); setSourceSet(null); setSelectedBit(null); setBitText(""); setCellId("");
            setMessage(reason + " Run or load it again.");
        }

        async Task RunYosysAsync()
        {
            if (_operation is not null || installation is null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation;
            setBusy(true);
            _monitor?.Dispose(); _monitor = null;
            setObservation(null);
            setSourceSet(null);
            setSelectedBit(null);
            setBitText("");
            setMessage("Running approved Yosys version check and structural observation…");
            try
            {
                if (!string.IsNullOrWhiteSpace(sourceFiles))
                {
                    string[] files = sourceFiles.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    string[] includes = includeDirs.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    Dictionary<string, string> defines = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (string entry in defineText.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        string[] pair = entry.Split('=', 2);
                        if (pair.Length != 2 || !defines.TryAdd(pair[0], pair[1]))
                            throw new ArgumentException("Defines must be unique NAME=VALUE entries separated by semicolons.");
                    }
                    YosysMultiFileResult multi = await Task.Run(() => new YosysMultiFileRun().RunAsync(installation,
                        yosysVersion.Trim(), sourceRoot.Trim(), files, top.Trim(), includes, defines, true, operation.Token,
                        StudioLaunchArguments.ExternalTools?.Profile?.ExecutionLimits), operation.Token);
                    if (operation.IsCancellationRequested) return;
                    if (multi.Status != CircuitWeave.Studio.ToolProviders.ToolRunStatus.CompletedUnqualified ||
                        multi.Json is null || multi.Sources is null)
                    { setMessage("Blocked · " + WorkbenchPreview.Text(multi.Message, 512)); return; }
                    SchematicSnapshot multiSnapshot = new YosysNetlistInspector().Parse(System.Text.Encoding.UTF8.GetBytes(multi.Json), top.Trim(), operation.Token);
                    await multi.Sources.RequireCurrentAsync(operation.Token);
                    YosysFileObservation multiObservation = new YosysFileObservation(sourceRoot.Trim(), multi.Sources.SnapshotSha256, 0, multiSnapshot);
                    await ArmMonitorAsync(multiObservation, multi.Sources, operation.Token);
                    if (operation.IsCancellationRequested) return;
                    setSourceSet(multi.Sources);
                    setObservation(multiObservation);
                    setModuleName(multiSnapshot.TopModule);
                    setCellId("");
                    setMessage(multi.Message + " · source context SHA-256 " + multi.Sources.SnapshotSha256 + " · JSON SHA-256 " + multi.JsonSha256);
                    return;
                }
                YosysStructuralResult result = await Task.Run(() => new YosysStructuralRun().RunAsync(installation,
                    yosysVersion.Trim(), rtlPath.Trim(), top.Trim(), true, operation.Token,
                    StudioLaunchArguments.ExternalTools?.Profile?.ExecutionLimits), operation.Token);
                if (operation.IsCancellationRequested) return;
                if (result.Status != CircuitWeave.Studio.ToolProviders.ToolRunStatus.CompletedUnqualified ||
                    result.Json is null || result.SourceSha256 is null)
                { setMessage("Blocked · " + WorkbenchPreview.Text(result.Message, 512)); return; }
                SchematicSnapshot snapshot = new YosysNetlistInspector().Parse(System.Text.Encoding.UTF8.GetBytes(result.Json), top.Trim(), operation.Token);
                YosysFileObservation sourceObservation = new YosysFileObservation(rtlPath.Trim(), result.SourceSha256, 0, snapshot);
                await ArmMonitorAsync(sourceObservation, null, operation.Token);
                if (operation.IsCancellationRequested) return;
                setObservation(sourceObservation);
                setModuleName(snapshot.TopModule);
                setCellId("");
                setMessage(result.Message + " · source SHA-256 " + result.SourceSha256 + " · JSON SHA-256 " + result.JsonSha256);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or
                                       ArgumentException or UnsupportedYosysNetlistException or NotSupportedException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally
            {
                if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); }
            }
        }

        async Task CheckInstallationAsync()
        {
            if (_operation is not null) return;
            if (string.IsNullOrWhiteSpace(yosysPath) || string.IsNullOrWhiteSpace(libraryPath))
            { setInstallation(null); setInstallationMessage("Blocked · enter both the Yosys executable and suite lib directory before checking installation identity."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation;
            setBusy(true);
            setInstallation(null);
            setInstallationMessage("Checking Windows x64 executable and dependencies…");
            try
            {
                YosysWindowsInstallation result = await Task.Run(() => YosysWindowsInstallation.CaptureAsync(
                    yosysPath.Trim(), libraryPath.Trim(), operation.Token), operation.Token);
                if (operation.IsCancellationRequested) return;
                if (configuredYosys is not null &&
                    (!string.Equals(yosysPath.Trim(), configuredYosys.ExecutablePath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                     !string.Equals(result.FileSha256["yosys.exe"], configuredYosys.ExecutableSha256, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Yosys executable differs from the startup profile pin.");
                if (Props.RuntimePin is { } savedRuntime &&
                    (!string.Equals(libraryPath.Trim(), savedRuntime.LibraryDirectory, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                     !string.Equals(result.IdentitySha256, savedRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase) ||
                     result.FileSha256.Count != savedRuntime.FileSha256.Count ||
                     result.FileSha256.Any(pair => !savedRuntime.FileSha256.TryGetValue(pair.Key, out string? savedHash) ||
                         !string.Equals(pair.Value, savedHash, StringComparison.OrdinalIgnoreCase))))
                    throw new InvalidDataException("STALE: Yosys executable or fixed runtime DLL set differs from startup profile.");
                setInstallation(result);
                setInstallationMessage("Files present · Windows x64 PE · version NotRun · source execution Blocked · identity " + result.IdentitySha256);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or
                                       UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                                       BadImageFormatException or NotSupportedException)
            {
                if (!operation.IsCancellationRequested)
                    setInstallationMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512));
            }
            finally
            {
                if (ReferenceEquals(_operation, operation))
                {
                    _operation = null;
                    setBusy(false);
                }
            }
        }

        void Invalidate()
        {
            _operation?.Cancel();
            _monitor?.Dispose(); _monitor = null;
            setObservation(null);
            setSourceSet(null);
            setModuleName("");
            setCellId("");
            setSelectedBit(null);
            setBitText("");
            setMessage("Selection changed · NotRun.");
        }

        async Task PickSourcesAsync()
        {
            if (_operation is not null) return;
            if (string.IsNullOrWhiteSpace(sourceRoot))
            { setMessage("Blocked · enter an absolute source directory before choosing files."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; setBusy(true);
            try
            {
                string root = SelectedHdlPaths.ValidateSourceRoot(sourceRoot.Trim());
                IReadOnlyList<string> selected = await StudioFilePicker.PickHdlSourcesAsync(root);
                if (operation.IsCancellationRequested || selected.Count == 0) return;
                IReadOnlyList<string> ordered = SelectedHdlPaths.FromAbsolutePaths(sourceRoot.Trim(), selected);
                if (ordered.Any(file => !(file.EndsWith(".sv", StringComparison.Ordinal) ||
                    file.EndsWith(".v", StringComparison.Ordinal) || file.EndsWith(".svh", StringComparison.Ordinal) ||
                    file.EndsWith(".vh", StringComparison.Ordinal))))
                    throw new InvalidDataException("Yosys currently supports only lowercase .v, .sv, .vh and .svh extensions.");
                if (operation.IsCancellationRequested) return;
                _monitor?.Dispose(); _monitor = null;
                setObservation(null); setSourceSet(null); setModuleName(""); setCellId(""); setSelectedBit(null); setBitText("");
                setSourceFiles(string.Join(';', ordered));
                setMessage($"Selected {ordered.Count} files · review and edit compilation order · no tool has run.");
            }
            catch (System.Runtime.InteropServices.COMException ex)
            { if (!operation.IsCancellationRequested) setMessage($"Blocked · Windows file picker failed (0x{ex.HResult:X8}). Enter relative HDL paths manually, separated by semicolons."); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                       System.Security.SecurityException or ArgumentException or InvalidOperationException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); } }
        }

        async Task ImportSourcesAsync()
        {
            if (_operation is not null) return;
            if (string.IsNullOrWhiteSpace(sourceRoot) || string.IsNullOrWhiteSpace(listPath))
            { setMessage("Blocked · enter the source directory and plain path-list file before importing."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; setBusy(true);
            try
            {
                IReadOnlyList<string> ordered = await Task.Run(() => SelectedHdlPaths.FromPlainListAsync(
                    sourceRoot.Trim(), listPath.Trim(), operation.Token), operation.Token);
                if (ordered.Any(file => !(file.EndsWith(".sv", StringComparison.Ordinal) ||
                    file.EndsWith(".v", StringComparison.Ordinal) || file.EndsWith(".svh", StringComparison.Ordinal) ||
                    file.EndsWith(".vh", StringComparison.Ordinal))))
                    throw new InvalidDataException("Yosys currently supports only lowercase .v, .sv, .vh and .svh extensions.");
                if (operation.IsCancellationRequested) return;
                _monitor?.Dispose(); _monitor = null;
                setObservation(null); setSourceSet(null); setModuleName(""); setCellId(""); setSelectedBit(null); setBitText("");
                setSourceFiles(string.Join(';', ordered));
                setMessage($"Imported {ordered.Count} literal paths in list order · review the selection · no tool has run.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                       System.Security.SecurityException or ArgumentException or NotSupportedException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); } }
        }

        async Task LoadAsync()
        {
            if (_operation is not null) return;
            if (string.IsNullOrWhiteSpace(path))
            { setMessage("Blocked · select a Yosys JSON path before loading."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation;
            setBusy(true);
            _monitor?.Dispose(); _monitor = null;
            setObservation(null);
            setSourceSet(null);
            setSelectedBit(null);
            setBitText("");
            setCellId("");
            setMessage("Reading and validating structural netlist…");
            try
            {
                YosysFileObservation result = await Task.Run(() => new YosysFileInspection().LoadAsync(path.Trim(),
                    string.IsNullOrWhiteSpace(top) ? null : top.Trim(), operation.Token), operation.Token);
                if (operation.IsCancellationRequested) return;
                await ArmMonitorAsync(result, null, operation.Token);
                if (operation.IsCancellationRequested) return;
                setObservation(result);
                setModuleName(result.Snapshot.TopModule);
                setMessage("STRUCTURAL ONLY · verification NotRun · captured SHA-256 " + result.Sha256);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or
                                       UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                                       UnsupportedYosysNetlistException or NotSupportedException)
            {
                if (!operation.IsCancellationRequested)
                    setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512));
            }
            finally
            {
                if (ReferenceEquals(_operation, operation))
                {
                    _operation = null;
                    setBusy(false);
                }
            }
        }

        async Task RecheckAsync()
        {
            if (_operation is not null || observation is null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation;
            setBusy(true);
            try
            {
                bool current = await Task.Run(async () =>
                {
                    if (sourceSet is null)
                        return await new YosysFileInspection().IsCurrentAsync(observation, operation.Token);
                    try { await sourceSet.RequireCurrentAsync(operation.Token); return true; }
                    catch (InvalidDataException) { return false; }
                }, operation.Token);
                if (operation.IsCancellationRequested) return;
                if (current) setMessage("Source matches captured SHA-256 · STRUCTURAL ONLY · verification NotRun");
                else
                {
                    _monitor?.Dispose(); _monitor = null;
                    setObservation(null);
                    setSourceSet(null);
                    setMessage("STALE · captured source changed. Run or load it again.");
                }
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or
                                       UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                if (!operation.IsCancellationRequested)
                {
                    _monitor?.Dispose(); _monitor = null;
                    setObservation(null);
                    setSourceSet(null);
                    setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512));
                }
            }
            finally
            {
                if (ReferenceEquals(_operation, operation))
                {
                    _operation = null;
                    setBusy(false);
                }
            }
        }

        async Task BrowseAsync()
        {
            try
            {
                string? selected = await StudioFilePicker.PickYosysJsonAsync();
                if (selected is null) return;
                Invalidate();
                setPath(selected);
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or
                                       System.Runtime.InteropServices.COMException or System.Security.SecurityException)
            { setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
        }

        UseEffect(() => () =>
        {
            CancellationTokenSource? operation = _operation;
            _operation = null;
            operation?.Cancel();
            _monitor?.Dispose(); _monitor = null;
        }, Array.Empty<object>());

        IReadOnlyList<SchematicModule> modules = observation?.Snapshot.Modules ?? Array.Empty<SchematicModule>();
        SchematicModule? selectedModule = modules.FirstOrDefault(m => m.Name == moduleName);
        SchematicCell? selectedCell = selectedModule?.Cells.FirstOrDefault(c => c.Id == cellId);
        return ScrollView(VStack(8,
            TextBlock("Yosys netlist · structural inspection").Bold().FontSize(20),
            TextBlock("Yosys installation identity").Bold(),
            TextBox(yosysPath, value => { _operation?.Cancel(); setYosysPath(value); setInstallation(null); setInstallationMessage("Path changed · check again."); },
                placeholderText: "Absolute path to yosys.exe").AutomationName(YosysNetlistPanelAutomationNames.ExecutablePath),
            TextBox(libraryPath, value => { _operation?.Cancel(); setLibraryPath(value); setInstallation(null); setInstallationMessage("Path changed · check again."); },
                placeholderText: "Absolute path to OSS CAD Suite lib directory").AutomationName(YosysNetlistPanelAutomationNames.LibraryPath),
            Button("Suggest suite lib directory", () =>
            {
                if (string.IsNullOrWhiteSpace(yosysPath))
                { setInstallationMessage("Blocked · enter a Yosys executable path before suggesting its suite lib directory."); return; }
                string? candidate = InstallationReportReader.SuiteLibraryCandidate(yosysPath.Trim());
                if (candidate is null) { setInstallationMessage("Blocked · select a canonical yosys.exe under a bin directory."); return; }
                setLibraryPath(candidate); setInstallation(null);
                setInstallationMessage("Suggested path only · identity inspection does not enable source execution.");
            }).IsEnabled(!busy && !string.IsNullOrWhiteSpace(yosysPath)).AutomationName(YosysNetlistPanelAutomationNames.SuggestLibrary),
            Button("Check installation identity", () => _ = CheckInstallationAsync()).IsEnabled(!busy && !string.IsNullOrWhiteSpace(yosysPath) && !string.IsNullOrWhiteSpace(libraryPath))
                .AutomationName(YosysNetlistPanelAutomationNames.CheckInstallation),
            TextBlock(installationMessage).AutomationName(YosysNetlistPanelAutomationNames.InstallationStatus),
            TextBlock("The captured hashes identify local files; they do not authenticate them or authorize execution."),
            ForEach(installation?.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray() ?? [],
                entry => TextBlock(entry.Key + " · " + entry.Value).WithKey(entry.Key)),
            TextBox(yosysVersion, value => { setYosysVersion(value); Invalidate(); },
                placeholderText: "Expected Yosys version, e.g. 0.70+368").AutomationName(YosysNetlistPanelAutomationNames.ExpectedVersion),
            TextBox(rtlPath, value => { setRtlPath(value); Invalidate(); },
                placeholderText: "Absolute path to standalone Verilog or SystemVerilog source").AutomationName(YosysNetlistPanelAutomationNames.RtlPath),
            TextBox(sourceRoot, value => { setSourceRoot(value); Invalidate(); },
                placeholderText: "Multi-file source root (absolute path)").AutomationName(YosysNetlistPanelAutomationNames.SourceRoot),
            Button("Choose HDL files under source directory", () => _ = PickSourcesAsync()).IsEnabled(!busy)
                .AutomationName(YosysNetlistPanelAutomationNames.ChooseSources),
            TextBox(listPath, setListPath, placeholderText: "Absolute path to plain UTF-8 HDL path list")
                .AutomationName(YosysNetlistPanelAutomationNames.PathList).IsEnabled(!busy),
            Button("Import plain ordered path list", () => _ = ImportSourcesAsync()).IsEnabled(!busy && !string.IsNullOrWhiteSpace(sourceRoot) && !string.IsNullOrWhiteSpace(listPath))
                .AutomationName(YosysNetlistPanelAutomationNames.ImportPathList),
            TextBlock("One relative HDL path per line; flags, comments and nested lists are refused."),
            TextBox(sourceFiles, value => { setSourceFiles(value); Invalidate(); },
                placeholderText: "Relative .sv/.v and header files separated by semicolons").AutomationName(YosysNetlistPanelAutomationNames.SourceFiles),
            TextBlock("Review compilation order; Yosys currently accepts lowercase .v, .sv, .vh and .svh extensions."),
            TextBox(includeDirs, value => { setIncludeDirs(value); Invalidate(); },
                placeholderText: "Optional relative include directories separated by semicolons").AutomationName(YosysNetlistPanelAutomationNames.IncludeDirectories),
            TextBox(defineText, value => { setDefineText(value); Invalidate(); },
                placeholderText: "Optional NAME=VALUE defines separated by semicolons").AutomationName(YosysNetlistPanelAutomationNames.Defines),
            Button("Allow once and inspect RTL", () => _ = RunYosysAsync()).IsEnabled(false)
                .AutomationName(YosysNetlistPanelAutomationNames.BlockedRun),
            TextBlock("BLOCKED: Yosys source execution is temporarily disabled. Windows AppContainer was observed reading a system file outside the selected stage through an HDL include. Load an existing netlist below."),
            TextBox(path, value => { setPath(value); Invalidate(); },
                placeholderText: "Absolute path to Yosys write_json file").AutomationName(YosysNetlistPanelAutomationNames.NetlistPath),
            TextBox(top, value => { setTop(value); Invalidate(); },
                placeholderText: "Optional top module").AutomationName(YosysNetlistPanelAutomationNames.TopModule),
            HStack(6,
                Button("Browse…", () => _ = BrowseAsync()).IsEnabled(!busy).AutomationName(YosysNetlistPanelAutomationNames.BrowseNetlist),
                Button("Load netlist", () => _ = LoadAsync()).IsEnabled(!busy && !string.IsNullOrWhiteSpace(path))
                    .AutomationName(YosysNetlistPanelAutomationNames.LoadNetlist),
                Button("Recheck source", () => _ = RecheckAsync()).IsEnabled(!busy && observation is not null)
                    .AutomationName(YosysNetlistPanelAutomationNames.Recheck),
                Button("Cancel", () => { _operation?.Cancel(); setMessage("Cancelled · NotRun."); }).IsEnabled(busy)
                    .AutomationName(YosysNetlistPanelAutomationNames.Cancel)),
            TextBlock(message).AutomationName(YosysNetlistPanelAutomationNames.Status),
            TextBlock("Source monitoring closes stale observations; recheck before relying on captured bytes."),
            sourceSet is null ? Empty() : VStack(4,
                TextBlock("Captured source context · structural observation only").Bold(),
                TextBlock("Top: " + sourceSet.Context.TopModule),
                TextBlock("Include directories: " + (sourceSet.Context.IncludeDirectories.Count == 0 ? "(none)" :
                    string.Join("; ", sourceSet.Context.IncludeDirectories))),
                TextBlock("Defines: " + (sourceSet.Context.Defines.Count == 0 ? "(none)" :
                    string.Join("; ", sourceSet.Context.Defines.Select(entry => entry.Key + "=" + entry.Value)))),
                TextBlock("Matching snapshot identities indicate matching selected bytes and context, not equivalent tool interpretations.")),
            ForEach(sourceSet?.Files.ToArray() ?? [], file =>
                TextBlock(WorkbenchPreview.Text(file.RelativePath, 160) + " · SHA-256 " + file.Sha256)
                    .WithKey(file.RelativePath)),
            ForEach(modules, module =>
                Button("Module " + WorkbenchPreview.Text(module.Name, 128),
                    () => { setModuleName(module.Name); setCellId(""); setSelectedBit(null); setBitText(""); })
                    .AutomationName(YosysNetlistPanelAutomationNames.SelectModule + " " +
                        WorkbenchPreview.Text(module.Name, 128))
                    .WithKey(module.Id)),
            selectedModule is null ? Empty() : VStack(6,
                TextBlock("Module " + WorkbenchPreview.Text(selectedModule.Name, 128)).Bold(),
                TextBlock($"{selectedModule.Ports.Count} ports · {selectedModule.Nets.Count} nets · {selectedModule.Cells.Count} cells"),
                YosysConnectivityView.Render(selectedModule, setCellId, selectedBit, setSelectedBit),
                TextBlock("Module-local numeric bit lookup · structural observation only"),
                TextBox(bitText, setBitText, placeholderText: "Numeric bit ID").AutomationName(YosysNetlistPanelAutomationNames.BitLookup),
                string.IsNullOrWhiteSpace(bitText) ? Empty() :
                    !int.TryParse(bitText, out int bitId) || bitId < 0 ? TextBlock("Enter a nonnegative numeric bit ID.") :
                    RenderBitLookup(selectedModule, bitId),
                TextBox(nameFilter, setNameFilter, placeholderText: "Filter net name or cell name/type")
                    .AutomationName(YosysNetlistPanelAutomationNames.NameFilter),
                ForEach(selectedModule.Ports.Take(100), port =>
                    TextBlock($"{port.Direction} {WorkbenchPreview.Text(port.Vector.Name, 128)} " +
                        $"[{port.Vector.Width} bits] · " + Bits(port.Vector.Bits))
                        .WithKey(port.Id)),
                TextBlock("Nets").Bold(),
                ForEach(selectedModule.Nets.Where(net => string.IsNullOrWhiteSpace(nameFilter) ||
                    net.Vector.Name.Contains(nameFilter.Trim(), StringComparison.OrdinalIgnoreCase)).Take(100), net =>
                    TextBlock($"{WorkbenchPreview.Text(net.Vector.Name, 128)} · " + Bits(net.Vector.Bits))
                        .WithKey(net.Id)),
                TextBlock($"Matching nets: {selectedModule.Nets.Count(net => string.IsNullOrWhiteSpace(nameFilter) || net.Vector.Name.Contains(nameFilter.Trim(), StringComparison.OrdinalIgnoreCase))} · first 100 shown."),
                TextBlock("Cells").Bold(),
                ForEach(selectedModule.Cells.Where(cell => string.IsNullOrWhiteSpace(nameFilter) ||
                    cell.Name.Contains(nameFilter.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    cell.Type.Contains(nameFilter.Trim(), StringComparison.OrdinalIgnoreCase)).Take(200), cell =>
                    Button($"{WorkbenchPreview.Text(cell.Name, 128)} · {WorkbenchPreview.Text(cell.Type, 128)}",
                        () => setCellId(cell.Id))
                        .AutomationName(YosysNetlistPanelAutomationNames.SelectCell + " " +
                            WorkbenchPreview.Text(cell.Name, 128) + " type " + WorkbenchPreview.Text(cell.Type, 128))
                        .WithKey(cell.Id)),
                TextBlock($"Matching cells: {selectedModule.Cells.Count(cell => string.IsNullOrWhiteSpace(nameFilter) || cell.Name.Contains(nameFilter.Trim(), StringComparison.OrdinalIgnoreCase) || cell.Type.Contains(nameFilter.Trim(), StringComparison.OrdinalIgnoreCase))} · first 200 shown."),
                selectedCell is null ? Empty() : VStack(4,
                    TextBlock("Pins · " + WorkbenchPreview.Text(selectedCell.Name, 128)).Bold(),
                    selectedCell.ModuleReference is null ? Empty() :
                        Button("Open module declaration " + WorkbenchPreview.Text(selectedCell.ModuleReference, 100),
                            () => { setModuleName(selectedCell.ModuleReference); setCellId(""); setSelectedBit(null); setBitText(""); })
                            .AutomationName(YosysNetlistPanelAutomationNames.OpenDeclaration + " " +
                                WorkbenchPreview.Text(selectedCell.ModuleReference, 100)),
                    selectedCell.ModuleReference is null ? Empty() : TextBlock("Module declaration only; bit IDs are scoped to that module, not this instance."),
                    ForEach(selectedCell.Pins, pin =>
                        TextBlock($"{pin.Direction} {WorkbenchPreview.Text(pin.Name, 128)} · " + Bits(pin.Bits))
                            .WithKey(pin.Id))))
        ).Padding(12));
    }

    private static string Bits(IReadOnlyList<SchematicBit> bits) =>
        string.Join(", ", bits.Take(32).Select(bit => bit.NumericId?.ToString() ?? bit.Constant)) +
        (bits.Count > 32 ? ", …" : "");

    private static Element RenderBitLookup(SchematicModule module, int bitId)
    {
        ConnectivityBitMatches found = SchematicConnectivityLayout.FindBit(module, bitId);
        return VStack(4,
            TextBlock($"Bit #{bitId} · {found.Total} port/pin occurrences · {found.Aliases.Total} net labels · first 100/20 shown."),
            ForEach(found.Endpoints.Select((name, index) => (name, index)), row =>
                TextBlock(WorkbenchPreview.Text(row.name, 256)).WithKey("bit-endpoint-" + row.index)),
            ForEach(found.Aliases.Names.Select((name, index) => (name, index)), row =>
                TextBlock("Net · " + WorkbenchPreview.Text(row.name, 256)).WithKey("bit-alias-" + row.index)));
    }
}
