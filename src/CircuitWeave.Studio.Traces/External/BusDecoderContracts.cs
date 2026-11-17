// WaveCrux/custom bus transaction decoder observations over explicit signal/timing mappings.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.Traces.External;

/// <summary>Protocol decoder input with explicit clock/reset/encoding mapping.</summary>
public sealed record ExternalBusDecodeRequest(string WaveformSha256, string ProtocolId,
    string SignalMappingDigest, string TimingContractDigest, ulong StartTick, ulong EndTick);

/// <summary>Transaction selected from a waveform, not a hardware semantic verdict.</summary>
public sealed record ExternalDecodedTransaction(ulong StartTick, ulong EndTick,
    string ProtocolId, string TransactionKind, string PayloadDigest)
{
    /// <summary>Raw decoder's error marker only; never a verification/proof status.</summary>
    public bool DecoderReportedError { get; init; }
    /// <summary>Untrusted report-supplied fields; no decoding or semantic authority is implied.</summary>
    public IReadOnlyDictionary<string, string> ReportedFields { get; init; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>());
}

/// <summary>Future WaveCrux/custom protocol decode adapter with independent clock/timebase policy.</summary>
public interface IExternalBusTransactionDecoder
{
    Task<IReadOnlyList<ExternalDecodedTransaction>> DecodeAsync(ExternalBusDecodeRequest request,
        CancellationToken cancellationToken);
}
