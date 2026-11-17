using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace CircuitWeave.Studio.WebContentSecurity;

/// <summary>Immutable proof of a successful policy parse; never construct from untrusted markup.</summary>
public sealed class SanitizedSvg
{
    internal SanitizedSvg(string markup, IReadOnlySet<string> graphNodeIds)
    {
        Markup = markup;
        // A read-only interface over HashSet is not immutable: callers could cast it back.
        // Copy into a runtime-enforced immutable collection before exposing selections.
        GraphNodeIds = graphNodeIds.ToFrozenSet(StringComparer.Ordinal);
    }

    public string Markup { get; }
    public IReadOnlySet<string> GraphNodeIds { get; }
}

public sealed record SvgLimits
{
    public int MaxUtf8Bytes { get; init; } = 512 * 1024;
    public int MaxNodes { get; init; } = 12_000;
    public int MaxDepth { get; init; } = 32;
    public int MaxAttributesPerElement { get; init; } = 32;
    public int MaxAttributeChars { get; init; } = 16_384;
    public int MaxTextChars { get; init; } = 128 * 1024;
    public TimeSpan MaxProcessingTime { get; init; } = TimeSpan.FromSeconds(3);
}

public sealed record SvgSanitizationResult(
    bool Accepted, SanitizedSvg? Document, string Reason, int NodeCount, TimeSpan Elapsed);

/// <summary>
/// Streaming XML validator + reserializer; never returns raw SVG on failure.
/// This intentionally rejects CSS, use, image, animation, all hyperlinks, and unsupported SVG.
/// </summary>
public sealed class SvgSanitizer
{
    public const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    private static readonly HashSet<string> Elements = new(StringComparer.Ordinal)
    {
        "svg", "g", "path", "rect", "circle", "ellipse", "line",
        "polyline", "polygon", "text", "tspan", "title", "desc"
    };

    private static readonly HashSet<string> Attributes = new(StringComparer.Ordinal)
    {
        "id", "class", "transform", "viewBox", "width", "height", "x", "y",
        "x1", "x2", "y1", "y2", "cx", "cy", "rx", "ry", "r",
        "d", "points", "fill", "stroke", "stroke-width", "stroke-dasharray",
        "stroke-linecap", "stroke-linejoin", "stroke-miterlimit",
        "opacity", "fill-opacity", "stroke-opacity", "fill-rule",
        "font-family", "font-size", "font-weight", "font-style", "text-anchor",
        "preserveAspectRatio"
    };

    private static readonly Regex Identifier = SafeRegex(@"[A-Za-z_][A-Za-z0-9_.:-]{0,127}");
    private static readonly Regex Classes = SafeRegex(@"[A-Za-z_][A-Za-z0-9_-]{0,63}(?:\s+[A-Za-z_][A-Za-z0-9_-]{0,63})*");
    private static readonly Regex Number = SafeRegex(@"[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?(?:px|pt|%)?");
    private static readonly Regex NumberList = SafeRegex(@"[0-9eE+.,\-\s]+");
    private static readonly Regex PathData = SafeRegex(@"[MmLlHhVvCcSsQqTtAaZz0-9eE+.,\-\s]+");
    private static readonly Regex Transform = SafeRegex(@"(?:\s*(?:matrix|translate|scale|rotate|skewX|skewY)\s*\(\s*[0-9eE+.,\-\s]+\)\s*)+");
    private static readonly Regex Color = SafeRegex(@"(?:#[0-9a-fA-F]{3,8}|[a-zA-Z]{1,32}|rgb\(\s*[0-9.,%\s]+\))");
    private static readonly Regex FontFamily = SafeRegex(@"[A-Za-z0-9 _.,'\-]{1,128}");
    private static readonly Regex Aspect = SafeRegex(@"(?:none|x(?:Min|Mid|Max)Y(?:Min|Mid|Max)(?:\s+(?:meet|slice))?)");

    private readonly SvgLimits _limits;

    public SvgSanitizer(SvgLimits? limits = null)
    {
        _limits = limits ?? new SvgLimits();
        if (_limits.MaxUtf8Bytes is < 1 or > 1_048_576 ||
            _limits.MaxNodes is < 1 or > 40_000 ||
            _limits.MaxDepth is < 1 or > 64 ||
            _limits.MaxAttributesPerElement is < 1 or > 64 ||
            _limits.MaxAttributeChars is < 1 or > 32_768 ||
            _limits.MaxTextChars is < 1 or > 262_144 ||
            _limits.MaxProcessingTime <= TimeSpan.Zero ||
            _limits.MaxProcessingTime > TimeSpan.FromSeconds(30))
            throw new ArgumentOutOfRangeException(nameof(limits), "SVG budgets must remain bounded.");
    }

    public SvgSanitizationResult TrySanitize(string? source, CancellationToken cancellationToken = default)
    {
        var clock = Stopwatch.StartNew();
        cancellationToken.ThrowIfCancellationRequested();
        if (source is null)
            return Block("null-input", 0, clock);
        // UTF-8 bytes are never fewer than UTF-16 code units for valid Unicode.
        // Reject huge attacker-controlled strings before scanning the entire input.
        if (source.Length > _limits.MaxUtf8Bytes)
            return Block("byte-budget", 0, clock);

        int size;
        try { size = new UTF8Encoding(false, true).GetByteCount(source); }
        catch (EncoderFallbackException) { return Block("invalid-utf8", 0, clock); }
        if (size > _limits.MaxUtf8Bytes)
            return Block("byte-budget", 0, clock);

        var nodeCount = 0;
        try
        {
            using var input = new StringReader(source);
            using var reader = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 0,
                MaxCharactersInDocument = _limits.MaxUtf8Bytes,
                ConformanceLevel = ConformanceLevel.Document,
                IgnoreWhitespace = false,
                IgnoreComments = false,
                CheckCharacters = true
            });
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            using var writer = XmlWriter.Create(output, new XmlWriterSettings
            {
                OmitXmlDeclaration = true,
                ConformanceLevel = ConformanceLevel.Document,
                CheckCharacters = true
            });
            var stack = new Stack<string>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var allIds = new HashSet<string>(StringComparer.Ordinal);
            var rootSeen = false;
            var textChars = 0;

            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (clock.Elapsed > _limits.MaxProcessingTime)
                    throw new BlockedSvgException("time-budget");
                if (++nodeCount > _limits.MaxNodes)
                    throw new BlockedSvgException("node-budget");

                switch (reader.NodeType)
                {
                    case XmlNodeType.XmlDeclaration:
                        break;
                    case XmlNodeType.Comment:
                        // Graphviz emits comments; strip rather than output.
                        break;
                    case XmlNodeType.Element:
                    {
                        if (reader.Depth + 1 > _limits.MaxDepth)
                            throw new BlockedSvgException("depth-budget");
                        if (reader.NamespaceURI != SvgNamespace || !Elements.Contains(reader.LocalName))
                            throw new BlockedSvgException("element-policy");
                        if (!rootSeen)
                        {
                            if (reader.Depth != 0 || reader.LocalName != "svg")
                                throw new BlockedSvgException("root-policy");
                            rootSeen = true;
                        }
                        if (reader.AttributeCount > _limits.MaxAttributesPerElement)
                            throw new BlockedSvgException("attribute-budget");
                        nodeCount += reader.AttributeCount;
                        if (nodeCount > _limits.MaxNodes)
                            throw new BlockedSvgException("node-budget");

                        var element = reader.LocalName;
                        var isNode = false;
                        string? id = null;
                        writer.WriteStartElement(string.Empty, element, SvgNamespace);
                        if (reader.MoveToFirstAttribute())
                        {
                            do
                            {
                                // Only Graphviz's unused xlink namespace declaration may be discarded.
                                // All xlink:* attributes (even internal href) are rejected.
                                if (reader.Prefix == "xmlns" || reader.Name == "xmlns")
                                {
                                    bool valid = reader.Name == "xmlns"
                                        ? reader.Value == SvgNamespace
                                        : reader.LocalName == "xlink" && reader.Value == XlinkNamespace;
                                    if (!valid)
                                        throw new BlockedSvgException("namespace-policy");
                                    continue;
                                }
                                if (reader.NamespaceURI.Length != 0 ||
                                    !Attributes.Contains(reader.LocalName) ||
                                    !IsAllowedPlacement(element, reader.LocalName) ||
                                    reader.Value.Length > _limits.MaxAttributeChars ||
                                    !IsSafeAttribute(reader.LocalName, reader.Value))
                                    throw new BlockedSvgException("attribute-policy");

                                if (reader.LocalName == "id")
                                {
                                    if (!allIds.Add(reader.Value))
                                        throw new BlockedSvgException("duplicate-id");
                                    id = reader.Value;
                                }
                                if (reader.LocalName == "class")
                                    isNode = reader.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                                        .Contains("node", StringComparer.Ordinal);
                                writer.WriteAttributeString(reader.LocalName, reader.Value);
                            }
                            while (reader.MoveToNextAttribute());
                            reader.MoveToElement();
                        }
                        if (element == "g" && isNode && id is not null)
                            ids.Add(id);

                        if (reader.IsEmptyElement)
                            writer.WriteEndElement();
                        else
                            stack.Push(element);
                        break;
                    }
                    case XmlNodeType.EndElement:
                        if (stack.Count == 0 || stack.Pop() != reader.LocalName)
                            throw new BlockedSvgException("unbalanced-xml");
                        writer.WriteEndElement();
                        break;
                    case XmlNodeType.Text:
                    case XmlNodeType.CDATA:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                    {
                        var value = reader.Value;
                        textChars = checked(textChars + value.Length);
                        if (textChars > _limits.MaxTextChars)
                            throw new BlockedSvgException("text-budget");
                        if (stack.TryPeek(out var parent) &&
                            parent is "text" or "tspan" or "title" or "desc")
                            writer.WriteString(value);
                        else if (!string.IsNullOrWhiteSpace(value))
                            throw new BlockedSvgException("text-policy");
                        break;
                    }
                    default:
                        // Processing instructions, entity refs, DOCTYPE, etc.
                        throw new BlockedSvgException("xml-policy");
                }
            }

            if (!rootSeen || stack.Count != 0)
                throw new BlockedSvgException("root-policy");
            writer.Flush();
            var serialized = output.ToString();
            // CDATA such as <![CDATA[&&&&]]> can expand when XmlWriter escapes it.
            // The output must obey the same byte budget as the untrusted input.
            if (Encoding.UTF8.GetByteCount(serialized) > _limits.MaxUtf8Bytes)
                throw new BlockedSvgException("output-byte-budget");
            if (clock.Elapsed > _limits.MaxProcessingTime)
                throw new BlockedSvgException("time-budget");
            return new SvgSanitizationResult(
                true, new SanitizedSvg(serialized, ids), "accepted", nodeCount, clock.Elapsed);
        }
        catch (BlockedSvgException ex) { return Block(ex.Message, nodeCount, clock); }
        catch (XmlException) { return Block("xml-policy", nodeCount, clock); }
        catch (ArgumentException) { return Block("invalid-xml-character", nodeCount, clock); }
        catch (OverflowException) { return Block("budget-overflow", nodeCount, clock); }
        catch (RegexMatchTimeoutException) { return Block("regex-time-budget", nodeCount, clock); }
    }

    private static SvgSanitizationResult Block(string reason, int nodes, Stopwatch clock) =>
        new(false, null, reason, nodes, clock.Elapsed);

    private static Regex SafeRegex(string pattern) =>
        new(@"\A(?:" + pattern + @")\z",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(100));

    private static bool IsAllowedPlacement(string element, string name) =>
        name switch
        {
            "viewBox" or "preserveAspectRatio" => element == "svg",
            "d" => element == "path",
            "points" => element is "polygon" or "polyline",
            "x1" or "x2" or "y1" or "y2" => element == "line",
            "cx" or "cy" => element is "circle" or "ellipse",
            "r" => element == "circle",
            "rx" or "ry" => element is "rect" or "ellipse",
            "font-family" or "font-size" or "font-weight" or "font-style" or "text-anchor" =>
                element is "text" or "tspan" or "g",
            _ => true
        };

    private static bool IsSafeAttribute(string name, string value)
    {
        if (value.Contains("url(", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("@import", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("javascript:", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("data:", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("file:", StringComparison.OrdinalIgnoreCase))
            return false;

        return name switch
        {
            "id" => Identifier.IsMatch(value),
            "class" => Classes.IsMatch(value),
            "d" => PathData.IsMatch(value),
            "points" or "viewBox" => NumberList.IsMatch(value),
            "transform" => Transform.IsMatch(value),
            "fill" or "stroke" => Color.IsMatch(value) || value == "none",
            "stroke-dasharray" => value == "none" || NumberList.IsMatch(value),
            "font-family" => FontFamily.IsMatch(value),
            "font-weight" => value is "normal" or "bold" or "bolder" or "lighter" ||
                             Number.IsMatch(value),
            "font-style" => value is "normal" or "italic" or "oblique",
            "text-anchor" => value is "start" or "middle" or "end",
            "stroke-linecap" => value is "butt" or "round" or "square",
            "stroke-linejoin" => value is "miter" or "round" or "bevel",
            "fill-rule" => value is "nonzero" or "evenodd",
            "preserveAspectRatio" => Aspect.IsMatch(value),
            _ => Number.IsMatch(value)
        };
    }

    private sealed class BlockedSvgException(string reason) : Exception(reason) { }
}
