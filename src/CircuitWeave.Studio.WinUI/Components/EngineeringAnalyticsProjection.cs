using System.Globalization;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>UI-only aggregates of one already admitted immutable publication. Never proof.</summary>
internal sealed record AnalyticsOrigin(
    string Id, string RelativePath, string Sha256, bool HasDeclaredDigest, string Kind);

internal sealed record AnalyticsDatum(
    string Key, string Label, long Value, string Unit, AnalyticsOrigin Origin, string Method);

internal sealed record AnalyticsAvailability(
    string Name, string State, string Explanation, AnalyticsOrigin? Origin);

/// <summary>Pure structural count comparison, not a behavioral or physical metric.</summary>
internal sealed record AnalyticsStructuralDelta(string Metric, long Primary, long Comparison,
    long Delta, string Unit, AnalyticsOrigin? PrimaryOrigin, AnalyticsOrigin? ComparisonOrigin);

internal sealed record AnalyticsSourceRow(
    string Assembly, int Symbols, int Declarations, int DeclaredDependencies, AnalyticsOrigin Origin);

internal sealed record EngineeringAnalyticsReport(
    StudioWorkspaceSession Source,
    AnalyticsOrigin? GraphOrigin,
    AnalyticsOrigin? InventoryOrigin,
    AnalyticsOrigin? WaveOrigin,
    IReadOnlyList<AnalyticsAvailability> Availability,
    IReadOnlyList<AnalyticsDatum> NodeKinds,
    IReadOnlyList<AnalyticsDatum> WidthHistogram,
    IReadOnlyList<AnalyticsDatum> WaveTicks,
    IReadOnlyList<AnalyticsSourceRow> SourceRows,
    int SourceRowGroupsHidden,
    int WidthsWithoutPublishedNumericValue,
    int WaveEventsNotBinned,
    bool WavePreviewTruncated)
{
    // Reference identity is deliberate: two reloads of the same path/IDs must not share UI statistics.
    public bool IsFor(StudioWorkspaceSession? workspace) => ReferenceEquals(Source, workspace);
}

/// <summary>
/// No filesystem I/O, parsing of untrusted report text, external tools, or derivation of
/// verification/physical assertions. Run after StudioWorkspaceLoader admission, off the UI dispatcher.
/// </summary>
internal static class EngineeringAnalyticsProjection
{
    private const int MaximumSourceGroups = 80;
    private const int MaximumWaveEvents = 20_000;
    private const int WaveBins = 12;

    public static EngineeringAnalyticsReport Build(
        StudioWorkspaceSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();

        AnalyticsOrigin? graph = session.Project.DefaultGraphArtifactId is string graphId
            ? Find(session, StudioArtifactKind.HardwareIr, graphId) : null;
        AnalyticsOrigin? inventory = Find(session, StudioArtifactKind.SourceInventory);
        // A timeline with several VCD artifacts lacks a unique declared source association.
        AnalyticsOrigin? wave = session.Artifacts.Count(a =>
            a.Artifact.Kind == StudioArtifactKind.VcdWaveform) == 1
            ? Find(session, StudioArtifactKind.VcdWaveform) : null;
        AnalyticsOrigin? source = inventory ?? Find(session, StudioArtifactKind.CapturedSources);
        AnalyticsOrigin? rtl = Find(session, StudioArtifactKind.SystemVerilog);
        AnalyticsOrigin? evidence = Find(session, StudioArtifactKind.VerificationReport);

        AnalyticsAvailability Availability(string name, StudioArtifactKind kind,
            AnalyticsOrigin? origin, string absent)
        {
            bool ambiguous = session.Artifacts.Count(a => a.Artifact.Kind == kind) > 1;
            return new(name, origin is not null ? "Published · structural/unqualified" :
                    ambiguous ? "Ambiguous / NoData" : "NoData",
                origin is not null ? "Observed inspected bytes; not independent evidence." :
                    ambiguous ? "Multiple inspected artifacts; no unique provenance. Explicit selection required." : absent,
                origin);
        }
        AnalyticsAvailability[] availability = new AnalyticsAvailability[]
        {
            new("Source", source is null ? "NoData" : "Published · structural/unqualified",
                source is null ? "No uniquely inspected source inventory/captured source artifact." :
                    "Inspected source bytes, not hardware admission.", source),
            Availability("HWIR", StudioArtifactKind.HardwareIr, graph, "No inspected default HWIR artifact."),
            Availability("RTL", StudioArtifactKind.SystemVerilog, rtl, "No inspected SystemVerilog artifact."),
            new("Waveform",
                wave is not null || Find(session, StudioArtifactKind.FstWaveform) is not null
                    ? "Published · structural/unqualified" :
                    session.Artifacts.Count(a => a.Artifact.Kind is StudioArtifactKind.VcdWaveform
                        or StudioArtifactKind.FstWaveform) > 1 ? "Ambiguous / NoData" : "NoData",
                wave is not null ? "Single inspected VCD; published tick preview may be available." :
                    "No unique inspected VCD timeline identity; no inferred cross-artifact association.",
                wave ?? Find(session, StudioArtifactKind.FstWaveform)),
            Availability("Evidence", StudioArtifactKind.VerificationReport, evidence,
                "No imported verification report; NOT RUN is not PASS."),
            new("Physical", "NotIntegrated / NoData",
                "No physical-report array is attached to StudioWorkspaceSession; standalone tools are not signoff.",
                null)
        };

        IReadOnlyList<AnalyticsDatum> kinds = graph is null ? [] :
            session.Graph.Nodes.GroupBy(n => n.Kind).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal)
                .Select(g => new AnalyticsDatum("kind:" + g.Key, g.Key.ToString(), g.LongCount(),
                    "nodes", graph, "UI-derived count by published StudioGraphNode.Kind")).ToArray();
        cancellationToken.ThrowIfCancellationRequested();

        long[] widthCounts = new long[8];
        int unavailableWidths = 0;
        // Never expose counts calculated from an unbound or bad-digest graph as
        // though they came from the accepted default HWIR artifact.
        foreach (StudioGraphNode node in graph is null
            ? Array.Empty<StudioGraphNode>() : session.Graph.Nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (node.Kind is not (StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort
                or StudioGraphNodeKind.Register or StudioGraphNodeKind.Channel))
                continue; // Not every operation/module width is a declared signal width.
            if (!int.TryParse(node.Width, NumberStyles.None, CultureInfo.InvariantCulture, out int width)
                || width <= 0 || width > 1_048_576)
            {
                unavailableWidths++;
                continue;
            }
            int bin = width switch
            {
                1 => 0, <= 8 => 1, <= 16 => 2, <= 32 => 3,
                <= 64 => 4, <= 128 => 5, <= 1024 => 6, _ => 7
            };
            widthCounts[bin]++;
        }
        string[] widthLabels = ["1", "2–8", "9–16", "17–32", "33–64", "65–128", "129–1024", "1025–1048576"];
        IReadOnlyList<AnalyticsDatum> widths = graph is null ? [] :
            widthCounts.Select((count, index) => (count, index)).Where(t => t.count > 0)
                .Select(t => new AnalyticsDatum("width:" + t.index, widthLabels[t.index], t.count,
                    "nodes", graph, "UI-derived histogram of positive, numeric published Width in bits"))
                .ToArray();

        AnalyticsSourceRow[] rows = inventory is null || session.SourceInventory is null ? [] :
            session.SourceInventory.Symbols.GroupBy(s => s.Assembly, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Take(MaximumSourceGroups)
                .Select(g => new AnalyticsSourceRow(g.Key, g.Count(),
                    g.Sum(s => s.Declarations.Count),
                    g.Sum(s => s.TypeDependencies?.Count ?? 0), inventory))
                .ToArray();
        int totalSourceGroups = inventory is null || session.SourceInventory is null ? 0 :
            session.SourceInventory.Symbols.Select(s => s.Assembly)
                .Distinct(StringComparer.Ordinal).Count();
        cancellationToken.ThrowIfCancellationRequested();

        List<AnalyticsDatum> ticks = new List<AnalyticsDatum>(WaveBins);
        int waveEventsNotBinned = 0;
        bool truncated = session.Timeline?.Truncated ?? false;
        if (wave is not null && session.Timeline is { Transitions.Count: > 0 } timeline)
        {
            int examined = Math.Min(timeline.Transitions.Count, MaximumWaveEvents);
            waveEventsNotBinned = timeline.Transitions.Count - examined;
            ulong first = timeline.Transitions[0].Timestamp;
            ulong last = timeline.Transitions[examined - 1].Timestamp;
            long[] counts = new long[WaveBins];
            for (int i = 0; i < examined; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ulong timestamp = timeline.Transitions[i].Timestamp;
                // decimal arithmetic avoids overflowing ulong at the tick boundary.
                int bucket = first == last ? 0 :
                    Math.Min(WaveBins - 1, (int)((decimal)(timestamp - first) * WaveBins /
                        ((decimal)(last - first) + 1m)));
                counts[bucket]++;
            }
            for (int index = 0; index < WaveBins; index++)
            {
                if (counts[index] == 0) continue;
                ulong start = first + (ulong)((decimal)(last - first) * index / WaveBins);
                ulong end = first + (ulong)((decimal)(last - first) * (index + 1) / WaveBins);
                ticks.Add(new AnalyticsDatum("tick:" + index, "t=" + start + "…" + end,
                    counts[index], "transitions", wave,
                    "UI-derived count of published VCD transition ticks; NOT wall-clock time"));
            }
        }

        return new(session, graph, inventory, wave, availability, kinds, widths,
            ticks, rows, Math.Max(0, totalSourceGroups - rows.Length),
            unavailableWidths, waveEventsNotBinned, truncated);
    }

    private static AnalyticsOrigin? Find(StudioWorkspaceSession session, StudioArtifactKind kind, string? id = null)
    {
        // A category with multiple artifacts is not a unique origin. Never silently
        // assign the first RTL, verification report, or waveform to an aggregate.
        StudioArtifactInspection[] matches = session.Artifacts.Where(a =>
            a.Artifact.Kind == kind &&
            (id is null || string.Equals(a.Artifact.Id, id, StringComparison.Ordinal)) &&
            IsSha256(a.ActualSha256)).Take(2).ToArray();
        if (matches.Length != 1) return null;
        StudioArtifactInspection item = matches[0];
        return new(item.Artifact.Id, item.Artifact.RelativePath,
            item.ActualSha256, item.HasDeclaredDigest, item.Artifact.Kind.ToString());
    }

    internal static bool IsSha256(string? text) =>
        text is { Length: 64 } && text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'
            or >= 'A' and <= 'F');

    /// <summary>
    /// Two independently admitted sessions are supplied by the caller (UX15).
    /// Refuse deltas when either graph lacks a unique inspected default-HWIR identity.
    /// Artifacts are raw manifest inventory counts: manifest digest is not exposed.
    /// </summary>
    internal static IReadOnlyList<AnalyticsStructuralDelta> CompareStructural(
        StudioWorkspaceSession primary, StudioWorkspaceSession comparison)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(comparison);
        if (ReferenceEquals(primary, comparison) ||
            primary.Project.DefaultGraphArtifactId is not string aId ||
            comparison.Project.DefaultGraphArtifactId is not string bId)
            return [];
        AnalyticsOrigin? a = Find(primary, StudioArtifactKind.HardwareIr, aId);
        AnalyticsOrigin? b = Find(comparison, StudioArtifactKind.HardwareIr, bId);
        if (a is null || b is null) return [];
        return
        [
            new("Nodes", primary.Graph.Nodes.Count, comparison.Graph.Nodes.Count,
                (long)comparison.Graph.Nodes.Count - primary.Graph.Nodes.Count, "nodes", a, b),
            new("Edges", primary.Graph.Edges.Count, comparison.Graph.Edges.Count,
                (long)comparison.Graph.Edges.Count - primary.Graph.Edges.Count, "edges", a, b),
            new("Artifacts", primary.Artifacts.Count, comparison.Artifacts.Count,
                (long)comparison.Artifacts.Count - primary.Artifacts.Count, "manifest entries", null, null)
        ];
    }

    private static bool IsTypedPhysicalUnit(string metric, string unit) => metric switch
    {
        // Current PhysicalReportProjection OpenSTA scalar values use
        // "tool-configured time unit"; that is intentionally NOT a resolved unit.
        "wns" or "tns" => unit is "s" or "ms" or "us" or "ns" or "ps" or "fs",
        "design-area" => unit == "um^2",
        "utilization" => unit == "%",
        _ => false
    };

    /// <summary>
    /// Gate for any future physical chart from independently admitted report observations.
    /// No call path currently supplies such a series from a workspace.
    /// </summary>
    internal static bool CanComparePhysical(IReadOnlyList<AnalyticsPhysicalObservation>? values,
        out string reason)
    {
        if (values is null || values.Count < 2)
        { reason = "NoData: two independently selected report observations required."; return false; }
        AnalyticsPhysicalObservation first = values[0];
        foreach (AnalyticsPhysicalObservation value in values)
        {
            if (!double.IsFinite(value.Value) ||
                (value.Metric == "design-area" && value.Value < 0) ||
                (value.Metric == "utilization" && (value.Value < 0 || value.Value > 100)) ||
                !IsTypedPhysicalUnit(value.Metric, value.Unit) ||
                string.IsNullOrWhiteSpace(value.Target) ||
                string.IsNullOrWhiteSpace(value.PdkSha256) || string.IsNullOrWhiteSpace(value.Corner) ||
                string.IsNullOrWhiteSpace(value.ClockDomain) ||
                string.IsNullOrWhiteSpace(value.ConstraintsSha256) || !IsSha256(value.LibertySha256) ||
                string.IsNullOrWhiteSpace(value.Tool) || string.IsNullOrWhiteSpace(value.ToolVersion) ||
                string.IsNullOrWhiteSpace(value.RunId) || !IsSha256(value.ToolExecutableSha256) ||
                !IsSha256(value.ReportSha256) ||
                !IsSha256(value.SnapshotSha256) || !IsSha256(value.PdkSha256) ||
                !IsSha256(value.ConstraintsSha256))
            { reason = "Blocked: invalid metric range, NaN/Infinity, unresolved units, context or SHA-256 provenance."; return false; }
            if (value.Metric != first.Metric || value.Unit != first.Unit ||
                value.Target != first.Target || value.Corner != first.Corner ||
                value.ClockDomain != first.ClockDomain || value.LibertySha256 != first.LibertySha256 ||
                value.PdkSha256 != first.PdkSha256 || value.ConstraintsSha256 != first.ConstraintsSha256 ||
                value.Tool != first.Tool || value.ToolVersion != first.ToolVersion ||
                value.ToolExecutableSha256 != first.ToolExecutableSha256)
            { reason = "NotComparable: metric, unit, target, PDK, Liberty, clock domain, corner, constraints or tool pin differ."; return false; }
        }
        if (values.Select(v => v.ReportSha256).Distinct(StringComparer.OrdinalIgnoreCase).Count() < 2 ||
            values.Select(v => v.RunId).Distinct(StringComparer.Ordinal).Count() < 2)
        { reason = "NotComparable: independent run and report identities are required."; return false; }
        reason = "Comparable context only; observations are not independent verification.";
        return true;
    }
}

internal sealed record AnalyticsPhysicalObservation(
    string Metric, double Value, string Unit, string Target, string PdkSha256,
    string Corner, string ConstraintsSha256, string SnapshotSha256, string ReportSha256,
    string ClockDomain, string LibertySha256, string Tool, string ToolVersion,
    string ToolExecutableSha256, string RunId);
