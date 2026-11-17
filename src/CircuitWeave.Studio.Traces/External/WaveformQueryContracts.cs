// Native waveform backend contract for wellen IPC, without replacing the bounded VCD reader.
// Waveform data is untrusted presentation content, never verification evidence.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.Traces.External;

/// <summary>Selection restricted to an immutable, caller-pinned artifact and exact signal names.</summary>
public sealed record ExternalWaveformQuery(string WaveformSha256,
    IReadOnlyList<string> SignalIds, ulong StartTick, ulong EndTick,
    int MaximumTransitions, string? SourceCatalogDigest);

/// <summary>Raw four-state transition; a non-four-state value is refused, never coerced.</summary>
public sealed record ExternalWaveformTransition(string SignalId, ulong Tick,
    string FourStateValue);

/// <summary>Exact external tick scale; factor and unit are untrusted metadata, not inferred time.</summary>
public sealed record ExternalWaveformTimebase(uint Factor, string Unit);

/// <summary>Non-authoritative waveform projection. Null cursor means no continuation was issued.</summary>
public sealed record ExternalWaveformPage(IReadOnlyList<ExternalWaveformTransition> Transitions,
    string? ContinuationToken, string? ReaderVersion,
    ExternalWaveformTimebase? Timebase = null);

/// <summary>A separately approved transport for lazy VCD/FST/GHW signal/tick queries.</summary>
public interface IExternalWaveformQueryBackend
{
    Task<ExternalWaveformPage> QueryAsync(ExternalWaveformQuery request,
        CancellationToken cancellationToken);
}
