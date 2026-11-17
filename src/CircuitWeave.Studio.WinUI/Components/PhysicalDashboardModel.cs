// SPDX-License-Identifier: GPL-3.0-only
// UX10: immutable, bounded UI projections. Never parse native reports or launch EDA.
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Presentation.External.Physical;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// A host must first select independent current-target pins and project the
/// authenticated report with PhysicalReportProjection.Read. Merely matching
/// bytes declared by the report or manifest cannot create this binding.
/// </summary>
internal sealed record PhysicalReportBinding(
    PhysicalReportView View, string ProjectPath, string ProjectId, long SnapshotRevision);

internal sealed record PhysicalArtifactRow(
    string Id, string Kind, string MediaType, string RelativePath,
    string DeclaredDigest, string ObservedDigest, long? DeclaredBytes,
    long ObservedBytes, string Integrity, bool PhysicalCandidate);

internal sealed record PhysicalArtifactSearchResult(
    IReadOnlyList<PhysicalArtifactRow> Rows, int TotalMatches, bool QueryTooLong)
{
    internal bool Truncated => TotalMatches > Rows.Count;
}

internal sealed record PhysicalMetricRow(
    string ReportId, string Tool, string Target, string ToolVersion,
    string SnapshotSha256, string ConstraintsSha256,
    string? LibertySha256, string? DeviceSha256, string? TechnologySha256,
    string ProducedUtc, string Name, double Value, string Unit, string Digest);

internal sealed record PhysicalDashboardData(
    IReadOnlyList<PhysicalMetricRow> Metrics, int PhysicalCandidateCount,
    int TotalArtifactCount, string ReportAvailability, string SpatialAvailability);

/// <summary>
/// No cross-corner/cross-run synthesis, verification, or inferred connectivity.
/// Report claims are displayed only with a uniquely selected manifest artifact
/// and the same accepted workspace revision. All work is bounded and in memory.
/// </summary>
internal static class PhysicalDashboardModel
{
    internal const int PageSize = 32;
    internal const int MaximumDisplayRows = 4096;
    internal const int MaximumReportBindings = 128;

    internal static PhysicalDashboardData Build(
        StudioWorkspaceSession? workspace, long revision, string? snapshotWarning,
        IReadOnlyList<PhysicalReportBinding>? reportBindings = null)
    {
        if (workspace is null)
            return new([], 0, 0, "NotRun: no accepted StudioWorkspaceSession.",
                "NotAvailable: no authenticated geometry, PDN, thermal or RC observations.");

        // Count the whole accepted manifest; do not report the first N as total.
        int candidates = workspace.Artifacts.Count(a =>
            a.Artifact.Kind == StudioArtifactKind.VerificationReport &&
            IsPhysicalFormat(a.Artifact.MediaType));

        string availability = snapshotWarning is not null
            ? "Stale: retained snapshot; new physical claims suppressed."
            : "NotAvailable: manifest alone has no independently selected physical target, " +
              "constraints/PDK/corner pins or report UTC; report bytes cannot be admitted here.";

        List<PhysicalMetricRow> metrics = new List<PhysicalMetricRow>();
        if (snapshotWarning is null && reportBindings is not null)
        {
            HashSet<string> usedArtifacts = new HashSet<string>(StringComparer.Ordinal);
            foreach (PhysicalReportBinding? binding in reportBindings.Take(MaximumReportBindings))
            {
                if (binding is null || binding.View is null ||
                    binding.SnapshotRevision != revision ||
                    !string.Equals(binding.ProjectId, workspace.Project.ProjectId, StringComparison.Ordinal) ||
                    !string.Equals(binding.ProjectPath, workspace.ProjectPath, StringComparison.Ordinal))
                    continue;

                PhysicalReportView view = binding.View;
                PhysicalReportIdentity id = view.Identity;
                if (view.IsVerifiedEvidence || !IsPhysicalFormat(id.Format))
                    continue;

                // Report SHA-256, size, media type and original manifest identity
                // MUST resolve to exactly one inspected artifact. Identical bytes
                // published under multiple artifact IDs are ambiguous, not exact.
                StudioArtifactInspection[] matches = workspace.Artifacts.Where(a =>
                    a.Artifact.Kind == StudioArtifactKind.VerificationReport &&
                    string.Equals(a.Artifact.MediaType, id.Format, StringComparison.Ordinal) &&
                    a.HasDeclaredDigest && a.Artifact.ByteLength == a.ActualSize &&
                    a.ActualSize == id.ReportBytes &&
                    IsSha256(a.Artifact.Sha256) && IsSha256(a.ActualSha256) &&
                    string.Equals(a.ActualSha256, id.ReportSha256, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(a.Artifact.Sha256, id.ReportSha256, StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToArray();
                if (matches.Length != 1 || !usedArtifacts.Add(matches[0].Artifact.Id))
                    continue;

                foreach (PhysicalMetric? metric in view.Metrics.Take(8))
                {
                    if (!double.IsFinite(metric.Value) ||
                        !string.Equals(metric.ReportSha256, id.ReportSha256, StringComparison.OrdinalIgnoreCase) ||
                        metric.Tool != id.Tool || metric.TargetId != id.TargetId ||
                        metric.ToolVersion != id.ToolVersion)
                        continue;

                    metrics.Add(new PhysicalMetricRow(
                        matches[0].Artifact.Id, id.Tool.ToString(), id.TargetId, id.ToolVersion,
                        id.SnapshotSha256, id.ConstraintsSha256, id.LibertySha256,
                        id.DeviceSha256, id.TechnologySha256, id.ProducedUtc.ToString("O"),
                        metric.Name, metric.Value, metric.Unit, id.ReportSha256));
                }
            }
        }
        if (metrics.Count != 0)
            availability = "READ ONLY / UNQUALIFIED: exact, separately bound physical-report observations. " +
                           "No signoff, corner comparison, unit conversion or independent proof.";

        return new(metrics.AsReadOnly(), candidates, workspace.Artifacts.Count, availability,
            "NotAvailable: admitted reports have no coordinates, grid, placed-object identities, " +
            "PDN field, thermal observations or net/RC segments. Heatmaps and cross-probe disabled.");
    }

    /// <summary>
    /// Search the entire accepted manifest; materialize only the first bounded
    /// number of matches. This can find an item beyond index 4096 when the
    /// search is selective. The total count and truncation remain explicit.
    /// All comparisons are ordinal; no path traversal or file open occurs.
    /// </summary>
    internal static PhysicalArtifactSearchResult SearchArtifacts(
        StudioWorkspaceSession? workspace, string? identifierOrMediaType)
    {
        if (workspace is null) return new([], 0, false);
        string query = (identifierOrMediaType ?? "").Trim();
        if (query.Length > 128) return new([], 0, true);

        List<PhysicalArtifactRow> result = new List<PhysicalArtifactRow>();
        int matches = 0;
        foreach (StudioArtifactInspection item in workspace.Artifacts)
        {
            if (query.Length != 0 &&
                !item.Artifact.Id.Contains(query, StringComparison.Ordinal) &&
                !(item.Artifact.MediaType?.Contains(query, StringComparison.Ordinal) ?? false))
                continue;
            matches++;
            if (result.Count < MaximumDisplayRows)
                result.Add(ProjectArtifact(item));
        }

        return new(result.AsReadOnly(), matches, false);
    }

    internal static PhysicalArtifactRow ProjectArtifact(StudioArtifactInspection item)
    {
        StudioArtifactReference reference = item.Artifact;
        bool hasDeclaredDigest = reference.Sha256 is not null;
        bool digestValid = IsSha256(reference.Sha256);
        bool observedValid = IsSha256(item.ActualSha256);
        bool digestMatches = digestValid && observedValid &&
            string.Equals(reference.Sha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase);
        bool declaredLengthMatches = reference.ByteLength is null ||
            reference.ByteLength.Value == item.ActualSize;

        string integrity;
        if (item.ActualSize < 0 || !observedValid)
            integrity = "BLOCKED: invalid observed size or SHA-256.";
        else if (item.HasDeclaredDigest != hasDeclaredDigest)
            integrity = "BLOCKED: inspected/manifest digest declaration inconsistent.";
        else if (hasDeclaredDigest && !digestValid)
            integrity = "BLOCKED: invalid manifest SHA-256.";
        else if (hasDeclaredDigest && !digestMatches)
            integrity = "BLOCKED: manifest SHA-256 mismatch.";
        else if (!declaredLengthMatches)
            integrity = "BLOCKED: manifest byte-length mismatch.";
        else if (digestMatches && reference.ByteLength is not null)
            integrity = "Digest and length matched (file integrity only; UNQUALIFIED).";
        else if (digestMatches)
            integrity = "Digest matched; manifest length unpinned (UNQUALIFIED).";
        else
            integrity = "Observed SHA-256 only; manifest digest unpinned (UNQUALIFIED).";

        return new PhysicalArtifactRow(reference.Id, reference.Kind.ToString(),
            reference.MediaType ?? "not declared", reference.RelativePath,
            reference.Sha256 ?? "not declared", item.ActualSha256,
            reference.ByteLength, item.ActualSize, integrity,
            reference.Kind == StudioArtifactKind.VerificationReport &&
            IsPhysicalFormat(reference.MediaType));
    }

    internal static bool IsPhysicalFormat(string? format) =>
        format is "opensta/wns-tns-text/v1" or "openroad/placement-text/v1" or
                  "nextpnr/fpga-text/v1";

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
}
