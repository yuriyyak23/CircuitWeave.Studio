namespace CircuitWeave.Studio.UIv2.Integrations;

/// <summary>
/// Design-only handoff requirement: no launch from project data, menu open or Render.
/// Implementation must reuse the existing approved host and exact file identity.
/// </summary>
public sealed record ExternalViewerIntent(
    string ToolId,
    string AcceptedProjectId,
    string ArtifactId,
    string ArtifactSha256,
    long Revision);

public static class ExternalViewerPolicy
{
    public static bool IsAuthorizedForLaunch(ExternalViewerIntent _) => false;
}

