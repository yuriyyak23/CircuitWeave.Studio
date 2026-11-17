using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>
/// UI identity gate for an already admitted VCD preview. File names are candidates only:
/// duplicates, missing declared digests/sizes or catalog drift forbid exact-artifact actions.
/// Never reparses a manifest, touches the disk or authenticates simulator provenance.
/// </summary>
public static class WaveformArtifactAssociation
{
    public static StudioArtifactInspection? FindUnique(
        IReadOnlyList<StudioArtifactInspection> inspections,
        StudioSignalCatalog? loadedSignals,
        StudioVcdTimeline? timeline)
    {
        if (loadedSignals is null || timeline is null ||
            !loadedSignals.Signals.SequenceEqual(timeline.Catalog.Signals))
            return null;
        StudioArtifactInspection[] candidates = inspections.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.VcdWaveform &&
            string.Equals(Path.GetFileName(a.AbsolutePath), timeline.Catalog.Source,
                StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (candidates.Length != 1) return null;
        StudioArtifactInspection candidate = candidates[0];
        if (!candidate.HasDeclaredDigest || candidate.ActualSize <= 0 ||
            candidate.Artifact.ByteLength != candidate.ActualSize ||
            candidate.ActualSha256 is not { Length: 64 } ||
            !candidate.ActualSha256.All(Uri.IsHexDigit) ||
            !string.Equals(candidate.Artifact.Sha256, candidate.ActualSha256,
                StringComparison.OrdinalIgnoreCase))
            return null;
        return candidate;
    }
}
