using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.BindingsExplorer;

public sealed record PeakRdlFieldObservation(string Name, uint High, uint Low);
public sealed record PeakRdlRegisterObservation(string Path, ulong Start, ulong End,
    IReadOnlyList<PeakRdlFieldObservation> Fields);
public sealed record PeakRdlDumpObservation(string Path, string Sha256,
    IReadOnlyList<PeakRdlRegisterObservation> Registers)
{
    /// <summary>Potentially ambiguous rows; no register-map validity is inferred.</summary>
    public int DuplicatePathCount { get; init; }
    public int OverlappingRangeCount { get; init; }
    /// <summary>Repeated field names are counted within each printed register row.</summary>
    public int DuplicateFieldCount { get; init; }
    /// <summary>Field rows intersecting an earlier bit interval in the same register row.</summary>
    public int OverlappingFieldCount { get; init; }
}

/// <summary>Conservative viewer for explicitly selected PeakRDL dump -F text; no generator is invoked.</summary>
public sealed class PeakRdlDumpInspection
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Regex Register = new(@"\A0x([0-9a-fA-F]{1,16})-0x([0-9a-fA-F]{1,16}): ([A-Za-z_][A-Za-z0-9_.\[\]]{0,255})\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Field = new(@"\A[ \t]+\[([0-9]{1,5}):([0-9]{1,5})\] ([A-Za-z_][A-Za-z0-9_]{0,127})\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public async Task<PeakRdlDumpObservation> LoadAsync(string path, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(path, token);
        string text = Utf8.GetString(bytes);
        if (text.Contains('\0')) throw new InvalidDataException("NUL is not valid in a PeakRDL dump.");
        List<PeakRdlRegisterObservation> rows = new List<PeakRdlRegisterObservation>();
        List<PeakRdlFieldObservation>? fields = null;
        string? currentName = null;
        ulong start = 0, end = 0;
        int fieldCount = 0;
        void Finish()
        {
            if (currentName is not null) rows.Add(new(currentName, start, end, Array.AsReadOnly(fields!.ToArray())));
        }
        foreach (string raw in text.Split('\n'))
        {
            token.ThrowIfCancellationRequested();
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            Match match = Register.Match(line);
            if (match.Success)
            {
                Finish();
                if (rows.Count >= 4096) throw new InvalidDataException("PeakRDL register limit exceeded.");
                start = ulong.Parse(match.Groups[1].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                end = ulong.Parse(match.Groups[2].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                if (end < start) throw new InvalidDataException("Invalid register address range.");
                currentName = match.Groups[3].Value; fields = [];
                continue;
            }
            match = Field.Match(line);
            if (!match.Success || fields is null) throw new InvalidDataException("Unsupported or malformed PeakRDL dump line.");
            uint high = uint.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            uint low = uint.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (high < low || ++fieldCount > 16384 || fields.Count >= 256)
                throw new InvalidDataException("Invalid bit range or field limit exceeded.");
            fields.Add(new(match.Groups[3].Value, high, low));
        }
        Finish();
        if (rows.Count == 0) throw new InvalidDataException("No register rows found.");
        int duplicatePaths = rows.Count - rows.Select(row => row.Path).Distinct(StringComparer.Ordinal).Count();
        int overlapCount = 0;
        ulong furthestEnd = 0;
        bool first = true;
        foreach (PeakRdlRegisterObservation? row in rows.OrderBy(row => row.Start).ThenBy(row => row.End))
        {
            token.ThrowIfCancellationRequested();
            if (!first && row.Start <= furthestEnd) overlapCount++;
            if (first || row.End > furthestEnd) furthestEnd = row.End;
            first = false;
        }
        int duplicateFieldCount = 0;
        int overlappingFieldCount = 0;
        foreach (PeakRdlRegisterObservation row in rows)
        {
            token.ThrowIfCancellationRequested();
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            uint furthestFieldHigh = 0;
            bool firstField = true;
            foreach (PeakRdlFieldObservation? field in row.Fields.OrderBy(field => field.Low).ThenBy(field => field.High))
            {
                token.ThrowIfCancellationRequested();
                if (!names.Add(field.Name)) duplicateFieldCount++;
                if (!firstField && field.Low <= furthestFieldHigh) overlappingFieldCount++;
                if (firstField || field.High > furthestFieldHigh) furthestFieldHigh = field.High;
                firstField = false;
            }
        }
        PeakRdlDumpObservation observation = new PeakRdlDumpObservation(path, Convert.ToHexString(SHA256.HashData(bytes)), Array.AsReadOnly(rows.ToArray()))
        {
            DuplicatePathCount = duplicatePaths,
            OverlappingRangeCount = overlapCount,
            DuplicateFieldCount = duplicateFieldCount,
            OverlappingFieldCount = overlappingFieldCount
        };
        await RequireCurrentAsync(observation, token);
        return observation;
    }

    public async Task RequireCurrentAsync(PeakRdlDumpObservation observation, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(observation);
        byte[] expectedDigest = ParseObservationDigest(observation.Sha256);
        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(observation.Path, token);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), expectedDigest))
            throw new InvalidDataException("STALE: PeakRDL dump changed.");
    }

    private static byte[] ParseObservationDigest(string? digest)
    {
        if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit))
            throw new InvalidDataException("PeakRDL observation digest is invalid.");
        try { return Convert.FromHexString(digest); }
        catch (FormatException ex) { throw new InvalidDataException("PeakRDL observation digest is invalid.", ex); }
    }
}
