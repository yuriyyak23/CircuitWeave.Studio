using CircuitWeave.Studio.WinUI.Components;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.WinUI.Components.ExternalTools;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.ApplicationModel.DataTransfer;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.Onboarding;

internal sealed record OnboardingPanelProps(
    OnboardingFacts Facts, StudioWorkspaceSession? Workspace,
    ExternalToolStartupSettings? ToolStartup,
    IReadOnlyList<RecentPublication> Recent, bool Busy,
    string LoadStage, string LoadStatus,
    Action OpenPublication, Action<string> OpenRecent, Action ExploreArtifact,
    Action InspectTools, Action ImportTemplate, Action CancelLoad,
    Action<string> OpenPanel, Action RefreshRecent, Action Leave,
    bool HintsEnabled, Action ToggleHints);

/// <summary>
/// Task-oriented, passive first-run UI. Buttons only route to existing reader,
/// picker or explicitly controlled tool-management views. Never launches EDA.
/// </summary>
internal sealed class OnboardingPanel : Component<OnboardingPanelProps>
{
    public override Element Render()
    {
        (string selected, Action<string>? setSelected) = UseState("architecture");
        (string copyResult, Action<string>? setCopyResult) = UseState("");

        IReadOnlyList<GuidedTask> tasks = OnboardingAssessment.Tasks(Props.Facts);
        GuidedTask current = tasks.FirstOrDefault(t => t.Id == selected) ?? tasks[0];
        // Bounded, passive and in-memory. An inspection result is deliberately
        // not stored or promoted here; only Tool Center may inspect a binary.
        IReadOnlyList<ToolCenterItem> toolRows = ToolCenterProjection.Build(
            Props.ToolStartup, Props.Facts.Stale ? "STALE" : null)
            .Where(item => ToolCenterProjection.Known.Any(known =>
                string.Equals(known.Id, item.Definition.Id, StringComparison.OrdinalIgnoreCase)))
            .Take(10).ToArray();

        void CopyDiagnostics()
        {
            try
            {
                // Explicit local clipboard action. Never serializes paths, source text,
                // diagnostics from an external process, hashes or tool arguments.
                DataPackage package = new();
                package.SetText(OnboardingAssessment.SafeDiagnostics(Props.Facts));
                Clipboard.SetContent(package);
                setCopyResult("Copied sanitized local facts to clipboard. Nothing was uploaded.");
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException
                or InvalidOperationException or UnauthorizedAccessException)
            {
                setCopyResult("Clipboard unavailable; nothing was transmitted.");
            }
        }

        return ScrollView(VStack(12,
            TextBlock("Welcome · CircuitWeave Studio").Bold().FontSize(27),
            TextBlock("Start with an engineering task. This workspace inspects captured publications; it does not compile, verify or run external tools."),
            HStack(8,
                Button("Open Publication", Props.OpenPublication).IsEnabled(!Props.Busy)
                    .AutomationName("Choose a published studio project manifest"),
                Button("Explore Artifact", Props.ExploreArtifact).IsEnabled(!Props.Busy)
                    .AutomationName("Select a CircuitWeave template for read only preview"),
                Button("Inspect Tools", Props.InspectTools).AutomationName("View external tool configuration only"),
                Button("Import C# Template", Props.ImportTemplate).AutomationName("Open explicit template import wizard")),
            TextBlock("Explore Artifact opens the existing read-only CircuitWeave template preview. Other published artifacts are opened through a validated project, not arbitrary file execution.")
                .Opacity(0.7),
            (Props.LoadStatus.StartsWith("REFUSED:", StringComparison.OrdinalIgnoreCase) ||
             Props.LoadStatus.StartsWith("Cannot open", StringComparison.OrdinalIgnoreCase) ||
             Props.LoadStatus.StartsWith("Cancelled", StringComparison.OrdinalIgnoreCase))
                ? Card(VStack(4,
                    TextBlock("Last load did not accept a new publication — previous snapshot retained").Bold(),
                    TextBlock(WorkbenchPreview.Text(Props.LoadStatus, 320)),
                    Button("Choose another publication", Props.OpenPublication).IsEnabled(!Props.Busy)
                        .AutomationName("Choose a new publication after refused or cancelled load")))
                : Empty(),
            Props.Facts.Stale ? TextBlock("STALE: displayed objects belong to a previous accepted capture; refresh before opening a guided task.").Bold()
                : Empty(),
            Props.Busy ? Card(VStack(6,
                TextBlock("Loading candidate publication · in progress").Bold(),
                TextBlock("Current stage: " + WorkbenchPreview.Text(Props.LoadStage, 160))
                    .AutomationName("Read-only publication load progress stage"),
                TextBlock("The last accepted snapshot remains visible. Cancel does not replace it."),
                Button("Cancel loading", Props.CancelLoad).AutomationName("Cancel current project load")
            )) : Empty(),
            Card(VStack(6,
                TextBlock("Recent Publications · local preferences").Bold().FontSize(18),
                TextBlock("Availability is checked when Welcome opens. Opening any entry always performs full publication validation again; missing entries are never silently substituted."),
                Props.Recent.Count == 0
                    ? TextBlock("No recent validated publication stored. Choose Open Publication.")
                    : VStack(4, ForEach(Props.Recent.Take(6), entry =>
                        HStack(8,
                            TextBlock(WorkbenchPreview.Text(entry.Path, 130)).FontSize(12),
                            TextBlock(entry.Available ? "Available — not yet revalidated" : "Missing/Unavailable").Bold(),
                            Button("Reopen", () => Props.OpenRecent(entry.Path))
                                .IsEnabled(entry.Available && !Props.Busy)
                                .AutomationName("Revalidate and open recent publication"))
                        .WithKey(entry.Path))),
                Button("Recheck availability", Props.RefreshRecent).AutomationName("Refresh recent publication availability")
            )),
            Card(VStack(8,
                TextBlock("Choose a guided engineering task").Bold().FontSize(19),
                ForEach(tasks, task =>
                    HStack(10,
                        Button(task.Title, () => setSelected(task.Id))
                            .AutomationName("Show guide for " + task.Title),
                        TextBlock(task.Status).FontSize(12))
                    .WithKey(task.Id)),
                TextBlock("Guide · " + current.Title).Bold().FontSize(17),
                TextBlock(current.Status).Bold(),
                TextBlock(current.Reason),
                TextBlock("1 · Choose a publication: " +
                    (Props.Facts.Project ? "Accepted read-only snapshot" : "NoProject / NotAvailable")),
                TextBlock("2 · Choose published object: " +
                    (Props.Facts.Graph ? "Graph nodes available" : "NotAvailable — no HWIR nodes")),
                TextBlock("3 · Exact source relation: " +
                    (Props.Facts.ExactSourceRelations ? "Producer mappings present; inspect source map for exact identity" :
                        "NotAvailable — missing producer relation, no inferred matching")),
                TextBlock("4 · Raw artifact / evidence: " +
                    (Props.Facts.ArtifactCount > 0 ? "Published artifact inventory available" : "NotAvailable")),
                TextBlock("5 · Limitations: " + current.NextStep),
                current.Id == "physical" && Props.Facts.PhysicalCandidateCount > 0
                    ? TextBlock("Physical report candidate count: " + Props.Facts.PhysicalCandidateCount +
                        ". Published digest is checked, but parsed numeric metrics are NOT available without an independent binding.")
                    : Empty(),
                current.Id == "source" && Props.Workspace?.SourceInventory is { Symbols.Count: > 0 } inventory
                    ? VStack(4,
                        TextBlock("Captured source-only inventory · first 20 published symbols · Unqualified").Bold(),
                        ForEach(inventory.Symbols.Take(20), symbol =>
                            TextBlock(WorkbenchPreview.Text(symbol.Kind, 64) + " · " +
                                WorkbenchPreview.Text(symbol.Assembly, 96) + " · " +
                                WorkbenchPreview.Text(symbol.Symbol, 160))
                                .WithKey(symbol.Assembly + "|" + symbol.Symbol)),
                        inventory.Symbols.Count > 20
                            ? TextBlock("Preview truncated at 20; remaining symbols are not absent.")
                            : Empty())
                    : Empty(),
                TextBlock("Independent qualification: not assessed by this guide. Preserve original NotRun/Unqualified/Blocked/Verified scopes in evidence views; navigation never upgrades trust."),
                current.CanOpen
                    ? Button(current.Id == "physical"
                            ? "Inspect published physical candidates (passive)" :
                              "Open " + current.TargetPanel + " (passive)",
                        () => Props.OpenPanel(current.TargetPanel))
                        .IsEnabled(!Props.Busy)
                        .AutomationName("Open read only " + current.TargetPanel)
                    : Button("Unavailable — check prerequisites", () => { }).IsEnabled(false)
                        .AutomationName("Task is unavailable or blocked"),
                !Props.Facts.Project
                    ? Button("Choose publication", Props.OpenPublication).IsEnabled(!Props.Busy) : Empty()
            )),
            Card(VStack(5,
                TextBlock("Prerequisites and workflow status").Bold().FontSize(19),
                ForEach(OnboardingAssessment.Prerequisites(Props.Facts).Select((text, index) => (text, index)),
                    row => TextBlock(row.text).WithKey("prerequisite-" + row.index)),
                TextBlock("Status map: passive inspect = local read-only panel; explicit run = a separate approval-controlled operation; blocked = no execution available."),
                TextBlock("Configured / downloaded / inspected / approved are different states. This welcome screen does not approve tools, inspect binaries or grant permission."),
                TextBlock("Selected Tool Center capability states (passive, current profile; no live binary inspection):").Bold(),
                ForEach(toolRows, item => TextBlock(
                        WorkbenchPreview.Text(item.Definition.Title, 72) + " · " + item.Label +
                        (item.Stage == ToolCenterStage.Blocked
                            ? " · BLOCKED — use Tool Center for safe explanation"
                            : " · No execution permission implied"))
                    .WithKey(item.Definition.Id)),
                Button("Open Tool Center for per-tool prerequisites", Props.InspectTools)
                    .AutomationName("Open passive Tool Center"),
                Button("Inspect pins and runtime declarations", Props.InspectTools)
                    .AutomationName("Inspect external tool configuration and pins only")
            )),
            Card(VStack(6,
                HStack(8,
                    TextBlock("Getting started · keyboard and terms").Bold().FontSize(18),
                    Button(Props.HintsEnabled ? "Hide hints" : "Show hints", Props.ToggleHints)
                        .AutomationName("Toggle onboarding hints")),
                Props.HintsEnabled ? VStack(4,
                    TextBlock("Keyboard: Tab / Shift+Tab changes focus; Enter activates the focused button. File picker uses native controls."),
                    TextBlock("Workbench shortcuts: Ctrl+P Quick Open; Ctrl+Shift+P Commands; Ctrl+F Find; Ctrl+Tab next tab; Alt+Left/Right history; F12 definition; Escape closes transient panels. These are UI actions, not tool execution."),
                    TextBlock("HWIR — Hardware Intermediate Representation; a structural graph is not an independently proved circuit."),
                    TextBlock("RTL — Register-Transfer Level, a published design artifact; availability is not verification."),
                    TextBlock("PDK — Process Design Kit; process-specific constraints and libraries need exact identity."),
                    TextBlock("SPEF — Standard Parasitic Exchange Format; RC data requires valid corner and matching physical identity."),
                    TextBlock("NotRun — required operation or check has not run."),
                    TextBlock("Unqualified — available observation without independent accepted proof."),
                    TextBlock("Blocked — policy, data, identity or prerequisite prevents the operation.")
                ) : TextBlock("Hints disabled in local UI preferences; this does not alter the publication."))),
            Card(VStack(6,
                TextBlock("Copy diagnostics · local only").Bold().FontSize(18),
                TextBlock("Copies only availability booleans and bounded counts. No project paths, file content, SHA hashes, tool commands, logs or secrets; never contacts a server."),
                Button("Copy sanitized diagnostics", CopyDiagnostics)
                    .AutomationName("Copy sanitized configuration diagnostics locally"),
                TextBlock(copyResult)
            )),
            Button("Continue to current workspace", Props.Leave)
                .AutomationName("Return to existing read only workbench")
        ).Padding(20));
    }
}
