using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model.SecureArtifacts;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Services;

/// <summary>
/// Reads one exact text artifact using the handle-bound reader. It never opens
/// the inspection's display path and never accepts a path outside the session.
/// </summary>
public sealed class VerifiedArtifactTextPreviewReader
{
    private readonly StudioSecureArtifactReader _secureReader;

    public VerifiedArtifactTextPreviewReader() : this(new StudioSecureArtifactReader()) { }

    internal VerifiedArtifactTextPreviewReader(StudioSecureArtifactReader secureReader) =>
        _secureReader = secureReader ?? throw new ArgumentNullException(nameof(secureReader));

    public async Task<ArtifactTextPreview> ReadAsync(
        StudioWorkspaceSession session,
        StudioArtifactInspection inspection,
        ArtifactDocumentIdentity identity,
        string projectDirectory,
        long revision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(inspection);
        ArgumentNullException.ThrowIfNull(identity);
        cancellationToken.ThrowIfCancellationRequested();

        if (!session.Artifacts.Contains(inspection) ||
            !identity.IsAdmitted(session, revision) ||
            !string.Equals(identity.ArtifactId, inspection.Artifact.Id, StringComparison.Ordinal) ||
            !string.Equals(identity.ViewKind, inspection.Artifact.Kind.ToString(), StringComparison.Ordinal))
            return Unavailable("Stale or ambiguous artifact identity; no content opened.");

        if (!ArtifactTextPreviewProjection.Supports(inspection.Artifact.Kind))
            return Unavailable("Unsupported artifact kind; no text preview was opened.");

        if (!inspection.HasDeclaredDigest ||
            inspection.Artifact.Sha256 is not { Length: 64 } declaredSha ||
            inspection.Artifact.ByteLength is not long declaredLength || declaredLength <= 0 ||
            !Same(declaredSha, inspection.ActualSha256) ||
            inspection.ActualSize != declaredLength ||
            !Same(identity.Sha256, declaredSha))
            return Unavailable("Declared and inspected SHA-256/byte-length pins are missing or inconsistent.");

        if (declaredLength > ArtifactTextPreviewProjection.MaxBytes)
            return Unavailable($"Artifact exceeds the {ArtifactTextPreviewProjection.MaxBytes}-byte preview limit; no payload opened.");

        if (!TryMatchSessionDirectory(session.ProjectPath, projectDirectory))
            return Unavailable("Workspace path does not match the accepted publication.");

        try
        {
            StudioVerifiedArtifact verified = await _secureReader.ReadVerifiedAsync(
                projectDirectory, inspection.Artifact,
                ArtifactTextPreviewProjection.MaxBytes, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return ArtifactTextPreviewProjection.Project(inspection.Artifact,
                inspection.ActualSha256, inspection.ActualSize,
                verified.Sha256, verified.Content);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or
            ArgumentException or System.Security.SecurityException or PlatformNotSupportedException)
        {
            // Do not surface local paths or raw exception text in the UI.
            return Unavailable("Secure artifact read refused (" + ex.GetType().Name + ").");
        }
    }

    private static bool TryMatchSessionDirectory(string sessionProjectPath, string projectDirectory)
    {
        if (string.IsNullOrWhiteSpace(sessionProjectPath) ||
            string.IsNullOrWhiteSpace(projectDirectory) ||
            !Path.IsPathFullyQualified(sessionProjectPath) ||
            !Path.IsPathFullyQualified(projectDirectory))
            return false;

        try
        {
            string? accepted = Path.GetDirectoryName(Path.GetFullPath(sessionProjectPath));
            if (accepted is null) return false;
            string supplied = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectDirectory));
            accepted = Path.TrimEndingDirectorySeparator(Path.GetFullPath(accepted));
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(accepted, supplied, comparison);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool Same(string? a, string? b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static ArtifactTextPreview Unavailable(string reason) => new(false, null, reason);
}
