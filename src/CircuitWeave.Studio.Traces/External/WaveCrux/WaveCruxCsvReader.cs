// SPDX-License-Identifier: GPL-3.0-only
// Exact bounded subset of WaveCrux transaction_table_panel.dart CSV export (not WCP/CXP).
using System.Globalization;
using System.Text;

namespace CircuitWeave.Studio.Traces.External.WaveCrux;

internal sealed record WaveCruxCsvRow(
    int RowNumber, string Decoder, ulong Start, ulong End,
    string Label, bool Error, string RawLine, IReadOnlyDictionary<string, string> Fields);

internal static class WaveCruxCsvReader
{
    private const int MaxRows = 1024;
    private const int MaxColumns = 32;
    private const int MaxLineChars = 8192;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly string[] FixedColumns =
        ["#", "Decoder", "Start", "End", "Label", "Error"];

    internal static IReadOnlyList<WaveCruxCsvRow> Read(ReadOnlySpan<byte> bytes)
    {
        string csv;
        try { csv = StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException e)
        {
            throw new InvalidDataException("Invalid UTF-8 in WaveCrux CSV.", e);
        }
        if (csv.Length == 0 || csv[0] == '\uFEFF' || csv.Contains('\0') ||
            !csv.EndsWith('\n'))
            throw new InvalidDataException("CSV must be UTF-8, NUL-free, and line terminated.");
        string[] lines = csv.Split('\n');
        if (lines.Length is < 2 or > MaxRows + 2 || lines[^1] != "")
            throw new InvalidDataException("Invalid or oversized CSV row count.");

        List<string> header = ParseLine(StripCr(lines[0]));
        if (header.Count < FixedColumns.Length ||
            !header.Take(FixedColumns.Length).SequenceEqual(FixedColumns, StringComparer.Ordinal) ||
            header.Distinct(StringComparer.Ordinal).Count() != header.Count ||
            header.Skip(FixedColumns.Length).Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Unsupported WaveCrux CSV header.");
        List<WaveCruxCsvRow> result = new List<WaveCruxCsvRow>(lines.Length - 2);
        for (int i = 1; i < lines.Length - 1; i++)
        {
            string raw = StripCr(lines[i]);
            List<string> parts = ParseLine(raw);
            if (parts.Count != header.Count)
                throw new InvalidDataException("WaveCrux CSV column count mismatch.");
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture,
                    out int rowId) || rowId < 0 ||
                !ulong.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture,
                    out ulong start) ||
                !ulong.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture,
                    out ulong end) ||
                parts[4].Length is < 1 or > 256 ||
                parts[5] is not ("true" or "false"))
                throw new InvalidDataException("Invalid transaction row number, time or error field.");
            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int column = FixedColumns.Length; column < header.Count; column++)
            {
                fields.Add(header[column], parts[column]);
            }
            result.Add(new WaveCruxCsvRow(rowId, parts[1], start, end, parts[4],
                parts[5] == "true", raw, new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(fields)));
        }
        return result;
    }

    private static string StripCr(string value) =>
        value.EndsWith('\r') ? value[..^1] : value;

    // One physical line only. Quoted commas and doubled quotes are supported.
    // Embedded newlines, giant dynamic cells, duplicate headers and formula/control
    // characters are not interpreted as commands or UI markup.
    private static List<string> ParseLine(string line)
    {
        if (line.Length == 0 || line.Length > MaxLineChars)
            throw new InvalidDataException("Empty or oversized CSV record.");
        List<string> cells = new List<string>();
        int pos = 0;
        while (pos <= line.Length)
        {
            if (cells.Count == MaxColumns)
                throw new InvalidDataException("CSV column budget exceeded.");
            StringBuilder value = new StringBuilder();
            if (pos < line.Length && line[pos] == '"')
            {
                pos++;
                bool closed = false;
                while (pos < line.Length)
                {
                    char current = line[pos++];
                    if (current != '"')
                    {
                        value.Append(current);
                        continue;
                    }
                    if (pos < line.Length && line[pos] == '"')
                    {
                        value.Append('"');
                        pos++;
                    }
                    else { closed = true; break; }
                }
                if (!closed || (pos < line.Length && line[pos] != ','))
                    throw new InvalidDataException("Malformed quoted CSV field.");
            }
            else
            {
                while (pos < line.Length && line[pos] != ',')
                {
                    if (line[pos] == '"')
                        throw new InvalidDataException("Unexpected CSV quote.");
                    value.Append(line[pos++]);
                }
            }
            // Bidi/format controls are invisible spoofing primitives in a
            // transaction table even though they are not Unicode "control"
            // characters; refuse them rather than passing them to UI.
            if (value.Length > 2048 || value.ToString().Any(ch =>
                    char.IsControl(ch) ||
                    char.GetUnicodeCategory(ch) == UnicodeCategory.Format))
                throw new InvalidDataException("Oversized or unsafe CSV field.");
            cells.Add(value.ToString());
            if (pos == line.Length) break;
            if (line[pos] != ',')
                throw new InvalidDataException("Unexpected CSV delimiter.");
            pos++;
        }
        return cells;
    }
}
