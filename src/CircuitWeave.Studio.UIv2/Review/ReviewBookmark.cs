namespace CircuitWeave.Studio.UIv2.Review;

/// <summary>Local presentation note, not an edit of the immutable producer publication.</summary>
public sealed record ReviewBookmark(
    string ProjectId, long Revision, string ArtifactId,
    string? SelectedObjectId, string Note)
{
    public bool BelongsTo(string projectId, long revision) =>
        ProjectId == projectId && Revision == revision;

    public ReviewBookmark Sanitized(int max = 1000) =>
        this with { Note = Note.Length <= max ? Note : Note[..max] };
}

