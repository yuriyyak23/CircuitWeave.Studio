using System.Runtime.CompilerServices;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.Views;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Traceability;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;
using CircuitWeave.Studio.BindingsExplorer;

namespace CircuitWeave.Studio.UIv2.Panels;

internal sealed record ObjectInspectorProps(
    StudioWorkspaceSession? Session, string? NodeId,
    SourceWorkspaceSelection? Source, long Revision, WorkbenchView Active,
    BindingMatrixSnapshot? Bindings, BindingRowSelection? SelectedBinding, bool Stale);

internal sealed class ObjectInspectorPanel : Component<ObjectInspectorProps>
{
    private sealed record HierarchyProps(string Status, IReadOnlyList<ObjectInspectorProjection.HierarchyRow> Rows,
        IReadOnlyDictionary<string, IReadOnlyList<int>>? Occurrences);
    private sealed class HierarchyDetails : Component<HierarchyProps>
    {
        public override Element Render()
        {
            const int pageSize = 12;
            (int offset, Action<int> move) = UseState(0);
            (string? focus, Action<string?> select) = UseState<string?>(null);
            IReadOnlyList<int>? positions = focus is null ? null : Props.Occurrences?.GetValueOrDefault(focus);
            int count = positions?.Count ?? Props.Rows.Count;
            int start = Math.Clamp(offset, 0, Math.Max(0, (count - 1) / pageSize * pageSize));
            void Show(string? path) { move(0); select(path); }
            return VStack(4,
                TextBlock("Published hierarchy · structural only").Bold(),
                TextBlock(Props.Status).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                positions is not null ? VStack(3,
                    TextBlock($"Selected occurrence · {focus}").TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    Button("Show all occurrences", () => Show(null))) : Empty(),
                ForEach(Enumerable.Range(start, Math.Min(pageSize, count - start)), (index, _) =>
                {
                    int ordinal = positions?[index] ?? index;
                    ObjectInspectorProjection.HierarchyRow row = Props.Rows[ordinal];
                    string? path = row.Instance?.InstancePathId ?? row.Channel?.InstancePathId ?? row.Port?.InstancePathId;
                    return VStack(3, TextBlock(row.Describe()).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                            .IsTextSelectionEnabled(),
                        positions is null && path is not null && Props.Occurrences?.Count > 1
                            ? Button("Focus occurrence", () => Show(path)) : Empty(),
                        row.SelectedParentPath is { } parent && parent != focus
                            ? Button("Focus parent occurrence", () => Show(parent)) : Empty())
                        .WithKey("hierarchy:" + ordinal);
                }),
                count > 0 ? TextBlock($"Showing {start + 1}–{Math.Min(start + pageSize, count)} of {count}") : Empty(),
                count > pageSize ? HStack(6,
                    start > 0 ? Button("Previous", () => move(Math.Max(0, start - pageSize))) : Empty(),
                    start + pageSize < count ? Button("Next", () => move(start + pageSize)) : Empty()) : Empty());
        }
    }

    private sealed record GraphRequest(StudioWorkspaceSession Session, long Revision, string NodeId);
    private sealed record GraphResult(GraphRequest Request, ObjectInspectorProjection.Facts? Facts,
        ExactSourceTarget? Association, ExactSourceTarget? Definition, string? Error);

    private readonly ConditionalWeakTable<StudioWorkspaceSession, object> _scopes = new();
    private readonly SemaphoreSlim _graphGate = new(1, 1);
    private GraphRequest? _activeRequest;

    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        object? scope = session is null ? null : _scopes.GetValue(session, static _ => new object());
        long revision = Props.Revision;
        string? nodeId = Props.NodeId;
        bool graphActive = Props.Active == WorkbenchView.Hwir && !Props.Stale &&
            session is not null && revision >= 0 && !string.IsNullOrWhiteSpace(nodeId);
        GraphRequest? request = UseMemo(() => graphActive && session is not null && nodeId is not null
            ? new GraphRequest(session, revision, nodeId) : null,
            scope, revision, nodeId, graphActive);
        (GraphResult? graphResult, Action<GraphResult?> setGraphResult) = UseState<GraphResult?>(null);

        UseEffect(() =>
        {
            _activeRequest = request;
            setGraphResult(null);
            if (request is null) return () => { };
            CancellationTokenSource stop = new();
            CancellationToken token = stop.Token;
            Task work = Task.Run(async () =>
            {
                ObjectInspectorProjection.Facts? facts = null;
                ExactSourceTarget? association = null, definition = null;
                string? error = null;
                try
                {
                    await _graphGate.WaitAsync(token);
                    try
                    {
                        facts = ObjectInspectorProjection.Read(request.Session.Graph,
                            request.NodeId, false, token);
                        if (facts.Node is { } inspectedNode)
                        {
                            token.ThrowIfCancellationRequested();
                            facts = facts with { FixedMappings = ObjectInspectorProjection.ReadFixedMappings(
                                request.Session, inspectedNode, token) };
                            association = ExactSourceTargets.Resolve(request.Session,
                                request.Revision, request.NodeId);
                            token.ThrowIfCancellationRequested();
                            // F12 is stricter than a structural association.
                            // Resolve once per request, never again from Render.
                            if (association is not null)
                                definition = ExactSourceTargets.Resolve(request.Session,
                                    request.NodeId, request.Revision, false);
                            token.ThrowIfCancellationRequested();
                        }
                    }
                    finally { _graphGate.Release(); }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex) { error = ex.GetType().Name; }

                if (token.IsCancellationRequested) return;
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!token.IsCancellationRequested &&
                        ReferenceEquals(_activeRequest, request) &&
                        ReferenceEquals(Props.Session, request.Session) &&
                        Props.Revision == request.Revision && !Props.Stale &&
                        Props.Active == WorkbenchView.Hwir &&
                        string.Equals(Props.NodeId, request.NodeId, StringComparison.Ordinal))
                        setGraphResult(new GraphResult(request, facts, association, definition, error));
                });
            });
            return () =>
            {
                if (ReferenceEquals(_activeRequest, request)) _activeRequest = null;
                stop.Cancel();
                _ = work.ContinueWith(completed =>
                {
                    _ = completed.Exception;
                    stop.Dispose();
                }, TaskScheduler.Default);
            };
        }, request);

        // Source facts are bounded but may scan the accepted symbol inventory.
        // Recompute only when the selected immutable snapshot or its revision changes.
        SourceSymbolFacts? cachedSourceFacts = UseMemo(() =>
            !Props.Stale && Props.Active == WorkbenchView.Sources && Props.Session is { } sourceSession &&
            Props.Source is { } sourceSelection &&
            sourceSelection.IsCurrent(sourceSession, Props.Revision)
                ? SourceSymbolFacts.Capture(sourceSession, Props.Revision,
                    sourceSelection.Entry, Props.Stale)
                : null,
            Props.Active, scope, Props.Source, Props.Revision, Props.Stale);

        // A retained last-good publication is not a current inspector context.
        if (Props.Stale)
            return VStack(6,
                TextBlock("OBJECT INSPECTOR").Bold().FontSize(13).Padding(12),
                TextBlock("STALE · previous accepted publication. Object facts and cross-probes are unavailable until revalidation.")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Padding(10));
        if (session is null)
            return VStack(6,
                TextBlock("OBJECT INSPECTOR").Bold().FontSize(13).Padding(12),
                TextBlock("Open a publication to inspect objects.").Padding(10));

        if (Props.Active == WorkbenchView.Bindings)
        {
            BindingMatrixRow? row = Props.Bindings?.ProjectId == session.Project.ProjectId ?
                Props.SelectedBinding?.Resolve(Props.Bindings, Props.Revision) : null;
            BindingInspectorEntry? entry = row?.Entry;
            string AcceptedSize(string? id, string? sha)
            {
                if (id is null || sha is null || Props.Session is null ||
                    Props.Bindings?.ProjectId != Props.Session.Project.ProjectId)
                    return "NotAvailable";
                StudioArtifactInspection[] matches = Props.Session.Artifacts.Where(x =>
                    string.Equals(x.Artifact.Id, id, StringComparison.Ordinal) &&
                    string.Equals(x.ActualSha256, sha, StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToArray();
                return matches.Length == 1 && matches[0].HasDeclaredDigest &&
                    matches[0].ActualSize > 0 &&
                    matches[0].Artifact.ByteLength == matches[0].ActualSize &&
                    string.Equals(matches[0].Artifact.Sha256, matches[0].ActualSha256,
                        StringComparison.Ordinal)
                    ? matches[0].ActualSize + " bytes" : "NotAvailable";
            }
            return VStack(6,
                TextBlock("BINDING INSPECTOR").Bold().FontSize(13).Padding(12),
                row is null || entry is null
                    ? TextBlock(Props.Stale
                        ? "STALE · selection disabled until revalidation."
                        : "Select a Contract Matrix row for exact source and lock identity.").Padding(12)
                    : ScrollView(VStack(5,
                        TextBlock(UiSafetyPolicy.Preview(entry.BindingId, 160)).Bold(),
                        WorkspaceChrome.Line("Display state", row.Resolution.ToString()),
                        WorkspaceChrome.Line("Reason code", row.ReasonCode),
                        WorkspaceChrome.Line("Reason origin", row.ReasonOrigin),
                        TextBlock("Reason: " + UiSafetyPolicy.Preview(row.Reason, 350)),
                        TextBlock("Width/clock/reset/latency constraints below are authored intent. " +
                            "Only lock drift and missing pins are reader-checked; no semantic IP compatibility decision.")
                            .FontSize(11),
                        WorkspaceChrome.Line("Evidence", "UNQUALIFIED · independent verification NotRun"),
                        WorkspaceChrome.Line("Authoring status", entry.DeclaredManifestStatus),
                        WorkspaceChrome.Line("Lock comparison", entry.LockMatch.ToString()),
                        WorkspaceChrome.Line("Tool capability", "NotInspected · no execution from S02"),
                        WorkspaceChrome.Line("Resolution authority", "Unavailable / producer resolver not admitted"),
                        WorkspaceChrome.Line("Source symbol", entry.Source.ExactSymbol),
                        WorkspaceChrome.Line("Assembly", entry.Source.Assembly),
                        WorkspaceChrome.Line("Repository", entry.Source.Repository),
                        WorkspaceChrome.Line("Commit", entry.Source.Commit),
                        WorkspaceChrome.Line("Source path", entry.Source.RelativePath),
                        WorkspaceChrome.Line("Source digest", entry.Source.SourceDigest),
                        WorkspaceChrome.Line("Symbol digest", entry.Source.SymbolDigest),
                        WorkspaceChrome.Line("Module", entry.Hardware.ModuleName),
                        WorkspaceChrome.Line("Semantic ID", entry.Hardware.SemanticId),
                        WorkspaceChrome.Line("Width", entry.Hardware.ResultWidth?.ToString()),
                        WorkspaceChrome.Line("Clock / reset", entry.Hardware.Clock + " / " + entry.Hardware.Reset),
                        WorkspaceChrome.Line("Latency / II", entry.Hardware.LatencyCycles + " / " +
                            entry.Hardware.InitiationInterval),
                        WorkspaceChrome.Line("Provider", entry.Implementation.ProviderId),
                        WorkspaceChrome.Line("Provider version", entry.Implementation.ProviderVersion),
                        WorkspaceChrome.Line("Implementation", entry.Implementation.Kind +
                            " / " + entry.Implementation.ModuleTop),
                        WorkspaceChrome.Line("Policy target", entry.Policy.Target),
                        WorkspaceChrome.Line("Required ladder", string.Join(", ", entry.Policy.RequiredLadder)),
                        WorkspaceChrome.Line("Manifest artifact", row.ManifestArtifactId),
                        WorkspaceChrome.Line("Manifest SHA-256", row.ManifestSha256),
                        WorkspaceChrome.Line("Manifest accepted byte length",
                            AcceptedSize(row.ManifestArtifactId, row.ManifestSha256)),
                        WorkspaceChrome.Line("Lock artifact", Props.Bindings?.LockArtifactId),
                        WorkspaceChrome.Line("Lock SHA-256", Props.Bindings?.LockSha256),
                        WorkspaceChrome.Line("Lock accepted byte length",
                            AcceptedSize(Props.Bindings?.LockArtifactId, Props.Bindings?.LockSha256)),
                        WorkspaceChrome.Line("Lock symbol", entry.Lock?.SourceSymbolDigest),
                        WorkspaceChrome.Line("Lock semantic", entry.Lock?.SemanticContractDigest),
                        WorkspaceChrome.Line("Lock implementation", entry.Lock?.ImplementationDigest),
                        TextBlock("Exact C# / HWIR cross-probe: Blocked. No published S02 relation " +
                            "with project/revision, both endpoint IDs and both artifact digests."),
                        TextBlock("Typed ports, protocol, provider license, dependency edges and independent IP qualification " +
                            "are not published by the v0.2 reader. No invented mismatch reason.")
                            .FontSize(12),
                        TextBlock("No authoring evidence, matching digest or viewer action grants Verified.")
                            .FontSize(12)
                    ).Padding(10))
            );
        }

        SourceWorkspaceSelection? chosen = Props.Source;
        if (Props.Active == WorkbenchView.Sources)
        {
            if (Props.Session is null || chosen is null ||
                !chosen.IsCurrent(Props.Session, Props.Revision))
                return VStack(8,
                    TextBlock("SOURCE INSPECTOR").Bold().FontSize(13).Padding(12),
                    TextBlock("Choose a source entry and select Details. No source admission is inferred.")
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Padding(10));

            SourceOutlineEntry item = chosen.Entry;
            // Reuse the same exact, bounded source-only projection as the workspace.
            // In particular a pipe-delimited legacy dependency key can collide
            // across different assembly/type/member IDs: never display a guessed join.
            SourceSymbolFacts? sourceFacts = cachedSourceFacts;
            if (sourceFacts is null)
                return VStack(8,
                    TextBlock("SOURCE INSPECTOR").Bold().FontSize(13).Padding(12),
                    TextBlock("Source facts unavailable for this selection.").Padding(10));
            if (sourceFacts.Availability != SourceFactsAvailability.Available)
                return VStack(8,
                    TextBlock("SOURCE INSPECTOR").Bold().FontSize(13).Padding(12),
                    TextBlock("Source facts " + sourceFacts.Availability + ": " +
                        UiSafetyPolicy.Preview(sourceFacts.Reason, 240))
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Padding(10));
            IReadOnlyList<StudioObservedDependency> dependencies = sourceFacts.Dependencies;
            // Bridge values remain publication-wide producer claims. The HWIR
            // digest check below compares bytes only; it is not a source/member
            // relation, semantic lineage, or compiler admission.
            StudioBridgeProvenance? bridge = Props.Stale ? null : Props.Session.BridgeProvenance;
            BridgeHwirDigestComparison bridgeHwir = BridgeHwirDigestProjection.Build(
                Props.Session, Props.Stale);
            return VStack(8,
                TextBlock("SOURCE INSPECTOR").Bold().FontSize(13).Padding(12),
                ScrollView(VStack(8,
                    TextBlock(UiSafetyPolicy.Preview(item.Label, 220)).Bold()
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    TextBlock("Overview").Bold(),
                    WorkspaceLine("Kind", item.Kind),
                    WorkspaceLine("Text", item.TextState.ToString()),
                    WorkspaceLine("Location", item.File is null ? "Unavailable" :
                        item.Line is null ? "Line unknown" : item.Line + ":" + item.Column),
                    Expander("Exact identity and published location", VStack(4,
                        WorkspaceLine("Assembly", item.Assembly),
                        WorkspaceLine("Type", item.TypeSymbol),
                        WorkspaceLine("Member ID", item.MemberId ?? "Type inventory only"),
                        WorkspaceLine("Path", item.File ?? "No exact member location"),
                        WorkspaceLine("Captured file SHA-256", item.FileSha256 ?? "Not published")
                    )),
                    TextBlock("Compiler and producer facts · NOT Roslyn admission evidence").Bold()
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    WorkspaceLine("HWIR status", item.HwirProducerStatus ?? "Unknown / not published"),
                    WorkspaceLine("Independent verification", item.VerificationProducerStatus ?? "NotRun / not published"),
                    WorkspaceLine("Blocking reason", item.BlockingReason ?? "No reason published"),
                    WorkspaceLine("Dependency count", item.ObservedDependencyCount?.ToString() ?? "Unknown"),
                    TextBlock("Dependencies").Bold(),
                    WorkspaceLine("Observed dependency rows", !sourceFacts.DependenciesPublished
                        ? "Unknown / not published"
                        : "Showing " + Math.Min(dependencies.Count, 15) + " of " +
                            dependencies.Count + (sourceFacts.DependenciesPartial ? "+ captured (bounded)" : " captured")),
                    ForEach(dependencies.Take(15), (d, i) =>
                        TextBlock(UiSafetyPolicy.Preview(d.Kind + " → " + d.Assembly +
                            " / " + d.Target + " @ " + d.File + ":" + d.Line, 235))
                            .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                            .WithKey("dep-" + i)),
                    TextBlock("Publication-wide bridge facts (not symbol-specific)").Bold()
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    TextBlock(Props.Stale
                        ? "STALE · bridge provenance hidden until this session is revalidated."
                        : bridge is null
                            ? "No admitted bridge provenance in this publication."
                            : "Producer-reported · unqualified · not independently verified; digest comparison below is byte identity only.")
                        .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    Expander("Provenance and technical details", VStack(5,
                    WorkspaceLine("Snapshot digest", bridge?.SnapshotDigest ?? "Not published"),
                    WorkspaceLine("Original source SHA-256", bridge?.OriginalSourceSha256 ?? "Not published"),
                    WorkspaceLine("Metadata SHA-256", bridge?.MetadataSha256 ?? "Not published"),
                    WorkspaceLine("HWIR SHA-256", bridge?.HwirSha256 ?? "Not published"),
                    WorkspaceLine("Bridge ↔ manifest HWIR digest check", bridgeHwir.State.ToString()),
                    WorkspaceLine("Compared HWIR artifact ID", bridgeHwir.ArtifactId ?? "Unmapped"),
                    WorkspaceLine("Manifest HWIR SHA-256", bridgeHwir.ArtifactSha256 ?? "Unavailable"),
                    TextBlock(UiSafetyPolicy.Preview(bridgeHwir.Detail, 260))
                        .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    WorkspaceLine("Producer-reported virtual source path", bridge is null ? "Not published" : UiSafetyPolicy.Preview(bridge.SourcePath, 180)),
                    WorkspaceLine("Source kind", bridge?.SourceKind ?? "Not published"),
                    WorkspaceLine("Base commit", bridge?.BaseCommit ?? "Not published"),
                    WorkspaceLine("Source capture SHA-256", bridge?.SourceCaptureSha256 ?? "Not published"),
                    WorkspaceLine("Repository", "Not published as an exact source-member property"),
                    WorkspaceLine("Semantic report SHA-256", Props.Session.SourceInventory?.SemanticReportSha256)
                    )),
                    TextBlock("Source-map relation is not digest-bound to a Roslyn member ID. Cross-probe blocked.")
                        .FontSize(11).Opacity(0.7)
                ).Padding(10))
            );
        }

        if (Props.Active != WorkbenchView.Hwir)
            return VStack(6,
                TextBlock("OBJECT INSPECTOR").Bold().FontSize(13).Padding(12),
                TextBlock("No object inspector for this stage. Published HWIR selection is not a selection in another stage.")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Padding(10));

        GraphResult? current = request is not null && ReferenceEquals(graphResult?.Request, request)
            ? graphResult : null;
        if (request is not null && current is null)
            return VStack(6,
                TextBlock("INSPECTOR · HWIR").Bold().FontSize(13).Padding(10),
                TextBlock("Reading published object facts…").Padding(10));
        if (current?.Error is { } failure)
            return VStack(6,
                TextBlock("INSPECTOR · HWIR").Bold().FontSize(13).Padding(10),
                TextBlock("Object facts unavailable: " + failure).Padding(10));

        ObjectInspectorProjection.Facts facts = current?.Facts ?? new(null, false, []);
        StudioGraphNode? node = facts.Node;
        ExactSourceTarget? map = current?.Association;
        StudioGraphSnapshot? graphSnapshot = Props.Session?.Graph;
        string selected = UiSafetyPolicy.Preview(Props.NodeId, 130);
        return VStack(8,
            TextBlock("INSPECTOR · HWIR").Bold().FontSize(13).Padding(10),
            facts.Ambiguous
                ? TextBlock("Blocked: duplicate published node ID; nothing is cross-probed.")
                    .Padding(10)
                : node is null
                    ? TextBlock("Select one uniquely identified published graph node.").Padding(10)
                    : ScrollView(VStack(7,
                        TextBlock(UiSafetyPolicy.Preview(node.DisplayName, 100)).Bold(),
                        TextBlock("Node ID: " + selected).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock("Kind: " + node.Kind + " · Width: " +
                            UiSafetyPolicy.Preview(node.Width, 60)),
                        TextBlock("Module ID: " + UiSafetyPolicy.Preview(node.ModuleId, 130)),
                        TextBlock("Graph snapshot: " + UiSafetyPolicy.Preview(graphSnapshot?.SnapshotId, 90)),
                        TextBlock("Trust: " + graphSnapshot?.Trust + " · independent proof: NotRun"),
                        TextBlock("Published graph provenance").Bold(),
                        TextBlock("HWIR domain digest: " +
                            UiSafetyPolicy.Preview(graphSnapshot?.Provenance?.HwirDigest, 90))
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        facts.HierarchyStatus is { } hierarchyStatus
                            ? Microsoft.UI.Reactor.Factories.Component<HierarchyDetails, HierarchyProps>(
                                new(hierarchyStatus, facts.HierarchyRows, facts.OccurrenceRows))
                                .WithKey("hierarchy:" + revision + ":" + node.Id)
                            : Empty(),
                        facts.FixedMappings.Count > 0
                            ? VStack(3, TextBlock("Scheduled operations on this HWIR node").Bold(),
                                ForEach(facts.FixedMappings.Take(ObjectInspectorProjection.VisibleEdgeLimit), (mapping, ordinal) =>
                                    TextBlock($"{UiSafetyPolicy.Preview(mapping.RootId, 72)} · " +
                                              $"{UiSafetyPolicy.Preview(mapping.LogicalNodeId, 116)}\n" +
                                              $"{UiSafetyPolicy.Preview(mapping.PhysicalResourceId, 96)} · " +
                                              $"start {mapping.StartCycle} · latency {mapping.LatencyCycles} · " +
                                              UiSafetyPolicy.Preview(mapping.TimingUnit, 32) + "\n" +
                                              $"{UiSafetyPolicy.Preview(mapping.FileId, 120)} · " +
                                              $"source span {mapping.SpanStart}+{mapping.SpanLength}")
                                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                                        .IsTextSelectionEnabled().WithKey("fixed-mapping:" + ordinal)),
                                facts.FixedMappings.Count > ObjectInspectorProjection.VisibleEdgeLimit
                                    ? TextBlock("Showing the first 16 mappings.") : Empty())
                            : Empty(),
                        node.DeclaredClockAndReset is { Count: > 0 } declarations
                            ? VStack(3, TextBlock("Declarations from canonical HWIR").Bold(),
                                ForEach(declarations, entry =>
                                    TextBlock(UiSafetyPolicy.Preview(entry.Key, 65) + " · " +
                                              UiSafetyPolicy.Preview(entry.Value, 180))
                                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                                        .WithKey("declaration:" + entry.Key)))
                            : Empty(),
                        node.Kind == StudioGraphNodeKind.Channel && Props.Session?.ChannelIntentPublication is { } channelIntent
                            ? TextBlock(channelIntent.CaptureProblem is null
                                ? "Channel intent captured · protocol EvidenceUnavailable until an independent intent pin is supplied."
                                : "Channel protocol EvidenceUnavailable · " + UiSafetyPolicy.Preview(channelIntent.CaptureProblem, 180))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                            : Empty(),
                        TextBlock("Source metadata").Bold(),
                        TextBlock(current?.Definition is { } definition
                            ? "F12 Exact available: " + UiSafetyPolicy.Preview(definition.RelativePath, 90) +
                                ":" + definition.Line + " · structural only"
                            : "F12 Blocked: no unique digest-pinned source-map/default graph/location.")
                            .FontSize(11),
                        TextBlock(node.Source is null
                            ? "Node source: not published"
                            : UiSafetyPolicy.Preview(node.Source.Repository, 90) + " / " +
                              UiSafetyPolicy.Preview(node.Source.Commit, 60) + " / " +
                              UiSafetyPolicy.Preview(node.Source.RelativePath, 110) + ":" +
                              node.Source.Line + ":" + node.Source.Column)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock(map is null
                            ? "Source map: Unmapped · missing/ambiguous digest-bound association; navigation blocked."
                            : "Inspected source-map association (unqualified): " +
                              UiSafetyPolicy.Preview(map.RelativePath, 130) + ":" + map.Line)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        map is null ? Empty() : VStack(3,
                            TextBlock("Repository/commit: " +
                                UiSafetyPolicy.Preview(map.Repository, 75) + " / " +
                                UiSafetyPolicy.Preview(map.Commit, 75)),
                            TextBlock("Graph artifact: " +
                                UiSafetyPolicy.Preview(map.GraphDocument.ArtifactId, 90) +
                                " · bytes " + map.GraphBytes),
                            TextBlock("Graph SHA-256: " + map.GraphDocument.Sha256)
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                            TextBlock("Source-map artifact: " +
                                UiSafetyPolicy.Preview(map.SourceMapDocument.ArtifactId, 90) +
                                " · bytes " + map.SourceMapBytes),
                            TextBlock("Source-map SHA-256: " + map.SourceMapDocument.Sha256)
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)),
                        TextBlock("Cross-stage source/RTL navigation is blocked without a unique, exact accepted relation and target identity.")
                            .FontSize(11).Opacity(0.7).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock("Raw directed edge observations (not resolved connectivity; " +
                            (facts.Edges.Length > ObjectInspectorProjection.VisibleEdgeLimit ? "first 16+" : facts.Edges.Length.ToString()) + ")")
                            .Bold(),
                        ForEach(facts.Edges.Take(ObjectInspectorProjection.VisibleEdgeLimit), (edge, i) =>
                            TextBlock((edge.ToId == node.Id ? "IN ← " : "OUT → ") +
                                UiSafetyPolicy.Preview(edge.Id, 58) + " [" + edge.Kind + "] " +
                                UiSafetyPolicy.Preview(edge.FromId, 70) + " → " +
                                UiSafetyPolicy.Preview(edge.ToId, 70) +
                                (edge.Label is null ? "" : " (" +
                                    UiSafetyPolicy.Preview(edge.Label, 45) + ")"))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                                .WithKey("edge-observation:" + i)),
                        TextBlock("Node properties (published, not proof)").Bold(),
                        ForEach((node.Properties ?? new Dictionary<string, string>())
                            .Take(24).ToArray(), prop =>
                            TextBlock(UiSafetyPolicy.Preview(prop.Key, 65) + ": " +
                                UiSafetyPolicy.Preview(prop.Value, 110))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                                .WithKey("property:" + prop.Key))
                    ).Padding(10))
        );
    }

    private static Element WorkspaceLine(string label, string? text) =>
        VStack(2, TextBlock(label).Bold().FontSize(11),
            TextBlock(UiSafetyPolicy.Preview(text, 200)).FontSize(11)
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).IsTextSelectionEnabled());
}

