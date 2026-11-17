using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// Scope-safe, UI-only projection for a SPECIFIC admitted artifact.
/// Never display a project-wide HWIR/RTL/waveform view under a different
/// artifact ID; missing exact bytes are explicitly NoData, not inferred.
/// </summary>
internal sealed record WorkbenchArtifactDisplay(
    bool Admitted, string Status, string? ArtifactId, string? Kind,
    string? ActualSha256, long? Size, string? Preview, string Explanation);

internal static class WorkbenchArtifactDocumentProjection
{
    internal static WorkbenchArtifactDisplay Describe(
        StudioWorkspaceSession? workspace, WorkbenchDocumentKey key, bool stale)
    {
        if (workspace is null) return new(false, "NoProject", null, null, null, null,
            null, "No accepted publication is loaded.");
        if (stale) return new(false, "Stale", key.ArtifactId, null, null, null,
            null, "Previous captured publication is displayed; current artifact bytes are not confirmed.");
        if (key.ArtifactId is null || key.ArtifactSha256 is null)
            return new(false, "NoData", null, null, null, null, null,
                "This tab is not associated with an inspected artifact.");

        StudioArtifactInspection? artifact = workspace.Artifacts.FirstOrDefault(a =>
            string.Equals(a.Artifact.Id, key.ArtifactId, StringComparison.Ordinal) &&
            string.Equals(a.ActualSha256, key.ArtifactSha256, StringComparison.OrdinalIgnoreCase) &&
            WorkbenchArtifactViews.IsCompatible(key.ViewKind, a.Artifact.Kind));
        if (artifact is null)
            return new(false, "Blocked / mismatched identity", key.ArtifactId, null, null, null,
                null, "No exact admitted artifact kind, ID and digest match. No file is opened.");

        // Only an in-memory, previously admitted decoded RTL preview whose
        // own ID and digest equal the inspection may be displayed as content.
        StudioRtlPreview? rtl = artifact.Artifact.Kind == StudioArtifactKind.SystemVerilog
            ? workspace.RtlPreviews?.FirstOrDefault(p =>
                p.ArtifactId == artifact.Artifact.Id &&
                string.Equals(p.Sha256, artifact.ActualSha256, StringComparison.OrdinalIgnoreCase))
            : null;
        string? preview = rtl?.Text is { Length: > 0 }
            ? WorkbenchPreview.Text(rtl.Text, 16_384) : null;
        return new(true, preview is null ? "StructuralOnly / NoData" : "StructuralOnly",
            artifact.Artifact.Id, artifact.Artifact.Kind.ToString(),
            artifact.ActualSha256, artifact.ActualSize, preview,
            preview is null
                ? "Exact artifact inspection admitted, but no independently scoped in-memory viewer data is available. Project-wide content is intentionally not substituted."
                : "Exact admitted decoded RTL text preview only; not file bytes or independent hardware proof.");
    }
}

internal sealed record WorkbenchArtifactDocumentProps(
    WorkbenchDocumentKey Key, StudioWorkspaceSession? Workspace, bool Stale);

internal sealed class WorkbenchArtifactDocumentPanel :
    Component<WorkbenchArtifactDocumentProps>
{
    public override Element Render()
    {
        WorkbenchArtifactDisplay value = WorkbenchArtifactDocumentProjection.Describe(
            Props.Workspace, Props.Key, Props.Stale);
        return ScrollView(VStack(8,
            TextBlock("INSPECTED ARTIFACT · " + value.Status).Bold()
                .AutomationName("Published artifact availability " + value.Status),
            TextBlock("View: " + Props.Key.ViewKind),
            TextBlock("Artifact ID: " + (value.ArtifactId ?? "NoData")),
            TextBlock("Kind: " + (value.Kind ?? "NoData")),
            TextBlock("Actual SHA-256: " + (value.ActualSha256 ?? "Unavailable")),
            TextBlock("Inspected bytes: " +
                (value.Size?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "Unavailable")),
            TextBlock(value.Explanation),
            TextBlock("NOT VERIFIED · navigation/inspection is not equivalence evidence."),
            value.Preview is null
                ? TextBlock("Artifact-specific content unavailable · NoData")
                : TextBlock(value.Preview).AutomationName("Bounded exact RTL text preview")
        ).Padding(12));
    }
}
