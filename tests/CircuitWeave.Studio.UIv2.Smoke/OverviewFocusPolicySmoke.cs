using CircuitWeave.Studio.UIv2.Pages;

/// <summary>Test-only bounded focus retry decisions; no WinUI focus is invoked here.</summary>
internal static class OverviewFocusPolicySmoke
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string name)
        {
            checks++;
            if (!value) throw new InvalidOperationException("Overview focus smoke: " + name);
        }

        Check(OverviewFocusPolicy.InputGenerationIsUnchanged(true, false, 4, 4),
            "focus may proceed when input observation began before scheduling and stayed current");
        Check(!OverviewFocusPolicy.InputGenerationIsUnchanged(false, false, 4, 4) &&
              !OverviewFocusPolicy.InputGenerationIsUnchanged(true, true, 4, 4) &&
              !OverviewFocusPolicy.InputGenerationIsUnchanged(true, false, -1, 4) &&
              !OverviewFocusPolicy.InputGenerationIsUnchanged(true, false, 4, 5),
            "late listener attachment, lost observation, missing baseline or intervening input fail closed");

        Check(OverviewFocusPolicy.CanAttempt(true, true, true, true, true, 0),
            "selected active page may make its first unclaimed focus request");
        Check(OverviewFocusPolicy.CanAttempt(true, true, true, true, true,
                OverviewFocusPolicy.MaxAttempts - 1),
            "the final bounded attempt remains eligible");
        Check(!OverviewFocusPolicy.CanAttempt(false, true, true, true, true, 0),
            "inactive page cannot claim focus");
        Check(!OverviewFocusPolicy.CanAttempt(true, false, true, true, true, 0),
            "inactive window cannot claim focus");
        Check(!OverviewFocusPolicy.CanAttempt(true, true, false, true, true, 0),
            "obsolete request cannot claim focus");
        Check(!OverviewFocusPolicy.CanAttempt(true, true, true, false, true, 0),
            "later user input cancels pending focus");
        Check(!OverviewFocusPolicy.CanAttempt(true, true, true, true, false, 0),
            "an interactive control owning focus blocks the attempt");
        Check(!OverviewFocusPolicy.CanAttempt(true, true, true, true, true,
                OverviewFocusPolicy.MaxAttempts),
            "attempt count is strictly bounded");
        Check(!OverviewFocusPolicy.CanAttempt(true, true, true, true, true, -1),
            "negative attempt counts are rejected");
        Check(OverviewFocusPolicy.ShouldRetry(false, true, true, true, true, true, 1),
            "unclaimed focus may retry once while request and input remain current");
        Check(!OverviewFocusPolicy.ShouldRetry(true, true, true, true, true, true, 1) &&
              !OverviewFocusPolicy.ShouldRetry(false, true, true, false, true, true, 1) &&
              !OverviewFocusPolicy.ShouldRetry(false, true, true, true, false, true, 1) &&
              !OverviewFocusPolicy.ShouldRetry(false, true, true, true, true, false, 1) &&
              !OverviewFocusPolicy.ShouldRetry(false, true, true, true, true, true,
                  OverviewFocusPolicy.MaxAttempts),
            "confirmed focus, stale request, new input, claimed focus, or max attempts prohibit retry");
        Check(OverviewFocusPolicy.ShouldRetryTargetReadiness(true, true, true, true, 1),
            "a missing target may retry once after XamlRoot becomes available");
        Check(!OverviewFocusPolicy.ShouldRetryTargetReadiness(false, true, true, true, 1) &&
              !OverviewFocusPolicy.ShouldRetryTargetReadiness(true, false, true, true, 1) &&
              !OverviewFocusPolicy.ShouldRetryTargetReadiness(true, true, false, true, 1) &&
              !OverviewFocusPolicy.ShouldRetryTargetReadiness(true, true, true, false, 1) &&
              !OverviewFocusPolicy.ShouldRetryTargetReadiness(true, true, true, true,
                  OverviewFocusPolicy.MaxAttempts),
            "target-readiness retry respects route, window, generation, input and attempt bounds");

        return checks;
    }
}
