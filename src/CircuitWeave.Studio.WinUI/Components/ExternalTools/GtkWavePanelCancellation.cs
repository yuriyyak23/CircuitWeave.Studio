using System.Threading;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal enum GtkWavePanelOperation
{
    RuntimeCheck,
    SessionPreparation,
    WaveformPicker,
    ManifestPicker,
    PackVerification,
    CandidateCheck,
    VcdIndex,
    LocalVcdIndex,
    SignalRead,
    NextPage,
    ViewerHandoff
}

internal readonly record struct GtkWavePanelCancellationMessage(string Main, string Runtime);

internal static class GtkWavePanelCancellationStatus
{
    internal const string CancelAutomationName =
        "Cancel the current GTKWave panel operation, including runtime check, preview, indexing or viewer handoff";

    internal static GtkWavePanelCancellationMessage Requested(GtkWavePanelOperation operation) => operation switch
    {
        GtkWavePanelOperation.RuntimeCheck => new(
            "Cancellation requested · waiting for the GTKWave runtime check to stop.",
            "Cancellation requested · waiting for the GTKWave runtime check to stop."),
        GtkWavePanelOperation.ViewerHandoff => new(
            "Cancellation requested · GTKWave handoff may already have started; wait for its process cleanup.", ""),
        _ => new($"Cancellation requested · waiting for the GTKWave {Name(operation)} operation to stop.", "")
    };

    internal static GtkWavePanelCancellationMessage Completed(GtkWavePanelOperation operation) => operation switch
    {
        GtkWavePanelOperation.RuntimeCheck => new(
            "Cancelled · GTKWave runtime was not freshly rechecked; the current waveform preview remains available.",
            "Runtime check cancelled · profile runtime bytes were not freshly verified."),
        GtkWavePanelOperation.SessionPreparation => new(
            "Cancelled · session preparation did not complete here; inspect session readiness before retrying. Preparation does not start GTKWave.", ""),
        GtkWavePanelOperation.WaveformPicker => new(
            "Cancelled · the previous waveform selection remains unchanged.", ""),
        GtkWavePanelOperation.ManifestPicker => new(
            "Cancelled · the previous P00 manifest selection remains unchanged.", ""),
        GtkWavePanelOperation.PackVerification => new(
            "Cancelled · no new P00 pack verification was accepted.", ""),
        GtkWavePanelOperation.CandidateCheck => new(
            "Cancelled · no new waveform candidate preview was accepted; viewer launch remains NotRun.", ""),
        GtkWavePanelOperation.VcdIndex => new(
            "Cancelled · no new VCD index was accepted; viewer launch remains NotRun.", ""),
        GtkWavePanelOperation.LocalVcdIndex => new(
            "Cancelled · no new local VCD index was accepted; viewer launch remains NotRun.", ""),
        GtkWavePanelOperation.SignalRead => new(
            "Cancelled · no new VCD signal page was accepted.", ""),
        GtkWavePanelOperation.NextPage => new(
            "Cancelled · the displayed VCD page remains; no next page was accepted.", ""),
        GtkWavePanelOperation.ViewerHandoff => new(
            "GTKWave handoff cancelled or interrupted · verify the viewer has exited before retrying.", ""),
        _ => new("Cancelled · operation did not complete.", "")
    };

    private static string Name(GtkWavePanelOperation operation) => operation switch
    {
        GtkWavePanelOperation.SessionPreparation => "session preparation",
        GtkWavePanelOperation.WaveformPicker => "waveform picker",
        GtkWavePanelOperation.ManifestPicker => "manifest picker",
        GtkWavePanelOperation.PackVerification => "P00 pack verification",
        GtkWavePanelOperation.CandidateCheck => "candidate check",
        GtkWavePanelOperation.VcdIndex => "VCD index",
        GtkWavePanelOperation.LocalVcdIndex => "local VCD index",
        GtkWavePanelOperation.SignalRead => "VCD signal read",
        GtkWavePanelOperation.NextPage => "VCD next-page read",
        _ => "viewer handoff"
    };
}

internal sealed class GtkWavePanelCancellationState
{
    private CancellationTokenSource? _operation;
    private GtkWavePanelOperation _kind;

    internal void Request(CancellationTokenSource operation, GtkWavePanelOperation kind)
    {
        _operation = operation;
        _kind = kind;
    }

    internal void Invalidate() => _operation = null;

    internal bool TryTakeCompletion(CancellationTokenSource operation, out GtkWavePanelCancellationMessage message)
    {
        if (!ReferenceEquals(_operation, operation))
        {
            message = default;
            return false;
        }

        message = GtkWavePanelCancellationStatus.Completed(_kind);
        _operation = null;
        return true;
    }
}

internal sealed class GtkWavePackSelectionRevision
{
    private long _revision;

    internal long Current => Interlocked.Read(ref _revision);
    internal long Advance() => Interlocked.Increment(ref _revision);
    internal bool IsCurrent(long revision) => revision == Interlocked.Read(ref _revision);
}

internal static class GtkWavePanelCancellationSmoke
{
    internal static int Run(TextWriter output)
    {
        GtkWavePackSelectionRevision packSelection = new GtkWavePackSelectionRevision();
        long capturedPackSelection = packSelection.Current;
        if (!packSelection.IsCurrent(capturedPackSelection) ||
            packSelection.Advance() == capturedPackSelection ||
            packSelection.IsCurrent(capturedPackSelection))
            throw new InvalidOperationException("GTKWave accepted a P00 pack verification after the selected manifest revision changed.");

        foreach (GtkWavePanelOperation kind in Enum.GetValues<GtkWavePanelOperation>())
        {
            using CancellationTokenSource operation = new();
            using CancellationTokenSource unrelated = new();
            GtkWavePanelCancellationState state = new GtkWavePanelCancellationState();
            state.Request(operation, kind);

            if (state.TryTakeCompletion(unrelated, out _))
                throw new InvalidOperationException($"GTKWave cancellation consumed an unrelated operation for {kind}.");
            if (!state.TryTakeCompletion(operation, out GtkWavePanelCancellationMessage completion) ||
                !completion.Main.Contains("Cancelled", StringComparison.OrdinalIgnoreCase) ||
                state.TryTakeCompletion(operation, out _))
                throw new InvalidOperationException($"GTKWave cancellation was not a one-shot operation-bound completion for {kind}.");

            state.Request(operation, kind);
            state.Invalidate();
            if (state.TryTakeCompletion(operation, out _))
                throw new InvalidOperationException($"GTKWave cancellation overwrote invalidation for {kind}.");
        }

        if (!GtkWavePanelCancellationStatus.Completed(GtkWavePanelOperation.RuntimeCheck).Main.Contains("preview remains", StringComparison.Ordinal) ||
            !GtkWavePanelCancellationStatus.Completed(GtkWavePanelOperation.RuntimeCheck).Runtime.Contains("not freshly verified", StringComparison.Ordinal) ||
            !GtkWavePanelCancellationStatus.Completed(GtkWavePanelOperation.NextPage).Main.Contains("displayed VCD page remains", StringComparison.Ordinal) ||
            !GtkWavePanelCancellationStatus.Completed(GtkWavePanelOperation.ViewerHandoff).Main.Contains("verify the viewer has exited", StringComparison.Ordinal))
            throw new InvalidOperationException("GTKWave cancellation status omitted the retained-state or handoff outcome disclosure.");

        if (!GtkWavePanelCancellationStatus.CancelAutomationName.Contains("runtime check", StringComparison.Ordinal) ||
            !GtkWavePanelCancellationStatus.CancelAutomationName.Contains("viewer handoff", StringComparison.Ordinal))
            throw new InvalidOperationException("GTKWave Cancel AutomationName does not describe the panel operation scope.");

        output.WriteLine("GTKWave cancellation completion PASS: eleven operation kinds, one-use binding, invalidation, P00 selection revision guard, retained-state disclosures, and complete Cancel name.");
        return 0;
    }
}
