using System.Globalization;

namespace CircuitWeave.Studio.BindingsExplorer;

/// <summary>Lookup in observed dump intervals; does not resolve arrays or validate a register map.</summary>
public static class PeakRdlAddressLookup
{
    public static bool TryParse(string? text, out ulong address)
    {
        address = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return text.Length is > 2 and <= 18 && ulong.TryParse(text.AsSpan(2),
                NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out address);
        return ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out address);
    }

    public static IReadOnlyList<PeakRdlRegisterObservation> Find(
        PeakRdlDumpObservation dump, ulong address)
    {
        ArgumentNullException.ThrowIfNull(dump);
        return Array.AsReadOnly(dump.Registers.Where(row => row.Start <= address && address <= row.End).ToArray());
    }
}
