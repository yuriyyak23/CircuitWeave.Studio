using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record BindingsCompareProps(StudioWorkspaceSession? Session, bool Stale, long Revision);

/// <summary>Explicit read-only, single-session lock comparison. No path picker or tool execution.</summary>
internal sealed class BindingsLockComparePanel : Component<BindingsCompareProps>
{
    private readonly AcceptedBindingsReader _reader = new();
    private CancellationTokenSource? _operation;
    private int _request;

    public override Element Render()
    {
        (int manifestA, Action<int>? setManifestA) = UseState(0);
        (int manifestB, Action<int>? setManifestB) = UseState(0);
        (int lockA, Action<int>? setLockA) = UseState(0);
        (int lockB, Action<int>? setLockB) = UseState(1);
        (string? query, Action<string>? setQuery) = UseState("");
        (int change, Action<int>? setChange) = UseState(0);
        (int page, Action<int>? setPage) = UseState(0);
        (string? selectedId, Action<string?>? setSelectedId) = UseState<string?>(null);
        (BindingLockComparisonSnapshot? comparison, Action<BindingLockComparisonSnapshot?>? setComparison) = UseState<BindingLockComparisonSnapshot?>(null);
        (string? message, Action<string>? setMessage) = UseState("Select two distinct accepted locks, then compare explicitly.");
        (bool busy, Action<bool>? setBusy) = UseState(false);

        UseEffect(() => () =>
        {
            _request++;
            // The async owner disposes its CTS after its final continuation.
            _operation?.Cancel();
            _operation = null;
        }, "s02-compare-lifetime");

        StudioWorkspaceSession? session = Props.Session;
        if (session is null)
            return TextBlock("Open a validated studio.project.json to compare accepted binding locks.");
        if (Props.Stale)
            return TextBlock("STALE · revalidate the publication before comparing lock bytes.");

        // Only the loader's accepted artifact inventory is selectable.
        StudioArtifactInspection[] manifests = session.Artifacts
            .Where(x => x.Artifact.Kind == CircuitWeave.Studio.Contracts.StudioArtifactKind.HardwareBindings)
            .Take(17).ToArray();
        StudioArtifactInspection[] locks = session.Artifacts
            .Where(x => x.Artifact.Kind == CircuitWeave.Studio.Contracts.StudioArtifactKind.ToolchainLock)
            .Take(17).ToArray();
        if (manifests.Length == 0 || locks.Length < 2)
            return VStack(8,
                TextBlock("Two separately admitted locks are required.").Bold(),
                TextBlock("Available: " + manifests.Length + " manifests, " + locks.Length +
                    " locks. Publish two digest-pinned toolchainLock artifacts in one accepted project. " +
                    "No filename lookup, automatic import or synthetic second side is allowed."),
                TextBlock("IP dependencies remain NoData without a producer-published typed dependency contract.")
                    .FontSize(12));

        if (manifests.Length > 16 || locks.Length > 16)
            return TextBlock("S02_COMPARE_LIMIT · more than 16 selectable manifests/locks. " +
                "Publish a bounded scoped comparison; no implicit first-match selection.");

        int ma = Math.Clamp(manifestA, 0, manifests.Length - 1);
        int mb = Math.Clamp(manifestB, 0, manifests.Length - 1);
        int la = Math.Clamp(lockA, 0, locks.Length - 1);
        int lb = Math.Clamp(lockB, 0, locks.Length - 1);
        string[] manifestLabels = manifests.Select(x => x.Artifact.Id).ToArray();
        string[] lockLabels = locks.Select(x => x.Artifact.Id).ToArray();
        bool distinct = !string.Equals(locks[la].Artifact.Id, locks[lb].Artifact.Id,
            StringComparison.Ordinal);

        void Clear()
        {
            ++_request;
            // Cancellation invalidates the old completion immediately. Its async owner
            // retains and disposes the CTS; the next Compare is not stuck in busy=true.
            _operation?.Cancel();
            _operation = null;
            setBusy(false);
            setComparison(null);
            setSelectedId(null);
            setPage(0);
            setMessage("Selection changed · previous comparison canceled · NotRun.");
        }

        async Task CompareAsync()
        {
            if (!distinct || busy || session is null || Props.Stale) return;
            ++_request;
            _operation?.Cancel();
            using CancellationTokenSource current = new CancellationTokenSource();
            _operation = current;
            int request = _request;
            long revision = Props.Revision;
            setBusy(true);
            setComparison(null);
            setSelectedId(null);
            setMessage("Reading and rechecking two accepted manifest/lock sides…");
            try
            {
                AcceptedLockSide left = await _reader.ReadPinnedSideAsync(
                    session, manifests[ma].Artifact.Id, locks[la].Artifact.Id, current.Token);
                current.Token.ThrowIfCancellationRequested();
                AcceptedLockSide right = await _reader.ReadPinnedSideAsync(
                    session, manifests[mb].Artifact.Id, locks[lb].Artifact.Id, current.Token);
                BindingLockComparisonSnapshot result = await Task.Run(() => BindingLockComparisonProjection.Compare(
                    left.Matrix, left.Inspection, right.Matrix, right.Inspection, current.Token),
                    current.Token);
                if (request == _request && !current.IsCancellationRequested &&
                    !Props.Stale && Props.Revision == revision &&
                    ReferenceEquals(Props.Session, session))
                {
                    setComparison(result);
                    setMessage(result.Availability == "Inspected"
                        ? "Compared admitted lock bytes · authoring differences only · UNQUALIFIED"
                        : result.Detail);
                }
            }
            catch (OperationCanceledException) when (current.IsCancellationRequested) { }
            catch (Exception ex) when (ex is BindingsInspectorException or
                InvalidDataException or IOException or UnauthorizedAccessException or
                ArgumentException or System.Security.SecurityException)
            {
                if (request == _request && !current.IsCancellationRequested &&
                    !Props.Stale && Props.Revision == revision &&
                    ReferenceEquals(Props.Session, session))
                    setMessage("Blocked · " + UiSafetyPolicy.Preview(ex.Message, 240));
            }
            finally
            {
                if (request == _request && ReferenceEquals(_operation, current))
                {
                    _operation = null;
                    setBusy(false);
                }
            }
        }

        string[] kinds = ["All", "Changed", "Added", "Removed"];
        string kind = kinds[Math.Clamp(change, 0, kinds.Length - 1)];
        int count = comparison?.Availability == "Inspected"
            ? BindingLockComparisonProjection.Count(comparison, query, kind) : 0;
        int pages = Math.Max(1, (count + BindingLockComparisonProjection.PageSize - 1) /
            BindingLockComparisonProjection.PageSize);
        int currentPage = Math.Clamp(page, 0, pages - 1);
        IReadOnlyList<BindingLockDifference> visible = comparison?.Availability == "Inspected"
            ? BindingLockComparisonProjection.Page(comparison, query, kind, currentPage)
            : Array.Empty<BindingLockDifference>();
        BindingLockDifference? selected = comparison?.Changes.SingleOrDefault(x =>
            string.Equals(x.BindingId, selectedId, StringComparison.Ordinal));
        Element Field(string name, string? value) =>
            VStack(2, TextBlock(name).Bold().FontSize(11),
                TextBlock(UiSafetyPolicy.Preview(value, 150)).FontSize(11)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap));

        string AcceptedSize(string id, string sha)
        {
            StudioArtifactInspection[] matches = session.Artifacts.Where(x =>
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

        return VStack(7,
            TextBlock("Compare admitted locks A → B · same accepted project / revision")
                .Bold().FontSize(15),
            HStack(8,
                ComboBox(manifestLabels, ma, i => { Clear(); setManifestA(i); })
                    .Header("Manifest A").Width(210).AutomationName("Compare manifest A exact artifact ID"),
                ComboBox(lockLabels, la, i => { Clear(); setLockA(i); })
                    .Header("Lock A").Width(210).AutomationName("Compare lock A exact artifact ID"),
                ComboBox(manifestLabels, mb, i => { Clear(); setManifestB(i); })
                    .Header("Manifest B").Width(210).AutomationName("Compare manifest B exact artifact ID"),
                ComboBox(lockLabels, lb, i => { Clear(); setLockB(i); })
                    .Header("Lock B").Width(210).AutomationName("Compare lock B exact artifact ID"),
                Button(busy ? "Reading…" : "Compare", () => _ = CompareAsync())
                    .IsEnabled(!busy && distinct)
                    .AutomationName("Compare exactly selected accepted binding locks")
            ).Padding(4),
            TextBlock(UiSafetyPolicy.Preview(message, 300)).FontSize(12),
            comparison?.Availability == "Inspected"
                ? VStack(7,
                    TextBlock($"A: {UiSafetyPolicy.Preview(comparison.LockA, 75)} · B: " +
                        $"{UiSafetyPolicy.Preview(comparison.LockB, 75)} · " +
                        $"+{comparison.Added} / −{comparison.Removed} / Δ{comparison.Changed} · " +
                        (comparison.HasIncompatibleAssumptions ? "scope assumptions differ" : "scope digests equal"))
                        .Bold(),
                    ForEach(comparison.ScopeDifferences.Take(4), (reason, i) =>
                        TextBlock("Scope warning: " + UiSafetyPolicy.Preview(reason, 200))
                            .FontSize(12).WithKey("scope-" + i)),
                    HStack(8,
                        TextBox(query, text => { setQuery(text.Length > 128 ? text[..128] : text); setPage(0); },
                            placeholderText: "Exact binding ID / substring")
                            .Width(300).AutomationName("Search lock diff binding IDs"),
                        ComboBox(kinds, Math.Clamp(change, 0, 3),
                            i => { setChange(i); setPage(0); })
                            .Width(140).AutomationName("Filter lock diff changes"),
                        TextBlock($"{count} differences · page {currentPage + 1}/{pages}")
                            .FontSize(12)
                    ),
                    HStack(12,
                        Border(ScrollView(VStack(3,
                            HStack(8,
                                TextBlock("Change").Bold().Width(75),
                                TextBlock("Exact binding ID").Bold().Width(210),
                                TextBlock("A target").Bold().Width(105),
                                TextBlock("B target").Bold().Width(105),
                                TextBlock("Changed pins").Bold().Width(170)
                            ).Padding(6),
                            ForEach(visible, diff =>
                                Button(HStack(8,
                                    TextBlock(diff.Change.ToString()).Width(75),
                                    TextBlock(UiSafetyPolicy.Preview(diff.BindingId, 85)).Width(210),
                                    TextBlock(UiSafetyPolicy.Preview(
                                        diff.AuthoredManifestA?.Target ?? "Not in manifest", 42)).Width(105),
                                    TextBlock(UiSafetyPolicy.Preview(
                                        diff.AuthoredManifestB?.Target ?? "Not in manifest", 42)).Width(105),
                                    TextBlock(UiSafetyPolicy.Preview(diff.Fields, 65)).Width(170)
                                ), () => setSelectedId(diff.BindingId))
                                    .AutomationName("Inspect lock difference " +
                                        UiSafetyPolicy.Preview(diff.BindingId, 100))
                                    .WithKey(diff.BindingId)),
                            visible.Count == 0 ? TextBlock("No differences for this filter.").Padding(8) : Empty()
                        ).Padding(5)).Height(350)).Width(720),
                        ScrollView(VStack(7,
                            TextBlock(selected is null ? "Select a changed exact binding ID" :
                                UiSafetyPolicy.Preview(selected.BindingId, 130)).Bold(),
                            selected is null
                                ? TextBlock("Full SHA-256 pins appear here; no source/HWIR cross-probe without an exact relation.")
                                : VStack(5,
                                    Field("Changed", selected.Fields),
                                    Field("A: status", selected.Before?.DeclaredStatus),
                                    Field("B: status", selected.After?.DeclaredStatus),
                                    Field("A: source pin", selected.Before?.SourceSymbolDigest),
                                    Field("B: source pin", selected.After?.SourceSymbolDigest),
                                    Field("A: semantic", selected.Before?.SemanticContractDigest),
                                    Field("B: semantic", selected.After?.SemanticContractDigest),
                                    Field("A: implementation", selected.Before?.ImplementationDigest),
                                    Field("B: implementation", selected.After?.ImplementationDigest),
                                    TextBlock("Accepted authoring manifest context · exact ID only").Bold().FontSize(11),
                                    Field("A manifest source", selected.AuthoredManifestA?.Source ??
                                        "No exact A manifest row"),
                                    Field("B manifest source", selected.AuthoredManifestB?.Source ??
                                        "No exact B manifest row"),
                                    Field("A target / width", selected.AuthoredManifestA is null ? "N/A" :
                                        selected.AuthoredManifestA.Target + " / " + selected.AuthoredManifestA.Width),
                                    Field("B target / width", selected.AuthoredManifestB is null ? "N/A" :
                                        selected.AuthoredManifestB.Target + " / " + selected.AuthoredManifestB.Width),
                                    Field("A provider", selected.AuthoredManifestA?.Provider ?? "N/A"),
                                    Field("B provider", selected.AuthoredManifestB?.Provider ?? "N/A"),
                                    Field("A clock/reset", selected.AuthoredManifestA?.ClockReset ?? "N/A"),
                                    Field("B clock/reset", selected.AuthoredManifestB?.ClockReset ?? "N/A"),
                                    Field("A latency/protocol", selected.AuthoredManifestA?.Timing ?? "N/A"),
                                    Field("B latency/protocol", selected.AuthoredManifestB?.Timing ?? "N/A"),
                                    TextBlock("These are independent authored side facts, NOT a verified " +
                                        "compatibility check or a source→HWIR relation.").FontSize(11)),
                            Field("Manifest A SHA-256", comparison.ManifestShaA),
                            Field("Manifest A accepted bytes",
                                AcceptedSize(comparison.ManifestA, comparison.ManifestShaA)),
                            Field("Manifest B SHA-256", comparison.ManifestShaB),
                            Field("Manifest B accepted bytes",
                                AcceptedSize(comparison.ManifestB, comparison.ManifestShaB)),
                            Field("Lock A SHA-256", comparison.LockShaA),
                            Field("Lock A accepted bytes",
                                AcceptedSize(comparison.LockA, comparison.LockShaA)),
                            Field("Lock B SHA-256", comparison.LockShaB),
                            Field("Lock B accepted bytes",
                                AcceptedSize(comparison.LockB, comparison.LockShaB)),
                            TextBlock("Independent IP qualification: NotRun / Unqualified").FontSize(11)
                        ).Height(350))
                    ),
                    HStack(8,
                        Button("Previous", () => setPage(Math.Max(0, currentPage - 1)))
                            .IsEnabled(currentPage > 0),
                        Button("Next", () => setPage(Math.Min(pages - 1, currentPage + 1)))
                            .IsEnabled(currentPage < pages - 1),
                        TextBlock("35 rows/page; deterministic ordinal exact-ID diff · no silent merge")
                            .FontSize(11))
                )
                : TextBlock("No completed comparison. Lock bytes and constraints remain unchanged.")
                    .FontSize(12)
        );
    }
}
