namespace CircuitWeave.Studio.Integration;

/// <summary>UI-neutral diagnostic row for one Core BIR/STA reader result.</summary>
public sealed record StudioCoreBirStaDiagnosticRow(
    string Code, string Severity, string Message, string? SourcePath, int? Start, int? Length);

/// <summary>
/// Stable read-only projection of a Core BIR/STA refusal or accepted diagnostic set. The
/// projection preserves typed refusal identity and never turns a candidate into a capability.
/// </summary>
public sealed record StudioCoreBirStaDiagnosticProjection(
    string Status,
    string? RefusalCode,
    string Message,
    IReadOnlyList<StudioCoreBirStaDiagnosticRow> Rows)
{
    public bool IsAvailable => Status == "CandidateOnly";
    public bool IsRefused => RefusalCode is not null;
    public bool CapabilityAvailable => false;

    public static StudioCoreBirStaDiagnosticProjection From(StudioCoreBirStaReadResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        List<StudioCoreBirStaDiagnosticRow> rows = new(result.SourceDiagnostics.Count + 1);
        foreach (StudioCoreBirStaSourceDiagnostic diagnostic in result.SourceDiagnostics)
            rows.Add(new(diagnostic.Code, diagnostic.Severity, diagnostic.Message,
                diagnostic.SourcePath, diagnostic.Start, diagnostic.Length));

        if (result.Refusal is { } refusal)
            rows.Insert(0, new("CW-STA-" + refusal.ToString(), "error",
                result.Diagnostic ?? "Core BIR/STA artifact was refused.", null, null, null));
        else if (result.Artifact is not null)
            rows.Insert(0, new("CW-STA-CANDIDATE", "info",
                "Core BIR/STA candidate was read with publication and admission pending.",
                result.Artifact.SourcePath, null, null));

        string status = result.Artifact is not null ? StudioCoreBirStaArtifactV1.Status : "Unavailable";
        return new(status, result.Refusal?.ToString(), result.Diagnostic ??
            (result.Artifact is not null ? "Core BIR/STA candidate is available for inspection." :
                "Core BIR/STA artifact is unavailable."), Array.AsReadOnly(rows.ToArray()));
    }
}
