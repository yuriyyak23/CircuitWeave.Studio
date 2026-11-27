using System.Globalization;

namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>Filters bounded lexical preview markers only; never interprets HDL symbols.</summary>
internal static class RtlOutlineFilter
{
    internal const int MaxQueryLength = 128;

    // Label is presentation only. The original marker preview and line remain
    // unchanged for provenance, tooltips and exact navigation. Treat quoted text
    // and SystemVerilog escaped identifiers as opaque before looking for comments.
    internal static string Label(RtlTextMarker marker)
    {
        string text = marker.Preview;
        bool quoted = false, escapedIdentifier = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (escapedIdentifier)
            {
                if (char.IsWhiteSpace(ch)) escapedIdentifier = false;
                continue;
            }
            if (quoted)
            {
                if (ch == '\\' && i + 1 < text.Length) i++;
                else if (ch == '"') quoted = false;
                continue;
            }
            if (ch == '"') { quoted = true; continue; }
            if (ch == '\\') { escapedIdentifier = true; continue; }
            if (ch == '/' && i + 1 < text.Length && text[i + 1] is '/' or '*')
                return text[..i].TrimEnd();
        }
        return text.TrimEnd();
    }

    internal static IReadOnlyList<RtlTextMarker> Apply(
        IReadOnlyList<RtlTextMarker> markers, string? query)
    {
        if (query is { Length: > MaxQueryLength }) return [];
        if (string.IsNullOrWhiteSpace(query)) return markers;
        string term = query.Trim();
        return markers.Where(marker =>
            Label(marker).Contains(term, StringComparison.OrdinalIgnoreCase) ||
            marker.Line.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal))
            .ToArray();
    }
}
