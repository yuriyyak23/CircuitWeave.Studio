using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Bindings;

/// <summary>Authoring intent is not an independently resolved binding.</summary>
public enum BindingMatrixResolution { Proposed, Blocked, Unknown }
public enum BindingMatrixAvailability { NoArtifact, Inspected, Blocked, Unsupported, Stale }

public sealed record BindingMatrixRow(
    string ManifestArtifactId, string ManifestSha256, BindingInspectorEntry Entry,
    BindingMatrixResolution Resolution, string ReasonCode, string Reason)
{
    public string BindingId => Entry.BindingId;
    public string Source => Entry.Source.ExactSymbol;
    public string Target => Entry.Hardware.ModuleName;
    public string Provider => Entry.Implementation.ProviderId is { Length: > 0 } provider
        ? provider + (Entry.Implementation.ProviderVersion is { Length: > 0 } version ? " / " + version : " / not published")
        : "Not published";
    // hwbindings/v0.2 has resultWidth but no typed port/interface array.
    public string Interface => Entry.Hardware.ResultWidth is int width
        ? $"result width {width}; ports N/A" : "Ports / interface N/A";
    public string ClockReset => (Entry.Hardware.Clock ?? "clock N/A") +
        " / " + (Entry.Hardware.Reset ?? "reset N/A");
    public string Timing => (Entry.Hardware.LatencyCycles is int cycles
        ? $"latency {cycles}" : "latency N/A") + " · protocol N/A";
    public string Qualification => "Unqualified";
}

/// <summary>One exact accepted manifest with at most one unambiguous accepted lock.</summary>
public sealed record BindingMatrixSnapshot(
    string ProjectId, string ManifestArtifactId, string ManifestSha256,
    string? LockArtifactId, string? LockSha256,
    BindingMatrixAvailability Availability, string Detail,
    IReadOnlyList<BindingMatrixRow> Rows, IReadOnlyList<string> Diagnostics)
{
    public static BindingMatrixSnapshot Empty(string projectId, BindingMatrixAvailability state, string detail) =>
        new(projectId, "", "", null, null, state, detail, [], []);
}

/// <summary>UI-only selection; a fresh revision or digest mismatch clears inspector ownership.</summary>
public sealed record BindingRowSelection(ArtifactDocumentIdentity Document, string BindingId,
    string ViewKind = "bindings-contract")
{
    public BindingMatrixRow? Resolve(BindingMatrixSnapshot? snapshot, long revision)
    {
        if (snapshot is null || snapshot.Availability != BindingMatrixAvailability.Inspected ||
            ViewKind != "bindings-contract" ||
            !Document.IsCurrent(snapshot.ProjectId, revision,
                snapshot.ManifestArtifactId, snapshot.ManifestSha256))
            return null;
        return snapshot.Rows.SingleOrDefault(row =>
            string.Equals(row.BindingId, BindingId, StringComparison.Ordinal) &&
            string.Equals(row.ManifestArtifactId, Document.ArtifactId, StringComparison.Ordinal) &&
            string.Equals(row.ManifestSha256, Document.Sha256, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Bounded, side-effect-free presentation of an already inspected typed v0.2 report.
/// No "verified"/"resolved" status is accepted from the authoring document.
/// </summary>
public static class BindingMatrixProjection
{
    public const int PageSize = 35;
    public const int MaxRows = 2000;
    public const int MaxQuery = 128;

    public static BindingMatrixSnapshot FromInspection(StudioWorkspaceSession session,
        StudioArtifactInspection manifest, StudioArtifactInspection? lockArtifact,
        BindingsInspection report)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(report);

        BindingMatrixSnapshot Refuse(BindingMatrixAvailability state, string reason) =>
            BindingMatrixSnapshot.Empty(session.Project.ProjectId, state, reason);

        if (manifest.Artifact.Kind != StudioArtifactKind.HardwareBindings ||
            !session.Artifacts.Contains(manifest) ||
            !session.Project.Artifacts.Contains(manifest.Artifact) ||
            !IsSha256(manifest.ActualSha256) || manifest.ActualSize <= 0 ||
            (manifest.Artifact.Sha256 is not null && !report.ManifestArtifactHashChecked) ||
            !string.Equals(report.ManifestContentSha256, manifest.ActualSha256,
                StringComparison.OrdinalIgnoreCase))
            return Refuse(BindingMatrixAvailability.Stale,
                "S02_BYTES_STALE: manifest read does not match the accepted artifact identity.");

        if (lockArtifact is not null &&
            (lockArtifact.Artifact.Kind != StudioArtifactKind.ToolchainLock ||
             !session.Artifacts.Contains(lockArtifact) ||
             !session.Project.Artifacts.Contains(lockArtifact.Artifact) ||
             !IsSha256(lockArtifact.ActualSha256) || lockArtifact.ActualSize <= 0 ||
             (lockArtifact.Artifact.Sha256 is not null && !report.LockArtifactHashChecked) ||
             !string.Equals(report.LockContentSha256, lockArtifact.ActualSha256,
                 StringComparison.OrdinalIgnoreCase)))
            return Refuse(BindingMatrixAvailability.Stale,
                "S02_LOCK_STALE: lock read does not match the accepted artifact identity.");

        if (report.Availability == BindingsInspectionAvailability.Empty)
            return Refuse(BindingMatrixAvailability.Unsupported,
                "S02_UNSUPPORTED: no validated typed binding manifest available.");

        if (report.Bindings.Count > MaxRows ||
            report.Bindings.Any(x => string.IsNullOrWhiteSpace(x.BindingId)) ||
            report.Bindings.Select(x => x.BindingId).Distinct(StringComparer.Ordinal).Count() !=
                report.Bindings.Count)
            return Refuse(BindingMatrixAvailability.Blocked,
                "S02_DUPLICATE_OR_LIMIT: duplicate/invalid binding ID or projection budget exceeded.");

        BindingMatrixRow[] rows = report.Bindings.Select(entry =>
        {
            BindingMatrixResolution state;
            string code, reason;
            if (entry.LockMatch == BindingLockMatch.Stale)
            {
                state = BindingMatrixResolution.Blocked;
                code = "S02_LOCK_STALE";
                reason = "The reader reports a stale manifest/lock identity or implementation digest.";
            }
            else if (string.Equals(entry.DeclaredManifestStatus, "blocked",
                         StringComparison.Ordinal))
            {
                state = BindingMatrixResolution.Blocked;
                code = "PRODUCER_BLOCKED";
                reason = entry.BlockReason ?? "Producer authoring status is blocked; typed reason unavailable.";
            }
            else if (entry.LockMatch == BindingLockMatch.Missing)
            {
                state = BindingMatrixResolution.Blocked;
                code = "S02_LOCK_MISSING";
                reason = "No exact lock entry was published for this binding.";
            }
            else if (entry.LockMatch == BindingLockMatch.Uncheckable)
            {
                state = BindingMatrixResolution.Unknown;
                code = "S02_LOCK_UNCHECKABLE";
                reason = "Source assembly, source digest or symbol digest is not pinned.";
            }
            else if (entry.DeclaredManifestStatus == "proposed")
            {
                state = BindingMatrixResolution.Proposed;
                code = "AUTHORING_PROPOSED";
                reason = "Authoring intent only; matching lock bytes do not establish resolution.";
            }
            else
            {
                state = BindingMatrixResolution.Unknown;
                code = "S02_EVIDENCE_NOT_ADMITTED";
                reason = "Producer status is not independent qualification; no verified promotion.";
            }
            // BlockReason is author-supplied, not a trusted semantic diagnostic code.
            if (!string.IsNullOrWhiteSpace(entry.BlockReason) &&
                state != BindingMatrixResolution.Blocked)
            {
                state = BindingMatrixResolution.Blocked;
                code = "PRODUCER_BLOCK_REASON";
                reason = entry.BlockReason;
            }
            return new BindingMatrixRow(manifest.Artifact.Id, manifest.ActualSha256,
                entry, state, code, reason);
        }).ToArray();

        return new(session.Project.ProjectId, manifest.Artifact.Id, manifest.ActualSha256,
            lockArtifact?.Artifact.Id, lockArtifact?.ActualSha256,
            BindingMatrixAvailability.Inspected,
            report.Availability == BindingsInspectionAvailability.Degraded
                ? "Degraded lock inspection · Unqualified"
                : "Typed authoring inspection · Unqualified",
            rows, report.Diagnostics.Take(100).ToArray());
    }

    public static IReadOnlyList<BindingMatrixRow> Filter(
        IReadOnlyList<BindingMatrixRow> rows, string? query, string? status,
        string? sort, int page)
    {
        ArgumentNullException.ThrowIfNull(rows);
        string term = (query ?? "").Trim();
        if (term.Length > MaxQuery) term = term[..MaxQuery];
        var filtered = rows.Where(r =>
            (string.IsNullOrEmpty(term) ||
             r.BindingId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             r.Source.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             r.Target.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             r.Provider.Contains(term, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(status) || status == "All" ||
             (status == "Qualified" ? false :
                 string.Equals(r.Resolution.ToString(), status, StringComparison.Ordinal))));
        filtered = sort switch
        {
            "Provider" => filtered.OrderBy(r => r.Provider, StringComparer.Ordinal)
                .ThenBy(r => r.BindingId, StringComparer.Ordinal),
            "Resolution" => filtered.OrderBy(r => r.Resolution)
                .ThenBy(r => r.BindingId, StringComparer.Ordinal),
            _ => filtered.OrderBy(r => r.Source, StringComparer.Ordinal)
                .ThenBy(r => r.BindingId, StringComparer.Ordinal)
        };
        // A bounded page, not a Render-time projection of the entire dataset.
        return filtered.Skip(Math.Max(0, page) * PageSize).Take(PageSize).ToArray();
    }

    public static int Count(IReadOnlyList<BindingMatrixRow> rows, string? query, string? status) =>
        // Keep count and presentation predicates in sync, without a second parser.
        FilterAllCount(rows, query, status);

    private static int FilterAllCount(IReadOnlyList<BindingMatrixRow> rows, string? query, string? status)
    {
        string term = (query ?? "").Trim();
        if (term.Length > MaxQuery) term = term[..MaxQuery];
        return rows.Count(r =>
            (string.IsNullOrEmpty(term) ||
             r.BindingId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             r.Source.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             r.Target.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             r.Provider.Contains(term, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(status) || status == "All" ||
             (status != "Qualified" &&
              string.Equals(r.Resolution.ToString(), status, StringComparison.Ordinal))));
    }

    private static bool IsSha256(string? digest) => digest is { Length: 64 } &&
        digest.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}
