using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CircuitWeave.Studio.Export.GraphLayouts;

/// <summary>
/// Display permission is represented by this type, created only after a fail-closed
/// static SVG allowlist check. It is not a hardware verification marker.
/// </summary>
public sealed class SafeSvgDocument
{
    internal SafeSvgDocument(string markup) => Markup = markup;
    public string Markup { get; }
}

public static class SvgDisplaySanitizer
{
    public const string PolicyVersion = "cwstudio.s07.svg-strict/v2";
    public const int MaximumSvgBytes = 8 * 1024 * 1024;
    private const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    private static readonly HashSet<string> AllowedElements = new(StringComparer.Ordinal)
    {
        "svg", "g", "title", "desc", "defs", "path", "polygon", "polyline",
        "line", "rect", "circle", "ellipse", "text", "tspan", "clipPath",
        "linearGradient", "radialGradient", "stop", "marker"
    };

    // Do not allow style, href, scripts, animation, filter, embedded images, foreignObject or use.
    private static readonly HashSet<string> AllowedAttributes = new(StringComparer.Ordinal)
    {
        "id", "class", "version", "viewBox", "width", "height",
        "preserveAspectRatio", "transform", "fill", "stroke", "stroke-width",
        "stroke-linecap", "stroke-linejoin", "stroke-dasharray",
        "stroke-dashoffset", "fill-rule", "opacity", "fill-opacity",
        "stroke-opacity", "font-family", "font-size", "font-weight",
        "font-style", "text-anchor", "dominant-baseline", "x", "y", "x1",
        "y1", "x2", "y2", "cx", "cy", "r", "rx", "ry", "points", "d",
        "offset", "stop-color", "stop-opacity", "orient", "refX", "refY",
        "markerWidth", "markerHeight", "markerUnits", "gradientUnits",
        "gradientTransform", "spreadMethod"
    };

    public static bool TryCreate(
        string? candidateSvg, out SafeSvgDocument? safeSvg, out string diagnostic)
    {
        safeSvg = null;
        diagnostic = "Blocked: SVG did not pass static display policy.";
        if (string.IsNullOrWhiteSpace(candidateSvg) ||
            Encoding.UTF8.GetByteCount(candidateSvg) > MaximumSvgBytes)
        {
            diagnostic = "Blocked: absent or oversized SVG.";
            return false;
        }

        try
        {
            XmlReaderSettings settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumSvgBytes,
                MaxCharactersFromEntities = 65_536,
                IgnoreWhitespace = false,
                IgnoreComments = false
            };
            using StringReader textReader = new StringReader(candidateSvg);
            using XmlReader reader = XmlReader.Create(textReader, settings);
            XDocument document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
            if (document.Root?.Name != XName.Get("svg", SvgNamespace) ||
                document.DescendantNodes().OfType<XProcessingInstruction>().Any() ||
                document.DocumentType is not null)
                return false;

            int elements = 0;
            foreach (XElement element in document.Descendants())
            {
                if (++elements > 250_000 ||
                    element.Name.NamespaceName != SvgNamespace ||
                    !AllowedElements.Contains(element.Name.LocalName))
                    return false;

                foreach (XAttribute attribute in element.Attributes())
                {
                    if (attribute.IsNamespaceDeclaration)
                    {
                        if (attribute.Value != SvgNamespace && attribute.Value != XlinkNamespace)
                            return false;
                        continue;
                    }
                    if (attribute.Name.NamespaceName.Length != 0 ||
                        attribute.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase) ||
                        !AllowedAttributes.Contains(attribute.Name.LocalName) ||
                        attribute.Value.Length > 8_192)
                        return false;

                    string value = attribute.Value;
                    if (value.Contains("url(", StringComparison.OrdinalIgnoreCase) ||
                        value.Contains("://", StringComparison.OrdinalIgnoreCase) ||
                        value.Contains("javascript:", StringComparison.OrdinalIgnoreCase) ||
                        value.Contains("data:", StringComparison.OrdinalIgnoreCase) ||
                        value.Contains("file:", StringComparison.OrdinalIgnoreCase))
                        return false;
                }
            }

            foreach (XComment? comment in document.DescendantNodes().OfType<XComment>().ToArray())
                comment.Remove();
            string cleaned = document.ToString(SaveOptions.DisableFormatting);
            if (Encoding.UTF8.GetByteCount(cleaned) > MaximumSvgBytes)
                return false;
            safeSvg = new SafeSvgDocument(cleaned);
            diagnostic = "Candidate structural SVG passed static display policy; NOT VERIFIED.";
            return true;
        }
        catch (Exception ex) when (ex is XmlException or ArgumentException or InvalidOperationException)
        {
            diagnostic = "Blocked: malformed, DTD-bearing or unsafe SVG.";
            return false;
        }
    }
}
