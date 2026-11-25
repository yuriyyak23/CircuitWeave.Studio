namespace CircuitWeave.Studio.UIv2.Tooling;

/// <summary>Serializes source-stage external actions within one RTL workspace.</summary>
internal static class RtlToolActionConcurrencyPolicy
{
    public static bool IsBusy(bool veribleLintRunning, bool veribleFormatRunning,
        bool iverilogRunning) => veribleLintRunning || veribleFormatRunning || iverilogRunning;

    public static string? ReadinessReason(bool toolsLoading, bool anyActionBusy) =>
        toolsLoading ? "Tool profile is updating."
        : anyActionBusy ? "RTL actions are serialized while an action is running."
        : null;
}
