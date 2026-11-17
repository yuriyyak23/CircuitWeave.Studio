using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Bindings;

/// <summary>
/// Typed, read-only S02 handoff. The StudioWorkspaceLoader must have accepted the
/// project first; the existing bounded reader rechecks exact artifact bytes.
/// No source file, assembly, provider URL, RDL/YAML hook, or tool is opened.
/// </summary>
internal sealed class AcceptedBindingsReader
{
    private readonly BindingsWorkspaceReader _reader = new();

    public async Task<BindingMatrixSnapshot> ReadAsync(
        StudioWorkspaceSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();
        StudioArtifactInspection[] manifests = session.Artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.HardwareBindings).Take(2).ToArray();
        if (manifests.Length == 0)
            return BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                BindingMatrixAvailability.NoArtifact,
                "No admitted hardwareBindings manifest. No bindings were resolved or verified.");
        if (manifests.Length > 1)
            return BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                BindingMatrixAvailability.Blocked,
                "S02_AMBIGUOUS_MANIFEST: select one exact artifact; automatic joining is forbidden.");

        StudioArtifactInspection[] locks = session.Artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.ToolchainLock).Take(2).ToArray();
        if (locks.Length > 1)
            return BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                BindingMatrixAvailability.Blocked,
                "S02_AMBIGUOUS_LOCK: multiple accepted locks; no implicit lock selection.");

        StudioArtifactInspection manifest = manifests[0];
        StudioArtifactInspection? lockArtifact = locks.SingleOrDefault();
        try
        {
            string workspace = Path.GetDirectoryName(session.ProjectPath) ??
                throw new InvalidDataException("An accepted project directory is required.");
            BindingsInspection result = await _reader.OpenAsync(workspace, session.Project,
                bindingArtifactId: manifest.Artifact.Id,
                lockArtifactId: lockArtifact?.Artifact.Id,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return BindingMatrixProjection.FromInspection(session, manifest, lockArtifact, result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (BindingsInspectorException ex)
        {
            return BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                ex.Code == BindingsInspectorCodes.InvalidSchema
                    ? BindingMatrixAvailability.Unsupported : BindingMatrixAvailability.Blocked,
                ex.Code + ": " + ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or System.Security.SecurityException)
        {
            return BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                BindingMatrixAvailability.Blocked,
                "S02_READ_REFUSED: " + ex.GetType().Name + " · " + ex.Message);
        }
    }

    /// <summary>
    /// Explicit, non-comparison Contract Matrix selection; no inferred lock pairing.
    /// Both bytes are rechecked by the strict legacy reader after loader acceptance.
    /// A null lock ID is allowed only when the accepted inventory contains no lock.
    /// </summary>
    internal async Task<BindingMatrixSnapshot> ReadSelectedAsync(
        StudioWorkspaceSession session, string manifestId, string? lockId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();
        BindingArtifactChoice choice = BindingArtifactSelection.Choose(
            session, manifestId, lockId);
        if (!choice.Admitted || choice.Manifest is null)
            return BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                BindingMatrixAvailability.Blocked, choice.Reason);

        try
        {
            string workspace = Path.GetDirectoryName(session.ProjectPath) ??
                throw new InvalidDataException("S02_CHOICE_PATH: accepted project directory missing.");
            BindingsInspection report = await _reader.OpenAsync(workspace, session.Project,
                bindingArtifactId: choice.Manifest.Artifact.Id,
                lockArtifactId: choice.Lock?.Artifact.Id,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return BindingMatrixProjection.FromInspection(
                session, choice.Manifest, choice.Lock, report);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (BindingsInspectorException ex)
        {
            return BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                ex.Code == BindingsInspectorCodes.InvalidSchema
                    ? BindingMatrixAvailability.Unsupported : BindingMatrixAvailability.Blocked,
                ex.Code + ": " + ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or System.Security.SecurityException)
        {
            return BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                BindingMatrixAvailability.Blocked,
                "S02_CHOICE_READ_REFUSED: " + ex.GetType().Name + " · " + ex.Message);
        }
    }

    /// <summary>
    /// Explicit compare-side admission. Every artifact must already belong to the accepted
    /// loader snapshot, have a declared byte SHA and length, and be independently re-read.
    /// Never choose a lock by name/order when multiple are published.
    /// </summary>
    internal async Task<AcceptedLockSide> ReadPinnedSideAsync(
        StudioWorkspaceSession session, string manifestId, string lockId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(manifestId) || string.IsNullOrWhiteSpace(lockId) ||
            string.Equals(manifestId, lockId, StringComparison.Ordinal))
            throw new InvalidDataException("S02_COMPARE_IDS: select distinct exact manifest and lock artifact IDs.");

        StudioArtifactInspection[] manifests = session.Artifacts
            .Where(x => x.Artifact.Kind == StudioArtifactKind.HardwareBindings &&
                string.Equals(x.Artifact.Id, manifestId, StringComparison.Ordinal))
            .Take(2).ToArray();
        StudioArtifactInspection[] locks = session.Artifacts
            .Where(x => x.Artifact.Kind == StudioArtifactKind.ToolchainLock &&
                string.Equals(x.Artifact.Id, lockId, StringComparison.Ordinal))
            .Take(2).ToArray();
        if (manifests.Length != 1 || locks.Length != 1 ||
            !Pinned(manifests[0]) || !Pinned(locks[0]) ||
            !session.Project.Artifacts.Contains(manifests[0].Artifact) ||
            !session.Project.Artifacts.Contains(locks[0].Artifact))
            throw new InvalidDataException(
                "S02_COMPARE_UNPINNED: both sides require unique loader-accepted artifact IDs, declared SHA-256 and size.");

        string workspace = Path.GetDirectoryName(session.ProjectPath) ??
            throw new InvalidDataException("S02_COMPARE_PATH: accepted project directory missing.");
        BindingsInspection report = await _reader.OpenAsync(workspace, session.Project,
            bindingArtifactId: manifestId, lockArtifactId: lockId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        BindingMatrixSnapshot matrix = BindingMatrixProjection.FromInspection(
            session, manifests[0], locks[0], report);
        if (matrix.Availability != BindingMatrixAvailability.Inspected)
            throw new InvalidDataException("S02_COMPARE_REFUSED: " + matrix.Detail);
        return new(matrix, report);
    }

    private static bool Pinned(StudioArtifactInspection x) =>
        x.HasDeclaredDigest && x.Artifact.ByteLength is long expected &&
        expected > 0 && x.ActualSize == expected &&
        x.Artifact.Sha256 is { Length: 64 } declared &&
        string.Equals(declared, x.ActualSha256, StringComparison.OrdinalIgnoreCase);
}

internal sealed record AcceptedLockSide(BindingMatrixSnapshot Matrix, BindingsInspection Inspection);
