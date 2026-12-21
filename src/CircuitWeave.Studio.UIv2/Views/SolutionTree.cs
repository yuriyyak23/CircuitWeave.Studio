using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.Localization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record SolutionTreeProps(string Path, string Query, Action Remove, UiLanguage Language);

internal sealed class SolutionTree : Component<SolutionTreeProps>
{
    public override Element Render()
    {
        (SolutionNode? root, Action<SolutionNode?>? setRoot) = UseState<SolutionNode?>(null);
        (IReadOnlySet<string>? collapsed, Action<IReadOnlySet<string>>? setCollapsed) = UseState<IReadOnlySet<string>>(new HashSet<string>());
        (int refresh, Action<int>? setRefresh) = UseState(0);
        string path = Props.Path;
        string T(string value) => SourceUiStrings.Translate(value, Props.Language);
        string Label(string value)
        {
            if (value.EndsWith(" · duplicate reference", StringComparison.Ordinal))
                return value[..^" · duplicate reference".Length] + T(" · duplicate reference");
            if (value.EndsWith(" · unavailable", StringComparison.Ordinal))
                return value[..^" · unavailable".Length] + T(" · unavailable");
            return T(value);
        }
        UseEffect(() =>
        {
            CancellationTokenSource cancellation = new CancellationTokenSource();
            CancellationToken token = cancellation.Token;
            setRoot(null);
            _ = Task.Run(() =>
            {
                try
                {
                    SolutionNode preview = SolutionOutline.Read(path, token);
                    ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    {
                        if (!token.IsCancellationRequested && Props.Path == path) setRoot(preview);
                    });
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            }, token);
            return () => { cancellation.Cancel(); cancellation.Dispose(); };
        }, path, refresh);

        bool filtering = Props.Query.Length > 0;
        bool Matches(SolutionNode node) =>
            node.Label.Contains(Props.Query, StringComparison.OrdinalIgnoreCase) || node.Children.Any(Matches);

        Element Row(SolutionNode node, string key, int depth, bool ancestorMatches)
        {
            bool showAll = ancestorMatches || node.Label.Contains(Props.Query, StringComparison.OrdinalIgnoreCase);
            bool canExpand = node.Children.Length > 0;
            // Roots start open. Nested nodes expand on demand.
            bool expanded = filtering || (depth == 0 ? !collapsed.Contains(key) : collapsed.Contains(key));
            return VStack(1,
                Grid(columns: [GridSize.Px(Math.Min(depth, 8) * 10), GridSize.Px(27),
                    GridSize.Px(23), GridSize.Star()], rows: [GridSize.Auto],
                    canExpand ? Button(expanded ? "\uE70D" : "\uE76C", () =>
                    {
                        HashSet<string> next = new(collapsed);
                        if (!next.Add(key)) next.Remove(key);
                        setCollapsed(next);
                    }).IsEnabled(!filtering).Width(25).Height(27).Padding(0)
                        .FontFamily("Segoe Fluent Icons").FontSize(10)
                        .AutomationName(T(expanded ? "Collapse " : "Expand ") + Label(node.Label))
                        .Grid(row: 0, column: 1) : Empty(),
                    NodeIcon(node.Kind, expanded).Grid(row: 0, column: 2),
                    TextBlock(UiSafetyPolicy.Preview(Label(node.Label), 160))
                        .FontSize(12).VAlign(VerticalAlignment.Center)
                        .TextWrapping(TextWrapping.NoWrap).TextTrimming(TextTrimming.CharacterEllipsis)
                        .ToolTip(UiSafetyPolicy.Preview(T(node.Detail ?? node.Label), 260))
                        .Grid(row: 0, column: 3)).MinHeight(27),
                canExpand && expanded ? ForEach(node.Children.Select((child, i) => (child, i))
                    .Where(pair => !filtering || showAll || Matches(pair.child)),
                    pair => Row(pair.child, key + "/" + pair.i, depth + 1, showAll)) : Empty()
            ).WithKey(key);
        }

        return VStack(3,
            HStack(4,
                TreeAction("\uE72C", T("Refresh"), () => setRefresh(refresh + 1)),
                TreeAction("\uE70E", T("Collapse all"), () => setCollapsed(new HashSet<string> { "root" }))
                    .IsEnabled(root is { Children.Length: > 0 } && !filtering),
                TreeAction("\uE711", T("Remove from list"), Props.Remove)),
            root is null ? TextBlock(T("Reading ") + Path.GetFileName(path) + "…") :
                filtering && !Matches(root) ? TextBlock(T("No matches in ") + Path.GetFileName(path)) :
                Row(root, "root", 0, false));

        ButtonElement TreeAction(string glyph, string title, Action action) =>
            Button(glyph, action).FontFamily("Segoe Fluent Icons").FontSize(12)
                .Width(30).Height(27).Padding(0).ToolTip(title)
                .AutomationName(title + " " + Path.GetFileName(path));
    }

    private static Element NodeIcon(SolutionNodeKind kind, bool expanded)
    {
        string glyph = kind switch
        {
            SolutionNodeKind.Solution => "\uE81E",
            SolutionNodeKind.Project => "\uE7B8",
            SolutionNodeKind.Folder => expanded ? "\uE838" : "\uE8B7",
            SolutionNodeKind.Dependencies => "\uE71B",
            SolutionNodeKind.Reference => "\uE8A3",
            SolutionNodeKind.SourceFile => "C#",
            _ => "\uE946"
        };
        return TextBlock(glyph)
            .FontFamily(kind == SolutionNodeKind.SourceFile ? "Segoe UI" : "Segoe Fluent Icons")
            .FontSize(kind == SolutionNodeKind.SourceFile ? 10 : 13)
            .VAlign(VerticalAlignment.Center).ToolTip(kind.ToString());
    }
}
