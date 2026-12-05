namespace CircuitWeave.Studio.UIv2.State;

/// <summary>UI callback identity for an already admitted view, not an admission authority.
/// Session comparison is deliberately by reference, including root switches at the same revision.
/// </summary>
internal readonly record struct AcceptedWorkspaceIdentity<TSession>(TSession? Session, long Revision)
    where TSession : class
{
    public bool Matches(TSession? session, long revision) =>
        ReferenceEquals(Session, session) && Revision == revision;
}
