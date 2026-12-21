using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Bindings;

/// <summary>Display gates over existing importer captures. No receipt parsing or tool execution.</summary>
internal static class CsrCaptureProjection
{
    internal static bool IsAdmitted(StudioWorkspaceSession? session, long revision, bool stale)
    {
        if (stale || session?.CsrCandidateRunReceipt is not { } receipt ||
            !CsrCandidateRunReceiptReader.IsSupportedProject(session.Project.ProjectId) ||
            receipt.ProjectId != session.Project.ProjectId)
            return false;

        string previewId = session.Project.DefaultGraphArtifactId ?? "hwir";
        CsrCandidateRunReceiptReader reader = new CsrCandidateRunReceiptReader();
        return Pinned(session, revision, reader.GetReceiptArtifactId(session.Project),
                   receipt.ReceiptSha256, StudioArtifactKind.CandidateRunProvenance) &&
               Pinned(session, revision, previewId, receipt.PublishedPreviewSha256, StudioArtifactKind.HardwareIr) &&
               receipt.Artifacts.Count > 0 &&
               receipt.Artifacts.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() == receipt.Artifacts.Count &&
               receipt.Artifacts.All(item =>
               {
                   StudioArtifactReference? artifact = session.Project.Artifacts.FirstOrDefault(entry => entry.Id == item.Id);
                   return artifact is not null && Pinned(session, revision, item.Id, item.Sha256, artifact.Kind);
               });
    }

    internal static StudioCsrCandidateRunHwir? ResolveRunGraph(
        StudioWorkspaceSession session, long revision, bool stale)
    {
        if (!IsAdmitted(session, revision, stale) ||
            session.CsrCandidateRunReceipt is not { RunHwirArtifactMatchesReceipt: true } receipt ||
            session.CsrCandidateRunHwir is not { } graph ||
            graph.ArtifactId != new CsrCandidateRunReceiptReader().GetRunHwirArtifactId(session.Project) ||
            !string.Equals(graph.Sha256, receipt.RunHwirArtifactSha256, StringComparison.OrdinalIgnoreCase))
            return null;

        return Pinned(session, revision, graph.ArtifactId, graph.Sha256, StudioArtifactKind.CandidateRunProvenance)
            ? graph : null;
    }

    private static bool Pinned(StudioWorkspaceSession session, long revision, string id,
        string sha256, StudioArtifactKind kind) =>
        new ArtifactDocumentIdentity(session.Project.ProjectId, revision, id, sha256, kind.ToString())
            .IsAdmitted(session, revision);
}
