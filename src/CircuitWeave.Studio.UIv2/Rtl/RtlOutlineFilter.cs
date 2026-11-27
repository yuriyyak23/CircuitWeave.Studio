using System.Globalization;

namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>Filters bounded lexical preview markers only; never interprets HDL symbols.</summary>
internal static class RtlOutlineFilter
{
    internal const int MaxQueryLength = 128;

    internal static IReadOnlyList<RtlTextMarker> Apply(
        IReadOnlyList<RtlTextMarker> markers, string? query)
    {
        if (query is { Length: > MaxQueryLength }) return [];
        if (string.IsNullOrWhiteSpace(query)) return markers;
        string term = query.Trim();
        return markers.Where(marker =>
            marker.Preview.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            marker.Line.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal))
            .ToArray();
    }
}
