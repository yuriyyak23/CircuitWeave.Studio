using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Bindings;

/// <summary>
/// Inventory and admission for exactly one explicitly chosen authoring manifest and lock.
/// It never resolves a lock by its name, position, version or similarity to a manifest.
/// </summary>
public sealed record BindingArtifactChoice(
    bool Admitted, string Reason,
    StudioArtifactInspection? Manifest, StudioArtifactInspection? Lock);

public static class BindingArtifactSelection
{
    public const int MaxSelectable = 16;

    public static (StudioArtifactInspection[] Manifests, StudioArtifactInspection[] Locks,
        string? Refusal) Inventory(StudioWorkspaceSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        StudioArtifactInspection[] manifests = session.Artifacts.Where(x =>
            x.Artifact.Kind == StudioArtifactKind.HardwareBindings).Take(MaxSelectable + 1).ToArray();
        StudioArtifactInspection[] locks = session.Artifacts.Where(x =>
            x.Artifact.Kind == StudioArtifactKind.ToolchainLock).Take(MaxSelectable + 1).ToArray();
        if (manifests.Length > MaxSelectable || locks.Length > MaxSelectable)
            return ([], [], "S02_CHOICE_LIMIT: more than 16 accepted manifests or locks; narrow the publication.");
        if (manifests.Length == 0)
            return ([], locks, "S02_CHOICE_NO_MANIFEST: no accepted hardwareBindings artifact.");
        if (manifests.Concat(locks).Select(x => x.Artifact.Id)
                .Distinct(StringComparer.Ordinal).Count() != manifests.Length + locks.Length ||
            session.Project.Artifacts is null ||
            session.Project.Artifacts.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() !=
                session.Project.Artifacts.Count)
            return ([], [], "S02_CHOICE_DUPLICATE: ambiguous published artifact identity.");
        return (manifests, locks, null);
    }

    public static BindingArtifactChoice Choose(
        StudioWorkspaceSession session, string manifestId, string? lockId)
    {
        ArgumentNullException.ThrowIfNull(session);
        (StudioArtifactInspection[] Manifests, StudioArtifactInspection[] Locks, string? Refusal) inventory = Inventory(session);
        BindingArtifactChoice Block(string reason) => new(false, reason, null, null);
        if (inventory.Refusal is not null)
            return Block(inventory.Refusal);
        if (string.IsNullOrWhiteSpace(manifestId))
            return Block("S02_CHOICE_MANIFEST: choose an exact accepted manifest ID.");
        StudioArtifactInspection[] manifests = inventory.Manifests.Where(x => string.Equals(
            x.Artifact.Id, manifestId, StringComparison.Ordinal)).Take(2).ToArray();
        if (manifests.Length != 1 || !Pinned(session, manifests[0]))
            return Block("S02_CHOICE_MANIFEST_PIN: selected manifest missing, ambiguous or not SHA/size pinned.");
        StudioArtifactInspection? locked = null;
        if (inventory.Locks.Length == 0)
        {
            if (lockId is not null)
                return Block("S02_CHOICE_LOCK: there is no admitted lock; do not invent one.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(lockId))
                return Block("S02_CHOICE_LOCK: an exact accepted lock ID must be selected.");
            StudioArtifactInspection[] matches = inventory.Locks.Where(x => string.Equals(
                x.Artifact.Id, lockId, StringComparison.Ordinal)).Take(2).ToArray();
            if (matches.Length != 1 || !Pinned(session, matches[0]) ||
                string.Equals(matches[0].Artifact.Id, manifestId, StringComparison.Ordinal))
                return Block("S02_CHOICE_LOCK_PIN: lock missing, ambiguous or not SHA/size pinned.");
            locked = matches[0];
        }
        return new(true, "Accepted byte identity only; resolver and IP evidence NOT RUN.",
            manifests[0], locked);
    }

    private static bool Pinned(StudioWorkspaceSession session, StudioArtifactInspection inspection)
    {
        StudioArtifactReference a = inspection.Artifact;
        return session.Project.Artifacts.Contains(a) &&
            inspection.HasDeclaredDigest && a.ByteLength is > 0 &&
            inspection.ActualSize == a.ByteLength &&
            a.Sha256 is { Length: 64 } declared &&
            declared.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') &&
            string.Equals(declared, inspection.ActualSha256, StringComparison.Ordinal);
    }
}
