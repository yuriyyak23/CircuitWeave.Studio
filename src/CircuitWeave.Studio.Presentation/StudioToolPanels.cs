using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Presentation;

public interface IStudioPanelPresenter
{
    StudioPanel Panel { get; }
    StudioPanelDescriptor Describe(StudioWorkspaceState state);
}

public sealed record StudioPanelDescriptor(
    string Title, string Subtitle, bool Available,
    StudioDocumentTrust Trust, IReadOnlyList<string> Rows);

public sealed class HierarchyPanelPresenter : IStudioPanelPresenter
{
    public StudioPanel Panel => StudioPanel.Hierarchy;

    public StudioPanelDescriptor Describe(StudioWorkspaceState state)
    {
        StudioGraphSnapshot? graph = state.Graph;
        return graph is null
            ? new("Hierarchy", "No graph opened.", false, StudioDocumentTrust.Untrusted, [])
            : new("Hierarchy", graph.Notice ?? "", true, graph.Trust,
                graph.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal)
                    .Select(n => n.Kind + ": " + n.DisplayName).ToArray());
    }
}

public sealed class VerificationPanelPresenter : IStudioPanelPresenter
{
    public StudioPanel Panel => StudioPanel.Verification;

    public StudioPanelDescriptor Describe(StudioWorkspaceState state)
    {
        IReadOnlyList<StudioVerificationItem> stages = state.Verification?.Stages ?? [];
        return new("Verification", "Read-only evidence. No Studio-created proof.",
            stages.Count != 0, StudioDocumentTrust.Untrusted,
            stages.Select(s => $"{s.Stage}: {s.Status}").ToArray());
    }
}
