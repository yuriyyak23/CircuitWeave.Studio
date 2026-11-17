using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Schematic.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class BenderManifestPanelAutomationNames
{
    internal static readonly string[] All = ["Bender declaration path", "Choose Bender declaration file", "Read selected Bender declaration text", "Recheck captured Bender declaration bytes", "Cancel Bender declaration read", "Bender declaration read status", "Captured Bender declaration preview", "Observed Bender declaration file path", "Captured Bender declaration SHA-256", "Bender declaration preview truncation status"];
}

internal static class EdalizeConfigPanelAutomationNames
{
    internal static readonly string[] All = ["Edalize config path", "Choose Edalize config file", "Read selected Edalize config text", "Recheck captured Edalize config bytes", "Cancel Edalize config read", "Edalize config read status", "Captured Edalize config preview", "Observed Edalize config file path", "Captured Edalize config SHA-256", "Edalize config preview truncation status"];
}

internal sealed class BenderManifestPanel : Component
{
    private CancellationTokenSource? operation;
    private YosysObservationMonitor? monitor;
    private bool pickerOpen;
    private int lifetimeGeneration;
    public override Element Render()
    {
        (string? path, Action<string>? setPath) = UseState("");
        (BenderManifestObservation? result, Action<BenderManifestObservation?>? setResult) = UseState<BenderManifestObservation?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState("Select Bender.yml, Bender.yaml or Bender.lock for bounded inert text preview.");
        void StopMonitor() { YosysObservationMonitor? old = monitor; monitor = null; old?.Dispose(); }
        async Task ReadAsync(bool recheck)
        {
            if (operation is not null || pickerOpen) return;
            int generation = lifetimeGeneration;
            if (recheck && result is null) recheck = false;
            if (string.IsNullOrWhiteSpace(path)) { setMessage("Select a Bender file before reading."); return; }
            using CancellationTokenSource run = new(); operation = run; setBusy(true);
            try
            {
                BenderManifestInspection reader = new();
                if (recheck && result is not null)
                {
                    await Task.Run(() => reader.RequireCurrentAsync(result, run.Token), run.Token);
                    if (!run.IsCancellationRequested && generation == lifetimeGeneration) setMessage("Captured bytes match · CANDIDATE / UNQUALIFIED.");
                    return;
                }
                StopMonitor(); setResult(null);
                BenderManifestObservation loaded = await Task.Run(() => reader.LoadAsync(path!, run.Token), run.Token);
                YosysObservationMonitor active = await YosysObservationMonitor.StartAsync(Path.GetDirectoryName(loaded.Path)!, new[] { Path.GetFileName(loaded.Path) }, ct => reader.RequireCurrentAsync(loaded, ct), run.Token);
                if (run.IsCancellationRequested || generation != lifetimeGeneration) { active.Dispose(); return; }
                monitor = active; _ = WatchAsync(active, generation); if (active.Completion.IsCompleted) return;
                setResult(loaded); setMessage("CANDIDATE / UNQUALIFIED · dependencies and hooks are not evaluated.");
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
            { if (!run.IsCancellationRequested && generation == lifetimeGeneration) { if (recheck) { StopMonitor(); setResult(null); } setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); } }
            finally { if (ReferenceEquals(operation, run)) { operation = null; if (generation == lifetimeGeneration) setBusy(false); } }
        }
        async Task WatchAsync(YosysObservationMonitor active, int generation) { YosysObservationCompletion done = await active.Completion; if (generation != lifetimeGeneration || !ReferenceEquals(monitor, active)) return; monitor = null; active.Dispose(); operation?.Cancel(); setResult(null); setMessage(done.Reason + " Reload the file."); }
        async Task PickAsync()
        {
            if (operation is not null || pickerOpen) return; int generation = lifetimeGeneration; pickerOpen = true; setBusy(true);
            try { string? selected = await StudioFilePicker.PickBindingsDeclarationAsync(StudioFilePicker.BindingsDeclarationKind.Bender); if (generation != lifetimeGeneration) return; if (selected is null) { setMessage("Selection cancelled · current file unchanged."); return; } StopMonitor(); setPath(selected); setResult(null); setMessage("Selection changed · NotRun."); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException) { if (generation == lifetimeGeneration) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (generation == lifetimeGeneration) { pickerOpen = false; setBusy(false); } }
        }
        UseEffect(() => () => { lifetimeGeneration++; operation?.Cancel(); operation = null; StopMonitor(); }, Array.Empty<object>());
        return VStack(6, TextBlock("Bender manifest / lock · raw candidate").Bold(), TextBlock("Declaration text only; dependency resolution, hooks, downloads and builds are never triggered."), TextBox(path, value => { operation?.Cancel(); StopMonitor(); setPath(value); setResult(null); setMessage("Selection changed · NotRun."); }, placeholderText: "Bender.yml / Bender.lock path").AutomationName(BenderManifestPanelAutomationNames.All[0]), Button("Choose Bender file", () => _ = PickAsync()).AutomationName(BenderManifestPanelAutomationNames.All[1]).IsEnabled(!busy), HStack(6, Button("Read Bender text", () => _ = ReadAsync(false)).AutomationName(BenderManifestPanelAutomationNames.All[2]).IsEnabled(!busy && !string.IsNullOrWhiteSpace(path)), Button("Recheck", () => _ = ReadAsync(true)).AutomationName(BenderManifestPanelAutomationNames.All[3]).IsEnabled(!busy && result is not null), Button("Cancel", () => operation?.Cancel()).AutomationName(BenderManifestPanelAutomationNames.All[4]).IsEnabled(busy)), TextBlock(message).AutomationName(BenderManifestPanelAutomationNames.All[5]), result is null ? Empty() : VStack(4, TextBlock(WorkbenchPreview.Path(result.Path)).AutomationName(BenderManifestPanelAutomationNames.All[7]), TextBlock("SHA-256 · " + result.Sha256).AutomationName(BenderManifestPanelAutomationNames.All[8]), TextBlock(result.Preview).AutomationName(BenderManifestPanelAutomationNames.All[6]), result.Truncated ? TextBlock("Preview truncated.").AutomationName(BenderManifestPanelAutomationNames.All[9]) : Empty()));
    }
}

internal sealed class EdalizeConfigPanel : Component
{
    private CancellationTokenSource? operation;
    private YosysObservationMonitor? monitor;
    private bool pickerOpen;
    private int lifetimeGeneration;
    public override Element Render()
    {
        (string? path, Action<string>? setPath) = UseState("");
        (EdalizeConfigObservation? result, Action<EdalizeConfigObservation?>? setResult) = UseState<EdalizeConfigObservation?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState("Select an existing .eda.yml/.eda.yaml file for bounded inert text preview.");
        void StopMonitor() { YosysObservationMonitor? old = monitor; monitor = null; old?.Dispose(); }
        async Task ReadAsync(bool recheck)
        {
            if (operation is not null || pickerOpen) return;
            int generation = lifetimeGeneration;
            if (recheck && result is null) recheck = false;
            if (string.IsNullOrWhiteSpace(path)) { setMessage("Select an Edalize config before reading."); return; }
            using CancellationTokenSource run = new(); operation = run; setBusy(true);
            try
            {
                EdalizeConfigInspection reader = new();
                if (recheck && result is not null)
                {
                    await Task.Run(() => reader.RequireCurrentAsync(result, run.Token), run.Token);
                    if (!run.IsCancellationRequested && generation == lifetimeGeneration) setMessage("Captured bytes match · CANDIDATE / UNQUALIFIED.");
                    return;
                }
                StopMonitor(); setResult(null);
                EdalizeConfigObservation loaded = await Task.Run(() => reader.LoadAsync(path, run.Token), run.Token);
                YosysObservationMonitor active = await YosysObservationMonitor.StartAsync(Path.GetDirectoryName(loaded.Path)!, new[] { Path.GetFileName(loaded.Path) }, ct => reader.RequireCurrentAsync(loaded, ct), run.Token);
                if (run.IsCancellationRequested || generation != lifetimeGeneration) { active.Dispose(); return; } monitor = active; _ = WatchAsync(active, generation); if (active.Completion.IsCompleted) return;
                setResult(loaded); setMessage("CANDIDATE / UNQUALIFIED · configuration is not interpreted or executed.");
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
            { if (!run.IsCancellationRequested && generation == lifetimeGeneration) { if (recheck) { StopMonitor(); setResult(null); } setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); } }
            finally { if (ReferenceEquals(operation, run)) { operation = null; if (generation == lifetimeGeneration) setBusy(false); } }
        }
        async Task WatchAsync(YosysObservationMonitor active, int generation) { YosysObservationCompletion done = await active.Completion; if (generation != lifetimeGeneration || !ReferenceEquals(monitor, active)) return; monitor = null; active.Dispose(); operation?.Cancel(); setResult(null); setMessage(done.Reason + " Reload the file."); }
        async Task PickAsync()
        {
            if (operation is not null || pickerOpen) return; int generation = lifetimeGeneration; pickerOpen = true; setBusy(true);
            try { string? selected = await StudioFilePicker.PickBindingsDeclarationAsync(StudioFilePicker.BindingsDeclarationKind.Edalize); if (generation != lifetimeGeneration) return; if (selected is null) { setMessage("Selection cancelled · current file unchanged."); return; } StopMonitor(); setPath(selected); setResult(null); setMessage("Selection changed · NotRun."); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException) { if (generation == lifetimeGeneration) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { if (generation == lifetimeGeneration) { pickerOpen = false; setBusy(false); } }
        }
        UseEffect(() => () => { lifetimeGeneration++; operation?.Cancel(); operation = null; StopMonitor(); }, Array.Empty<object>());
        return VStack(6, TextBlock("Edalize config · raw candidate").Bold(), TextBlock("Bounded declaration preview only; backend discovery, dependency resolution and execution are never triggered."), TextBox(path, value => { operation?.Cancel(); StopMonitor(); setPath(value); setResult(null); setMessage("Selection changed · NotRun."); }, placeholderText: "*.eda.yml / *.eda.yaml path").AutomationName(EdalizeConfigPanelAutomationNames.All[0]), Button("Choose Edalize config", () => _ = PickAsync()).AutomationName(EdalizeConfigPanelAutomationNames.All[1]).IsEnabled(!busy), HStack(6, Button("Read Edalize text", () => _ = ReadAsync(false)).AutomationName(EdalizeConfigPanelAutomationNames.All[2]).IsEnabled(!busy && !string.IsNullOrWhiteSpace(path)), Button("Recheck", () => _ = ReadAsync(true)).AutomationName(EdalizeConfigPanelAutomationNames.All[3]).IsEnabled(!busy && result is not null), Button("Cancel", () => operation?.Cancel()).AutomationName(EdalizeConfigPanelAutomationNames.All[4]).IsEnabled(busy)), TextBlock(message).AutomationName(EdalizeConfigPanelAutomationNames.All[5]), result is null ? Empty() : VStack(4, TextBlock(WorkbenchPreview.Path(result.Path)).AutomationName(EdalizeConfigPanelAutomationNames.All[7]), TextBlock("SHA-256 · " + result.Sha256).AutomationName(EdalizeConfigPanelAutomationNames.All[8]), TextBlock(result.Preview).AutomationName(EdalizeConfigPanelAutomationNames.All[6]), result.Truncated ? TextBlock("Preview truncated.").AutomationName(EdalizeConfigPanelAutomationNames.All[9]) : Empty()));
    }
}
