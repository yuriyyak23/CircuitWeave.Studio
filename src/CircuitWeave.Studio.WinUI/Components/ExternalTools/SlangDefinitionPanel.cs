using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class SlangDefinitionPanelAutomationNames
{
    internal static string Status(string? message) => ToolCenterStatusAccessibility.AutomationName(
        "Slang definition session status", message ?? "Status unavailable.");
}

internal sealed record SlangDefinitionPanelProps(DeclaredExecutableObservation? SuggestedExecutable);

internal sealed class SlangDefinitionPanel : Component<SlangDefinitionPanelProps>
{
    private CancellationTokenSource? _operation;
    private SlangLiveWorkspace? _live;
    private SlangDiagnosticOrder _diagnosticOrder = new();

    public override Element Render()
    {
        (string? path, Action<string>? setPath) = UseState(Props.SuggestedExecutable?.Path ?? "");
        (string? version, Action<string>? setVersion) = UseState("");
        (string? sha, Action<string>? setSha) = UseState(Props.SuggestedExecutable?.Sha256 ?? "");
        (string? sourceRoot, Action<string>? setSourceRoot) = UseState("");
        (string? files, Action<string>? setFiles) = UseState("");
        (string? listPath, Action<string>? setListPath) = UseState("");
        (string? includes, Action<string>? setIncludes) = UseState("");
        (string? defines, Action<string>? setDefines) = UseState("");
        (string? top, Action<string>? setTop) = UseState("");
        (string? originFile, Action<string>? setOriginFile) = UseState("");
        (string? line, Action<string>? setLine) = UseState("1");
        (string? column, Action<string>? setColumn) = UseState("1");
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (bool liveOpen, Action<bool>? setLiveOpen) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState(Props.SuggestedExecutable is null
            ? "NotRun · configure the server and selected source files."
            : "NotRun · inspected file suggested; enter trusted version and approve each launch.");
        (IReadOnlyList<HdlExternalLocation>? locations, Action<IReadOnlyList<HdlExternalLocation>>? setLocations) = UseState<IReadOnlyList<HdlExternalLocation>>(Array.Empty<HdlExternalLocation>());
        (IReadOnlyList<HdlExternalDiagnostic>? diagnostics, Action<IReadOnlyList<HdlExternalDiagnostic>>? setDiagnostics) = UseState<IReadOnlyList<HdlExternalDiagnostic>>(Array.Empty<HdlExternalDiagnostic>());
        (SlangSourceExcerpt? excerpt, Action<SlangSourceExcerpt?>? setExcerpt) = UseState<SlangSourceExcerpt?>(null);

        void Invalidate()
        {
            _operation?.Cancel();
            setLocations(Array.Empty<HdlExternalLocation>());
            setDiagnostics(Array.Empty<HdlExternalDiagnostic>());
            setExcerpt(null);
            setMessage("NotRun · selection changed.");
        }

        // A query position does not change the pinned source set. Keep the
        // session's observed diagnostics while dropping the old query result.
        void InvalidateQuery()
        {
            _operation?.Cancel();
            setLocations(Array.Empty<HdlExternalLocation>());
            setExcerpt(null);
            setMessage("Query position changed · source will be rechecked before the next query · NotRun.");
        }

        (string[] Files, string[] Includes, Dictionary<string, string> Defines) ParseSelection()
        {
            string[] selectedFiles = (files ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string[] selectedIncludes = (includes ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (selectedFiles.Length == 0)
                throw new ArgumentException("Select at least one HDL source file.");
            Dictionary<string, string> selectedDefines = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string definition in (defines ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int separator = definition.IndexOf('=');
                if (separator <= 0 || separator != definition.LastIndexOf('=') ||
                    !selectedDefines.TryAdd(definition[..separator], definition[(separator + 1)..]))
                    throw new ArgumentException("Defines must be unique NAME=VALUE entries.");
            }
            return (selectedFiles, selectedIncludes, selectedDefines);
        }

        async Task CheckSelectionAsync()
        {
            if (_operation is not null || _live is not null) return;
            if (string.IsNullOrWhiteSpace(sourceRoot))
            { setMessage("Enter an absolute source directory before checking the snapshot."); return; }
            if (string.IsNullOrWhiteSpace(top))
            { setMessage("Enter the top module before checking the snapshot."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; setBusy(true); setLocations([]); setDiagnostics([]); setExcerpt(null);
            setMessage("Checking selected source snapshot · no tool will run…");
            try
            {
                (string[] Files, string[] Includes, Dictionary<string, string> Defines) selection = ParseSelection();
                (int Count, string Digest) summary = await Task.Run(async () =>
                {
                    using SlangSourceStage stage = await SlangSourceStage.CreateAsync(sourceRoot.Trim(), selection.Files,
                        top.Trim(), selection.Includes, selection.Defines, operation.Token);
                    return (Count: stage.Workspace.Files.Count, Digest: stage.Workspace.Source.SnapshotDigest);
                }, operation.Token);
                if (!operation.IsCancellationRequested)
                    setMessage($"Snapshot checked · {summary.Count} files · {summary.Digest} · no server run; sources will be checked again on launch · NotRun.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); } }
        }

        async Task PickSourcesAsync()
        {
            if (_operation is not null || _live is not null) return;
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
                if (operation.IsCancellationRequested) return;
                setLocations([]); setDiagnostics([]); setExcerpt(null);
                setFiles(string.Join(';', ordered));
                // The picker order is not a compilation order.  Prefill only an
                // empty query field, and leave the selected list editable.
                if (string.IsNullOrWhiteSpace(originFile))
                {
                    string? firstSource = ordered.FirstOrDefault(file =>
                        file.EndsWith(".sv", StringComparison.OrdinalIgnoreCase) ||
                        file.EndsWith(".v", StringComparison.OrdinalIgnoreCase));
                    if (firstSource is not null) setOriginFile(firstSource);
                }
                setMessage($"Selected {ordered.Count} files · review and edit compilation order · no tool has run.");
            }
            catch (System.Runtime.InteropServices.COMException ex)
            { if (!operation.IsCancellationRequested) setMessage($"Blocked · Windows file picker failed (0x{ex.HResult:X8}). Enter relative HDL paths manually, separated by semicolons."); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or
                                       ArgumentException or InvalidOperationException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); } }
        }

        async Task ImportSourcesAsync()
        {
            if (_operation is not null || _live is not null) return;
            if (string.IsNullOrWhiteSpace(sourceRoot))
            { setMessage("Enter an absolute source directory before importing a path list."); return; }
            if (string.IsNullOrWhiteSpace(listPath))
            { setMessage("Enter the UTF-8 HDL path-list file before importing."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; setBusy(true);
            try
            {
                IReadOnlyList<string> ordered = await Task.Run(() => SelectedHdlPaths.FromPlainListAsync(
                    sourceRoot.Trim(), listPath.Trim(), operation.Token), operation.Token);
                if (operation.IsCancellationRequested) return;
                setLocations([]); setDiagnostics([]); setExcerpt(null);
                setFiles(string.Join(';', ordered));
                setMessage($"Imported {ordered.Count} literal paths in list order · review the selection · no tool has run.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); } }
        }

        async Task StartLiveAsync()
        {
            if (_operation is not null || _live is not null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; setBusy(true); setLocations([]); setDiagnostics([]);
            setMessage("Preparing an explicitly approved two-minute session…");
            try
            {
                (string[]? sourceFiles, string[]? includeDirs, Dictionary<string, string>? macroDefinitions) = ParseSelection();
                SlangLiveWorkspace opened = await Task.Run(() => SlangLiveWorkspace.OpenAsync(path.Trim(), version.Trim(), sha.Trim(),
                    sourceRoot.Trim(), sourceFiles, top.Trim(), includeDirs, macroDefinitions, true, operation.Token,
                    StudioLaunchArguments.ExternalTools?.Profile?.ExecutionLimits), operation.Token);
                if (operation.IsCancellationRequested) { await opened.DisposeAsync(); return; }
                _diagnosticOrder = new SlangDiagnosticOrder();
                _live = opened; setLiveOpen(true);
                setMessage("Session active · snapshot " + opened.SnapshotSha256 + " · queries revalidate all files · NotRun.");
                _ = MonitorLiveAsync(opened);
                _ = MonitorDiagnosticsAsync(opened);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or NotSupportedException or TimeoutException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); } }
        }

        async Task MonitorDiagnosticsAsync(SlangLiveWorkspace opened)
        {
            await foreach (SlangDiagnosticObservation observation in opened.ReadDiagnosticsAsync())
            {
                if (!ReferenceEquals(_live, opened) || opened.InvalidationReason is not null || opened.Completion.IsCompleted) return;
                if (!_diagnosticOrder.TryAccept(observation.Sequence)) continue;
                setDiagnostics(observation.Findings);
                setMessage($"Session · {observation.Findings.Count} observed diagnostics · UNQUALIFIED / NotRun.");
            }
        }

        async Task MonitorLiveAsync(SlangLiveWorkspace opened)
        {
            ToolExecutionReceipt receipt = await opened.Completion;
            if (!ReferenceEquals(_live, opened)) return;
            string? reason = opened.InvalidationReason;
            _live = null;
            await opened.DisposeAsync();
            setLiveOpen(false); setLocations([]); setDiagnostics([]); setExcerpt(null);
            setMessage(reason is null ? "Session ended · " + WorkbenchPreview.Text(receipt.Diagnostic, 512)
                : reason + " · session closed; new approval required.");
        }

        async Task StopLiveAsync(string? reason = null)
        {
            SlangLiveWorkspace? opened = _live;
            if (opened is null) return;
            _live = null; setLiveOpen(false); setLocations([]); setDiagnostics([]); setExcerpt(null);
            setMessage("Closing session · NotRun.");
            await opened.DisposeAsync();
            setMessage(reason ?? "Session closed · new approval required.");
        }

        async Task ShowExcerptAsync(HdlExternalLocation location)
        {
            SlangLiveWorkspace? opened = _live;
            if (opened is null || _operation is not null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; setBusy(true); setExcerpt(null);
            try
            {
                SlangSourceExcerpt result = await Task.Run(() => opened.ReadExcerptAsync(location, operation.Token), operation.Token);
                if (!operation.IsCancellationRequested && ReferenceEquals(_live, opened) && opened.InvalidationReason is null && !opened.Completion.IsCompleted)
                {
                    setExcerpt(result);
                    setMessage("Read-only source snapshot · UNQUALIFIED / NotRun.");
                }
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); } }
        }

        async Task SelectDiagnosticPositionAsync(HdlExternalLocation location)
        {
            SlangLiveWorkspace? opened = _live;
            if (opened is null || _operation is not null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; setBusy(true); setExcerpt(null);
            try
            {
                // Verify against the active snapshot before copying any server-supplied position.
                SlangSourceExcerpt result = await Task.Run(() => opened.ReadExcerptAsync(location, operation.Token), operation.Token);
                if (operation.IsCancellationRequested || !ReferenceEquals(_live, opened) ||
                    opened.InvalidationReason is not null || opened.Completion.IsCompleted) return;
                setOriginFile(result.FileId);
                setLine(result.FocusLine.ToString(System.Globalization.CultureInfo.InvariantCulture));
                setColumn(result.FocusColumn.ToString(System.Globalization.CultureInfo.InvariantCulture));
                setExcerpt(result);
                setMessage("Diagnostic position selected from current snapshot · next query rechecks source · UNQUALIFIED / NotRun.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); } }
        }

        async Task QueryLiveAsync(bool references, bool recheckOnly = false, bool refreshDiagnostics = false, bool refreshAll = false)
        {
            SlangLiveWorkspace? opened = _live;
            if (_operation is not null || opened is null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; setBusy(true); setLocations([]);
            try
            {
                if (recheckOnly)
                {
                    await Task.Run(() => opened.RequireCurrentAsync(operation.Token), operation.Token);
                    if (ReferenceEquals(_live, opened)) setMessage("Snapshot still matches selected files · NotRun.");
                    return;
                }
                SlangNavigationResult result;
                if (refreshAll)
                    result = await Task.Run(() => opened.RefreshAllDiagnosticsAsync(operation.Token), operation.Token);
                else
                {
                    if (!int.TryParse(line, out int row) || row < 1 || !int.TryParse(column, out int col) || col < 1)
                        throw new ArgumentException("Line and UTF-16 column must be positive integers.");
                    result = await Task.Run(() => opened.QueryAsync(originFile.Trim(), row, col, references, operation.Token, refreshDiagnostics), operation.Token);
                }
                if (operation.IsCancellationRequested || !ReferenceEquals(_live, opened) ||
                    opened.InvalidationReason is not null || opened.Completion.IsCompleted) return;
                setLocations(result.Locations);
                if (_diagnosticOrder.TryAccept(result.DiagnosticSequence))
                {
                    setDiagnostics(result.Diagnostics);
                }
                setMessage($"Session · {result.Locations.Count} locations · diagnostics are observations · UNQUALIFIED / NotRun.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or InvalidOperationException or TimeoutException)
            {
                if (!operation.IsCancellationRequested)
                {
                    string detail = "Blocked · " + WorkbenchPreview.Text(ex.Message, 512);
                    setMessage(detail);
                    if (recheckOnly) await StopLiveAsync(detail + " · session closed.");
                }
            }
            finally { if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); } }
        }

        async Task FindAsync(bool findReferences)
        {
            if (_operation is not null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation;
            CancellationToken token = operation.Token;
            setBusy(true);
            setLocations(Array.Empty<HdlExternalLocation>());
            setDiagnostics(Array.Empty<HdlExternalDiagnostic>());
            setMessage("Preparing selected files and checking the server…");
            try
            {
                SlangNavigationResult result = await Task.Run(async () =>
                {
                    if (!OperatingSystem.IsWindows())
                        throw new PlatformNotSupportedException("The slang-server broker requires Windows x64.");
                    string executable = path.Trim();
                    if (!string.Equals(Path.GetFileName(executable), "slang-server.exe",
                            StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("Select slang-server.exe.");
                    if (!int.TryParse(line, out int row) || row < 1 ||
                        !int.TryParse(column, out int col) || col < 1)
                        throw new ArgumentException("Line and UTF-16 column must be positive integers.");
                    (string[]? sourceFiles, string[]? includeDirs, Dictionary<string, string>? macroDefinitions) = ParseSelection();
                    using SlangSourceStage stage = await SlangSourceStage.CreateAsync(sourceRoot.Trim(), sourceFiles,
                        top.Trim(), includeDirs, macroDefinitions, token);
                    ApprovedToolAction versionAction = new ApprovedToolAction("version", "studio.tools.language",
                        new[] { "--version" }, TimeSpan.FromSeconds(5), maximumOutputBytesPerStream: 4096);
                    ApprovedToolAction definitionAction = new ApprovedToolAction(findReferences ? "references" : "definition", "studio.tools.language",
                        Array.Empty<string>(), TimeSpan.FromSeconds(20), maximumOutputBytesPerStream: 8 * 1024 * 1024, duplex: true,
                        maximumInputBytes: 112 * 1024 * 1024);
                    ApprovedToolProvider provider = new ApprovedToolProvider("slang-server", version.Trim(), sha.Trim(),
                        Path.GetDirectoryName(executable) ?? "", executable, stage.Root,
                        new[] { versionAction, definitionAction });
                    ApprovedToolBridge bridge = new ApprovedToolBridge(new ApprovedToolRegistry(new[] { provider }), new WindowsSlangVersionAppContainerRunner(),
                        duplexRunner: new WindowsSlangAppContainerRunner(),
                        executionLimits: StudioLaunchArguments.ExternalTools?.Profile?.ExecutionLimits);
                    StudioToolRequest versionRequest = new StudioToolRequest(provider.Id, versionAction.ExactArguments,
                        stage.Root, TimeSpan.FromSeconds(5));
                    bridge.ApprovalGate.ApproveOnce(versionRequest, versionAction.Id, versionAction.Permission);
                    ToolExecutionReceipt versionReceipt = await bridge.Executor.RunDetailedAsync(versionRequest, token);
                    if (versionReceipt.Status != ToolRunStatus.CompletedUnqualified)
                        return new SlangNavigationResult(versionReceipt, Array.Empty<HdlExternalLocation>(),
                            Array.Empty<HdlExternalDiagnostic>());
                    if (versionReceipt.CapturedStderr.Length != 0 ||
                        versionReceipt.CapturedStdout.Trim() != "slang-server version " + provider.VersionPin)
                        throw new InvalidDataException("Server --version output differs from the configured version.");
                    string rules = Convert.ToHexString(SHA256.HashData(
                        Encoding.UTF8.GetBytes(stage.Workspace.ServerConfigurationJson)));
                    HdlExternalLocation origin = new HdlExternalLocation(originFile.Trim(), row, col, null,
                        stage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 };
                    StudioToolRequest request = new StudioToolRequest(provider.Id, definitionAction.ExactArguments,
                        stage.Root, TimeSpan.FromSeconds(20));
                    bridge.ApprovalGate.ApproveOnce(request, definitionAction.Id, definitionAction.Permission);
                    return await new SlangDefinitionSession(bridge.Executor, stage,
                        provider.VersionPin, provider.ExecutableSha256, rules)
                        .NavigateAsync(request, origin, findReferences, token);
                }, token);
                if (token.IsCancellationRequested) return;
                setLocations(result.Locations);
                setDiagnostics(result.Diagnostics);
                setMessage(result.Receipt.Status == ToolRunStatus.CompletedUnqualified
                    ? $"{result.Locations.Count} locations · {result.Diagnostics.Count} diagnostics observed · UNQUALIFIED / verification NotRun"
                    : $"{result.Receipt.Status} · {WorkbenchPreview.Text(result.Receipt.Diagnostic, 512)}");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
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

        UseEffect(() => () =>
        {
            CancellationTokenSource? active = _operation;
            _operation = null;
            active?.Cancel();
            SlangLiveWorkspace? live = _live;
            _live = null;
            if (live is not null) _ = live.DisposeAsync();
        }, Array.Empty<object>());

        return ScrollView(VStack(8,
            TextBlock("SystemVerilog navigation · slang-server").Bold().FontSize(20),
            TextBlock("BLOCKED: slang-server source sessions are temporarily disabled. The AppContainer was observed reading a system file outside the selected snapshot through an HDL include."),
            TextBox(path, value => { setPath(value); Invalidate(); }, placeholderText: "Absolute path to slang-server.exe")
                .AutomationName("Slang server path").IsEnabled(!liveOpen && !busy),
            TextBox(version, value => { setVersion(value); Invalidate(); }, placeholderText: "Expected version, e.g. 0.3.1+2ad996f")
                .AutomationName("Slang server version").IsEnabled(!liveOpen && !busy),
            TextBox(sha, value => { setSha(value); Invalidate(); }, placeholderText: "Trusted executable SHA-256")
                .AutomationName("Slang server SHA-256").IsEnabled(!liveOpen && !busy),
            TextBox(sourceRoot, value => { setSourceRoot(value); Invalidate(); }, placeholderText: "Absolute source directory")
                .AutomationName("HDL source directory").IsEnabled(!liveOpen && !busy),
            Button("Choose HDL files under source directory", () => _ = PickSourcesAsync()).IsEnabled(!liveOpen && !busy && !string.IsNullOrWhiteSpace(sourceRoot)),
            TextBox(listPath, value => setListPath(value), placeholderText: "Absolute path to plain UTF-8 list (one relative HDL path per line)")
                .AutomationName("HDL path list").IsEnabled(!liveOpen && !busy),
            Button("Import plain ordered path list", () => _ = ImportSourcesAsync()).IsEnabled(!liveOpen && !busy &&
                !string.IsNullOrWhiteSpace(sourceRoot) && !string.IsNullOrWhiteSpace(listPath)),
            TextBlock("Plain paths only: flags, comments, nested lists and variable expansion are not supported."),
            TextBox(files, value => { setFiles(value); Invalidate(); }, placeholderText: "Selected files, separated by semicolons, e.g. rtl/leaf.sv;rtl/top.sv")
                .AutomationName("Selected HDL files").IsEnabled(!liveOpen && !busy),
            TextBlock("Select up to 128 files, 8 MiB total. Larger projects may still exceed the session time or output limits."),
            TextBlock("Select include files explicitly; include directories do not copy their contents."),
            TextBlock("Navigation and diagnostics are unqualified and may be incomplete."),
            TextBox(includes, value => { setIncludes(value); Invalidate(); }, placeholderText: "Include directories relative to source root, separated by semicolons")
                .AutomationName("HDL include directories").IsEnabled(!liveOpen && !busy),
            TextBox(defines, value => { setDefines(value); Invalidate(); }, placeholderText: "Defines as NAME=VALUE entries separated by semicolons")
                .AutomationName("HDL defines").IsEnabled(!liveOpen && !busy),
            TextBox(top, value => { setTop(value); Invalidate(); }, placeholderText: "Top module")
                .AutomationName("HDL top module").IsEnabled(!liveOpen && !busy),
            Button("Check selected snapshot without launching", () => _ = CheckSelectionAsync()).IsEnabled(!liveOpen && !busy &&
                !string.IsNullOrWhiteSpace(sourceRoot) && !string.IsNullOrWhiteSpace(top) && !string.IsNullOrWhiteSpace(files)),
            TextBox(originFile, value => { setOriginFile(value); InvalidateQuery(); }, placeholderText: "Selected source file for query, e.g. rtl/top.sv")
                .AutomationName("Definition source file"),
            HStack(6,
                TextBox(line, value => { setLine(value); InvalidateQuery(); }, placeholderText: "Line").Width(100)
                    .AutomationName("Definition source line"),
                TextBox(column, value => { setColumn(value); InvalidateQuery(); }, placeholderText: "UTF-16 column").Width(140)
                    .AutomationName("Definition source column"),
                Button("Cancel", () => { _operation?.Cancel(); setMessage("Cancelled · NotRun."); }).IsEnabled(busy)),
            HStack(6,
                Button("Allow once and find definition", () => _ = FindAsync(false)).IsEnabled(false),
                Button("Allow once and find references", () => _ = FindAsync(true)).IsEnabled(false)),
            HStack(6,
                Button("Allow and start session", () => _ = StartLiveAsync()).IsEnabled(false),
                Button("Session definition", () => _ = QueryLiveAsync(false)).IsEnabled(!busy && liveOpen),
                Button("Session references", () => _ = QueryLiveAsync(true)).IsEnabled(!busy && liveOpen)),
            HStack(6,
                Button("Refresh observed diagnostics", () => _ = QueryLiveAsync(false, refreshDiagnostics: true)).IsEnabled(!busy && liveOpen),
                Button("Refresh all selected files", () => _ = QueryLiveAsync(false, refreshAll: true)).IsEnabled(!busy && liveOpen)),
            HStack(6,
                Button("Recheck snapshot", () => _ = QueryLiveAsync(false, true)).IsEnabled(!busy && liveOpen),
                Button("Stop session", () => _ = StopLiveAsync()).IsEnabled(!busy && liveOpen)),
            TextBlock(message).AutomationName(SlangDefinitionPanelAutomationNames.Status(message)),
            TextBlock("Session lasts at most two minutes. Source change notifications close it; recheck before using displayed observations."),
            TextBlock("Push diagnostics update during the session and may be incomplete; an empty list does not establish correctness."),
            ForEach(locations.Select((location, index) => (location, index)), row =>
                HStack(6,
                    TextBlock($"{row.location.FileId}:{row.location.Line}:{row.location.Column} · " +
                        $"snapshot {row.location.SnapshotDigest}"),
                    Button("Show source", () => _ = ShowExcerptAsync(row.location)).IsEnabled(!busy && liveOpen),
                    Button("Use as query position", () =>
                    {
                        setOriginFile(row.location.FileId);
                        setLine(row.location.Line.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        setColumn(row.location.Column.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        InvalidateQuery();
                        setMessage("Query position selected · source will be rechecked before the next query · NotRun.");
                    }).IsEnabled(!busy))
                    .WithKey("location-" + row.index)),
            ForEach(diagnostics.Select((diagnostic, index) => (diagnostic, index)), row =>
                HStack(6,
                    TextBlock($"{row.diagnostic.Location?.FileId}:{row.diagnostic.Location?.Line}:" +
                        $"{row.diagnostic.Location?.Column} {row.diagnostic.Severity} · " +
                        $"{WorkbenchPreview.Text(row.diagnostic.Message, 512)} · " +
                        (row.diagnostic.DocumentVersionConfirmed ? "versioned" : "document version absent")),
                    row.diagnostic.Location is { } diagnosticLocation ?
                        HStack(6,
                            Button("Show source", () => _ = ShowExcerptAsync(diagnosticLocation)).IsEnabled(!busy && liveOpen),
                            Button("Use as query position", () => _ = SelectDiagnosticPositionAsync(diagnosticLocation)).IsEnabled(!busy && liveOpen)) : Empty())
                    .WithKey("diagnostic-" + row.index)),
            excerpt is null ? Empty() : VStack(4,
                TextBlock($"Source · {excerpt.FileId}:{excerpt.FocusLine}:{excerpt.FocusColumn} · snapshot {excerpt.SnapshotSha256} · read-only").Bold(),
                ForEach(excerpt.Lines, sourceLine =>
                    TextBlock((sourceLine.Number == excerpt.FocusLine ? "▶ " : "  ") + sourceLine.Number + "  " +
                        WorkbenchPreview.Text(sourceLine.Text, 520)).WithKey("source-line-" + sourceLine.Number)))
        ).Padding(12));
    }
}
