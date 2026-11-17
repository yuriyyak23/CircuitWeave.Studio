namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>
/// UI-only state. A new validated publication resets document selection and never
/// permits a tab or selected object from the prior publication to become evidence.
/// </summary>
public sealed record DocumentWorkspace(
    IReadOnlyList<WorkbenchView> Tabs,
    WorkbenchView Active,
    long Revision)
{
    public const int MaxTabs = 16;

    public static DocumentWorkspace Initial { get; } =
        new([WorkbenchView.Overview], WorkbenchView.Overview, 0);

    public DocumentWorkspace Open(WorkbenchView view)
    {
        if (!Enum.IsDefined(view)) return this;
        if (Tabs.Contains(view)) return this with { Active = view };
        if (Tabs.Count >= MaxTabs) return this;
        return this with { Tabs = [.. Tabs, view], Active = view };
    }

    public DocumentWorkspace Activate(WorkbenchView view) =>
        Tabs.Contains(view) ? this with { Active = view } : this;

    public DocumentWorkspace Close(WorkbenchView view)
    {
        if (view == WorkbenchView.Overview || !Tabs.Contains(view)) return this;
        WorkbenchView[] rest = Tabs.Where(x => x != view).ToArray();
        return this with
        {
            Tabs = rest,
            Active = Active == view ? rest[^1] : Active
        };
    }

    public DocumentWorkspace NewSnapshot() =>
        new([WorkbenchView.Overview], WorkbenchView.Overview, checked(Revision + 1));
}

