using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.BindingsExplorer;

/// <summary>
/// Read only from explicitly referenced Studio workspace artifacts.
/// Does not open any source.path, assembly, providerId or command found in JSON.
/// Filesystem reparse checks defend cooperative workspaces; concurrent hostile
/// replacement requires the separate handle-based S02/I06 integration gate.
/// </summary>
public sealed class BindingsWorkspaceReader
{
    public async Task<BindingsInspection> OpenAsync(
        string workspace, StudioProjectManifest project,
        string? bindingArtifactId = null, string? lockArtifactId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.SchemaVersion != StudioContractVersions.Project ||
            project.Artifacts is null)
            throw new BindingsInspectorException(BindingsInspectorCodes.InvalidSchema,
                "Expected cwstudio.project/v1.");
        if (project.Artifacts.Any(a => a is null || string.IsNullOrWhiteSpace(a.Id)) ||
            project.Artifacts.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() !=
            project.Artifacts.Count)
            throw new BindingsInspectorException(BindingsInspectorCodes.DuplicateBinding,
                "Duplicate or invalid project artifact IDs.");

        StudioArtifactReference? manifest;
        if (bindingArtifactId is null)
        {
            StudioArtifactReference[] matches = project.Artifacts.Where(a =>
                a.Kind == StudioArtifactKind.HardwareBindings).ToArray();
            if (matches.Length == 0)
                return BindingsInspection.Empty(
                    "No hardwareBindings artifact in cwstudio.project/v1 (NOT RUN).");
            if (matches.Length != 1)
                throw new BindingsInspectorException(BindingsInspectorCodes.InvalidArtifact,
                    "Select a specific hardwareBindings artifact ID.");
            manifest = matches[0];
        }
        else
        {
            manifest = project.Artifacts.SingleOrDefault(a => a.Id == bindingArtifactId);
            if (manifest?.Kind != StudioArtifactKind.HardwareBindings)
                throw new BindingsInspectorException(BindingsInspectorCodes.InvalidArtifact,
                    "The selected manifest ID is not kind=hardwareBindings.");
        }

        StudioArtifactReference? lockFile;
        if (lockArtifactId is null)
        {
            StudioArtifactReference[] candidates = project.Artifacts.Where(a =>
                a.Kind == StudioArtifactKind.ToolchainLock).ToArray();
            if (candidates.Length > 1)
                throw new BindingsInspectorException(BindingsInspectorCodes.InvalidArtifact,
                    "Select a specific lock artifact ID.");
            lockFile = candidates.FirstOrDefault();
        }
        else
        {
            lockFile = project.Artifacts.SingleOrDefault(a => a.Id == lockArtifactId);
            if (lockFile is null || lockFile.Id == manifest.Id ||
                lockFile.Kind is not (StudioArtifactKind.ToolchainLock or
                    StudioArtifactKind.HardwareBindings))
                throw new BindingsInspectorException(BindingsInspectorCodes.InvalidArtifact,
                    "Lock artifact ID must identify a distinct toolchainLock/hardwareBindings artifact.");
        }

        (string Json, string ByteSha256) manifestBytes = await ReadBoundedArtifactAsync(workspace, manifest, cancellationToken)
            .ConfigureAwait(false);
        string? lockText = null;
        string? lockByteSha256 = null;
        if (lockFile is not null)
        {
            (string Json, string ByteSha256) lockBytes = await ReadBoundedArtifactAsync(workspace, lockFile, cancellationToken)
                .ConfigureAwait(false);
            lockText = lockBytes.Json;
            lockByteSha256 = lockBytes.ByteSha256;
        }
        cancellationToken.ThrowIfCancellationRequested();
        return BindingsManifestInspector.Inspect(manifestBytes.Json, lockText, cancellationToken) with
        {
            // These identify the bytes ACTUALLY read, including a possible BOM.
            // The canonical ManifestDigest is a different, authoring-only hash.
            ManifestContentSha256 = manifestBytes.ByteSha256,
            LockContentSha256 = lockByteSha256,
            ManifestArtifactHashChecked = manifest.Sha256 is not null,
            LockArtifactHashChecked = lockFile?.Sha256 is not null
        };
    }

    private static async Task<(string Json, string ByteSha256)> ReadBoundedArtifactAsync(
        string workspace, StudioArtifactReference artifact, CancellationToken cancellationToken)
    {
        string path = ResolveLocalFile(workspace, artifact.RelativePath);
        if (artifact.Sha256 is not null &&
            (artifact.Sha256.Length != 64 || artifact.Sha256.Any(x =>
                x is not (>= '0' and <= '9' or >= 'a' and <= 'f'))))
            throw new BindingsInspectorException(BindingsInspectorCodes.InvalidDigest,
                "Invalid Studio artifact SHA-256.");
        FileInfo info = new FileInfo(path);
        if (info.Length > BindingsManifestInspector.MaxJsonBytes)
            throw new BindingsInspectorException(BindingsInspectorCodes.TooLarge,
                "Bindings artifact exceeds 4 MiB.");
        await using FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using MemoryStream output = new MemoryStream();
        byte[] buffer = new byte[81920];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = await file.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (output.Length + read > BindingsManifestInspector.MaxJsonBytes)
                throw new BindingsInspectorException(BindingsInspectorCodes.TooLarge,
                    "Bindings artifact grew beyond 4 MiB during read.");
            output.Write(buffer, 0, read);
        }
        byte[] bytes = output.ToArray();
        string byteSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (artifact.ByteLength is not null && artifact.ByteLength != bytes.LongLength)
            throw new BindingsInspectorException(BindingsInspectorCodes.InvalidDigest,
                "Bindings artifact length mismatch.");
        if (artifact.Sha256 is not null &&
            !string.Equals(artifact.Sha256, byteSha256, StringComparison.Ordinal))
            throw new BindingsInspectorException(BindingsInspectorCodes.InvalidDigest,
                "Bindings artifact SHA-256 mismatch (integrity only).");
        try
        {
            // Producer LoadFile uses a BOM-detecting StreamReader. Respect an
            // optional UTF-8 BOM *after* hashing and length-checking raw bytes;
            // the BOM is not part of the canonical manifest JSON.
            int offset = bytes.Length >= 3 &&
                bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            return (new UTF8Encoding(false, throwOnInvalidBytes: true)
                .GetString(bytes, offset, bytes.Length - offset), byteSha256);
        }
        catch (DecoderFallbackException ex)
        {
            throw new BindingsInspectorException(BindingsInspectorCodes.InvalidData,
                "Artifact is not strict UTF-8: " + ex.Message);
        }
    }

    private static string ResolveLocalFile(string workspace, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(workspace) ||
            !Path.IsPathFullyQualified(workspace) ||
            !Directory.Exists(workspace))
            throw new BindingsInspectorException(BindingsInspectorCodes.InvalidPath,
                "Workspace must be an existing absolute directory.");
        if (string.IsNullOrWhiteSpace(relativePath) ||
            Path.IsPathRooted(relativePath) || relativePath.Contains(':') ||
            relativePath.Contains('\\') || relativePath.Contains('\0') ||
            relativePath.Split('/').Any(s => s is "" or "." or ".."))
            throw new BindingsInspectorException(BindingsInspectorCodes.InvalidPath,
                "Artifact path must be normalized and relative.");

        string root = Path.GetFullPath(workspace);
        string path = Path.GetFullPath(Path.Combine(root,
            relativePath.Replace('/', Path.DirectorySeparatorChar)));
        string prefix = Path.EndsInDirectorySeparator(root)
            ? root : root + Path.DirectorySeparatorChar;
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!path.StartsWith(prefix, comparison) || !File.Exists(path))
            throw new BindingsInspectorException(BindingsInspectorCodes.InvalidPath,
                "Artifact path escapes workspace or does not exist.");

        // Checking only root misses a link in one of its ancestors:
        // /root/linkedParent/realWorkspace is not a linked *leaf*.
        // Fail closed on every existing directory component of the workspace.
        for (DirectoryInfo? ancestor = new(root); ancestor is not null;
             ancestor = ancestor.Parent)
        {
            if ((ancestor.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new BindingsInspectorException(BindingsInspectorCodes.InvalidPath,
                    "Linked workspace ancestor is forbidden.");
        }
        string current = root;
        foreach (string segment in relativePath.Split('/'))
        {
            current = Path.Combine(current, segment);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new BindingsInspectorException(BindingsInspectorCodes.InvalidPath,
                    "Linked artifact path is forbidden.");
        }
        return path;
    }
}
