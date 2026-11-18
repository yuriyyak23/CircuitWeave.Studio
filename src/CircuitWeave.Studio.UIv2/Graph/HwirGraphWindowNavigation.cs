using System.Globalization;
using CircuitWeave.Studio.WinUI.Components;

namespace CircuitWeave.Studio.UIv2.Graph;

internal static class HwirGraphWindowNavigation
{
    internal static int WindowCount(HwirGraphProjection.Slice? window) =>
        window is { MatchedNodes: > 0 } ? 1 + (window.MatchedNodes - 1) / HwirGraphProjection.MaxVisibleNodes : 0;

    internal static int? ParseWindow(HwirGraphProjection.Slice? window, string text)
    {
        if (text.Length is < 1 or > 10 ||
            !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ||
            number < 1 || number > WindowCount(window))
            return null;
        return number - 1;
    }
}
