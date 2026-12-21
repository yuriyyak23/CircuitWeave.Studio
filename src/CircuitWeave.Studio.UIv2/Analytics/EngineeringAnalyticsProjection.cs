// SPDX-License-Identifier: GPL-3.0-only
// UXV2-ANALYTICS: bounded UI counts from one already accepted read-only session.
// No new artifact parser, coverage claim, EDA metric or verification authority.
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Waveforms;

namespace CircuitWeave.Studio.UIv2.Analytics;

internal sealed record AnalyticsArtifactOrigin(
    string ArtifactId, string Kind, string RelativePath, string Sha256, long ByteLength);

internal sealed record AnalyticsCount(
    string Key, string Group, string Label, long? Value, string Unit,
    string Availability, string Method, AnalyticsArtifactOrigin? Origin);

internal sealed record AnalyticsCountSelection(
    StudioWorkspaceSession Session, long Revision, string Key)
{
    public bool IsCurrent(StudioWorkspaceSession? session, long revision, bool stale) =>
        !stale && ReferenceEquals(Session, session) && Revision == revision;
}

internal sealed record EngineeringAnalyticsSnapshot(
    StudioWorkspaceSession? Session, long Revision, string State,
    IReadOnlyList<AnalyticsCount> Rows)
{
    public bool IsCurrent(StudioWorkspaceSession? session, long revision, bool stale) =>
        !stale && Session is not null && ReferenceEquals(Session, session) &&
        Revision == revision && State == "UI-derived / Unqualified";
}

/// <summary>
/// Small table-first projection. Counts have an exact inspected artifact origin
/// or a clearly labeled in-session diagnostic-text origin; missing is never zero.
/// No physical report observations are taken from a manifest candidate.
/// </summary>
internal static class EngineeringAnalyticsProjection
{
    public const int MaxDiagnosticPreview = 1000;
    private const int MaxVcdCatalogEntries = 100_000;
    private const int MaxPublishedSignalWidth = 65_536;

    internal static EngineeringAnalyticsSnapshot Build(StudioWorkspaceSession? session,
        long revision, bool stale, CancellationToken cancellationToken = default)
    {
        if (session is null)
            return new(null, revision, "NoProject", []);
        if (stale)
            return new(session, revision, "Stale / NoData", []);
        cancellationToken.ThrowIfCancellationRequested();
        List<AnalyticsCount> rows = new();

        void Add(string key, string group, string label, long? value, string unit,
            string method, AnalyticsArtifactOrigin? origin, string absent)
        {
            rows.Add(new(key, group, label, value, unit,
                value.HasValue ? "UI-derived / Unqualified" : absent, method, origin));
        }

        // Reuse S03's canonical/preview identity guard, including top, SHA and size.
        (HwirGraphCapture? graph, string graphReason) =
            HwirGraphCapture.Inspect(session, revision);
        // HwirGraphCapture checks the graph contract; analytics additionally
        // requires an exact declared manifest SHA/length, not just an observed blob.
        StudioArtifactInspection[] exactGraph = graph is null ? [] : session.Artifacts
            .Where(a => a.Artifact.Id == graph.ArtifactId &&
                a.ActualSize == graph.Size &&
                string.Equals(a.ActualSha256, graph.Sha256,
                    StringComparison.OrdinalIgnoreCase) && ExactIntegrity(a))
            .Take(2).ToArray();
        StudioArtifactInspection? graphArtifact = exactGraph.Length == 1 &&
            IsUnique(session, exactGraph[0]) ? exactGraph[0] : null;
        bool graphCurrent = graphArtifact is not null &&
            ArtifactDocumentIdentity.Capture(session, revision, graphArtifact) is not null;
        string graphUnavailable = graph is null ? graphReason :
            "NoData: graph lacks a unique exact manifest SHA and byte length.";
        AnalyticsArtifactOrigin? graphOrigin = graphCurrent ? Origin(graphArtifact!) : null;
        Add("graph:nodes", "HWIR", "Published nodes",
            graphCurrent ? session.Graph.Nodes.Count : null, "nodes",
            "Exact accepted graph; structural count, not synthesized cells.",
            graphOrigin, graphUnavailable);
        Add("graph:edges", "HWIR", "Published edges",
            graphCurrent ? session.Graph.Edges.Count : null, "edges",
            "Exact accepted graph; structural count, not connections in a placed netlist.",
            graphOrigin, graphUnavailable);
        if (graphOrigin is not null)
        {
            // The accepted graph already passed the node budget in HwirGraphCapture.
            SortedDictionary<StudioGraphNodeKind, long> counts = new SortedDictionary<StudioGraphNodeKind, long>();
            long unrecognized = 0;
            foreach (StudioGraphNode node in session.Graph.Nodes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Enum.IsDefined(node.Kind))
                {
                    unrecognized++;
                    continue;
                }
                counts[node.Kind] = counts.GetValueOrDefault(node.Kind) + 1;
            }

            const string kindMethod = "Exact accepted graph; counts use published node kinds.";
            foreach ((StudioGraphNodeKind kind, long count) in counts)
                Add("graph:kind:" + kind, "HWIR node kind", kind.ToString(), count, "nodes",
                    kindMethod, graphOrigin, "");
            if (unrecognized > 0)
                Add("graph:kind:unrecognized", "HWIR node kind", "Unrecognized", unrecognized,
                    "nodes", kindMethod, graphOrigin, "");
        }
        cancellationToken.ThrowIfCancellationRequested();

        StudioArtifactInspection? source = UniqueInspected(session, StudioArtifactKind.SourceInventory);
        AnalyticsArtifactOrigin? sourceOrigin = source is null ? null : Origin(source);
        bool sourcePresent = sourceOrigin is not null && session.SourceInventory is not null;
        Add("source:symbols", "Sources", "Published source symbols",
            sourcePresent ? session.SourceInventory!.Symbols.Count : null, "symbols",
            "Captured source-inventory symbols, not compiled hardware.",
            sourceOrigin, "NoData: no unique exact source-inventory artifact.");
        Add("source:assemblies", "Sources", "Distinct assemblies",
            sourcePresent ? session.SourceInventory!.Symbols.Select(s => s.Assembly)
                .Distinct(StringComparer.Ordinal).LongCount() : null, "assemblies",
            "UI-derived distinct published Assembly identifiers.",
            sourceOrigin, "NoData: no unique exact source-inventory artifact.");
        cancellationToken.ThrowIfCancellationRequested();

        // Diagnostic strings have no typed severity field. Prefix buckets are
        // literal text observations, NOT a classifier or verified error severity.
        int total = session.Diagnostics.Count;
        string[] prefix = session.Diagnostics.Take(MaxDiagnosticPreview).ToArray();
        string diagnosticScope = total > MaxDiagnosticPreview
            ? "Prefix preview limited to first 1000 published strings; incomplete."
            : "Literal diagnostic-text prefix only; no typed severity contract.";
        Add("diagnostics:total", "Diagnostics", "Published text rows",
            total, "rows", "Accepted session diagnostic strings, not tool PASS.", null, "");
        Add("diagnostics:error-prefix", "Diagnostics", "Literal Error: prefix",
            prefix.LongCount(x => x.StartsWith("Error:", StringComparison.OrdinalIgnoreCase)),
            "rows", diagnosticScope, null, "");
        Add("diagnostics:warning-prefix", "Diagnostics", "Literal Warning: prefix",
            prefix.LongCount(x => x.StartsWith("Warning:", StringComparison.OrdinalIgnoreCase)),
            "rows", diagnosticScope, null, "");
        cancellationToken.ThrowIfCancellationRequested();

        // The existing waveform association requires catalog identity and
        // exact declared/observed VCD SHA and size. No time-unit or coverage guess.
        StudioArtifactInspection? vcd = session.Timeline is null ? null :
            WaveformArtifactAssociation.FindUnique(session.Artifacts,
                session.Signals, session.Timeline);
        AnalyticsArtifactOrigin? waveOrigin = vcd is not null &&
            IsUnique(session, vcd) && ArtifactDocumentIdentity.Capture(session, revision, vcd) is not null
                ? Origin(vcd) : null;
        Add("vcd:signals", "VCD", "Published signal catalog entries",
            waveOrigin is not null ? session.Timeline!.Catalog.Signals.Count : null, "signals",
            "Inspected VCD catalog count; not signal coverage or verification.",
            waveOrigin, "NoData: VCD association lacks unique exact SHA/size/catalog.");
        Add("vcd:transitions", "VCD", "Decoded transition entries",
            waveOrigin is not null ? session.Timeline!.Transitions.Count : null, "entries",
            "Loader-captured transition count; may be truncated; not temporal coverage.",
            waveOrigin, "NoData: VCD association lacks unique exact SHA/size/catalog.");

        if (waveOrigin is not null)
        {
            IReadOnlyList<StudioSignalDescription> signals = session.Timeline!.Catalog.Signals;
            long[] widths = new long[5];
            string[] labels = ["1 bit", "2–8 bits", "9–32 bits", "33–64 bits", "65+ bits"];
            bool available = signals.Count <= MaxVcdCatalogEntries;
            if (available)
            {
                foreach (StudioSignalDescription signal in signals)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int bucket = signal.Width switch
                    {
                        1 => 0,
                        >= 2 and <= 8 => 1,
                        >= 9 and <= 32 => 2,
                        >= 33 and <= 64 => 3,
                        >= 65 and <= MaxPublishedSignalWidth => 4,
                        _ => -1
                    };
                    if (bucket < 0)
                    {
                        available = false;
                        break;
                    }
                    widths[bucket]++;
                }
            }

            const string method = "Published VCD declarations grouped by bit width. Aliases count as separate catalog entries.";
            if (available)
            {
                for (int bucket = 0; bucket < widths.Length; bucket++)
                    Add("vcd:width:" + bucket, "VCD declared width", labels[bucket],
                        widths[bucket], "entries", method, waveOrigin, "");
            }
            else
                Add("vcd:width:unavailable", "VCD declared width", "Width distribution", null,
                    "entries", method, waveOrigin, "NoData: catalog width or size exceeds supported bounds.");
        }

        Add("physical:ppa", "Physical", "PPA delta", null, "",
            "No dual-session independently gated physical tuple in normal loader.",
            null, "Blocked: no independently admitted target/corner/constraints/library/units pair.");
        return new(session, revision, "UI-derived / Unqualified", rows.AsReadOnly());
    }

    private static StudioArtifactInspection? UniqueInspected(
        StudioWorkspaceSession session, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] matches = session.Artifacts
            .Where(a => a.Artifact.Kind == kind).Take(2).ToArray();
        return matches.Length == 1 && ExactIntegrity(matches[0]) &&
            IsUnique(session, matches[0]) ? matches[0] : null;
    }

    private static bool IsUnique(StudioWorkspaceSession session, StudioArtifactInspection item) =>
        session.Artifacts.Count(a => a.Artifact.Id == item.Artifact.Id ||
            (a.Artifact.Kind == item.Artifact.Kind &&
             string.Equals(a.ActualSha256, item.ActualSha256,
                 StringComparison.OrdinalIgnoreCase))) == 1;

    private static bool ExactIntegrity(StudioArtifactInspection item) =>
        item.HasDeclaredDigest && item.Artifact.ByteLength is > 0 &&
        item.ActualSize == item.Artifact.ByteLength &&
        item.ActualSha256 is { Length: 64 } &&
        item.ActualSha256.All(char.IsAsciiHexDigit) &&
        string.Equals(item.Artifact.Sha256, item.ActualSha256,
            StringComparison.OrdinalIgnoreCase);

    private static AnalyticsArtifactOrigin Origin(StudioArtifactInspection item) =>
        new(item.Artifact.Id, item.Artifact.Kind.ToString(),
            item.Artifact.RelativePath, item.ActualSha256, item.ActualSize);
}
