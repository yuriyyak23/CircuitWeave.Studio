using System.Globalization;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Traces.TraceComparison;

/// <summary>Local, unqualified observation category. None does NOT mean equivalence passed.</summary>
public enum StudioTraceDifferenceKind
{
    None,
    InvalidSource,
    InvalidEvent,
    EventLimitExceeded,
    DuplicateSequence,
    ReorderedEvent,
    OutOfDomainContext,
    MissingGoldenEvent,
    MissingRtlEvent,
    EventCountMismatch,
    ContextMismatch,
    CycleMismatch,
    SlotMismatch,
    PcMismatch,
    InstructionMismatch,
    RegisterMismatch,
    MemoryMismatch,
    TrapMismatch
}

/// <summary>Explicit local SMT domain. Default matches the v1 transport's 0..1023 contexts.</summary>
public sealed record StudioTraceAlignmentOptions(int ContextCount = 1024);

/// <summary>
/// A diagnostic, NEVER an independently qualified verification verdict.
/// Indices refer to the original ordered input lists; no strings are normalized.
/// </summary>
public sealed record StudioTraceDiagnostic(
    StudioEvidenceStatus Status,
    StudioTraceDifferenceKind Kind,
    long? FirstMismatchSequence,
    int? GoldenIndex,
    int? RtlIndex,
    string Message)
{
    public bool HasDifference => Kind != StudioTraceDifferenceKind.None;
}

/// <summary>
/// Strict merge alignment by explicit sequence and SMT context; cycle and slot are
/// compared when present, without stuttering or inferred clock equivalence.
/// Input orders are not sorted or repaired: duplicate/reordered events are diagnostics.
/// </summary>
public sealed class StudioCandidateTraceAligner
{
    private const int MaxEvents = 100_000;

    public StudioTraceDiagnostic Align(
        StudioRetireTraceDocument golden,
        StudioRetireTraceDocument rtl,
        StudioTraceAlignmentOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(golden);
        ArgumentNullException.ThrowIfNull(rtl);
        if (golden.SchemaVersion != StudioCandidateRetireTraceReader.Schema ||
            rtl.SchemaVersion != StudioCandidateRetireTraceReader.Schema ||
            golden.SourceKind != "golden" || rtl.SourceKind != "rtl" ||
            golden.Disposition != "candidateUnqualified" ||
            rtl.Disposition != "candidateUnqualified")
            return Issue(StudioTraceDifferenceKind.InvalidSource, null, null, null,
                "Trace sources must be explicit golden/rtl candidateUnqualified v1 data.");
        // EvidenceDigest is deliberately not consumed as a verification authority.
        return Align(golden.Events, rtl.Events, options, cancellationToken);
    }

    public StudioTraceDiagnostic Align(
        IReadOnlyList<StudioRetireEvent> golden,
        IReadOnlyList<StudioRetireEvent> rtl,
        StudioTraceAlignmentOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(golden);
        ArgumentNullException.ThrowIfNull(rtl);
        int count = (options ?? new StudioTraceAlignmentOptions()).ContextCount;
        if (count is < 1 or > 1024)
            throw new ArgumentOutOfRangeException(nameof(options), "ContextCount must be 1..1024.");
        if (golden.Count > MaxEvents || rtl.Count > MaxEvents)
            return Issue(StudioTraceDifferenceKind.EventLimitExceeded, null, null, null,
                "Candidate trace exceeds 100,000 events.");

        StudioTraceDiagnostic? invalidGolden = Validate(golden, count, true, cancellationToken);
        if (invalidGolden is not null) return invalidGolden;
        StudioTraceDiagnostic? invalidRtl = Validate(rtl, count, false, cancellationToken);
        if (invalidRtl is not null) return invalidRtl;

        int gi = 0, ri = 0;
        while (gi < golden.Count && ri < rtl.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StudioRetireEvent g = golden[gi];
            StudioRetireEvent r = rtl[ri];

            if (g.Sequence < r.Sequence)
                return Issue(StudioTraceDifferenceKind.MissingRtlEvent, g.Sequence, gi, ri,
                    "RTL candidate is missing the Golden sequence event.");
            if (g.Sequence > r.Sequence)
                return Issue(StudioTraceDifferenceKind.MissingGoldenEvent, r.Sequence, gi, ri,
                    "Golden candidate is missing the RTL sequence event.");
            if (g.ContextId != r.ContextId)
                return Difference(StudioTraceDifferenceKind.ContextMismatch, g, gi, ri,
                    "Sequence matches but SMT context differs.");
            if (g.Cycle != r.Cycle)
                return Difference(StudioTraceDifferenceKind.CycleMismatch, g, gi, ri,
                    "Cycle differs (including present versus absent); no stuttering inferred.");
            if (!StringEquals(g.SlotClass, r.SlotClass))
                return Difference(StudioTraceDifferenceKind.SlotMismatch, g, gi, ri,
                    "Slot class differs.");
            if (!StringEquals(g.Pc, r.Pc))
                return Difference(StudioTraceDifferenceKind.PcMismatch, g, gi, ri,
                    "64-bit PC differs.");
            if (!StringEquals(g.Instruction, r.Instruction))
                return Difference(StudioTraceDifferenceKind.InstructionMismatch, g, gi, ri,
                    "64-bit instruction differs.");
            if (!StringEquals(g.RegisterWrite, r.RegisterWrite))
                return Difference(StudioTraceDifferenceKind.RegisterMismatch, g, gi, ri,
                    "Register write differs.");
            if (!StringEquals(g.MemoryEffects, r.MemoryEffects))
                return Difference(StudioTraceDifferenceKind.MemoryMismatch, g, gi, ri,
                    "Memory effect differs.");
            if (!StringEquals(g.Trap, r.Trap))
                return Difference(StudioTraceDifferenceKind.TrapMismatch, g, gi, ri,
                    "Trap differs.");
            gi++;
            ri++;
        }

        if (gi != golden.Count || ri != rtl.Count)
        {
            long sequence = gi < golden.Count ? golden[gi].Sequence : rtl[ri].Sequence;
            return Issue(StudioTraceDifferenceKind.EventCountMismatch, sequence, gi, ri,
                "Candidate trace event counts differ; trailing event has no counterpart.");
        }
        return Issue(StudioTraceDifferenceKind.None, null, null, null,
            "Candidate retire observations match locally; independent equivalence NOT RUN.");
    }

    private static StudioTraceDiagnostic? Validate(
        IReadOnlyList<StudioRetireEvent> events, int contextCount,
        bool isGolden, CancellationToken cancellationToken)
    {
        long previous = -1;
        for (int i = 0; i < events.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StudioRetireEvent? ev = events[i];
            int? gi = isGolden ? i : (int?)null;
            int? ri = isGolden ? (int?)null : i;
            if (ev is null || ev.Sequence < 0 || ev.Cycle is < 0 ||
                !IsCanonicalUnsigned64(ev.Pc) || !IsCanonicalUnsigned64(ev.Instruction) ||
                ev.SlotClass is null || ev.RegisterWrite is null ||
                ev.MemoryEffects is null || ev.Trap is null ||
                ev.SlotClass.Length > 4096 || ev.RegisterWrite.Length > 4096 ||
                ev.MemoryEffects.Length > 4096 || ev.Trap.Length > 4096)
                return Issue(StudioTraceDifferenceKind.InvalidEvent, ev?.Sequence, gi, ri,
                    "Malformed candidate event in " + (isGolden ? "Golden" : "RTL") + " trace.");
            if (ev.Sequence <= previous)
                return Issue(ev.Sequence == previous
                    ? StudioTraceDifferenceKind.DuplicateSequence
                    : StudioTraceDifferenceKind.ReorderedEvent, ev.Sequence, gi, ri,
                    "Candidate sequence is duplicate or reordered.");
            if (ev.ContextId < 0 || ev.ContextId >= contextCount)
                return Issue(StudioTraceDifferenceKind.OutOfDomainContext, ev.Sequence, gi, ri,
                    "SMT context is outside the explicitly configured domain.");
            previous = ev.Sequence;
        }
        return null;
    }

    /// <summary>
    /// Direct callers can bypass the JSONL reader. Accept only the reader's
    /// canonical, lossless unsigned-64 representation instead of reporting a
    /// spurious local match for arbitrary or truncated PC/instruction strings.
    /// No comparison-time normalization or X/Z coercion is performed.
    /// </summary>
    private static bool IsCanonicalUnsigned64(string? value)
    {
        if (value is null || value.Length is < 3 or > 18 ||
            !value.StartsWith("0x", StringComparison.Ordinal) ||
            !ulong.TryParse(value.AsSpan(2), NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out ulong number))
            return false;
        return value.Equals("0x" + number.ToString("x", CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    private static bool StringEquals(string? a, string? b) =>
        string.Equals(a, b, StringComparison.Ordinal);

    private static StudioTraceDiagnostic Difference(
        StudioTraceDifferenceKind kind, StudioRetireEvent ev, int gi, int ri, string reason) =>
        Issue(kind, ev.Sequence, gi, ri, reason);

    private static StudioTraceDiagnostic Issue(
        StudioTraceDifferenceKind kind, long? sequence, int? gi, int? ri, string reason) =>
        new(StudioEvidenceStatus.NotRun, kind, sequence, gi, ri,
            "LOCAL CANDIDATE DIAGNOSTIC / NOT RUN: " + reason);
}
