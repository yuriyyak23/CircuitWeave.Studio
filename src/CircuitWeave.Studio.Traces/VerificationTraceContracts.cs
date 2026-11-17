using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Traces;

public sealed record StudioRetireEvent(
    long Sequence, long? Cycle, int ContextId, string Pc,
    string Instruction, string? SlotClass, string? RegisterWrite,
    string? MemoryEffects, string? Trap);
public sealed record StudioTraceComparison(
    StudioEvidenceStatus Status, long? FirstMismatchSequence,
    string? Reason, string? GoldenDigest, string? RtlDigest);

public interface IRetireTraceReader
{
    Task<StudioLoadResult<IReadOnlyList<StudioRetireEvent>>> ReadAsync(
        string artifactPath, CancellationToken cancellationToken = default);
}

public interface ITraceComparisonPresenter
{
    StudioTraceComparison Describe(
        IReadOnlyList<StudioRetireEvent> golden,
        IReadOnlyList<StudioRetireEvent> rtl,
        string? VerificationEvidenceDigest);
}

/// <summary>
/// UI trace comparison must not serve as the independent proof authority.
/// </summary>
public sealed class UnverifiedTracePresenter : ITraceComparisonPresenter
{
    public StudioTraceComparison Describe(
        IReadOnlyList<StudioRetireEvent> golden,
        IReadOnlyList<StudioRetireEvent> rtl,
        string? VerificationEvidenceDigest) =>
        new(StudioEvidenceStatus.NotRun, null,
            "Use the independent CircuitWeave verification ladder. Studio only renders supplied evidence.",
            null, null);
}
