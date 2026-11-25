using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Source;

internal enum BridgeHwirDigestState
{
    NotPublished,
    Unmapped,
    Ambiguous,
    InvalidArtifact,
    Stale,
    DigestMatch,
    DigestMismatch
}

internal sealed record BridgeHwirDigestComparison(
    BridgeHwirDigestState State,
    string? ArtifactId,
    string? BridgeSha256,
    string? ArtifactSha256,
    string Detail);

/// <summary>
/// Cross-checks a producer-reported HardwareBridge HWIR digest against the unique
/// manifest-bound HWIR artifact. A byte digest match is not source lineage,
/// semantic equivalence, compiler admission, or hardware evidence.
/// </summary>
internal static class BridgeHwirDigestProjection
{
    public static BridgeHwirDigestComparison Build(StudioWorkspaceSession? session, bool stale)
    {
        if (stale)
            return new(BridgeHwirDigestState.Stale, null, null, null,
                "Stale accepted snapshot; provenance comparison is hidden until revalidation.");
        if (session?.BridgeProvenance is not { } bridge)
            return new(BridgeHwirDigestState.NotPublished, null, null, null,
                "No HardwareBridge provenance was published in this accepted snapshot.");

        StudioArtifactInspection[] artifacts = session.Artifacts
            .Where(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr)
            .Take(2)
            .ToArray();
        if (artifacts.Length == 0)
            return new(BridgeHwirDigestState.Unmapped, null, bridge.HwirSha256, null,
                "No manifest-bound HWIR artifact is available for an exact digest comparison.");
        if (artifacts.Length != 1)
            return new(BridgeHwirDigestState.Ambiguous, null, bridge.HwirSha256, null,
                "Multiple manifest-bound HWIR artifacts exist; the Bridge digest is not assigned to one.");

        StudioArtifactInspection artifact = artifacts[0];
        if (session.Artifacts.Count(a =>
                string.Equals(a.Artifact.Id, artifact.Artifact.Id, StringComparison.Ordinal)) != 1)
            return new(BridgeHwirDigestState.Ambiguous, artifact.Artifact.Id,
                bridge.HwirSha256, null,
                "Multiple accepted artifact inspections share this ID; the Bridge digest is not assigned to one exact HWIR entry.");

        string? declaredSha256 = artifact.Artifact.Sha256;
        string actualSha256 = artifact.ActualSha256;
        if (string.IsNullOrWhiteSpace(artifact.Artifact.Id) ||
            !IsSha256(bridge.HwirSha256) ||
            session.Project.Artifacts.Count(a =>
                string.Equals(a.Id, artifact.Artifact.Id, StringComparison.Ordinal)) != 1 ||
            session.Project.Artifacts.Count(a => a == artifact.Artifact) != 1 ||
            !artifact.HasDeclaredDigest ||
            !IsSha256(declaredSha256) ||
            !IsSha256(actualSha256) ||
            artifact.Artifact.ByteLength is not long declaredLength ||
            declaredLength <= 0 ||
            declaredLength != artifact.ActualSize ||
            !CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(declaredSha256!),
                Convert.FromHexString(actualSha256)))
            return new(BridgeHwirDigestState.InvalidArtifact, artifact.Artifact.Id,
                bridge.HwirSha256, null,
                "The manifest HWIR artifact does not have one current, internally consistent ID/SHA/length.");

        bool matches = CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(bridge.HwirSha256),
            Convert.FromHexString(actualSha256));
        return matches
            ? new(BridgeHwirDigestState.DigestMatch, artifact.Artifact.Id,
                bridge.HwirSha256, actualSha256,
                "Bridge digest equals this exact manifest HWIR artifact byte digest only; no source lineage or semantic relation is established.")
            : new(BridgeHwirDigestState.DigestMismatch, artifact.Artifact.Id,
                bridge.HwirSha256, actualSha256,
                "Bridge digest differs from this exact manifest HWIR artifact; no relation is established.");
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(char.IsAsciiHexDigit);
}
