using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioPublishedStage(string Stage, string Status, string Message);

/// <summary>Untrusted build-stage diagnostics. This does NOT constitute verification evidence.</summary>
public sealed record StudioPublishedBuildState(
    string SchemaVersion, string ProjectId, string BuildId, string Status,
    string HwirDigest, string? SourceDigest, string? BindingsLockDigest,
    string TargetName, string TargetFamily, string BackendId,
    string? ToolchainDigest, IReadOnlyList<StudioPublishedStage> Stages,
    string Notice);

public sealed class StudioBuildStateReader
{
    /// <summary>
    /// Reads optional unreferenced diagnostic sidecar, never used to elevate graph trust.
    /// Only look beside a pinned HWIR in a content-addressed snapshots/&lt;digest&gt; folder.
    /// </summary>
    public async Task<StudioLoadResult<StudioPublishedBuildState>> ReadAsync(
        string projectDirectory, string hwirPath, string projectId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            string root = Path.GetFullPath(projectDirectory);
            string directory = Path.GetDirectoryName(Path.GetFullPath(hwirPath))
                ?? throw new InvalidDataException("HWIR snapshot directory not found.");
            string digest = Path.GetFileName(directory);
            if (Path.GetFileName(Path.GetDirectoryName(directory)) != "snapshots" ||
                digest.Length != 64 || digest.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
                return new(null, "Build-state sidecar unavailable for legacy/flat layout.");
            string filename = Path.Combine(directory, "studio-build-state.json");
            if (!File.Exists(filename))
                return new(null, "Build-state sidecar absent.");
            string relative = Path.GetRelativePath(root, filename).Replace('\\', '/');
            WorkspaceArtifactLocator locator = new WorkspaceArtifactLocator();
            string checkedPath = locator.ResolveExistingPath(root,
                new StudioArtifactReference("diagnostic-sidecar", StudioArtifactKind.VerificationReport,
                    relative));
            FileInfo info = new FileInfo(checkedPath);
            if (info.Length == 0 || info.Length > 256 * 1024)
                return new(null, "Build-state diagnostic exceeds 256 KiB.");
            // FileInfo.Length is only an early rejection. A producer can still
            // replace or grow this unindexed sidecar between the metadata check
            // and parsing, so capture it through the loader's bounded reader.
            byte[] bytes = await StudioWorkspaceLoader.ReadBoundedAsync(
                checkedPath, 256 * 1024, cancellationToken).ConfigureAwait(false);
            if (bytes.Length == 0)
                return new(null, "Build-state diagnostic is empty.");
            using MemoryStream captured = new(bytes, writable: false);
            StudioPublishedBuildState? state = await JsonSerializer.DeserializeAsync<StudioPublishedBuildState>(
                captured, StudioJson.Options, cancellationToken).ConfigureAwait(false);
            if (state is null || state.SchemaVersion != "cwstudio.build-state/v1" ||
                state.ProjectId != projectId || state.Status != "candidateOnly" ||
                string.IsNullOrWhiteSpace(state.BuildId) ||
                state.HwirDigest is not { Length: 64 } ||
                state.Stages is null || state.Stages.Count > 40 ||
                state.Stages.Any(s => s is null || string.IsNullOrWhiteSpace(s.Stage) ||
                    s.Status is not ("notRun" or "completed" or "refused") ||
                    string.IsNullOrWhiteSpace(s.Message) || s.Message.Length > 4096))
                return new(null, "Build-state schema or project identity mismatch.");
            return new(state, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException)
        {
            return new(null, ex.Message);
        }
    }
}
