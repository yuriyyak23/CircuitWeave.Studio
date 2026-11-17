using CircuitWeave.Studio.EvidenceExplorer.External;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Schematic.External;
using Microsoft.UI.Reactor;
using CircuitWeave.Studio.WinUI.DesignSystem;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;
using Windows.ApplicationModel.DataTransfer;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>Explicit local candidate files, with absent scope represented as blocked.</summary>
internal sealed record FormalReportPanelProps(string InitialToolId,
    StudioFormalReportArtifactSelection? PublishedSelection = null,
    StudioWorkspaceSession? Workspace = null, long SnapshotRevision = 0, string? SnapshotWarning = null);

internal static class FormalReportPanelAutomationNames
{
    internal static readonly string[] Preview =
    [
        "Formal report operation status",
        "Captured formal report preview file",
        "Captured formal report preview character range",
        "Captured formal report text preview"
    ];
}

internal sealed class FormalReportPanel : Component<FormalReportPanelProps>
{
    private CancellationTokenSource? operation;
    private YosysObservationMonitor? monitor;
    private bool pickerOpen;
    private static string SuggestedFiles(string? tool) => tool switch
    {
        "sby" => "status;logfile.txt",
        "eqy" => "PASS",
        "mcy" => "mcy-status.txt;mcy-list.txt",
        _ => ""
    };
    private static bool PathsEqual(string left, string right)
    {
        try { return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        { return false; }
    }
    public override Element Render()
    {
        (string? root, Action<string>? setRoot) = UseState(Props.PublishedSelection is { } initialSelection
            ? Path.GetDirectoryName(initialSelection.AbsolutePath) ?? "" : "");
        string initialTool = Props.PublishedSelection?.ToolId is "sby" or "eqy" or "mcy"
            ? Props.PublishedSelection.ToolId
            : Props.InitialToolId is "eqy" or "mcy" ? Props.InitialToolId : "sby";
        (string? tool, Action<string>? setTool) = UseState(initialTool);
        (string? paths, Action<string>? setPaths) = UseState(Props.PublishedSelection is { } selected
            ? Path.GetFileName(selected.AbsolutePath) : SuggestedFiles(tool));
        (NativeFormalFileCapture? capture, Action<NativeFormalFileCapture?>? setCapture) = UseState<NativeFormalFileCapture?>(null);
        (FormalReportInspection? report, Action<FormalReportInspection?>? setReport) = UseState<FormalReportInspection?>(null);
        (string? rawText, Action<string>? setRawText) = UseState("");
        (string? rawPath, Action<string>? setRawPath) = UseState("");
        (int? nextOffset, Action<int?>? setNextOffset) = UseState<int?>(null);
        (int pageOffset, Action<int>? setPageOffset) = UseState(0);
        (IReadOnlyList<int>? previousOffsets, Action<IReadOnlyList<int>>? setPreviousOffsets) = UseState<IReadOnlyList<int>>(Array.Empty<int>());
        (int totalCharacters, Action<int>? setTotalCharacters) = UseState(0);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState("Select report files explicitly; no tools are run.");
        void StopMonitor()
        {
            YosysObservationMonitor? previous = monitor; monitor = null; previous?.Dispose();
        }
        void ClearObservation()
        {
            StopMonitor(); setCapture(null); setReport(null); setRawText(""); setRawPath("");
            setNextOffset(null); setPageOffset(0); setPreviousOffsets(Array.Empty<int>()); setTotalCharacters(0);
        }
        async Task WatchAsync(YosysObservationMonitor active)
        {
            YosysObservationCompletion completion = await active.Completion;
            string reason = completion.Reason;
            if (!ReferenceEquals(monitor, active)) return;
            monitor = null; active.Dispose(); operation?.Cancel(); setCapture(null); setReport(null); setRawText(""); setRawPath("");
            setNextOffset(null); setPageOffset(0); setPreviousOffsets(Array.Empty<int>()); setTotalCharacters(0);
            setMessage(reason + " Reload the report.");
        }
        void Invalidate()
        {
            operation?.Cancel(); ClearObservation();
            setMessage("Selection changed · NotRun.");
        }
        async Task PickRootAsync()
        {
            if (operation is not null || pickerOpen) return;
            using CancellationTokenSource run = new CancellationTokenSource();
            operation = run; pickerOpen = true; setBusy(true);
            try
            {
                string? selected = await StudioFilePicker.PickFormalReportRootAsync();
                if (run.IsCancellationRequested) return;
                if (selected is null)
                { setMessage("Folder selection cancelled · current report root and capture unchanged."); return; }
                setRoot(selected);
                setPaths(SuggestedFiles(tool));
                ClearObservation();
                setMessage("Report root changed · prior file selection cleared; choose files and explicitly read them · NotRun.");
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or
                                       System.Security.SecurityException or InvalidOperationException or
                                       NotSupportedException or System.Runtime.InteropServices.COMException)
            { if (!run.IsCancellationRequested) setMessage("Folder picker blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { pickerOpen = false; if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        async Task PickFilesAsync()
        {
            if (operation is not null || pickerOpen) return;
            using CancellationTokenSource run = new CancellationTokenSource();
            operation = run; pickerOpen = true; setBusy(true);
            try
            {
                string validatedRoot = NativeFormalFileCapture.ValidateRoot(root.Trim());
                IReadOnlyList<string> selected = await StudioFilePicker.PickFormalFilesAsync(validatedRoot);
                if (run.IsCancellationRequested) return;
                FormalReportFileSelection update = FormalReportFileSelection.ApplyPickerResult(
                    new FormalReportFileSelection(paths ?? string.Empty, capture, report,
                        message ?? string.Empty, Changed: false), validatedRoot, selected);
                if (!update.Changed)
                {
                    setMessage(update.Message);
                    return;
                }
                if (run.IsCancellationRequested) return;
                StopMonitor(); setCapture(update.Capture); setReport(update.Report); setRawText(""); setRawPath("");
                setNextOffset(null); setPageOffset(0); setPreviousOffsets(Array.Empty<int>()); setTotalCharacters(0);
                setPaths(update.Paths);
                setMessage(update.Message);
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or
                                       InvalidDataException or NotSupportedException or System.Runtime.InteropServices.COMException)
            { if (!run.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { pickerOpen = false; if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        async Task LoadAsync()
        {
            if (operation is not null) return;
            using CancellationTokenSource run = new CancellationTokenSource();
            operation = run; setBusy(true); StopMonitor(); setCapture(null); setReport(null); setRawText(""); setRawPath("");
            setNextOffset(null); setPageOffset(0); setPreviousOffsets(Array.Empty<int>()); setTotalCharacters(0);
            try
            {
                string[] files = paths.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                StudioFormalReportArtifactSelection? bound = Props.PublishedSelection;
                if (bound is not null && (!bound.IsCurrent(Props.Workspace,
                        Props.SnapshotRevision, Props.SnapshotWarning) || files.Length != 1 ||
                    !PathsEqual(root.Trim(), Path.GetDirectoryName(bound.AbsolutePath)!) ||
                    !string.Equals(files[0], Path.GetFileName(bound.AbsolutePath), StringComparison.Ordinal)))
                    throw new InvalidDataException("STALE: manifest-bound report selection no longer matches the current project revision.");
                NativeFormalFileCapture selected = await Task.Run(() => NativeFormalFileCapture.LoadAsync(root.Trim(), files, run.Token), run.Token);
                if (bound is not null && (!bound.IsCurrent(Props.Workspace,
                        Props.SnapshotRevision, Props.SnapshotWarning) ||
                    !selected.FileSha256.TryGetValue(files[0], out string? capturedSha) ||
                    !string.Equals(capturedSha, bound.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    selected.Snapshot.ByteLength(files[0]) != bound.ByteLength))
                    throw new InvalidDataException("STALE: report bytes no longer match the manifest-bound formal candidate.");
                FormalReportInspection result = await Task.Run(() => selected.InspectWithoutScope(tool, run.Token), run.Token);
                YosysObservationMonitor selectedMonitor = await YosysObservationMonitor.StartAsync(root.Trim(),
                    selected.FileSha256.Keys.Select(p => p.Replace('/', Path.DirectorySeparatorChar)).ToArray(),
                    ct => selected.RequireCurrentAsync(ct), run.Token);
                if (run.IsCancellationRequested) { selectedMonitor.Dispose(); return; }
                monitor = selectedMonitor;
                _ = WatchAsync(selectedMonitor);
                if (selectedMonitor.Completion.IsCompleted) return;
                setCapture(selected); setReport(result);
                setMessage("BLOCKED · independent producer scope and proof authority unavailable.");
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            { if (!run.IsCancellationRequested) { StopMonitor(); setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); } }
            finally { if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        async Task RecheckAsync()
        {
            if (operation is not null || capture is null) return;
            if (Props.PublishedSelection is { } bound && !bound.IsCurrent(Props.Workspace,
                    Props.SnapshotRevision, Props.SnapshotWarning))
            { setMessage("STALE · manifest-bound report is no longer in the active workspace revision."); return; }
            using CancellationTokenSource run = new CancellationTokenSource();
            operation = run; setBusy(true);
            try
            {
                await Task.Run(() => capture.RequireCurrentAsync(run.Token), run.Token);
                if (!run.IsCancellationRequested) setMessage("Captured files match · BLOCKED · independent scope unavailable.");
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or InvalidDataException)
            {
                if (!run.IsCancellationRequested)
                {
                    StopMonitor(); setCapture(null); setReport(null); setRawText(""); setRawPath("");
                    setNextOffset(null); setPageOffset(0); setPreviousOffsets(Array.Empty<int>()); setTotalCharacters(0);
                    setMessage("STALE or inaccessible · " + WorkbenchPreview.Text(ex.Message, 512));
                }
            }
            finally { if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        async Task PreviewAsync(string selectedPath, int offset = 0, bool nextPage = false, bool previousPage = false)
        {
            NativeFormalFileCapture? current = capture;
            if (operation is not null || current is null) return;
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true);
            try
            {
                FormalTextPage page = await Task.Run(() => current.PreviewCurrentTextPageAsync(selectedPath, offset, run.Token), run.Token);
                if (run.IsCancellationRequested || monitor is null || monitor.Completion.IsCompleted ||
                    !ReferenceEquals(capture, current)) return;
                setRawText(page.Text); setRawPath(selectedPath); setNextOffset(page.NextOffset);
                setPageOffset(page.Offset); setTotalCharacters(page.TotalCharacters);
                if (nextPage)
                    setPreviousOffsets(previousOffsets.Append(pageOffset).ToArray());
                else if (previousPage)
                    setPreviousOffsets(previousOffsets.Take(Math.Max(0, previousOffsets.Count - 1)).ToArray());
                else
                    setPreviousOffsets(Array.Empty<int>());
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or InvalidDataException)
            {
                if (!run.IsCancellationRequested)
                {
                    StopMonitor(); setCapture(null); setReport(null); setRawText(""); setRawPath("");
                    setNextOffset(null); setPageOffset(0); setPreviousOffsets(Array.Empty<int>()); setTotalCharacters(0);
                    setMessage("Blocked or stale · " + WorkbenchPreview.Text(ex.Message, 512));
                }
            }
            finally { if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        void CopyReason(string exact)
        {
            try
            {
                DataPackage data = new Windows.ApplicationModel.DataTransfer.DataPackage();
                data.SetText(exact);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
                setMessage("Exact report reason copied · UNQUALIFIED / not evidence.");
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
                                       UnauthorizedAccessException or InvalidOperationException or
                                       ArgumentException)
            { setMessage("Clipboard blocked: " + ex.GetType().Name); }
        }
        string Scope(string? value) => string.IsNullOrWhiteSpace(value) ?
            "Unknown / not independently scoped" : WorkbenchPreview.Text(value, 256);
        UseEffect(() => () => { operation?.Cancel(); operation = null; StopMonitor(); }, Array.Empty<object>());
        bool boundCurrent = Props.PublishedSelection?.IsCurrent(Props.Workspace,
            Props.SnapshotRevision, Props.SnapshotWarning) ?? true;
        return ScrollView(VStack(8,
            StudioVisuals.ViewHeader("Formal report · candidate observation",
                FormalReportPanelDisclosure.HeaderSubtitle(Props.PublishedSelection is not null, boundCurrent),
                report is not null || message?.Contains("Blocked", StringComparison.OrdinalIgnoreCase) == true ?
                    StudioDisplayStatus.Blocked : StudioDisplayStatus.NotRun),
            StudioVisuals.Status(report is null ? StudioDisplayStatus.NotRun :
                StudioDisplayStatus.Unqualified),
            Props.PublishedSelection is { } published ? VStack(3,
                TextBlock("Manifest-bound report · project " + WorkbenchPreview.Text(published.ProjectId, 128) +
                    " · revision " + published.SnapshotRevision),
                TextBlock("Artifact " + WorkbenchPreview.Text(published.ArtifactId, 160) +
                    " · SHA-256 " + published.Sha256 + " · " + published.ByteLength + " bytes"),
                TextBlock("EXT06 may block this JSON report format; bounded raw preview stays data-only and Formal remains NotRun.")) : Empty(),
            TextBlock(FormalReportPanelDisclosure.ScopeMessage(Props.PublishedSelection is not null, boundCurrent))
                .AutomationName("Formal report candidate scope and trust disclosure"),
            TextBlock("Changes to selected report files clear the observation; recheck before relying on captured bytes."),
            Props.PublishedSelection is null ? HStack(6, Button("SBY", () => { setTool("sby"); setPaths(SuggestedFiles("sby")); Invalidate(); })
                    .AutomationName("Select SBY report reader").IsEnabled(!busy),
                Button("EQY", () => { setTool("eqy"); setPaths(SuggestedFiles("eqy")); Invalidate(); })
                    .AutomationName("Select EQY report reader").IsEnabled(!busy),
                Button("MCY", () => { setTool("mcy"); setPaths(SuggestedFiles("mcy")); Invalidate(); })
                    .AutomationName("Select MCY report reader").IsEnabled(!busy)) : Empty(),
            TextBlock("Selected tool: " + tool),
            Props.PublishedSelection is null
                ? TextBlock("Suggested paths only · review or edit this list; strategy outputs and other files require explicit selection.")
                : TextBlock("Path is fixed to the selected manifest artifact; choose another report from Verification to change it."),
            TextBlock(string.IsNullOrWhiteSpace(root) ? "Report root · not selected" :
                "Report root · " + WorkbenchPreview.Path(root)),
            Props.PublishedSelection is null ? Button("Choose report root folder", () => _ = PickRootAsync())
                .AutomationName("Choose the local root folder containing existing formal report files")
                .IsEnabled(!busy) : Empty(),
            Props.PublishedSelection is null ? Button("Choose report files under root", () => _ = PickFilesAsync())
                .AutomationName("Select existing formal report files under the chosen root folder")
                .IsEnabled(!busy) : Empty(),
            Props.PublishedSelection is null
                ? TextBox(paths ?? "", value => { setPaths(value); Invalidate(); }, placeholderText: "Relative report paths separated by semicolons").AutomationName("Formal report files")
                : TextBlock(paths ?? ""),
            HStack(6, Button(Props.PublishedSelection is null ? "Read candidate files" : "Read linked report",
                        () => _ = LoadAsync())
                    .AutomationName(Props.PublishedSelection is null
                        ? "Read only the explicitly selected formal report files"
                        : "Read the exact manifest-bound formal report candidate")
                    .IsEnabled(!busy && boundCurrent),
                Button("Recheck files", () => _ = RecheckAsync())
                    .AutomationName("Recheck that the captured formal report files have not changed")
                    .IsEnabled(!busy && capture is not null && boundCurrent),
                Button("Cancel", () => { operation?.Cancel(); setMessage("Cancelled · NotRun."); })
                    .AutomationName("Cancel the active formal report picker or read operation")
                    .IsEnabled(busy && !pickerOpen)),
            TextBlock(message).AutomationName(FormalReportPanelAutomationNames.Preview[0]),
            report is null ? Empty() : VStack(6,
                TextBlock("Raw native verdict: " + report.RawVerdict + " · state " + report.State),
                TextBlock("Captured artifact SHA-256: " + report.ArtifactDigest),
                 TextBlock("Untrusted tool label: " + report.ToolId + " · native observation, NOT qualified proof"),
                 TextBlock("Subject RTL SHA-256: " + Scope(report.Scope.RtlDigest)),
                 TextBlock("Target: " + Scope(report.Scope.TargetDigest) +
                     " · source: " + Scope(report.Scope.SourceDigest)),
                 TextBlock("Property/goal digest: " + Scope(report.Scope.PropertySetDigest) +
                     " · IDs: " + (report.Scope.PropertyIds.Count == 0 ? "Unknown" :
                         string.Join(", ", report.Scope.PropertyIds.Take(20)))),
                 TextBlock("Assumptions: " + (report.Scope.AssumptionIds is { Count: > 0 } ?
                     string.Join(", ", report.Scope.AssumptionIds.Take(20)) : "Unknown")),
                 TextBlock("Coverage: " + (report.Scope.CoverageIds is { Count: > 0 } ?
                     string.Join(", ", report.Scope.CoverageIds.Take(20)) : "Unknown")),
                 TextBlock("Tool binary SHA-256: " + Scope(report.Scope.ToolBinaryDigest) +
                     " · version: " + Scope(report.Scope.ToolVersion)),
                 TextBlock("Proof bounds and timestamp: Unknown / not published in this scope contract."),
                TextBlock("No witness is authorized for navigation without matching independent scope."),
                TextBlock($"Untrusted native observations: {report.Items.Count} · showing at most 100"),
                ForEach(report.Items.Take(100).Select((item, index) => (item, index)), row =>
                    TextBlock($"{row.item.Kind} · {WorkbenchPreview.Text(row.item.Id, 256)} · " +
                        $"{WorkbenchPreview.Text(row.item.RawStatus, 80)} · unqualified")
                        .WithKey("observation-" + row.index)),
                report.Items.Count > 100 ? TextBlock("INCOMPLETE: showing first 100 untrusted native observations.") : Empty(),
                 ForEach(report.Diagnostics.Select((code, index) => (code, index)), row =>
                     HStack(6,
                         TextBlock("Reason · " + WorkbenchPreview.Text(row.code, 160)),
                         Button("Copy exact reason", () => CopyReason(row.code))
                             .AutomationName("Copy exact raw formal diagnostic reason"))
                         .WithKey("reason-" + row.index)),
                ForEach(capture?.FileSha256.ToArray() ?? [], file =>
                    HStack(6, TextBlock(WorkbenchPreview.Text(file.Key, 160) + " · SHA-256 " + file.Value),
                        Button("Preview captured text", () => _ = PreviewAsync(file.Key))
                            .AutomationName("Preview captured report text: " + WorkbenchPreview.Text(file.Key, 160))
                            .IsEnabled(!busy)).WithKey(file.Key)),
                string.IsNullOrEmpty(rawPath) ? Empty() : VStack(4,
                    TextBlock("Captured untrusted text · " + WorkbenchPreview.Text(rawPath, 160)).Bold()
                        .AutomationName(FormalReportPanelAutomationNames.Preview[1]),
                    TextBlock($"UTF-16 characters {pageOffset}–{pageOffset + rawText.Length} of {totalCharacters}")
                        .AutomationName(FormalReportPanelAutomationNames.Preview[2]),
                    HStack(6,
                        Button("Previous report text", () => _ = PreviewAsync(rawPath,
                            previousOffsets[^1], previousPage: true)).AutomationName("Previous formal report text page")
                            .IsEnabled(!busy && previousOffsets.Count > 0),
                        Button("Next report text", () => _ = PreviewAsync(rawPath,
                            nextOffset!.Value, nextPage: true)).AutomationName("Next formal report text page")
                            .IsEnabled(!busy && nextOffset is not null)),
                    TextBlock(rawText).AutomationName(FormalReportPanelAutomationNames.Preview[3])))
        ).Padding(12));
    }
}
