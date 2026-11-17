using CircuitWeave.Studio.Schematic.External;
using CircuitWeave.Studio.Traces.External;
using CircuitWeave.Studio.Traces.External.WaveCrux;
using CircuitWeave.Studio.Traces.VcdIndex;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal static class WaveCruxCsvPanelAutomationNames
{
    internal const string ChooseCsv = "Choose local WaveCrux CSV file; does not import it";
    internal const string InspectCsv = "Inspect selected CSV bytes and SHA-256; no import";
    internal const string UseObservedHash = "Use observed CSV SHA-256 as candidate input";
    internal const string ImportCsv = "Import bounded CSV observations as unqualified candidates";
    internal const string Recheck = "Recheck CSV and VCD bytes before using observations";
    internal const string Cancel = "Cancel the current WaveCrux CSV operation";
    internal const string Status = "WaveCrux CSV selection, inspection, and import status";

    internal static string ObservationSummary(int count) =>
        "WaveCrux CSV observations: " + Math.Clamp(count, 0, 1_000_000) +
        " total; first 100 shown; unqualified candidate data";

    internal static string ObservationRow(int row, ulong startTick, ulong endTick, string? kind)
    {
        string safeKind = new((kind ?? "unknown").Take(64).Select(character =>
            char.IsAsciiLetterOrDigit(character) || " -_./:+".Contains(character) ? character : '?').ToArray());
        if (string.IsNullOrWhiteSpace(safeKind)) safeKind = "unknown";
        return "WaveCrux observation " + (Math.Clamp(row, 0, 99) + 1) + ": ticks " +
            startTick + " to " + endTick + "; " + safeKind + "; unqualified candidate data";
    }

    internal static IReadOnlyList<string> All =>
        [ChooseCsv, InspectCsv, UseObservedHash, ImportCsv, Recheck, Cancel, Status];
}

internal sealed record WaveCruxCsvPanelProps(PinnedVcdIndex Index);

/// <summary>Explicit, candidate-only offline CSV import against the selected VCD.</summary>
internal sealed class WaveCruxCsvPanel : Component<WaveCruxCsvPanelProps>
{
    private const int MaximumPathCharactersForInlineCheck = 32767;
    private CancellationTokenSource? operation;
    private readonly WaveCruxCsvCancellationState cancellationState = new();
    private WaveCruxCsvOperation activeOperation;
    private YosysObservationMonitor? monitor;
    private Guid signalCatalogId;
    private HashSet<string> signalCatalogNames = new HashSet<string>(StringComparer.Ordinal);

    public override Element Render()
    {
        if (signalCatalogId != Props.Index.Index.IndexId)
        {
            signalCatalogId = Props.Index.Index.IndexId;
            signalCatalogNames = Props.Index.Index.Catalog.Signals
                .Select(signal => signal.HierarchicalName).ToHashSet(StringComparer.Ordinal);
        }
        (string? path, Action<string>? setPath) = UseState("");
        (string? digest, Action<string>? setDigest) = UseState("");
        (WaveCruxCsvObservation? inspected, Action<WaveCruxCsvObservation?>? setInspected) = UseState<WaveCruxCsvObservation?>(null);
        (string? protocol, Action<string>? setProtocol) = UseState("spi");
        (string? mapping, Action<string>? setMapping) = UseState("");
        (string? timing, Action<string>? setTiming) = UseState("");
        (string? signals, Action<string>? setSignals) = UseState("");
        (string? start, Action<string>? setStart) = UseState("0");
        (string? end, Action<string>? setEnd) = UseState(Props.Index.Index.LastTimestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
        (IReadOnlyList<ExternalDecodedTransaction>? rows, Action<IReadOnlyList<ExternalDecodedTransaction>?>? setRows) = UseState<IReadOnlyList<ExternalDecodedTransaction>?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (bool pickerOpen, Action<bool>? setPickerOpen) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState("Select a CSV and independently supplied mapping and timing identifiers.");
        string? pathError = LocalCsvPathError(path);
        bool csvPathReady = !string.IsNullOrWhiteSpace(path) && pathError is null;
        string? csvDigestError = DigestError(digest, "CSV SHA-256");
        string? mappingDigestError = DigestError(mapping, "Mapping SHA-256");
        string? timingDigestError = DigestError(timing, "Timing-contract SHA-256");
        string? protocolError = ProtocolError(protocol);
        string? anchorError = ParseAnchors(signals, signalCatalogNames).Error;
        string? tickError = ParseTickRange(start, end, Props.Index.Index).Error;
        bool csvDigestReady = !string.IsNullOrWhiteSpace(digest) && csvDigestError is null;
        bool importFieldsReady = csvPathReady && csvDigestReady &&
            !string.IsNullOrWhiteSpace(protocol) && protocolError is null &&
            !string.IsNullOrWhiteSpace(mapping) && mappingDigestError is null &&
            !string.IsNullOrWhiteSpace(timing) && timingDigestError is null &&
            !string.IsNullOrWhiteSpace(signals) && anchorError is null &&
            !string.IsNullOrWhiteSpace(start) && !string.IsNullOrWhiteSpace(end) && tickError is null;
        void StopMonitor() { YosysObservationMonitor? old = monitor; monitor = null; old?.Dispose(); }
        void FinishOperation(CancellationTokenSource run)
        {
            if (!ReferenceEquals(operation, run)) return;
            operation = null; setBusy(false);
            if (cancellationState.TryTakeCompletion(run, out string completion)) setMessage(completion);
        }
        void Invalidate()
        {
            cancellationState.Forget();
            operation?.Cancel(); StopMonitor(); setRows(null);
            setMessage("Selection changed · no CSV is imported.");
        }
        async Task PickCsvAsync()
        {
            if (operation is not null) return;
            activeOperation = WaveCruxCsvOperation.Pick;
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true);
            setPickerOpen(true);
            try
            {
                string? chosen = await StudioFilePicker.PickWaveCruxCsvAsync();
                if (run.IsCancellationRequested) return;
                if (chosen is null)
                {
                    setMessage("File selection cancelled · the current selection is unchanged.");
                    return;
                }
                string selected = WaveCruxCsvFileDecoder.ValidateLocalPath(chosen);
                StopMonitor(); setRows(null); setInspected(null); setDigest(""); setPath(selected);
                setMessage("CSV selected · inspect bytes or enter an independent SHA-256; no import has run.");
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or System.Runtime.InteropServices.COMException)
            { if (!run.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally
            {
                setPickerOpen(false);
                FinishOperation(run);
            }
        }
        async Task InspectCsvAsync()
        {
            if (operation is not null) return;
            string? selectedPath = path?.Trim();
            if (string.IsNullOrWhiteSpace(selectedPath))
            { setMessage("Select a local CSV file before inspecting its bytes."); return; }
            activeOperation = WaveCruxCsvOperation.Inspect;
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true); setInspected(null);
            try
            {
                WaveCruxCsvObservation result = await Task.Run(() => WaveCruxCsvFileDecoder.InspectAsync(selectedPath, run.Token), run.Token);
                if (!run.IsCancellationRequested)
                { setInspected(result); setMessage("Observed CSV bytes only · no import or publisher authentication."); }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or NotSupportedException)
            { if (!run.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { FinishOperation(run); }
        }
        async Task WatchAsync(YosysObservationMonitor watched)
        {
            YosysObservationCompletion completion = await watched.Completion;
            if (!ReferenceEquals(monitor, watched) || completion.Kind == YosysObservationCompletionKind.Stopped) return;
            monitor = null; watched.Dispose(); operation?.Cancel(); setRows(null);
            setMessage(completion.Reason + " Re-import the CSV.");
        }
        async Task ImportAsync()
        {
            if (operation is not null) return;
            string? selectedPath = path?.Trim();
            string? selectedHash = digest?.Trim();
            if (string.IsNullOrWhiteSpace(selectedPath))
            { setMessage("Select a local CSV file before importing candidate observations."); return; }
            string? selectedPathError = LocalCsvPathError(selectedPath);
            if (selectedPathError is not null)
            { setMessage("Import unavailable · " + selectedPathError); return; }
            if (string.IsNullOrWhiteSpace(selectedHash))
            { setMessage("Inspect the selected CSV or enter its independently obtained SHA-256 first."); return; }
            if (string.IsNullOrWhiteSpace(protocol) || string.IsNullOrWhiteSpace(mapping) ||
                string.IsNullOrWhiteSpace(timing) || string.IsNullOrWhiteSpace(signals) ||
                string.IsNullOrWhiteSpace(start) || string.IsNullOrWhiteSpace(end))
            { setMessage("Complete the protocol, digest, anchor and tick fields before importing."); return; }
            (string[] anchorNames, string? anchorError) = ParseAnchors(signals, signalCatalogNames);
            (ulong first, ulong last, string? tickError) = ParseTickRange(start, end, Props.Index.Index);
            string? validationError = DigestError(selectedHash, "CSV SHA-256") ??
                ProtocolError(protocol) ?? DigestError(mapping, "Mapping SHA-256") ??
                DigestError(timing, "Timing-contract SHA-256") ?? anchorError ?? tickError;
            if (validationError is not null)
            { setMessage("Import unavailable · " + validationError); return; }
            string selectedProtocol = protocol?.Trim() ?? string.Empty;
            string selectedMapping = mapping?.Trim() ?? string.Empty;
            string selectedTiming = timing?.Trim() ?? string.Empty;
            activeOperation = WaveCruxCsvOperation.Import;
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true); StopMonitor(); setRows(null);
            try
            {
                string csv = WaveCruxCsvFileDecoder.ValidateLocalPath(selectedPath);
                string directory = Path.GetDirectoryName(csv) ?? throw new ArgumentException("CSV directory missing.");
                YosysObservationMonitor watched = await YosysObservationMonitor.StartAsync(directory, (string[])[Path.GetFileName(csv)],
                    ct => WaveCruxCsvFileDecoder.RequireCurrentAsync(csv, selectedHash, ct), run.Token);
                if (run.IsCancellationRequested) { watched.Dispose(); return; }
                monitor = watched; _ = WatchAsync(watched);
                IReadOnlyList<ExternalDecodedTransaction> result = await Task.Run(() => WaveCruxVcdImport.ImportAsync(Props.Index, csv, selectedHash,
                    selectedProtocol, selectedMapping, selectedTiming, anchorNames, first, last, true, run.Token), run.Token);
                if (run.IsCancellationRequested || !ReferenceEquals(monitor, watched) || watched.Completion.IsCompleted) return;
                setRows(result); setMessage("Candidate observations only · timestamps matched selected VCD transitions · NOT VERIFIED.");
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested)
            { if (ReferenceEquals(operation, run)) StopMonitor(); }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or NotSupportedException)
            { if (!run.IsCancellationRequested) { StopMonitor(); setRows(null); setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); } }
            finally { FinishOperation(run); }
        }
        async Task RecheckAsync()
        {
            YosysObservationMonitor? watched = monitor;
            if (operation is not null || rows is null || watched is null) return;
            string? selectedPath = path?.Trim();
            string? selectedHash = digest?.Trim();
            if (string.IsNullOrWhiteSpace(selectedPath) || string.IsNullOrWhiteSpace(selectedHash))
            { setMessage("Select the CSV and its SHA-256 again before rechecking."); return; }
            activeOperation = WaveCruxCsvOperation.Recheck;
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true);
            try
            {
                await WaveCruxCsvFileDecoder.RequireCurrentAsync(selectedPath, selectedHash, run.Token);
                await PinnedVcdSummary.RequireCurrentAsync(Props.Index, run.Token);
                if (!run.IsCancellationRequested && ReferenceEquals(monitor, watched) && !watched.Completion.IsCompleted)
                    setMessage("CSV and VCD bytes match their pins · candidate only · NOT VERIFIED.");
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or NotSupportedException)
            { if (!run.IsCancellationRequested) { StopMonitor(); setRows(null); setMessage("STALE or inaccessible · " + WorkbenchPreview.Text(ex.Message, 512)); } }
            finally { FinishOperation(run); }
        }
        UseEffect(() => () => { cancellationState.Forget(); operation?.Cancel(); operation = null; StopMonitor(); }, Array.Empty<object>());
        return VStack(6,
            TextBlock("WaveCrux CSV · offline candidate import").Bold(),
            TextBlock("No WaveCrux process runs. Matching timestamps do not verify the decoder, mapping, protocol or RTL."),
            TextBlock("Mapping and timing digests are user-supplied identifiers; Studio does not authenticate or interpret them."),
            TextBox(path, x => { setPath(x); setInspected(null); setDigest(""); Invalidate(); }, placeholderText: "Absolute selected WaveCrux CSV path").AutomationName("WaveCrux CSV path"),
            pathError is null ? Empty() : TextBlock(pathError).AutomationName("WaveCrux CSV path validation"),
            HStack(6,
                Button("Choose CSV file", () => _ = PickCsvAsync()).IsEnabled(!busy)
                    .AutomationName(WaveCruxCsvPanelAutomationNames.ChooseCsv),
                Button("Inspect CSV bytes", () => _ = InspectCsvAsync()).IsEnabled(!busy && csvPathReady)
                    .AutomationName(WaveCruxCsvPanelAutomationNames.InspectCsv)),
            inspected is null ? Empty() : VStack(4,
                TextBlock($"Observed {inspected.Size} bytes · SHA-256 {inspected.Sha256} · not authenticated"),
                Button("Use observed CSV hash", () => { Invalidate(); setDigest(inspected.Sha256); setMessage("Observed hash selected · import remains a separate action."); }).IsEnabled(!busy)
                    .AutomationName(WaveCruxCsvPanelAutomationNames.UseObservedHash)),
            TextBox(digest, x => { setDigest(x); Invalidate(); }, placeholderText: "Independently selected CSV SHA-256").AutomationName("WaveCrux CSV SHA-256"),
            csvDigestError is null ? Empty() : TextBlock(csvDigestError).AutomationName("CSV SHA-256 validation"),
            TextBox(protocol, x => { setProtocol(x); Invalidate(); }, placeholderText: "spi, i2c, uart, axi4-lite or apb").AutomationName("WaveCrux protocol"),
            protocolError is null ? Empty() : TextBlock(protocolError).AutomationName("WaveCrux protocol validation"),
            TextBox(mapping, x => { setMapping(x); Invalidate(); }, placeholderText: "Independently selected signal-mapping SHA-256").AutomationName("WaveCrux mapping SHA-256"),
            mappingDigestError is null ? Empty() : TextBlock(mappingDigestError).AutomationName("WaveCrux mapping digest validation"),
            TextBox(timing, x => { setTiming(x); Invalidate(); }, placeholderText: "Independently selected timing-contract SHA-256").AutomationName("WaveCrux timing SHA-256"),
            timingDigestError is null ? Empty() : TextBlock(timingDigestError).AutomationName("WaveCrux timing digest validation"),
            TextBox(signals, x => { setSignals(x); Invalidate(); }, placeholderText: "Exact VCD anchor signals separated by semicolons").AutomationName("WaveCrux anchor signals"),
            anchorError is null ? Empty() : TextBlock(anchorError).AutomationName("WaveCrux anchor validation"),
            HStack(6,
                TextBox(start, x => { setStart(x); Invalidate(); }, placeholderText: "Start tick").Width(120).AutomationName("WaveCrux start tick"),
                TextBox(end, x => { setEnd(x); Invalidate(); }, placeholderText: "End tick").Width(120).AutomationName("WaveCrux end tick"),
                Button("Import candidate CSV", () => _ = ImportAsync()).IsEnabled(!busy && importFieldsReady)
                    .AutomationName(WaveCruxCsvPanelAutomationNames.ImportCsv),
                Button("Recheck CSV and VCD", () => _ = RecheckAsync()).IsEnabled(!busy && rows is not null && csvPathReady && csvDigestReady)
                    .AutomationName(WaveCruxCsvPanelAutomationNames.Recheck),
                Button("Cancel current action", () =>
                    {
                        if (operation is not { } active) return;
                        cancellationState.Request(active, activeOperation);
                        setMessage(WaveCruxCsvCancellationStatus.Requested);
                        active.Cancel();
                    })
                    .AutomationName(WaveCruxCsvPanelAutomationNames.Cancel)
                    .IsEnabled(busy && !pickerOpen)),
            tickError is null ? Empty() : TextBlock(tickError).AutomationName("WaveCrux tick interval validation"),
            TextBlock(message).AutomationName(WaveCruxCsvPanelAutomationNames.Status),
            rows is null ? Empty() : VStack(4,
                TextBlock($"{rows.Count} observations · first 100 shown · unqualified")
                    .AutomationName(WaveCruxCsvPanelAutomationNames.ObservationSummary(rows.Count)),
                ForEach(rows.Take(100).Select((row, i) => (row, i)), item =>
                    VStack(2,
                        TextBlock($"{item.row.StartTick}–{item.row.EndTick} · {WorkbenchPreview.Text(item.row.TransactionKind, 256)} · decoder error: {item.row.DecoderReportedError}")
                            .AutomationName(WaveCruxCsvPanelAutomationNames.ObservationRow(
                                item.i, item.row.StartTick, item.row.EndTick, item.row.TransactionKind)),
                        ForEach(item.row.ReportedFields, field =>
                            TextBlock(WorkbenchPreview.Text(field.Key, 128) + ": " + WorkbenchPreview.Text(field.Value, 256))
                                .WithKey(field.Key)))
                        .WithKey("wavecrux-row-" + item.i))));
    }

    private static string? DigestError(string? value, string label)
    {
        string digest = value?.Trim() ?? string.Empty;
        if (digest.Length == 0) return null;
        return digest.Length == 64 && digest.All(char.IsAsciiHexDigit)
            ? null
            : label + " must contain exactly 64 ASCII hexadecimal characters.";
    }

    private static string? ProtocolError(string? value)
    {
        string protocol = value?.Trim() ?? string.Empty;
        if (protocol.Length == 0) return null;
        return protocol is "spi" or "i2c" or "uart" or "axi4-lite" or "apb"
            ? null
            : "Protocol must be exactly spi, i2c, uart, axi4-lite or apb.";
    }

    private static (string[] Names, string? Error) ParseAnchors(string? value, HashSet<string> catalogNames)
    {
        string raw = value ?? string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return (Array.Empty<string>(), null);
        if (raw.Length > 16 * 512 + 15)
            return (Array.Empty<string>(), "Enter 1–16 exact VCD signal names; each name is limited to 512 characters.");
        string[] names = raw.Split(';', StringSplitOptions.TrimEntries);
        if (names.Length is < 1 or > 16 || names.Any(name => name.Length is < 1 or > 512))
            return (Array.Empty<string>(), "Anchor list contains an empty segment or exceeds 1–16 names of at most 512 characters.");
        if (names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            return (Array.Empty<string>(), "Anchor names must be distinct exact VCD signal IDs.");
        if (names.Any(name => !catalogNames.Contains(name)))
            return (Array.Empty<string>(), "Every anchor must match an exact hierarchical signal ID in the selected VCD.");
        return (names, null);
    }

    private static (ulong Start, ulong End, string? Error) ParseTickRange(
        string? start, string? end, CircuitWeave.Studio.Traces.VcdIndex.VcdTimelineIndex index)
    {
        if (string.IsNullOrWhiteSpace(start) || string.IsNullOrWhiteSpace(end))
            return (0, 0, null);
        if (!ulong.TryParse(start, out ulong first) || !ulong.TryParse(end, out ulong last) || first > last)
            return (0, 0, "Enter a valid unsigned 64-bit tick range with start not greater than end.");
        if (index.Timescale is null)
            return (first, last, "The selected VCD has no known timescale.");
        if (last > index.LastTimestamp)
            return (first, last, "Tick range exceeds the selected VCD's indexed last timestamp.");
        return (first, last, null);
    }

    private static string? LocalCsvPathError(string? value)
    {
        string path = value?.Trim() ?? string.Empty;
        if (path.Length == 0) return null;
        if (path.Length > MaximumPathCharactersForInlineCheck)
            return "Local CSV path exceeds the bounded 32,767-character check limit.";
        try
        {
            if (path.Contains("://", StringComparison.Ordinal) ||
                path.StartsWith(@"\\", StringComparison.Ordinal) ||
                path.StartsWith("//", StringComparison.Ordinal))
                return "Use an absolute local path; URL and UNC paths are not accepted.";
            if (!Path.IsPathFullyQualified(path))
                return "Finish entering an absolute local .csv path.";
            if (OperatingSystem.IsWindows() &&
                (path.Length < 3 || path[1] != ':' || path.AsSpan(2).Contains(':')))
                return "Windows device and alternate-data-stream paths are not accepted.";
            if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
                return "Select a .csv path.";
            return string.Equals(Path.GetFullPath(path), path, StringComparison.Ordinal)
                ? null
                : "Use a canonical absolute local .csv path.";
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            return "Finish entering a canonical absolute local .csv path.";
        }
    }
}
