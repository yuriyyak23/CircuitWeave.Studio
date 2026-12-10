namespace CircuitWeave.Studio.UIv2.Navigation;

internal sealed record DocumentWorkspace(WorkbenchView[] Tabs, WorkbenchView Active)
{
    public DocumentWorkspace Open(WorkbenchView view) => this with { Tabs = Tabs.Append(view).Distinct().ToArray() };
    public DocumentWorkspace Activate(WorkbenchView view) => this with { Active = view };
}
