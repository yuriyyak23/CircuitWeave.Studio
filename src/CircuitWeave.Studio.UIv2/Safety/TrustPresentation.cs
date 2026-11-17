namespace CircuitWeave.Studio.UIv2.Safety;

/// <summary>
/// Deliberately separates accepted bytes, executed tools and independent evidence.
/// No status computed in UIv2 can produce VerifiedEvidence.
/// </summary>
public enum DisplayTrust { NoProject, StructuralOnly, Unqualified, NotRun, Blocked, Stale }

public static class TrustPresentation
{
    public static string Label(DisplayTrust status) => status switch
    {
        DisplayTrust.NoProject => "No project",
        DisplayTrust.StructuralOnly => "Structural only",
        DisplayTrust.Unqualified => "Unqualified",
        DisplayTrust.NotRun => "Not run",
        DisplayTrust.Blocked => "Blocked",
        DisplayTrust.Stale => "Stale snapshot",
        _ => "Unknown"
    };

    public static bool GrantsHardwareVerification(DisplayTrust _) => false;

    public static string Detail(DisplayTrust status) => status switch
    {
        DisplayTrust.NoProject => "No validated studio.project.json is loaded.",
        DisplayTrust.StructuralOnly => "A published structure is visible, not independent verification.",
        DisplayTrust.Unqualified => "A captured artifact or receipt is not hardware proof.",
        DisplayTrust.NotRun => "No qualified run has been observed.",
        DisplayTrust.Blocked => "Required capability or security gate is unavailable.",
        DisplayTrust.Stale => "Only a previous accepted capture may be shown.",
        _ => "No authority"
    };
}

