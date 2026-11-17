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

        var manifest = manifests[0];
        var lockArtifact = locks.SingleOrDefault();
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
}
