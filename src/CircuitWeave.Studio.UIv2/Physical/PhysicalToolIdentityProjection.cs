using CircuitWeave.Studio.UIv2.Tooling;

namespace CircuitWeave.Studio.UIv2.Physical;

/// <summary>Displays exact local profile pins without promoting them to evidence.</summary>
public sealed record PhysicalToolIdentityDisplay(
    string? ExecutableSha256, string? RuntimeSha256, string? TargetDataSha256)
{
    public static PhysicalToolIdentityDisplay From(ToolProfileSnapshot? snapshot, bool loading)
    {
        if (loading || snapshot is null || snapshot.Readiness == ToolReadiness.Stale)
            return new(null, null, null);
        return From(snapshot.Pins.FirstOrDefault(p =>
            p.Id.Equals("nextpnr-ice40", StringComparison.OrdinalIgnoreCase)));
    }

    public static PhysicalToolIdentityDisplay From(ToolProfileRow? row)
    {
        if (row is null) return new(null, null, null);
        return new(ExactSha256(row.ExecutableSha256), ExactSha256(row.RuntimeIdentity),
            ExactSha256(row.TargetDataIdentity));
    }

    private static string? ExactSha256(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit) ? value.ToUpperInvariant() : null;
}
