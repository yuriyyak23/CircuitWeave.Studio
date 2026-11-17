using System.Globalization;
using System.Numerics;
using System.Security;
using System.Text;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// UI-only bounded projection of already admitted VCD preview transitions.
/// Never decodes VCD files, extrapolates values, or treats a waveform as proof.
/// </summary>
internal sealed class WaveformTimelineProjection
{
    public const int VisibleRows = 8;
    public const int MaxEdgesPerRow = 96;
    public const int Width = 760;
    public const int RowHeight = 44;

    private readonly IReadOnlyDictionary<string, StudioVcdTransition[]> _byCode;
    public StudioVcdTimeline? Source { get; }

    private WaveformTimelineProjection(StudioVcdTimeline? source,
        IReadOnlyDictionary<string, StudioVcdTransition[]> byCode)
    {
        Source = source;
        _byCode = byCode;
    }

    public static WaveformTimelineProjection Create(StudioVcdTimeline? timeline)
    {
        if (timeline is null)
            return new(timeline, new Dictionary<string, StudioVcdTransition[]>(StringComparer.Ordinal));
        // A code, not a similar hierarchical name, identifies VCD aliases.
        Dictionary<string, StudioVcdTransition[]> grouped = timeline.Transitions
            .GroupBy(t => t.VcdCode, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.Timestamp).ToArray(),
                StringComparer.Ordinal);
        return new(timeline, grouped);
    }

    public IReadOnlyList<StudioVcdTransition> ForCode(string code) =>
        _byCode.TryGetValue(code, out StudioVcdTransition[]? transitions)
            ? transitions : Array.Empty<StudioVcdTransition>();

    private static int LowerBound(IReadOnlyList<StudioVcdTransition> data, ulong timestamp)
    {
        int lo = 0, hi = data.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (data[mid].Timestamp < timestamp) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private static int UpperBound(IReadOnlyList<StudioVcdTransition> data, ulong timestamp)
    {
        int lo = 0, hi = data.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (data[mid].Timestamp <= timestamp) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    public StudioVcdTransition? AtOrBefore(string code, ulong timestamp)
    {
        IReadOnlyList<StudioVcdTransition> data = ForCode(code);
        int next = UpperBound(data, timestamp);
        return next == 0 ? null : data[next - 1];
    }

    public StudioVcdTransition? Adjacent(string code, ulong timestamp, bool next)
    {
        IReadOnlyList<StudioVcdTransition> data = ForCode(code);
        int at = LowerBound(data, timestamp);
        if (next)
        {
            int after = UpperBound(data, timestamp);
            return after < data.Count ? data[after] : null;
        }
        return at > 0 ? data[at - 1] : null;
    }

    public WaveformVisibleRow Slice(StudioSignalDescription signal, ulong start, ulong end)
    {
        if (start > end) throw new ArgumentOutOfRangeException(nameof(start));
        IReadOnlyList<StudioVcdTransition> data = ForCode(signal.VcdCode);
        int first = LowerBound(data, start);
        int after = UpperBound(data, end);
        int count = after - first;
        StudioVcdTransition? prior = AtOrBefore(signal.VcdCode, start);
        if (count > MaxEdgesPerRow)
            return new(signal, Array.Empty<WaveformSpan>(), Array.Empty<StudioVcdTransition>(),
                true, count, prior?.Value);
        List<WaveformSpan> spans = new List<WaveformSpan>(count + 1);
        List<StudioVcdTransition> changes = new List<StudioVcdTransition>(count);
        ulong from = start;
        string? value = prior?.Value;
        for (int i = first; i < after; i++)
        {
            StudioVcdTransition t = data[i];
            if (t.Timestamp > from) spans.Add(new(from, t.Timestamp, value));
            changes.Add(t);
            from = t.Timestamp;
            value = t.Value;
        }
        if (from < end) spans.Add(new(from, end, value));
        return new(signal, spans, changes, false, count, prior?.Value);
    }

    public static double X(ulong tick, ulong start, ulong end)
    {
        if (end <= start) return 0;
        return (double)(((decimal)(tick - start) / (end - start)) * Width);
    }

    public static string Time(ulong tick, VcdTimescale? timescale) =>
        timescale is null
            ? tick.ToString(CultureInfo.InvariantCulture) + " VCD ticks (timescale unavailable)"
            : (new BigInteger(tick) * timescale.Magnitude).ToString(CultureInfo.InvariantCulture) +
              " " + timescale.Unit + " (" + tick.ToString(CultureInfo.InvariantCulture) + " ticks)";

    public static string Delta(ulong a, ulong b, VcdTimescale? timescale)
    {
        BigInteger ticks = BigInteger.Abs(new BigInteger(a) - new BigInteger(b));
        if (timescale is null) return ticks.ToString(CultureInfo.InvariantCulture) + " ticks (timescale unavailable)";
        return (ticks * timescale.Magnitude).ToString(CultureInfo.InvariantCulture) + " " +
            timescale.Unit + " (" + ticks.ToString(CultureInfo.InvariantCulture) + " ticks)";
    }

    /// <summary>
    /// Accept exact nonnegative raw VCD ticks, or a decimal quantity followed by
    /// an SI time unit. Physical time is only accepted with an indexed timescale.
    /// Reject all fractional ticks; never silently round to a transition.
    /// </summary>
    public static bool TryParseTimestamp(string? input, VcdTimescale? scale,
        ulong maxTick, out ulong tick, out string reason)
    {
        tick = 0;
        reason = "Invalid VCD timestamp.";
        if (string.IsNullOrWhiteSpace(input) || input.Length > 96) return false;
        string[] words = input.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 1)
        {
            if (!ulong.TryParse(words[0], NumberStyles.None, CultureInfo.InvariantCulture, out ulong raw))
                return false;
            if (raw > maxTick) { reason = "Tick exceeds the admitted preview boundary."; return false; }
            tick = raw;
            reason = "";
            return true;
        }
        if (words.Length != 2 || scale is null || scale.FemtosecondsPerTick == 0)
        {
            reason = "Physical units require an SHA-checked VCD timescale (e.g. 20 ns).";
            return false;
        }
        BigInteger factor = words[1] switch
        {
            "s" => 1_000_000_000_000_000L,
            "ms" => 1_000_000_000_000L,
            "us" => 1_000_000_000L,
            "ns" => 1_000_000L,
            "ps" => 1_000L,
            "fs" => 1L,
            _ => BigInteger.Zero
        };
        if (factor.IsZero) { reason = "Unsupported physical unit."; return false; }
        string amount = words[0];
        int point = amount.IndexOf('.');
        if (amount.Length > 64 || amount.Count(ch => ch == '.') > 1 ||
            (point >= 0 && (point == 0 || point == amount.Length - 1)))
            return false;
        string digits = point < 0 ? amount : amount.Remove(point, 1);
        if (digits.Length == 0 || digits.Any(c => c < '0' || c > '9') ||
            !BigInteger.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out BigInteger value))
            return false;
        int decimals = point < 0 ? 0 : amount.Length - point - 1;
        BigInteger denominator = BigInteger.Pow(10, decimals) * scale.FemtosecondsPerTick;
        BigInteger numerator = value * factor;
        BigInteger proposed = BigInteger.DivRem(numerator, denominator, out BigInteger remainder);
        if (!remainder.IsZero)
        {
            reason = "Physical time does not align with an integral VCD tick.";
            return false;
        }
        if (proposed > maxTick)
        {
            reason = "Timestamp exceeds the admitted preview boundary.";
            return false;
        }
        tick = (ulong)proposed;
        reason = "";
        return true;
    }

    /// <summary>No numeric interpretation of X, Z, missing samples or incompatible bit widths.</summary>
    public static string Display(string? bits, int width, string format)
    {
        if (bits is null) return "Unknown (no observed value at or before timestamp)";
        if (format == "bin") return bits;
        if (width < 1 || width > 256 || bits.Length != width ||
            bits.Any(c => c is not ('0' or '1')))
            return "Unavailable (" + (bits.Any(c => c is 'x' or 'X' or 'z' or 'Z')
                ? "X/Z" : "width/unknown") + "; raw " + bits[..Math.Min(bits.Length, 64)] + ")";
        BigInteger value = BigInteger.Zero;
        foreach (char bit in bits)
            value = (value << 1) + (bit == '1' ? BigInteger.One : BigInteger.Zero);
        if (format == "hex")
        {
            // BigInteger's X format uses signed two's-complement and can add an
            // artificial sign-preserving zero nibble (e.g. ten -> "0A").
            // The VCD is an unsigned bit-vector: drop that sign nibble.
            string digits = value.ToString("X", CultureInfo.InvariantCulture).TrimStart('0');
            return "0x" + (digits.Length == 0 ? "0" : digits);
        }
        return value.ToString(CultureInfo.InvariantCulture);
    }

    public static string Logic(string? value, int width)
    {
        if (value is null) return "?";
        if (width == 1 && value == "0") return "0";
        if (width == 1 && value == "1") return "1";
        bool hasX = value.Any(c => c is 'x' or 'X');
        bool hasZ = value.Any(c => c is 'z' or 'Z');
        if (hasX && hasZ) return "X/Z";
        if (hasX) return "X";
        if (hasZ) return "Z";
        return value.All(c => c is '0' or '1') && value.Length == width ? "BUS" : "?";
    }

    public static IReadOnlyList<StudioSignalDescription> SelectSignals(
        StudioSignalCatalog catalog, string? query, string? scope, int page, int pageSize = 32)
    {
        IEnumerable<StudioSignalDescription> source = catalog.Signals;
        if (scope == "(root)")
            source = source.Where(s => !s.HierarchicalName.Contains('.'));
        else if (!string.IsNullOrWhiteSpace(scope))
            source = source.Where(s => s.HierarchicalName.StartsWith(scope + ".", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(query))
        {
            string needle = query.Trim();
            source = source.Where(s =>
                s.HierarchicalName.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                s.VcdCode.Contains(needle, StringComparison.Ordinal));
        }
        return source.Skip(Math.Max(0, page) * pageSize).Take(pageSize).ToArray();
    }

    /// <summary>An explicitly requested SVG *image*, not an evidence export.</summary>
    public static string Svg(IReadOnlyList<WaveformVisibleRow> rows,
        ulong start, ulong end, VcdTimescale? scale, string notice,
        ulong? cursor = null, ulong? markerA = null, ulong? markerB = null)
    {
        int height = 104 + rows.Count * RowHeight + 54;
        StringBuilder s = new StringBuilder(12_000);
        s.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1050\" height=\"")
            .Append(height).Append("\" viewBox=\"0 0 1050 ").Append(height)
            .Append("\"><title>Read-only CircuitWeave VCD waveform viewport</title>")
            .Append("<desc>UI-derived display of recorded transitions, NOT verification evidence.</desc>")
            .Append("<rect width=\"1050\" height=\"100%\" fill=\"white\"/>");
        s.Append("<g font-family=\"Consolas,monospace\" font-size=\"12\" fill=\"#111\">");
        s.Append("<text x=\"12\" y=\"24\">CircuitWeave UI waveform viewport · observed / UNQUALIFIED · NOT PROOF</text>");
        s.Append("<text x=\"12\" y=\"43\">").Append(Xml(Time(start, scale)))
            .Append(" — ").Append(Xml(Time(end, scale))).Append("</text>");
        for (int i = 0; i <= 4; i++)
        {
            ulong tick = (ulong)((BigInteger)start + ((BigInteger)(end - start) * i / 4));
            double x = 268 + X(tick, start, end);
            s.Append("<line x1=\"").Append(F(x)).Append("\" x2=\"").Append(F(x))
                .Append("\" y1=\"55\" y2=\"").Append(height - 50)
                .Append("\" stroke=\"#888\" stroke-dasharray=\"2,5\"/>");
            s.Append("<text x=\"").Append(F(x)).Append("\" y=\"68\">")
                .Append(tick).Append("</text>");
        }
        AppendGuide("cursor", cursor, "#333");
        AppendGuide("A", markerA, "#0078d4");
        AppendGuide("B", markerB, "#995500");
        void AppendGuide(string name, ulong? time, string color)
        {
            if (time is null || time.Value < start || time.Value > end) return;
            double x = 268 + X(time.Value, start, end);
            s.Append("<line x1=\"").Append(F(x)).Append("\" x2=\"").Append(F(x))
                .Append("\" y1=\"55\" y2=\"").Append(height - 50)
                .Append("\" stroke=\"").Append(color).Append("\" stroke-width=\"1\"/>");
            s.Append("<text x=\"").Append(F(x + 3)).Append("\" y=\"82\">")
                .Append(name).Append(":").Append(time.Value).Append("</text>");
        }
        for (int i = 0; i < rows.Count; i++)
        {
            WaveformVisibleRow row = rows[i]; int y = 92 + i * RowHeight;
            s.Append("<text x=\"12\" y=\"").Append(y + 13).Append("\">")
                .Append(Xml(row.Signal.HierarchicalName[..Math.Min(34, row.Signal.HierarchicalName.Length)]))
                .Append("</text>");
            if (row.Dense)
            {
                s.Append("<text x=\"280\" y=\"").Append(y + 13)
                    .Append("\">Dense range: zoom in; values not reconstructed</text>");
                continue;
            }
            foreach (WaveformSpan span in row.Spans)
            {
                double x1 = 268 + X(span.Start, start, end), x2 = 268 + X(span.End, start, end);
                string logic = Logic(span.Value, row.Signal.Width);
                int ly = logic == "1" ? y : logic == "0" ? y + 24 : y + 12;
                s.Append("<line x1=\"").Append(F(x1)).Append("\" x2=\"").Append(F(x2))
                    .Append("\" y1=\"").Append(ly).Append("\" y2=\"").Append(ly)
                    .Append("\" stroke=\"#114f86\" stroke-width=\"2\"/>");
                if (logic is "X" or "Z" or "X/Z" or "?" or "BUS")
                    s.Append("<text x=\"").Append(F(x1 + 2)).Append("\" y=\"").Append(y + 10)
                        .Append("\">").Append(logic == "BUS" ? Xml(span.Value is null ? "?" :
                            span.Value[..Math.Min(16, span.Value.Length)]) : logic).Append("</text>");
            }
            foreach (StudioVcdTransition change in row.Changes)
            {
                double x = 268 + X(change.Timestamp, start, end);
                s.Append("<line x1=\"").Append(F(x)).Append("\" x2=\"").Append(F(x))
                    .Append("\" y1=\"").Append(y).Append("\" y2=\"").Append(y + 24)
                    .Append("\" stroke=\"#b45d22\" stroke-width=\"1\"/>");
            }
        }
        s.Append("<text x=\"12\" y=\"").Append(height - 28).Append("\">")
            .Append(Xml(notice[..Math.Min(400, notice.Length)])).Append("</text></g></svg>");
        return s.ToString();
    }

    private static string Xml(string text)
    {
        // Published signal names are untrusted text. Even escaped XML can carry
        // disallowed XML 1.0 control chars; replace them before SVG serialization.
        string safe = new string(text.Select(ch =>
            ch is '\t' or '\n' or '\r' || ch >= ' ' && ch != '\uFFFE' && ch != '\uFFFF'
                ? ch : '?').ToArray());
        return SecurityElement.Escape(safe) ?? "";
    }
    private static string F(double n) => n.ToString("0.###", CultureInfo.InvariantCulture);
}

internal sealed record WaveformSpan(ulong Start, ulong End, string? Value);
internal sealed record WaveformVisibleRow(StudioSignalDescription Signal,
    IReadOnlyList<WaveformSpan> Spans, IReadOnlyList<StudioVcdTransition> Changes,
    bool Dense, int VisibleTransitions, string? ValueAtStart);
