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

    /// <summary>
    /// Builds the exact opt-in argument fragment agreed with the Core draft.
    /// The caller must supply paths to its session input and fresh result sidecar.
    /// </summary>
    public static IReadOnlyList<string> BuildArguments(string explicitRequestedMode,
        string sessionPath, string resultPath)
    {
        ArgumentNullException.ThrowIfNull(explicitRequestedMode);
        ArgumentNullException.ThrowIfNull(sessionPath);
        ArgumentNullException.ThrowIfNull(resultPath);
        if (!Modes.Contains(explicitRequestedMode))
            throw new ArgumentException("Unsupported explicit C# HLS validation mode.", nameof(explicitRequestedMode));
        if (string.IsNullOrWhiteSpace(sessionPath) || string.IsNullOrWhiteSpace(resultPath) ||
            sessionPath != sessionPath.Trim() || resultPath != resultPath.Trim())
            throw new ArgumentException("Run-policy sidecar paths must be explicit, bounded command arguments.");

        return Array.AsReadOnly(new[]
        {
            ModeOption, explicitRequestedMode,
            "--run-policy-session", sessionPath,
            "--run-policy-result", resultPath
        });
    }

    /// <summary>Validates an echoed session and result against the explicit host request.</summary>
    public static StudioCSharpHlsRunPolicyResult ReadResult(ReadOnlySpan<byte> resultBytes,
        StudioCSharpHlsRunPolicySession session, string explicitRequestedMode) =>
        CSharpHlsRunPolicyReader.ReadResult(resultBytes, session, explicitRequestedMode);
}
