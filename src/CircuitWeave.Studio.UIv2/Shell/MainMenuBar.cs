using CircuitWeave.Studio.UIv2.Navigation;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record MainMenuProps(
    Action Open, Action ImportTemplate, Action Refresh, Action Cancel, Action<WorkbenchView> Navigate,
    Action ToggleExplorer, Action ToggleInspector, Action ToggleOutput,
    Action CloseActive, bool HasProject, bool Loading,
    Action QuickOpen, Action CommandPalette,
    Action NextRecent, Action PreviousRecent, Action ReturnRecent,
    Action Back, Action Forward,
    Action ExactDefinition, bool CanExactDefinition,
    Action SaveLayout, Action RestoreLayout, Action ResetLayout,
    Action ToggleSplit, Action ReopenClosedArtifact);

/// <summary>Actual WinUI/Reactor MenuBar; no menu ever replaces the document view.</summary>
internal sealed class MainMenuBar : Component<MainMenuProps>
{
    public override Element Render() => MenuBar(
        Menu("File",
            MenuItem("Open publication…", Props.Open),
            MenuItem("Import C# Template… (local)", Props.ImportTemplate),
            MenuItem("Refresh validated publication", Props.Refresh),
            MenuItem("Cancel loading", Props.Cancel),
            MenuSeparator(),
            MenuItem("Project Overview", () => Props.Navigate(WorkbenchView.Overview))),
        Menu("Edit",
            MenuItem("Quick Open · Ctrl+P", Props.QuickOpen),
            MenuItem("UI Commands · Ctrl+Shift+P", Props.CommandPalette),
            MenuSeparator(),
            MenuItem("Find / inspect source", () => Props.Navigate(WorkbenchView.Sources)),
            MenuItem("Browse diagnostics / analytics", () => Props.Navigate(WorkbenchView.Diagnostics)),
            MenuItem("Exact source definition · F12 (HWIR only)", Props.ExactDefinition)
                .IsEnabled(Props.CanExactDefinition)),
        Menu("View",
            MenuItem("Project Explorer", Props.ToggleExplorer),
            MenuItem("Inspector", Props.ToggleInspector),
            MenuItem("Output / Diagnostics", Props.ToggleOutput),
            MenuSeparator(),
            MenuItem("Save UI layout", Props.SaveLayout),
            MenuItem("Restore UI layout", Props.RestoreLayout),
            MenuItem("Reset UI layout", Props.ResetLayout)),
        Menu("Project",
            MenuItem("Overview", () => Props.Navigate(WorkbenchView.Overview)),
            MenuItem("Published artifacts", () => Props.Navigate(WorkbenchView.Diagnostics)),
            MenuItem("Compare publications · read-only", () => Props.Navigate(WorkbenchView.Comparison))),
        Menu("Stages",
            MenuItem("01 · C# Sources", () => Props.Navigate(WorkbenchView.Sources)),
            MenuItem("02 · Bindings & IP", () => Props.Navigate(WorkbenchView.Bindings)),
            MenuItem("03 · HWIR", () => Props.Navigate(WorkbenchView.Hwir)),
            MenuItem("04 · Optimization", () => Props.Navigate(WorkbenchView.Optimization)),
            MenuItem("05 · SystemVerilog", () => Props.Navigate(WorkbenchView.Rtl)),
            MenuItem("06 · Simulation", () => Props.Navigate(WorkbenchView.Simulation)),
            MenuItem("07 · Verification", () => Props.Navigate(WorkbenchView.Verification)),
            MenuItem("08 · Physical Design", () => Props.Navigate(WorkbenchView.Physical))),
        Menu("Tools",
            MenuItem("Tool Center · passive profile inspector", () => Props.Navigate(WorkbenchView.Tools))),
        Menu("Window",
            MenuItem("Next recent document · Ctrl+Tab", Props.NextRecent),
            MenuItem("Previous recent document · Ctrl+Shift+Tab", Props.PreviousRecent),
            MenuItem("Return to recent document", Props.ReturnRecent),
            MenuItem("Back · Alt+Left", Props.Back),
            MenuItem("Forward · Alt+Right", Props.Forward),
            MenuItem("Close active document · Ctrl+W", Props.CloseActive),
            MenuItem("Reopen last closed artifact", Props.ReopenClosedArtifact),
            MenuItem("Toggle artifact split", Props.ToggleSplit),
            MenuSeparator(),
            MenuItem("Project Overview", () => Props.Navigate(WorkbenchView.Overview)),
            MenuItem("Show/hide Explorer", Props.ToggleExplorer),
            MenuItem("Show/hide Inspector", Props.ToggleInspector)),
        Menu("Help",
            MenuItem("UIv2 status and limits", () => Props.Navigate(WorkbenchView.Diagnostics)))
    );
}

