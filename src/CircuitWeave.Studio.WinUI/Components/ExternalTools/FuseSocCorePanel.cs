using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Schematic.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class FuseSocCorePanelAutomationNames
{
    internal const string Path = "FuseSoC local CAPI=2 core file path";
    internal const string Choose = "Choose local FuseSoC core file without resolving dependencies";
    internal const string Read = "Read selected FuseSoC core as bounded unparsed text";
    internal const string Recheck = "Recheck captured FuseSoC core bytes without evaluating hooks";
    internal const string Cancel = "Cancel FuseSoC core read or picker operation";
    internal const string Status = "FuseSoC core selection and read status";
    internal const string Digest = "Captured FuseSoC core SHA-256";
    internal const string Header = "Captured FuseSoC core header as unverified text";
    internal const string Preview = "Bounded captured FuseSoC core text preview";
    internal const string Truncated = "FuseSoC core preview truncation notice";

    internal static IReadOnlyList<string> All =>
    [ Path, Choose, Read, Recheck, Cancel, Status, Digest, Header, Preview, Truncated ];
}

internal sealed class FuseSocCorePanel : Component
{
    private CancellationTokenSource? operation;
    private YosysObservationMonitor? monitor;
    private bool pickerOpen;
    public override Element Render()
    {
        (string? path, Action<string>? setPath) = UseState("");
        (FuseSocCoreObservation? result, Action<FuseSocCoreObservation?>? setResult) = UseState<FuseSocCoreObservation?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState("Select a local CAPI=2 .core file; no tool is launched.");
        void StopMonitor() { YosysObservationMonitor? old = monitor; monitor = null; old?.Dispose(); }
        async Task WatchAsync(YosysObservationMonitor active)
        {
            YosysObservationCompletion completion = await active.Completion;
            string reason = completion.Reason;
            if (!ReferenceEquals(monitor, active)) return;
            monitor = null; active.Dispose(); operation?.Cancel(); setResult(null);
            setMessage(reason + " Reload the core file.");
        }
        async Task ReadAsync(bool recheck)
        {
            if (operation is not null) return;
            bool shouldLoad = !recheck || result is null;
            string? selectedPath = shouldLoad ? path?.Trim() : null;
            if (shouldLoad && string.IsNullOrWhiteSpace(selectedPath))
            { setMessage(LocalReaderPanelUi.SelectionPrompt("a local .core file")); return; }
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true);
            try
            {
                FuseSocCoreInspection reader = new FuseSocCoreInspection();
                if (recheck && result is not null)
                {
                    await reader.RequireCurrentAsync(result, run.Token);
                    if (!run.IsCancellationRequested) setMessage("Captured bytes match · CANDIDATE / UNQUALIFIED.");
                    return;
                }
                StopMonitor(); setResult(null);
                FuseSocCoreObservation loaded = await Task.Run(() => reader.LoadAsync(selectedPath!, run.Token), run.Token);
                YosysObservationMonitor active = await YosysObservationMonitor.StartAsync(Path.GetDirectoryName(loaded.Path)!,
                    new[] { Path.GetFileName(loaded.Path) }, ct => reader.RequireCurrentAsync(loaded, ct), run.Token);
                if (run.IsCancellationRequested) { active.Dispose(); return; }
                monitor = active; _ = WatchAsync(active);
                if (active.Completion.IsCompleted) return;
                setResult(loaded); setMessage("CANDIDATE / UNQUALIFIED · text only; dependencies and hooks not evaluated.");
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
            { if (!run.IsCancellationRequested) { StopMonitor(); setResult(null); setMessage(LocalReaderPanelUi.Failure(ex)); } }
            finally { if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        async Task PickAsync()
        {
            if (operation is not null || pickerOpen) return;
            pickerOpen = true; setBusy(true);
            try
            {
                string? selected = await StudioFilePicker.PickBindingsDeclarationAsync(StudioFilePicker.BindingsDeclarationKind.FuseSocCore);
                if (selected is null) { setMessage("Selection cancelled · current core unchanged."); return; }
                operation?.Cancel(); StopMonitor(); setPath(selected); setResult(null); setMessage("Selection changed · NotRun.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
            { setMessage(LocalReaderPanelUi.Failure(ex)); }
            finally { pickerOpen = false; setBusy(false); }
        }
        UseEffect(() => () => { operation?.Cancel(); operation = null; StopMonitor(); }, Array.Empty<object>());
        return VStack(6,
            TextBlock("FuseSoC core · raw candidate").Bold().FontSize(20),
            TextBlock("Text is not parsed as YAML; files, generators, scripts and dependencies are not evaluated."),
            TextBox(path, value => { operation?.Cancel(); StopMonitor(); setPath(value); setResult(null); setMessage(string.IsNullOrWhiteSpace(value) ? LocalReaderPanelUi.SelectionPrompt("a local .core file") : "Selection changed · NotRun."); },
                placeholderText: "Absolute path to a local CAPI=2 .core file").AutomationName(FuseSocCorePanelAutomationNames.Path),
            Button("Choose .core file", () => _ = PickAsync()).IsEnabled(!busy)
                .AutomationName(FuseSocCorePanelAutomationNames.Choose),
            HStack(6, Button("Read core text", () => _ = ReadAsync(false)).IsEnabled(LocalReaderPanelUi.CanRead(busy, path))
                    .AutomationName(FuseSocCorePanelAutomationNames.Read),
                Button("Recheck core", () => _ = ReadAsync(true)).IsEnabled(!busy && result is not null)
                    .AutomationName(FuseSocCorePanelAutomationNames.Recheck),
                Button("Cancel core read", () => operation?.Cancel()).IsEnabled(busy)
                    .AutomationName(FuseSocCorePanelAutomationNames.Cancel)),
            TextBlock(message).AutomationName(FuseSocCorePanelAutomationNames.Status),
            result is null ? Empty() : VStack(5,
                TextBlock("Captured SHA-256 · " + result.Sha256)
                    .AutomationName(FuseSocCorePanelAutomationNames.Digest),
                TextBlock("Header · " + result.Header + " · file contents, not verified metadata")
                    .AutomationName(FuseSocCorePanelAutomationNames.Header),
                TextBlock(result.Preview).AutomationName(FuseSocCorePanelAutomationNames.Preview),
                result.Truncated ? TextBlock("Preview truncated; remaining text not shown.")
                    .AutomationName(FuseSocCorePanelAutomationNames.Truncated) : Empty())
        );
    }
}
