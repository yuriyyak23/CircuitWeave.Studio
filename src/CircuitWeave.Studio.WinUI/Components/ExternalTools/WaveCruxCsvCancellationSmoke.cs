using System.Threading;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal enum WaveCruxCsvOperation
{
    Pick,
    Inspect,
    Import,
    Recheck
}

internal static class WaveCruxCsvCancellationStatus
{
    internal const string Requested =
        "Cancellation requested · waiting for the current CSV action to stop.";

    internal static string Completed(WaveCruxCsvOperation operation) => operation switch
    {
        WaveCruxCsvOperation.Pick => "CSV selection cancelled · the previous selection is unchanged.",
        WaveCruxCsvOperation.Inspect => "CSV inspection cancelled · no new byte observation was accepted.",
        WaveCruxCsvOperation.Import => "Candidate import cancelled · no new transaction rows were accepted.",
        WaveCruxCsvOperation.Recheck => "CSV/VCD recheck cancelled · prior candidate rows remain unrefreshed and current bytes are unverified.",
        _ => "CSV action cancelled · no new result was accepted."
    };
}

/// <summary>Associates explicit-cancel completion with exactly one active UI operation.</summary>
internal sealed class WaveCruxCsvCancellationState
{
    private CancellationTokenSource? _explicitlyCancelledOperation;
    private WaveCruxCsvOperation _operation;

    internal void Request(CancellationTokenSource operation, WaveCruxCsvOperation kind)
    {
        _explicitlyCancelledOperation = operation;
        _operation = kind;
    }

    internal void Forget() => _explicitlyCancelledOperation = null;

    internal bool TryTakeCompletion(CancellationTokenSource operation, out string message)
    {
        if (!ReferenceEquals(_explicitlyCancelledOperation, operation))
        {
            message = string.Empty;
            return false;
        }

        _explicitlyCancelledOperation = null;
        message = WaveCruxCsvCancellationStatus.Completed(_operation);
        return true;
    }
}

internal static class WaveCruxCsvCancellationSmoke
{
    internal static int Run(TextWriter output)
    {
        using CancellationTokenSource cancelled = new();
        using CancellationTokenSource unrelated = new();
        WaveCruxCsvCancellationState state = new WaveCruxCsvCancellationState();

        foreach (WaveCruxCsvOperation kind in Enum.GetValues<WaveCruxCsvOperation>())
        {
            state.Request(cancelled, kind);
            bool wrongOperationConsumed = state.TryTakeCompletion(unrelated, out _);
            bool completed = state.TryTakeCompletion(cancelled, out string message);
            bool replayed = state.TryTakeCompletion(cancelled, out _);
            if (wrongOperationConsumed || !completed || replayed ||
                !string.Equals(message, WaveCruxCsvCancellationStatus.Completed(kind), StringComparison.Ordinal))
                throw new InvalidOperationException($"WaveCrux cancellation completion failed for {kind}.");
        }

        state.Request(cancelled, WaveCruxCsvOperation.Recheck);
        state.Forget();
        bool invalidationOverwritten = state.TryTakeCompletion(cancelled, out _);
        if (invalidationOverwritten)
            throw new InvalidOperationException("Selection invalidation allowed a late WaveCrux cancel status.");

        string summary = WaveCruxCsvPanelAutomationNames.ObservationSummary(245);
        string first = WaveCruxCsvPanelAutomationNames.ObservationRow(0, 10, 20, "spi");
        string second = WaveCruxCsvPanelAutomationNames.ObservationRow(1, 20, 30, "i2c");
        string hostile = WaveCruxCsvPanelAutomationNames.ObservationRow(0, 10, 20,
            "spi\n\u202eC:\\secret");
        if (!summary.Contains("245 total", StringComparison.Ordinal) ||
            !summary.Contains("first 100 shown", StringComparison.Ordinal) ||
            !summary.Contains("unqualified", StringComparison.Ordinal) ||
            first == second || hostile.Contains('\n') || hostile.Contains('\u202e') ||
            hostile.Contains("C:\\", StringComparison.Ordinal) || hostile.Length > 180)
            throw new InvalidOperationException("WaveCrux observation accessibility projection is not bounded, distinct and sanitized.");

        output.WriteLine("WaveCrux cancellation completion PASS: four operation kinds, one-use binding, invalidation, and bounded observation names.");
        return 0;
    }
}
