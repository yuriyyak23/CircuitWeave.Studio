using CircuitWeave.Studio.UIv2.Navigation;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record MainMenuProps(
    Action Open, Action Refresh, Action Cancel, Action<WorkbenchView> Navigate,
    Action ToggleExplorer, Action ToggleInspector, Action ToggleOutput,
    Action CloseActive, Action NextTab, Action PreviousTab,
    Action PreviousDocument, Action Back, Action Forward,
    bool HasProject, bool Loading);

/// <summary>Actual WinUI/Reactor MenuBar; no menu ever replaces the document view.</summary>
internal sealed class MainMenuBar : Component<MainMenuProps>
{
    public override Element Render() => MenuBar(
        Menu("File",
            MenuItem("Open publication…", Props.Open),
            MenuItem("Refresh validated publication", Props.Refresh),
            MenuItem("Cancel loading", Props.Cancel),
            MenuSeparator(),
            MenuItem("Project Overview", () => Props.Navigate(WorkbenchView.Overview))),
        Menu("Edit",
            MenuItem("Find / inspect source", () => Props.Navigate(WorkbenchView.Sources)),
            MenuItem("Browse diagnostics", () => Props.Navigate(WorkbenchView.Diagnostics))),
        Menu("View",
            MenuItem("Project Explorer", Props.ToggleExplorer),
            MenuItem("Inspector", Props.ToggleInspector),
            MenuItem("Output / Diagnostics", Props.ToggleOutput)),
        Menu("Project",
            MenuItem("Overview", () => Props.Navigate(WorkbenchView.Overview)),
            MenuItem("Published artifacts", () => Props.Navigate(WorkbenchView.Diagnostics))),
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
            MenuItem("Tool Center · read-only inventory", () => Props.Navigate(WorkbenchView.Tools))),
        Menu("Window",
            MenuItem("Close active document · Ctrl+W", Props.CloseActive),
            MenuItem("Next tab · Ctrl+Tab", Props.NextTab),
            MenuItem("Previous tab · Ctrl+Shift+Tab", Props.PreviousTab),
            MenuItem("Return to recent document", Props.PreviousDocument),
            MenuItem("Back · Alt+Left", Props.Back),
            MenuItem("Forward · Alt+Right", Props.Forward),
            MenuSeparator(),
            MenuItem("Project Overview", () => Props.Navigate(WorkbenchView.Overview)),
            MenuItem("Show/hide Explorer", Props.ToggleExplorer),
            MenuItem("Show/hide Inspector", Props.ToggleInspector)),
        Menu("Help",
            MenuItem("UIv2 status and limits", () => Props.Navigate(WorkbenchView.Diagnostics)))
    );
}

