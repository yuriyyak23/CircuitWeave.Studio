// SPDX-License-Identifier: GPL-3.0-only
// S08-II: pure consumer-side projection of separately host-pinned EXT13 observations.
// Never opens a report, infers target/corner/units, executes EDA or awards signoff.
using System.Globalization;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Presentation.External.Physical;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Physical;

internal enum PhysicalImplementationKind { Asic, Fpga }

/// <summary>
/// Host-owned context, selected independently of the report and manifest text.
/// A caller MUST obtain these pins from a reviewed, accepted producer/host contract.
/// UIv2 has no producer of this record: matching a report name or its bytes is not enough.
/// </summary>
internal sealed record PhysicalPinnedRun(
    StudioWorkspaceSession AcceptedSession, long Revision,
    string ReportArtifactId, string NetlistArtifactId, string NetlistSha256,
    long NetlistBytes,
    string SnapshotSha256, string TargetId, PhysicalImplementationKind Implementation,
    string Corner, string Mode, string RunId, string ConstraintsSha256,
    string TimeUnit, string? TimeUnitConfigurationSha256,
    string? LibertySha256 = null, string? TechnologySha256 = null,
    string? DeviceSha256 = null);

/// <summary>Only a PhysicalReportView constructed by EXT13's validating reader may enter here.</summary>
internal sealed record PhysicalBoundReport(PhysicalReportView View, PhysicalPinnedRun Pins);

internal sealed record PhysicalObservedMetric(string Name, double Value, string Unit)
{
    public string DisplayValue => Value.ToString("G17", CultureInfo.InvariantCulture);
}

internal sealed record PhysicalObservedRun(
    string ReportArtifactId, string ReportSha256, string Format, string Tool,
    string ToolVersion, string ReportProducedUtc, PhysicalPinnedRun Pins,
    IReadOnlyList<PhysicalObservedMetric> Metrics, string Body, string ToolExecutableSha256)
{
    public string Key => ReportArtifactId + "|" + ReportSha256 + "|" + Pins.RunId;

    public string UnqualifiedSummary()
    {
        // Only validated identifiers, digests, and the bounded EXT13 metric list.
        List<string> lines =
        [
            "Physical report observation — Unqualified",
            $"Report {ReportArtifactId} · SHA-256 {ReportSha256}",
            $"Tool {Tool} / {ToolVersion} · executable SHA-256 {ToolExecutableSha256}",
            $"Produced UTC {ReportProducedUtc}",
            $"Accepted revision {Pins.Revision.ToString(CultureInfo.InvariantCulture)}",
            $"Target {Pins.TargetId} · corner {Pins.Corner} · mode {Pins.Mode} · run {Pins.RunId}",
            $"Snapshot SHA-256 {Pins.SnapshotSha256}",
            $"Netlist SHA-256 {Pins.NetlistSha256}",
            $"Constraints SHA-256 {Pins.ConstraintsSha256}"
        ];
        lines.AddRange(Metrics.Select(metric => $"{metric.Name}: {metric.DisplayValue} {metric.Unit}"));
        return string.Join(Environment.NewLine, lines);
    }
}

internal sealed record PhysicalRunSelection(PhysicalPinnedRun Pins, string Key,
    string Format, string Tool, string ToolVersion, string ToolExecutableSha256, string ReportProducedUtc)
{
    public static PhysicalRunSelection From(PhysicalObservedRun report) =>
        new(report.Pins, report.Key, report.Format, report.Tool, report.ToolVersion,
            report.ToolExecutableSha256, report.ReportProducedUtc);

    public PhysicalObservedRun? Resolve(PhysicalObservationData data,
        StudioWorkspaceSession? session, long revision, bool stale)
    {
        if (stale || session is null || !ReferenceEquals(Pins.AcceptedSession, session) ||
            Pins.Revision != revision || data.TooManyBindings ||
            data.Reports.Count > PhysicalObservationProjection.MaxBindings)
            return null;

        // A contradictory row with the same key must not disappear behind
        // a matching-pin filter. Resolve uniqueness before comparing context.
        PhysicalObservedRun[] matches = data.Reports.Where(report => report.Key == Key).Take(2).ToArray();
        if (matches.Length != 1) return null;
        PhysicalObservedRun report = matches[0];
        return ReferenceEquals(report.Pins.AcceptedSession, session) && report.Pins == Pins &&
            report.Format == Format && report.Tool == Tool && report.ToolVersion == ToolVersion &&
            string.Equals(report.ToolExecutableSha256, ToolExecutableSha256, StringComparison.OrdinalIgnoreCase) &&
            report.ReportProducedUtc == ReportProducedUtc ? report : null;
    }
}

internal sealed record PhysicalObservationData(
    IReadOnlyList<PhysicalObservedRun> Reports, IReadOnlyList<string> Rejections,
    bool TooManyBindings)
{
    public bool HasObservations => Reports.Count != 0;
    public bool CanClaimSignoff => false;
}

internal sealed record PhysicalRunComparison(bool Comparable, string Reason,
    string Metric, double? Left, double? Right, double? Delta, string? Unit);

/// <summary>
/// Manifest/epoch integrity is rechecked for each projection. Neither this class
/// nor EXT13 is a producer or verification authority. No filesystem or UI work.
/// </summary>
internal static class PhysicalObservationProjection
{
    public const int MaxBindings = 128;
    public const int MaxMetricsPerReport = 8;
    public const int MaxReportBodyPreview = 8192;

    public static PhysicalObservationData Build(StudioWorkspaceSession? session,
        long revision, bool stale, IReadOnlyList<PhysicalBoundReport>? bindings,
        CancellationToken cancellationToken = default)
    {
        if (session is null || stale || bindings is null || bindings.Count == 0)
            return new([], [], false);
        if (bindings.Count > MaxBindings)
            return new([], ["Blocked: host report selection exceeds 128 bindings."], true);
        if (session.Artifacts.Count > PhysicalWorkspaceProjection.MaxInspectedArtifacts ||
            session.Project.Artifacts.Count > PhysicalWorkspaceProjection.MaxInspectedArtifacts)
            return new([], ["Blocked: manifest inventory exceeds the bounded physical inspection limit."], false);

        List<PhysicalObservedRun> accepted = new List<PhysicalObservedRun>();
        List<string> rejected = new List<string>();
        // Count claims before validation. A contradictory current binding
        // must not be discarded in a way that makes its peer appear unique.
        // Foreign sessions/revisions are rejected separately and cannot poison
        // an otherwise unique current association.
        HashSet<string> seenIds = new(StringComparer.Ordinal);
        HashSet<string> seenDigests = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> duplicateIds = new(StringComparer.Ordinal);
        HashSet<string> duplicateDigests = new(StringComparer.OrdinalIgnoreCase);
        bool IsCurrentClaim(PhysicalBoundReport? binding) =>
            binding?.Pins is { } pins && ReferenceEquals(pins.AcceptedSession, session) &&
            pins.Revision == revision;
        foreach (PhysicalBoundReport binding in bindings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsCurrentClaim(binding)) continue;
            string id = binding.Pins.ReportArtifactId;
            string? digest = binding.View?.Identity.ReportSha256;
            if (IsId(id) && !seenIds.Add(id)) duplicateIds.Add(id);
            if (digest is not null && IsSha(digest) && !seenDigests.Add(digest))
                duplicateDigests.Add(digest);
        }

        foreach (PhysicalBoundReport binding in bindings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsCurrentClaim(binding) &&
                (duplicateIds.Contains(binding.Pins.ReportArtifactId) ||
                 (binding.View?.Identity.ReportSha256 is { } digest && duplicateDigests.Contains(digest))))
            {
                rejected.Add("Blocked: duplicate host report ID or digest.");
                continue;
            }
            string? reason = Validate(session, revision, binding, out PhysicalObservedRun? report);
            if (reason is not null)
            {
                rejected.Add(reason);
                continue;
            }
            accepted.Add(report!);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new(accepted.AsReadOnly(), rejected.AsReadOnly(), false);
    }

    public static IReadOnlyList<PhysicalRunComparison> CompareMetrics(
        PhysicalObservedRun? left, PhysicalObservedRun? right)
    {
        if (left is null || right is null)
            return [Compare(left, right, "")];

        string[] metricNames = left.Metrics.Select(metric => metric.Name)
            .Union(right.Metrics.Select(metric => metric.Name), StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        if (metricNames.Length == 0)
            return [Compare(left, right, "")];

        return metricNames.Select(name => Compare(left, right, name)).ToArray();
    }

    /// <summary>
    /// No normalization: same metric, corner, mode, clock/unit config, technology,
    /// library, constraints, netlist, snapshot and tool required. Distinct runs only.
    /// Comparison is a read-only delta, NOT a timing PASS or equivalence proof.
    /// </summary>
    public static PhysicalRunComparison Compare(PhysicalObservedRun? left,
        PhysicalObservedRun? right, string metric)
    {
        PhysicalRunComparison Blocked(string reason) =>
            new(false, reason, metric, null, null, null, null);
        if (left is null || right is null)
            return Blocked("Select two separately admitted physical reports.");
        PhysicalPinnedRun a = left.Pins;
        PhysicalPinnedRun b = right.Pins;
        // A separately pinned UXV2-COMPARE pair does not exist in this workspace.
        // Never cross a session/accepted revision just because scope labels match.
        if (!ReferenceEquals(a.AcceptedSession, b.AcceptedSession) ||
            a.Revision != b.Revision)
            return Blocked("Different accepted sessions/revisions: independent dual-session comparison is not admitted.");
        if (left.ReportArtifactId == right.ReportArtifactId ||
            Same(left.ReportSha256, right.ReportSha256) || a.RunId == b.RunId)
            return Blocked("Comparison requires distinct report IDs, digests and run IDs.");
        if (left.Format != right.Format || left.Tool != right.Tool ||
            left.ToolVersion != right.ToolVersion ||
            !IsSha(left.ToolExecutableSha256) || !IsSha(right.ToolExecutableSha256) ||
            !Same(left.ToolExecutableSha256, right.ToolExecutableSha256) ||
            a.TargetId != b.TargetId || a.Implementation != b.Implementation ||
            a.Corner != b.Corner || a.Mode != b.Mode ||
            a.TimeUnit != b.TimeUnit ||
            !Same(a.TimeUnitConfigurationSha256, b.TimeUnitConfigurationSha256) ||
            a.NetlistArtifactId != b.NetlistArtifactId || a.NetlistBytes != b.NetlistBytes ||
            !Same(a.NetlistSha256, b.NetlistSha256) ||
            !Same(a.SnapshotSha256, b.SnapshotSha256) ||
            !Same(a.ConstraintsSha256, b.ConstraintsSha256) ||
            !Same(a.LibertySha256, b.LibertySha256) ||
            !Same(a.TechnologySha256, b.TechnologySha256) ||
            !Same(a.DeviceSha256, b.DeviceSha256))
            return Blocked("Incompatible target, tool, corner, mode, unit, SDC, library, snapshot or netlist. No normalization.");
        PhysicalObservedMetric? l = left.Metrics.SingleOrDefault(x => x.Name == metric);
        PhysicalObservedMetric? r = right.Metrics.SingleOrDefault(x => x.Name == metric);
        if (l is null && r is null)
            return Blocked("Neither report contains the metric.");
        if (l is null)
            return Blocked("Report A has no sample for this metric.");
        if (r is null)
            return Blocked("Report B has no sample for this metric.");
        if (l.Unit != r.Unit || !double.IsFinite(l.Value) || !double.IsFinite(r.Value))
            return Blocked("Metric units differ or a value is non-finite.");
        double delta = r.Value - l.Value;
        if (!double.IsFinite(delta))
            return Blocked("Non-finite arithmetic delta.");
        return new(true, "Observed delta (right minus left); unqualified, not signoff.",
            metric, l.Value, r.Value, delta, l.Unit);
    }

    private static string? Validate(StudioWorkspaceSession session, long revision,
        PhysicalBoundReport? binding, out PhysicalObservedRun? result)
    {
        result = null;
        if (binding?.View is null || binding.Pins is null)
            return "Blocked: no EXT13-validated report and independently pinned host context.";
        PhysicalPinnedRun p = binding.Pins;
        PhysicalReportView view = binding.View;
        PhysicalReportIdentity id = view.Identity;
        if (!ReferenceEquals(p.AcceptedSession, session) || p.Revision != revision)
            return "Blocked: physical selection belongs to another accepted session or revision.";
        if (!IsId(p.ReportArtifactId) || !IsId(p.NetlistArtifactId) ||
            !IsId(p.RunId) || !IsId(p.Corner) || !IsId(p.Mode) ||
            !IsId(p.TargetId) || !Enum.IsDefined(p.Implementation))
            return "Blocked: absent or unsafe target, corner, mode, run or artifact identity.";
        if (!IsSha(p.SnapshotSha256) || !IsSha(p.NetlistSha256) || p.NetlistBytes is <= 0 ||
            !IsSha(p.ConstraintsSha256) || p.TargetId != id.TargetId ||
            !Same(p.SnapshotSha256, id.SnapshotSha256) ||
            !Same(p.ConstraintsSha256, id.ConstraintsSha256))
            return "Blocked: missing/stale snapshot, netlist, target or SDC binding.";
        if (id.ReportBytes is <= 0 or > PhysicalReportProjection.MaximumReportBytes ||
            !IsSha(id.ReportSha256) || !IsSha(id.ToolExecutableSha256) || view.IsVerifiedEvidence)
            return "Blocked: physical report is not a bounded, unqualified EXT13 observation.";

        bool asic = p.Implementation == PhysicalImplementationKind.Asic;
        if ((id.Tool == PhysicalTool.NextPnr && asic) ||
            (id.Tool != PhysicalTool.NextPnr && !asic))
            return "Blocked: incompatible ASIC/FPGA tool and target technology.";
        if (id.Tool == PhysicalTool.OpenSta &&
            (p.TimeUnit is not ("ps" or "ns" or "us") ||
             !IsSha(p.TimeUnitConfigurationSha256)))
            return "Blocked: OpenSTA tool-configured time units lack independently pinned configuration.";
        if (id.Tool != PhysicalTool.OpenSta &&
            (p.TimeUnit != "not-applicable" || p.TimeUnitConfigurationSha256 is not null))
            return "Blocked: unsupported or invented time-unit scope.";
        if (id.Tool is PhysicalTool.OpenSta or PhysicalTool.OpenRoad)
        {
            if (!IsSha(p.LibertySha256) || !Same(p.LibertySha256, id.LibertySha256))
                return "Blocked: absent/stale Liberty input pin.";
        }
        if (id.Tool == PhysicalTool.OpenRoad &&
            (!IsSha(p.TechnologySha256) || !Same(p.TechnologySha256, id.TechnologySha256)))
            return "Blocked: absent/stale physical technology pin.";
        if (id.Tool == PhysicalTool.NextPnr &&
            (!IsSha(p.DeviceSha256) || !Same(p.DeviceSha256, id.DeviceSha256)))
            return "Blocked: absent/stale FPGA device pin.";

        // Resolve two independently inspected manifest entries by exact ID, kind,
        // digest and byte length. Do NOT match by filename, label or media type alone.
        StudioArtifactInspection[] reportMatches = session.Artifacts.Where(x =>
            x.Artifact.Id == p.ReportArtifactId &&
            x.Artifact.Kind == StudioArtifactKind.VerificationReport &&
            x.Artifact.MediaType == id.Format && Integrity(x) &&
            x.ActualSize == id.ReportBytes && Same(x.ActualSha256, id.ReportSha256))
            .Take(2).ToArray();
        if (reportMatches.Length != 1 || session.Artifacts.Count(x =>
                x.Artifact.Id == p.ReportArtifactId ||
                (x.Artifact.Kind == StudioArtifactKind.VerificationReport &&
                 Same(x.ActualSha256, id.ReportSha256))) != 1 ||
            session.Project.Artifacts.Count(x => x.Id == p.ReportArtifactId ||
                (x.Kind == StudioArtifactKind.VerificationReport &&
                 Same(x.Sha256, id.ReportSha256))) != 1 ||
            session.Project.Artifacts.Count(x => x == reportMatches[0].Artifact) != 1)
            return "Blocked: missing, ambiguous or wrong-SHA/size physical report manifest entry.";
        StudioArtifactInspection[] netlistMatches = session.Artifacts.Where(x =>
            x.Artifact.Id == p.NetlistArtifactId &&
            x.Artifact.Kind == StudioArtifactKind.YosysNetlist &&
            Integrity(x) && x.ActualSize == p.NetlistBytes &&
            Same(x.ActualSha256, p.NetlistSha256))
            .Take(2).ToArray();
        if (netlistMatches.Length != 1 || session.Artifacts.Count(x =>
                x.Artifact.Id == p.NetlistArtifactId ||
                (x.Artifact.Kind == StudioArtifactKind.YosysNetlist &&
                 Same(x.ActualSha256, p.NetlistSha256))) != 1 ||
            session.Project.Artifacts.Count(x => x.Id == p.NetlistArtifactId ||
                (x.Kind == StudioArtifactKind.YosysNetlist &&
                 Same(x.Sha256, p.NetlistSha256))) != 1 ||
            session.Project.Artifacts.Count(x => x == netlistMatches[0].Artifact) != 1)
            return "Blocked: no unique current netlist digest/binding.";

        List<PhysicalObservedMetric> metrics = new List<PhysicalObservedMetric>();
        foreach (PhysicalMetric metric in view.Metrics)
        {
            if (metrics.Count >= MaxMetricsPerReport ||
                !double.IsFinite(metric.Value) || metric.Tool != id.Tool ||
                metric.TargetId != id.TargetId || metric.ToolVersion != id.ToolVersion ||
                !Same(metric.ReportSha256, id.ReportSha256))
                return "Blocked: invalid or oversized EXT13 metric set.";
            if (id.Tool == PhysicalTool.OpenSta &&
                metric.Name is ("wns" or "tns") &&
                metric.Unit == "tool-configured time unit")
            {
                if (metrics.Any(x => x.Name == metric.Name))
                    return "Blocked: duplicate OpenSTA metric.";
                metrics.Add(new(metric.Name, metric.Value, p.TimeUnit));
            }
            else if (id.Tool == PhysicalTool.OpenRoad &&
                ((metric.Name == "design-area" && metric.Unit == "um^2" && metric.Value >= 0) ||
                 (metric.Name == "utilization" && metric.Unit == "%" && metric.Value is >= 0 and <= 100)))
            {
                if (metrics.Any(x => x.Name == metric.Name))
                    return "Blocked: duplicate area metric.";
                metrics.Add(new(metric.Name, metric.Value, metric.Unit));
            }
            else return "Blocked: unsupported metric dimension or format.";
        }
        result = new(p.ReportArtifactId, id.ReportSha256, id.Format, id.Tool.ToString(),
            id.ToolVersion, id.ProducedUtc.ToString("O", CultureInfo.InvariantCulture),
            p, metrics.AsReadOnly(), view.Body[..Math.Min(view.Body.Length, MaxReportBodyPreview)],
            id.ToolExecutableSha256);
        return null;
    }

    private static bool Integrity(StudioArtifactInspection x) =>
        x.HasDeclaredDigest && x.Artifact.ByteLength is > 0 &&
        x.ActualSize == x.Artifact.ByteLength &&
        IsSha(x.Artifact.Sha256) && IsSha(x.ActualSha256) &&
        Same(x.Artifact.Sha256, x.ActualSha256);
    private static bool Same(string? a, string? b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool IsSha(string? x) =>
        x is { Length: 64 } && x.All(char.IsAsciiHexDigit);
    private static bool IsId(string? x) =>
        x is { Length: > 0 and <= 128 } &&
        char.IsAsciiLetterOrDigit(x[0]) &&
        x.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+');
}

// CW-INT-15: diagnostic input matching only, not a target receipt or trust contract.
// Existing host/loader and EXT13 retain all admission responsibilities.
internal enum FpgaInputRelation { Missing, Stale, NotEstablished, Mismatched, MatchingInputOnly }

internal sealed record FpgaExperimentScope(string Outcome, FpgaInputRelation Relation,
    string? ArtifactId, string? Top, string? RtlSha256, string? NetlistSha256,
    string? ToolVersion, string? ToolSha256, string? RuntimeSha256);

internal sealed record FpgaQualificationScope(FpgaExperimentScope Synthesis,
    FpgaExperimentScope PlaceRoute, string? PcfSha256, string? AscSha256, string? ReportSha256,
    bool EmptyExperimentPcf, PhysicalObservedRun? ReportObservation)
{
    public string Gate => "Blocked";
    public string IndependentDecision => "NotEstablished";
    public string Authority => "Missing";
    public string QualifiedDevice => "NotEstablished";
    public string Board => "NotEstablished";
    public string Clock => "NotEstablished";
    public string RunBinding => "NotEstablished";
    public string Sta => "Missing";
    public string BoardAcceptance => "Missing";
    public bool CanClaimSignoff => false;
}

internal static class FpgaQualificationProjection
{
    // Exact SHA of zero bytes from the existing boardless nextpnr runner.
    // Even a matching hash is not a board constraint receipt.
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    private static bool Sha(string? x) => x is { Length: 64 } && x.All(char.IsAsciiHexDigit);
    private static bool SameSha(string? a, string? b) => Sha(a) && Sha(b) &&
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static FpgaQualificationScope Build(StudioWorkspaceSession? session, long revision,
        bool stale, PhysicalRtlExperimentInput? input, string top,
        YosysWslStructuralResult? synth,
        NextpnrWslPhysicalResult? pnr,
        PhysicalObservationData observations, PhysicalRunSelection? selection)
    {
        FpgaInputRelation Relation(string? id, string? resultTop, string? rtl)
        {
            if (stale) return FpgaInputRelation.Stale;
            if (session is null || input is null || !PhysicalWorkspaceProjection.IsExperimentTop(top) ||
                string.IsNullOrEmpty(id) || string.IsNullOrEmpty(resultTop) || !Sha(rtl) || !Sha(input.Sha256))
                return FpgaInputRelation.NotEstablished;
            return id == input.ArtifactId && resultTop == top && SameSha(rtl, input.Sha256)
                ? FpgaInputRelation.MatchingInputOnly : FpgaInputRelation.Mismatched;
        }

        // Generic/ASIC synthesis cannot be substituted for an HX-family experiment.
        FpgaInputRelation sr = synth is null ? FpgaInputRelation.Missing :
            stale ? FpgaInputRelation.Stale :
            synth.AnalysisMode != YosysWslAnalysisMode.Ice40HxSynthesis
                ? FpgaInputRelation.Mismatched : Relation(synth.ArtifactId, synth.Top, synth.SourceSha256);
        FpgaInputRelation pr = pnr is null ? FpgaInputRelation.Missing :
            Relation(pnr.ArtifactId, pnr.Top, pnr.SourceSha256);
        if (pr == FpgaInputRelation.MatchingInputOnly)
        {
            if (sr == FpgaInputRelation.Mismatched ||
                (Sha(synth?.JsonSha256) && Sha(pnr?.NetlistSha256) &&
                    !SameSha(synth?.JsonSha256, pnr?.NetlistSha256)))
                pr = FpgaInputRelation.Mismatched;
            else if (sr != FpgaInputRelation.MatchingInputOnly ||
                synth?.Status != ToolRunStatus.CompletedUnqualified ||
                !SameSha(synth.JsonSha256, pnr?.NetlistSha256))
                pr = FpgaInputRelation.NotEstablished;
        }

        // Resolve only the selected host-bound report in this epoch. Never use
        // its target/device/constraint fields to fill gaps in the local experiment.
        PhysicalObservedRun? report = selection?.Resolve(observations, session, revision, stale);
        if (report?.Pins.Implementation != PhysicalImplementationKind.Fpga ||
            report.Format != "nextpnr/fpga-text/v1")
            report = null;

        return new(
            new(synth?.Status.ToString() ?? "NotRun", sr, synth?.ArtifactId, synth?.Top,
                synth?.SourceSha256, synth?.JsonSha256, synth?.ToolVersion, synth?.ToolSha256,
                synth?.RuntimeIdentitySha256),
            new(pnr?.Status.ToString() ?? "NotRun", pr, pnr?.ArtifactId, pnr?.Top,
                pnr?.SourceSha256, pnr?.NetlistSha256, pnr?.ToolVersion, pnr?.ToolSha256,
                pnr?.RuntimeIdentitySha256),
            pnr?.PcfSha256, pnr?.AscSha256, pnr?.ReportSha256,
            SameSha(pnr?.PcfSha256, EmptySha256), report);
    }
}

// CW-INT-16: existing experimental observations, never a target or signoff receipt.
// Area-stat JSON, OpenROAD's own mapped netlist and standalone OpenSTA have
// different digest domains. Equality of metadata never establishes common lineage.
internal enum AsicInputRelation { Missing, Stale, NotEstablished, Mismatched, MatchingInputOnly }

internal sealed record AsicExperimentScope(string Outcome, AsicInputRelation Relation,
    string? ArtifactId, string? Top, string? RtlSha256, string? LibertySha256,
    string? ToolVersion, string? ToolSha256, string? RuntimeSha256);

internal sealed record AsicQualificationScope(
    AsicExperimentScope Area, AsicExperimentScope PlaceRoute, AsicExperimentScope StandaloneSta,
    AsicInputRelation AreaRouteLibertyRelation, AsicInputRelation RouteStaPinRelation,
    string? AreaStatisticsSha256, string? RouteNetlistSha256, string? RouteYosysSha256,
    string? RouteYosysRuntimeSha256, string? TechnologyLefSha256, string? CellLefSha256,
    string? PhysicalRecipeSha256, string? RouteMetricsSha256, string? RoutedDefSha256,
    string? VirtualSdcSha256, string? VirtualTimingReportSha256, string? RouterDrcReportSha256,
    string? RouterDrcMetricSha256, string? StandaloneNetlistSha256,
    string? StandaloneSdcSha256, string? StandaloneTimingReportSha256,
    PhysicalObservedRun? ReportObservation)
{
    public string Gate => "Blocked";
    public string Authority => "Missing";
    public string IndependentDecision => "NotEstablished";
    public string Target => "NotEstablished";
    public string Pdk => "NotEstablished";
    public string Corners => "NotEstablished";
    public string ClockAndConstraints => "NotEstablished";
    public string RunBinding => "NotEstablished";
    public string IndependentSta => "Missing";
    public string IndependentDrc => "Missing";
    public string IndependentLvs => "Missing";
    public string Signoff => "Missing";
    public bool CanClaimSignoff => false;
}

internal static class AsicQualificationProjection
{
    private static bool Sha(string? x) => x is { Length: 64 } && x.All(char.IsAsciiHexDigit);
    private static bool SameSha(string? a, string? b) => Sha(a) && Sha(b) &&
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static AsicQualificationScope Build(StudioWorkspaceSession? session, long revision,
        bool stale, PhysicalRtlExperimentInput? input, string top,
        YosysWslStructuralResult? area, OpenRoadWslPhysicalResult? route, OpenStaWslTimingResult? sta,
        PhysicalObservationData observations, PhysicalRunSelection? selection)
    {
        AsicInputRelation Relation(string? id, string? resultTop, string? rtl)
        {
            if (stale) return AsicInputRelation.Stale;
            if (session is null || input is null || !PhysicalWorkspaceProjection.IsExperimentTop(top) ||
                string.IsNullOrEmpty(id) || string.IsNullOrEmpty(resultTop) || !Sha(rtl) || !Sha(input.Sha256))
                return AsicInputRelation.NotEstablished;
            return id == input.ArtifactId && resultTop == top && SameSha(rtl, input.Sha256)
                ? AsicInputRelation.MatchingInputOnly : AsicInputRelation.Mismatched;
        }

        AsicInputRelation ar = area is null ? AsicInputRelation.Missing :
            stale ? AsicInputRelation.Stale :
            area.AnalysisMode != YosysWslAnalysisMode.Sky130HdAreaEstimation
                ? AsicInputRelation.Mismatched : Relation(area.ArtifactId, area.Top, area.SourceSha256);
        AsicInputRelation rr = route is null ? AsicInputRelation.Missing :
            Relation(route.ArtifactId, route.Top, route.SourceSha256);
        AsicInputRelation sr = sta is null ? AsicInputRelation.Missing :
            Relation(sta.ArtifactId, sta.Top, sta.SourceSha256);

        AsicInputRelation ComparePins(AsicInputRelation left, AsicInputRelation right,
            ToolRunStatus? leftOutcome, ToolRunStatus? rightOutcome,
            params (string? Left, string? Right)[] pins)
        {
            if (stale) return AsicInputRelation.Stale;
            if (left == AsicInputRelation.Missing || right == AsicInputRelation.Missing)
                return AsicInputRelation.Missing;
            if (left == AsicInputRelation.Mismatched || right == AsicInputRelation.Mismatched ||
                pins.Any(p => Sha(p.Left) && Sha(p.Right) && !SameSha(p.Left, p.Right)))
                return AsicInputRelation.Mismatched;
            if (left != AsicInputRelation.MatchingInputOnly || right != AsicInputRelation.MatchingInputOnly ||
                leftOutcome != ToolRunStatus.CompletedUnqualified || rightOutcome != ToolRunStatus.CompletedUnqualified ||
                pins.Any(p => !SameSha(p.Left, p.Right)))
                return AsicInputRelation.NotEstablished;
            return AsicInputRelation.MatchingInputOnly;
        }

        // Do NOT compare area.JsonSha256 (statistics bytes) to route.NetlistSha256
        // (mapped Verilog bytes). Compare only the shared Liberty digest domain.
        AsicInputRelation areaLiberty = ComparePins(ar, rr, area?.Status, route?.Status,
            (area?.TechnologyLibrarySha256, route?.LibertySha256));
        // Even all three equal pins cannot establish that standalone STA consumed
        // routed geometry/parasitics or ran under a qualified corner or authority.
        AsicInputRelation timingPins = ComparePins(rr, sr, route?.Status, sta?.Status,
            (route?.NetlistSha256, sta?.NetlistSha256), (route?.LibertySha256, sta?.LibertySha256),
            (route?.TimingConstraintsSha256, sta?.SdcSha256));

        PhysicalObservedRun? report = selection?.Resolve(observations, session, revision, stale);
        if (report is null || report.Pins.Implementation != PhysicalImplementationKind.Asic ||
            report.Format is not ("opensta/wns-tns-text/v1" or "openroad/placement-text/v1"))
            report = null;

        return new(
            new(area?.Status.ToString() ?? "NotRun", ar, area?.ArtifactId, area?.Top, area?.SourceSha256,
                area?.TechnologyLibrarySha256, area?.ToolVersion, area?.ToolSha256, area?.RuntimeIdentitySha256),
            new(route?.Status.ToString() ?? "NotRun", rr, route?.ArtifactId, route?.Top, route?.SourceSha256,
                route?.LibertySha256, route?.OpenRoadVersion, route?.OpenRoadSha256, route?.OpenRoadRuntimeIdentitySha256),
            new(sta?.Status.ToString() ?? "NotRun", sr, sta?.ArtifactId, sta?.Top, sta?.SourceSha256,
                sta?.LibertySha256, null, sta?.ToolSha256, sta?.RuntimeIdentitySha256),
            areaLiberty, timingPins, area?.JsonSha256, route?.NetlistSha256, route?.YosysSha256,
            route?.YosysRuntimeIdentitySha256, route?.TechnologyLefSha256, route?.CellLefSha256,
            route?.PhysicalRecipeSha256, route?.MetricsSha256, route?.RoutingDefSha256,
            route?.TimingConstraintsSha256, route?.TimingReportSha256, route?.RoutingDrcReportSha256,
            route?.RoutingDrcMetricSummarySha256, sta?.NetlistSha256, sta?.SdcSha256,
            sta?.TimingReportSha256, report);
    }
}
