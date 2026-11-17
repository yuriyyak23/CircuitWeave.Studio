using System;
using System.Collections.Generic;
using System.Linq;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.DesignSystem;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record CodeWorkbenchProps(
    StudioWorkspaceSession Workspace, long Revision, bool Stale,
    bool HighContrast, Action ShowLegacy, StudioAppearance? Appearance = null);

/// <summary>
/// Connects only already-accepted published text snapshots to the UX05 viewer.
/// No process launch, file I/O, semantic conversion or source-map fabrication.
/// </summary>
internal sealed class CodeWorkbench : Component<CodeWorkbenchProps>
{
    public override Element Render()
    {
        (int primary, Action<int> setPrimary) = UseState(0);
        (int compareOption, Action<int> setCompareOption) = UseState(0);
        IReadOnlyList<CodeArtifact> artifacts = UseMemo(
            () => CodeViewerCatalog.From(Props.Workspace),
            new object[] { Props.Workspace });

        if (artifacts.Count == 0)
            return VStack(8,
                TextBlock("NO ARTIFACT: no C#/RTL/MLIR decoded preview in this accepted workspace."),
                TextBlock("The viewer does not load live files or invent missing code."),
                Button("Use legacy SystemVerilog preview", Props.ShowLegacy));

        int selected = Math.Clamp(primary, 0, artifacts.Count - 1);
        int comparisonIndex = compareOption - 1;
        CodeArtifact item = artifacts[selected];
        CodeArtifact? other = comparisonIndex >= 0 && comparisonIndex < artifacts.Count &&
                              comparisonIndex != selected ? artifacts[comparisonIndex] : null;

        string[] choices = artifacts.Select(a =>
            a.Title + (a.DecodedText is null ? " · UNAVAILABLE" : "")).ToArray();
        string[] comparisons = new[] { "No comparison" }.Concat(choices).ToArray();

        IReadOnlyList<CodePublishedPosition> localPositions = CodeViewerCatalog.Positions(Props.Workspace, item, Props.Stale);
        Element viewer = Component<CodeDocumentView, CodeDocumentViewProps>(
            new(item, localPositions, other, Props.Revision, Props.Stale, Props.HighContrast,
                Props.Appearance?.CodeFont ?? StudioDesignTokens.CodeFont,
                Props.Appearance?.CodeSize ?? 13))
                .WithKey("ux05:" + Props.Revision + ":" + item.Key + ":primary");
        Element? peer = other is null ? null :
            Component<CodeDocumentView, CodeDocumentViewProps>(
                new(other, CodeViewerCatalog.Positions(Props.Workspace, other, Props.Stale), item,
                    Props.Revision, Props.Stale, Props.HighContrast,
                    Props.Appearance?.CodeFont ?? StudioDesignTokens.CodeFont,
                    Props.Appearance?.CodeSize ?? 13))
                .WithKey("ux05:" + Props.Revision + ":" + other.Key + ":secondary");

        return VStack(10,
            TextBlock("Read-only C# / SystemVerilog / MLIR · accepted snapshot only").Bold(),
            TextBlock("No independent hardware proof; lexical locations are never cross-artifact mappings."),
            HStack(6,
                TextBlock("Artifact"),
                ComboBox(choices, selected, index => setPrimary(index))
                    .AutomationName("Select published code artifact"),
                TextBlock("Compare to"),
                ComboBox(comparisons, Math.Clamp(compareOption, 0, comparisons.Length - 1),
                    index => setCompareOption(index))
                    .AutomationName("Compare published code text"),
                Button("Legacy fallback", Props.ShowLegacy)
                    .AutomationName("Return to previous SystemVerilog code viewer")),
            artifacts.Count == CodeViewerCatalog.ArtifactLimit
                ? TextBlock("PARTIAL artifact inventory: first " +
                    CodeViewerCatalog.ArtifactLimit + " captured files only.")
                : TextBlock("Artifacts available in the accepted workspace: " + artifacts.Count),
            comparisonIndex == selected
                ? TextBlock("Choose a different artifact to compare; self-comparison disabled.")
                : TextBlock("Comparison is line-aligned textual presentation only. Different paths, digests and snapshots are not evidence of equivalence."),
            peer is null ? viewer :
                Grid(columns: [GridSize.Star(), GridSize.Star()],
                    rows: [GridSize.Auto],
                    viewer.Grid(row: 0, column: 0),
                    peer.Grid(row: 0, column: 1)),
            TextBlock("Diagnostics · published messages; links require an exact typed source span").Bold(),
            Props.Workspace.Diagnostics.Count == 0
                ? TextBlock("No published diagnostics. This does not establish a successful lint run.")
                : VStack(4,
                    ForEach(Enumerable.Range(0, Math.Min(20, Props.Workspace.Diagnostics.Count)), i =>
                        HStack(6,
                            TextBlock(WorkbenchPreview.Text(Props.Workspace.Diagnostics[i], 2048))
                                .IsTextSelectionEnabled(),
                            Button("Go to diagnostic source · BLOCKED", () => { })
                                .IsEnabled(false)
                                .ToolTip("Diagnostic is a string without a published exact file/digest/line span."))
                            .WithKey("diagnostic:" + i)),
                    Props.Workspace.Diagnostics.Count > 20
                        ? TextBlock("PARTIAL diagnostics: first 20 messages shown.") : TextBlock("")),
            TextBlock("Cross-probe: UNMAPPED — StudioImportedSourceMapping exposes a source point and RTL signal name, " +
                "but no validated target RTL line span/digest-scoped scope. Stale or name-matching data never enables Go to Definition.")
        ).Padding(8);
    }
}
