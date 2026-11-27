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
            var picker = new FileOpenPicker(owner.AppWindow.Id);
            foreach (string extension in new[] { ".sln", ".slnx", ".csproj" }) picker.FileTypeFilter.Add(extension);
            string? path = (await picker.PickSingleFileAsync())?.Path;
            if (path is null) return;
            SourceSnapshot scan = await Task.Run(() => PassiveSourceExport.Scan(path));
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

    private static async Task Message(FrameworkElement root, string title, string text)
    {
        var dialog = new ContentDialog { XamlRoot = root.XamlRoot, Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, CloseButtonText = "Close" };
        await dialog.ShowAsync();
    }
}
