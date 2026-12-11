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
        if (stale || string.IsNullOrWhiteSpace(projectId) || revision < 1 ||
            documents.Count > RtlWorkspaceProjection.MaxDocuments)
            return null;

        bool InScope(RtlArtifactDocument document) =>
            document.Identity.ReadOnly &&
            document.Identity.ViewKind == "Code" &&
            document.Identity.Revision == revision &&
            string.Equals(document.Identity.ProjectId, projectId, StringComparison.Ordinal);

        // A catalog represents one accepted revision and one document per artifact ID.
        // Do not hide duplicate IDs by filtering for a requested digest first.
        HashSet<string> ids = new(StringComparer.Ordinal);
        RtlArtifactDocument? match = null;
        foreach (RtlArtifactDocument document in documents)
        {
            if (document is null || document.Identity is null || !InScope(document) ||
                string.IsNullOrWhiteSpace(document.Identity.ArtifactId) ||
                !ids.Add(document.Identity.ArtifactId))
                return null;
            if (requested is null)
                match ??= document; // keep first unavailable candidate visible; no fallback
            else if (document.Identity == requested)
                match = document;
        }

        if (requested is null)
            return allowInitialSelection ? match : null;
        return requested.HasExactIdentity(projectId, revision, requested.ArtifactId,
            requested.Sha256, "Code") ? match : null;
    }
}
