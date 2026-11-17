using CircuitWeave.Studio.Contracts;
using Microsoft.UI.Reactor;
using CircuitWeave.Studio.WinUI.DesignSystem;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record HwirGraphPanelProps(StudioGraphSnapshot Graph, string? SelectedNodeId, Action<string> Select,
    StudioDensity Density = StudioDensity.Balanced, bool Ux00Pilot = true);

internal sealed class HwirGraphPanel : Component<HwirGraphPanelProps>
{
    public override Element Render()
    {
        (string query, Action<string> setQuery) = UseState("");
        (int nodePage, Action<int> setNodePage) = UseState(0);
        (int edgePage, Action<int> setEdgePage) = UseState(0);
        (int scope, Action<int> setScope) = UseState(0);
        const int nodePageSize = 40, edgePageSize = 12;
        StudioGraphSnapshot graph = Props.Graph;
        StudioGraphNode? selected = graph.Nodes.FirstOrDefault(n => n.Id == Props.SelectedNodeId);
        StudioGraphNode[] nodes = graph.Nodes.Where(n => n.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            n.Id.Contains(query, StringComparison.OrdinalIgnoreCase) || n.Kind.ToString().Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        int lastNodePage = Math.Max(0, (nodes.Length - 1) / nodePageSize);
        int currentNodePage = Math.Clamp(nodePage, 0, lastNodePage);
        StudioGraphNode[] pageNodes = nodes.Skip(currentNodePage * nodePageSize).Take(nodePageSize).ToArray();
        int selectedIndex = Array.FindIndex(pageNodes, n => n.Id == Props.SelectedNodeId);
        Dictionary<string, StudioGraphNode> byId = graph.Nodes.GroupBy(n => n.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        StudioGraphEdge[] edges = graph.Edges.Where(e => scope == 0 || (selected is not null &&
            (e.FromId == selected.Id || e.ToId == selected.Id))).ToArray();
        int lastEdgePage = Math.Max(0, (edges.Length - 1) / edgePageSize);
        int currentEdgePage = Math.Clamp(edgePage, 0, lastEdgePage);
        string Name(string id) => byId.TryGetValue(id, out StudioGraphNode? node) ? node.DisplayName : id;

        return VStack(StudioDesignTokens.SectionGap(Props.Density),
            Props.Ux00Pilot ? StudioVisuals.Status(StudioDisplayStatus.StructuralOnly) : Empty(),
            TextBlock("Структурный снимок HWIR · только чтение, без подтверждения аппаратной корректности").Opacity(0.75),
            Card(VStack(10,
                TextBlock("Узлы графа").Bold().FontSize(18),
                TextBox(query, value => { setQuery(value); setNodePage(0); }, placeholderText: "Поиск по имени, ID или типу")
                    .AutomationName("Поиск узлов HWIR"),
                TextBlock($"Найдено: {nodes.Length} из {graph.Nodes.Count} · страница {currentNodePage + 1} из {lastNodePage + 1}"),
                pageNodes.Length == 0 ?
                    StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact, "Нет узлов по фильтру",
                        "Ни один опубликованный узел не соответствует выбранному фильтру.") :
                    ComboBox(pageNodes.Select(n => n.DisplayName + " · " + n.Kind + " · " + n.Id).ToArray(), selectedIndex,
                        index => { if (index >= 0 && index < pageNodes.Length) { Props.Select(pageNodes[index].Id); setEdgePage(0); } })
                        .Header("Выберите узел").PlaceholderText("Выберите узел графа")
                        .AutomationName("Выбрать узел HWIR").ToolTip("Выбранный узел также отображается в инспекторе."),
                Props.Ux00Pilot
                    ? StudioVisuals.ContextualToolbar("HWIR node pages",
                        Button("Previous nodes", () => setNodePage(currentNodePage - 1))
                            .IsEnabled(currentNodePage > 0).AutomationName("Предыдущая страница узлов"),
                        Button("Next nodes", () => setNodePage(currentNodePage + 1))
                            .IsEnabled(currentNodePage < lastNodePage).AutomationName("Следующая страница узлов"))
                    : HStack(8,
                        Button("← Узлы", () => setNodePage(currentNodePage - 1)).IsEnabled(currentNodePage > 0).AutomationName("Предыдущая страница узлов"),
                        Button("Узлы →", () => setNodePage(currentNodePage + 1)).IsEnabled(currentNodePage < lastNodePage).AutomationName("Следующая страница узлов")),
                selected is null ? StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact,
                    "Узел не выбран", "Выберите существующий узел, чтобы увидеть детали.") :
                    Border(VStack(4,
                        TextBlock("Selected · " + selected.DisplayName).Bold(),
                        TextBlock(selected.Kind + " · " + (selected.Width is null ? "ширина не указана" : "ширина " + selected.Width)),
                        StudioVisuals.Property("ID", selected.Id, identifier: true)))
                        .Padding(12).Background(Theme.LayerFill)
                        .WithBorder(Theme.Accent, 2)
                        .CornerRadius(StudioDesignTokens.CornerRadius)
            )),
            Card(VStack(10,
                TextBlock("Связи графа").Bold().FontSize(18),
                ComboBox(["Все связи", "Связи выбранного узла"], scope, index => { setScope(index); setEdgePage(0); })
                    .Header("Показать").AutomationName("Фильтр связей HWIR")
                    .ToolTip("Связи взяты из опубликованного графа и не являются доказательством поведения."),
                scope == 1 && selected is null ? TextBlock("Сначала выберите узел.").Opacity(0.7) :
                    TextBlock($"Связей: {edges.Length} · страница {currentEdgePage + 1} из {lastEdgePage + 1}"),
                Props.Ux00Pilot
                    ? StudioVisuals.ContextualToolbar("HWIR connection pages",
                        Button("Previous connections", () => setEdgePage(currentEdgePage - 1))
                            .IsEnabled(currentEdgePage > 0).AutomationName("Предыдущая страница связей"),
                        Button("Next connections", () => setEdgePage(currentEdgePage + 1))
                            .IsEnabled(currentEdgePage < lastEdgePage).AutomationName("Следующая страница связей"))
                    : HStack(8,
                        Button("← Связи", () => setEdgePage(currentEdgePage - 1)).IsEnabled(currentEdgePage > 0).AutomationName("Предыдущая страница связей"),
                        Button("Связи →", () => setEdgePage(currentEdgePage + 1)).IsEnabled(currentEdgePage < lastEdgePage).AutomationName("Следующая страница связей")),
                edges.Length == 0 ? StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact,
                    "Нет опубликованных связей", "Связи не добавляются по сходству названий.") : VStack(),
                ForEach(edges.Skip(currentEdgePage * edgePageSize).Take(edgePageSize), edge =>
                    Border(VStack(7,
                        TextBlock(edge.Kind + (string.IsNullOrWhiteSpace(edge.Label) ? "" : " · " + edge.Label)).Bold(),
                        HStack(8, TextBlock("От").Opacity(0.65),
                            Button(Name(edge.FromId), () => Props.Select(edge.FromId)).IsEnabled(byId.ContainsKey(edge.FromId))
                                .AutomationName("Выбрать исходный узел " + edge.FromId)),
                        HStack(8, TextBlock("К").Opacity(0.65),
                            Button(Name(edge.ToId), () => Props.Select(edge.ToId)).IsEnabled(byId.ContainsKey(edge.ToId))
                                .AutomationName("Выбрать конечный узел " + edge.ToId)),
                        TextBlock(edge.FromId + " → " + edge.ToId).FontSize(11).Opacity(0.65)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    )).Padding(12).Background(Theme.LayerFill).AutomationName("Read-only published structural edge " + edge.Id + ": " +
                            edge.Kind + ", from " + edge.FromId + " to " + edge.ToId +
                            ". This edge is not independently verified.")
                        .WithKey(edge.Id))
            ))
        );
    }
}
