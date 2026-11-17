namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>Trust wording for the report reader's optional manifest-bound producer handoff.</summary>
internal static class FormalReportPanelDisclosure
{
    internal static string HeaderSubtitle(bool hasPublishedSelection, bool selectionIsCurrent) =>
        !hasPublishedSelection
            ? "Explicit local files · no tools are run"
            : selectionIsCurrent
                ? "Manifest-bound producer candidate · UNQUALIFIED / Formal NotRun"
                : "STALE producer candidate · reload the active workspace";

    internal static string ScopeMessage(bool hasPublishedSelection, bool selectionIsCurrent) =>
        !hasPublishedSelection
            ? "No manifest-bound producer candidate scope is attached. Native PASS cannot verify RTL."
            : selectionIsCurrent
                ? "Producer-declared scope and report bytes are manifest-bound. This does not authenticate a tool run or qualify PASS; Formal remains NotRun."
                : "STALE · linked producer candidate is not current in the active workspace. Reload before reading; Formal remains NotRun.";
}
