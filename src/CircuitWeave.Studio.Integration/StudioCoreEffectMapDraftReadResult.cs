namespace CircuitWeave.Studio.Integration;

public enum StudioCoreEffectMapDraftRefusalCode
{
    MissingArtifact,
    InvalidOrNonCanonicalSyntax,
    Cancelled,
    SemanticAdmissionUnavailable
}

/// <summary>Parse-only result. Syntax success never grants BIR, Host or publication authority.</summary>
public sealed record StudioCoreEffectMapDraftReadResult(
    bool CandidateOnly,
    StudioCoreEffectMapDraftRefusalCode? Refusal,
    string Diagnostic)
{
    public bool CapabilityAvailable => false;
    public bool Accepted => CandidateOnly && Refusal is null;

    public StudioCoreEffectMapDraftReadResult RequireSemanticAdmission() =>
        Refusal is not null ? this : new(false, StudioCoreEffectMapDraftRefusalCode.SemanticAdmissionUnavailable,
            "Semantic admission requires the approved Core facade and independently held Host context.");

    public static StudioCoreEffectMapDraftReadResult ReadSyntaxOnly(
        ReadOnlyMemory<byte> bytes, CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (bytes.IsEmpty)
                return new(false, StudioCoreEffectMapDraftRefusalCode.MissingArtifact, "Effect map is absent.");
            return StudioCoreEffectMapDraftParser.HasCanonicalSyntax(bytes, token)
                ? new(true, null, "Effect map syntax is readable; semantic admission remains unavailable.")
                : new(false, StudioCoreEffectMapDraftRefusalCode.InvalidOrNonCanonicalSyntax, "Effect map syntax is invalid or non-canonical.");
        }
        catch (OperationCanceledException)
        {
            return new(false, StudioCoreEffectMapDraftRefusalCode.Cancelled, "Effect map parsing was cancelled.");
        }
    }
}
