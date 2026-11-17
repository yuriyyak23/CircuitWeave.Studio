using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Schematic.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;
using CircuitWeave.Studio.RtlSource.External;
using Windows.ApplicationModel.DataTransfer;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class VeribleLintPanelAutomationNames
{
    internal const string SourcePath = "SystemVerilog source path";
    internal const string ChooseSource = "Choose SystemVerilog source file";
    internal const string CheckPin = "Check Verible profile pin without running lint";
    internal const string RunLint = "Allow once and run bounded Verible lint";
    internal const string RecheckLint = "Recheck source bytes against captured lint";
    internal const string Cancel = "Cancel Verible panel operation";
    internal const string Status = "Verible lint and formatting status";
    internal const string InspectFormatter = "Inspect pinned Verible formatter bytes without launching";
    internal const string RunFormat = "Allow once and preview Verible formatting without changing source";
    internal const string RecheckFormat = "Recheck source bytes against captured formatting preview";

    internal static IReadOnlyList<string> All =>
        [SourcePath, ChooseSource, CheckPin, RunLint, RecheckLint, Cancel, Status,
            InspectFormatter, RunFormat, RecheckFormat];
}

internal sealed record VeribleLintPanelProps(ToolCenterHostSession? HostSession, string SnapshotIdentity);

internal enum VeriblePanelOperation { SourcePicker, FormatPreview, FormatterInspection, PinCheck, Lint, Excerpt, LintRecheck, FormatRecheck }

internal static class VeriblePanelCancellationStatus
{
    internal const string Requested = "Cancellation requested · waiting for the current Verible operation to stop.";

    internal static string Cancelled(VeriblePanelOperation operation) => operation switch
    {
        VeriblePanelOperation.LintRecheck => "Cancelled · captured lint result remains on screen; current source was not reverified.",
        VeriblePanelOperation.FormatRecheck => "Cancelled · captured formatting preview remains on screen; current source was not reverified.",
        VeriblePanelOperation.Lint => "Cancelled · no new lint result was accepted.",
        VeriblePanelOperation.FormatPreview => "Cancelled · no new formatting preview was accepted; source was not changed.",
        VeriblePanelOperation.PinCheck => "Cancelled · pin check did not complete.",
        VeriblePanelOperation.FormatterInspection => "Cancelled · formatter inspection did not complete.",
        VeriblePanelOperation.Excerpt => "Cancelled · no new source excerpt was accepted.",
        _ => "Cancelled · source selection did not complete."
    };
}

internal sealed class VeriblePanelCancellationState
{
    private CancellationTokenSource? _operation;
    private VeriblePanelOperation _kind;

    internal void Request(CancellationTokenSource operation, VeriblePanelOperation kind)
    { _operation = operation; _kind = kind; }

    internal void Invalidate() => _operation = null;

    internal bool TryTakeCompletion(CancellationTokenSource operation, out string message)
    {
        if (!ReferenceEquals(_operation, operation)) { message = string.Empty; return false; }
        message = VeriblePanelCancellationStatus.Cancelled(_kind);
        _operation = null;
        return true;
    }
}

internal sealed class VeribleLintPanel : Component<VeribleLintPanelProps>
{
    private CancellationTokenSource? _operation;
    private VeriblePanelOperation _operationKind;
    private readonly VeriblePanelCancellationState _cancellation = new();
    private YosysObservationMonitor? _formatMonitor;
    private YosysObservationMonitor? _lintMonitor;

    private void CompleteOperation(CancellationTokenSource operation, Action<bool> setBusy, Action<string> setMessage)
    {
        if (_cancellation.TryTakeCompletion(operation, out string message)) setMessage(message);
        if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); }
    }

    public override Element Render()
    {
        (string? source, Action<string>? setSource) = UseState("");
        (VeribleFormatResult? formatResult, Action<VeribleFormatResult?>? setFormatResult) = UseState<VeribleFormatResult?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (bool pickingSource, Action<bool>? setPickingSource) = UseState(false);
        (VeribleLintResult? result, Action<VeribleLintResult?>? setResult) = UseState<VeribleLintResult?>(null);
        (SlangSourceExcerpt? excerpt, Action<SlangSourceExcerpt?>? setExcerpt) = UseState<SlangSourceExcerpt?>(null);
        (string findingSearch, Action<string>? setFindingSearch) = UseState("");
        (int findingPage, Action<int>? setFindingPage) = UseState(0);
        (string? message, Action<string>? setMessage) = UseState(
            "NotRun · inspect the profile-pinned Verible runtime in Tool Center first.");

        void Invalidate()
        {
            _cancellation.Invalidate();
            _operation?.Cancel();
            YosysObservationMonitor? previous = _formatMonitor; _formatMonitor = null; previous?.Dispose();
            YosysObservationMonitor? previousLint = _lintMonitor; _lintMonitor = null; previousLint?.Dispose();
            setFormatResult(null);
            setResult(null);
            setExcerpt(null);
            setFindingPage?.Invoke(0);
            setMessage("NotRun · selection changed.");
        }

        async Task PickSourceAsync()
        {
            if (_operation is not null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; _operationKind = VeriblePanelOperation.SourcePicker; setBusy(true); setPickingSource(true);
            try
            {
                string? selected = await StudioFilePicker.PickSystemVerilogSourceAsync();
                if (operation.IsCancellationRequested) return;
                if (selected is null)
                { setMessage("File selection cancelled · current source and observations unchanged."); return; }
                setSource(selected);
                Invalidate();
                setMessage("Source changed · NotRun. Choose an explicit lint or formatting action.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                       System.Security.SecurityException or ArgumentException or NotSupportedException or
                                       System.Runtime.InteropServices.COMException)
            { if (!operation.IsCancellationRequested) setMessage("Source picker blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally
            {
                setPickingSource(false);
                if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); }
            }
        }

        async Task FormatAsync()
        {
            if (_operation is not null) return;
            if (Props.HostSession is null || Props.HostSession.AcceptedIdentity != Props.SnapshotIdentity ||
                string.IsNullOrWhiteSpace(source))
            { setMessage("Blocked · a current inspected Tool Center host session and source are required."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; _operationKind = VeriblePanelOperation.FormatPreview; setBusy(true); setResult(null); setFormatResult(null); setExcerpt(null);
            YosysObservationMonitor? old = _formatMonitor; _formatMonitor = null; old?.Dispose();
            YosysObservationMonitor? oldLint = _lintMonitor; _lintMonitor = null; oldLint?.Dispose();
            try
            {
                string sourcePath = source.Trim();
                VeribleFormatResult formatted = await Props.HostSession.RunVeribleFormatAsync(
                    Props.SnapshotIdentity, sourcePath, operation.Token);
                if (operation.IsCancellationRequested) return;
                if (formatted.Status != ToolRunStatus.CompletedUnqualified || formatted.SourceSha256 is null)
                { setMessage($"{formatted.Status} · {WorkbenchPreview.Text(formatted.Message, 512)}"); return; }
                string sourceDirectory = Path.GetDirectoryName(sourcePath) ?? throw new InvalidDataException("Source directory is missing.");
                YosysObservationMonitor monitor = await YosysObservationMonitor.StartAsync(sourceDirectory, new[] { Path.GetFileName(sourcePath) },
                    ct => VeribleFormat.RequireCurrentAsync(sourcePath, formatted.SourceSha256, ct), operation.Token);
                if (operation.IsCancellationRequested) { monitor.Dispose(); return; }
                _formatMonitor = monitor;
                _ = WatchFormatAsync(monitor);
                if (monitor.Completion.IsCompleted) return;
                setFormatResult(formatted);
                setMessage("UNQUALIFIED · formatting preview of captured bytes; source file unchanged.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { CompleteOperation(operation, setBusy, setMessage); }
        }

        async Task InspectFormatterAsync()
        {
            if (_operation is not null) return;
            VeriblePin? pin = Props.HostSession?.GetVeriblePin(formatter: true);
            if (pin is null || Props.HostSession?.AcceptedIdentity != Props.SnapshotIdentity)
            { setMessage("Blocked · no current profile-pinned formatter in the shared host session."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; _operationKind = VeriblePanelOperation.FormatterInspection; setBusy(true); setResult(null); setFormatResult(null); setExcerpt(null);
            YosysObservationMonitor? old = _formatMonitor; _formatMonitor = null; old?.Dispose();
            YosysObservationMonitor? oldLint = _lintMonitor; _lintMonitor = null; oldLint?.Dispose();
            try
            {
                DeclaredExecutableObservation observation = await Task.Run(() => DeclaredExecutableInspector.InspectPinnedAsync(
                    pin.Path, pin.Sha256, operation.Token), operation.Token);
                if (operation.IsCancellationRequested) return;
                if (!observation.WindowsX64Pe)
                { setMessage("Blocked · sibling formatter is not a Windows x64 PE file."); return; }
                setMessage("Profile-pinned formatter bytes inspected · " + pin.Version + " · no process started.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { CompleteOperation(operation, setBusy, setMessage); }
        }

        async Task WatchFormatAsync(YosysObservationMonitor monitor)
        {
            YosysObservationCompletion completion = await monitor.Completion;
            string reason = completion.Reason;
            if (!ReferenceEquals(_formatMonitor, monitor)) return;
            _formatMonitor = null; monitor.Dispose(); _operation?.Cancel(); setFormatResult(null);
            setMessage(reason + " Run a new formatting preview.");
        }

        async Task WatchLintAsync(YosysObservationMonitor monitor)
        {
            YosysObservationCompletion completion = await monitor.Completion;
            string reason = completion.Reason;
            if (!ReferenceEquals(_lintMonitor, monitor)) return;
            _lintMonitor = null; monitor.Dispose(); _operation?.Cancel(); setResult(null); setExcerpt(null);
            setMessage(reason + " Run lint again.");
        }

        async Task InspectAsync(bool launch)
        {
            if (_operation is not null) return;
            VeriblePin? pin = Props.HostSession?.GetVeriblePin(formatter: false);
            if (pin is null || Props.HostSession?.AcceptedIdentity != Props.SnapshotIdentity ||
                (launch && string.IsNullOrWhiteSpace(source)))
            {
                setMessage(launch
                    ? "Inspect the profile-pinned Verible runtime in Tool Center and select source."
                    : "Blocked · no current profile-pinned Verible lint in the shared host session.");
                return;
            }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation;
            _operationKind = launch ? VeriblePanelOperation.Lint : VeriblePanelOperation.PinCheck;
            CancellationToken token = operation.Token;
            setResult(null);
            setExcerpt(null);
            YosysObservationMonitor? priorLint = _lintMonitor; _lintMonitor = null; priorLint?.Dispose();
            YosysObservationMonitor? priorFormat = _formatMonitor; _formatMonitor = null; priorFormat?.Dispose(); setFormatResult(null);
            setBusy(true);
            setMessage(launch ? "Checking pin, version and source…" : "Checking executable identity…");
            try
            {
                if (!launch)
                {
                    await Task.Run(() => VeribleLint.CheckPinAsync(pin, token), token);
                    if (!token.IsCancellationRequested)
                        setMessage("Pin matches · Windows x64 · version and lint NotRun.");
                    return;
                }

                VeribleLintResult next = await Props.HostSession!.RunVeribleLintAsync(
                    Props.SnapshotIdentity, source.Trim(), token);
                if (token.IsCancellationRequested) return;
                if (next.Status == ToolRunStatus.CompletedUnqualified && next.SourceSha256 is { } sourceHash)
                {
                    string sourcePath = source.Trim();
                    string directory = Path.GetDirectoryName(sourcePath) ?? throw new InvalidDataException("Source directory is missing.");
                    YosysObservationMonitor monitor = await YosysObservationMonitor.StartAsync(directory, new[] { Path.GetFileName(sourcePath) },
                        ct => VeribleLint.RequireCurrentAsync(sourcePath, sourceHash, ct), token);
                    if (token.IsCancellationRequested) { monitor.Dispose(); return; }
                    _lintMonitor = monitor;
                    _ = WatchLintAsync(monitor);
                    if (monitor.Completion.IsCompleted) return;
                }
                setResult(next);
                setMessage(next.Status == ToolRunStatus.CompletedUnqualified
                    ? $"{pin.Version} · {next.Message} · UNQUALIFIED / verification NotRun"
                    : $"{next.Status} · {WorkbenchPreview.Text(next.Message, 512)}");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException
                                       or ArgumentException or BadImageFormatException)
            {
                if (!token.IsCancellationRequested)
                    setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512));
            }
            finally
            {
                CompleteOperation(operation, setBusy, setMessage);
            }
        }

        async Task ShowDiagnosticSourceAsync(int line, int column)
        {
            VeribleLintResult? current = result;
            if (_operation is not null || current?.SourceSha256 is not { } digest) return;
            if (string.IsNullOrWhiteSpace(source))
            { setMessage("Blocked · selected source path is empty; run lint again."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource(); _operation = operation; _operationKind = VeriblePanelOperation.Excerpt; setBusy(true); setExcerpt(null);
            try
            {
                SlangSourceExcerpt read = await Task.Run(() => VeribleLint.ReadExcerptAsync(source.Trim(), digest, line, column, operation.Token), operation.Token);
                if (!operation.IsCancellationRequested && _lintMonitor is not null && !_lintMonitor.Completion.IsCompleted)
                    setExcerpt(read);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            { if (!operation.IsCancellationRequested) { setResult(null); setExcerpt(null); setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); } }
            finally { CompleteOperation(operation, setBusy, setMessage); }
        }

        async Task RecheckLintAsync()
        {
            if (_operation is not null || result?.SourceSha256 is not { } digest) return;
            if (string.IsNullOrWhiteSpace(source))
            { setResult(null); setExcerpt(null); setMessage("STALE · selected source path is empty; run lint again."); return; }
            YosysObservationMonitor? monitor = _lintMonitor;
            if (monitor is null || monitor.Completion.IsCompleted) return;
            using CancellationTokenSource operation = new CancellationTokenSource(); _operation = operation; _operationKind = VeriblePanelOperation.LintRecheck; setBusy(true);
            try
            {
                await Task.Run(() => VeribleLint.RequireCurrentAsync(source.Trim(), digest, operation.Token), operation.Token);
                if (!operation.IsCancellationRequested && ReferenceEquals(_lintMonitor, monitor) && !monitor.Completion.IsCompleted)
                    setMessage("Source bytes match lint capture · UNQUALIFIED / verification NotRun.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                if (!operation.IsCancellationRequested)
                {
                    _lintMonitor = null; monitor.Dispose(); setResult(null); setExcerpt(null);
                    setMessage("STALE or inaccessible · " + WorkbenchPreview.Text(ex.Message, 512));
                }
            }
            finally { CompleteOperation(operation, setBusy, setMessage); }
        }

        async Task RecheckFormatAsync()
        {
            if (_operation is not null || formatResult?.SourceSha256 is not { } digest) return;
            if (string.IsNullOrWhiteSpace(source))
            { setFormatResult(null); setMessage("STALE · selected source path is empty; run formatting preview again."); return; }
            YosysObservationMonitor? monitor = _formatMonitor;
            if (monitor is null || monitor.Completion.IsCompleted) return;
            using CancellationTokenSource operation = new CancellationTokenSource(); _operation = operation; _operationKind = VeriblePanelOperation.FormatRecheck; setBusy(true);
            try
            {
                await Task.Run(() => VeribleFormat.RequireCurrentAsync(source.Trim(), digest, operation.Token), operation.Token);
                if (!operation.IsCancellationRequested && ReferenceEquals(_formatMonitor, monitor) && !monitor.Completion.IsCompleted)
                    setMessage("Source bytes match formatting capture · UNQUALIFIED / verification NotRun.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                if (!operation.IsCancellationRequested)
                {
                    _formatMonitor = null; monitor.Dispose(); setFormatResult(null);
                    setMessage("STALE or inaccessible · " + WorkbenchPreview.Text(ex.Message, 512));
                }
            }
            finally { CompleteOperation(operation, setBusy, setMessage); }
        }

        // The external tool returns typed diagnostics. This page does not parse
        // native text or infer source links and cannot raise verification trust.
        const int findingPageSize = 64;
        const int findingPreviewBudget = 4096;
        (HdlExternalDiagnostic finding, int index)[] matchedFindings = (result?.Findings ?? []).Take(findingPreviewBudget)
            .Select((finding, index) => (finding, index))
            .Where(row => findingSearch.Length == 0 ||
                (row.finding.DiagnosticId + "\n" + row.finding.Severity + "\n" +
                 row.finding.Message + "\n" + row.finding.ToolVersion)
                .Contains(findingSearch, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        int lastFindingPage = Math.Max(0, (matchedFindings.Length - 1) / findingPageSize);
        int currentFindingPage = Math.Clamp(findingPage, 0, lastFindingPage);

        void CopyExactFinding(string exact)
        {
            try
            {
                DataPackage data = new Windows.ApplicationModel.DataTransfer.DataPackage();
                data.SetText(exact);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
                setMessage("Exact Verible diagnostic text copied · UNQUALIFIED / not proof.");
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
                                       UnauthorizedAccessException or InvalidOperationException or
                                       ArgumentException)
            { setMessage("Clipboard blocked · " + ex.GetType().Name); }
        }

        UseEffect(() =>
        {
            setResult(null);
            setFormatResult(null);
            setExcerpt(null);
            setMessage(Props.HostSession is not null &&
                Props.HostSession.AcceptedIdentity == Props.SnapshotIdentity
                    ? "NotRun · profile-pinned Verible session is current."
                    : "Blocked · inspect the current accepted workspace in Tool Center first.");
            return () =>
            {
                // A still-mounted diagnostics route must stop work bound to an old
                // accepted snapshot or host-session identity.
                _cancellation.Invalidate();
                _operation?.Cancel();
                _formatMonitor?.Dispose(); _formatMonitor = null;
                _lintMonitor?.Dispose(); _lintMonitor = null;
            };
        }, Props.HostSession, Props.SnapshotIdentity);

        return ScrollView(VStack(8,
            TextBlock("SystemVerilog diagnostics · Verible").Bold().FontSize(20),
            TextBlock("Runs only the local profile pin through the shared host bridge after this explicit action; diagnostics remain unqualified."),
            TextBlock(Props.HostSession?.GetVeriblePin(false) is { } lintPin &&
                Props.HostSession.AcceptedIdentity == Props.SnapshotIdentity
                    ? $"Trusted profile pin · {lintPin.Version} · {lintPin.Sha256}"
                    : "BLOCKED · inspect the current profile-pinned Verible runtime in Tool Center."),
            TextBox(source ?? "", value => { setSource(value); Invalidate(); },
                placeholderText: "Absolute path to a local UTF-8 .sv file").AutomationName(VeribleLintPanelAutomationNames.SourcePath),
            Button("Choose .sv source file", () => _ = PickSourceAsync())
                .IsEnabled(!busy).AutomationName(VeribleLintPanelAutomationNames.ChooseSource),
            HStack(6,
                Button("Check profile pin", () => _ = InspectAsync(false)).IsEnabled(!busy && Props.HostSession is not null)
                    .AutomationName(VeribleLintPanelAutomationNames.CheckPin),
                Button("Allow once and run lint", () => _ = InspectAsync(true)).IsEnabled(!busy && Props.HostSession is not null && !string.IsNullOrWhiteSpace(source))
                    .AutomationName(VeribleLintPanelAutomationNames.RunLint),
                Button("Recheck lint source", () => _ = RecheckLintAsync()).IsEnabled(!busy && result?.SourceSha256 is not null && !string.IsNullOrWhiteSpace(source))
                    .AutomationName(VeribleLintPanelAutomationNames.RecheckLint),
                Button("Cancel", () =>
                {
                    CancellationTokenSource? operation = _operation;
                    if (operation is null) return;
                    _cancellation.Request(operation, _operationKind);
                    operation.Cancel();
                    setMessage(VeriblePanelCancellationStatus.Requested);
                }).IsEnabled(busy && !pickingSource).AutomationName(VeribleLintPanelAutomationNames.Cancel)),
            TextBlock(message).AutomationName(VeribleLintPanelAutomationNames.Status),
            result?.SourceSha256 is { } hash ? TextBlock("Captured source SHA-256 " + hash) : Empty(),
            TextBlock("Observed lint diagnostics · " + matchedFindings.Length +
                " matching in first " + Math.Min(result?.Findings?.Count ?? 0, findingPreviewBudget) +
                " / " + (result?.Findings?.Count ?? 0) + " records · UNQUALIFIED").Bold(),
            (result?.Findings?.Count ?? 0) > findingPreviewBudget ?
                TextBlock("INCOMPLETE lint preview: search filters only the first 4096 findings. " +
                    "The original captured report has not been changed.") : Empty(),
            TextBox(findingSearch, value => { setFindingSearch?.Invoke(value); setFindingPage?.Invoke(0); },
                placeholderText: "Search Verible code, severity, tool version or message")
                .AutomationName("Search observed Verible diagnostics"),
            HStack(8,
                Button("Previous findings", () => setFindingPage?.Invoke(
                    Math.Max(0, currentFindingPage - 1)))
                    .IsEnabled(currentFindingPage > 0)
                    .AutomationName("Previous lint findings page"),
                Button("Next findings", () => setFindingPage?.Invoke(
                    Math.Min(lastFindingPage, currentFindingPage + 1)))
                    .IsEnabled(currentFindingPage < lastFindingPage)
                    .AutomationName("Next lint findings page"),
                TextBlock("Page " + (currentFindingPage + 1) + " / " + (lastFindingPage + 1) +
                    " · bounded 64 findings/page")),
            ForEach(matchedFindings.Skip(currentFindingPage * findingPageSize).Take(findingPageSize), row =>
                VStack(4,
                    TextBlock("Severity: " + row.finding.Severity +
                        " · Code: " + row.finding.DiagnosticId).Bold(),
                    TextBlock("Tool: Verible · " + row.finding.ToolVersion +
                        " · UNQUALIFIED / verification NotRun"),
                    TextBlock(WorkbenchPreview.Text(row.finding.Message, 1024)),
                    row.finding.Message.Length > 1024 ?
                        TextBlock("INCOMPLETE display · copy retains all original characters") : Empty(),
                    HStack(8,
                        Button("Copy exact code", () => CopyExactFinding(row.finding.DiagnosticId))
                            .IsEnabled(!string.IsNullOrEmpty(row.finding.DiagnosticId))
                            .AutomationName("Copy exact Verible diagnostic ID"),
                        Button("Copy exact message", () => CopyExactFinding(row.finding.Message))
                            .AutomationName("Copy exact Verible diagnostic message"),
                        row.finding.Location is { } location
                            ? Button("Show source", () => _ = ShowDiagnosticSourceAsync(
                                location.Line, location.Column))
                                .IsEnabled(!busy && result?.SourceSha256 is not null &&
                                    row.finding.DocumentVersionConfirmed && _lintMonitor is not null &&
                                    !_lintMonitor.Completion.IsCompleted)
                                .AutomationName("Recheck SHA and show captured source position")
                            : TextBlock("Source: Unmapped")))
                    .Padding(6).WithKey("verible:" + row.index)),
            excerpt is null ? Empty() : VStack(3,
                TextBlock($"Captured source · {excerpt.FileId}:{excerpt.FocusLine}:{excerpt.FocusColumn} · UNQUALIFIED").Bold(),
                ForEach(excerpt.Lines, line => TextBlock($"{line.Number}: {WorkbenchPreview.Text(line.Text, 520)}").WithKey(line.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)))),
            TextBlock("Formatter · read-only preview").Bold(),
            Button("Inspect profile-pinned formatter", () => _ = InspectFormatterAsync()).IsEnabled(!busy && Props.HostSession is not null)
                .AutomationName(VeribleLintPanelAutomationNames.InspectFormatter),
            TextBlock(Props.HostSession?.GetVeriblePin(true) is { } formatPin &&
                Props.HostSession.AcceptedIdentity == Props.SnapshotIdentity
                    ? $"Trusted formatter pin · {formatPin.Version} · {formatPin.Sha256}"
                    : "BLOCKED · formatter is not pinned in the current host session."),
            TextBlock("Uses the version and source above; runs in a bounded Windows AppContainer after approval. Preview is not verification."),
            Button("Allow once and preview formatting", () => _ = FormatAsync()).IsEnabled(!busy && Props.HostSession is not null && !string.IsNullOrWhiteSpace(source))
                .AutomationName(VeribleLintPanelAutomationNames.RunFormat),
            Button("Recheck formatting source", () => _ = RecheckFormatAsync()).IsEnabled(!busy && formatResult?.SourceSha256 is not null && !string.IsNullOrWhiteSpace(source))
                .AutomationName(VeribleLintPanelAutomationNames.RecheckFormat),
            formatResult?.SourceSha256 is { } formatHash ? TextBlock("Captured source SHA-256 " + formatHash) : Empty(),
            formatResult?.OutputMatchesSource is bool unchanged ? TextBlock(unchanged
                ? "Formatter output exactly matches captured source text."
                : "Formatter output differs from captured source text; source was not rewritten.") : Empty(),
            formatResult?.Preview is { } preview ? TextBlock(WorkbenchPreview.Text(preview, 16_384)) : Empty()
        ).Padding(12));
    }
}
