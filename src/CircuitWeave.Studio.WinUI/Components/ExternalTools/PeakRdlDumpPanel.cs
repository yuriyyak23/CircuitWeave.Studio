using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Schematic.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class PeakRdlDumpPanelAutomationNames
{
    internal static readonly string[] All =
    [
        "PeakRDL dump path", "Choose PeakRDL dump file", "Read selected PeakRDL dump",
        "Recheck captured PeakRDL dump bytes", "Cancel PeakRDL dump read",
        "PeakRDL dump read status", "PeakRDL address lookup", "PeakRDL address lookup results",
        "PeakRDL register and field filter", "Captured PeakRDL dump SHA-256",
        "PeakRDL observed range and duplicate summary", "PeakRDL register result count"
    ];
}

internal sealed class PeakRdlDumpPanel : Component
{
    private CancellationTokenSource? operation;
    private YosysObservationMonitor? monitor;
    private bool pickerOpen;
    public override Element Render()
    {
        (string? path, Action<string>? setPath) = UseState("");
        (PeakRdlDumpObservation? result, Action<PeakRdlDumpObservation?>? setResult) = UseState<PeakRdlDumpObservation?>(null);
        (string? filter, Action<string>? setFilter) = UseState("");
        (string? addressText, Action<string>? setAddressText) = UseState("");
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState("Select an existing PeakRDL dump -F text file; no tool is launched.");
        void StopMonitor() { YosysObservationMonitor? old = monitor; monitor = null; old?.Dispose(); }
        async Task WatchAsync(YosysObservationMonitor active)
        {
            YosysObservationCompletion completion = await active.Completion;
            string reason = completion.Reason;
            if (!ReferenceEquals(monitor, active)) return;
            monitor = null; active.Dispose(); operation?.Cancel(); setResult(null);
            setMessage(reason + " Reload the dump.");
        }
        async Task ReadAsync(bool recheck)
        {
            if (operation is not null) return;
            bool shouldLoad = !recheck || result is null;
            string? selectedPath = shouldLoad ? path?.Trim() : null;
            if (shouldLoad && string.IsNullOrWhiteSpace(selectedPath))
            { setMessage(LocalReaderPanelUi.SelectionPrompt("a saved PeakRDL dump")); return; }
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true);
            try
            {
                PeakRdlDumpInspection reader = new PeakRdlDumpInspection();
                if (recheck && result is not null)
                {
                    await reader.RequireCurrentAsync(result, run.Token);
                    if (!run.IsCancellationRequested) setMessage("Captured bytes match · CANDIDATE / UNQUALIFIED.");
                    return;
                }
                StopMonitor(); setResult(null);
                PeakRdlDumpObservation loaded = await Task.Run(() => reader.LoadAsync(selectedPath!, run.Token), run.Token);
                YosysObservationMonitor active = await YosysObservationMonitor.StartAsync(Path.GetDirectoryName(loaded.Path)!,
                    new[] { Path.GetFileName(loaded.Path) }, ct => reader.RequireCurrentAsync(loaded, ct), run.Token);
                if (run.IsCancellationRequested) { active.Dispose(); return; }
                monitor = active; _ = WatchAsync(active);
                if (active.Completion.IsCompleted) return;
                setResult(loaded); setMessage("CANDIDATE / UNQUALIFIED · no producer identity, access policy or verification established.");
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
                string? selected = await StudioFilePicker.PickBindingsDeclarationAsync(StudioFilePicker.BindingsDeclarationKind.PeakRdlDump);
                if (selected is null) { setMessage("Selection cancelled · current dump unchanged."); return; }
                operation?.Cancel(); StopMonitor(); setPath(selected); setResult(null); setMessage("Selection changed · NotRun.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
            { setMessage(LocalReaderPanelUi.Failure(ex)); }
            finally { pickerOpen = false; setBusy(false); }
        }
        UseEffect(() => () => { operation?.Cancel(); operation = null; StopMonitor(); }, Array.Empty<object>());
        PeakRdlRegisterObservation[] matches = result?.Registers.Where(row => string.IsNullOrWhiteSpace(filter) ||
            row.Path.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase) ||
            row.Fields.Any(field => field.Name.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray()
            ?? [];
        bool addressValid = PeakRdlAddressLookup.TryParse(addressText, out ulong address);
        IReadOnlyList<PeakRdlRegisterObservation> addressMatches = result is not null && addressValid ? PeakRdlAddressLookup.Find(result, address) : [];
        return VStack(6,
            TextBlock("PeakRDL dump · declared candidate").Bold().FontSize(20),
            TextBlock("Read-only subset of dump -F text; no generator is run. Access, reset and producer authority are unknown."),
            TextBlock("Array brackets are shown exactly as printed and may represent dimensions or indexes depending on -u; no expansion is inferred."),
            TextBox(path, value => { operation?.Cancel(); StopMonitor(); setPath(value); setResult(null); setMessage(string.IsNullOrWhiteSpace(value) ? LocalReaderPanelUi.SelectionPrompt("a saved PeakRDL dump") : "Selection changed · NotRun."); },
                placeholderText: "Absolute path to saved PeakRDL dump -F output").AutomationName(PeakRdlDumpPanelAutomationNames.All[0]),
            Button("Choose dump file", () => _ = PickAsync()).IsEnabled(!busy)
                .AutomationName(PeakRdlDumpPanelAutomationNames.All[1]),
            HStack(6, Button("Read PeakRDL dump", () => _ = ReadAsync(false)).IsEnabled(LocalReaderPanelUi.CanRead(busy, path))
                    .AutomationName(PeakRdlDumpPanelAutomationNames.All[2]),
                Button("Recheck dump", () => _ = ReadAsync(true)).IsEnabled(!busy && result is not null)
                    .AutomationName(PeakRdlDumpPanelAutomationNames.All[3]),
                Button("Cancel dump read", () => operation?.Cancel()).IsEnabled(busy)
                    .AutomationName(PeakRdlDumpPanelAutomationNames.All[4])),
            TextBlock(message).AutomationName(PeakRdlDumpPanelAutomationNames.All[5]),
            TextBox(addressText, setAddressText, placeholderText: "Find address, decimal or 0x hexadecimal")
                .AutomationName(PeakRdlDumpPanelAutomationNames.All[6]),
            string.IsNullOrWhiteSpace(addressText) ? Empty() : !addressValid
                ? TextBlock("Invalid address · enter an unsigned 64-bit decimal or hexadecimal value.")
                : result is null ? TextBlock("Read a dump to look up this address.") : VStack(3,
                    TextBlock($"Address 0x{address:X} · {addressMatches.Count} matching observed ranges · first 100 shown · UNQUALIFIED")
                        .AutomationName(PeakRdlDumpPanelAutomationNames.All[7]),
                    ForEach(addressMatches.Take(100).Select((row, index) => (row, index)), entry =>
                        TextBlock($"0x{entry.row.Start:X}–0x{entry.row.End:X} · {entry.row.Path}")
                            .WithKey("address-match-" + entry.index))),
            TextBox(filter, setFilter, placeholderText: "Filter register or field name")
                .AutomationName(PeakRdlDumpPanelAutomationNames.All[8]),
            result is null ? Empty() : VStack(5,
                TextBlock("Captured SHA-256 · " + result.Sha256)
                    .AutomationName(PeakRdlDumpPanelAutomationNames.All[9]),
                TextBlock($"Repeated register paths: {result.DuplicatePathCount} · overlapping address rows: {result.OverlappingRangeCount} · repeated field names: {result.DuplicateFieldCount} · overlapping field ranges: {result.OverlappingFieldCount} · candidate observations only")
                    .AutomationName(PeakRdlDumpPanelAutomationNames.All[10]),
                TextBlock($"Register rows · {result.Registers.Count} · matching {matches.Length} · first 100 matches shown")
                    .AutomationName(PeakRdlDumpPanelAutomationNames.All[11]),
                ForEach(matches.Take(100).Select((row, index) => (row, index)), entry =>
                    VStack(2,
                        TextBlock($"0x{entry.row.Start:X}–0x{entry.row.End:X} · {entry.row.Path}" +
                            (entry.row.Path.Contains('[') ? " · array notation (raw)" : "")).Bold(),
                        ForEach(entry.row.Fields.Select((field, index) => (field, index))
                            .OrderByDescending(item => !string.IsNullOrWhiteSpace(filter) &&
                                item.field.Name.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase))
                            .Take(32), item =>
                            TextBlock($"[{item.field.High}:{item.field.Low}] {item.field.Name}").WithKey("field-" + item.index)),
                        entry.row.Fields.Count > 32 ? TextBlock("Additional fields omitted.") : Empty())
                    .WithKey("register-" + entry.index)))
        );
    }
}
