// SPDX-License-Identifier: GPL-3.0-only
using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.ApplicationModel.DataTransfer;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record VerificationDashboardProps(StudioWorkspaceSession Workspace,
    string? Warning, long SnapshotRevision, bool ProblemsFocused,
    Action<StudioFormalReportArtifactSelection?> OpenFormal);

/// <summary>Snapshot-bound, read-only evidence navigation and virtualized Problems table.</summary>
internal sealed class VerificationDashboard : Component<VerificationDashboardProps>
{
    public override Element Render()
    {
        (string search, Action<string>? setSearch) = UseState("");
        (int kind, Action<int>? setKind) = UseState(0);
        (bool problemsOnly, Action<bool>? setProblemsOnly) = UseState(Props.ProblemsFocused);
        (string copied, Action<string>? setCopied) = UseState("");
        (string formalHandoffStatus, Action<string>? setFormalHandoffStatus) = UseState("");
        (int reportPage, Action<int>? setReportPage) = UseState(0);
        string[] categories = ["All", "Refusal", "Import", "Status", "Stale", "Identity"];
        Ux09Projection info = UseMemo(
            () => VerificationProjection.Build(Props.Workspace, Props.Warning),
            new object[] { Props.Workspace, Props.Warning ?? "", Props.SnapshotRevision });
        IReadOnlyList<ProducerRunReceiptRow> producerReceipts =
            ProducerRunReceiptProjection.Build(Props.Workspace, Props.Warning);
        const int reportPageSize = 20;
        int reportLastPage = Math.Max(0, (info.Reports.Count - 1) / reportPageSize);
        int currentReportPage = Math.Clamp(reportPage, 0, reportLastPage);
        Ux09Problem[] rows = info.Problems.Where(p =>
            (!problemsOnly || p.IsProblem) &&
            (kind == 0 || p.Category == categories[kind]) &&
            (string.IsNullOrEmpty(search) || (p.Severity + "\n" + p.Source + "\n" +
                p.Artifact + "\n" + p.Tool + "\n" + p.Code + "\n" + p.Message)
                .Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray();

        void CopyExact(string value, string description)
        {
            try
            {
                DataPackage package = new Windows.ApplicationModel.DataTransfer.DataPackage();
                package.SetText(value);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
                setCopied?.Invoke(description + " copied · clipboard is not evidence.");
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
                                       UnauthorizedAccessException or InvalidOperationException or
                                       ArgumentException)
            { setCopied?.Invoke("Clipboard blocked: " + ex.GetType().Name); }
        }

        void OpenFormalCandidate(StudioFormalRunCandidate candidate)
        {
            try
            {
                StudioFormalReportArtifactSelection selection = StudioFormalReportArtifactSelection.Capture(
                    Props.Workspace, candidate, Props.SnapshotRevision, Props.Warning);
                Props.OpenFormal(selection);
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IOException)
            { setFormalHandoffStatus?.Invoke("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
        }

        Element Report(StudioArtifactInspection item) => VStack(3,
            TextBlock(item.Artifact.Id + " · " + item.Artifact.Kind).Bold(),
            TextBlock("Published path: " + item.Artifact.RelativePath),
            TextBlock("Inspected SHA-256: " + item.ActualSha256),
            TextBlock(VerificationProjection.DigestStatus(item)),
            TextBlock("Size: " + item.ActualSize + " bytes"),
            TextBlock("Published stage match is NOT a formal proof. No tool is executed when viewing this item."),
            TextBlock("Provenance: project " + Props.Workspace.Project.ProjectId +
                " · snapshot " + Props.Workspace.Graph.SnapshotId),
            TextBlock("Property/goal, subject, assumptions, bounds, tool identity and coverage: " +
                "Unknown / not published through this inventory; no formal proof.")
        ).Padding(8).WithKey(item.Artifact.Id);

        Element Problem(Ux09Problem problem) => Grid(
            columns: [GridSize.Px(90), GridSize.Star(), GridSize.Star(),
                GridSize.Star(), GridSize.Star(), GridSize.Px(128)],
            rows: [GridSize.Auto],
            TextBlock(problem.Severity).Grid(row: 0, column: 0),
            TextBlock(problem.Source).Grid(row: 0, column: 1),
            TextBlock(WorkbenchPreview.Text(problem.Artifact, 240)).Grid(row: 0, column: 2),
            TextBlock(problem.Tool).Grid(row: 0, column: 3),
            VStack(3, TextBlock("Published code/status: " + (problem.Code ?? "not published")),
                TextBlock(WorkbenchPreview.Text(problem.Message, 2048)),
                problem.Message.Length > 2048 ?
                    TextBlock("INCOMPLETE display · first 2048 characters; Copy message preserves exact text.") : Empty())
                .Grid(row: 0, column: 4),
            VStack(3,
                Button("Copy message", () => CopyExact(problem.Message, "Exact diagnostic message"))
                    .AutomationName("Copy exact diagnostic message"),
                Button("Copy status/code", () => CopyExact(problem.Code!, "Exact published status/code"))
                    .IsEnabled(problem.Code is not null)
                    .AutomationName("Copy exact published status or diagnostic code"),
                TextBlock("Source unmapped")).Grid(row: 0, column: 5)
        ).Padding(6).AutomationName(problem.Severity + ", " + problem.Source +
            ", " + problem.Tool + ", " + WorkbenchPreview.Text(problem.Message, 160));

        return Grid(
            columns: [GridSize.Star()],
            // preview.18 LazyVStack virtualizes; its finite star viewport is never an outer ScrollView.
            rows: [GridSize.Px(335), GridSize.Star()],
            ScrollView(VStack(10,
                TextBlock(Props.ProblemsFocused ? "Problems table" : "Verification dashboard")
                    .Bold().FontSize(20),
                TextBlock("Snapshot revision " + Props.SnapshotRevision +
                    " · read-only, no proof authority"),
                info.IncompleteProblemsPreview ?
                    TextBlock("INCOMPLETE Problems preview: first " + info.Problems.Count +
                        " of " + info.TotalProblemRecords +
                        " records; filters/search cover only this preview. Full raw reports require explicit selection.") : Empty(),
                Props.Warning is null ? Empty() : TextBlock("STALE · " + Props.Warning).Bold(),
                HStack(10,
                    VStack(3, TextBlock("Tool execution").Bold(), TextBlock(info.Execution)),
                    VStack(3, TextBlock("Evidence").Bold(), TextBlock(info.Evidence)),
                    VStack(3, TextBlock("Coverage").Bold(), TextBlock(info.Coverage)),
                    VStack(3, TextBlock("Trust").Bold(), TextBlock(info.Trust))),
                Expander("Evidence tree · producer stages (" + info.Stages.Count + ")",
                    VStack(4, TextBlock(info.BuildStateBoundToHwir
                            ? "HWIR SHA matched · producer assertions only · not independent proof."
                            : "UNVERIFIABLE: no exact bound to the active HWIR; these stages are NOT current proof."),
                        ForEach(info.Stages.Take(40).Select((stage, index) => (stage, index)), row =>
                            TextBlock(WorkbenchPreview.Text(row.stage.Stage, 160) + " · " + row.stage.Status +
                                " · UNQUALIFIED · " + WorkbenchPreview.Text(row.stage.Message, 1024))
                                .WithKey("stage:" + row.index)))),
                Expander("Producer run receipts · data-only / UNQUALIFIED (" + producerReceipts.Count + ")",
                    VStack(6,
                        TextBlock("Already captured exact-project summaries only. No receipt files are reread and no tool is started."),
                        producerReceipts.Count == 0
                            ? TextBlock("No supported producer receipt summary for this project.")
                            : Empty(),
                        ForEach(producerReceipts, row => Card(VStack(4,
                            TextBlock(WorkbenchPreview.Text(row.Title, 160)).Bold(),
                            ForEach(row.Details.Select((detail, index) => (detail, index)), item => TextBlock(
                                WorkbenchPreview.Text(item.detail, 512)).WithKey(row.Title + ":" + item.index))
                        ).AutomationName(ProducerRunReceiptAccessibility.RowName(row)))
                            .WithKey("producer-receipt:" + row.Title))
                    ).AutomationName(ProducerRunReceiptAccessibility.ExpanderName(producerReceipts.Count))),
                Expander("RTL mapping sidecar · unindexed proposal / UNQUALIFIED (" +
                    (Props.Workspace.RtlMappingCandidates?.Mappings.Count ?? 0) + ")",
                    VStack(5,
                        TextBlock(Props.Workspace.RtlMappingCandidates?.Notice ??
                            "No supported rtl-mapping-candidate.json v1 sidecar was captured for this snapshot."),
                        TextBlock("Rows are displayed as text only. The sidecar is unindexed and not manifest-SHA-pinned. Only each RTL digest is matched to exactly one captured manifest RTL artifact; project/build/source/lock/HWIR/toolchain fields are cross-checked against unindexed producer build-state, not authenticated. Target and source-symbol digests remain producer claims. No navigation or highlighting is enabled."),
                        Props.Workspace.RtlMappingCandidates is { Mappings.Count: > 100 } ?
                            TextBlock("INCOMPLETE preview · first 100 of " +
                                Props.Workspace.RtlMappingCandidates.Mappings.Count + " rows.") : Empty(),
                        ForEach((Props.Workspace.RtlMappingCandidates?.Mappings ?? Array.Empty<StudioRtlMappingCandidate>())
                            .Take(100).Select((row, index) => (row, index)), item => Card(VStack(3,
                                TextBlock("UNQUALIFIED · " + WorkbenchPreview.Text(item.row.GraphNodeId, 256) +
                                    " · instance " + WorkbenchPreview.Text(item.row.InstancePath, 256)).Bold(),
                                TextBlock("RTL " + WorkbenchPreview.Text(item.row.RtlModule, 128) + "." +
                                    WorkbenchPreview.Text(item.row.RtlSignal, 128) +
                                    (item.row.BitLow is int low && item.row.BitHigh is int high ? $" [{high}:{low}]" : "")),
                                TextBlock("Source symbol digest · producer-declared / not independently anchored · " + item.row.SourceSymbolDigest),
                                TextBlock("RTL digest · captured artifact byte match · " + item.row.RtlDigest),
                                TextBlock("Target digest · producer-declared / not independently recomputed · " + item.row.TargetDigest)
                            )).WithKey("rtl-map-candidate:" + item.index)))),
                Expander("Manifest-bound formal reports · explicit read only (" +
                    (Props.Workspace.FormalRunCandidates?.Count ?? 0) + ")",
                    VStack(6,
                        TextBlock("Choose a linked report explicitly. Studio rechecks the current project revision and exact manifest bytes; it never starts SBY/EQY/MCY."),
                        Props.Workspace.FormalRunCandidates is not { Count: > 0 } ?
                            TextBlock("No supported manifest-bound formal report candidate in this snapshot.") : Empty(),
                        ForEach((Props.Workspace.FormalRunCandidates ?? Array.Empty<StudioFormalRunCandidate>()).Take(8), candidate =>
                            Card(VStack(5,
                                TextBlock(candidate.ToolId.ToUpperInvariant() + " · scope " +
                                    WorkbenchPreview.Text(candidate.ProofScopeId, 128) + " · producer status " +
                                    WorkbenchPreview.Text(candidate.ClaimedStatus, 48)).Bold(),
                                TextBlock("Report " + WorkbenchPreview.Text(candidate.ReportArtifactId, 160) +
                                    " · SHA-256 " + candidate.ReportSha256),
                                Button("Inspect linked report", () => OpenFormalCandidate(candidate))
                                    .AutomationName("Inspect manifest-bound " + candidate.ToolId +
                                        " formal report " + candidate.ReportArtifactId + " as unqualified data")
                                    .IsEnabled(Props.Warning is null))
                            ).WithKey("formal-report:" + candidate.ArtifactId)),
                        TextBlock(formalHandoffStatus))),
                Expander("Evidence tree · inspected reports (" + info.Reports.Count + ")",
                    VStack(5,
                        TextBlock("Evidence references, not verified claims. " +
                            "Page " + (currentReportPage + 1) + " of " + (reportLastPage + 1) +
                            " · SHA status is byte integrity only."),
                        HStack(8,
                            Button("Previous evidence page", () => setReportPage?.Invoke(
                                Math.Max(0, currentReportPage - 1)))
                                .IsEnabled(currentReportPage > 0)
                                .AutomationName("Previous published verification report page"),
                            Button("Next evidence page", () => setReportPage?.Invoke(
                                Math.Min(reportLastPage, currentReportPage + 1)))
                                .IsEnabled(currentReportPage < reportLastPage)
                                .AutomationName("Next published verification report page")),
                        ForEach(info.Reports.Skip(currentReportPage * reportPageSize).Take(reportPageSize), Report))),
                Expander("Simulation / Formal / Equivalence / Coverage",
                    VStack(4,
                        TextBlock("Simulation: Unknown / NotRun · no qualified observations."),
                        TextBlock("Formal: Unknown / Unverifiable · native PASS is raw observation."),
                        TextBlock("Equivalence: Unknown / NotRun · no independent scoped relation."),
                        TextBlock("Coverage: Unknown · property, goal and scope unavailable."),
                        TextBlock("Tool receipt ≠ producer assertion ≠ observation ≠ proof ≠ UI summary."))),
                TextBlock("Chronology: " + info.Chronology),
                HStack(8,
                    Button("Open raw formal report reader", () => Props.OpenFormal(null))
                        .AutomationName("Open read-only formal report reader without running tools"),
                    Button("Copy UNQUALIFIED summary", () => CopyExact(
                        VerificationProjection.ExportUnqualifiedSummary(Props.Workspace, info),
                        "UNQUALIFIED summary"))
                        .AutomationName("Copy UI-derived summary, NOT an attestation")),
                TextBlock("Raw reader needs explicit selection; pages unchanged captured text, " +
                    "rechecks SHA and never starts formal tools."),
                TextBlock(copied),
                TextBlock("Problems: " + rows.Length + " filtered / " + info.Problems.Count +
                    " preview / " + info.TotalProblemRecords + " published records" +
                    " · virtualized LazyVStack"),
                HStack(8,
                    TextBox(search, value => setSearch?.Invoke(value),
                        placeholderText: "Search severity, source, artifact, tool or message")
                        .AutomationName("Search problems"),
                    ComboBox(categories, kind, value => setKind?.Invoke(value))
                        .AutomationName("Filter problem category"),
                    Button(problemsOnly ? "Problems only ON" : "Problems only OFF",
                        () => setProblemsOnly?.Invoke(!problemsOnly))
                        .AutomationName("Toggle problems-only filter")),
                TextBlock("Severity | Source | Artifact | Tool | Code / Message | Actions").Bold(),
                TextBlock("Source navigation blocked for opaque importer/stage diagnostics: " +
                    "they lack exact location and captured SHA. Existing Verible source excerpts " +
                    "remain available only through the separately approved, digest-checked tool panel.")
            ).Padding(12)).Grid(row: 0, column: 0),
            LazyVStack<Ux09Problem>(rows, p => p.Key, (p, _) => Problem(p))
                .AutomationName("Virtualized verification problems table")
                .Grid(row: 1, column: 0)
        ).Padding(12);
    }
}
