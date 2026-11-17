using CircuitWeave.Studio.WaveformViewers;
using CircuitWeave.Studio.WaveformViewers.External;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Schematic.External;
using CircuitWeave.Studio.Traces.VcdIndex;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Automation.Peers;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>Explicit preview and approved GTKWave handoff.</summary>
internal sealed record WaveformViewerPreviewPanelProps(DeclaredExecutableObservation? SuggestedExecutable,
    ExternalToolProfileEntry? GtkWavePin, GtkWaveRuntimeProfile? GtkWaveRuntime,
    StudioWorkspaceSession? Workspace = null, ToolCenterHostSession? SharedHostSession = null,
    string SnapshotIdentity = "NO PROJECT", StudioWaveformArtifactSelection? InitialWaveform = null,
    Func<CancellationToken, Task<ToolCenterHostSession?>>? PrepareSharedHostSession = null);

internal sealed class WaveformViewerPreviewPanel : Component<WaveformViewerPreviewPanelProps>
{
    private CancellationTokenSource? _operation;
    private GtkWavePanelOperation _operationKind;
    private readonly GtkWavePanelCancellationState _cancellation = new();
    private readonly GtkWavePackSelectionRevision _packSelectionRevision = new();
    private YosysObservationMonitor? _monitor;

    private void CompleteOperation(CancellationTokenSource operation, Action<bool> setBusy,
        Action<string> setMessage, Action<string> setRuntimeMessage)
    {
        if (_cancellation.TryTakeCompletion(operation, out GtkWavePanelCancellationMessage message))
        {
            if (!string.IsNullOrEmpty(message.Main)) setMessage(message.Main);
            if (!string.IsNullOrEmpty(message.Runtime)) setRuntimeMessage(message.Runtime);
        }
        if (ReferenceEquals(_operation, operation)) { _operation = null; setBusy(false); }
    }
    public override Element Render()
    {
        string demonstrationVcd = Path.Combine(AppContext.BaseDirectory, "samples", "HybridCPU", "scalar_addw.sample.vcd");
        ExternalToolProfileEntry? configuredGtkWave = Props.GtkWavePin;
        (string? exe, Action<string>? setExe) = UseState(Props.SuggestedExecutable?.Path ?? configuredGtkWave?.ExecutablePath ?? "");
        (string? sha, Action<string>? setSha) = UseState(Props.SuggestedExecutable?.Sha256 ?? configuredGtkWave?.ExecutableSha256 ?? "");
        (string? wave, Action<string>? setWave) = UseState(Props.InitialWaveform?.AbsolutePath ?? "");
        (string? packManifestPath, Action<string>? setPackManifestPath) = UseState("");
        (P00ArtifactPackVerification? packVerification, Action<P00ArtifactPackVerification?>? setPackVerification) =
            UseState<P00ArtifactPackVerification?>(null);
        (StudioWaveformArtifactSelection? projectWaveform, Action<StudioWaveformArtifactSelection?>? setProjectWaveform) =
            UseState(Props.InitialWaveform);
        (bool isDemonstrationSample, Action<bool>? setDemonstrationSample) = UseState(false);
        StudioArtifactInspection[] projectWaveforms = (Props.Workspace?.Artifacts ?? Array.Empty<StudioArtifactInspection>())
            .Where(a => a.Artifact.Kind is StudioArtifactKind.VcdWaveform or StudioArtifactKind.FstWaveform)
            .ToArray();
        string projectWaveformsKey = string.Join("\n", projectWaveforms.Select(a =>
            $"{a.Artifact.Id}\0{a.Artifact.Kind}\0{a.Artifact.RelativePath}\0{a.Artifact.Sha256}\0{a.AbsolutePath}\0{a.ActualSha256}\0{a.ActualSize}"));
        bool projectWaveformStale = projectWaveform is not null && !projectWaveform.IsCurrent(Props.Workspace);
        (ViewerKind kind, Action<ViewerKind>? setKind) = UseState(ViewerKind.GtkWave);
        (ViewerLaunchPreview? preview, Action<ViewerLaunchPreview?>? setPreview) = UseState<ViewerLaunchPreview?>(null);
        (string? vcdSummary, Action<string>? setVcdSummary) = UseState("");
        (IReadOnlyList<string>? vcdSignals, Action<IReadOnlyList<string>>? setVcdSignals) = UseState<IReadOnlyList<string>>(Array.Empty<string>());
        (PinnedVcdIndex? vcdIndex, Action<PinnedVcdIndex?>? setVcdIndex) = UseState<PinnedVcdIndex?>(null);
        (string? signalFilter, Action<string>? setSignalFilter) = UseState("");
        (string? signal, Action<string>? setSignal) = UseState("");
        (string? startTick, Action<string>? setStartTick) = UseState("0");
        (string? endTick, Action<string>? setEndTick) = UseState("0");
        (string? transitions, Action<string>? setTransitions) = UseState("");
        (VcdRangeCursor? nextCursor, Action<VcdRangeCursor?>? setNextCursor) = UseState<VcdRangeCursor?>(null);
        (int pageNumber, Action<int>? setPageNumber) = UseState(0);
        void ClearPage() { setTransitions(""); setNextCursor(null); setPageNumber(0); }
        (string? message, Action<string>? setMessage) = UseState(configuredGtkWave is null
            ? "GTKWave is not configured in the trusted profile. Local trace preview remains available; viewer handoff is blocked."
            : Props.InitialWaveform is null
                ? "Select a waveform for preview; the trusted profile pin is rechecked by the shared host when you explicitly open GTKWave."
                : "Timeline handoff selected a published waveform by artifact identity and SHA · candidate only · choose Check candidate; no runtime check or launch has run.");
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (GtkWaveRuntimeSnapshot? runtime, Action<GtkWaveRuntimeSnapshot?>? setRuntime) = UseState<GtkWaveRuntimeSnapshot?>(null);
        (string? runtimeMessage, Action<string>? setRuntimeMessage) = UseState("Pinned GTKWave runtime has not been rechecked in this panel.");
        bool sharedGtkWaveReady = configuredGtkWave is { Id: "gtkwave" } &&
            Props.GtkWaveRuntime is { FileSha256: not null } declaredRuntime &&
            declaredRuntime.FileSha256.TryGetValue("bin/gtkwave.exe", out string? declaredExecutableSha) &&
            string.Equals(declaredExecutableSha, configuredGtkWave.ExecutableSha256, StringComparison.OrdinalIgnoreCase) &&
            Props.SharedHostSession is not null &&
            Props.SharedHostSession.AcceptedIdentity == Props.SnapshotIdentity;
        WaveformPreviewOriginDisclosure previewOrigin = WaveformPreviewOriginProjection.Describe(
            projectWaveform, isDemonstrationSample);
        void SelectDemonstrationSample(string candidateWave)
        {
            setKind(ViewerKind.GtkWave);
            setWave(candidateWave);
            setProjectWaveform(null);
            setDemonstrationSample(true);
            Invalidate();
            setPackVerification(null);
            setMessage("Demonstration sample VCD selected · not a simulation result. This sample does not configure or authorize GTKWave.");
        }
        void Invalidate()
        {
            _cancellation.Invalidate();
            _operation?.Cancel();
            _monitor?.Dispose(); _monitor = null;
            setPreview(null);
            setRuntime(null);
            setRuntimeMessage("Pinned GTKWave runtime has not been rechecked in this panel.");
            setVcdSummary("");
            setVcdIndex(null);
            setVcdSignals(Array.Empty<string>());
            ClearPage();
            setMessage("Selection changed · NotRun.");
        }
        void InvalidateWaveform()
        {
            _cancellation.Invalidate();
            _operation?.Cancel();
            _monitor?.Dispose(); _monitor = null;
            setPreview(null);
            setVcdSummary("");
            setVcdIndex(null);
            setVcdSignals(Array.Empty<string>());
            setPackVerification(null);
            ClearPage();
            setMessage("Waveform changed · check candidate again · NotRun.");
        }
        async Task CheckRuntimeAsync()
        {
            if (_operation is not null) return;
            if (configuredGtkWave is null || Props.GtkWaveRuntime is not { } declared)
            { setRuntime(null); setRuntimeMessage("Blocked · no trusted GTKWave executable and runtime pin in the local profile."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; _operationKind = GtkWavePanelOperation.RuntimeCheck; setBusy(true); setRuntime(null);
            setRuntimeMessage("Rechecking profile-pinned GTKWave executable and runtime DLL bytes…");
            try
            {
                GtkWaveRuntimeSnapshot observed = await Task.Run(() => GtkWaveRuntimeSnapshot.CaptureAsync(
                    configuredGtkWave.ExecutablePath, declared.LibraryDirectory, operation.Token), operation.Token);
                if (operation.IsCancellationRequested) return;
                if (!MatchesDeclaredRuntime(observed, configuredGtkWave, declared))
                    throw new InvalidDataException("STALE: current GTKWave executable/runtime files differ from the trusted profile.");
                setRuntime(observed);
                setRuntimeMessage($"Current bytes match the profile declaration · {observed.FileSha256.Count} files · set SHA-256 {observed.IdentitySha256} · publisher and Windows system DLLs are not authenticated.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or BadImageFormatException or NotSupportedException)
            { if (!operation.IsCancellationRequested) { setRuntime(null); setRuntimeMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); } }
            finally { CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage); }
        }
        async Task PrepareGtkWaveSessionAsync()
        {
            if (_operation is not null || kind != ViewerKind.GtkWave ||
                configuredGtkWave is not { Id: "gtkwave" } || Props.GtkWaveRuntime is null ||
                Props.PrepareSharedHostSession is null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation;
            _operationKind = GtkWavePanelOperation.SessionPreparation;
            setBusy(true);
            setMessage("Preparing the shared GTKWave handoff session for this accepted workspace · no executable starts.");
            try
            {
                ToolCenterHostSession? prepared = await Props.PrepareSharedHostSession(operation.Token);
                if (!operation.IsCancellationRequested)
                    setMessage(prepared is not null
                        ? "Shared GTKWave handoff session ready · no executable or version action has run. Recheck runtime and use Allow once to open."
                        : "Blocked · workspace changed or session preparation was cancelled; no tool was started.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                System.Security.SecurityException or ArgumentException or InvalidOperationException or NotSupportedException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally
            {
                CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage);
            }
        }
        UseEffect(() =>
        {
            if (projectWaveformStale)
            {
                setPreview(null); setVcdSummary(""); setVcdIndex(null);
                setVcdSignals(Array.Empty<string>()); setPackVerification(null); ClearPage();
                setMessage("Project snapshot changed · published waveform selection is stale; choose its current artifact again.");
            }
            return () =>
            {
                _cancellation.Invalidate();
                _operation?.Cancel();
                _monitor?.Dispose(); _monitor = null;
            };
        }, Props.Workspace?.ProjectPath, Props.Workspace?.Project.ProjectId, projectWaveformsKey);
        UseEffect(() => () =>
        {
            _cancellation.Invalidate();
            _operation?.Cancel();
            _monitor?.Dispose(); _monitor = null;
        }, Props.SharedHostSession, Props.SnapshotIdentity);
        async Task PickWaveformAsync()
        {
            if (_operation is not null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; _operationKind = GtkWavePanelOperation.WaveformPicker; setBusy(true);
            try
            {
                string? selected = await StudioFilePicker.PickWaveformAsync();
                if (operation.IsCancellationRequested || selected is null) return;
                _monitor?.Dispose(); _monitor = null;
                setProjectWaveform(null);
                setDemonstrationSample(false);
                setPackVerification(null);
                setWave(selected); setPreview(null); setVcdSummary(""); setVcdIndex(null); setVcdSignals(Array.Empty<string>()); ClearPage();
                setMessage("Waveform selected · check candidate before approving launch · NotRun.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or
                                       InvalidOperationException or System.Runtime.InteropServices.COMException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage); }
        }
        async Task PickP00ManifestAsync()
        {
            if (_operation is not null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; _operationKind = GtkWavePanelOperation.ManifestPicker; setBusy(true);
            try
            {
                string? selected = await StudioFilePicker.PickP00ChecksumManifestAsync();
                if (operation.IsCancellationRequested || selected is null) return;
                setPackManifestPath(selected);
                setPackVerification(null);
                setMessage("P00 checksum manifest selected · verification NotRun · no contents executed.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or
                                       InvalidOperationException or System.Runtime.InteropServices.COMException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage); }
        }
        async Task VerifyP00PackAsync()
        {
            if (_operation is not null) return;
            if (string.IsNullOrWhiteSpace(packManifestPath)) { setMessage("Select the P00 SHA256SUMS.txt file first."); return; }
            long selectionRevision = _packSelectionRevision.Current;
            string manifestPath = packManifestPath.Trim();
            string waveformPath = wave.Trim();
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; _operationKind = GtkWavePanelOperation.PackVerification; setBusy(true); setPackVerification(null);
            setMessage("Checking bounded P00 pack file list and byte digests…");
            try
            {
                P00ArtifactPackVerification result = await Task.Run(() => P00ArtifactPackVerifier.VerifyAsync(
                    manifestPath, waveformPath, operation.Token), operation.Token);
                if (operation.IsCancellationRequested) return;
                if (!_packSelectionRevision.IsCurrent(selectionRevision))
                {
                    setPackVerification(null);
                    setMessage("P00 manifest selection changed during verification · result discarded · verify again.");
                    return;
                }
                setPackVerification(result);
                setMessage(result.SelectedWaveformMatched
                    ? $"P00 pack checksums match · {result.Files.Count} files · selected waveform is listed · candidate only / RTL verification NotRun."
                    : $"P00 pack checksums match · {result.Files.Count} files · selected waveform is not in this pack · candidate only / RTL verification NotRun.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                       ArgumentException or NotSupportedException or OverflowException)
            { if (!operation.IsCancellationRequested) setMessage("P00 pack check blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage); }
        }
        async Task CheckAsync()
        {
            if (_operation is not null) return;
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation;
            _operationKind = GtkWavePanelOperation.CandidateCheck;
            _monitor?.Dispose(); _monitor = null;
            setPreview(null);
            setVcdSummary("");
            setVcdIndex(null);
            setVcdSignals(Array.Empty<string>());
            ClearPage();
            setBusy(true);
            setMessage("Checking local paths, executable pin and waveform bytes…");
            try
            {
                if (projectWaveform is not null && !projectWaveform.IsCurrent(Props.Workspace))
                    throw new InvalidDataException("STALE: selected waveform no longer matches the currently loaded project snapshot. Select it again.");
                if (projectWaveform is not null && !PathsEqual(wave.Trim(), projectWaveform.AbsolutePath))
                    throw new InvalidDataException("Selected project waveform path changed. Select the published artifact again or choose a local file.");
                string previewExecutable = kind == ViewerKind.GtkWave && configuredGtkWave is not null
                    ? configuredGtkWave.ExecutablePath : exe.Trim();
                string previewExecutableSha = kind == ViewerKind.GtkWave && configuredGtkWave is not null
                    ? configuredGtkWave.ExecutableSha256 : sha.Trim();
                ApprovedViewerProfile profile = new ApprovedViewerProfile("preview-only", kind,
                    previewExecutable, previewExecutableSha, true);
                WaveformViewerAdapter adapter = new WaveformViewerAdapter(new PreviewProfile(profile), new NoConsent(), new NoRunner());
                ViewerOpenRequest request = new ViewerOpenRequest(kind, wave.Trim(),
                    ExpectedWaveformSha256: projectWaveform?.ActualSha256);
                ViewerOpenResult? result = null;
                if (!Path.IsPathFullyQualified(wave.Trim()))
                    throw new ArgumentException("Select an absolute local waveform path.");
                string wavePath = Path.GetFullPath(wave.Trim());
                YosysObservationMonitor monitor = await YosysObservationMonitor.StartAsync(Path.GetDirectoryName(wavePath)!, new[] { Path.GetFileName(wavePath) }, async token =>
                {
                    result = await Task.Run(() => adapter.PreviewAsync(request, token), token);
                    if (result.Preview is null) throw new InvalidDataException(result.Diagnostic);
                }, operation.Token);
                if (operation.IsCancellationRequested) { monitor.Dispose(); return; }
                _monitor = monitor;
                setPreview(result!.Preview);
                setMessage("Candidate preview ready · " + previewOrigin.Label +
                    " · viewer NotRun · RTL verification NotRun.");
                _ = ObserveChangesAsync(monitor);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage); }
        }
        async Task ObserveChangesAsync(YosysObservationMonitor monitor)
        {
            YosysObservationCompletion completion = await monitor.Completion;
            string reason = completion.Reason;
            if (!ReferenceEquals(_monitor, monitor)) return;
            _monitor = null; monitor.Dispose();
            _cancellation.Invalidate();
            _operation?.Cancel(); setPreview(null); setVcdSummary(""); setVcdIndex(null); setVcdSignals(Array.Empty<string>()); setPackVerification(null); ClearPage();
            setMessage(reason + " Check the waveform candidate again · NotRun.");
        }
        async Task OpenAsync()
        {
            if (_operation is not null || !sharedGtkWaveReady || runtime is null || preview is null) return;
            if (Props.SharedHostSession is null ||
                Props.SharedHostSession.AcceptedIdentity != Props.SnapshotIdentity)
            { setMessage("Blocked · inspect the pinned GTKWave runtime in Tool Center for the current accepted workspace first."); return; }
            if (!string.IsNullOrWhiteSpace(packManifestPath))
            {
                if (packVerification is null || !packVerification.SelectedWaveformMatched)
                { setMessage("Blocked · verify the selected waveform against the chosen P00 pack first, or clear the pack selection."); return; }
            }
            if (projectWaveform is not null &&
                (!projectWaveform.IsCurrent(Props.Workspace) ||
                 !PathsEqual(wave.Trim(), projectWaveform.AbsolutePath)))
            { setPreview(null); setMessage("Blocked · published waveform selection is stale; select the current artifact and preview it again."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation;
            _operationKind = GtkWavePanelOperation.ViewerHandoff;
            setBusy(true);
            setMessage("Rechecking pinned runtime bytes; the shared host then checks actual version and waveform bytes before handoff…");
            try
            {
                GtkWaveRuntimeSnapshot currentRuntime = await Task.Run(() => GtkWaveRuntimeSnapshot.CaptureAsync(
                    configuredGtkWave!.ExecutablePath, Props.GtkWaveRuntime!.LibraryDirectory, operation.Token), operation.Token);
                if (!MatchesDeclaredRuntime(currentRuntime, configuredGtkWave, Props.GtkWaveRuntime) ||
                    !string.Equals(currentRuntime.IdentitySha256, runtime.IdentitySha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("STALE: GTKWave profile-pinned runtime changed after inspection.");
                if (!string.IsNullOrWhiteSpace(packManifestPath))
                {
                    P00ArtifactPackVerification currentPack = await Task.Run(() => P00ArtifactPackVerifier.VerifyAsync(
                        packManifestPath.Trim(), wave.Trim(), operation.Token), operation.Token);
                    if (!currentPack.SelectedWaveformMatched ||
                        !string.Equals(currentPack.ManifestSha256, packVerification!.ManifestSha256, StringComparison.Ordinal) ||
                        !string.Equals(currentPack.SelectedWaveformSha256, preview.WaveformSha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("STALE: P00 pack or selected trace changed after the explicit pack check.");
                }
                ViewerOpenResult result = await Props.SharedHostSession.OpenGtkWaveAsync(
                    Props.SnapshotIdentity, preview, operation.Token);
                if (!operation.IsCancellationRequested) setMessage(result.Diagnostic);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or InvalidOperationException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage); }
        }
        async Task IndexVcdAsync()
        {
            ViewerLaunchPreview? candidate = preview;
            if (_operation is not null || candidate is null || candidate.Format != "VCD") return;
            if (projectWaveformStale) { setMessage("Blocked · published waveform selection is stale."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; _operationKind = GtkWavePanelOperation.VcdIndex; setBusy(true); setVcdSummary(""); setVcdIndex(null); setVcdSignals(Array.Empty<string>()); ClearPage();
            try
            {
                PinnedVcdIndex pinned = await Task.Run(() => PinnedVcdSummary.CaptureAsync(candidate.WaveformPath, candidate.WaveformSha256, operation.Token), operation.Token);
                VcdTimelineIndex index = pinned.Index;
                ApprovedViewerProfile profile = new ApprovedViewerProfile(candidate.ProfileId, candidate.Viewer, candidate.ExecutablePath, candidate.ExecutableSha256, true);
                WaveformViewerAdapter adapter = new WaveformViewerAdapter(new PreviewProfile(profile), new NoConsent(), new NoRunner());
                ViewerOpenResult checkedAgain = await Task.Run(() => adapter.PreviewAsync(new ViewerOpenRequest(candidate.Viewer,
                    candidate.WaveformPath, ExpectedWaveformSha256: candidate.WaveformSha256), operation.Token), operation.Token);
                if (checkedAgain.Preview != candidate) throw new InvalidDataException("STALE: waveform or viewer identity changed during indexing.");
                if (operation.IsCancellationRequested || _monitor is null || _monitor.Completion.IsCompleted) return;
                setVcdIndex(pinned);
                setVcdSummary($"VCD index · {index.Catalog.Signals.Count} signals · {index.EventCount} transitions · last tick {index.LastTimestamp} · timescale {index.Timescale?.Magnitude.ToString() ?? "unknown"} {index.Timescale?.Unit ?? ""} · UNQUALIFIED / NotRun.");
                setVcdSignals(Array.AsReadOnly(index.Catalog.Signals.Select(x => x.HierarchicalName).ToArray()));
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage); }
        }
        async Task IndexLocalVcdAsync()
        {
            if (_operation is not null) return;
            if (projectWaveformStale) { setMessage("Blocked · select the current project waveform or choose a local file again."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _operation = operation; _operationKind = GtkWavePanelOperation.LocalVcdIndex; setBusy(true); _monitor?.Dispose(); _monitor = null;
            setPreview(null); setVcdIndex(null); setVcdSummary(""); setVcdSignals(Array.Empty<string>()); ClearPage();
            try
            {
                string selected = wave.Trim();
                if (!Path.IsPathFullyQualified(selected) || !string.Equals(Path.GetExtension(selected), ".vcd", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Select an absolute local .vcd file.");
                // Validate and capture before installing the watcher; StartAsync rechecks
                // the exact digest after watching to close the observation gap.
                if (projectWaveform is not null && !PathsEqual(selected, projectWaveform.AbsolutePath))
                    throw new InvalidDataException("STALE: selected waveform path differs from the project artifact.");
                PinnedVcdIndex pinned = projectWaveform is not null
                    ? await Task.Run(() => projectWaveform.CaptureVcdIndexAsync(Props.Workspace, operation.Token), operation.Token)
                    : await Task.Run(() => PinnedVcdSummary.CaptureSelectedAsync(selected, operation.Token), operation.Token);
                YosysObservationMonitor watched = await YosysObservationMonitor.StartAsync(Path.GetDirectoryName(selected)!, new[] { Path.GetFileName(selected) },
                    ct => PinnedVcdSummary.RequireCurrentAsync(pinned, ct), operation.Token);
                if (operation.IsCancellationRequested) { watched.Dispose(); return; }
                _monitor = watched; _ = ObserveChangesAsync(watched);
                if (watched.Completion.IsCompleted) return;
                VcdTimelineIndex index = pinned.Index;
                setVcdIndex(pinned);
                setVcdSignals(Array.AsReadOnly(index.Catalog.Signals.Select(x => x.HierarchicalName).ToArray()));
                setVcdSummary($"VCD index · {index.Catalog.Signals.Count} signals · {index.EventCount} transitions · last tick {index.LastTimestamp} · timescale {index.Timescale?.Magnitude.ToString() ?? "unknown"} {index.Timescale?.Unit ?? ""} · SHA-256 {pinned.ObservedSha256} · UNQUALIFIED / NotRun.");
                setMessage("Local VCD indexed · observed bytes only · no viewer run or authorization.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
            { if (!operation.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage); }
        }
        async Task ReadSignalAsync(bool nextPage = false)
        {
            ViewerLaunchPreview? candidate = preview;
            if (_operation is not null || (vcdIndex is null && (candidate is null || candidate.Format != "VCD")) ||
                (nextPage && (vcdIndex is null || nextCursor is null))) return;
            if (projectWaveformStale) { setMessage("Blocked · published waveform selection is stale."); return; }
            using CancellationTokenSource operation = new CancellationTokenSource(); _operation = operation;
            _operationKind = nextPage ? GtkWavePanelOperation.NextPage : GtkWavePanelOperation.SignalRead; setBusy(true);
            if (!nextPage) ClearPage();
            try
            {
                if (!ulong.TryParse(startTick, out ulong start) || !ulong.TryParse(endTick, out ulong end) || start > end)
                    throw new ArgumentException("Enter a valid nonnegative tick interval.");
                PinnedVcdIndex pinned = vcdIndex ?? await Task.Run(() => PinnedVcdSummary.CaptureAsync(candidate!.WaveformPath,
                    candidate.WaveformSha256, operation.Token), operation.Token);
                VcdRangePage page = await Task.Run(() => PinnedVcdSummary.ReadSignalPageAsync(pinned, signal.Trim(),
                    start, end, nextPage ? nextCursor : null, operation.Token), operation.Token);
                if (operation.IsCancellationRequested || _monitor is null || _monitor.Completion.IsCompleted) return;
                setVcdIndex(pinned); setNextCursor(page.NextCursor); setPageNumber(nextPage ? pageNumber + 1 : 1);
                setTransitions(string.Join("\n", page.Transitions.Select(t => $"{t.Timestamp}: {WorkbenchPreview.Text(t.Value, 256)}")) +
                    (page.NextCursor is null ? "" : "\n… more transitions available"));
                setMessage($"{page.Transitions.Count} observed transitions · UNQUALIFIED / NotRun.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
            {
                if (!operation.IsCancellationRequested)
                {
                    setVcdIndex(null); setVcdSummary(""); setVcdSignals(Array.Empty<string>()); ClearPage();
                    setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512));
                }
            }
            finally { CompleteOperation(operation, setBusy, setMessage, setRuntimeMessage); }
        }
        UseEffect(() => () => { _cancellation.Invalidate(); _operation?.Cancel(); _operation = null; _monitor?.Dispose(); _monitor = null; }, Array.Empty<object>());
        return ScrollView(VStack(8,
            TextBlock("External waveform viewer").Bold().FontSize(20),
            HStack(8,
                Button("GTKWave", () => { setKind(ViewerKind.GtkWave); Invalidate(); })
                    .AutomationName("Select GTKWave preview and approved handoff workflow"),
                Button("Surfer", () => { setKind(ViewerKind.Surfer); Invalidate(); })
                    .AutomationName("Select Surfer preview workflow; launch unavailable")),
            TextBlock("Selected: " + kind),
            TextBlock(Props.Workspace is null
                ? "No validated project publication is loaded · local waveform selection remains available."
                : "Published VCD/FST artifacts · " + WorkbenchPreview.Text(Props.Workspace.Project.Title, 160) +
                  " · checksums identify bytes; they do not verify RTL."),
            projectWaveforms.Length == 0 ? Empty() : VStack(4,
                ForEach(projectWaveforms, artifact => Button(
                    WorkbenchPreview.Text(artifact.Artifact.Id, 96) + " · " + artifact.Artifact.Kind +
                    " · " + WorkbenchPreview.Text(artifact.Artifact.RelativePath, 180) +
                    " · SHA-256 " + artifact.ActualSha256[..12],
                    () =>
                    {
                        StudioWorkspaceSession? workspace = Props.Workspace;
                        if (workspace is null) return;
                        _monitor?.Dispose(); _monitor = null;
                        setPackVerification(null);
                        setProjectWaveform(StudioWaveformArtifactSelection.Capture(workspace, artifact));
                        setDemonstrationSample(false);
                        setWave(artifact.AbsolutePath);
                        setPreview(null); setVcdSummary(""); setVcdIndex(null);
                        setVcdSignals(Array.Empty<string>()); ClearPage();
                        setMessage("Published waveform selected · project " +
                            WorkbenchPreview.Text(workspace.Project.ProjectId, 96) + " · artifact " +
                            WorkbenchPreview.Text(artifact.Artifact.Id, 96) +
                            " · preview, viewer and RTL verification NotRun.");
                    }).AutomationName("Select published waveform artifact " + artifact.Artifact.Id +
                        ", " + artifact.Artifact.Kind + "; preview and viewer handoff remain explicit actions")
                    .IsEnabled(!busy).WithKey(artifact.Artifact.Id))),
            projectWaveformStale ? TextBlock("STALE · the loaded project changed after this waveform was selected; choose its current artifact or pick a local file again.") :
                projectWaveform is null ? Empty() : TextBlock("Project artifact SHA-256 pin: " + projectWaveform.ActualSha256 + " · candidate only · NotRun."),
            TextBlock("Optional P00 pack check verifies local byte consistency only; SHA256SUMS.txt is not signed and does not authenticate producer origin or prove RTL."),
            TextBox(packManifestPath, value =>
                {
                    if (!string.Equals(packManifestPath, value, StringComparison.Ordinal)) _packSelectionRevision.Advance();
                    setPackManifestPath(value); setPackVerification(null);
                }, placeholderText: "Explicit P00 SHA256SUMS.txt path")
                .AutomationName("P00 artifact pack checksum manifest path").IsEnabled(!busy),
            HStack(6,
                Button("Choose P00 checksum manifest", () => _ = PickP00ManifestAsync())
                    .AutomationName("Choose a local P00 SHA256SUMS checksum manifest; selection does not run tools")
                    .IsEnabled(!busy),
                Button("Verify selected P00 pack", () => _ = VerifyP00PackAsync())
                    .AutomationName("Verify selected P00 pack file hashes without claiming producer authenticity or RTL proof")
                    .IsEnabled(!busy && !string.IsNullOrWhiteSpace(packManifestPath))),
            packVerification is null ? Empty() : TextBlock($"P00 local checksum list matched {packVerification.Files.Count} files · manifest SHA-256 {packVerification.ManifestSha256} · selected waveform {(packVerification.SelectedWaveformMatched ? "listed/matched" : "not listed")} · NotRun."),
            kind == ViewerKind.GtkWave
                ? VStack(3,
                    configuredGtkWave is null
                        ? TextBlock("GTKWave · no trusted profile pin; preview only, handoff unavailable.")
                        : TextBlock("GTKWave profile declaration · " + WorkbenchPreview.Path(configuredGtkWave.ExecutablePath) +
                            " · version " + WorkbenchPreview.Text(configuredGtkWave.Version, 96) +
                            " · executable SHA-256 " + configuredGtkWave.ExecutableSha256),
                    Props.GtkWaveRuntime is null
                        ? TextBlock("Runtime DLL declaration unavailable; the shared host will block handoff.")
                        : TextBlock($"Profile-declared runtime · {Props.GtkWaveRuntime.FileSha256.Count} files · set SHA-256 {Props.GtkWaveRuntime.IdentitySha256} · this is not a fresh inspection."),
                    sharedGtkWaveReady
                        ? TextBlock("Shared handoff session is bound to the current accepted workspace revision.")
                        : VStack(4,
                            TextBlock("Handoff session NOT READY · prepare it explicitly for this accepted workspace; preparation does not start GTKWave."),
                            Button("Prepare GTKWave handoff session", () => _ = PrepareGtkWaveSessionAsync())
                                .IsEnabled(!busy && configuredGtkWave is { Id: "gtkwave" } &&
                                    Props.GtkWaveRuntime is not null && Props.Workspace is not null &&
                                    Props.SnapshotIdentity != "NO PROJECT" && Props.PrepareSharedHostSession is not null)
                                .AutomationName("Prepare the current workspace GTKWave handoff session without launching a tool")))
                : VStack(3,
                    TextBox(exe, value => { setExe(value); Invalidate(); }, placeholderText: "Absolute path to viewer executable").AutomationName("Waveform viewer executable path"),
                    TextBox(sha, value => { setSha(value); Invalidate(); }, placeholderText: "Expected executable SHA-256").AutomationName("Waveform viewer executable SHA-256")),
            TextBox(wave, value => { setProjectWaveform(null); setDemonstrationSample(false); setWave(value); InvalidateWaveform(); }, placeholderText: "Absolute path to local VCD/FST or GTKWave GHW").AutomationName("Waveform viewer waveform path"),
            Button("Choose waveform file", () => _ = PickWaveformAsync())
                .AutomationName("Choose a local waveform file for bounded preview; does not launch a viewer")
                .IsEnabled(!busy),
            Button("Select demonstration sample VCD", () => SelectDemonstrationSample(demonstrationVcd))
                .AutomationName("Select bundled demonstration VCD sample; not a simulation result and does not launch tools")
                .IsEnabled(!busy && File.Exists(demonstrationVcd)),
            VStack(6,
                HStack(6,
                    Button("Check candidate", () => _ = CheckAsync())
                        .AutomationName("Check selected waveform bytes and build a bounded preview; no viewer starts")
                        .IsEnabled(!busy && !projectWaveformStale),
                    Button("Recheck pinned GTKWave runtime", () => _ = CheckRuntimeAsync())
                        .AutomationName("Recheck pinned GTKWave executable and runtime bytes without launching it")
                        .IsEnabled(!busy && kind == ViewerKind.GtkWave && configuredGtkWave is not null && Props.GtkWaveRuntime is not null)),
                HStack(6,
                    Button("Index selected VCD", () => _ = IndexVcdAsync())
                        .AutomationName("Index the selected VCD for bounded read-only signal queries")
                        .IsEnabled(!busy && !projectWaveformStale && preview?.Format == "VCD"),
                    Button("Allow once and open GTKWave", () => _ = OpenAsync())
                        .IsEnabled(!busy && !projectWaveformStale && kind == ViewerKind.GtkWave && sharedGtkWaveReady &&
                            runtime is not null && preview is not null &&
                            (string.IsNullOrWhiteSpace(packManifestPath) || packVerification?.SelectedWaveformMatched == true))
                        .AutomationName("Allow once and open the pinned GTKWave runtime on the checked waveform candidate"),
                    Button("Cancel", () =>
                    {
                        CancellationTokenSource? operation = _operation;
                        if (operation is null) return;
                        GtkWavePanelOperation kind = _operationKind;
                        _cancellation.Request(operation, kind);
                        GtkWavePanelCancellationMessage requested = GtkWavePanelCancellationStatus.Requested(kind);
                        if (!string.IsNullOrEmpty(requested.Main)) setMessage(requested.Main);
                        if (!string.IsNullOrEmpty(requested.Runtime)) setRuntimeMessage(requested.Runtime);
                        operation.Cancel();
                    })
                        .AutomationName(GtkWavePanelCancellationStatus.CancelAutomationName)
                        .IsEnabled(busy))),
            TextBlock(message).AutomationName(
                ToolCenterStatusAccessibility.AutomationName("Waveform preview and handoff status", message))
                .LiveRegion(ToolCenterStatusAccessibility.AsyncStatusLiveSetting),
            Button("Index local VCD without viewer", () => _ = IndexLocalVcdAsync())
                .AutomationName("Index a local VCD for read-only queries without launching a viewer")
                .IsEnabled(!busy),
            string.IsNullOrEmpty(vcdSummary) ? Empty() : TextBlock(vcdSummary),
            vcdSignals.Count == 0 ? Empty() : VStack(4,
                TextBox(signalFilter, setSignalFilter, placeholderText: "Filter indexed signal names").AutomationName("VCD signal filter"),
                TextBlock($"Matching signals: {vcdSignals.Count(name => name.Contains(signalFilter.Trim(), StringComparison.OrdinalIgnoreCase))} · first 100 shown."),
                ForEach(vcdSignals.Where(name => name.Contains(signalFilter.Trim(), StringComparison.OrdinalIgnoreCase)).Take(100), name =>
                    Button(WorkbenchPreview.Text(name, 256), () => { setSignal(name); ClearPage(); })
                        .IsEnabled(!busy).WithKey(name))),
            TextBox(signal, value => { setSignal(value); ClearPage(); }, placeholderText: "Exact VCD signal name (e.g. top.clk)").AutomationName("VCD signal name").IsEnabled(!busy),
            HStack(6,
                TextBox(startTick, value => { setStartTick(value); ClearPage(); }, placeholderText: "Start tick").AutomationName("VCD start tick").Width(140).IsEnabled(!busy),
                TextBox(endTick, value => { setEndTick(value); ClearPage(); }, placeholderText: "End tick").AutomationName("VCD end tick").Width(140).IsEnabled(!busy),
                Button("Read VCD signal", () => _ = ReadSignalAsync()).IsEnabled(!busy && (vcdIndex is not null || preview?.Format == "VCD")),
                Button("Next 100 changes", () => _ = ReadSignalAsync(true)).IsEnabled(!busy && nextCursor is not null && vcdIndex is not null)),
            pageNumber == 0 ? Empty() : TextBlock($"Page {pageNumber} · timestamps in VCD ticks"),
            string.IsNullOrEmpty(transitions) ? Empty() : TextBlock(transitions),
            vcdIndex is null ? Empty() : Component<WaveCruxCsvPanel, WaveCruxCsvPanelProps>(new(vcdIndex)),
            kind == ViewerKind.GtkWave ? VStack(3,
                TextBlock(runtimeMessage).AutomationName(
                    ToolCenterStatusAccessibility.AutomationName("Pinned GTKWave runtime status", runtimeMessage))
                    .LiveRegion(ToolCenterStatusAccessibility.AsyncStatusLiveSetting),
                runtime is null ? Empty() : TextBlock("Observed local byte identity only; not publisher authentication and not a pin for Windows system DLLs."),
                TextBlock("On explicit open, Studio rechecks pinned runtime bytes; the shared host then verifies actual --version and waveform bytes. Files loaded from other paths and Windows system DLLs remain outside the configured map.")) : Empty(),
            TextBlock("A temporary copy of the waveform is created before launch; sufficient local temporary disk space is required."),
            TextBlock("File change monitoring is best effort; the approved launch rechecks waveform bytes."),
            preview is null ? Empty() : VStack(5,
                TextBlock("Source: " + previewOrigin.Label).Bold().AutomationName(
                    "Waveform preview source: " + previewOrigin.Label),
                TextBlock(previewOrigin.Detail),
                TextBlock("Viewer: " + preview.ExecutablePath),
                TextBlock("Executable SHA-256: " + preview.ExecutableSha256),
                TextBlock("Waveform: " + preview.WaveformPath),
                TextBlock($"{preview.Format} · {preview.WaveformBytes} bytes"),
                TextBlock("Waveform SHA-256: " + preview.WaveformSha256),
                TextBlock(preview.Notice))
        ).Padding(12));
    }

    private static bool PathsEqual(string left, string right)
    {
        try
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        { return false; }
    }

    private static bool MatchesDeclaredRuntime(GtkWaveRuntimeSnapshot observed,
        ExternalToolProfileEntry executable, GtkWaveRuntimeProfile declared) =>
        string.Equals(observed.ExecutablePath, executable.ExecutablePath,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
        string.Equals(observed.IdentitySha256, declared.IdentitySha256, StringComparison.OrdinalIgnoreCase) &&
        observed.FileSha256.Count == declared.FileSha256.Count &&
        observed.FileSha256.All(file => declared.FileSha256.TryGetValue(file.Key, out string? expected) &&
            string.Equals(file.Value, expected, StringComparison.OrdinalIgnoreCase));

    private sealed class PreviewProfile(ApprovedViewerProfile profile) : IApprovedViewerProfileSource
    {
        public ValueTask<ApprovedViewerProfile?> FindAsync(ViewerKind viewer, CancellationToken token) =>
            ValueTask.FromResult<ApprovedViewerProfile?>(viewer == profile.Viewer ? profile : null);
    }
    private sealed class NoConsent : IViewerUserConsent
    {
        public ValueTask<bool> ConfirmAsync(ViewerLaunchPreview preview, CancellationToken token) => ValueTask.FromResult(false);
    }
    private sealed class NoRunner : IViewerProcessRunner
    {
        public Task<ViewerProcessOutcome> RunAsync(ViewerProcessInvocation invocation, CancellationToken token) =>
            throw new InvalidOperationException("Viewer launch is not available from the preview.");
    }
}
