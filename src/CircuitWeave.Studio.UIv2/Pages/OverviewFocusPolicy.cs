namespace CircuitWeave.Studio.UIv2.Pages;

/// <summary>Small bounded-focus contract; focus is never retried after input or another control taking focus.</summary>
internal static class OverviewFocusPolicy
{
    internal const int MaxAttempts = 2;

    internal static bool InputGenerationIsUnchanged(bool observationEstablishedAtRequest,
        bool observationLost, long baseline, long current) =>
        observationEstablishedAtRequest && !observationLost && baseline >= 0 && baseline == current;

    internal static bool CanAttempt(bool isSelected, bool isWindowActive, bool requestIsCurrent,
        bool inputUnchanged, bool focusIsUnclaimed, int attempt) =>
        isSelected && isWindowActive && requestIsCurrent && inputUnchanged && focusIsUnclaimed &&
        attempt >= 0 && attempt < MaxAttempts;

    internal static bool ShouldRetry(bool focusConfirmed, bool isSelected, bool isWindowActive,
        bool requestIsCurrent, bool inputUnchanged, bool focusIsUnclaimed, int nextAttempt) =>
        !focusConfirmed && CanAttempt(isSelected, isWindowActive, requestIsCurrent,
            inputUnchanged, focusIsUnclaimed, nextAttempt);

    internal static bool ShouldRetryTargetReadiness(bool isSelected, bool isWindowActive,
        bool requestIsCurrent, bool inputUnchanged, int nextAttempt) =>
        CanAttempt(isSelected, isWindowActive, requestIsCurrent,
            inputUnchanged, focusIsUnclaimed: true, nextAttempt);
}
