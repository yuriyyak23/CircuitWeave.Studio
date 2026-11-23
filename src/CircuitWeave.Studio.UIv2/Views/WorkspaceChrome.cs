using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal static class WorkspaceChrome
{
    internal static Element Header(string title, string subtitle, bool stale,
        string staleLabel = "Stale capture", string normalLabel = "Structural only") =>
        VStack(4,
            HStack(10,
                TextBlock(title).Bold().FontSize(24),
                TextBlock(stale ? staleLabel : normalLabel)
                    .FontSize(12).Opacity(0.65)),
            TextBlock(subtitle).FontSize(12).Opacity(0.7)).Padding(12);

    internal static Element Empty(string title, string detail) =>
        Border(VStack(10,
            TextBlock(title).Bold().FontSize(18),
            TextBlock(detail).Opacity(0.7)
        ).Padding(24)).Background(Theme.CardBackground);

    internal static Element Line(string key, string? value) =>
        HStack(8,
            TextBlock(key).Bold().Width(145),
            TextBlock(UiSafetyPolicy.Preview(value, 240))).Padding(5);

    internal static Element Disclaimer(string text =
        "Published observations are UNQUALIFIED. No C# ↔ RTL equivalence or hardware proof is inferred.") =>
        TextBlock(text)
            .FontSize(11).Opacity(0.65).Padding(8);
}

