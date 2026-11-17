using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.EvidenceExplorer.External;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Evidence;

/// <summary>
/// Explicit read of one manifest-admitted report through the existing no-link,
/// byte-pinned, bounded native report capture. This is NOT verification admission.
/// </summary>
public static class EvidenceReportReader
{
    public const int MaxReportBytes = NativeFormalSnapshot.MaxFileBytes;

    public static async Task<EvidenceReportPage> ReadAsync(
        StudioWorkspaceSession session, EvidenceRowIdentity identity, long revision,
        bool stale, int offset = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(identity);
        cancellationToken.ThrowIfCancellationRequested();
        if (!identity.IsCurrent(session, revision, stale))
            throw new InvalidDataException("STALE: report selection is not in the current accepted publication.");

        StudioArtifactInspection[] matches = session.Artifacts
            .Where(a => string.Equals(a.Artifact.Id, identity.ArtifactId, StringComparison.Ordinal))
            .Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != StudioArtifactKind.VerificationReport)
            throw new InvalidDataException("Report does not have one accepted verification artifact identity.");
        StudioArtifactInspection item = matches[0];
        if (!EvidenceMatrixProjector.IsManifestMember(session, item) ||
            !EvidenceMatrixProjector.IsPinned(item) || item.ActualSize > MaxReportBytes)
            throw new InvalidDataException("Report SHA-256/size is mismatched or exceeds the bounded reader limit.");

        string relative = item.Artifact.RelativePath.Replace('\\', '/');
        if (string.IsNullOrEmpty(relative) || relative.StartsWith('/') ||
            relative.Split('/').Any(p => p is "" or "." or "..") ||
            relative.Contains(':') || Path.IsPathFullyQualified(relative))
            throw new InvalidDataException("Report manifest path is not safely relative.");
        string extension = Path.GetExtension(relative).ToLowerInvariant();
        if (extension is not (".json" or ".txt" or ".log" or ".list" or ".ids") &&
            !string.Equals(Path.GetFileName(relative), "status", StringComparison.Ordinal))
            throw new InvalidDataException("Report is not a supported bounded text format.");
        if (item.Artifact.MediaType?.StartsWith("opensta/", StringComparison.OrdinalIgnoreCase) == true ||
            item.Artifact.MediaType?.StartsWith("openroad/", StringComparison.OrdinalIgnoreCase) == true)
            throw new InvalidDataException("Physical reports belong to S08, not verification.");

        string root = Path.GetDirectoryName(Path.GetFullPath(session.ProjectPath)) ??
            throw new InvalidDataException("Accepted manifest has no root.");
        string expected = Path.GetFullPath(Path.Combine(root,
            relative.Replace('/', Path.DirectorySeparatorChar)));
        string actual = Path.GetFullPath(item.AbsolutePath);
        StringComparison comparison = OperatingSystem.IsWindows() ?
            StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(expected, actual, comparison) ||
            !Path.IsPathFullyQualified(actual))
            throw new InvalidDataException("Report path differs from its accepted manifest identity.");

        string directory = Path.GetDirectoryName(actual)!;
        string file = Path.GetFileName(actual);
        NativeFormalFileCapture capture = await NativeFormalFileCapture.LoadAsync(
            directory, [file], cancellationToken).ConfigureAwait(false);
        if (capture.Snapshot.ByteLength(file) != item.ActualSize ||
            !string.Equals(capture.FileSha256[file], identity.Sha256,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("STALE: report bytes changed after manifest admission.");

        FormalTextPage textPage = await capture.PreviewCurrentTextPageAsync(
            file, offset, cancellationToken).ConfigureAwait(false);
        string observation = "Unknown · report bytes inspected; independent scope not admitted";
        IReadOnlyList<string> diagnostics = [];
        // Only the accepted candidate summary provides a tool association.
        // The strict legacy parser is read-only; its result can never be Qualified.
        StudioFormalRunCandidate[] candidates = (session.FormalRunCandidates ?? [])
            .Where(c => string.Equals(c.ReportArtifactId, identity.ArtifactId, StringComparison.Ordinal) &&
                        string.Equals(c.ReportSha256, identity.Sha256, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        if (candidates.Length == 1 && candidates[0].ToolId is ("sby" or "eqy" or "mcy"))
        {
            try
            {
                FormalReportInspection parsed = capture.InspectWithoutScope(
                    candidates[0].ToolId, cancellationToken);
                observation = parsed.State + " · native " + candidates[0].ToolId +
                    " observation: " + parsed.RawVerdict + " · never independent proof";
                diagnostics = parsed.Diagnostics.Take(32).ToArray();
            }
            catch (InvalidDataException ex)
            {
                observation = "Blocked · bounded native report parser refused this report";
                diagnostics = [ex.Message];
            }
        }
        await capture.RequireCurrentAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return new(identity, item.ActualSize, textPage.Offset, textPage.NextOffset,
            textPage.TotalCharacters, textPage.Text, observation, diagnostics);
    }
}

public sealed record EvidenceReportPage(EvidenceRowIdentity Identity, long ByteLength,
    int Offset, int? NextOffset, int TotalCharacters, string Text, string Observation,
    IReadOnlyList<string> Diagnostics);
