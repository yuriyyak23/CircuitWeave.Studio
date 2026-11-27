using CircuitWeave.Studio.SourceExport;
using CircuitWeave.Studio.UIv2.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;

namespace CircuitWeave.Studio.UIv2.Import;

/// <summary>Passive project/source selection and draft export, with explicitly approved read roots.</summary>
internal static class HardwareSourceExportDialog
{
    private static int _active;

    public static async Task ShowAsync(Window owner, Func<string?> acceptedPath)
    {
        if (Interlocked.Exchange(ref _active, 1) != 0) return;
        try
        {
            if (owner.Content is not FrameworkElement root || root.XamlRoot is null) return;
            string? input = await PickInputAsync(owner);
            if (input is null) return;
            await ShowWorkspaceAsync(owner, input, acceptedPath);
        }
        catch (Exception ex)
        {
            if (owner.Content is FrameworkElement root && root.XamlRoot is not null)
                await new ContentDialog { XamlRoot = root.XamlRoot, Title = "Import unavailable", Content = ex.Message, CloseButtonText = "Close" }.ShowAsync();
        }
        finally { Interlocked.Exchange(ref _active, 0); }
    }

    private static async Task<string?> PickInputAsync(Window owner)
    {
        var picker = new FileOpenPicker(owner.AppWindow.Id);
        foreach (string extension in new[] { ".sln", ".slnx", ".csproj" }) picker.FileTypeFilter.Add(extension);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    private static async Task ShowWorkspaceAsync(Window owner, string input, Func<string?> acceptedPath)
    {
        var window = new Window { Title = "C# source import — CircuitWeave Studio" };
        window.AppWindow.Resize(new SizeInt32(1000, 800));
        string workspaceRoot = Path.GetDirectoryName(Path.GetFullPath(input))!;
        var additionalRoots = new List<string>();
        var selected = new HashSet<(string Project, string File)>();
        WorkspaceInventory? inventory = null;
        ExportPlan? plan = null;
        string? destination = null;
        string? destinationError = null;
        bool busy = false, updating = false, closed = false;
        int page = 0;
        const int PageSize = 80;
        using var cancellation = new CancellationTokenSource();
        CancellationToken token = cancellation.Token;
        var completion = new TaskCompletionSource<object?>();
        var diagnosticLines = new List<string>();
        var operationHistory = new List<string>();
        string? resultPath = null;
        string exportOutcome = "Export has not been attempted.";

        var inputText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var scopeText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Choose a read scope and select Analyze. Nothing is built or executed." };
        var summary = new TextBlock { Text = "No files selected.", TextWrapping = TextWrapping.Wrap };
        var exportHint = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var results = new ListView { MinHeight = 120, SelectionMode = ListViewSelectionMode.None, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(results, "Discovery diagnostics and export plan");
        var rows = new ListView { MinHeight = 160, SelectionMode = ListViewSelectionMode.None, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(rows, "Projects and C sharp source files");
        var selectAll = new Button { Content = "Select all files" };
        var clear = new Button { Content = "Clear selection" };
        var previousPage = new Button { Content = "Previous" };
        var nextPage = new Button { Content = "Next" };
        var pageText = new TextBlock();
        var analyze = new Button { Content = "Analyze projects" };
        var chooseRoot = new Button { Content = "Choose read root" };
        var addRoot = new Button { Content = "Add read root" };
        var chooseInput = new Button { Content = "Choose input" };
        var chooseDestination = new Button { Content = "Export folder…" };
        var prepare = new Button { Content = "Review draft plan" };
        var export = new Button { Content = "Export draft", IsEnabled = false };
        var copyDiagnostics = new Button { Content = "Copy diagnostics" };
        var copyResult = new Button { Content = "Copy result path", IsEnabled = false };
        var openResult = new Button { Content = "Open export folder", IsEnabled = false };
        var close = new Button { Content = "Close" };
        var resultText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var destinationText = new TextBlock { Text = "Export folder: not selected", TextWrapping = TextWrapping.Wrap };
        var buttons = new[] { selectAll, clear, previousPage, nextPage, analyze, chooseRoot, addRoot, chooseInput, chooseDestination, prepare, export };
        var projectChecks = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
        var fileChecks = new Dictionary<(string Project, string File), CheckBox>();

        void UpdateExportState()
        {
            export.IsEnabled = !busy && plan is not null && destination is not null && destinationError is null;
            exportHint.Text = busy ? "Working…" : destinationError is not null ? destinationError : selected.Count == 0
                ? "Select one or more source files, then review the draft plan."
                : plan is null ? "Next: select Review draft plan to inspect dependencies and files."
                : destination is null ? "Next: choose an export folder outside the approved read roots."
                : "Review the plan below, then select Export draft.";
        }
        void ValidateDestination()
        {
            destinationError = null;
            if (destination is not null)
            {
                try
                {
                    PassiveSourceExport.ValidateDestination(new WorkspaceScope(workspaceRoot, additionalRoots), destination, acceptedPath());
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    destinationError = "Export folder unavailable: " + ex.Message + " Choose a folder outside all approved read roots and publications.";
                }
            }
            UpdateExportState();
        }

        void RefreshScope()
        {
            inputText.Text = "Input: " + input;
            scopeText.Text = "Read root to approve: " + workspaceRoot +
                (additionalRoots.Count == 0 ? "" : "\nAdditional read roots: " + string.Join("; ", additionalRoots));
        }
        void SetBusy(bool value)
        {
            busy = value;
            foreach (var button in buttons) button.IsEnabled = !value;
            rows.IsEnabled = !value;
            UpdateExportState();
        }
        void InvalidatePlan()
        {
            plan = null;
            resultPath = null; resultText.Text = ""; copyResult.IsEnabled = false; openResult.IsEnabled = false;
            exportOutcome = "Export has not been attempted for the current selection.";
            summary.Text = $"Selected source files: {selected.Count}. Required dependencies may add files to the export.";
            UpdateExportState();
        }
        void UpdateProjectChecks()
        {
            updating = true;
            foreach (var (project, check) in projectChecks)
            {
                var files = inventory?.Projects.First(p => StringComparer.OrdinalIgnoreCase.Equals(p.Path, project)).SourceFiles ?? [];
                int count = files.Count(f => selected.Contains((project, f)));
                check.IsChecked = files.Length == 0 || count == 0 ? false : count == files.Length ? true : null;
            }
            updating = false;
        }
        void Populate(bool changed = true)
        {
            updating = true;
            rows.Items.Clear(); projectChecks.Clear(); fileChecks.Clear();
            var entries = inventory?.Projects.SelectMany(p =>
                new[] { (Project: p, File: (string?)null) }.Concat(p.SourceFiles.Select(f => (Project: p, File: (string?)f)))).ToArray() ?? [];
            int pages = Math.Max(1, (entries.Length + PageSize - 1) / PageSize);
            page = Math.Clamp(page, 0, pages - 1);
            pageText.Text = $"Page {page + 1} / {pages}";
            foreach (var entry in entries.Skip(page * PageSize).Take(PageSize))
            {
                var project = entry.Project;
                if (entry.File is null)
                {
                var projectLabel = new TextBlock { Text = Path.GetFileName(project.Path), TextWrapping = TextWrapping.Wrap };
                var projectCheck = new CheckBox { Content = projectLabel, IsThreeState = true, HorizontalAlignment = HorizontalAlignment.Stretch };
                ToolTipService.SetToolTip(projectCheck, project.Path);
                AutomationProperties.SetName(projectCheck, "Select project " + project.Path);
                projectChecks[project.Path] = projectCheck;
                rows.Items.Add(projectCheck);
                projectCheck.Click += (_, _) =>
                {
                    if (updating || busy) return;
                    bool on = projectCheck.IsChecked == true;
                    foreach (string sourceFile in project.SourceFiles)
                    { var projectKey = (project.Path, sourceFile); if (on) selected.Add(projectKey); else selected.Remove(projectKey); }
                    Populate();
                };
                continue;
                }
                string file = entry.File;
                    var key = (project.Path, file);
                    var fileLabel = new TextBlock { Text = Path.GetRelativePath(Path.GetDirectoryName(project.Path)!, file), TextWrapping = TextWrapping.Wrap };
                    var fileCheck = new CheckBox { Content = fileLabel, Margin = new Thickness(20, 0, 0, 0), IsChecked = selected.Contains(key), HorizontalAlignment = HorizontalAlignment.Stretch };
                    ToolTipService.SetToolTip(fileCheck, file);
                    AutomationProperties.SetName(fileCheck, "Select source file " + file);
                    fileChecks[key] = fileCheck;
                    fileCheck.Checked += (_, _) => { if (updating || busy) return; selected.Add(key); InvalidatePlan(); UpdateProjectChecks(); };
                    fileCheck.Unchecked += (_, _) => { if (updating || busy) return; selected.Remove(key); InvalidatePlan(); UpdateProjectChecks(); };
                    rows.Items.Add(fileCheck);
            }
            updating = false; UpdateProjectChecks(); if (changed) InvalidatePlan();
        }
        void InvalidateInventory()
        {
            inventory = null; page = 0; selected.Clear(); rows.Items.Clear(); results.Items.Clear(); diagnosticLines.Clear();
            projectChecks.Clear(); fileChecks.Clear(); InvalidatePlan();
        }
        void ShowIssues(IEnumerable<InventoryIssue> issues)
        {
            results.Items.Clear();
            diagnosticLines.Clear();
            foreach (var issue in issues)
                diagnosticLines.Add($"{issue.Code}: {issue.Message}\n{issue.ReferringProject} → {issue.OriginalReference}\n{issue.ResolvedPath}");
            foreach (string line in diagnosticLines.Take(200))
                results.Items.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
            if (diagnosticLines.Count > 200) results.Items.Add("Further diagnostics omitted from this view; Copy diagnostics includes all entries.");
        }
        void ShowError(Exception ex)
        {
            results.Items.Clear();
            diagnosticLines.Add(ex.ToString());
            results.Items.Add(new TextBlock { Text = ex.ToString(), TextWrapping = TextWrapping.Wrap });
            status.Text = "Action failed. See the details below.";
        }
        void RefreshPlannedOutput()
        {
            if (plan is null || destination is null || destinationError is not null) return;
            try
            {
                string expected = PassiveSourceExport.DestinationPath(plan, destination);
                if (Directory.Exists(expected) || File.Exists(expected))
                {
                    resultText.Text = "An export already exists at:\n" + expected +
                        "\nIt will not be overwritten. Choose another export folder to save this plan again.";
                    export.IsEnabled = false;
                }
                else
                    resultText.Text = "Output will be saved in a new subfolder:\n" + expected +
                        "\nSelect Export draft to write these files.";
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or NotSupportedException)
            {
                resultText.Text = "Cannot determine output path: " + ex.Message;
            }
        }
        async Task<string?> PickFolder()
        {
            SetBusy(true);
            try { return await ImportTemplatePicker.PickDestinationAsync(window); }
            catch (Exception ex) { if (!closed) ShowError(ex); return null; }
            finally { if (!closed) SetBusy(false); }
        }
        RefreshScope();
        chooseInput.Click += async (_, _) =>
        {
            if (busy) return;
            string? picked;
            SetBusy(true);
            try { picked = await PickInputAsync(window); }
            catch (Exception ex) { if (!closed) ShowError(ex); return; }
            finally { if (!closed) SetBusy(false); }
            if (picked is null || closed) return;
            input = picked; workspaceRoot = Path.GetDirectoryName(Path.GetFullPath(input))!; additionalRoots.Clear();
            InvalidateInventory(); RefreshScope(); ValidateDestination(); status.Text = "Confirm the displayed read root by selecting Analyze projects.";
        };
        chooseRoot.Click += async (_, _) =>
        {
            if (busy) return;
            string? picked = await PickFolder();
            if (picked is null || closed) return;
            workspaceRoot = picked; InvalidateInventory(); RefreshScope(); ValidateDestination();
            status.Text = "Read root changed. Select Analyze projects to approve and scan it.";
        };
        addRoot.Click += async (_, _) =>
        {
            if (busy) return;
            string? picked = await PickFolder();
            if (picked is null || closed) return;
            if (!additionalRoots.Contains(picked, StringComparer.OrdinalIgnoreCase)) additionalRoots.Add(picked);
            InvalidateInventory(); RefreshScope(); ValidateDestination(); status.Text = "Read roots changed. Select Analyze projects to approve and scan them.";
        };
        chooseDestination.Click += async (_, _) =>
        {
            if (busy) return;
            string? picked = await PickFolder();
            if (picked is null || closed) return;
            resultPath = null; resultText.Text = ""; copyResult.IsEnabled = false; openResult.IsEnabled = false;
            exportOutcome = "Export has not been attempted for the selected destination.";
            destination = picked; destinationText.Text = "Export folder: " + destination;
            ValidateDestination();
            RefreshPlannedOutput();
        };
        analyze.Click += async (_, _) =>
        {
            if (busy) return;
            SetBusy(true); InvalidateInventory();
            try
            {
                var scope = new WorkspaceScope(workspaceRoot, additionalRoots);
                status.Text = "Discovering projects and files without executing MSBuild…";
                var found = await Task.Run(() => WorkspaceInventoryReader.Discover(input, scope, token), token);
                if (closed) return;
                inventory = found; Populate(); ShowIssues(found.Issues);
                status.Text = $"Found {found.Projects.Length} projects and {found.Issues.Length} issues. Select projects or files. Read roots are distinct from the export folder.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!closed) ShowError(ex); }
            finally { if (!closed) SetBusy(false); }
        };
        selectAll.Click += (_, _) => { if (busy || inventory is null) return; foreach (var project in inventory.Projects) foreach (var file in project.SourceFiles) selected.Add((project.Path, file)); Populate(); };
        clear.Click += (_, _) => { if (busy) return; selected.Clear(); Populate(); };
        previousPage.Click += (_, _) => { if (!busy) { page--; Populate(false); } };
        nextPage.Click += (_, _) => { if (!busy) { page++; Populate(false); } };
        prepare.Click += async (_, _) =>
        {
            if (busy) return;
            if (inventory is null || selected.Count == 0) { status.Text = "Analyze first, then select at least one source file."; return; }
            if (inventory.Issues.Any(i => i.Code != "CWSE2004")) { status.Text = "Draft preparation is blocked by inventory issues. Review the diagnostics below."; return; }
            resultPath = null; resultText.Text = ""; copyResult.IsEnabled = false; openResult.IsEnabled = false;
            SetBusy(true); plan = null;
            try
            {
                var scope = new WorkspaceScope(workspaceRoot, additionalRoots);
                var selection = selected.ToArray();
                status.Text = "Analyzing source types and required dependencies…";
                var prepared = await Task.Run(() =>
                {
                    var scan = PassiveSourceExport.Scan(input, scope, token);
                    var ids = SourceSelection.GetTypeIdsForFiles(scan, selection);
                    return (Plan: PassiveSourceExport.Plan(scan, ids, token), Diagnostics: scan.Diagnostics);
                }, token);
                if (closed) return;
                plan = prepared.Plan; results.Items.Clear(); diagnosticLines.Clear();
                foreach (var warning in inventory.Issues)
                    diagnosticLines.Add($"Advisory {warning.Code}: {warning.Message} {warning.ReferringProject} → {warning.OriginalReference} ({warning.ResolvedPath})");
                diagnosticLines.Add("Advisory analysis only: project package references are not resolved. CS diagnostics can reflect missing references and do not block draft export.");
                foreach (var diagnostic in prepared.Diagnostics)
                    diagnosticLines.Add("Advisory analysis: " + diagnostic);
                foreach (var required in plan.Preview.Required)
                    diagnosticLines.Add("Required dependency: " + required);
                foreach (var file in plan.Preview.Files)
                    diagnosticLines.Add("Export file: " + file.Project + " · " + file.Source + " → " + file.Target);
                foreach (var line in diagnosticLines.Take(200))
                    results.Items.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
                if (diagnosticLines.Count > 200) results.Items.Add("Further entries omitted from view; Copy diagnostics includes all entries.");
                status.Text = $"Draft plan: {plan.Preview.Roots.Length} selected types, {plan.Preview.Required.Length} required dependency types, {plan.Preview.Files.Length} output files. Analysis diagnostics are advisory; dependencies may be incomplete. Compiler not run.";
                exportOutcome = "Export has not been attempted for the current plan.";
                RefreshPlannedOutput();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!closed) ShowError(ex); }
            finally { if (!closed) { SetBusy(false); RefreshPlannedOutput(); } }
        };
        export.Click += async (_, _) =>
        {
            if (busy || plan is null || destination is null) return;
            ValidateDestination();
            if (destinationError is not null) { exportOutcome = "Export blocked: " + destinationError; return; }
            SetBusy(true);
            try
            {
                var currentPlan = plan; string currentDestination = destination; string? publication = acceptedPath();
                string expected = PassiveSourceExport.DestinationPath(currentPlan, currentDestination);
                exportOutcome = "Export started. Expected output folder: " + expected;
                operationHistory.Add(exportOutcome);
                status.Text = "Exporting draft files…";
                resultText.Text = exportOutcome;
                string output = await Task.Run(() => PassiveSourceExport.WriteDraft(currentPlan, currentDestination, publication, token), token);
                if (!closed)
                {
                    resultPath = output; copyResult.IsEnabled = true; openResult.IsEnabled = true;
                    resultText.Text = "Draft source export saved to: " + output + "\nContains selected C# source files and export-manifest.json. No .csproj or Studio project was imported. Compiler not run.";
                    exportOutcome = "Export completed. Output folder: " + output;
                    operationHistory.Add(exportOutcome);
                    status.Text = "Draft source export completed. CompilerHandoffBlocked."; plan = null;
                }
            }
            catch (OperationCanceledException ex) { if (!closed) { exportOutcome = "Export cancelled: " + ex.Message; operationHistory.Add(exportOutcome); resultText.Text = exportOutcome; status.Text = "Export cancelled."; } }
            catch (Exception ex) { if (!closed) { exportOutcome = "Export failed: " + ex; operationHistory.Add(exportOutcome); resultText.Text = exportOutcome; ShowError(ex); } }
            finally { if (!closed) SetBusy(false); }
        };
        static Grid TwoButtons(Button first, Button second)
        {
            var grid = new Grid { ColumnSpacing = 6 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            first.HorizontalAlignment = HorizontalAlignment.Stretch;
            second.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(second, 1);
            grid.Children.Add(first); grid.Children.Add(second);
            return grid;
        }
        copyDiagnostics.Click += (_, _) =>
        {
            try
            {
                var data = new DataPackage();
                data.SetText("Input: " + input + "\nRead root: " + workspaceRoot + "\nAdditional roots: " +
                    string.Join("; ", additionalRoots) + "\nExport folder: " + (destination ?? "not selected") +
                    "\nDestination validation: " + (destinationError ?? "no current error") + "\n" + exportOutcome +
                    "\n" + status.Text + "\n\nExport history:\n" + string.Join("\n", operationHistory) +
                    "\n\n" + string.Join("\n\n", diagnosticLines));
                Clipboard.SetContent(data); status.Text = "Diagnostics copied to clipboard.";
            }
            catch (Exception ex) { ShowError(ex); }
        };
        copyResult.Click += (_, _) =>
        {
            if (resultPath is null) return;
            try { var data = new DataPackage(); data.SetText(resultPath); Clipboard.SetContent(data); status.Text = "Export path copied to clipboard."; }
            catch (Exception ex) { ShowError(ex); }
        };
        openResult.Click += async (_, _) =>
        {
            if (resultPath is null || destination is null) return;
            try
            {
                PassiveSourceExport.ValidateDestination(new WorkspaceScope(workspaceRoot, additionalRoots), destination, acceptedPath());
                if (!StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(resultPath), Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination))) ||
                    (File.GetAttributes(resultPath) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The export folder is no longer the expected local directory.");
                var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(resultPath);
                if (!await Windows.System.Launcher.LaunchFolderAsync(folder))
                    throw new IOException("Windows could not open the export folder.");
            }
            catch (Exception ex) { if (!closed) ShowError(ex); }
        };
        close.Click += (_, _) => window.Close();

        var header = new StackPanel { Spacing = 6 };
        header.Children.Add(inputText); header.Children.Add(scopeText);
        header.Children.Add(new TextBlock { Text = "Analyze approves the displayed folders for reading. Passive inventory is incomplete; no MSBuild, restore or compiler is run.", TextWrapping = TextWrapping.Wrap });
        header.Children.Add(TwoButtons(chooseInput, chooseRoot)); header.Children.Add(TwoButtons(addRoot, analyze));
        header.Children.Add(status); header.Children.Add(TwoButtons(selectAll, clear));
        header.Children.Add(TwoButtons(previousPage, nextPage)); header.Children.Add(pageText); header.Children.Add(summary);
        var controls = new StackPanel { Spacing = 6 };
        controls.Children.Add(prepare); controls.Children.Add(TwoButtons(chooseDestination, export));
        controls.Children.Add(destinationText); controls.Children.Add(exportHint); controls.Children.Add(resultText);

        var body = new Grid { Padding = new Thickness(16), RowSpacing = 6 };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var headerScroll = new ScrollViewer { Content = header, MaxHeight = 240, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(headerScroll, 0); body.Children.Add(headerScroll);
        Grid.SetRow(rows, 1); body.Children.Add(rows);
        Grid.SetRow(controls, 2); body.Children.Add(controls);
        Grid.SetRow(results, 3); body.Children.Add(results);
        var footer = new StackPanel { Spacing = 6 };
        footer.Children.Add(TwoButtons(copyDiagnostics, copyResult));
        footer.Children.Add(TwoButtons(openResult, close));
        Grid.SetRow(footer, 4); body.Children.Add(footer);
        window.Content = body;
        UpdateExportState();
        void OnOwnerClosed(object sender, WindowEventArgs e) { if (!closed) window.Close(); }
        owner.Closed += OnOwnerClosed;
        window.Closed += (_, _) => { closed = true; cancellation.Cancel(); completion.TrySetResult(null); };
        try { window.Activate(); await completion.Task; }
        finally { owner.Closed -= OnOwnerClosed; }
    }
}
