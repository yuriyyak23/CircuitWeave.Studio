using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Schematic.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class SystemRdlSourcePanelAutomationNames
{
    internal static readonly string[] All =
    [
        "SystemRDL local source path",
        "Choose local SystemRDL source file",
        "Read bounded raw SystemRDL source text without evaluation",
        "Recheck captured SystemRDL source bytes",
        "Cancel SystemRDL source read",
        "SystemRDL source read status",
        "Captured SystemRDL source SHA-256 candidate",
        "Bounded captured SystemRDL source text preview",
        "SystemRDL source preview truncation notice"
    ];
}

internal sealed class SystemRdlSourcePanel : Component
{
    private CancellationTokenSource? operation;
    private YosysObservationMonitor? monitor;
    private bool pickerOpen;

    public override Element Render()
    {
        (string? path, Action<string>? setPath) = UseState("");
        (SystemRdlSourceObservation? result, Action<SystemRdlSourceObservation?>? setResult) = UseState<SystemRdlSourceObservation?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState("Select an existing .rdl file; no generator is run.");
        void StopMonitor() { YosysObservationMonitor? old = monitor; monitor = null; old?.Dispose(); }
        async Task WatchAsync(YosysObservationMonitor active)
        {
            YosysObservationCompletion completion = await active.Completion;
            string reason = completion.Reason;
            if (!ReferenceEquals(monitor, active)) return;
            monitor = null; active.Dispose(); operation?.Cancel(); setResult(null);
            setMessage(reason + " Reload the source.");
        }
        async Task ReadAsync(bool recheck)
        {
            if (operation is not null) return;
            bool shouldLoad = !recheck || result is null;
            string? selectedPath = shouldLoad ? path?.Trim() : null;
            if (shouldLoad && string.IsNullOrWhiteSpace(selectedPath))
            { setMessage(LocalReaderPanelUi.SelectionPrompt("a local .rdl file")); return; }
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true);
            try
            {
                SystemRdlSourceInspection reader = new SystemRdlSourceInspection();
                if (recheck && result is not null)
                {
                    await reader.RequireCurrentAsync(result, run.Token);
                    if (!run.IsCancellationRequested) setMessage("Captured bytes match · CANDIDATE / UNQUALIFIED.");
                    return;
                }
                StopMonitor(); setResult(null);
                SystemRdlSourceObservation loaded = await Task.Run(() => reader.LoadAsync(selectedPath!, run.Token), run.Token);
                YosysObservationMonitor active = await YosysObservationMonitor.StartAsync(Path.GetDirectoryName(loaded.Path)!,
                    (string[])[Path.GetFileName(loaded.Path)], ct => reader.RequireCurrentAsync(loaded, ct), run.Token);
                if (run.IsCancellationRequested) { active.Dispose(); return; }
                monitor = active; _ = WatchAsync(active);
                if (active.Completion.IsCompleted) return;
                setResult(loaded); setMessage("CANDIDATE / UNQUALIFIED · no relationship to a dump is established.");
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
                string? selected = await StudioFilePicker.PickBindingsDeclarationAsync(StudioFilePicker.BindingsDeclarationKind.SystemRdl);
                if (selected is null) { setMessage("Selection cancelled · current source unchanged."); return; }
                operation?.Cancel(); StopMonitor(); setPath(selected); setResult(null); setMessage("Selection changed · NotRun.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
            { setMessage(LocalReaderPanelUi.Failure(ex)); }
            finally { pickerOpen = false; setBusy(false); }
        }
        UseEffect(() => () => { operation?.Cancel(); operation = null; StopMonitor(); }, Array.Empty<object>());
        return VStack(6,
            TextBlock("SystemRDL source · raw candidate").Bold().FontSize(20),
            TextBlock("Raw text only; includes and properties are not evaluated, and no dump relationship is inferred."),
            TextBox(path, value => { operation?.Cancel(); StopMonitor(); setPath(value); setResult(null); setMessage(string.IsNullOrWhiteSpace(value) ? LocalReaderPanelUi.SelectionPrompt("a local .rdl file") : "Selection changed · NotRun."); },
                placeholderText: "Absolute path to a local .rdl file").AutomationName(SystemRdlSourcePanelAutomationNames.All[0]),
            Button("Choose .rdl file", () => _ = PickAsync()).AutomationName(SystemRdlSourcePanelAutomationNames.All[1]).IsEnabled(!busy),
            HStack(6, Button("Read SystemRDL source", () => _ = ReadAsync(false)).AutomationName(SystemRdlSourcePanelAutomationNames.All[2]).IsEnabled(LocalReaderPanelUi.CanRead(busy, path)),
                Button("Recheck SystemRDL", () => _ = ReadAsync(true)).AutomationName(SystemRdlSourcePanelAutomationNames.All[3]).IsEnabled(!busy && result is not null),
                Button("Cancel source read", () => operation?.Cancel()).AutomationName(SystemRdlSourcePanelAutomationNames.All[4]).IsEnabled(busy)),
            TextBlock(message).AutomationName(SystemRdlSourcePanelAutomationNames.All[5]),
            result is null ? Empty() : VStack(5,
                TextBlock("Captured SHA-256 · " + result.Sha256).AutomationName(SystemRdlSourcePanelAutomationNames.All[6]),
                TextBlock(result.Preview).AutomationName(SystemRdlSourcePanelAutomationNames.All[7]),
                result.Truncated ? TextBlock("Preview truncated; remaining text not shown.").AutomationName(SystemRdlSourcePanelAutomationNames.All[8]) : Empty()));
    }
}
