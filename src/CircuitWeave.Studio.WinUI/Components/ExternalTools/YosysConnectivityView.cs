using CircuitWeave.Studio.Schematic;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using CircuitWeave.Studio.WinUI.DesignSystem;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>Native candidate bit rails; crossings are not junctions.</summary>
internal static class YosysConnectivityView
{
    public static Element Render(SchematicModule module, Action<string> selectCell,
        int? selectedBit, Action<int?> selectBit)
    {
        try
        {
            ConnectivityLayout graph = SchematicConnectivityLayout.Build(module);
            Dictionary<int, ConnectivityRail> rails = graph.Rails.ToDictionary(r => r.NetId);
            List<Element> children = new List<Element>();
            // WinUI Shape.Stroke only accepts a concrete Brush in pinned Reactor.
            // Use theme-resource-backed Border rails instead, preserving all endpoints.
            // Native colors now follow Light/Dark/HighContrast without frozen RGB.
            foreach (ConnectivityRail rail in graph.Rails)
            {
                bool highlighted = rail.NetId == selectedBit;
                children.Add(Border(Empty())
                    .Width(highlighted ? 3 : 1)
                    .Height(Math.Max(1, rail.LastY - rail.FirstY))
                    .Background(highlighted ? Theme.Accent : Theme.SecondaryText)
                    .Canvas(rail.X, rail.FirstY));
                children.Add(TextBlock(rail.NetId.ToString()).FontSize(10).Canvas(rail.X - 3, 10));
            }
            foreach (ConnectivityEndpoint endpoint in graph.Endpoints)
            {
                if (endpoint.NetId is int net)
                {
                    bool highlighted = net == selectedBit;
                    children.Add(Border(Empty())
                        .Width(Math.Max(1, Math.Abs(rails[net].X - 355)))
                        .Height(highlighted ? 3 : 1)
                        .Background(highlighted ? Theme.Accent : Theme.SecondaryText)
                        .Canvas(Math.Min(355, rails[net].X), endpoint.Y + 9));
                }
                string suffix = endpoint.NetId is int id ? " · bit #" + id : " · constant " + endpoint.Constant;
                children.Add(TextBlock(WorkbenchPreview.Text(endpoint.Label, 130) + suffix).FontSize(12).Canvas(25, endpoint.Y));
            }
            foreach (ConnectivityHeader header in graph.Headers)
            {
                if (header.IsCell)
                    children.Add(Button(WorkbenchPreview.Text(header.Label, 120), () => selectCell(header.Id))
                        .Width(330).Canvas(20, header.Y - 5));
                else
                    children.Add(TextBlock(WorkbenchPreview.Text(header.Label, 120)).Bold().Canvas(20, header.Y));
            }
            List<Element> selectors = new List<Element>();
            foreach (ConnectivityRail[] group in graph.Rails.Chunk(8))
                selectors.Add(HStack(4, group.Select(rail => (Element)Button(
                    (rail.NetId == selectedBit ? "Selected bit " : "Select bit ") + "#" + rail.NetId,
                    () => selectBit(rail.NetId))
                        .AutomationName((rail.NetId == selectedBit ? "Selected" : "Select") + " bit number " + rail.NetId)
                        .MinHeight(StudioDesignTokens.MinimumTouchTarget)
                        .WithKey("rail:" + rail.NetId)).ToArray()));
            ConnectivityEndpoint[] selectedEndpoints = selectedBit is null ? [] : graph.Endpoints.Where(x => x.NetId == selectedBit).ToArray();
            ConnectivityAliases aliases = selectedBit is null ? new ConnectivityAliases(0, Array.Empty<string>()) :
                SchematicConnectivityLayout.FindAliases(module, selectedBit.Value);
            return VStack(6,
                StudioVisuals.SectionHeader("Bit connectivity · candidate wiring", StudioDisplayStatus.StructuralOnly),
                StudioVisuals.Status(StudioDisplayStatus.NotRun),
                TextBlock("Lines crossing rails are not junctions. Only the matching labelled bit number connects; constants have no rail."),
                VStack(4, selectors.ToArray()),
                selectedBit is null ? Empty() : VStack(4,
                    TextBlock($"Selected module-local bit #{selectedBit} · {selectedEndpoints.Length} port/pin endpoints · {aliases.Total} net labels").Bold(),
                    ForEach(selectedEndpoints, endpoint => TextBlock(WorkbenchPreview.Text(endpoint.Label, 160)).WithKey(endpoint.Id)),
                    ForEach(aliases.Names.Select((name, index) => (name, index)), alias =>
                        TextBlock("Net label · " + WorkbenchPreview.Text(alias.name, 160)).WithKey("alias:" + alias.index)),
                    aliases.Total > 20 ? TextBlock("Showing first 20 net labels.") : Empty()),
                ScrollView(Canvas(children.ToArray()).Width(graph.Width).Height(graph.Height)));
        }
        catch (InvalidDataException ex)
        {
            return TextBlock("Connectivity view unavailable · " + WorkbenchPreview.Text(ex.Message, 256) + " Use the list below.");
        }
    }
}
