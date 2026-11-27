using CircuitWeave.Studio.SourceExport;
using CircuitWeave.Studio.UIv2.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace CircuitWeave.Studio.UIv2.Import;

/// <summary>Owner-bound native dialogs launched by the existing Reactor shell; no publication admission.</summary>
internal static class HardwareSourceExportDialog
{
    private static int _active;
    public static async Task ShowAsync(Window owner, Func<string?> acceptedPath)
    {
        if (Interlocked.Exchange(ref _active, 1) != 0) return;
        try
        {
            if (owner.Content is not FrameworkElement root || root.XamlRoot is null) return;
            string? path = await PickInputAsync(owner);
            if (path is null) return;
            SourceSnapshot? scan = await ScanWithScopeAsync(owner, root, path);
            if (scan is null) return;
            var choices = new ListView { SelectionMode = ListViewSelectionMode.Multiple, MaxHeight = 350 };
            AutomationProperties.SetName(choices, "Hardware source type selection");
            var search = new TextBox { PlaceholderText = "Filter by type or project" };
            AutomationProperties.SetName(search, "Filter hardware source types");
            var chosen = new HashSet<string>(StringComparer.Ordinal);
            bool refreshing = false;
            void Populate()
            {
                refreshing = true;
                choices.Items.Clear();
                foreach (var type in scan.Types.Where(t => (t.Id + " " + t.Project).Contains(search.Text, StringComparison.OrdinalIgnoreCase)))
                {
                    var item = new ListViewItem { Content = type.Id + " · " + type.Kind, Tag = type.Id };
                    choices.Items.Add(item);
                    if (chosen.Contains(type.Id)) choices.SelectedItems.Add(item);
                }
                refreshing = false;
            }
            choices.SelectionChanged += (_, e) =>
            {
                if (refreshing) return;
                foreach (var item in e.RemovedItems.OfType<ListViewItem>()) if (item.Tag is string id) chosen.Remove(id);
                foreach (var item in e.AddedItems.OfType<ListViewItem>()) if (item.Tag is string id) chosen.Add(id);
            };
            search.TextChanged += (_, _) => Populate();
            Populate();
            var body = new StackPanel { Spacing = 8 };
            body.Children.Add(new TextBlock { Text = "Passive discovery · Incomplete · CompilerNotRun", TextWrapping = TextWrapping.Wrap });
            body.Children.Add(search);
            body.Children.Add(choices);
            var select = new ContentDialog { XamlRoot = root.XamlRoot, Title = "Select hardware source types",
                Content = body, PrimaryButtonText = "Review dependencies", CloseButtonText = "Cancel" };
            if (await select.ShowAsync() != ContentDialogResult.Primary) return;
            ExportPlan plan = await Task.Run(() => PassiveSourceExport.Plan(scan, chosen));
            string? destination = await ImportTemplatePicker.PickDestinationAsync(owner);
            if (destination is null) return;
            string report = "Exact output: " + PassiveSourceExport.DestinationPath(plan, destination) + "\n\nSelected roots:\n" +
                string.Join("\n", plan.Preview.Roots) + "\n\nRequired source types:\n" +
                string.Join("\n", plan.Preview.Required) + "\n\nDependency edges:\n" +
                string.Join("\n", plan.Preview.Edges.Select(e => e.From + " → " + e.To)) +
                "\n\nFiles:\n" + string.Join("\n", plan.Preview.Files.Select(f => f.Source + " → " + f.Target + " (" + f.Bytes + " bytes)")) +
                "\n\n" + string.Join("\n", scan.Diagnostics);
            var review = new ContentDialog { XamlRoot = root.XamlRoot, Title = "Review unqualified source export",
                Content = new ScrollViewer { MaxHeight = 420, Content = new TextBlock { Text = report, TextWrapping = TextWrapping.Wrap } },
                PrimaryButtonText = "Export draft files", CloseButtonText = "Cancel" };
            if (await review.ShowAsync() != ContentDialogResult.Primary) return;
            string? publication = acceptedPath();
            string result = await Task.Run(() => PassiveSourceExport.WriteDraft(plan, destination, publication));
            await Message(root, "Exported draft", result + "\nCompilerHandoffBlocked — no compiler executed.");
        }
        catch (Exception ex)
        {
            if (owner.Content is FrameworkElement root && root.XamlRoot is not null)
                await Message(root, "Source export blocked", ex.Message);
        }
        finally { Interlocked.Exchange(ref _active, 0); }
    }

    private static async Task<string?> PickInputAsync(Window owner)
    {
        var picker = new FileOpenPicker(owner.AppWindow.Id);
        foreach (string extension in new[] { ".sln", ".slnx", ".csproj" }) picker.FileTypeFilter.Add(extension);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    // A broader scope is only used after the user explicitly confirms the displayed roots.
    // Neither selecting a project nor seeing a denied reference grants additional read access.
    private static async Task<SourceSnapshot?> ScanWithScopeAsync(Window owner, FrameworkElement root, string input)
    {
        string workspaceRoot = Path.GetDirectoryName(Path.GetFullPath(input))!;
        var additionalRoots = new List<string>();
        WorkspaceScopeException? denied = null;
        while (true)
        {
            var action = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            action.Items.Add("Analyze with these approved roots");
            action.Items.Add("Choose another workspace root");
            action.Items.Add("Approve an additional directory");
            action.Items.Add("Choose another solution or project");
            action.SelectedIndex = 0;
            AutomationProperties.SetName(action, "Workspace scope action");
            var details = new StackPanel { Spacing = 8 };
            details.Children.Add(new TextBlock { Text = "Input: " + input, TextWrapping = TextWrapping.Wrap });
            details.Children.Add(new TextBlock { Text = "Proposed workspace root: " + workspaceRoot, TextWrapping = TextWrapping.Wrap });
            if (additionalRoots.Count > 0)
                details.Children.Add(new TextBlock { Text = "Additional approved roots:\n" + string.Join("\n", additionalRoots), TextWrapping = TextWrapping.Wrap });
            details.Children.Add(new TextBlock { Text = "Only confirm folders whose contents you trust Studio to read. Discovery does not run MSBuild or the compiler.", TextWrapping = TextWrapping.Wrap });
            if (denied is not null)
                details.Children.Add(new TextBlock { Text = $"{denied.Code}: {denied.Reason}\nReferring project: {denied.ReferringProject}\nReference: {denied.OriginalReference}\nResolved path: {denied.ResolvedPath}\nApproved roots: {string.Join(", ", denied.ApprovedRoots)}\n{denied.SuggestedAction}", TextWrapping = TextWrapping.Wrap });
            details.Children.Add(action);
            var scopeDialog = new ContentDialog { XamlRoot = root.XamlRoot, Title = "Workspace read scope",
                Content = new ScrollViewer { MaxHeight = 420, Content = details },
                PrimaryButtonText = "Continue", CloseButtonText = "Cancel" };
            if (await scopeDialog.ShowAsync() != ContentDialogResult.Primary) return null;
            switch (action.SelectedIndex)
            {
                case 1:
                    string? replacement = await ImportTemplatePicker.PickDestinationAsync(owner);
                    if (replacement is not null) { workspaceRoot = replacement; denied = null; }
                    continue;
                case 2:
                    string? extra = await ImportTemplatePicker.PickDestinationAsync(owner);
                    if (extra is not null) { additionalRoots.Add(extra); denied = null; }
                    continue;
                case 3:
                    string? replacementInput = await PickInputAsync(owner);
                    if (replacementInput is not null)
                    {
                        input = replacementInput;
                        workspaceRoot = Path.GetDirectoryName(Path.GetFullPath(input))!;
                        additionalRoots.Clear();
                        denied = null;
                    }
                    continue;
            }
            try
            {
                var scope = new WorkspaceScope(workspaceRoot, additionalRoots);
                return await Task.Run(() => PassiveSourceExport.Scan(input, scope));
            }
            catch (WorkspaceScopeException ex)
            {
                denied = ex;
            }
        }
    }

    private static async Task Message(FrameworkElement root, string title, string text)
    {
        var dialog = new ContentDialog { XamlRoot = root.XamlRoot, Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, CloseButtonText = "Close" };
        await dialog.ShowAsync();
    }
}
