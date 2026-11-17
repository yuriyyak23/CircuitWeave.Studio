namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>
/// Resolves a read-only RTL document within the current admitted stage scope.
/// Stage entry can explicitly choose an initial document, but cross-document
/// navigation must provide an exact identity: no name-only/default fallback.
/// The supplied documents must originate from RtlWorkspaceProjection.From,
/// whose SHA, byte length, path and preview checks remain authoritative.
/// </summary>
public static class RtlArtifactSelection
{
    public static RtlArtifactDocument? Resolve(
        IReadOnlyList<RtlArtifactDocument> documents, string? projectId,
        long revision, RtlDocumentIdentity? requested, bool stale,
        bool allowInitialSelection = false)
    {
        ArgumentNullException.ThrowIfNull(documents);
        if (stale || string.IsNullOrWhiteSpace(projectId) || revision < 1)
            return null;

        bool InScope(RtlArtifactDocument document) =>
            document.Identity.ReadOnly &&
            document.Identity.ViewKind == "Code" &&
            document.Identity.Revision == revision &&
            string.Equals(document.Identity.ProjectId, projectId, StringComparison.Ordinal);

        if (requested is null)
            return allowInitialSelection
                ? documents.FirstOrDefault(InScope) : null;

        if (!requested.HasExactIdentity(projectId, revision,
                requested.ArtifactId, requested.Sha256, "Code"))
            return null;

        RtlArtifactDocument[] matches = documents
            .Where(d => InScope(d) && d.Identity == requested)
            .Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
}
