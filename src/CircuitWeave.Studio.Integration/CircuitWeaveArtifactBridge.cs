using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

public sealed record CircuitWeaveCompilerDescriptor(
    string Repository, string Commit, string HardwareIrSchema,
    string BindingsSchema, string? CommandPath = null);
public sealed record CircuitWeaveBuildArtifact(
    StudioArtifactReference Reference, StudioProvenance Provenance,
    StudioDocumentTrust Trust, bool CandidateOnly = true);

/// <summary>
/// Defines a data-only integration seam. No dependency on CircuitWeave assemblies:
/// versions and file formats must be matched explicitly.
/// </summary>
public interface ICircuitWeaveArtifactBridge
{
    CircuitWeaveCompilerDescriptor Target { get; }
    Task<StudioLoadResult<StudioGraphSnapshot>> ImportHwirAsync(
        string artifactPath, CancellationToken cancellationToken = default);
}

public sealed class CircuitWeaveReadOnlyBridge : ICircuitWeaveArtifactBridge
{
    private readonly HwirGraphImport _reader = new();
    public CircuitWeaveCompilerDescriptor Target { get; } = new(
        "https://github.com/yuriyyak23/CircuitWeave",
        "unlocked", "hwir/v0.1", "hwbindings/v0.2");

    public Task<StudioLoadResult<StudioGraphSnapshot>> ImportHwirAsync(
        string artifactPath, CancellationToken cancellationToken = default) =>
        _reader.ReadAsync(artifactPath, cancellationToken);

    /// <summary>Reads the versioned NOP export as a candidate while preserving refusal metadata.</summary>
    public StudioNopReaderReadyCandidateV1? ReadNopReaderReadyCandidate(
        ReadOnlyMemory<byte> exportBytes, StudioNopReaderReadyExpectationV1 expected,
        out string? refusal)
    {
        if (StudioNopReaderReadyExportBoundaryV1.TryRead(exportBytes, expected, out var candidate, out refusal))
            return candidate;
        return null;
    }
}

/// <summary>
/// Future optional connection: invoke CLI with its own trusted ToolBridge profile;
/// may not execute arbitrary .cs/.dll from project files.
/// </summary>
public interface ICircuitWeaveCompilerSession
{
    Task<StudioLoadResult<IReadOnlyList<CircuitWeaveBuildArtifact>>> InspectAsync(
        string workspace, CancellationToken cancellationToken = default);
    Task<StudioLoadResult<IReadOnlyList<CircuitWeaveBuildArtifact>>> BuildCandidateAsync(
        string approvedManifestPath, CancellationToken cancellationToken = default);
}
