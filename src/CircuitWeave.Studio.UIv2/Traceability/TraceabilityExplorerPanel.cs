using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Traceability;

internal sealed record TraceabilityExplorerProps(StudioWorkspaceSession Session,
    long Revision, bool Stale, string? DefinitionNode,
    Action<string> SelectNode, TraceabilitySnapshot? Baseline,
    Action<TraceabilitySnapshot?> PinBaseline);

/// <summary>Bounded UI-only source → HWIR rows; RTL is a candidate label, never a jump.</summary>
internal sealed class TraceabilityExplorerPanel : Component<TraceabilityExplorerProps>
{
    public override Element Render()
    {
        (string? query, Action<string> setQuery) = UseState("");
        (int page, Action<int> setPage) = UseState(0);
        (string? selectedKey, Action<string?> setSelectedKey) = UseState<string?>(null);
        TraceabilitySnapshot snapshot = UseMemo(() => TraceabilityProjector.Build(
            Props.Session, Props.Revision, Props.Stale),
            new object[] { Props.Session, Props.Revision, Props.Stale });
        string search = query ?? "";
        TraceRelationRow[] filtered = snapshot.Rows.Where(r =>
            search.Length == 0 || r.GraphNodeId?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            r.Mapping?.Source.RelativePath.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            r.Mapping?.Source.Symbol?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        int pages = Math.Max(1, (filtered.Length + TraceabilityProjector.PageSize - 1) /
            TraceabilityProjector.PageSize);
        int current = Math.Clamp(page, 0, pages - 1);
        TraceRelationRow? selected = snapshot.Rows.FirstOrDefault(r => r.Key == selectedKey) ??
            snapshot.Exact(Props.DefinitionNode);
        TraceabilityDifference? difference = Props.Baseline is null ? null :
            TraceabilityProjector.Compare(Props.Baseline, snapshot);

        Element Relation(TraceRelationRow row) => Button(
            VStack(2,
                HStack(8,
                    TextBlock(UiSafetyPolicy.Preview(row.GraphNodeId, 72)).Width(200).Bold(),
                    TextBlock(row.Status.ToString()).Width(120),
                    TextBlock(UiSafetyPolicy.Preview(row.Mapping?.Source.RelativePath, 100))),
                TextBlock("Source " + UiSafetyPolicy.Preview(row.Mapping?.Source.Symbol, 50) +
                    " → HWIR " + UiSafetyPolicy.Preview(row.GraphNodeId, 45) +
                    " → RTL candidate " + UiSafetyPolicy.Preview(row.Mapping?.RtlSignal, 35))
                    .FontSize(11),
                TextBlock(UiSafetyPolicy.Preview(row.Reason, 120)).FontSize(11).Opacity(0.75)
            ).Padding(5), () =>
            {
                setSelectedKey(row.Key);
                if (row.Status == TraceRelationStatus.ExactPublished && row.GraphNodeId is { } node &&
                    ExactSourceTargets.Resolve(Props.Session, node, Props.Revision, Props.Stale) is not null)
                    Props.SelectNode(node);
            }).AutomationName("Inspect published trace relation " +
                UiSafetyPolicy.Preview(row.GraphNodeId, 80) + ", " + row.Status)
            .WithKey(row.Key);

        return VStack(8,
            TextBlock("Traceability Explorer · read-only").Bold().FontSize(17),
            TextBlock("Source-map SHA: " + (snapshot.SourceMapSha256 ?? "NotAvailable") +
                " · default HWIR artifact SHA: " + (snapshot.GraphSha256 ?? "NotAvailable"))
                .FontSize(11),
            TextBlock("Exact " + snapshot.Rows.Count(r => r.Status == TraceRelationStatus.ExactPublished) +
                " · Ambiguous " + snapshot.Rows.Count(r => r.Status == TraceRelationStatus.Ambiguous) +
                " · total " + snapshot.TotalRows +
                (snapshot.Truncated ? " · PREVIEW TRUNCATED: cross-probe beyond bound disabled" : "") +
                " · coverage denominator Unknown").FontSize(11),
            HStack(8,
                TextBox(search, value => { setQuery(value.Length > 128 ? value[..128] : value); setPage(0); },
                    placeholderText: "Node, path or symbol").Width(260)
                    .AutomationName("Find published source-map row"),
                Button("Previous", () => setPage(Math.Max(0, current - 1)))
                    .IsEnabled(current > 0),
                TextBlock($"{current + 1}/{pages}"),
                Button("Next", () => setPage(Math.Min(pages - 1, current + 1)))
                    .IsEnabled(current + 1 < pages)
            ),
            ScrollView(VStack(4,
                filtered.Length == 0 ? TextBlock("No matching admitted correspondence.") : Empty(),
                ForEach(filtered.Skip(current * TraceabilityProjector.PageSize)
                    .Take(TraceabilityProjector.PageSize), Relation)
            )).Height(330),
            selected is null ? TextBlock("Select a row. F12 requires one SHA-bound source line.") :
                VStack(3,
                    TextBlock("Selected · " + selected.Status).Bold(),
                    TextBlock("Repository: " + UiSafetyPolicy.Preview(selected.Mapping?.Source.Repository, 100)),
                    TextBlock("Commit: " + UiSafetyPolicy.Preview(selected.Mapping?.Source.Commit, 100)),
                    TextBlock("File/line: " + UiSafetyPolicy.Preview(selected.Mapping?.Source.RelativePath, 90) +
                        ":" + (selected.Mapping?.Source.Line?.ToString() ?? "Unknown")),
                    TextBlock("Source identity SHA: " +
                        UiSafetyPolicy.Preview(selected.Mapping?.SourceIdentityDigest, 85)),
                    TextBlock("RTL hint is not an admitted net relation; no cross-stage RTL jump.")
                ),
            HStack(8,
                Button("Pin mapping baseline", () => Props.PinBaseline(snapshot))
                    .IsEnabled(snapshot.Admitted && !snapshot.Truncated),
                TextBlock(Props.Baseline is null ? "Baseline not pinned" :
                    difference is { Comparable: true } d
                        ? $"Added {d.Added} / Removed {d.Removed} · map SHA changed {d.MapShaChanged} · graph SHA changed {d.GraphShaChanged} (UI diff only)"
                        : "Pinned comparison Blocked: project/SHA/scope or bound differs.").FontSize(11)
            ),
            difference is { Comparable: true } diff ?
                TextBlock("Added nodes: " + UiSafetyPolicy.Preview(string.Join(", ", diff.AddedNodes), 160) +
                    " · removed: " + UiSafetyPolicy.Preview(string.Join(", ", diff.RemovedNodes), 160))
                    .FontSize(11) : Empty(),
            TextBlock("No source-name joining, formal proof, live file reads or EDA launch.")
                .FontSize(11).Opacity(0.8)
        ).Padding(8);
    }
}
