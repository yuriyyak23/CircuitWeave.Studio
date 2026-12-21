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
    public string ProviderId => Entry.Implementation.ProviderId ?? "";
    public string Width => Entry.Hardware.ResultWidth?.ToString() ?? "N/A";
    public string Latency => Entry.Hardware.LatencyCycles?.ToString() ?? "N/A";
    public string LockState => Entry.LockMatch.ToString();
    public string ReasonOrigin => ReasonCode.StartsWith("PRODUCER_", StringComparison.Ordinal)
        || ReasonCode.StartsWith("AUTHORING_", StringComparison.Ordinal)
        ? "Producer-authored / unqualified"
        : ReasonCode.StartsWith("S02_LOCK_", StringComparison.Ordinal)
            ? "Reader lock/pin inspection · NOT hardware verification"
            : "Studio trust gate · no independent resolution";
    public bool HasLockConflict => Entry.LockMatch == BindingLockMatch.Stale;
}

/// <summary>One exact accepted manifest with at most one unambiguous accepted lock.</summary>
public sealed record BindingMatrixSnapshot(
    string ProjectId, string ManifestArtifactId, string ManifestSha256,
    string? LockArtifactId, string? LockSha256,
    BindingMatrixAvailability Availability, string Detail,
    IReadOnlyList<BindingMatrixRow> Rows, IReadOnlyList<string> Diagnostics)
{
    internal string? CanonicalManifest { get; init; }
    public static BindingMatrixSnapshot Empty(string projectId, BindingMatrixAvailability state, string detail) =>
        new(projectId, "", "", null, null, state, detail, [], []);
}

/// <summary>UI-only selection; a fresh revision or digest mismatch clears inspector ownership.</summary>
public sealed record BindingRowSelection(ArtifactDocumentIdentity Document, string BindingId,
    string ViewKind = "bindings-contract", string? LockArtifactId = null, string? LockSha256 = null)
{
    public BindingMatrixRow? Resolve(BindingMatrixSnapshot? snapshot, long revision)
    {
        if (snapshot is null || snapshot.Availability != BindingMatrixAvailability.Inspected ||
            snapshot.Rows.Count > BindingMatrixProjection.MaxRows ||
            string.IsNullOrWhiteSpace(BindingId) || ViewKind != "bindings-contract" ||
            !Document.IsCurrent(snapshot.ProjectId, revision,
                snapshot.ManifestArtifactId, snapshot.ManifestSha256) ||
            !string.Equals(LockArtifactId, snapshot.LockArtifactId, StringComparison.Ordinal) ||
            !string.Equals(LockSha256, snapshot.LockSha256, StringComparison.OrdinalIgnoreCase))
            return null;
        // A malformed display projection must not throw or pick the first duplicate.
        // Every row belongs to this one accepted manifest, even unrelated rows.
        BindingMatrixRow? match = null;
        foreach (BindingMatrixRow row in snapshot.Rows)
        {
            if (row is null ||
                !string.Equals(row.ManifestArtifactId, Document.ArtifactId, StringComparison.Ordinal) ||
                !string.Equals(row.ManifestSha256, Document.Sha256, StringComparison.OrdinalIgnoreCase))
                return null;
            if (!string.Equals(row.BindingId, BindingId, StringComparison.Ordinal)) continue;
            if (match is not null) return null;
            match = row;
        }
        return match;
    }
}

/// <summary>A bounded page of sorted authoring rows; not hardware evidence.</summary>
public sealed record BindingMatrixPage(int MatchCount, int PageCount, int Index,
    IReadOnlyList<BindingMatrixRow> Rows);

/// <summary>
/// Bounded, side-effect-free presentation of an already inspected typed v0.2 report.
/// No "verified"/"resolved" status is accepted from the authoring document.
/// </summary>
public static class BindingMatrixProjection
{
    public const int PageSize = 35;
    public const int MaxRows = 4096; // matches the strict existing v0.2 reader cap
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
            !manifest.HasDeclaredDigest || !report.ManifestArtifactHashChecked ||
            manifest.Artifact.ByteLength != manifest.ActualSize ||
            !string.Equals(manifest.Artifact.Sha256, manifest.ActualSha256, StringComparison.Ordinal) ||
            !string.Equals(report.ManifestContentSha256, manifest.ActualSha256,
                StringComparison.OrdinalIgnoreCase))
            return Refuse(BindingMatrixAvailability.Stale,
                "S02_BYTES_STALE: manifest read does not match the accepted artifact identity.");

        if (lockArtifact is not null &&
            (lockArtifact.Artifact.Kind != StudioArtifactKind.ToolchainLock ||
             !session.Artifacts.Contains(lockArtifact) ||
             !session.Project.Artifacts.Contains(lockArtifact.Artifact) ||
             !IsSha256(lockArtifact.ActualSha256) || lockArtifact.ActualSize <= 0 ||
             !lockArtifact.HasDeclaredDigest || !report.LockArtifactHashChecked ||
             lockArtifact.Artifact.ByteLength != lockArtifact.ActualSize ||
             !string.Equals(lockArtifact.Artifact.Sha256, lockArtifact.ActualSha256, StringComparison.Ordinal) ||
             !string.Equals(report.LockContentSha256, lockArtifact.ActualSha256,
                 StringComparison.OrdinalIgnoreCase)))
            return Refuse(BindingMatrixAvailability.Stale,
                "S02_LOCK_STALE: lock read does not match the accepted artifact identity.");

        // Byte identity is necessary but not sufficient: a digest-pinned lock from
        // another authored manifest must not be presented as an inspected pair.
        // The existing typed reader owns canonical digest semantics.
        if (lockArtifact is not null &&
            (report.LockDocument is null || string.IsNullOrWhiteSpace(report.ManifestDigest) ||
             !string.Equals(report.LockDocument.ManifestDigest, report.ManifestDigest,
                 StringComparison.Ordinal) ||
             !string.Equals(report.LockDocument.ToolchainDigest, report.ToolchainDigest,
                 StringComparison.Ordinal)))
            return Refuse(BindingMatrixAvailability.Blocked,
                "S02_PAIR_SCOPE: admitted lock belongs to another manifest/toolchain scope; no inferred compatibility.");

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
            Array.AsReadOnly(rows), Array.AsReadOnly(report.Diagnostics.Take(100).ToArray()))
            { CanonicalManifest = report.CanonicalManifest };
    }

    /// <summary>Bounded deterministic table. Filtering never resolves hardware or accepts evidence.</summary>
    public static IReadOnlyList<BindingMatrixRow> Filter(
        IReadOnlyList<BindingMatrixRow> rows, string? query, string? status,
        string? sort, int page, string? provider = null, bool descending = false,
        string? reasonCode = null, bool exactProvider = false,
        string? providerVersion = null, bool exactVersion = false)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return OrderMatches(rows, query, status, sort, provider, descending, reasonCode,
                exactProvider, providerVersion, exactVersion)
            .Skip((int)Math.Min((long)Math.Max(0, page) * PageSize, int.MaxValue))
            .Take(PageSize).ToArray();
    }

    /// <summary>Prepare bounded rows once for the exact snapshot and filter/sort inputs.</summary>
    public static IReadOnlyList<BindingMatrixRow> PrepareRows(BindingMatrixSnapshot? snapshot,
        string? query, string? status, string? sort, string? provider = null,
        bool descending = false, string? reasonCode = null, bool exactProvider = false,
        string? providerVersion = null, bool exactVersion = false)
    {
        if (snapshot is null || snapshot.Availability != BindingMatrixAvailability.Inspected ||
            snapshot.Rows.Count > MaxRows)
            return Array.Empty<BindingMatrixRow>();
        return OrderMatches(snapshot.Rows, query, status, sort, provider, descending,
            reasonCode, exactProvider, providerVersion, exactVersion).ToArray();
    }

    /// <summary>Clamp the displayed page without filtering or sorting again.</summary>
    public static BindingMatrixPage GetPage(IReadOnlyList<BindingMatrixRow> ordered, int page)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        if (ordered.Count > MaxRows)
            return new(0, 1, 0, Array.Empty<BindingMatrixRow>());
        int count = ordered.Count;
        int pages = Math.Max(1, (count + PageSize - 1) / PageSize);
        int index = Math.Clamp(page, 0, pages - 1);
        int start = index * PageSize;
        BindingMatrixRow[] visible = new BindingMatrixRow[Math.Min(PageSize, count - start)];
        for (int i = 0; i < visible.Length; i++)
            visible[i] = ordered[start + i];
        return new(count, pages, index, visible);
    }

    private static IOrderedEnumerable<BindingMatrixRow> OrderMatches(
        IReadOnlyList<BindingMatrixRow> rows, string? query, string? status, string? sort,
        string? provider, bool descending, string? reasonCode, bool exactProvider,
        string? providerVersion, bool exactVersion)
    {
        IEnumerable<BindingMatrixRow> filtered = Matches(rows, query, status, provider,
            reasonCode, exactProvider, providerVersion, exactVersion);
        IOrderedEnumerable<BindingMatrixRow> ordered = sort switch
        {
            "Provider" => descending
                ? filtered.OrderByDescending(r => r.ProviderId, StringComparer.Ordinal)
                : filtered.OrderBy(r => r.ProviderId, StringComparer.Ordinal),
            "Target" => descending
                ? filtered.OrderByDescending(r => r.Target, StringComparer.Ordinal)
                : filtered.OrderBy(r => r.Target, StringComparer.Ordinal),
            "Width" => descending
                ? filtered.OrderByDescending(r => r.Entry.Hardware.ResultWidth)
                : filtered.OrderBy(r => r.Entry.Hardware.ResultWidth),
            "Clock" => descending
                ? filtered.OrderByDescending(r => r.ClockReset, StringComparer.Ordinal)
                : filtered.OrderBy(r => r.ClockReset, StringComparer.Ordinal),
            "Latency" => descending
                ? filtered.OrderByDescending(r => r.Entry.Hardware.LatencyCycles)
                : filtered.OrderBy(r => r.Entry.Hardware.LatencyCycles),
            "Lock" => descending
                ? filtered.OrderByDescending(r => r.LockState, StringComparer.Ordinal)
                : filtered.OrderBy(r => r.LockState, StringComparer.Ordinal),
            "Resolution" => descending
                ? filtered.OrderByDescending(r => r.Resolution)
                : filtered.OrderBy(r => r.Resolution),
            _ => descending
                ? filtered.OrderByDescending(r => r.Source, StringComparer.Ordinal)
                : filtered.OrderBy(r => r.Source, StringComparer.Ordinal)
        };
        return ordered.ThenBy(r => r.BindingId, StringComparer.Ordinal);
    }

    public static int Count(IReadOnlyList<BindingMatrixRow> rows,
        string? query, string? status, string? provider = null,
        string? reasonCode = null, bool exactProvider = false,
        string? providerVersion = null, bool exactVersion = false)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return Matches(rows, query, status, provider,
            reasonCode, exactProvider, providerVersion, exactVersion).Count();
    }

    private static IEnumerable<BindingMatrixRow> Matches(
        IReadOnlyList<BindingMatrixRow> rows, string? query, string? status, string? provider,
        string? reasonCode, bool exactProvider, string? providerVersion, bool exactVersion)
    {
        string term = (query ?? "").Trim();
        if (term.Length > MaxQuery) term = term[..MaxQuery];
        string providerTerm = (provider ?? "").Trim();
        if (providerTerm.Length > MaxQuery) providerTerm = providerTerm[..MaxQuery];
        string reasonTerm = (reasonCode ?? "").Trim();
        if (reasonTerm.Length > 128) reasonTerm = reasonTerm[..128];
        return rows.Where(r =>
            (reasonTerm.Length == 0 ||
             string.Equals(r.ReasonCode, reasonTerm, StringComparison.Ordinal)) &&
            (term.Length == 0 ||
             r.BindingId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             r.Source.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             r.Target.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             r.Provider.Contains(term, StringComparison.OrdinalIgnoreCase)) &&
            (providerTerm.Length == 0 ||
             (exactProvider ? string.Equals(r.ProviderId, providerTerm, StringComparison.Ordinal)
                 : r.ProviderId.Contains(providerTerm, StringComparison.OrdinalIgnoreCase))) &&
            (!exactVersion || string.Equals(r.Entry.Implementation.ProviderVersion ?? "",
                providerVersion ?? "", StringComparison.Ordinal)) &&
            (status is null or "" or "All" or "Unresolved" ||
             (status == "Qualified" ? false :
              status == "Lock conflict" ? r.HasLockConflict :
              status == "Reader issue" ? r.Entry.LockMatch != BindingLockMatch.ManifestMatched :
              status == "Provider missing" ? string.IsNullOrEmpty(r.ProviderId) :
              status == "Needs attention" ? r.Resolution is
                  BindingMatrixResolution.Blocked or BindingMatrixResolution.Unknown :
              string.Equals(r.Resolution.ToString(), status, StringComparison.Ordinal))));
    }

    private static bool IsSha256(string? digest) => digest is { Length: 64 } &&
        digest.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}
