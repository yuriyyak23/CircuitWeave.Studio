// SPDX-License-Identifier: GPL-3.0-only
// Explicit offline candidate import; no WaveCrux process or verification authority.
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.Traces.External.WaveCrux;

/// <summary>Connects a selected WaveCrux CSV to actual pinned VCD observations.</summary>
public static class WaveCruxVcdImport
{
    public static async Task<IReadOnlyList<ExternalDecodedTransaction>> ImportAsync(
        PinnedVcdIndex pinned, string csvPath, string csvSha256, string protocolId,
        string mappingSha256, string timingSha256, IReadOnlyList<string> anchorSignalIds,
        ulong startTick, ulong endTick, bool userApproved, CancellationToken token = default)
    {
        if (!userApproved) throw new UnauthorizedAccessException("Explicit CSV import action is required.");
        ArgumentNullException.ThrowIfNull(pinned);
        ArgumentNullException.ThrowIfNull(anchorSignalIds);
        string[] anchors = anchorSignalIds.ToArray();
        if (anchors.Length is < 1 or > 16 || anchors.Any(string.IsNullOrWhiteSpace) ||
            anchors.Distinct(StringComparer.Ordinal).Count() != anchors.Length)
            throw new InvalidDataException("Select 1–16 distinct exact VCD signal names.");
        VcdTimelineIndex index = pinned.Index;
        if (index.Timescale is null || startTick > endTick || endTick > index.LastTimestamp)
            throw new InvalidDataException("A known VCD timescale and valid tick range are required.");
        await PinnedVcdSummary.RequireCurrentAsync(pinned.Path, pinned.Sha256, token);
        List<ExternalWaveformTransition> samples = new List<ExternalWaveformTransition>();
        VcdIndexedReader reader = new VcdIndexedReader();
        foreach (string? signal in anchors)
        {
            VcdRangeCursor? cursor = null;
            do
            {
                token.ThrowIfCancellationRequested();
                StudioLoadResult<VcdRangePage> page = await reader.ReadRangeAsync(index, startTick, endTick, signal,
                    1024, cursor, token);
                if (page.Value is null) throw new InvalidDataException(page.Error ?? "VCD query failed.");
                if (page.Value.Transitions.Count > WaveCruxCsvFileDecoder.MaxAnchorSamples - samples.Count)
                    throw new InvalidDataException("Selected VCD observations exceed the import budget.");
                foreach (StudioVcdTransition transition in page.Value.Transitions)
                    samples.Add(new(transition.HierarchicalName, transition.Timestamp, transition.Value));
                cursor = page.Value.NextCursor;
            } while (cursor is not null);
        }
        await PinnedVcdSummary.RequireCurrentAsync(pinned.Path, pinned.Sha256, token);
        Guid session = Guid.NewGuid();
        WaveCruxCsvPermit permit = new WaveCruxCsvPermit(session, csvSha256, pinned.Sha256, protocolId,
            mappingSha256, timingSha256, index.Timescale.FemtosecondsPerTick, anchors);
        WaveCruxBoundWaveform waveform = new WaveCruxBoundWaveform(pinned.Sha256, mappingSha256, timingSha256,
            index.Timescale.FemtosecondsPerTick, index.LastTimestamp, samples);
        ExternalBusDecodeRequest request = new ExternalBusDecodeRequest(pinned.Sha256, protocolId, mappingSha256,
            timingSha256, startTick, endTick);
        IReadOnlyList<ExternalDecodedTransaction> observations = await new WaveCruxCsvFileDecoder(csvPath, permit, waveform, session)
            .DecodeAsync(request, token);
        await WaveCruxCsvFileDecoder.RequireCurrentAsync(csvPath, csvSha256, token);
        await PinnedVcdSummary.RequireCurrentAsync(pinned.Path, pinned.Sha256, token);
        return observations;
    }
}
