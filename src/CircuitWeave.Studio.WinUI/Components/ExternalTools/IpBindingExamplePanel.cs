using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Schematic.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class IpBindingExamplePanelAutomationNames
{
    internal static readonly string[] All = ["IP binding inspection status"];

    internal static string Status(string? message) => ToolCenterStatusAccessibility.AutomationName(
        All[0], message ?? "Status unavailable.");
}

internal sealed class IpBindingExamplePanel : Component
{
    private CancellationTokenSource? operation;
    private YosysObservationMonitor? monitor;
    private bool pickerOpen;
    public override Element Render()
    {
        (string? path, Action<string>? setPath) = UseState("");
        (IpBindingExampleObservation? result, Action<IpBindingExampleObservation?>? setResult) = UseState<IpBindingExampleObservation?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState("Select a local CircuitWeave ip-binding.v0.1-shaped JSON file.");
        void StopMonitor()
        {
            YosysObservationMonitor? old = monitor; monitor = null; old?.Dispose();
        }
        async Task WatchAsync(YosysObservationMonitor active)
        {
            YosysObservationCompletion completion = await active.Completion;
            string reason = completion.Reason;
            if (!ReferenceEquals(monitor, active)) return;
            monitor = null; active.Dispose(); operation?.Cancel(); setResult(null);
            setMessage(reason + " Reload the binding.");
        }
        async Task ReadAsync(bool recheck)
        {
            if (operation is not null || pickerOpen) return;
            bool shouldLoad = !recheck || result is null;
            string? selectedPath = shouldLoad ? path?.Trim() : null;
            if (shouldLoad && string.IsNullOrWhiteSpace(selectedPath))
            {
                setMessage("Select a local ip-binding JSON file before reading.");
                return;
            }
            using CancellationTokenSource run = new CancellationTokenSource();
            operation = run; setBusy(true);
            try
            {
                IpBindingExampleInspection reader = new IpBindingExampleInspection();
                if (recheck && result is not null)
                {
                    if (!await Task.Run(() => reader.IsCurrentAsync(result, run.Token), run.Token))
                    { StopMonitor(); setResult(null); setMessage("STALE · binding file changed."); }
                    else setMessage("Captured bytes match · CANDIDATE / UNQUALIFIED · verification NotRun.");
                }
                else
                {
                    StopMonitor(); setResult(null);
                    IpBindingExampleObservation loaded = await Task.Run(() => reader.LoadAsync(selectedPath!, run.Token), run.Token);
                    YosysObservationMonitor newMonitor = await YosysObservationMonitor.StartAsync(Path.GetDirectoryName(loaded.Path)!,
                        new[] { Path.GetFileName(loaded.Path) }, async ct =>
                        {
                            if (!await reader.IsCurrentAsync(loaded, ct))
                                throw new InvalidDataException("STALE: binding file changed.");
                        }, run.Token);
                    if (run.IsCancellationRequested) { newMonitor.Dispose(); return; }
                    monitor = newMonitor;
                    _ = WatchAsync(newMonitor);
                    if (newMonitor.Completion.IsCompleted) return;
                    setResult(loaded); setMessage("CANDIDATE / UNQUALIFIED · verification NotRun.");
                }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException or
                                       InvalidDataException or System.Text.Json.JsonException or NotSupportedException)
            { if (!run.IsCancellationRequested) { StopMonitor(); setResult(null); setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); } }
            finally { if (ReferenceEquals(operation, run)) { operation = null; setBusy(false); } }
        }
        async Task PickBindingAsync()
        {
            if (operation is not null || pickerOpen) return;
            pickerOpen = true;
            setBusy(true);
            try
            {
                string? selected = await StudioFilePicker.PickIpBindingJsonAsync();
                if (selected is null)
                {
                    setMessage("Selection cancelled · current binding path unchanged.");
                    return;
                }
                StopMonitor();
                setPath(selected);
                setResult(null);
                setMessage("Selection changed · NotRun.");
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException or
                                       InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
            {
                setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512));
            }
            finally
            {
                pickerOpen = false;
                setBusy(false);
            }
        }
        UseEffect(() => () => { operation?.Cancel(); operation = null; StopMonitor(); }, Array.Empty<object>());
        return ScrollView(VStack(8,
            TextBlock("IP binding · declared candidate").Bold().FontSize(20),
            TextBlock("Typed port labels are read-only producer declarations; they do not authenticate an IP publication or qualify behavior."),
            TextBlock("File changes clear the candidate; recheck bytes before relying on a displayed snapshot."),
            TextBox(path, value => { operation?.Cancel(); StopMonitor(); setPath(value); setResult(null); setMessage("Selection changed · NotRun."); },
                placeholderText: "Absolute path to ip-binding JSON").AutomationName("IP binding JSON path"),
            Button("Choose binding JSON", () => _ = PickBindingAsync())
                .AutomationName("Choose IP binding JSON file").IsEnabled(!busy),
            HStack(6, Button("Read binding", () => _ = ReadAsync(false)).IsEnabled(!busy && !string.IsNullOrWhiteSpace(path)),
                Button("Recheck source", () => _ = ReadAsync(true)).IsEnabled(!busy && result is not null),
                Button("Cancel", () => { operation?.Cancel(); setMessage("Cancelled · NotRun."); }).IsEnabled(busy)),
            TextBlock(message).AutomationName(IpBindingExamplePanelAutomationNames.Status(message)),
            result is null ? Empty() : VStack(5,
                TextBlock("SHA-256 · " + result.Sha256),
                TextBlock("Semantic ID · " + WorkbenchPreview.Text(result.SemanticId, 160)),
                TextBlock("Declared provider · " + WorkbenchPreview.Text(result.Provider, 160)),
                TextBlock("Declared version · " + WorkbenchPreview.Text(result.Version, 160)),
                TextBlock("Declared top · " + WorkbenchPreview.Text(result.Top, 160)),
                TextBlock("Declared license · " + WorkbenchPreview.Text(result.License, 160)),
                TextBlock("Declared target · " + WorkbenchPreview.Text(result.Target, 160)),
                TextBlock("Declared source digest · " + WorkbenchPreview.Text(result.SourceDigest ?? "", 160)),
                TextBlock($"Ports declared · {result.PortCount} · latency · {result.LatencyCycles?.ToString() ?? "unresolved"} · initiation interval · {result.InitiationInterval?.ToString() ?? "unresolved"}"),
                TextBlock("Typed port declarations · producer supplied · unqualified · first 100"),
                ForEach(result.Ports.Select((value, index) => (value, index)), item =>
                    TextBlock(WorkbenchPreview.Text(item.value.Name, 128) + " · " + item.value.Direction + " · " +
                        item.value.Width + " bit" + (item.value.Signed ? " · signed" : "") +
                        (item.value.Interface is null ? "" : " · interface " + WorkbenchPreview.Text(item.value.Interface, 128)) +
                        (item.value.Protocol is null ? "" : " · protocol " + WorkbenchPreview.Text(item.value.Protocol, 128)))
                        .WithKey("port-" + item.index)),
                result.PortCount > result.PortDeclarations.Count ? TextBlock("Additional port declarations omitted.") : Empty(),
                ForEach(result.Dependencies.Select((value, index) => (value, index)), item =>
                    TextBlock("Declared dependency · " + WorkbenchPreview.Text(item.value, 160)).WithKey(item.index.ToString()))),
            Component<PeakRdlDumpPanel>(),
            Component<SystemRdlSourcePanel>(),
            Component<BenderManifestPanel>(),
            Component<EdalizeConfigPanel>(),
            Component<PythonRuntimePanel>(),
            Component<FuseSocCorePanel>()
        ).Padding(12));
    }
}
