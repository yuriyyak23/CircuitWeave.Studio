using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.BindingsExplorer;

/// <summary>A read-only projection. These names describe the producer's authored data, not an admitted Roslyn body.</summary>
public sealed record BindingSourceIdentity(
    string Repository, string Commit, string RelativePath, string? Assembly,
    string DeclaringType, string Member, string MemberKind,
    IReadOnlyList<string> ParameterTypes, string ReturnType, int GenericArity,
    string? SourceDigest, string? SymbolDigest)
{
    // The complete signature, not a method display name, distinguishes overloads.
    public string ExactSymbol =>
        $"{DeclaringType}.{Member}{(GenericArity == 0 ? "" : "<" + GenericArity + ">")}" +
        $"({string.Join(", ", ParameterTypes)}): {ReturnType} [{MemberKind}]";

    public StudioSourceLocation Location =>
        new(Repository, Commit, RelativePath, Symbol: ExactSymbol);
}

public sealed record BindingHardwareIntent(
    string ModuleName, string Kind, string SemanticId,
    int? ResultWidth, string? Signedness, string? Overflow,
    int? LatencyCycles, int? InitiationInterval, string? Clock, string? Reset);

public sealed record BindingImplementationIntent(
    string Kind, string? ComponentType, string? ProviderId,
    string? ProviderVersion, string? ModuleTop);

public sealed record BindingPolicyIntent(
    string LanguageProfile, string Target, IReadOnlyList<string> RequiredLadder);

public sealed record BindingLockDetails(
    string SourceSymbolDigest, string SemanticContractDigest,
    string ImplementationDigest, string DeclaredStatus);

/// <summary>Uncheckable means a well-formed lock cannot be compared to missing producer identity pins.</summary>
public enum BindingLockMatch { Missing, ManifestMatched, Stale, Uncheckable }
public enum BindingsInspectionAvailability { Empty, Available, Degraded }

public sealed record BindingInspectorEntry(
    string BindingId, int Revision, string DeclaredManifestStatus,
    string? BlockReason, BindingSourceIdentity Source,
    BindingHardwareIntent Hardware, BindingImplementationIntent Implementation,
    BindingPolicyIntent Policy, int UntrustedEvidenceCount,
    string ImplementationDigest, BindingLockMatch LockMatch,
    BindingLockDetails? Lock)
{
    // Actual runtime-attribute extraction and resolver owner are not fields in hwbindings/v0.2.
    public string AttributeIntent => "NOT AVAILABLE (no attributes field in hwbindings/v0.2)";
    public string ResolverOwner => "NOT RESOLVED (no resolver owner field)";
    public string Acceptance => "NOT ATTESTED";
    public string Qualification => "UNQUALIFIED";
    public StudioDocumentTrust Trust => StudioDocumentTrust.StructuralOnly;
}

public sealed record BindingsManifestDocument(
    string CanonicalJson, string ManifestDigest, string ToolchainDigest,
    string GeneratorTargetFramework, string SdkPin, string LanguageVersion,
    string HardwareLanguageProfile, string Backend,
    IReadOnlyList<BindingInspectorEntry> Entries);

public sealed record BindingsLockDocument(
    string ManifestDigest, string SourceClosureDigest,
    string ToolchainDigest, string TargetDigest,
    IReadOnlyDictionary<string, BindingLockDetails> Bindings);

public sealed record BindingsInspection(
    BindingsInspectionAvailability Availability,
    IReadOnlyList<BindingInspectorEntry> Bindings,
    string? ManifestDigest, string? ToolchainDigest,
    string? TargetDigest, string? SourceClosureDigest,
    IReadOnlyList<string> Diagnostics,
    bool ManifestArtifactHashChecked = false,
    bool LockArtifactHashChecked = false)
{
    // Raw artifact byte SHA-256 in workspace reads; UTF-8 text SHA-256 for
    // callers using the in-memory JSON-string API.
    public string? CanonicalManifest { get; init; }
    public string? ManifestContentSha256 { get; init; }
    public string? LockContentSha256 { get; init; }
    // Already schema-validated by the existing bounded v0.1 reader; never executable content.
    public BindingsLockDocument? LockDocument { get; init; }
    public StudioDocumentTrust Trust => Availability == BindingsInspectionAvailability.Empty
        ? StudioDocumentTrust.Untrusted : StudioDocumentTrust.StructuralOnly;
    public StudioEvidenceStatus Verification => StudioEvidenceStatus.NotRun;
    public string Qualification => "UNQUALIFIED";
    public string Acceptance => "NOT ATTESTED";

    public static BindingsInspection Empty(string reason) =>
        new(BindingsInspectionAvailability.Empty, [], null, null, null, null,
            [reason, "NOT RUN / UNQUALIFIED: no binding evidence was established."]);
}

public sealed class BindingsInspectorException(string code, string message)
    : Exception($"{code}: {message}")
{
    public string Code { get; } = code;
}

public static class BindingsInspectorCodes
{
    public const string InvalidSchema = "S05_SCHEMA";
    public const string InvalidData = "S05_INVALID";
    public const string DuplicateBinding = "S05_DUPLICATE";
    public const string ConflictingSourceOwner = "S05_OWNER";
    public const string InvalidDigest = "S05_DIGEST";
    public const string InvalidPath = "S05_PATH";
    public const string TooLarge = "S05_LIMIT";
    public const string InvalidArtifact = "S05_ARTIFACT";
}
