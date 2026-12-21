using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Physical;

namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>An explicit UI hint, never an admitted HDL module identity or evidence.</summary>
internal sealed record RtlPhysicalHandoff(StudioWorkspaceSession Session, long Revision,
    RtlDocumentIdentity Document, int Line, string TopHint)
{
    internal static string? SimpleModuleHint(string preview)
    {
        string text = preview.TrimStart();
        if (!text.StartsWith("module ", StringComparison.Ordinal)) return null;
        int start = 7;
        while (start < text.Length && char.IsWhiteSpace(text[start])) start++;
        int end = start;
        while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] == '_')) end++;
        // A terminating grammar delimiter is required: the marker may be bounded/truncated.
        if (end == start || end == text.Length || !(char.IsWhiteSpace(text[end]) || text[end] is '(' or '#' or ';')) return null;
        string name = text[start..end];
        return name is not ("automatic" or "static") && PhysicalWorkspaceProjection.IsExperimentTop(name) ? name : null;
    }

    internal static RtlPhysicalHandoff? Capture(StudioWorkspaceSession? session, long revision,
        RtlDocumentIdentity? identity, RtlTextMarker? marker, bool stale)
    {
        if (session is null || identity is null || marker is null || stale || revision < 1) return null;
        string? hint = SimpleModuleHint(marker.Preview);
        PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(session, stale);
        if (hint is null || input is null ||
            (input.ProducerTop is { } top && !string.Equals(top, hint, StringComparison.Ordinal)) ||
            !identity.ReadOnly || identity.ViewKind != "Code" ||
            identity.ProjectId != session.Project.ProjectId || identity.Revision != revision ||
            identity.ArtifactId != input.ArtifactId ||
            !string.Equals(identity.Sha256, input.Sha256, StringComparison.OrdinalIgnoreCase)) return null;
        return new(session, revision, identity, marker.Line, hint);
    }

    internal bool IsCurrent(StudioWorkspaceSession? session, long revision, bool stale)
    {
        if (session is null || stale || !ReferenceEquals(Session, session) || revision != Revision ||
            Document.Revision != revision || Document.ProjectId != session.Project.ProjectId ||
            !Document.ReadOnly || Document.ViewKind != "Code" || !PhysicalWorkspaceProjection.IsExperimentTop(TopHint)) return false;
        PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(session, stale);
        return input is not null && input.ArtifactId == Document.ArtifactId &&
            (input.ProducerTop is null || string.Equals(input.ProducerTop, TopHint, StringComparison.Ordinal)) &&
            string.Equals(input.Sha256, Document.Sha256, StringComparison.OrdinalIgnoreCase);
    }
}
