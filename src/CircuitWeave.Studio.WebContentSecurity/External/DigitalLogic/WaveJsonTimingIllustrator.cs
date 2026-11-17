// SPDX-License-Identifier: GPL-3.0-only
// EXT14: read-only WaveDrom WaveJSON subset; NOT the WaveDrom JavaScript renderer or a simulator.
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace CircuitWeave.Studio.WebContentSecurity.External.DigitalLogic;

/// <summary>
/// A static, intentionally limited WaveJSON illustration. It never evaluates a circuit,
/// derives an output signal, or upgrades the trust state of the source artifact.
/// </summary>
public sealed record DigitalTimingIllustrationResult(bool Accepted, SanitizedSvg? Svg, string Reason)
{
    public string TrustLabel => "candidate illustration";
    public bool IsSimulationEvidence => false;
    public bool IsLogicEquivalenceEvidence => false;
}

/// <summary>
/// Fail-closed converter for the flat WaveDrom WaveJSON signal subset:
/// {"signal":[{"name":"clk","wave":"0101"}]}. No groups, edges, expressions,
/// data buses, clocks, skin directives, recursion, or arbitrary SVG are accepted.
/// No JavaScript, networking, files, process execution, or host permission is used.
/// </summary>
public sealed class WaveJsonTimingIllustrator
{
    public const int MaxInputUtf8Bytes = 16 * 1024;
    public const int MaxSignals = 16;
    public const int MaxTicks = 64;
    public const int MaxSignalNameChars = 48;
    public const int MaxOutputUtf8Bytes = 256 * 1024;
    public const string SupportedDialect = "wavedrom-wavejson-flat-static-subset/v1";

    private const int CellWidth = 20;
    private const int RowHeight = 38;
    private const int StartX = 128;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly SvgSanitizer _sanitizer = new(new SvgLimits
    {
        MaxUtf8Bytes = MaxOutputUtf8Bytes,
        MaxNodes = 7_000,
        MaxDepth = 8,
        MaxAttributesPerElement = 16,
        MaxTextChars = 8_192,
        MaxProcessingTime = TimeSpan.FromSeconds(3)
    });

    public DigitalTimingIllustrationResult TryRender(
        string? waveJson, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (waveJson is null)
            return Block("null-input");
        if (waveJson.Length > MaxInputUtf8Bytes)
            return Block("input-byte-budget");

        try
        {
            if (StrictUtf8.GetByteCount(waveJson) > MaxInputUtf8Bytes)
                return Block("input-byte-budget");

            using var json = JsonDocument.Parse(waveJson, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 5
            });
            if (!TryReadSignals(json.RootElement, out var signals))
                return Block("wavejson-policy");

            cancellationToken.ThrowIfCancellationRequested();
            var markup = RenderSvg(signals, cancellationToken);
            if (StrictUtf8.GetByteCount(markup) > MaxOutputUtf8Bytes)
                return Block("output-byte-budget");

            // The existing Studio policy is the final gate. There is no raw-SVG fallback.
            var sanitized = _sanitizer.TrySanitize(markup, cancellationToken);
            return sanitized.Accepted && sanitized.Document is not null
                ? new DigitalTimingIllustrationResult(true, sanitized.Document, "accepted")
                : Block("svg-" + sanitized.Reason);
        }
        catch (JsonException) { return Block("malformed-wavejson"); }
        catch (EncoderFallbackException) { return Block("invalid-utf8"); }
        catch (XmlException) { return Block("invalid-xml"); }
        catch (ArgumentException) { return Block("invalid-input"); }
        catch (OverflowException) { return Block("budget-overflow"); }
    }

    private static DigitalTimingIllustrationResult Block(string reason) => new(false, null, reason);

    private static bool TryReadSignals(JsonElement root, out List<Signal> signals)
    {
        signals = new List<Signal>();
        if (root.ValueKind != JsonValueKind.Object)
            return false;

        // Exactly one root field. In particular, reject assertions about proof,
        // untrusted configs/skins, graph edges, nested groups and assignment scripts.
        JsonElement signalArray = default;
        var rootFields = 0;
        foreach (var field in root.EnumerateObject())
        {
            if (++rootFields != 1 || field.Name != "signal" ||
                field.Value.ValueKind != JsonValueKind.Array)
                return false;
            signalArray = field.Value;
        }
        if (rootFields != 1 || signalArray.GetArrayLength() is < 1 or > MaxSignals)
            return false;

        foreach (var item in signalArray.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
                return false;

            string? name = null;
            string? wave = null;
            var fieldCount = 0;
            foreach (var field in item.EnumerateObject())
            {
                if (++fieldCount > 2 || field.Value.ValueKind != JsonValueKind.String)
                    return false;
                if (field.Name == "name" && name is null)
                    name = field.Value.GetString();
                else if (field.Name == "wave" && wave is null)
                    wave = field.Value.GetString();
                else
                    return false; // duplicate property or unsupported WaveDrom feature
            }
            if (fieldCount != 2 || string.IsNullOrWhiteSpace(name) ||
                name.Length > MaxSignalNameChars ||
                string.IsNullOrEmpty(wave) || wave.Length > MaxTicks ||
                wave[0] == '.' || name.Any(char.IsControl))
                return false;

            foreach (var step in wave)
                if (step is not ('0' or '1' or 'x' or 'z' or '.'))
                    return false;

            signals.Add(new Signal(name, wave));
        }
        return true;
    }

    private static string RenderSvg(IReadOnlyList<Signal> signals, CancellationToken cancellationToken)
    {
        var ticks = signals.Max(s => s.Wave.Length);
        var width = StartX + CellWidth * ticks + 12;
        var height = RowHeight * signals.Count + 52;
        var output = new StringBuilder(Math.Min(MaxOutputUtf8Bytes, width * 4));
        using var writer = XmlWriter.Create(output, new XmlWriterSettings
        {
            OmitXmlDeclaration = true,
            ConformanceLevel = ConformanceLevel.Document,
            CheckCharacters = true
        });
        writer.WriteStartElement(string.Empty, "svg", SvgSanitizer.SvgNamespace);
        Attr(writer, "width", width);
        Attr(writer, "height", height);
        writer.WriteAttributeString("viewBox", $"0 0 {width} {height}");

        WriteText(writer, StartX, 16, "Illustrative WaveJSON only - NOT RTL simulation", "#555555", 11, "start");

        for (var row = 0; row < signals.Count; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var signal = signals[row];
            var top = 28 + row * RowHeight;
            var highY = top + 3;
            var lowY = top + 21;
            var midY = top + 12;
            WriteText(writer, StartX - 10, midY + 4, signal.Name, "#222222", 12, "end");

            char previous = '\0';
            for (var tick = 0; tick < signal.Wave.Length; tick++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var step = signal.Wave[tick];
                if (step == '.')
                    step = previous;
                var x = StartX + tick * CellWidth;

                if (step is '0' or '1')
                {
                    var y = step == '0' ? lowY : highY;
                    WriteLine(writer, x, y, x + CellWidth, y, "#202020", false);
                    if (previous is '0' or '1' && previous != step)
                        WriteLine(writer, x, highY, x, lowY, "#202020", false);
                }
                else if (step == 'x')
                {
                    writer.WriteStartElement("rect", SvgSanitizer.SvgNamespace);
                    Attr(writer, "x", x);
                    Attr(writer, "y", highY);
                    Attr(writer, "width", CellWidth);
                    Attr(writer, "height", lowY - highY);
                    writer.WriteAttributeString("fill", "#f9edce");
                    writer.WriteAttributeString("stroke", "#777777");
                    writer.WriteEndElement();
                    WriteText(writer, x + CellWidth / 2, midY + 4, "X", "#555555", 10, "middle");
                }
                else // explicit high impedance, never interpreted as a value
                {
                    WriteLine(writer, x, midY, x + CellWidth, midY, "#777777", true);
                    WriteText(writer, x + CellWidth / 2, highY - 1, "Z", "#555555", 9, "middle");
                }
                previous = step;
            }
        }

        writer.WriteEndElement();
        writer.Flush();
        return output.ToString();
    }

    private static void WriteLine(XmlWriter writer, int x1, int y1, int x2, int y2,
        string stroke, bool dashed)
    {
        writer.WriteStartElement("line", SvgSanitizer.SvgNamespace);
        Attr(writer, "x1", x1);
        Attr(writer, "y1", y1);
        Attr(writer, "x2", x2);
        Attr(writer, "y2", y2);
        writer.WriteAttributeString("stroke", stroke);
        if (dashed)
            writer.WriteAttributeString("stroke-dasharray", "3,3");
        writer.WriteEndElement();
    }

    private static void WriteText(XmlWriter writer, int x, int y, string content,
        string fill, int fontSize, string anchor)
    {
        writer.WriteStartElement("text", SvgSanitizer.SvgNamespace);
        Attr(writer, "x", x);
        Attr(writer, "y", y);
        writer.WriteAttributeString("font-family", "Arial");
        Attr(writer, "font-size", fontSize);
        writer.WriteAttributeString("text-anchor", anchor);
        writer.WriteAttributeString("fill", fill);
        writer.WriteString(content);
        writer.WriteEndElement();
    }

    private static void Attr(XmlWriter writer, string name, int value) =>
        writer.WriteAttributeString(name, value.ToString(CultureInfo.InvariantCulture));

    private sealed record Signal(string Name, string Wave);
}
