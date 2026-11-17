namespace CircuitWeave.Studio.Export.GraphLayouts;

/// <summary>
/// Graphviz's native SVG formatter prefixes a fixed SVG 1.1 public doctype.
/// Never hand a DTD to the XML parser or to WebView2. Only that byte-exact,
/// external-subset-free declaration may be removed before the strict SVG
/// sanitizer. All other DOCTYPE/ENTITY forms remain blocked.
/// </summary>
internal static class GraphvizSvgPreamble
{
    private const string StandardDoctype =
        "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\"\n" +
        " \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">";
    private const string Declaration =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>";

    public static bool TryRemoveKnownDoctype(string candidate, out string? withoutDoctype)
    {
        withoutDoctype = null;
        int position = candidate.IndexOf("<!DOCTYPE", StringComparison.OrdinalIgnoreCase);
        if (position < 0)
        {
            if (ContainsUnsafeDeclaration(candidate))
                return false;
            withoutDoctype = candidate;
            return true;
        }

        // Never normalize a DTD embedded in a document body, XML comment,
        // internal subset or arbitrary user-provided SVG. Only the fixed
        // prologue of the explicitly pinned Graphviz provider is recognized.
        if (position > 512)
            return false;
        string prefix = candidate[..position].Trim();
        if (prefix.Length != 0 && prefix != Declaration)
            return false;

        string? expected = candidate.AsSpan(position).StartsWith(
            StandardDoctype.AsSpan(), StringComparison.Ordinal)
            ? StandardDoctype
            : candidate.AsSpan(position).StartsWith(
                StandardDoctype.Replace("\n", "\r\n", StringComparison.Ordinal).AsSpan(),
                StringComparison.Ordinal)
                ? StandardDoctype.Replace("\n", "\r\n", StringComparison.Ordinal)
                : null;
        if (expected is null)
            return false;

        string suffix = candidate[(position + expected.Length)..];
        if (ContainsUnsafeDeclaration(suffix))
            return false;
        // Only XML comments/whitespace may precede the first SVG element
        // after the doctype. The XML parser remains the final authority.
        withoutDoctype = candidate.Remove(position, expected.Length);
        return true;
    }

    private static bool ContainsUnsafeDeclaration(string text) =>
        text.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("<!ENTITY", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("<![", StringComparison.OrdinalIgnoreCase);
}
