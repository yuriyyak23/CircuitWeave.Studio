using System.Globalization;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Comparison;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Review;

/// <summary>Exact artifact and comparison pin for a UI-only bookmark.</summary>
internal sealed class ReviewBookmarkTarget
{
    private readonly WeakReference<StudioWorkspaceSession> _session;

    private ReviewBookmarkTarget(StudioWorkspaceSession session, ArtifactDocumentIdentity identity)
    {
        _session = new(session);
        Identity = identity;
    }

    internal ArtifactDocumentIdentity Identity { get; }

    internal static ReviewBookmarkTarget? Capture(SnapshotSide? side, ComparisonArtifactRow row)
    {
        if (side is null || !row.ExactInspected)
            return null;

        ArtifactDocumentIdentity identity = new ArtifactDocumentIdentity(side.ProjectId, side.AcceptedRevision,
            row.ArtifactId, row.Sha256, row.Kind);
        if (!identity.IsAdmitted(side.Session, side.AcceptedRevision) ||
            !side.Session.Artifacts.Any(a => a.Artifact.Id == row.ArtifactId && a.ActualSize == row.Bytes))
            return null;
        return new(side.Session, identity);
    }

    internal bool IsPinned(ComparisonPair pair) =>
        _session.TryGetTarget(out StudioWorkspaceSession? session) &&
        (pair.Primary?.IsCurrent(session, Identity.Revision) == true ||
         pair.Secondary?.IsCurrent(session, Identity.Revision) == true);
}

/// <summary>In-memory comparison annotation, excluded from reviewed clipboard output.</summary>
internal sealed record ReviewBookmark(ReviewBookmarkTarget Target, string Note)
{
    internal const int MaxBookmarks = 8;
    internal const int MaxNoteLength = 400;

    internal ReviewBookmark? EditNote(ComparisonPair pair, string value) =>
        Target.IsPinned(pair) ? this with { Note = Sanitize(value) } : null;

    internal static string Sanitize(string value) => new string(value.Take(MaxNoteLength)
        .Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format)
        .ToArray()).Trim();
}
