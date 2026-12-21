using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Localization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>Dense accepted v0.2 authoring matrix, plus explicit accepted v0.1 lock comparison.</summary>
internal sealed class BindingsWorkspacePage : Component<BindingsPageProps>
{
    public override Element Render()
    {
        string T(string text) => BindingsUiStrings.Translate(text, Props.Language);
        (BindingWorkspaceLayout layout, Action<BindingWorkspaceLayout> setLayout) =
            UseState(new BindingWorkspaceLayout(BindingMatrixLayoutMode.Wide, true));
        bool compact = layout.Matrix == BindingMatrixLayoutMode.Compact;
        bool stackTriage = layout.StackTriage;

        void UpdateViewport(double widthDip)
        {
            BindingWorkspaceLayout next =
                BindingMatrixLayoutProjection.ResolveWorkspace(widthDip, layout);
            if (next != layout)
                setLayout(next);
        }
        (int mode, Action<int>? setMode) = UseState(0);
        (string? query, Action<string>? setQuery) = UseState("");
        (string? provider, Action<string>? setProvider) = UseState("");
        (string? filter, Action<string>? setFilter) = UseState("All");
        (string? sort, Action<string>? setSort) = UseState("Source");
        (bool descending, Action<bool>? setDescending) = UseState(false);
        (bool dense, Action<bool>? setDense) = UseState(true);
        (int page, Action<int>? setPage) = UseState(0);
        (string? reasonCode, Action<string>? setReasonCode) = UseState("");
        (bool providerExact, Action<bool>? setProviderExact) = UseState(false);
        (string? providerVersion, Action<string>? setProviderVersion) = UseState("");
        (bool versionExact, Action<bool>? setVersionExact) = UseState(false);
        (BindingArtifactPickerSelection? chosenManifest, Action<BindingArtifactPickerSelection?> setChosenManifest) =
            UseState<BindingArtifactPickerSelection?>(null);
        (BindingArtifactPickerSelection? chosenLock, Action<BindingArtifactPickerSelection?> setChosenLock) =
            UseState<BindingArtifactPickerSelection?>(null);

        BindingMatrixSnapshot? snapshot = Props.Matrix;
        // Bounded once per accepted snapshot; no grouping/sort work on unrelated Reactor renders.
        BindingTriageSnapshot triage = UseMemo(
            () => BindingTriageProjection.Build(snapshot), new object[] { snapshot! });
        StudioWorkspaceSession? session = Props.Session;
        long matrixRevision = Props.Revision;
        bool matrixAvailable = session is not null && !Props.Stale && mode == 0;
        // Unconditional hooks; viewport, density, selection and pagination do not re-sort.
        IReadOnlyList<BindingMatrixRow> orderedRows = UseMemo(
            () => BindingMatrixProjection.PrepareRows(matrixAvailable ? snapshot : null,
                query, filter, sort, provider, descending, reasonCode, providerExact,
                providerVersion, versionExact),
            new object[] { session!, snapshot!, matrixRevision, matrixAvailable,
                query!, filter!, sort!, provider!, descending, reasonCode!, providerExact,
                providerVersion!, versionExact });
        BindingMatrixPage matrixPage = UseMemo(
            () => BindingMatrixProjection.GetPage(orderedRows, page),
            new object[] { orderedRows, page });
        if (session is null)
            return VStack(8,
                WorkspaceChrome.Header(T("Bindings & IP"), T("Read-only contract inspection"), false),
                WorkspaceChrome.Empty(T("No project"), T("Open a validated studio.project.json."))).OnSizeChanged((_, args) => UpdateViewport(args.NewSize.Width));

        if (Props.Stale)
            return VStack(8,
                WorkspaceChrome.Header(T("Bindings & IP"), T("Previous accepted revision"), true),
                WorkspaceChrome.Empty(T("STALE · inspect disabled"),
                    T("Refresh/revalidate the exact project before inspecting or comparing binding identities."))).OnSizeChanged((_, args) => UpdateViewport(args.NewSize.Width));

        Element Compare() => Component<BindingsLockComparePanel, BindingsCompareProps>(
            new(session, Props.Stale, Props.Revision));
        // One compact native view selector, not an additional browser-like command ribbon.
        string[] s02Views = [T("Contract Matrix"), T("Compare admitted locks"), T("Diagnostic triage"),
            T("Passive CSR / IP captures")];
        Element ModePicker() => HStack(9,
            ComboBox(s02Views, Math.Clamp(mode, 0, 3), setMode)
                .Width(220).AutomationName(T("Bindings and IP workspace view")),
            Button(T("RAM constraints…"), () => Props.OpenProducer?.Invoke())
                .IsEnabled(Props.OpenProducer is not null)
                .ToolTip(T("Configure operator budget, enabled edges and II for a new Core request. Accepted bindings remain read-only.")),
            TextBlock(T("Accepted v0.2 authoring / v0.1 lock · not independently qualified"))
                .FontSize(11).Opacity(0.7));

        // A multi-artifact publication is not an invitation to join locks by filename
        // or first-match. This picker only lists the loader-accepted IDs.
        (StudioArtifactInspection[] Manifests, StudioArtifactInspection[] Locks, string? Refusal) choices = BindingArtifactSelection.Inventory(session);
        bool hasChoices = choices.Manifests.Length > 1 || choices.Locks.Length > 1 ||
            choices.Refusal is not null;
        string[] manifestLabels = choices.Manifests.Select((x, i) =>
            (i + 1) + ". " + UiSafetyPolicy.Preview(x.Artifact.Id, 52) +
            " · " + x.ActualSha256[..Math.Min(12, x.ActualSha256.Length)] +
            " · " + x.ActualSize + " B").ToArray();
        string[] lockLabels = choices.Locks.Select((x, i) =>
            (i + 1) + ". " + UiSafetyPolicy.Preview(x.Artifact.Id, 52) +
            " · " + x.ActualSha256[..Math.Min(12, x.ActualSha256.Length)] +
            " · " + x.ActualSize + " B").ToArray();
        if (choices.Manifests.Length > 1) manifestLabels = ["—", .. manifestLabels];
        if (choices.Locks.Length > 1) lockLabels = ["—", .. lockLabels];

        long pickerRevision = Props.Revision;
        int selectedManifest = BindingArtifactPickerSelection.SelectedIndex(
            session, pickerRevision, choices.Manifests, chosenManifest);
        int selectedLock = BindingArtifactPickerSelection.SelectedIndex(
            session, pickerRevision, choices.Locks, chosenLock);
        StudioArtifactInspection? manifestChoice = BindingArtifactPickerSelection.AtIndex(choices.Manifests, selectedManifest);
        StudioArtifactInspection? lockChoice = BindingArtifactPickerSelection.AtIndex(choices.Locks, selectedLock);
        bool hasExactPair = choices.Refusal is null && manifestChoice is not null &&
            (choices.Locks.Length == 0 || lockChoice is not null);

        bool PickerContextCurrent() => !Props.Stale &&
            ReferenceEquals(Props.Session, session) && Props.Revision == pickerRevision;

        void ChangeChoice(int index, int previous,
            StudioArtifactInspection[] items, Action<BindingArtifactPickerSelection?> setChoice)
        {
            if (!PickerContextCurrent() || index == previous) return;
            StudioArtifactInspection? inspection = BindingArtifactPickerSelection.AtIndex(items, index);
            if (inspection is null && (items.Length <= 1 || index != 0)) return;
            Props.ChangeArtifactChoice();
            setChoice(inspection is null ? null : new(session, pickerRevision, inspection));
        }

        void InspectPair()
        {
            if (!PickerContextCurrent() || !ReferenceEquals(Props.Matrix, snapshot) ||
                Props.ArtifactChoiceBusy || !hasExactPair || manifestChoice is null) return;
            // Host still owns exact byte admission and all cancellation/operation gates.
            Props.SelectArtifacts(manifestChoice.Artifact.Id, lockChoice?.Artifact.Id);
        }

        Element ArtifactPicker() => !hasChoices ? Empty() :
            choices.Refusal is not null
                ? TextBlock(UiSafetyPolicy.Preview(choices.Refusal, 250))
                    .FontSize(12).Padding(6)
                : (compact ? VStack(7,
                    TextBlock(T("Accepted artifact pair (explicit only)")).Bold().FontSize(11),
                    ComboBox(manifestLabels, selectedManifest, i => ChangeChoice(i, selectedManifest, choices.Manifests, setChosenManifest))
                        .Header(T("Manifest ID / SHA"))
                        .AutomationName(T("Select exact admitted bindings manifest")),
                    choices.Locks.Length == 0
                        ? TextBlock(T("Lock: none published · unqualified")).FontSize(11)
                        : ComboBox(lockLabels, selectedLock, i => ChangeChoice(i, selectedLock, choices.Locks, setChosenLock))
                            .Header(T("Lock ID / SHA"))
                            .AutomationName(T("Select exact admitted bindings lock")),
                    Button(T(Props.ArtifactChoiceBusy ? "Reading…" : "Inspect pair"), InspectPair)
                        .IsEnabled(hasExactPair && !Props.ArtifactChoiceBusy)
                        .AutomationName(T("Recheck explicitly chosen manifest and lock bytes")),
                    Button(T("Cancel read"), () => { if (PickerContextCurrent()) Props.CancelArtifactChoice(); })
                        .IsEnabled(Props.ArtifactChoiceBusy)
                        .AutomationName(T("Cancel explicit binding artifact read and clear old matrix"))
                ) : HStack(9,
                    TextBlock(T("Accepted artifact pair (explicit only)")).Bold().FontSize(11),
                    ComboBox(manifestLabels, selectedManifest, i => ChangeChoice(i, selectedManifest, choices.Manifests, setChosenManifest))
                        .Header(T("Manifest ID / SHA")).Width(210)
                        .AutomationName(T("Select exact admitted bindings manifest")),
                    choices.Locks.Length == 0
                        ? TextBlock(T("Lock: none published · unqualified")).FontSize(11)
                        : ComboBox(lockLabels, selectedLock, i => ChangeChoice(i, selectedLock, choices.Locks, setChosenLock))
                            .Header(T("Lock ID / SHA")).Width(210)
                            .AutomationName(T("Select exact admitted bindings lock")),
                    Button(T(Props.ArtifactChoiceBusy ? "Reading…" : "Inspect pair"), InspectPair)
                        .IsEnabled(hasExactPair && !Props.ArtifactChoiceBusy)
                        .AutomationName(T("Recheck explicitly chosen manifest and lock bytes")),
                    Button(T("Cancel read"), () => { if (PickerContextCurrent()) Props.CancelArtifactChoice(); })
                        .IsEnabled(Props.ArtifactChoiceBusy)
                        .AutomationName(T("Cancel explicit binding artifact read and clear old matrix"))
                )).Padding(5);

        void InspectReason(string code)
        {
            setReasonCode(code);
            setProvider("");
            setProviderExact(false);
            setProviderVersion("");
            setVersionExact(false);
            setQuery("");
            setFilter("All");
            setPage(0);
            setMode(0);
        }

        void InspectProvider(BindingTriageGroup group)
        {
            string id = group.Key;
            setReasonCode("");
            setQuery("");
            setProvider(id);
            setProviderExact(id.Length != 0);
            setProviderVersion(group.ProviderVersion ?? "");
            setVersionExact(true);
            setFilter(id.Length == 0 ? "Provider missing" : "All");
            setPage(0);
            setMode(0);
        }

        Element TriageGroup(BindingTriageGroup group, bool byReason) =>
            Button(stackTriage ? VStack(2,
                TextBlock(UiSafetyPolicy.Preview(group.Label, 62)).FontSize(12)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                byReason ? TextBlock(UiSafetyPolicy.Preview(group.Origin, 70))
                    .FontSize(10).Opacity(0.7)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
                TextBlock($"{T("All")} {group.Total} · {T("Blocked")} {group.Blocked} · " +
                    $"{T("Unknown")} {group.Unknown} · {T("Proposed")} {group.Proposed}")
                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
            ).Padding(3) : HStack(8,
                (byReason
                    ? VStack(2,
                        TextBlock(UiSafetyPolicy.Preview(group.Label, 62)).FontSize(12),
                        TextBlock(UiSafetyPolicy.Preview(group.Origin, 70))
                            .FontSize(10).Opacity(0.7))
                    : VStack(2, TextBlock(UiSafetyPolicy.Preview(group.Label, 62)).FontSize(12)))
                    .Width(210),
                TextBlock(group.Total.ToString()).Width(44).FontSize(12),
                TextBlock(group.Blocked.ToString()).Width(56).FontSize(12),
                TextBlock(group.Unknown.ToString()).Width(56).FontSize(12),
                TextBlock(group.Proposed.ToString()).Width(66).FontSize(12)
            ).Padding(3), () =>
            {
                if (byReason) InspectReason(group.Key);
                else InspectProvider(group);
            }).AutomationName(T(byReason ? "Filter by exact reader or authored reason " :
                    "Filter by exact declared provider ") + UiSafetyPolicy.Preview(group.Label, 100))
                .WithKey(byReason ? "reason:" + group.Key :
                    // Length prefixes avoid collisions when IDs or versions contain delimiters.
                    "provider:" + group.Key.Length + ":" + group.Key + ":" +
                    (group.ProviderVersion ?? "").Length + ":" + group.ProviderVersion);

        Element TriageColumn(string title, IReadOnlyList<BindingTriageGroup> groups, bool byReason)
        {
            Element content = VStack(4,
                TextBlock(T(title)).Bold().FontSize(14)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                stackTriage ? Empty() : HStack(8,
                    TextBlock(T(byReason ? "Reason code" : "Provider ID / version")).Bold().Width(210),
                    TextBlock(T("All")).Bold().Width(44),
                    TextBlock(T("Blocked")).Bold().Width(56),
                    TextBlock(T("Unknown")).Bold().Width(56),
                    TextBlock(T("Proposed")).Bold().Width(66)
                ),
                ForEach(groups.Take(BindingTriageProjection.MaxVisibleGroups), group =>
                    TriageGroup(group, byReason)),
                groups.Count > BindingTriageProjection.MaxVisibleGroups
                    ? TextBlock($"{groups.Count - BindingTriageProjection.MaxVisibleGroups} " +
                        T("more groups not shown; ") + T("use Matrix search for exact identities.")).FontSize(11)
                    : Empty()
            ).Padding(8);
            return stackTriage ? Border(content) :
                Border(ScrollView(content).Height(420)).Width(485);
        }

        if (mode == 3)
            return VStack(8,
                WorkspaceChrome.Header(T("Bindings & IP"), T("Importer-admitted passive captures"), false),
                ModePicker(),
                Component<BindingsPassiveCapturePanel, SessionPageProps>(
                    new(session, Props.Stale, Props.Revision))).OnSizeChanged((_, args) => UpdateViewport(args.NewSize.Width));

        if (mode == 2)
            return VStack(7,
                WorkspaceChrome.Header(T("Bindings & IP"), T("Accepted authoring diagnostics · no IP resolver"), false),
                ModePicker(),
                ArtifactPicker(),
                snapshot?.Availability != BindingMatrixAvailability.Inspected
                    ? WorkspaceChrome.Empty(snapshot?.Availability.ToString() ?? "NotRun",
                        UiSafetyPolicy.Preview(snapshot?.Detail ?? "No admitted bindings.", 250))
                    : VStack(7,
                        (stackTriage ? VStack(2,
                            TextBlock($"{T("Rows")} {triage.Total}").Bold(),
                            TextBlock($"{T("Blocked")} {triage.Blocked} · {T("Unknown")} {triage.Unknown} · " +
                                $"{T("Proposed")} {triage.Proposed}")
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                            TextBlock($"{T("Lock issues")} {triage.LockIssues} · {T("No provider ID")} {triage.MissingProviders}")
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                        ) : HStack(14,
                            TextBlock($"{T("Rows")} {triage.Total}").Bold(),
                            TextBlock($"{T("Blocked")} {triage.Blocked}"),
                            TextBlock($"{T("Unknown")} {triage.Unknown}"),
                            TextBlock($"{T("Proposed")} {triage.Proposed}"),
                            TextBlock($"{T("Lock issues")} {triage.LockIssues}"),
                            TextBlock($"{T("No provider ID")} {triage.MissingProviders}")
                        )).Padding(7),
                        stackTriage ? ScrollView(VStack(10,
                            TriageColumn("Reason codes · reader vs authoring", triage.Reasons, true),
                            TriageColumn("Declared provider / version · not qualified IP", triage.Providers, false)
                        )).Height(420) : HStack(10,
                            TriageColumn("Reason codes · reader vs authoring", triage.Reasons, true),
                            TriageColumn("Declared provider / version · not qualified IP", triage.Providers, false)
                        ),
                        TextBlock(T("Choose a group to open its exact matching rows in Contract Matrix. ") +
                            T("Counters are authoring/reader observations only, NOT independently verified constraints."))
                            .FontSize(11).Padding(7)
                    )
            ).OnSizeChanged((_, args) => UpdateViewport(args.NewSize.Width));

        if (mode == 1)
            return VStack(8,
                WorkspaceChrome.Header(T("Bindings & IP"), T("Accepted, read-only lock comparison"), false),
                ModePicker(),
                Compare()).OnSizeChanged((_, args) => UpdateViewport(args.NewSize.Width));

        if (snapshot is null || snapshot.Availability != BindingMatrixAvailability.Inspected)
        {
            StudioArtifactInspection[] accepted = session.Artifacts.Where(a =>
                a.Artifact.Kind == CircuitWeave.Studio.Contracts.StudioArtifactKind.HardwareBindings)
                .Take(16).ToArray();
            return VStack(8,
                WorkspaceChrome.Header(T("Bindings & IP"), T("Contract Matrix"), false),
                ModePicker(),
                ArtifactPicker(),
                WorkspaceChrome.Empty(snapshot?.Availability.ToString() ?? "NotRun",
                    UiSafetyPolicy.Preview(snapshot?.Detail ??
                        "Binding inspection has not completed.", 350)),
                TextBlock(T("Accepted manifest IDs · NOT qualified")).Bold().Padding(8),
                ForEach(accepted, artifact =>
                    HStack(10,
                        TextBlock(UiSafetyPolicy.Preview(artifact.Artifact.Id, 180)).Width(280),
                        TextBlock(artifact.HasDeclaredDigest
                            ? "Byte integrity observed · unqualified"
                            : "Unpinned · unqualified")
                    ).Padding(5).WithKey(artifact.Artifact.Id)),
                TextBlock(hasChoices
                    ? T("Choose an exact manifest/lock pair above, then Inspect pair. ") +
                        T("A/B Compare is a separate read-only operation.")
                    : T("No inspectable manifest/lock pair. Verify the accepted publication and pins."))
                    .FontSize(12),
                Button(T("Tool Center catalog (passive)"), () => Props.Navigate(WorkbenchView.Tools))
                    .AutomationName(T("Open read only Tool Center"))).OnSizeChanged((_, args) => UpdateViewport(args.NewSize.Width));
        }

        IReadOnlyList<BindingMatrixRow> rows = snapshot.Rows;
        int matches = matrixPage.MatchCount;
        int pages = matrixPage.PageCount;
        int currentPage = matrixPage.Index;
        IReadOnlyList<BindingMatrixRow> visible = matrixPage.Rows;
        BindingMatrixRow? selected = Props.Selected?.Resolve(snapshot, matrixRevision);

        void Choose(BindingMatrixRow row)
        {
            // Never mix a captured row with a newer revision; the root retains its live gate.
            if (Props.Stale || Props.ArtifactChoiceBusy ||
                !ReferenceEquals(Props.Session, session) ||
                !ReferenceEquals(Props.Matrix, snapshot) || Props.Revision != matrixRevision)
                return;
            Props.Select(new BindingRowSelection(new ArtifactDocumentIdentity(
                snapshot.ProjectId, matrixRevision, row.ManifestArtifactId,
                row.ManifestSha256), row.BindingId, LockArtifactId: snapshot.LockArtifactId,
                LockSha256: snapshot.LockSha256));
        }

        void Sort(string column)
        {
            if (sort == column) setDescending(!descending);
            else { setSort(column); setDescending(false); }
            setPage(0);
        }

        Element Cell(string value, int width) =>
            TextBlock(UiSafetyPolicy.Preview(value, dense ? 88 : 120))
                .Width(width).FontSize(dense ? 11 : 13);
        string CompactTiming(BindingMatrixRow row)
        {
            (string Latency, string InitiationInterval) timing = BindingMatrixLayoutProjection.DeclaredTiming(
                row.Entry.Hardware.LatencyCycles, row.Entry.Hardware.InitiationInterval);
            return timing.Latency + " / " + timing.InitiationInterval + " · protocol N/A";
        }
        Element WideTimingCell(BindingMatrixRow row)
        {
            (string Latency, string InitiationInterval) timing = BindingMatrixLayoutProjection.DeclaredTiming(
                row.Entry.Hardware.LatencyCycles, row.Entry.Hardware.InitiationInterval);
            // Separate lines keep both declared values visible in the narrow table column.
            return VStack(1, Cell("L " + timing.Latency, 107),
                Cell("II " + timing.InitiationInterval, 107), Cell("protocol N/A", 107));
        }
        Element Heading(string value, string key, int width) =>
            Button(value + (sort == key ? descending ? " ↓" : " ↑" : ""),
                () => Sort(key)).Width(width)
                .AutomationName(T("Sort bindings by ") + T(key));

        Element CompactRow(BindingMatrixRow row) =>
            Button(VStack(4,
                HStack(6,
                    TextBlock((selected?.BindingId == row.BindingId ? "● " : "") +
                        UiSafetyPolicy.Preview(row.Source, 90)).Bold().FontSize(12),
                    TextBlock(row.Resolution.ToString()).FontSize(11).Opacity(0.8)),
                TextBlock(T("Target · ") + UiSafetyPolicy.Preview(row.Target, 100)).FontSize(11),
                TextBlock(T("Provider · ") + UiSafetyPolicy.Preview(row.Provider, 100) +
                    T(" · width ") + UiSafetyPolicy.Preview(row.Width, 24)).FontSize(11),
                TextBlock(T("Clock / reset · ") + UiSafetyPolicy.Preview(row.ClockReset, 100)).FontSize(11),
                TextBlock(T("Latency / II · ") + UiSafetyPolicy.Preview(CompactTiming(row), 70) +
                    T(" · lock ") + UiSafetyPolicy.Preview(row.LockState, 70)).FontSize(11),
                TextBlock(T("Evidence · ") + UiSafetyPolicy.Preview(row.Qualification, 90) +
                    T(" · reason ") + UiSafetyPolicy.Preview(row.ReasonCode, 90)).FontSize(11)
            ).Padding(8), () => Choose(row))
                .AutomationName(T("Inspect exact binding ") +
                    UiSafetyPolicy.Preview(row.BindingId, 100) +
                    " · " + row.Resolution + " · " + row.ReasonCode)
                .WithKey(row.ManifestArtifactId + "|" + row.BindingId);

        string[] statuses =
            ["All", "Proposed", "Blocked", "Unknown", "Needs attention",
                "Reader issue", "Lock conflict", "Provider missing", "Unresolved", "Qualified"];
        string[] statusLabels = statuses.Select(T).ToArray();
        int statusIndex = Math.Max(0, Array.IndexOf(statuses, filter));

        return VStack(5,
            WorkspaceChrome.Header(T("Bindings & IP"), T("Contract Matrix · declared intent, not resolved IP"), false),
            ModePicker(),
            ArtifactPicker(),
            selected is not null && snapshot.CanonicalManifest is { } canonical && !Props.ArtifactChoiceBusy
                ? Component<BindingDraftEditor, BindingDraftProps>(new(selected, canonical))
                    .WithKey(snapshot.ManifestSha256 + ":" + snapshot.LockSha256 + ":" + selected.BindingId)
                : Empty(),
            TextBlock(T("Inspected authoring: ") +
                UiSafetyPolicy.Preview(snapshot.ManifestArtifactId, 85) + " · SHA " +
                UiSafetyPolicy.Preview(snapshot.ManifestSha256, 16) +
                " · lock " + UiSafetyPolicy.Preview(snapshot.LockArtifactId ?? "not published", 75) +
                " · never independently qualified").FontSize(11).Opacity(0.7),
            (compact ? VStack(7,
                TextBox(query, text =>
                {
                    setQuery(text.Length > BindingMatrixProjection.MaxQuery
                        ? text[..BindingMatrixProjection.MaxQuery] : text);
                    setPage(0);
                }, placeholderText: T("Exact ID / symbol / target"))
                    .AutomationName(T("Search exact binding identities")),
                TextBox(provider, text =>
                {
                    setProvider(text.Length > BindingMatrixProjection.MaxQuery
                        ? text[..BindingMatrixProjection.MaxQuery] : text);
                    setProviderExact(false);
                    setProviderVersion("");
                    setVersionExact(false);
                    setPage(0);
                }, placeholderText: T("Provider ID"))
                    .AutomationName(T("Filter binding provider IDs")),
                ComboBox(statusLabels, statusIndex, i =>
                {
                    setFilter(statuses[Math.Clamp(i, 0, statuses.Length - 1)]);
                    setPage(0);
                }).AutomationName(T("Filter binding resolution")),
                Button(T(dense ? "Comfortable rows" : "Compact rows"), () => setDense(!dense))
                    .AutomationName(T("Toggle contract matrix row density"))
            ) : HStack(7,
                TextBox(query, text =>
                {
                    setQuery(text.Length > BindingMatrixProjection.MaxQuery
                        ? text[..BindingMatrixProjection.MaxQuery] : text);
                    setPage(0);
                }, placeholderText: T("Exact ID / symbol / target"))
                    .Width(265).AutomationName(T("Search exact binding identities")),
                TextBox(provider, text =>
                {
                    setProvider(text.Length > BindingMatrixProjection.MaxQuery
                        ? text[..BindingMatrixProjection.MaxQuery] : text);
                    setProviderExact(false);
                    setProviderVersion("");
                    setVersionExact(false);
                    setPage(0);
                }, placeholderText: T("Provider ID"))
                    .Width(160).AutomationName(T("Filter binding provider IDs")),
                ComboBox(statusLabels, statusIndex, i =>
                {
                    setFilter(statuses[Math.Clamp(i, 0, statuses.Length - 1)]);
                    setPage(0);
                }).Width(160).AutomationName(T("Filter binding resolution")),
                Button(T(dense ? "Comfortable rows" : "Compact rows"), () => setDense(!dense))
                    .AutomationName(T("Toggle contract matrix row density"))
            )).Padding(5),
            reasonCode is { Length: > 0 } || providerExact || versionExact
                ? HStack(8,
                    TextBlock(reasonCode is { Length: > 0 }
                        ? "Reason " + UiSafetyPolicy.Preview(reasonCode, 80)
                        : "Exact declared provider " + UiSafetyPolicy.Preview(provider, 60) +
                            " / " + UiSafetyPolicy.Preview(providerVersion, 40)).FontSize(12),
                    Button(T("Clear group filter"), () =>
                    {
                        setReasonCode("");
                        setProvider("");
                        setProviderExact(false);
                        setProviderVersion("");
                        setVersionExact(false);
                        setFilter("All");
                        setPage(0);
                    }).AutomationName(T("Clear exact binding triage filter"))
                ) : Empty(),
            (compact ? VStack(6,
                TextBlock($"{matches} / {rows.Count} · {T(filter ?? "All")} · page {currentPage + 1}/{pages}").Bold(),
                TextBlock(UiSafetyPolicy.Preview(snapshot.Detail, 65)).FontSize(11),
                HStack(8,
                    Button(T("Sources (manual)"), () => Props.Navigate(WorkbenchView.Sources))
                        .AutomationName(T("Manual Sources navigation, not exact cross probe")),
                    Button(T("HWIR (manual)"), () => Props.Navigate(WorkbenchView.Hwir))
                        .AutomationName(T("Manual HWIR navigation, not exact cross probe")),
                    Button(T("Tool Center"), () => Props.Navigate(WorkbenchView.Tools))
                        .AutomationName(T("Open passive Tool Center")))) : HStack(12,
                TextBlock($"{matches} / {rows.Count} · {T(filter ?? "All")} · page {currentPage + 1}/{pages}").Bold(),
                TextBlock(UiSafetyPolicy.Preview(snapshot.Detail, 65)).FontSize(11),
                Button(T("Sources (manual)"), () => Props.Navigate(WorkbenchView.Sources))
                    .AutomationName(T("Manual Sources navigation, not exact cross probe")),
                Button(T("HWIR (manual)"), () => Props.Navigate(WorkbenchView.Hwir))
                    .AutomationName(T("Manual HWIR navigation, not exact cross probe")),
                Button(T("Tool Center"), () => Props.Navigate(WorkbenchView.Tools))
                    .AutomationName(T("Open passive Tool Center"))
            )).Padding(5),
            Border(ScrollView(VStack(2,
                compact ? ForEach(visible, CompactRow) : HStack(5,
                    Heading(T("Source"), "Source", 210),
                    Heading(T("Target"), "Target", 125),
                    Heading(T("Provider"), "Provider", 150),
                    Heading(T("Width"), "Width", 58),
                    Heading(T("Clock / reset"), "Clock", 130),
                    Heading(T("Latency / II"), "Latency", 107),
                    Heading(T("Lock"), "Lock", 90),
                    Heading(T("State"), "Resolution", 90),
                    TextBlock(T("Evidence")).Bold().Width(90)
                ).Padding(6),
                compact ? Empty() : ForEach(visible, row =>
                    Button(HStack(5,
                        Cell((selected?.BindingId == row.BindingId ? "● " : "") + row.Source, 210),
                        Cell(row.Target, 125),
                        Cell(row.Provider, 150),
                        Cell(row.Width, 58),
                        Cell(row.ClockReset, 130),
                        WideTimingCell(row),
                        Cell(row.LockState, 90),
                        Cell(T(row.Resolution.ToString()), 90),
                        Cell(row.Qualification, 90)
                    ).Padding(dense ? 2 : 6), () => Choose(row))
                        .AutomationName(T("Inspect exact binding ") +
                            UiSafetyPolicy.Preview(row.BindingId, 100) +
                            " · " + row.Resolution + " · " + row.ReasonCode)
                        .WithKey(row.ManifestArtifactId + "|" + row.BindingId)),
                visible.Count == 0
                    ? TextBlock(filter == "Qualified"
                        ? T("No independently qualified evidence admitted. Qualified is empty.")
                        : T("No contracts match this filter. Search exact IDs or clear filters.")).Padding(10)
                    : TextBlock(selected is null
                        ? "Select a row to open the shared Inspector: authoring pins, reader reason and full SHA."
                        : "Selected " + UiSafetyPolicy.Preview(selected.BindingId, 90) +
                            " · " + selected.ReasonCode + " · see Inspector.").FontSize(11).Padding(5)
            ).Padding(4)).Height(475)).Background(Theme.CardBackground),
            HStack(10,
                Button(T("Previous"), () => setPage(Math.Max(0, currentPage - 1)))
                    .IsEnabled(currentPage > 0).AutomationName(T("Previous contract matrix page")),
                Button(T("Next"), () => setPage(Math.Min(pages - 1, currentPage + 1)))
                    .IsEnabled(currentPage < pages - 1).AutomationName(T("Next contract matrix page")),
                TextBlock(T("35 rows/page · no resolver, verification or tool run")).FontSize(11),
                TextBlock(T("IP dependencies: NoData · producer-owned exact provider/edge IDs required"))
                    .FontSize(11)
            ).Padding(5)
        ).OnSizeChanged((_, args) => UpdateViewport(args.NewSize.Width));
    }
}
