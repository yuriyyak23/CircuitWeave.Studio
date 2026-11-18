namespace CircuitWeave.Studio.UIv2.Qa;

/// <summary>
/// Developer-only assessment of GitHub Actions observations, not a runtime or
/// hardware/evidence status. Callers must supply real job steps and log access.
/// This class does not query CI, read a publication, or launch a process.
/// </summary>
public enum CiQaOutcome { Pass, Fail, NotRun, InfrastructureUnknown }

public sealed record CiQaStep(string Name, string? Conclusion);

public sealed record CiQaReport(CiQaOutcome Overall, CiQaOutcome Build, CiQaOutcome Smoke)
{
    public bool CanClaimPass => Overall == CiQaOutcome.Pass &&
                                Build == CiQaOutcome.Pass &&
                                Smoke == CiQaOutcome.Pass;
}

public static class CiEvidenceGate
{
    // Exact names in .github/workflows/ui-v2-windows.yml (not a new runner).
    public const string BuildStep = "Build UIv2 Release x64";
    public const string SmokeStep = "Pure contract smoke";

    public static CiQaReport Assess(
        string? jobConclusion, IReadOnlyList<CiQaStep>? observedSteps, bool jobLogsReadable)
    {
        if (string.IsNullOrWhiteSpace(jobConclusion) || jobConclusion == "skipped")
            return new(CiQaOutcome.NotRun, CiQaOutcome.NotRun, CiQaOutcome.NotRun);

        // GitHub "failure" with no executed steps/logs is infrastructure/unknown,
        // never evidence that dotnet build or smoke actually failed or passed.
        if (observedSteps is null || observedSteps.Count == 0 || !jobLogsReadable)
            return new(CiQaOutcome.InfrastructureUnknown,
                       CiQaOutcome.InfrastructureUnknown,
                       CiQaOutcome.InfrastructureUnknown);

        CiQaOutcome build = StepResult(observedSteps, BuildStep);
        CiQaOutcome smoke = StepResult(observedSteps, SmokeStep);
        CiQaOutcome overall = jobConclusion switch
        {
            "success" when build == CiQaOutcome.Pass && smoke == CiQaOutcome.Pass
                => CiQaOutcome.Pass,
            "failure" when build == CiQaOutcome.Fail || smoke == CiQaOutcome.Fail
                => CiQaOutcome.Fail,
            _ => CiQaOutcome.InfrastructureUnknown
        };
        return new(overall, build, smoke);
    }

    private static CiQaOutcome StepResult(IReadOnlyList<CiQaStep> steps, string requiredName)
    {
        CiQaStep[] matching = steps
            .Where(s => string.Equals(s.Name, requiredName, StringComparison.Ordinal))
            .Take(2).ToArray();
        if (matching.Length == 0) return CiQaOutcome.NotRun;
        if (matching.Length != 1) return CiQaOutcome.InfrastructureUnknown;
        return matching[0].Conclusion switch
        {
            "success" => CiQaOutcome.Pass,
            "failure" => CiQaOutcome.Fail,
            "skipped" or "cancelled" => CiQaOutcome.NotRun,
            _ => CiQaOutcome.InfrastructureUnknown
        };
    }
}
