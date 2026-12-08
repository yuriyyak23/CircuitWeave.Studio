using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Internal adapter for the existing synchronous publication readers.
/// A loaded inspection is not a file-opening authority. Verify its exact
/// manifest reference and workspace-relative identity, then parse only the
/// bounded bytes returned by the existing no-follow handle reader.
/// Does not establish producer authority, isolation or qualification.</summary>
internal static class CSharpHlsVerifiedPublicationArtifact
{
    internal static byte[] Read(StudioWorkspaceSession session, StudioArtifactInspection inspection,
        int maximumBytes, string expectedSha256)
    {
        StudioArtifactReference artifact = inspection.Artifact;
        StudioArtifactReference[] manifest = session.Project.Artifacts.Where(item => item.Id == artifact.Id).Take(2).ToArray();
        StudioArtifactInspection[] rows = session.Artifacts.Where(item => item.Artifact.Id == artifact.Id).Take(2).ToArray();
        if (manifest.Length != 1 || rows.Length != 1 || manifest[0] != artifact || rows[0] != inspection ||
            !inspection.HasDeclaredDigest || artifact.ByteLength != inspection.ActualSize ||
            inspection.ActualSize < 1 || inspection.ActualSize > maximumBytes ||
            maximumBytes > StudioSecureArtifactReader.HardMaximumBytes ||
            !Digest(expectedSha256) || !Digest(artifact.Sha256) ||
            !string.Equals(artifact.Sha256, expectedSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(inspection.ActualSha256, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Publication artifact identity or byte bound differs from the accepted manifest: " + artifact.Id);

        if (!Path.IsPathFullyQualified(session.ProjectPath))
            throw new InvalidDataException("Publication workspace path is not absolute.");
        string directory = Path.GetDirectoryName(session.ProjectPath)
            ?? throw new InvalidDataException("Publication workspace has no directory.");
        try
        {
            // Path locator checks the display identity only; it never grants an
            // open. The actual read independently verifies every path component.
            string displayPath = new WorkspaceArtifactLocator().ResolveExistingPath(directory, artifact);
            if (!string.Equals(displayPath, inspection.AbsolutePath, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("Publication inspection path differs from the manifest-relative path: " + artifact.Id);
            StudioVerifiedArtifact verified = new StudioSecureArtifactReader()
                .ReadVerifiedAsync(directory, artifact, maximumBytes).GetAwaiter().GetResult();
            return verified.Content.ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or System.Security.SecurityException)
        {
            throw new InvalidDataException("Publication artifact could not be securely read: " + artifact.Id, ex);
        }
    }

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
