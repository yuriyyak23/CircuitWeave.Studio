using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record RtlUiState(RtlDocumentIdentity? Document, string Query = "",
    string GoTo = "", int Page = 0, int SelectedLine = 0,
    string Mode = "Code", string Notice = "");

/// <summary>
/// Passive, content-first presentation of exact admitted RTL preview bytes.
/// No source reads, synthesis, HDL parsing, inference or tool execution.
/// </summary>
internal sealed class RtlWorkspacePage : Component<RtlPageProps>
{
    public override Element Render()
    {
        var (stored, setState) = UseState(new RtlUiState(null));
        var documents = RtlWorkspaceProjection.From(Props.Session, Props.Revision);
        RtlArtifactDocument? selected = documents.FirstOrDefault(
            d => d.Identity == stored.Document) ?? documents.FirstOrDefault();
        RtlUiState state = selected is not null && stored.Document == selected.Identity
            ? stored : new RtlUiState(selected?.Identity);

        var code = selected?.CanDisplay == true
            ? RtlTextProjection.Create(selected.Text) : null;
        int page = Math.Clamp(state.Page, 0, (code?.Pages ?? 1) - 1);
        var hits = code?.Search(state.Query) ?? [];
        string selectedSha = selected?.Identity.Sha256 ?? "Unavailable";
        string inspectSha = selectedSha.Length == 64
            ? string.Join("\n", Enumerable.Range(0, 4).Select(i => selectedSha.Substring(i * 16, 16)))
            : UiSafetyPolicy.Preview(selectedSha, 70);
        bool netlistPublished = Props.Session?.Artifacts.Any(
            a => a.Artifact.Kind == StudioArtifactKind.YosysNetlist &&
                 a.HasDeclaredDigest && a.ActualSize > 0) == true;

        void Jump(int line)
        {
            if (code is null || line < 1 || line > code.Lines.Count) return;
            setState(state with
            {
                Page = (line - 1) / RtlTextProjection.LinesPerPage,
                SelectedLine = line, Mode = "Code", Notice = "Decoded RTL line " + line
            });
        }

        void CopyVisible()
        {
            if (code is null || selected is null) return;
            try
            {
                var clipboard = new DataPackage();
                clipboard.SetText("// CANDIDATE / UNQUALIFIED · UIv2 displayed lines only (not original bytes)\n" +
                    code.CopyDisplayedPage(page));
                Clipboard.SetContent(clipboard);
                setState(state with { Notice = "Copied displayed page only · CANDIDATE / UNQUALIFIED" });
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
                InvalidOperationException or UnauthorizedAccessException)
            {
                setState(state with { Notice = "Clipboard unavailable: " + ex.GetType().Name });
            }
        }

        return Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto],
            HStack(12,
                TextBlock("SystemVerilog / RTL").Bold().FontSize(19),
                TextBlock(Props.Stale ? "STALE · accepted prior snapshot" :
                    "CANDIDATE · UNQUALIFIED · verification NotRun")
                    .FontSize(12).Opacity(0.75)).Padding(6).Grid(row: 0, column: 0),
            (Props.Session is null
                ? WorkspaceChrome.Empty("No project",
                    "Open an accepted studio.project.json. Nothing is compiled or inferred.")
                : documents.Count == 0
                    ? WorkspaceChrome.Empty("No RTL artifact",
                        "No individually inspected SystemVerilog artifacts are present in this snapshot.")
                    : Grid(
                        columns: [GridSize.Px(195), GridSize.Star(), GridSize.Px(205)],
                        rows: [GridSize.Star()],
                        Border(ScrollView(VStack(5,
                            TextBlock("RTL artifacts").Bold().Padding(5),
                            ForEach(documents, (document, index) =>
                                Button(
                                    UiSafetyPolicy.Preview(document.Identity.ArtifactId, 70) +
                                    (document.CanDisplay ? " · Candidate" : " · Unavailable"),
                                    () => setState(new RtlUiState(document.Identity)))
                                    .AutomationName("Select exact RTL artifact " +
                                        UiSafetyPolicy.Preview(document.Identity.ArtifactId, 70))
                                    .WithKey(index.ToString())),
                            TextBlock("Search matches (decoded preview)").Bold().Padding(5),
                            hits.Count == 0 ? TextBlock(state.Query.Length == 0
                                ? "Enter a search term" : "No matches in bounded preview")
                                .FontSize(12) : Empty(),
                            ForEach(hits.Take(16), (hit, index) =>
                                Button("Line " + hit.Line + ", col " + hit.Column +
                                    " · " + UiSafetyPolicy.Preview(hit.Text, 34),
                                    () => Jump(hit.Line))
                                    .AutomationName("Go to RTL search match line " + hit.Line)
                                    .WithKey("hit-" + index))
                        ).Padding(6))).Background(Theme.CardBackground).Grid(row: 0, column: 0),
                        Grid(
                            columns: [GridSize.Star()],
                            rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto],
                            HStack(5,
                                Button("Code", () => setState(state with { Mode = "Code" }))
                                    .AutomationName("RTL code view"),
                                Button("Netlist", () => setState(state with { Mode = "Netlist" }))
                                    .AutomationName("RTL netlist availability"),
                                Button("Diff", () => setState(state with { Mode = "Diff" }))
                                    .AutomationName("RTL diff availability"),
                                TextBox(state.Query, value => setState(state with {
                                    Query = value.Length > 128 ? value[..128] : value,
                                    Mode = "Code", Page = 0
                                }), placeholderText: "Find text").Width(160)
                                    .AutomationName("Find in captured RTL"),
                                TextBox(state.GoTo, value => setState(state with {
                                    GoTo = value.Length > 8 ? value[..8] : value
                                }), placeholderText: "Line").Width(62)
                                    .AutomationName("RTL go to line number"),
                                Button("Go", () =>
                                {
                                    if (code is not null && code.TryLine(state.GoTo, out int line))
                                        Jump(line);
                                    else setState(state with { Notice = "Line outside captured preview." });
                                }).AutomationName("Go to decoded RTL line"),
                                Button("Copy visible", CopyVisible).IsEnabled(code is not null &&
                                    state.Mode == "Code")
                                    .AutomationName("Copy displayed candidate RTL lines")
                            ).Padding(4).Grid(row: 0, column: 0),
                            state.Mode != "Code"
                                ? Border(VStack(10,
                                    TextBlock(state.Mode == "Netlist" ? "Netlist unavailable" :
                                        "Diff unavailable").Bold().FontSize(17),
                                    TextBlock(state.Mode == "Netlist"
                                        ? netlistPublished
                                            ? "An inspected Yosys artifact exists, but UIv2 has no validated netlist projection. No schematic is inferred."
                                            : "No published Yosys netlist artifact in this snapshot. Nothing will be synthesized."
                                        : "Two separately selected, immutable, digest-bound RTL snapshots and a validated comparison adapter are required. No name-based diff is performed."),
                                    TextBlock("Blocked / NotRun · read-only fallback")
                                        .Opacity(0.75)
                                ).Padding(20)).Background(Theme.CardBackground)
                                    .Grid(row: 1, column: 0)
                                : code is null
                                    ? WorkspaceChrome.Empty("RTL preview unavailable",
                                        selected?.UnavailableReason ??
                                        "No matching digest-and-size-bound decoded RTL text.")
                                        .Grid(row: 1, column: 0)
                                    : Border(ScrollView(VStack(1,
                                        ForEach(code.Page(page), line =>
                                            Button(HStack(6,
                                                TextBlock(line.Number.ToString().PadLeft(5))
                                                    .Width(55).FontFamily("Cascadia Mono"),
                                                TextBlock(line.Number == state.SelectedLine ? "▶" : " ")
                                                    .Width(15),
                                                TextBlock(line.Text.Length == 0 ? " " :
                                                    UiSafetyPolicy.Preview(line.Text, 520))
                                                    .FontFamily("Cascadia Mono").FontSize(13),
                                                line.Partial ? TextBlock("… partial").Opacity(0.65) :
                                                    Empty()),
                                                () => Jump(line.Number))
                                                .AutomationName("Inspect decoded RTL line " +
                                                    line.Number + (line.Partial ? " partial" : ""))
                                                .WithKey(line.Number.ToString()))
                                    ).Padding(5))).Background(Theme.CardBackground)
                                        .Grid(row: 1, column: 0),
                            HStack(8,
                                Button("Previous", () => setState(state with { Page = page - 1,
                                    SelectedLine = 0 })).IsEnabled(code is not null && page > 0 &&
                                        state.Mode == "Code"),
                                TextBlock(code is null ? "No decoded lines" :
                                    "Lines " + (page * RtlTextProjection.LinesPerPage + 1) +
                                    "–" + Math.Min((page + 1) * RtlTextProjection.LinesPerPage,
                                        code.Lines.Count) + " of " + code.Lines.Count +
                                    (code.Partial ? " · PARTIAL PREVIEW" : "")),
                                Button("Next", () => setState(state with { Page = page + 1,
                                    SelectedLine = 0 })).IsEnabled(code is not null &&
                                        page + 1 < code.Pages && state.Mode == "Code"),
                                TextBlock(state.Notice).Opacity(0.7).FontSize(11)
                            ).Padding(5).Grid(row: 2, column: 0)
                        ).Grid(row: 0, column: 1),
                        Border(ScrollView(VStack(8,
                            TextBlock("RTL Inspector").Bold(),
                            WorkspaceChrome.Line("Artifact", selected?.Identity.ArtifactId),
                            TextBlock("SHA-256 (inspected bytes)").Bold(),
                            TextBlock(inspectSha).FontFamily("Cascadia Mono").FontSize(11)
                                .IsTextSelectionEnabled(),
                            WorkspaceChrome.Line("Bytes", selected?.Size.ToString()),
                            WorkspaceChrome.Line("Revision", selected?.Identity.Revision.ToString()),
                            WorkspaceChrome.Line("View", state.Mode),
                            WorkspaceChrome.Line("Line", state.SelectedLine == 0 ?
                                "No selection" : state.SelectedLine.ToString()),
                            TextBlock("Provenance & mapping").Bold(),
                            TextBlock("Manifest and bytes inspected; SHA is integrity, not equivalence."),
                            TextBlock(Props.Session.RtlMappingCandidates is null ?
                                "RTL→HWIR/source: Unmapped · no accepted exact relation." :
                                "RTL mapping proposals exist but are UNQUALIFIED; cross-probe blocked."),
                            TextBlock("Module / port / signal index: unavailable. No admitted RTL structure is attached to this session."),
                            TextBlock("Diagnostics").Bold(),
                            TextBlock("No published RTL line/column diagnostic contract; project-wide messages have no clickable coordinates."),
                            ForEach(Props.Session.Diagnostics.Take(8), (message, index) =>
                                TextBlock(UiSafetyPolicy.Preview(message, 140)).FontSize(11)
                                    .WithKey("diagnostic-" + index)),
                            TextBlock("Verible: Blocked here. UIv2 has no approved host/consent session; Slang/Yosys source execution is blocked.")
                        ).Padding(8))).Background(Theme.CardBackground).Grid(row: 0, column: 2)
                    )).Grid(row: 1, column: 0),
            TextBlock("Read-only decoded candidate · no RTL acceptance, synthesis, tool launch or independent verification.")
                .Opacity(0.65).FontSize(11).Padding(5).Grid(row: 2, column: 0)
        );
    }
}
