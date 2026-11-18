using System.Globalization;
using System.Numerics;
using System.Text;
using System.Xml;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>
/// Pure, bounded projection of a SHA-revalidated, single-window indexed batch.
/// No IO, no extrapolation, no UI thread work beyond rendering <= 8 prepared rows.
/// </summary>
public static class WaveformIndexedViewport
{
    public const int RowsPerPage = 8;
    public const int MaxPinned = 64;

    internal static WaveformPinUpdate? TogglePin(string[] pins, string signal)
    {
        int index = Array.IndexOf(pins, signal);
        if (index < 0)
            return pins.Length >= MaxPinned
                ? null : new([.. pins, signal], pins.Length / RowsPerPage, signal);

        string[] remaining = pins.Where((_, position) => position != index).ToArray();
        int neighbor = Math.Min(index, remaining.Length - 1);
        return neighbor < 0 ? new(remaining, 0, null) :
            new(remaining, neighbor / RowsPerPage, remaining[neighbor]);
    }

    public static IReadOnlyList<WaveformIndexedRow> Project(
        VcdViewportSnapshot source, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Start > source.End || source.Rows.Count is < 1 or > 16)
            throw new InvalidDataException("Indexed viewport is invalid or unbounded.");
        WaveformTickWindow window = new WaveformTickWindow(source.Start, source.End);
        List<WaveformIndexedRow> rows = new List<WaveformIndexedRow>(source.Rows.Count);
        foreach (VcdViewportRow row in source.Rows)
        {
            token.ThrowIfCancellationRequested();
            StudioSignalDescription signal = row.Signal;
            VcdIndexedCarryIn carry = row.CarryIn;
            if (carry.Transition is { } predecessor &&
                (!carry.Complete || predecessor.Timestamp >= source.Start ||
                 predecessor.VcdCode != signal.VcdCode ||
                 predecessor.Value.Length != signal.Width))
                throw new InvalidDataException("Invalid indexed VCD predecessor.");
            if (!carry.Complete && carry.Transition is not null)
                throw new InvalidDataException("Incomplete predecessor cannot assert a value.");
            ulong last = 0;
            bool haveLast = false;
            foreach (StudioVcdTransition t in row.Page.Transitions)
            {
                token.ThrowIfCancellationRequested();
                if (t.HierarchicalName != signal.HierarchicalName || t.VcdCode != signal.VcdCode ||
                    t.Value is null || t.Value.Length != signal.Width ||
                    t.Timestamp < source.Start || t.Timestamp > source.End ||
                    (haveLast && t.Timestamp < last))
                    throw new InvalidDataException("Indexed row disagrees with exact VCD identity/time/width.");
                last = t.Timestamp;
                haveLast = true;
            }
            bool complete = row.Page.NextCursor is null;
            bool dense = !complete ||
                row.Page.Transitions.Count > WaveformPreviewIndex.MaxVisibleTransitionsPerRow;
            string? value = carry.Complete ? carry.Transition?.Value : null;
            List<WaveformSegment> segments = new List<WaveformSegment>();
            if (!dense)
            {
                ulong from = source.Start;
                foreach (StudioVcdTransition t in row.Page.Transitions)
                {
                    if (t.Timestamp > from) segments.Add(new(from, t.Timestamp, value));
                    from = t.Timestamp;
                    value = t.Value;
                }
                if (from < source.End) segments.Add(new(from, source.End, value));
            }
            WaveformPreviewRow plot = new WaveformPreviewRow(signal, segments,
                dense ? [] : row.Page.Transitions, dense,
                row.Page.Transitions.Count, carry.Complete ? carry.Transition?.Value : null);
            rows.Add(new WaveformIndexedRow(window, signal, plot, row.Page.Transitions,
                carry, complete, row.Page.NextCursor));
        }
        return rows;
    }

    public const int MaxCsvTransitions = 128;
    private const int MaxExportFieldLength = 256;

    private static bool CanExport(WaveformIndexedRow row, string sha256)
    {
        string signal = row.Signal.HierarchicalName;
        if (!row.PageComplete || row.NextCursor is not null ||
            row.ObservedPage.Count is < 1 or > MaxCsvTransitions ||
            sha256.Length != 64 || !sha256.All(char.IsAsciiHexDigit) ||
            signal.Length is < 1 or > MaxExportFieldLength || signal.Any(char.IsControl) ||
            row.Signal.Width is < 1 or > MaxExportFieldLength ||
            row.Window.End < row.Window.Start)
            return false;

        ulong previous = row.Window.Start;
        foreach (StudioVcdTransition transition in row.ObservedPage)
        {
            if (transition.Timestamp < previous || transition.Timestamp > row.Window.End ||
                transition.Value.Length != row.Signal.Width ||
                transition.Value.Any(c => c is not ('0' or '1' or 'x' or 'X' or 'z' or 'Z')))
                return false;
            previous = transition.Timestamp;
        }
        return true;
    }

    public static string? FormatObservedCsv(WaveformIndexedRow row, string sha256)
    {
        if (!CanExport(row, sha256)) return null;

        string signal = row.Signal.HierarchicalName;
        // Prefix text cells so source identifiers and bit vectors cannot be
        // interpreted as formulas or numeric values by spreadsheet readers.
        string field = "\"signal:" + signal.Replace("\"", "\"\"") + "\"";
        string prefix = string.Create(CultureInfo.InvariantCulture,
            $"UI-derived Unqualified,sha256:{sha256},{field},{row.Window.Start},{row.Window.End},");
        StringBuilder csv = new("classification,source_identity,signal,start_tick,end_tick,transition_tick,value\r\n");
        foreach (StudioVcdTransition transition in row.ObservedPage)
        {
            csv.Append(prefix).Append(transition.Timestamp.ToString(CultureInfo.InvariantCulture))
                .Append(",bits:").Append(transition.Value).Append("\r\n");
        }
        return csv.ToString();
    }

    /// <summary>Static event markers only. No carry-in state or inferred levels are drawn.</summary>
    public static string? FormatObservedSvg(WaveformIndexedRow row, string sha256)
    {
        if (!CanExport(row, sha256)) return null;

        string signal;
        try { signal = XmlConvert.VerifyXmlChars(row.Signal.HierarchicalName); }
        catch (XmlException) { return null; }

        const string svgNamespace = "http://www.w3.org/2000/svg";
        StringBuilder output = new();
        using (XmlWriter xml = XmlWriter.Create(output, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            xml.WriteStartElement("svg", svgNamespace);
            xml.WriteAttributeString("viewBox", "0 0 860 185");
            xml.WriteAttributeString("role", "img");
            xml.WriteElementString("title", svgNamespace, "UI-derived Unqualified VCD transition timeline");
            xml.WriteElementString("desc", svgNamespace, string.Create(CultureInfo.InvariantCulture,
                $"Signal {signal}; source SHA-256 {sha256}; raw ticks {row.Window.Start}–{row.Window.End}."));
            Text(16, 22, "UI-derived · Unqualified · observed VCD transitions");
            Text(16, 42, signal.Length <= 88 ? signal : "Signal name is included in the SVG description.");
            Text(16, 61, "Source SHA-256 " + sha256);
            Text(16, 80, "Event markers only · hover for raw tick, event order and bits");
            Text(16, 103, "1");
            Text(16, 125, "0");
            Text(16, 147, "X/Z/bus");
            Text(16, 171, string.Create(CultureInfo.InvariantCulture,
                $"Raw ticks {row.Window.Start}–{row.Window.End}"));

            ulong span = row.Window.End - row.Window.Start;
            int ordinal = 0;
            foreach (StudioVcdTransition transition in row.ObservedPage)
            {
                // Subtract before scaling to preserve precision at large absolute ticks.
                double x = span == 0 ? 470 : 100 + 740 * ((transition.Timestamp - row.Window.Start) / (double)span);
                int y = transition.Value switch { "1" => 98, "0" => 120, _ => 142 };
                xml.WriteStartElement("circle", svgNamespace);
                xml.WriteAttributeString("cx", x.ToString("0.###", CultureInfo.InvariantCulture));
                xml.WriteAttributeString("cy", y.ToString(CultureInfo.InvariantCulture));
                xml.WriteAttributeString("r", "3");
                xml.WriteAttributeString("fill", "#2563eb");
                xml.WriteElementString("title", string.Create(CultureInfo.InvariantCulture,
                    $"Event {++ordinal}; tick {transition.Timestamp}; bits {transition.Value}"));
                xml.WriteEndElement();
            }

            xml.WriteEndElement();

            void Text(int x, int y, string value)
            {
                xml.WriteStartElement("text", svgNamespace);
                xml.WriteAttributeString("x", x.ToString(CultureInfo.InvariantCulture));
                xml.WriteAttributeString("y", y.ToString(CultureInfo.InvariantCulture));
                xml.WriteAttributeString("font-family", "monospace");
                xml.WriteAttributeString("font-size", "13");
                xml.WriteString(value);
                xml.WriteEndElement();
            }
        }
        return output.ToString();
    }

    public static string FormatTick(ulong tick, VcdTimescale? timescale)
    {
        if (timescale is null || timescale.FemtosecondsPerTick == 0)
            return tick.ToString(CultureInfo.InvariantCulture) + " ticks";
        BigInteger fs = (BigInteger)tick * timescale.FemtosecondsPerTick;
        (string Unit, long Scale)[] units =
        [
            ("s", 1_000_000_000_000_000L),
            ("ms", 1_000_000_000_000L),
            ("µs", 1_000_000_000L),
            ("ns", 1_000_000L),
            ("ps", 1_000L),
            ("fs", 1L)
        ];
        foreach ((string? unit, long scale) in units)
        {
            if (fs % scale == 0 && (fs >= scale || scale == 1))
                return (fs / scale).ToString(CultureInfo.InvariantCulture) + " " + unit;
        }
        throw new InvalidDataException("Unsupported VCD timebase.");
    }
}

internal sealed record WaveformPinUpdate(string[] Pins, int Page, string? SelectedSignal);

/// <summary>
/// Page completeness and carry-in completeness are independent. A partial
/// continuation may hide another event at the last displayed tick, so its
/// last tick and subsequent values must NOT be asserted as final.
/// </summary>
public sealed record WaveformIndexedRow(
    WaveformTickWindow Window,
    StudioSignalDescription Signal,
    WaveformPreviewRow Plot,
    IReadOnlyList<StudioVcdTransition> ObservedPage,
    VcdIndexedCarryIn CarryIn,
    bool PageComplete,
    VcdRangeCursor? NextCursor)
{
    public string? ValueAt(ulong tick)
    {
        if (tick < Window.Start || tick > Window.End) return null;
        if (!PageComplete &&
            (ObservedPage.Count == 0 || tick >= ObservedPage[^1].Timestamp))
            return null;
        string? value = CarryIn.Complete ? CarryIn.Transition?.Value : null;
        foreach (StudioVcdTransition change in ObservedPage)
        {
            if (change.Timestamp > tick) break;
            value = change.Value;
        }
        return value;
    }

    public string Completeness => !CarryIn.Complete
        ? "Carry-in Unavailable (bounded scan); earlier value Unknown"
        : !PageComplete ? "PARTIAL: more indexed events; unshown interval Unknown"
        : Plot.Dense ? "DENSE: exact page available; zoom to draw all edges"
        : "Complete indexed window";
}
