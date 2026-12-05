namespace CircuitWeave.Studio.Integration;

/// <summary>
/// Opt-in argument fragment for the proposed C# HLS run-policy v1 host route.
/// Callers append this fragment only when explicitly selecting this route; legacy
/// command construction remains untouched.
/// </summary>
public static class CSharpHlsRunPolicyTransportV1
{
    public const string ModeOption = "--validation-mode";

    private static readonly HashSet<string> Modes = new(StringComparer.Ordinal)
    {
        "Prototype", "Engineering", "Qualification"
    };

    /// <summary>Builds the exact two-argument opt-in fragment for a requested mode.</summary>
    public static IReadOnlyList<string> BuildArguments(string explicitRequestedMode)
    {
        ArgumentNullException.ThrowIfNull(explicitRequestedMode);
        if (!Modes.Contains(explicitRequestedMode))
            throw new ArgumentException("Unsupported explicit C# HLS validation mode.", nameof(explicitRequestedMode));

        return Array.AsReadOnly(new[] { ModeOption, explicitRequestedMode });
    }

    /// <summary>Validates an echoed session and result against the explicit host request.</summary>
    public static StudioCSharpHlsRunPolicyResult ReadResult(ReadOnlySpan<byte> resultBytes,
        StudioCSharpHlsRunPolicySession session, string explicitRequestedMode) =>
        CSharpHlsRunPolicyReader.ReadResult(resultBytes, session, explicitRequestedMode);
}
