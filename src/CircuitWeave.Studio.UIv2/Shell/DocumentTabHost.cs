using CircuitWeave.Studio.UIv2.Navigation;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record DocumentTabProps(
    DocumentWorkspace Workspace, Element ActiveContent,
    Action<WorkbenchView> Activate, Action<WorkbenchView> Close);

/// <summary>The Overview tab is permanent; all other tabs are closeable and UI-only.</summary>
internal sealed class DocumentTabHost : Component<DocumentTabProps>
{
    public override Element Render()
    {
        TabViewItemData[] tabs = Props.Workspace.Tabs.Select(view =>
            Tab(StageCatalog.Label(view),
                view == Props.Workspace.Active
                    ? Props.ActiveContent
                    : TextBlock("Inactive document").Padding(12)) with
            {
                IsClosable = view != WorkbenchView.Overview
            }).ToArray();

        int index = Props.Workspace.Tabs.ToList().IndexOf(Props.Workspace.Active);
        return (TabView(tabs) with
        {
            SelectedIndex = Math.Max(0, index),
            OnSelectedIndexChanged = i =>
            {
                if (i >= 0 && i < Props.Workspace.Tabs.Count)
                    Props.Activate(Props.Workspace.Tabs[i]);
            },
            OnTabCloseRequested = i =>
            {
                if (i >= 0 && i < Props.Workspace.Tabs.Count)
                    Props.Close(Props.Workspace.Tabs[i]);
            },
            CanReorderTabs = false
        }).VAlign(VerticalAlignment.Stretch).AutomationName("Engineering document tabs");
    }
}

