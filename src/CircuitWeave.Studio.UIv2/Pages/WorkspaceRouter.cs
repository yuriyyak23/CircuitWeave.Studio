using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Views;
using Microsoft.UI.Reactor.Core;

namespace CircuitWeave.Studio.UIv2.Pages;

internal static class WorkspaceRouter
{
    internal static Element Render(WorkbenchView view, StudioWorkspaceSession? session,
        Action<WorkbenchView> navigate, Action browse, string? selectedNode,
        Action<string> selectNode, bool stale, BindingMatrixSnapshot? bindings,
        BindingRowSelection? selectedBinding, Action<BindingRowSelection> selectBinding,
        long revision) => view switch
    {
        WorkbenchView.Overview => Microsoft.UI.Reactor.Factories.Component<
            ProjectOverviewPage, OverviewProps>(new(session, navigate, browse)),
        WorkbenchView.Sources => Microsoft.UI.Reactor.Factories.Component<
            SourceWorkspacePage, SessionPageProps>(new(session, stale)),
        WorkbenchView.Bindings => Microsoft.UI.Reactor.Factories.Component<
            BindingsWorkspacePage, BindingsPageProps>(new(
                session, bindings, stale, revision, selectedBinding, selectBinding, navigate))
                .WithKey("bindings:" + (session?.Project.ProjectId ?? "none") + ":" + revision),
        WorkbenchView.Hwir => Microsoft.UI.Reactor.Factories.Component<
            HwirWorkspacePage, HwirPageProps>(new(session, stale, selectedNode, selectNode)),
        WorkbenchView.Optimization => Microsoft.UI.Reactor.Factories.Component<
            OptimizationWorkspacePage, SessionPageProps>(new(session, stale)),
        WorkbenchView.Rtl => Microsoft.UI.Reactor.Factories.Component<
            RtlWorkspacePage, SessionPageProps>(new(session, stale)),
        WorkbenchView.Simulation => Microsoft.UI.Reactor.Factories.Component<
            SimulationWorkspacePage, SessionPageProps>(new(session, stale)),
        WorkbenchView.Verification => Microsoft.UI.Reactor.Factories.Component<
            VerificationWorkspacePage, SessionPageProps>(new(session, stale)),
        WorkbenchView.Physical => Microsoft.UI.Reactor.Factories.Component<
            PhysicalWorkspacePage, SessionPageProps>(new(session, stale)),
        WorkbenchView.Tools => Microsoft.UI.Reactor.Factories.Component<
            ToolCenterWorkspacePage, SessionPageProps>(new(session, stale)),
        WorkbenchView.Diagnostics => Microsoft.UI.Reactor.Factories.Component<
            DiagnosticsWorkspacePage, SessionPageProps>(new(session, stale)),
        _ => Microsoft.UI.Reactor.Factories.TextBlock("Unknown view")
    };
}
