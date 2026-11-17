// SPDX-License-Identifier: GPL-3.0-only
// Offline, read-only import of WaveCrux's *exported* transaction table.
// No TCP, process launch, waveform decoding, evidence or verification authority.
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Traces.External;

namespace CircuitWeave.Studio.Traces.External.WaveCrux;

/// <summary>
/// Host-issued, one-import capability. The CSV itself contains none of these identities:
/// obtain them from the approved immutable waveform snapshot, not from CSV text.
/// </summary>
/// <summary>
/// A single-use host-granted capability. This is deliberately a non-cloneable
/// reference type: a new decoder sharing the same grant cannot replay it.
/// The host owns issuance, session revocation and snapshot provenance.
/// </summary>
public sealed class WaveCruxCsvPermit
{
    private int _consumed;

    public WaveCruxCsvPermit(
        Guid sessionId, string reportSha256, string waveformSha256,
        string protocolId, string signalMappingDigest, string timingContractDigest,
        ulong femtosecondsPerTick, IReadOnlyList<string> anchorSignalIds)
    {
        ArgumentNullException.ThrowIfNull(anchorSignalIds);
        SessionId = sessionId;
        ReportSha256 = reportSha256;
        WaveformSha256 = waveformSha256;
        ProtocolId = protocolId;
        SignalMappingDigest = signalMappingDigest;
        TimingContractDigest = timingContractDigest;
        FemtosecondsPerTick = femtosecondsPerTick;
        // A caller's mutable list cannot rewrite the already-issued capability.
        AnchorSignalIds = Array.AsReadOnly(anchorSignalIds.ToArray());
    }

    public Guid SessionId { get; }
    public string ReportSha256 { get; }
    public string WaveformSha256 { get; }
    public string ProtocolId { get; }
    public string SignalMappingDigest { get; }
    public string TimingContractDigest { get; }
    public ulong FemtosecondsPerTick { get; }
    public IReadOnlyList<string> AnchorSignalIds { get; }

    internal bool TryConsume() => Interlocked.CompareExchange(ref _consumed, 1, 0) == 0;
}

/// <summary>
/// Normalized source observations supplied by Studio's existing reader, not by WaveCrux CSV.
/// The timescale is exact; no baud, clock edge or byte order is inferred here.
/// </summary>
public sealed record WaveCruxBoundWaveform(
    string WaveformSha256,
    string SignalMappingDigest,
    string TimingContractDigest,
    ulong FemtosecondsPerTick,
    ulong LastTick,
    IReadOnlyList<ExternalWaveformTransition> Transitions);

public sealed record WaveCruxCsvObservation(string AbsolutePath, string Sha256, int Size);

/// <summary>
/// One-shot file-handoff backend. The host must create the permit only after explicit
/// user file selection; no project metadata is an authorization to invoke this type.
/// </summary>
public sealed class WaveCruxCsvFileDecoder : IExternalBusTransactionDecoder
{
    public const int MaxReportBytes = 1024 * 1024;
    public const int MaxAnchorSamples = 8192;
    public const int MaxTotalFourStateChars = 4 * 1024 * 1024;

    private readonly string _selectedLocalPath;
    private readonly WaveCruxCsvPermit _permit;
    private readonly WaveCruxBoundWaveform _waveform;
    private readonly Guid _activeSessionId;

    public WaveCruxCsvFileDecoder(
        string selectedLocalPath, WaveCruxCsvPermit permit,
        WaveCruxBoundWaveform waveform, Guid activeSessionId)
    {
        ArgumentNullException.ThrowIfNull(selectedLocalPath);
        ArgumentNullException.ThrowIfNull(permit);
        ArgumentNullException.ThrowIfNull(waveform);
        _selectedLocalPath = selectedLocalPath;
        _permit = permit; // Non-cloneable permit itself snapshots its signal ID list.
        _waveform = waveform with { Transitions = waveform.Transitions?.ToArray()
            ?? throw new ArgumentException("Missing normalized samples.", nameof(waveform)) };
        _activeSessionId = activeSessionId;
    }

    public async Task<IReadOnlyList<ExternalDecodedTransaction>> DecodeAsync(
        ExternalBusDecodeRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_permit.TryConsume())
            throw new InvalidDataException("A file handoff permit cannot be replayed.");
        ArgumentNullException.ThrowIfNull(request);
        ValidateBinding(request);

        // Only locally selected regular files are eligible. URI/network strings,
        // UNC shares, device paths, and reparse/symlink components are refused.
        byte[] bytes = await ReadCheckedBytesAsync(_selectedLocalPath, _permit.ReportSha256, cancellationToken);
        IReadOnlyList<WaveCruxCsvRow> rows = WaveCruxCsvReader.Read(bytes);
        string expectedName = DecoderName(_permit.ProtocolId);
        HashSet<ulong> anchors = new HashSet<ulong>();
        HashSet<string> mappedIds = new HashSet<string>(_permit.AnchorSignalIds, StringComparer.Ordinal);
        HashSet<string> observedMappedIds = new HashSet<string>(StringComparer.Ordinal);
        long totalFourStateChars = 0;
        foreach (ExternalWaveformTransition? sample in _waveform.Transitions)
        {
            if (sample is null || string.IsNullOrWhiteSpace(sample.SignalId) ||
                string.IsNullOrEmpty(sample.FourStateValue) ||
                sample.FourStateValue.Length > 65536 ||
                sample.FourStateValue.Any(v => v is not ('0' or '1' or 'X' or 'Z' or 'x' or 'z')) ||
                sample.Tick > _waveform.LastTick)
                throw new InvalidDataException("Invalid normalized signal observation.");
            totalFourStateChars += sample.FourStateValue.Length;
            if (totalFourStateChars > MaxTotalFourStateChars)
                throw new InvalidDataException("Normalized signal value budget exceeded.");
            if (mappedIds.Contains(sample.SignalId))
            {
                anchors.Add(sample.Tick);
                observedMappedIds.Add(sample.SignalId);
            }
        }
        if (anchors.Count == 0 || observedMappedIds.Count != mappedIds.Count)
            throw new InvalidDataException("Missing mapped signal observations or real waveform anchors.");
        List<ExternalDecodedTransaction> result = new List<ExternalDecodedTransaction>(rows.Count);
        HashSet<int> rowIds = new HashSet<int>();
        foreach (WaveCruxCsvRow row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (row.Decoder != expectedName || !rowIds.Add(row.RowNumber) ||
                row.Start > row.End || row.Start < request.StartTick ||
                row.End > request.EndTick || row.End > _waveform.LastTick ||
                !anchors.Contains(row.Start) || !anchors.Contains(row.End))
                throw new InvalidDataException(
                    "CSV protocol, row identity, time range or waveform anchors mismatch.");

            string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                _permit.ReportSha256.ToLowerInvariant() + "\n" + row.RawLine))).ToLowerInvariant();
            result.Add(new ExternalDecodedTransaction(row.Start, row.End,
                _permit.ProtocolId, row.Label, digest)
            { DecoderReportedError = row.Error, ReportedFields = row.Fields });
        }
        return result.AsReadOnly();
    }

    /// <summary>Recheck the selected report bytes without parsing or executing a viewer.</summary>
    public static async Task RequireCurrentAsync(string path, string expectedSha256, CancellationToken token = default)
    {
        _ = await ReadCheckedBytesAsync(path, expectedSha256, token);
    }

    /// <summary>Observe bounded bytes only; this is not an import permit or publisher authentication.</summary>
    public static async Task<WaveCruxCsvObservation> InspectAsync(string selectedPath, CancellationToken token = default)
    {
        string path = ValidateLocalPath(selectedPath);
        byte[] bytes = await ReadBytesAsync(path, token);
        return new(path, Convert.ToHexString(SHA256.HashData(bytes)), bytes.Length);
    }

    private static async Task<byte[]> ReadCheckedBytesAsync(string selectedPath, string expectedSha256, CancellationToken cancellationToken)
    {
        if (!Digest(expectedSha256)) throw new InvalidDataException("A report SHA-256 is required.");
        string path = ValidateLocalPath(selectedPath);
        byte[] bytes = await ReadBytesAsync(path, cancellationToken);
        byte[] actualHash = SHA256.HashData(bytes);
        if (!CryptographicOperations.FixedTimeEquals(actualHash, Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("Selected CSV bytes differ from the approved digest.");
        return bytes;
    }

    private static async Task<byte[]> ReadBytesAsync(string path, CancellationToken cancellationToken)
    {
        FileInfo metadata = new FileInfo(path);
        // Empty inputs and most named pipes/devices have zero logical length.
        // This is only a preflight, not an OS-level regular-file/TOCTOU proof.
        if (!metadata.Exists || metadata.Length is <= 0 or > MaxReportBytes)
            throw new InvalidDataException("CSV absent, empty, non-regular or larger than 1 MiB.");
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] bytes = new byte[MaxReportBytes + 1];
        int count = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int n = await stream.ReadAsync(bytes.AsMemory(count, bytes.Length - count),
                cancellationToken).ConfigureAwait(false);
            if (n == 0) break;
            count += n;
            if (count > MaxReportBytes)
                throw new InvalidDataException("CSV grew beyond 1 MiB while reading.");
        }
        return bytes.AsSpan(0, count).ToArray();
    }

    private void ValidateBinding(ExternalBusDecodeRequest request)
    {
        if (_permit.SessionId == Guid.Empty || _activeSessionId != _permit.SessionId ||
            !Digest(_permit.ReportSha256) || !Digest(_permit.WaveformSha256) ||
            !Digest(_permit.SignalMappingDigest) || !Digest(_permit.TimingContractDigest) ||
            !Digest(_waveform.WaveformSha256) || !Digest(_waveform.SignalMappingDigest) ||
            !Digest(_waveform.TimingContractDigest) ||
            _permit.FemtosecondsPerTick == 0 ||
            _permit.FemtosecondsPerTick != _waveform.FemtosecondsPerTick ||
            !SameDigest(request.WaveformSha256, _permit.WaveformSha256) ||
            !SameDigest(_waveform.WaveformSha256, _permit.WaveformSha256) ||
            !SameDigest(request.SignalMappingDigest, _permit.SignalMappingDigest) ||
            !SameDigest(_waveform.SignalMappingDigest, _permit.SignalMappingDigest) ||
            !SameDigest(request.TimingContractDigest, _permit.TimingContractDigest) ||
            !SameDigest(_waveform.TimingContractDigest, _permit.TimingContractDigest) ||
            request.ProtocolId != _permit.ProtocolId || request.StartTick > request.EndTick ||
            request.EndTick > _waveform.LastTick ||
            _permit.AnchorSignalIds.Count is < 1 or > 64 ||
            _permit.AnchorSignalIds.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 512) ||
            _permit.AnchorSignalIds.Distinct(StringComparer.Ordinal).Count() !=
                _permit.AnchorSignalIds.Count ||
            _waveform.Transitions.Count is < 1 or > MaxAnchorSamples)
            throw new InvalidDataException("File handoff identity, session or timebase mismatch.");
        _ = DecoderName(_permit.ProtocolId); // Unknown protocol fails closed.
    }

    private static bool Digest(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    private static bool SameDigest(string? a, string? b) =>
        Digest(a) && Digest(b) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string DecoderName(string id) => id switch
    {
        "spi" => "SPI",
        "i2c" => "I²C",
        "uart" => "UART",
        "axi4-lite" => "AXI4-Lite",
        "apb" => "APB",
        _ => throw new InvalidDataException("Unsupported WaveCrux built-in bus protocol.")
    };

    /// <summary>Validate the selected path before opening or monitoring it.</summary>
    public static string ValidateLocalPath(string selectedPath)
    {
        if (string.IsNullOrWhiteSpace(selectedPath) ||
            selectedPath.Contains("://", StringComparison.Ordinal) ||
            selectedPath.StartsWith(@"\\", StringComparison.Ordinal) ||
            selectedPath.StartsWith("//", StringComparison.Ordinal) ||
            !Path.IsPathFullyQualified(selectedPath))
            throw new InvalidDataException("Explicit absolute local CSV file path required.");
        // Refuse Windows NTFS alternate-data-stream syntax before handing it
        // to Path.GetFullPath / FileStream.
        if (OperatingSystem.IsWindows() &&
            (selectedPath.Length < 3 || selectedPath[1] != ':' ||
             selectedPath.AsSpan(2).Contains(':')))
            throw new InvalidDataException("Windows alternate data stream/device path refused.");
        string path = Path.GetFullPath(selectedPath);
        if (!string.Equals(path, selectedPath, StringComparison.Ordinal) ||
            (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network))
            throw new InvalidDataException("CSV path must be canonical and local.");
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only explicitly selected CSV exports are accepted.");
        for (DirectoryInfo? current = new FileInfo(path).Directory; current is not null;
             current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Reparse/symlink directory refused.");
        FileInfo info = new FileInfo(path);
        if (info.Exists && (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Reparse/symlink file refused.");
        return path;
    }
}
