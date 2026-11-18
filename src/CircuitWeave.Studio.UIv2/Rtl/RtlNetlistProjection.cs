using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Schematic;
using CircuitWeave.Studio.Schematic.External;

namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>
/// A separately inspected, immutable publication member. Its topology is NOT an
/// accepted RTL-to-netlist relation and does not assert equivalence.
/// </summary>
public sealed record RtlNetlistArtifact(
    RtlDocumentIdentity Identity, string AbsolutePath, long ByteLength, string? BlockReason)
{
    public bool IsAvailable => BlockReason is null;
}

public sealed record RtlNetlistLoaded(
    StudioWorkspaceSession Session, long Revision, RtlNetlistArtifact Artifact,
    SchematicSnapshot Snapshot, RtlNetlistConnectivityIndex? Connectivity = null)
{
    public bool IsCurrent(StudioWorkspaceSession? session, long revision, bool stale) =>
        !stale && ReferenceEquals(Session, session) && Revision == revision &&
        RtlNetlistProjection.Enumerate(session, revision).Any(x =>
            x.Identity == Artifact.Identity && x.AbsolutePath == Artifact.AbsolutePath &&
            x.ByteLength == Artifact.ByteLength && x.IsAvailable);
}

public sealed record RtlNetlistPortPage(
    IReadOnlyList<SchematicPort> Ports, int Index, int PageCount);

/// <summary>
/// UIv2's one-way adapter to the EXISTING bounded Studio Yosys inspector.
/// Enumerate performs no I/O. Only explicit Inspect invokes an asynchronous
/// safe-path read of the exact artifact already admitted by WorkspaceLoader.
/// No synthesis, executable resolution, shell, tool registry or native process.
/// </summary>
public static class RtlNetlistProjection
{
    public const int MaxNetlists = 8;
    private const int PortsPerPage = 40;

    public static RtlNetlistPortPage PagePorts(SchematicModule module, int page)
    {
        int count = module.Ports.Count;
        if (count == 0) return new([], 0, 0);

        int pages = (count - 1) / PortsPerPage + 1;
        int index = Math.Clamp(page, 0, pages - 1);
        return new(module.Ports.Skip(index * PortsPerPage).Take(PortsPerPage).ToArray(),
            index, pages);
    }

    public static IReadOnlyList<RtlNetlistArtifact> Enumerate(
        StudioWorkspaceSession? session, long revision)
    {
        if (session is null || revision < 1) return [];
        StudioArtifactInspection[] matches = session.Artifacts
            .Where(a => a.Artifact.Kind == StudioArtifactKind.YosysNetlist)
            .Take(MaxNetlists + 1).ToArray();
        if (matches.Length > MaxNetlists) return []; // no arbitrary prefix
        List<RtlNetlistArtifact> result = new List<RtlNetlistArtifact>(matches.Length);
        foreach (StudioArtifactInspection? inspected in matches)
        {
            StudioArtifactReference artifact = inspected.Artifact;
            string digest = inspected.ActualSha256 ?? "";
            RtlDocumentIdentity identity = new RtlDocumentIdentity(
                session.Project.ProjectId, revision, artifact.Id, digest, true, "Netlist");
            string? reason = null;
            if (session.Artifacts.Count(a =>
                    string.Equals(a.Artifact.Id, artifact.Id, StringComparison.Ordinal)) != 1 ||
                session.Project.Artifacts.Count(a => a == artifact) != 1)
                reason = "Ambiguous netlist artifact ID or manifest declaration.";
            else if (!IsSha256(digest) || !inspected.HasDeclaredDigest ||
                     !string.Equals(digest, artifact.Sha256, StringComparison.OrdinalIgnoreCase))
                reason = "Netlist SHA-256 is missing or differs from the manifest.";
            else if (inspected.ActualSize is < 1 or > 4 * 1024 * 1024 ||
                     inspected.ActualSize != artifact.ByteLength)
                reason = "Netlist size is absent, mismatched or exceeds the 4 MiB inspector budget.";
            else if (!Path.IsPathFullyQualified(inspected.AbsolutePath))
                reason = "Inspected netlist has no absolute pinned path.";
            result.Add(new(identity, inspected.AbsolutePath, inspected.ActualSize, reason));
        }
        return result;
    }

    public static async Task<RtlNetlistLoaded> InspectAsync(
        StudioWorkspaceSession session, long revision, RtlNetlistArtifact selected,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(selected);
        RtlNetlistArtifact? current = Enumerate(session, revision).SingleOrDefault(x =>
            x.Identity == selected.Identity && x.AbsolutePath == selected.AbsolutePath &&
            x.ByteLength == selected.ByteLength && x.IsAvailable);
        if (current is null)
            throw new InvalidDataException("Blocked: ambiguous, stale or uninspected netlist artifact.");
        cancellationToken.ThrowIfCancellationRequested();
        // YosysFileInspection refuses links/junctions, unsafe paths and files >4 MiB;
        // it parses on a bounded subset and reads twice to detect concurrent changes.
        YosysFileObservation observed = await new YosysFileInspection()
            .LoadAsync(current.AbsolutePath, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (observed.ByteLength != current.ByteLength ||
            !string.Equals(observed.Sha256, current.Identity.Sha256,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Blocked: observed netlist SHA-256/size differs from accepted snapshot.");
        // This pure index is built on the same explicit worker as JSON inspection,
        // before showing a new accepted structural view on the UI thread.
        RtlNetlistConnectivityIndex index = RtlNetlistConnectivityIndex.Build(
            observed.Snapshot, cancellationToken);
        return new(session, revision, current, observed.Snapshot, index);
    }

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}
