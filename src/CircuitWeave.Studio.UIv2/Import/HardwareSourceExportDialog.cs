using System.Text.Json;
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.SourceExport;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.ToolProviders;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.UIv2.Import;

/// <summary>Passive project/source selection and draft export, with explicitly approved read roots.</summary>
internal static class HardwareSourceExportDialog
{
    private static int _active;
    private const string TargetReviewEvidenceNotice =
        "Provider-reported target values · estimate/measurement classification EvidenceUnavailable";

    internal static async Task<string> SaveRamWithRecoveryAsync(Func<Task<string>> save,
        Func<bool> current, CancellationToken token)
    {
        try { return await save(); }
        catch (BridgeRetentionException error) when (error.Status == BridgeRetentionStatus.CommitUnknown &&
            error.PendingSave is not null)
        {
            using PendingRamSave pending = error.PendingSave;
            if (token.IsCancellationRequested || !current()) throw;
            // The save has unwound. Only the original HB read capability survives.
            return await pending.ReconcileAsync(token);
        }
    }

    internal static string DescribeBridgeRetentionFailure(BridgeRetentionException error)
    {
        if (error.UncertainAdvance is not { } advance) return error.Message;
        string observed = advance.ObservedGeneration is { } generation && advance.ObservedLedgerSha256 is { } ledger
            ? $"Observed generation {generation} · ledger {ledger}" : "Observed revision unavailable";
        return $"{error.Message}\nProposed generation {advance.ProposedGeneration} · ledger {advance.ProposedLedgerSha256}\n{observed}";
    }

    internal static string FormatMeasurementComparison(
        RamTargetReviewV1 leftReview, RamTargetReviewV1 rightReview, string? contextPin)
    {
        System.Collections.Immutable.ImmutableArray<StudioRamTargetReviewMetricComparison> common = leftReview.Compare(rightReview, contextPin);
        SortedDictionary<string, string> rows = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (StudioRamTargetReviewMetricComparison metric in common)
            rows.Add(metric.Name, $"{metric.Left} / {metric.Right} {metric.Unit}");
        foreach (StudioRamTargetReviewMetric metric in leftReview.Measurements)
        {
            if (!rows.ContainsKey(metric.Name))
                rows.Add(metric.Name, $"{metric.Value} {metric.Unit} / EvidenceUnavailable");
        }
        foreach (StudioRamTargetReviewMetric metric in rightReview.Measurements)
        {
            if (!rows.ContainsKey(metric.Name))
                rows.Add(metric.Name, $"EvidenceUnavailable / {metric.Value} {metric.Unit}");
        }
        return TargetReviewEvidenceNotice + "\n" + string.Join("\n", rows.Select(row => $"{row.Key} · {row.Value}"));
    }

    internal static async Task InspectRamTargetAsync(Window owner, StudioRamTargetSubject subject, StudioRamCandidateReviewPin candidate,
        Func<bool> current, CancellationToken token,
        Func<Task<(StudioRamTargetSubject Subject, StudioRamCandidateReviewPin Pin)?>>? chooseComparison = null)
    {
        bool Current() => !token.IsCancellationRequested && current();
        XamlRoot root = ((FrameworkElement)owner.Content).XamlRoot;
        static string ReadPin(string text)
        {
            string value = text.Trim().ToLowerInvariant();
            if (value.Length != 64 || !value.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("A separate SHA-256 pin is required for each input.");
            return value;
        }
        async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
        {
            if (!Current()) return ContentDialogResult.None;
            using CancellationTokenRegistration hide = token.Register(() => owner.DispatcherQueue.TryEnqueue(() => dialog.Hide()));
            return await dialog.ShowAsync();
        }
        async Task<RamTargetReviewV1?> ReadAsync(StudioRamTargetSubject selected, StudioRamCandidateReviewPin pin)
        {
            if (!Current()) return null;
            FileOpenPicker picker = new FileOpenPicker(owner.AppWindow.Id);
            picker.FileTypeFilter.Add(".json");
            string? path = (await picker.PickSingleFileAsync())?.Path;
            if (path is null || !Current()) return null;
            TextBox reviewPin = new TextBox { Header = "Independent review SHA-256", MaxLength = 64 };
            TextBox constraintsPin = new TextBox { Header = "Independent target constraints SHA-256", MaxLength = 64 };
            ContentDialog input = new ContentDialog
            {
                XamlRoot = root, Title = "Inspect target review · " + selected.Physical.Selection,
                Content = new StackPanel { Spacing = 8, Children = { reviewPin, constraintsPin } },
                PrimaryButtonText = "Inspect", CloseButtonText = "Cancel"
            };
            if (await ShowAsync(input) != ContentDialogResult.Primary || !Current()) return null;
            string expected = ReadPin(reviewPin.Text);
            string constraints = ReadPin(constraintsPin.Text);
            byte[] bytes = await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(path, RamTargetReviewV1.MaximumBytes, token);
            if (!Current()) return null;
            RamTargetReviewV1 admitted = await Task.Run(() => RamTargetReviewV1.ReadForAdmittedCandidate(bytes, expected,
                selected, constraints, pin), token);
            if (!Current()) return null;
            if (admitted.MeasurementContextSha256 is not null)
            {
                if (await ShowAsync(new ContentDialog
                {
                    XamlRoot = root, Title = "Select measurement binding",
                    Content = "Select the separate Core v3 measurement binding for this review.",
                    PrimaryButtonText = "Select file", CloseButtonText = "Cancel"
                }) != ContentDialogResult.Primary || !Current()) return null;
                FileOpenPicker bindingPicker = new FileOpenPicker(owner.AppWindow.Id);
                bindingPicker.FileTypeFilter.Add(".json");
                string? bindingPath = (await bindingPicker.PickSingleFileAsync())?.Path;
                if (bindingPath is null || !Current()) return null;
                byte[] binding = await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(bindingPath,
                    RamTargetReviewV1.MaximumMeasurementBindingBytes, token);
                if (!Current()) return null;
                await Task.Run(() => admitted.VerifyMeasurementBinding(binding), token);
                if (!Current()) return null;
                if (await ShowAsync(new ContentDialog
                {
                    XamlRoot = root, Title = "Select target manifest",
                    Content = "Select the original target manifest for this review.",
                    PrimaryButtonText = "Select file", CloseButtonText = "Cancel"
                }) != ContentDialogResult.Primary || !Current()) return null;
                FileOpenPicker manifestPicker = new FileOpenPicker(owner.AppWindow.Id);
                manifestPicker.FileTypeFilter.Add(".json");
                string? manifestPath = (await manifestPicker.PickSingleFileAsync())?.Path;
                if (manifestPath is null || !Current()) return null;
                byte[] manifest = await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(
                    manifestPath, RamTargetReviewV1.MaximumBytes, token);
                if (!Current()) return null;
                await Task.Run(() => admitted.VerifyMeasurementManifest(manifest), token);
                if (!Current()) return null;
                if (await ShowAsync(new ContentDialog
                {
                    XamlRoot = root, Title = "Select measurement reports",
                    Content = "Select exactly the raw report files pinned by this review.",
                    PrimaryButtonText = "Select files", CloseButtonText = "Cancel"
                }) != ContentDialogResult.Primary || !Current()) return null;
                FileOpenPicker reportPicker = new FileOpenPicker(owner.AppWindow.Id);
                reportPicker.FileTypeFilter.Add("*");
                IReadOnlyList<PickFileResult>? reports = await reportPicker.PickMultipleFilesAsync();
                if (!Current() || reports is null || reports.Count == 0) return null;
                string[] reportPaths = reports.Select(file => file.Path).ToArray();
                await admitted.VerifyMeasurementArtifactsAsync(reportPaths, token);
            }
            return Current() ? admitted : null;
        }
        RamTargetReviewV1? review = await ReadAsync(subject, candidate);
        if (review is null || !Current()) return;
        string report = $"Diagnostic review · {review.Status} · Verification {review.Verification}\n" +
            $"Review {review.ReviewSha256}\nCompiler invocation {review.CompilerInvocation}\n" +
            $"Candidate {review.CandidateSha256}\nBinding {review.BindingSha256}\nManifest {review.ManifestSha256}\n" +
            $"Request {subject.RequestSha256}\nSnapshot {subject.SnapshotSha256}\nBIR {subject.Physical.BirSha256}\n" +
            $"Selection {subject.Physical.Selection}\nHWIR {subject.Physical.HwirSha256}\nRTL {subject.RtlSha256}\n" +
            $"Search constraints {subject.ConstraintsSha256}\nTarget constraints {review.TargetConstraintsSha256}\n" +
            $"Measurement context {review.MeasurementContextSha256 ?? "EvidenceUnavailable"}\nInvocation {review.InvocationSha256}\n" +
            $"Run {review.RunId} · {review.Producer} · {review.Target}\nTool {review.ToolSha256}\n" +
            TargetReviewEvidenceNotice + "\n" +
            string.Join("\n", review.Measurements.Select(m => $"{m.Name} · {m.Value} {m.Unit}")) +
            "\nArtifact SHA-256\n" + string.Join("\n", review.Artifacts);
        ContentDialog display = new ContentDialog
        {
            XamlRoot = root,
            Title = "RAM target review · diagnostic only",
            Content = new TextBox { Text = report, IsReadOnly = true, AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap, MaxHeight = 360 },
            PrimaryButtonText = chooseComparison is null ? "" : "Compare with saved candidate…",
            CloseButtonText = "Close"
        };
        if (await ShowAsync(display) != ContentDialogResult.Primary || !Current() || chooseComparison is null ||
            await chooseComparison() is not { } pair || !Current()) return;
        RamTargetReviewV1? other = await ReadAsync(pair.Subject, pair.Pin);
        if (other is null || !Current()) return;
        string? context = null;
        if (review.MeasurementContextSha256 is not null || other.MeasurementContextSha256 is not null)
        {
            TextBox pin = new TextBox { Header = "Independent common measurement context SHA-256", MaxLength = 64 };
            if (await ShowAsync(new ContentDialog
            {
                XamlRoot = root, Title = "Confirm common measurement context", Content = pin,
                PrimaryButtonText = "Compare", CloseButtonText = "Cancel"
            }) != ContentDialogResult.Primary || !Current()) return;
            context = ReadPin(pin.Text);
        }
        string comparison = $"{review.Subject.Physical.Selection} → {other.Subject.Physical.Selection}\n" +
            $"Target {review.Target} · producer {review.Producer}\n" +
            $"First review {review.ReviewSha256} · target constraints {review.TargetConstraintsSha256}\n" +
            $"Second review {other.ReviewSha256} · target constraints {other.TargetConstraintsSha256}\n" +
            (context is null ? "" : $"Measurement context {context}\n") +
            FormatMeasurementComparison(review, other, context);
        await ShowAsync(new ContentDialog
        {
            XamlRoot = root, Title = "Compare RAM observations · diagnostic only",
            Content = new TextBox { Text = comparison, IsReadOnly = true, AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap, MaxHeight = 360 },
            CloseButtonText = "Close"
        });
    }

    internal static async Task<StudioSavedRamVariant?> SelectRamTargetComparisonAsync(Window owner,
        IReadOnlyList<StudioSavedRamVariant> variants, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (variants.Count == 0) return null;
        ComboBox choices = new ComboBox { Header = "Saved RAM candidate", SelectedIndex = 0 };
        foreach (StudioSavedRamVariant variant in variants)
            choices.Items.Add(variant.Design.RamPhysicalPins!.Selection + " · " + variant.Design.Key.ManifestSha256);
        choices.SelectedIndex = 0;
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = ((FrameworkElement)owner.Content).XamlRoot, Title = "Compare target reviews",
            Content = choices, PrimaryButtonText = "Choose review", CloseButtonText = "Cancel"
        };
        using CancellationTokenRegistration hide = token.Register(() => owner.DispatcherQueue.TryEnqueue(() => dialog.Hide()));
        return await dialog.ShowAsync() == ContentDialogResult.Primary && !token.IsCancellationRequested &&
            choices.SelectedIndex >= 0 ? variants[choices.SelectedIndex] : null;
    }

    internal static async Task InspectMemoryMappingAsync(Window owner, StudioRamWritebackMemoryMapping mapping,
        string? sha256, CancellationToken token)
    {
        if (mapping.Rows.Count == 0 || token.IsCancellationRequested) return;
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = ((FrameworkElement)owner.Content).XamlRoot,
            Title = "RAM memory mapping",
            Content = MemoryMappingPanel(mapping, sha256),
            CloseButtonText = "Close"
        };
        using CancellationTokenRegistration hide = token.Register(() => owner.DispatcherQueue.TryEnqueue(() => dialog.Hide()));
        await dialog.ShowAsync();
    }

    private static StackPanel MemoryMappingPanel(StudioRamWritebackMemoryMapping mapping, string? sha256)
    {
        int index = 0;
        TextBox text = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 280 };
        Button previous = new Button { Content = "Previous" };
        Button next = new Button { Content = "Next" };
        TextBlock position = new TextBlock();
        static string Placement(StudioRamWritebackPlacement? p) => p is null ? "Unavailable" :
            $"{p.OperationId} · {p.ResourceId} · {p.PortId} · cycle {p.Cycle} · latency {p.LatencyCycles} · occupancy {p.OccupancyCycles} · interval {p.IssueIntervalCycles}";
        void Display()
        {
            StudioRamWritebackMemoryRow row = mapping.Rows[index];
            StudioRamWritebackSourceOrigin? source = row.SourceOrigin;
            text.Text = $"Instance {row.InstancePathId}\nLogical node {row.LogicalNodeId}\nBank {row.Bank} · phase {row.Phase} · order {row.Order}" +
                $"\nBacking {row.BackingId}\nMemory versions {row.InputVersion} → {row.OutputVersion?.ToString() ?? "read"}" +
                $"\nSource {(source is null ? "Unavailable" : $"{source.FileId} · start {source.SpanStart} · length {source.SpanLength} · {source.SourceSha256}")}" +
                $"\n{row.Disposition} {row.Reason}\nImage {Placement(row.Image)}\nCapture {Placement(row.Capture)}\nCommit {Placement(row.Commit)}";
            position.Text = $"{index + 1} / {mapping.Rows.Count}";
            previous.IsEnabled = index > 0;
            next.IsEnabled = index + 1 < mapping.Rows.Count;
        }
        previous.Click += (_, _) => { index--; Display(); };
        next.Click += (_, _) => { index++; Display(); };
        Display();
        return new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = $"{mapping.Scope} · {mapping.TimingUnit}\nSHA-256 {sha256}", TextWrapping = TextWrapping.Wrap },
                text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { previous, position, next } }
            }
        };
    }

    internal static async Task InspectPartialAsync(Window owner, IReadOnlyList<CSharpHlsPartialRamStage> stages,
        CancellationToken token, StudioRamWritebackStage? writeback = null)
    {
        if (stages.Count == 0 || token.IsCancellationRequested) return;
        StackPanel panel = new StackPanel { Spacing = 8 };
        foreach (CSharpHlsPartialRamStage stage in stages) panel.Children.Add(PartialStage(stage));
        if (writeback is { IsPartialHwir: true, MemoryMapping.Rows.Count: > 0, MemoryMappingSha256: { } sha256 })
            panel.Children.Add(new Expander
            {
                Header = "Memory mapping · partial HWIR",
                Content = MemoryMappingPanel(writeback.MemoryMapping, sha256)
            });
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = ((FrameworkElement)owner.Content).XamlRoot,
            Title = "Partial RAM stages · RTL publication unavailable",
            Content = new ScrollViewer { Content = panel, MaxHeight = 420 },
            CloseButtonText = "Close"
        };
        DispatcherQueue dispatcher = owner.DispatcherQueue;
        using CancellationTokenRegistration hide = token.Register(() => dispatcher.TryEnqueue(() => dialog.Hide()));
        await dialog.ShowAsync();
    }

    private static Expander PartialStage(CSharpHlsPartialRamStage stage)
    {
        Expander expander = new Expander { Header = $"Partial {stage.Stage} · {stage.ByteLength:N0} bytes · {stage.CheckpointSha256}" };
        expander.Expanding += (_, _) =>
        {
            if (expander.Content is not null) return;
            int page = 0;
            TextBox text = new TextBox { IsReadOnly = true, AcceptsReturn = true, MaxHeight = 240,
                TextWrapping = TextWrapping.Wrap };
            Button previous = new Button { Content = "Previous page" };
            Button next = new Button { Content = "Next page" };
            TextBlock position = new TextBlock();
            void Display()
            {
                text.Text = stage.ReadPage(page);
                position.Text = $"{page + 1} / {stage.PageCount}";
                previous.IsEnabled = page > 0;
                next.IsEnabled = page + 1 < stage.PageCount;
            }
            previous.Click += (_, _) => { page--; Display(); };
            next.Click += (_, _) => { page++; Display(); };
            Display();
            StackPanel controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { previous, position, next } };
            expander.Content = new StackPanel { Children = { text, controls } };
        };
        return expander;
    }

    internal static async Task<T> DispatchAsync<T>(Microsoft.UI.Dispatching.DispatcherQueue dispatcher,
        CancellationToken token, Func<Task<T>> callback, bool preserveCompletedResult = false)
    {
        token.ThrowIfCancellationRequested();
        if (dispatcher.HasThreadAccess) return await callback();
        TaskCompletionSource<T> delivery = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        // Cancellation may take ownership only before delivery starts. Once a
        // dialog owns the preview, drain it before the host disposes its stage.
        int started = 0;
        using CancellationTokenRegistration registration = token.Register(() =>
        {
            if (Interlocked.CompareExchange(ref started, 1, 0) == 0) delivery.TrySetCanceled(token);
        });
        if (!dispatcher.TryEnqueue(async () =>
        {
            if (Interlocked.CompareExchange(ref started, 1, 0) != 0) return;
            try
            {
                token.ThrowIfCancellationRequested();
                T result = await callback();
                if (!preserveCompletedResult) token.ThrowIfCancellationRequested();
                delivery.TrySetResult(result);
            }
            catch (OperationCanceledException ex) { delivery.TrySetCanceled(ex.CancellationToken); }
            catch (Exception ex) { delivery.TrySetException(ex); }
        }))
            throw new InvalidOperationException("Studio dispatcher unavailable.");
        return await delivery.Task.ConfigureAwait(false);
    }

    internal static async Task<StudioRamStructuralReport.Variant?> SelectStructuralVariantAsync(
        Window window, CSharpHlsProducerHost.RamExplorationRun run, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        System.Collections.Immutable.ImmutableArray<StudioRamStructuralReport.Variant> rows = run.Variants;
        System.Collections.Immutable.ImmutableArray<StudioRamVariantRowV1> verifiedRows = run.VerifiedComparison?.Rows ?? [];
        string[] baselineNames = run.ReportV3 is null
            ? rows.Select(row => row.Selection).ToArray()
            : verifiedRows.Select(row => row.Selection).ToArray();
        ComboBox baseline = new ComboBox { Header = "Compare declared structural metrics against",
            PlaceholderText = "Optional reference allocation", Visibility = baselineNames.Length > 1 || run.ReportV3 is not null && baselineNames.Length > 0 ? Visibility.Visible : Visibility.Collapsed };
        foreach (string? name in baselineNames) baseline.Items.Add(name);
        ComboBox choices = new ComboBox { Header = "Feasible selection for exact HWIR resume",
            PlaceholderText = "Select an allocation", Visibility = rows.IsEmpty ? Visibility.Collapsed : Visibility.Visible };
        foreach (StudioRamStructuralReport.Variant row in rows) choices.Items.Add(row.Selection + (run.Pareto.Selections.Contains(row.Selection) ? " · Pareto" : ""));
        ComboBox priority = new ComboBox { Header = "First comparison metric · manual selection only",
            Visibility = run.ReportV3 is null ? Visibility.Collapsed : Visibility.Visible };
        if (run.ReportV3 is { } structural)
        {
            foreach (string name in structural.Pareto.Objectives) priority.Items.Add(name);
            priority.SelectedIndex = 0;
        }
        TextBlock details = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
            Text = RamArchitecturePresentation.DescribeExploration(run) };
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
            Title = "Core structural exploration · " + run.SearchStatus,
            Content = new StackPanel { Spacing = 8, Children = {
                new ScrollViewer { Content = details, MaxHeight = 250 }, priority, baseline, choices } },
            PrimaryButtonText = rows.IsEmpty ? "" : "Review exact resume",
            IsPrimaryButtonEnabled = false, CloseButtonText = "Close"
        };
        string report = details.Text;
        void RefreshSelection()
        {
            dialog.IsPrimaryButtonEnabled = choices.SelectedIndex >= 0;
            if ((uint)choices.SelectedIndex >= (uint)rows.Length) return;
            string selection = rows[choices.SelectedIndex].Selection;
            StudioRamStructuralReport.Row metrics = run.StructuralRows.Single(row => row.Selection == selection);
            string comparison = "";
            if (run.ReportV3 is not null)
            {
                StudioRamVariantRowV1? selected = verifiedRows.FirstOrDefault(row => row.Selection == selection);
                if (selected is null)
                    comparison = "Checkpoint comparison unavailable · selected allocation is outside the verified prefix. " +
                        (run.ComparisonIncompleteReason ?? "No verified checkpoint comparison is available.") + "\n";
                else if ((uint)baseline.SelectedIndex < (uint)verifiedRows.Length &&
                    baselineNames[baseline.SelectedIndex] != selection)
                {
                    StudioRamVariantRowV1 reference = verifiedRows[baseline.SelectedIndex];
                    System.Collections.Immutable.ImmutableArray<StudioRamVariantMetricV1> left = selected.StructuralMetrics;
                    System.Collections.Immutable.ImmutableArray<StudioRamVariantMetricV1> right = reference.StructuralMetrics;
                    if (left.Length != right.Length || left.Where((metric, i) =>
                            metric.Name != right[i].Name || metric.Unit != right[i].Unit).Any())
                        comparison = "Checkpoint comparison unavailable · metric names or units differ.\n";
                    else
                        comparison = $"Selected minus {reference.Selection} · checkpoint-pinned declared structural metrics · physical measurements EvidenceUnavailable\n" +
                            string.Join(" · ", left.Select((metric, i) =>
                                $"{metric.Name} {((decimal)metric.Value - right[i].Value).ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture)} {metric.Unit}")) + "\n";
                }
            }
            else if ((uint)baseline.SelectedIndex < (uint)rows.Length && baseline.SelectedIndex != choices.SelectedIndex)
            {
                StudioRamStructuralReport.Row reference = run.StructuralRows.Single(row => row.Selection == rows[baseline.SelectedIndex].Selection);
                static string Delta(int a, int b) => ((long)a - b).ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture);
                comparison = $"Selected minus {reference.Selection} · structural only · target measurements NotRun\n" +
                    $"Maximum enabled edges {Delta(metrics.Timing.MaximumEnabledEdges, reference.Timing.MaximumEnabledEdges)} · " +
                    $"II ceiling {Delta(metrics.DeclaredInitiationIntervalCeilingEnabledEdges, reference.DeclaredInitiationIntervalCeilingEnabledEdges)}\n" +
                    $"HWIR nodes {Delta(metrics.HwirNodes, reference.HwirNodes)} · muxes {Delta(metrics.Muxes, reference.Muxes)} · " +
                    $"registers {Delta(metrics.Metrics.Registers, reference.Metrics.Registers)}\n";
            }
            string review = "";
            if (run.ReportV3 is { } admitted && priority.SelectedItem is string first)
            {
                CompilerExplorationIntent.RankedRam intent = CompilerExplorationIntent.RankedRam.ForReview(admitted, first);
                review = $"{intent.Describe(metrics)}\n{intent.UnavailableReason}\n";
            }
            if (run.VerifiedPortMappings.SingleOrDefault(mapping => mapping.SelectionId == selection) is { } mapping)
                review += RamArchitecturePresentation.DescribePortLineage(mapping);
            if (run.VerifiedStructuralIdentities.SingleOrDefault(row => row.Selection == selection) is { } identity)
                review += $"Memory port schedule {identity.ScheduleSha256 ?? "NotRun"} · RTL {identity.RtlSha256 ?? "NotRun"}\n";
            if (run.FoldedSearch?.Alternatives.SingleOrDefault(row => row.Selection == selection) is { } folded)
                review += RamArchitecturePresentation.DescribeFoldedAlternative(folded) + "\n";
            details.Text = $"Selected {selection} · exact HWIR {rows[choices.SelectedIndex].HwirSha256}\n" + review + comparison +
                $"Completion {metrics.Timing.MinimumEnabledEdges}–{metrics.Timing.MaximumEnabledEdges} enabled edges · II ceiling {metrics.DeclaredInitiationIntervalCeilingEnabledEdges}\n" +
                report;
        }
        choices.SelectionChanged += (_, _) => RefreshSelection();
        baseline.SelectionChanged += (_, _) => RefreshSelection();
        priority.SelectionChanged += (_, _) => RefreshSelection();
        DispatcherQueue dialogDispatcher = window.DispatcherQueue;
        using CancellationTokenRegistration hide = token.Register(() => dialogDispatcher.TryEnqueue(() => dialog.Hide()));
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || token.IsCancellationRequested ||
            (uint)choices.SelectedIndex >= (uint)rows.Length) return null;
        return rows[choices.SelectedIndex];
    }

    private static int? ParseBound(string text) => string.IsNullOrWhiteSpace(text) ? null :
        int.TryParse(text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value) && value > 0
            ? value : throw new InvalidDataException("Timing bounds must be positive integer enabled-edge counts.");

    private static int Count(string value) => int.TryParse(value.Trim(), System.Globalization.NumberStyles.None,
        System.Globalization.CultureInfo.InvariantCulture, out int result) ? result :
        throw new InvalidDataException("Expected nonnegative integer counts.");

    private static StudioRamBudget? ParseBudget(string limits)
    {
        if (string.IsNullOrWhiteSpace(limits)) return null;
        return limits.Split(',') is [var add, var mul] ? new(Count(add), Count(mul)) :
            throw new InvalidDataException("Enter both operator budgets, for example 4,2.");
    }

    private static StudioRamIntent ParseStructuralIntent(string policies, string limits, string edges, string ii)
    {
        StudioRamIntent intent = new StudioRamIntent(["dedicated", "add,mul", "mul3",
            .. policies.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)],
            ParseBudget(limits), ParseBound(edges), ParseBound(ii));
        intent.Validate();
        return intent;
    }

    private static (StudioRamSearch Search, StudioRamBudget? Budget) ParseSearch(string ranges, string limits)
    {
        StudioRamBudget? budget = ParseBudget(limits);
        if (ranges.Split(',') is not [var add, var mul] ||
            add.Split('-') is not [var a, var b] || mul.Split('-') is not [var m, var n])
            throw new InvalidDataException("Enter two capacity ranges, for example 1-2,1-2.");
        StudioRamSearch search = new StudioRamSearch(Count(a), Count(b), Count(m), Count(n), true);
        search.Validate(budget);
        return (search, budget);
    }

    internal static async Task<(bool Accepted, CSharpHlsStopStage? Stop, bool PublishReview)> SelectFoldedReplayAsync(
        Window window, StudioRamFoldedAlternativeV1 alternative, CancellationToken token, bool allowPublication = false)
    {
        token.ThrowIfCancellationRequested();
        RadioButtons routes = new RadioButtons { Header = "Selected RAM implementation" };
        routes.Items.Add("Resume the original HWIR for publication review");
        routes.Items.Add("Replay folded HWIR candidate");
        routes.Items.Add("Replay folded RTL candidate");
        if (allowPublication) routes.Items.Add("Publish folded RTL candidate with review identity");
        routes.SelectedIndex = 0;
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
            Title = "Choose exact RAM replay",
            Content = new StackPanel { Spacing = 8, Children = { routes, new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
                Text = RamArchitecturePresentation.DescribeFoldedAlternative(alternative) +
                    "\nFolded replay requires a separate execution approval. Publication requires explicit selection."
            } } },
            PrimaryButtonText = "Review selected route", CloseButtonText = "Cancel"
        };
        using CancellationTokenRegistration cancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => dialog.Hide()));
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || token.IsCancellationRequested)
            return (false, null, false);
        return (true, routes.SelectedIndex switch
        {
            1 => CSharpHlsStopStage.Hwir,
            2 => CSharpHlsStopStage.Rtl,
            _ => null
        }, routes.SelectedIndex == 3 && allowPublication);
    }

    internal static async Task<(bool Accepted, CSharpHlsStopStage? Stop, string? Certificate, string? Hwir, string? Format, string? Mapping)> SelectSavedWritebackAsync(
        Window window, bool dedicated, bool sharedHeaderFusion, string? previousCertificate, string? previousHwir, string? previousRtl,
        string? previousFormat, CancellationToken token, string? previousMappingSha256 = null,
        StudioRamFoldedAlternativeV1? reportedFolded = null)
    {
        token.ThrowIfCancellationRequested();
        RadioButtons routes = new RadioButtons { Header = dedicated ? "Saved dedicated RAM" : "Saved shared RAM" };
        routes.Items.Add("Standard RAM resume");
        if (dedicated)
        {
            routes.Items.Add("Certified full-BIR writeback v5 · HWIR candidate");
            routes.Items.Add("Certified full-BIR writeback v5 · RTL candidate");
            routes.Items.Add("Certified header-fusion writeback v6 · HWIR candidate");
            routes.Items.Add("Certified header-fusion writeback v6 · RTL candidate");
            routes.Items.Add("Certified memory mapping v7 · HWIR candidate");
            routes.Items.Add("Certified memory mapping v7 · RTL candidate");
        }
        else
        {
            routes.Items.Add("Certified shared writeback v3 · HWIR candidate");
            routes.Items.Add("Certified shared writeback v3 · RTL candidate");
            routes.Items.Add("Certified full-BIR writeback v4 · HWIR candidate");
            routes.Items.Add("Certified full-BIR writeback v4 · RTL candidate");
            if (sharedHeaderFusion)
            {
                routes.Items.Add("Certified shared header-fusion writeback v8 · HWIR candidate");
                routes.Items.Add("Certified shared header-fusion writeback v8 · RTL candidate");
                routes.Items.Add("Certified shared memory mapping v9 · HWIR candidate");
                routes.Items.Add("Certified shared memory mapping v9 · RTL candidate");
            }
        }
        routes.SelectedIndex = 0;
        TextBox certificate = new TextBox
        {
            Header = "Optional replay certificate SHA-256",
            PlaceholderText = "64 lowercase hexadecimal characters",
            MaxLength = 64,
            IsEnabled = false
        };
        TextBox hwir = new TextBox
        {
            Header = "Optional lowered HWIR SHA-256",
            PlaceholderText = "Requires a replay certificate",
            MaxLength = 64,
            IsEnabled = false
        };
        TextBox mapping = new TextBox
        {
            Header = "Optional replay mapping SHA-256 (v7/v9)",
            PlaceholderText = "Requires certificate and HWIR pins",
            MaxLength = 65,
            IsEnabled = false
        };
        CheckBox reuse = new CheckBox
        {
            Content = "Reuse previously observed writeback pins",
            Visibility = previousCertificate is null ? Visibility.Collapsed : Visibility.Visible,
            IsEnabled = false
        };
        TextBlock pins = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = previousCertificate is null ? Visibility.Collapsed : Visibility.Visible,
            Text = $"Previous {previousFormat} certificate {previousCertificate}\nHWIR {previousHwir}\nMapping {previousMappingSha256 ?? "Unavailable"}\nRTL {previousRtl ?? "NotRun"}"
        };
        string foldedFormat = dedicated ? "ram-writeback-v7" : "ram-writeback-v9";
        Button useReported = new Button
        {
            Content = "Use retained folded search pins for replay",
            Visibility = reportedFolded is null ? Visibility.Collapsed : Visibility.Visible,
            IsEnabled = false
        };
        TextBlock reportedPins = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
            Visibility = reportedFolded is null ? Visibility.Collapsed : Visibility.Visible,
            Text = reportedFolded is null ? "" : RamArchitecturePresentation.DescribeFoldedAlternative(reportedFolded)
        };
        TextBlock validation = new TextBlock { TextWrapping = TextWrapping.Wrap };
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
            Title = "Choose saved RAM route",
            Content = new ScrollViewer
            {
                Content = new StackPanel { Spacing = 8, Children = { routes, reuse, pins, reportedPins, useReported, certificate, hwir, mapping, validation } }
            },
            PrimaryButtonText = "Continue",
            CloseButtonText = "Cancel"
        };
        string? SelectedFormat() => routes.SelectedIndex switch
        {
            1 or 2 => dedicated ? "ram-writeback-v5" : "ram-writeback-v3",
            3 or 4 => dedicated ? "ram-writeback-v6" : "ram-writeback-v4",
            5 or 6 when dedicated => "ram-writeback-v7",
            5 or 6 when sharedHeaderFusion => "ram-writeback-v8",
            7 or 8 when sharedHeaderFusion => "ram-writeback-v9",
            _ => null
        };
        static bool Digest(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitLower);
        void Validate()
        {
            string? format = SelectedFormat();
            bool mappedRoute = format is "ram-writeback-v7" or "ram-writeback-v9";
            useReported.IsEnabled = reportedFolded is { Disposition: "CandidateOnly" } && format == foldedFormat;
            reuse.IsEnabled = format is not null && format == previousFormat && previousCertificate is not null &&
                (!mappedRoute || Digest(previousMappingSha256 ?? ""));
            if (!reuse.IsEnabled) reuse.IsChecked = false;
            certificate.IsEnabled = format is not null && reuse.IsChecked != true;
            hwir.IsEnabled = certificate.IsEnabled;
            mapping.Visibility = mappedRoute ? Visibility.Visible : Visibility.Collapsed;
            mapping.IsEnabled = mappedRoute && reuse.IsChecked != true;
            bool valid = !certificate.IsEnabled ||
                (certificate.Text.Length == 0 || Digest(certificate.Text)) &&
                (hwir.Text.Length == 0 || Digest(hwir.Text) && Digest(certificate.Text));
            if (format is "ram-writeback-v6" or "ram-writeback-v7" or "ram-writeback-v8" or "ram-writeback-v9")
            {
                string certPin = reuse.IsChecked == true ? previousCertificate ?? "" : certificate.Text;
                string hwirPin = reuse.IsChecked == true ? previousHwir ?? "" : hwir.Text;
                string mapPin = mappedRoute
                    ? (reuse.IsChecked == true ? previousMappingSha256 ?? "" : mapping.Text)
                    : "";
                valid = Digest(certPin) && Digest(hwirPin) &&
                    (!mappedRoute || Digest(mapPin)) ||
                    (routes.SelectedIndex is 3 or 5 or 7) && certPin.Length == 0 && hwirPin.Length == 0 && mapPin.Length == 0;
            }
            validation.Text = valid ? "" : mappedRoute
                ? "Replay requires lowercase certificate, HWIR, and mapping SHA-256 pins. HWIR discovery may leave all pins empty."
                : format is "ram-writeback-v6" or "ram-writeback-v8"
                ? "Enter both lowercase SHA-256 pins for replay. HWIR discovery may leave both empty."
                : "Use lowercase SHA-256 pins. A lowered HWIR pin requires a certificate pin.";
            dialog.IsPrimaryButtonEnabled = valid;
        }
        routes.SelectionChanged += (_, _) => Validate();
        reuse.Checked += (_, _) => Validate();
        reuse.Unchecked += (_, _) => Validate();
        certificate.TextChanged += (_, _) => Validate();
        hwir.TextChanged += (_, _) => Validate();
        mapping.TextChanged += (_, _) => Validate();
        useReported.Click += (_, _) =>
        {
            if (reportedFolded is not { Disposition: "CandidateOnly" } || SelectedFormat() != foldedFormat) return;
            reuse.IsChecked = false;
            certificate.Text = reportedFolded.CertificateSha256 ?? "";
            hwir.Text = reportedFolded.LoweredHwirSha256 ?? "";
            mapping.Text = reportedFolded.MappingSha256 ?? "";
            Validate();
        };
        Validate();
        using CancellationTokenRegistration cancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => dialog.Hide()));
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || token.IsCancellationRequested)
            return (false, null, null, null, null, null);
        CSharpHlsStopStage? stop = routes.SelectedIndex switch
        {
            1 or 3 or 5 or 7 => CSharpHlsStopStage.Hwir,
            2 or 4 or 6 or 8 => CSharpHlsStopStage.Rtl,
            _ => null
        };
        if (stop is null) return (true, null, null, null, null, null);
        if (reuse.IsChecked == true) return (true, stop, previousCertificate, previousHwir, SelectedFormat(),
            SelectedFormat() is "ram-writeback-v7" or "ram-writeback-v9" ? previousMappingSha256 : null);
        return (true, stop, certificate.Text.Length == 0 ? null : certificate.Text,
            hwir.Text.Length == 0 ? null : hwir.Text, SelectedFormat(),
            SelectedFormat() is "ram-writeback-v7" or "ram-writeback-v9" && mapping.Text.Length > 0 ? mapping.Text : null);
    }

    internal static async Task<(bool Accepted, string? Policy, StudioRamSearch? Search, StudioRamBudget? Budget, bool Exact, StudioRamIntent? Intent)> SelectRamResumePolicyAsync(
        Window window, string? currentPolicy, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        TextBox input = new TextBox
        {
            Header = "Physical allocation policy",
            Text = currentPolicy ?? "dedicated",
            MaxLength = 64,
            Description = "Use dedicated, add, mul, add,mul, mul3 or a concrete capacity such as add2,mul2."
        };
        RadioButtons routes = new RadioButtons { Header = "Implementation route" };
        routes.Items.Add("Resume saved HWIR exactly");
        routes.Items.Add("Allocate a fresh implementation for this BIR");
        routes.Items.Add("Explore structural variants · HWIR only");
        routes.SelectedIndex = 0;
        input.IsEnabled = false;
        TextBox ranges = new TextBox { Header = "ADD min-max, MUL min-max", Text = "1-2,1-2", MaxLength = 48, IsEnabled = false };
        TextBox limits = new TextBox { Header = "Optional HWIR ADD,MUL operator budgets", PlaceholderText = "4,2", MaxLength = 21, IsEnabled = false };
        routes.SelectionChanged += (_, _) =>
        {
            input.IsEnabled = routes.SelectedIndex == 1;
            ranges.IsEnabled = limits.IsEnabled = routes.SelectedIndex == 2;
        };
        CheckBox v3 = new CheckBox { Content = "Use structural v3", IsEnabled = false };
        TextBox channels = new TextBox { Header = "Additional policies separated by semicolons", Text = "add1,mul1", Visibility = Visibility.Collapsed };
        TextBox maxEdges = new TextBox { Header = "Maximum completion (enabled edges)", PlaceholderText = "Unbounded", MaxLength = 10, Visibility = Visibility.Collapsed };
        TextBox maxII = new TextBox { Header = "Maximum initiation interval (enabled edges)", PlaceholderText = "Unbounded", MaxLength = 10, Visibility = Visibility.Collapsed };
        TextBlock validation = new TextBlock { TextWrapping = TextWrapping.Wrap };
        routes.SelectionChanged += (_, _) =>
        {
            v3.IsEnabled = routes.SelectedIndex == 2;
            if (!v3.IsEnabled) v3.IsChecked = false;
        };
        v3.Checked += (_, _) => { channels.Visibility = maxEdges.Visibility = maxII.Visibility = Visibility.Visible; ranges.Visibility = Visibility.Collapsed; };
        v3.Unchecked += (_, _) => { channels.Visibility = maxEdges.Visibility = maxII.Visibility = Visibility.Collapsed; ranges.Visibility = Visibility.Visible; };
        StudioRamIntent ReadIntent() => ParseStructuralIntent(channels.Text, limits.Text, maxEdges.Text, maxII.Text);
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
            Title = "Choose a RAM implementation for this BIR",
            Content = new ScrollViewer { MaxHeight = 560, Content = new StackPanel { Spacing = 8, Children = { routes, input, v3, channels, ranges, limits, maxEdges, maxII, validation } } },
            PrimaryButtonText = "Review compilation",
            CloseButtonText = "Cancel"
        };
        void ValidateIntent()
        {
            try
            {
                if (routes.SelectedIndex == 2)
                {
                    if (v3.IsChecked == true) _ = ReadIntent();
                    else _ = ParseSearch(ranges.Text, limits.Text);
                }
                else if (routes.SelectedIndex == 1)
                {
                    string? policy = input.Text == "dedicated" ? null : input.Text;
                    if (StudioRamStagedPolicy.Parse(policy) is not null || !CSharpHlsRamAllocationReader.SupportsPhysicalPolicy(policy))
                        throw new InvalidDataException("Unsupported concrete RAM allocation policy.");
                }
                validation.Text = "";
                dialog.IsPrimaryButtonEnabled = true;
            }
            catch (InvalidDataException ex)
            {
                validation.Text = ex.Message;
                dialog.IsPrimaryButtonEnabled = false;
            }
        }
        foreach (TextBox? field in new[] { input, ranges, limits, channels, maxEdges, maxII })
            field.TextChanged += (_, _) => ValidateIntent();
        routes.SelectionChanged += (_, _) => ValidateIntent();
        v3.Checked += (_, _) => ValidateIntent();
        v3.Unchecked += (_, _) => ValidateIntent();
        ValidateIntent();
        DispatcherQueue dispatcher = window.DispatcherQueue;
        using CancellationTokenRegistration cancel = token.Register(() => dispatcher.TryEnqueue(() => dialog.Hide()));
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || token.IsCancellationRequested)
            return (false, null, null, null, false, null);
        if (routes.SelectedIndex == 0) return (true, currentPolicy, null, null, true, null);
        if (routes.SelectedIndex == 2)
        {
            if (v3.IsChecked == true)
            {
                return (true, null, null, null, false, ReadIntent());
            }
            (StudioRamSearch? search, StudioRamBudget? budget) = ParseSearch(ranges.Text, limits.Text);
            return (true, null, search, budget, false, null);
        }
        string? policy = input.Text == "dedicated" ? null : input.Text;
        if (StudioRamStagedPolicy.Parse(policy) is not null)
            throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                "Select a staged policy through structural v3 and approve exact HWIR resume for RTL publication.");
        if (!CSharpHlsRamAllocationReader.SupportsPhysicalPolicy(policy))
            throw new InvalidDataException("Unsupported concrete RAM allocation policy.");
        return (true, policy, null, null, false, null);
    }

    public static async Task ShowAsync(Window owner, Func<string?> acceptedPath, Func<string, CancellationToken, Task<bool>> openDraft,
        Func<string, string?, CancellationToken, Task<bool>> openCandidate,
        Func<PreparedScalarPublication, Func<CancellationToken, Task>?, CancellationToken, Task<bool>> openCSharpHls,
        string? sampleDirectory, CancellationToken ownerToken, Action reportCleanupUnconfirmed,
        OperationTicket producerTicket, long projectRevision, Func<bool> ownsPolicySelection,
        StudioCSharpHlsValidationMode? requestedMode = null, UiLanguage language = UiLanguage.English,
        Func<string, CSharpHlsScheduledPublication, CSharpHlsAuthenticatedCommitEvidence?, Func<CancellationToken, Task>?, CancellationToken, Task<bool>>? openScheduled = null,
        Func<string, CSharpHlsPackedRunPins, CSharpHlsAuthenticatedCommitEvidence?, Func<CancellationToken, Task>?, CancellationToken, Task<bool>>? openPacked = null,
        Action<CSharpHlsProducerHost.ObservedPin>? observeRejectedDelivery = null,
        UiEvidenceProfile requestedProfile = UiEvidenceProfile.Standard,
        Action<CSharpHlsBuildCoordinator.PolicyAttempt>? observePolicyRefusal = null,
        Action<StudioCSharpHlsBackendFailure>? observeBackendFailure = null,
        Func<string, StudioCSharpHlsValidationMode, string, CancellationToken, Task>? runLocalHost = null)
    {
        if (Interlocked.Exchange(ref _active, 1) != 0) return;
        try
        {
            if (owner.Content is not FrameworkElement root || root.XamlRoot is null) return;
            string? input = await PickInputAsync(owner);
            if (input is null || ownerToken.IsCancellationRequested) return;
            var selection = await ChooseRunPolicyAsync(root, requestedMode, requestedProfile, language, ownerToken);
            if (selection is not { } intent || ownerToken.IsCancellationRequested ||
                !ownsPolicySelection()) return;
            if (runLocalHost is not null && intent.Mode == StudioCSharpHlsValidationMode.Engineering &&
                intent.Profile is QualificationRunProfile.Standard or QualificationRunProfile.ExtendedLocal &&
                Path.GetExtension(input).Equals(".csproj", StringComparison.OrdinalIgnoreCase))
            {
                ContentDialog approval = new() { XamlRoot = root.XamlRoot,
                    Title = UiStrings.Label("Run Local Hardware Import", "Запустить локальный импорт", language),
                    Content = input, PrimaryButtonText = UiStrings.Label("Run", "Запустить", language),
                    CloseButtonText = UiStrings.Label("Cancel", "Отмена", language) };
                if (await approval.ShowAsync() == ContentDialogResult.Primary &&
                    !ownerToken.IsCancellationRequested && ownsPolicySelection())
                    await runLocalHost(input, intent.Mode.Value, intent.Profile.Value.ToString(), ownerToken);
                return;
            }
            CSharpHlsBuildCoordinator.PolicyAttempt attempt = CSharpHlsBuildCoordinator.PreparePolicyAttempt(
                intent.Mode, intent.Profile, producerTicket, projectRevision, ownerToken);
            if (attempt.Refusal is not null && ownsPolicySelection() && !ownerToken.IsCancellationRequested)
                observePolicyRefusal?.Invoke(attempt);
            await ShowWorkspaceAsync(owner, input, acceptedPath, openDraft, openCandidate,
                openCSharpHls, sampleDirectory, ownerToken, reportCleanupUnconfirmed, language,
                openScheduled, openPacked, observeRejectedDelivery, attempt, observeBackendFailure);
        }
        catch (Exception ex) when (ex is ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException)
        {
            reportCleanupUnconfirmed();
            throw;
        }
        catch (OperationCanceledException) when (ownerToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!ownerToken.IsCancellationRequested && owner.Content is FrameworkElement root && root.XamlRoot is not null)
            {
                ContentDialog error = new ContentDialog { XamlRoot = root.XamlRoot, Title = "Import unavailable", Content = ex.Message, CloseButtonText = "Close" };
                bool showing = true;
                DispatcherQueue ownerDispatcher = owner.DispatcherQueue;
                using CancellationTokenRegistration registration = ownerToken.Register(() => ownerDispatcher.TryEnqueue(() =>
                {
                    if (showing) error.Hide();
                }));
                try { await error.ShowAsync(); }
                finally { showing = false; }
            }
        }
        finally { Interlocked.Exchange(ref _active, 0); }
    }

    private static async Task<string?> PickInputAsync(Window owner)
    {
        FileOpenPicker picker = new FileOpenPicker(owner.AppWindow.Id);
        foreach (string extension in new[] { ".sln", ".slnx", ".csproj" }) picker.FileTypeFilter.Add(extension);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    private static async Task<(StudioCSharpHlsValidationMode? Mode, QualificationRunProfile? Profile)?>
        ChooseRunPolicyAsync(FrameworkElement owner, StudioCSharpHlsValidationMode? savedMode,
            UiEvidenceProfile savedProfile, UiLanguage language, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (savedMode is { } invalid && !Enum.IsDefined(invalid))
            return (savedMode, null);

        string T(string en, string ru) => UiStrings.Label(en, ru, language);
        StudioCSharpHlsValidationMode?[] modes = [null, StudioCSharpHlsValidationMode.Prototype,
            StudioCSharpHlsValidationMode.Engineering, StudioCSharpHlsValidationMode.Qualification];
        QualificationRunProfile?[] profiles = [null, QualificationRunProfile.Standard,
            QualificationRunProfile.ExtendedLocal, QualificationRunProfile.StrictIndependent];
        int defaultProfile = savedProfile == UiEvidenceProfile.ExtendedLocal ? 2 : 1;
        var mode = new ComboBox
        {
            Header = T("Run Mode", "Режим запуска"),
            ItemsSource = new[] { "LegacyStrict", "Prototype", "Engineering", "Qualification" },
            SelectedIndex = Array.IndexOf(modes, savedMode)
        };
        var profile = new ComboBox
        {
            Header = T("Evidence Profile", "Профиль свидетельств"),
            ItemsSource = new[] { T("Legacy request", "Прежний запрос"), "Standard", "Extended Local", "Strict Independent" },
            SelectedIndex = savedMode is null ? 0 : defaultProfile
        };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel { Spacing = 8, Children = { mode, profile, status } };
        var dialog = new ContentDialog
        {
            XamlRoot = owner.XamlRoot,
            Title = T("Run policy for this import", "Политика запуска для этого импорта"),
            Content = panel,
            PrimaryButtonText = T("Continue", "Продолжить"),
            CloseButtonText = T("Cancel", "Отмена")
        };
        void UpdateSelection()
        {
            int m = mode.SelectedIndex, p = profile.SelectedIndex;
            bool valid = m >= 0 && p >= 0 && ((m == 0) == (p == 0));
            dialog.IsPrimaryButtonEnabled = valid;
            status.Text = !valid
                ? T("Choose an explicit Run Mode with an Evidence Profile, or select LegacyStrict and Legacy request.",
                    "Выберите явный режим и профиль свидетельств либо LegacyStrict и прежний запрос.")
                : CSharpHlsBuildCoordinator.AssessPolicyRefusal(modes[m], profiles[p]) switch
                {
                    "InvalidPolicyRequest" => T("This combination will be refused. Strict Independent requires Engineering or Qualification.",
                        "Запрос будет отклонён. Для Strict Independent требуется Engineering или Qualification."),
                    "PolicyProviderUnavailable" => T("This request will be refused because the independent provider is unavailable.",
                        "Запрос будет отклонён: независимый провайдер недоступен."),
                    "AppliedRunAuthorityUnavailable" => T("This request will be refused because the applied-run/v2 Host route is unavailable.",
                        "Запрос будет отклонён: маршрут Host для applied-run/v2 недоступен."),
                    _ => T("This selection applies to this import.", "Выбор действует для этого импорта.")
                };
        }
        mode.SelectionChanged += (_, _) => UpdateSelection();
        profile.SelectionChanged += (_, _) => UpdateSelection();
        UpdateSelection();
        bool showing = true;
        using CancellationTokenRegistration registration = token.Register(() => owner.DispatcherQueue.TryEnqueue(() =>
        {
            if (showing) dialog.Hide();
        }));
        try
        {
            token.ThrowIfCancellationRequested();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || token.IsCancellationRequested)
                return null;
            int m = mode.SelectedIndex, p = profile.SelectedIndex;
            return m >= 0 && p >= 0 && ((m == 0) == (p == 0)) ? (modes[m], profiles[p]) : null;
        }
        finally { showing = false; }
    }

    private static async Task ShowWorkspaceAsync(Window owner, string input, Func<string?> acceptedPath, Func<string, CancellationToken, Task<bool>> openDraft,
        Func<string, string?, CancellationToken, Task<bool>> openCandidate,
        Func<PreparedScalarPublication, Func<CancellationToken, Task>?, CancellationToken, Task<bool>> openCSharpHls,
        string? sampleDirectory, CancellationToken ownerToken, Action reportCleanupUnconfirmed,
        UiLanguage language,
        Func<string, CSharpHlsScheduledPublication, CSharpHlsAuthenticatedCommitEvidence?, Func<CancellationToken, Task>?, CancellationToken, Task<bool>>? openScheduled,
        Func<string, CSharpHlsPackedRunPins, CSharpHlsAuthenticatedCommitEvidence?, Func<CancellationToken, Task>?, CancellationToken, Task<bool>>? openPacked,
        Action<CSharpHlsProducerHost.ObservedPin>? observeRejectedDelivery,
        CSharpHlsBuildCoordinator.PolicyAttempt attempt, Action<StudioCSharpHlsBackendFailure>? observeBackendFailure)
    {
        StudioCSharpHlsValidationMode? requestedMode = attempt.Mode;
        QualificationRunProfile? requestedProfile = attempt.Profile;
        Window window = new Window { Title = "C# source import — CircuitWeave Studio" };
        DispatcherQueue dispatcher = window.DispatcherQueue;
        AppWindow appWindow = window.AppWindow;
        window.AppWindow.Resize(new SizeInt32(1000, 800));
        string workspaceRoot = Path.GetDirectoryName(Path.GetFullPath(input))!;
        List<string> additionalRoots = new List<string>();
        HashSet<(string Project, string File)> selected = new HashSet<(string Project, string File)>();
        WorkspaceInventory? inventory = null;
        (InventoryProject Project, string? File)[] entries = [];
        ExportPlan? plan = null;
        string? destination = null;
        string? destinationError = null;
        bool busy = false, updating = false, closed = false, closing = false, closeAfterAction = false;
        bool allowClose = false;
        OwnedOperationGroup actions = new OwnedOperationGroup();
        ContentDialog? activeApproval = null;
        bool Retired() => closed || closing || ownerToken.IsCancellationRequested;
        CSharpHlsPublicationSession publicationSession = new CSharpHlsPublicationSession();
        CancellationTokenSource? bridgeCancellation = null;
        CancellationTokenSource? producerCancellation = null;
        int page = 0;
        const int PageSize = 80;
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(ownerToken);
        CancellationToken token = cancellation.Token;
        TaskCompletionSource<object?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> diagnosticLines = new List<string>();
        List<string> operationHistory = new List<string>();
        string? resultPath = null;
        string exportOutcome = "Export has not been attempted.";

        TextBlock inputText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        TextBlock scopeText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Choose a read scope and select Analyze. Nothing is built or executed." };
        TextBlock summary = new TextBlock { Text = "No files selected.", TextWrapping = TextWrapping.Wrap };
        TextBlock exportHint = new TextBlock { TextWrapping = TextWrapping.Wrap };
        ListView results = new ListView { MinHeight = 120, SelectionMode = ListViewSelectionMode.None, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(results, "Discovery diagnostics and export plan");
        ListView rows = new ListView { MinHeight = 160, SelectionMode = ListViewSelectionMode.None, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(rows, "Projects and C sharp source files");
        Button selectAll = new Button { Content = "Select all files" };
        Button clear = new Button { Content = "Clear selection" };
        Button previousPage = new Button { Content = "Previous" };
        Button nextPage = new Button { Content = "Next" };
        TextBlock pageText = new TextBlock();
        Button analyze = new Button { Content = "Analyze projects" };
        Button chooseRoot = new Button { Content = "Choose read root" };
        Button addRoot = new Button { Content = "Add read root" };
        Button chooseInput = new Button { Content = "Choose input" };
        Button chooseDestination = new Button { Content = "Export folder…" };
        Button prepare = new Button { Content = "Review draft plan" };
        Button export = new Button { Content = "Export draft", IsEnabled = false };
        Button exportAndRun = new Button { Content = "Export and run Intel 8080 ADD candidate", IsEnabled = false };
        Button cancelBridge = new Button { Content = "Cancel Bridge run", IsEnabled = false };
        // Freeze the requested route for this dialog; preference changes affect only a new dialog.
        // No independently selected capability scope/pins or passive observation are available here.
        // Do not discover tools or manufacture a matching scope to enable a route.
        StudioRunPolicyCapabilityAssessment producerRoute = RunPolicyPresentation.AssessImportProducer(
            requestedMode, DateTimeOffset.UtcNow);
        bool producerRouteAvailable = attempt.Refusal is null && RunPolicyPresentation.CanStartImportProducer(producerRoute);
        string producerRouteReason = RunPolicyPresentation.ImportProducerReason(producerRoute, language);
        if (attempt.Refusal is { } refusal)
        {
            producerRouteReason = $"CWHLS2010 · {refusal} · applied=None · attempt={attempt.AttemptId:N}" +
                $" · revision={attempt.ProjectRevision} · {producerRouteReason}";
        }
        bool coreHlsProfileFilesPresent = producerRouteAvailable && sampleDirectory is not null &&
            File.Exists(Path.Combine(sampleDirectory, "csharp-hls-producer.local.json")) &&
            File.Exists(Path.Combine(sampleDirectory, "external-tools.local.json"));
        Button runCoreHls = new Button { Content = "Compile from Core capture…", IsEnabled = coreHlsProfileFilesPresent };
        Button reopenProject = new() { Content = "Reopen pinned HB scalar project…", IsEnabled = false };
        TextBlock reopenReason = new() { TextWrapping = TextWrapping.Wrap };
        ComboBox coreTarget = new() { Header = "Core compilation target" };
        coreTarget.Items.Add("Publication");
        foreach (CSharpHlsStopStage stage in Enum.GetValues<CSharpHlsStopStage>())
            coreTarget.Items.Add(stage);
        coreTarget.SelectedIndex = 0;
        ComboBox execution = new ComboBox { Header = "Core execution intent" };
        execution.Items.Add("Use the approved request without an override");
        foreach (HlsExecutionModel model in RunPolicyPresentation.ExecutionModels) execution.Items.Add(model);
        execution.SelectedIndex = 0;
        TextBlock executionStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        CheckBox resumeCoreStage = new() { Content = "Resume from saved Schedule or checkpoint" };
        TextBlock scalarResumeStatus = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Button runRamRequest = new() { Content = "Run RAM architecture request…", IsEnabled = false };
        AutomationProperties.SetHelpText(runRamRequest, producerRouteReason);
        Button temporalRun = new() { Content = "Review temporal search…", IsEnabled = false };
        CheckBox compareForwarding = new() { Content = "Compare forwarding allocation" };
        CheckBox scalarV2 = new() { Content = "Scalar stage v2 · retain a checkpoint, including BIR" };
        CheckBox scalarMappingV3 = new() { Content = "Scalar mapping v3 · retain exact source and resource mapping" };
        CheckBox scalarMappingV4 = new() { Content = "Scalar mapping v4 · retain certified lane and actual resource" };
        CheckBox publishFixedBindings = new() { Content = "Include physical mapping in scheduled publication" };
        CheckBox scheduledFile = new() { Content = "Saved v2 file already includes a schedule · use constraints only" };
        CheckBox elastic = new() { Content = "Emit a GlobalStall wrapper · RTL stop only" };
        ComboBox elasticMode = new() { Header = "Elastic checkpoint", Items =
            { "v1 · inline RTL", "v2 · create", "v2 · replay selected run", "v2 · reopen .cw-stage…" }, SelectedIndex = 0 };
        TextBox wrapper = new() { Header = "Wrapper module", MaxLength = 128 };
        NumberBox outputStages = new() { Header = "Output stages (0–16)", Minimum = 0, Maximum = 16, Value = 0 };
        TextBlock coreStageActivity = new() { TextWrapping = TextWrapping.Wrap };
        TextBlock coreStageResult = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        TextBlock coreScheduleAssignments = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Button previousBindings = new() { Content = "Previous page" };
        Button nextBindings = new() { Content = "Next page" };
        StackPanel bindingPages = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        bindingPages.Children.Add(previousBindings);
        bindingPages.Children.Add(nextBindings);
        StackPanel bindingDetails = new StackPanel { Spacing = 6 };
        bindingDetails.Children.Add(bindingPages);
        ScrollViewer bindingScroll = new ScrollViewer { Content = coreScheduleAssignments, MaxHeight = 160 };
        bindingDetails.Children.Add(bindingScroll);
        Expander coreScheduleEvidence = new()
        {
            Header = "Schedule assignments and physical bindings",
            Visibility = Visibility.Collapsed,
            Content = bindingDetails
        };
        StackPanel completedStageDetails = new() { Spacing = 6 };
        ComboBox completedStageRuns = new() { Header = "Completed runs in this import session", HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(completedStageRuns, "Select completed Core compilation result");
        completedStageDetails.Children.Add(completedStageRuns);
        completedStageDetails.Children.Add(new TextBlock
        {
            Text = "Keeps up to four completed runs and 128 MiB of checkpoint data while this import is open. Select a result to inspect or save its checkpoint. Resume requires a new approved Core run.",
            TextWrapping = TextWrapping.Wrap
        });
        completedStageDetails.Children.Add(coreStageResult);
        completedStageDetails.Children.Add(coreScheduleEvidence);
        Expander completedStage = new()
        {
            Header = "Last completed stage",
            Visibility = Visibility.Collapsed,
            Content = new ScrollViewer { Content = completedStageDetails, MaxHeight = 240 }
        };
        Button saveCoreCheckpoint = new() { Content = "Save selected stage checkpoint…", IsEnabled = false };
        Button saveStageReport = new() { Content = "Save original v2 result…", IsEnabled = false };
        Button inspectLoops = new() { Content = "Inspect pinned ram-loop-v2…" };
        Button inspectModels = new() { Content = "Inspect pinned execution-models-v1…" };
        Button inspectReopened = new() { Content = "Inspect pinned Core reopened-stage receipt…" };
        Button saveResumeInput = new() { Content = "Export scalar resume selection for Host review…", IsEnabled = false };
        Button saveCoreSchedule = new() { Content = "Save selected Schedule…", IsEnabled = false };
        CSharpHlsStageObservation? lastCoreStage = null;
        const int bindingPageSize = 32;
        int bindingOffset = 0;
        previousBindings.Click += (_, _) => ShowBindingPage(bindingOffset - bindingPageSize);
        nextBindings.Click += (_, _) => ShowBindingPage(bindingOffset + bindingPageSize);

        void ShowBindingPage(int offset)
        {
            CSharpHlsScheduleEvidence? schedule = lastCoreStage?.ScheduleEvidence;
            IReadOnlyList<FixedOperationObservation>? operations = lastCoreStage?.FixedBindings?.Operations;
            int certificates = schedule?.Assignments.Count ?? 0;
            int total = certificates + (operations?.Count ?? 0);
            coreScheduleEvidence.Visibility = schedule is null && total == 0 ? Visibility.Collapsed : Visibility.Visible;
            bindingOffset = offset < 0 || offset >= total ? 0 : offset;
            int end = Math.Min(total, bindingOffset + bindingPageSize);
            previousBindings.IsEnabled = bindingOffset > 0;
            nextBindings.IsEnabled = end < total;
            bindingPages.Visibility = total > bindingPageSize ? Visibility.Visible : Visibility.Collapsed;
            List<string> rows = new List<string>(bindingPageSize + 2);
            if (schedule is not null) rows.Add("Problem SHA-256 " + schedule.ProblemSha256);
            if (total > 0) rows.Add($"Rows {bindingOffset + 1}–{end} of {total} · {certificates} assignments · {total - certificates} physical bindings");
            for (int index = bindingOffset; index < end; index++)
            {
                if (index < certificates)
                {
                    CSharpHlsScheduleAssignment assignment = schedule!.Assignments[index];
                    rows.Add($"{assignment.OperationId} · cycle {assignment.StartCycle}" +
                        (assignment.ResourceId is { } resource ? $" · {resource}[{assignment.ResourceInstance}]" : ""));
                    continue;
                }
                FixedOperationObservation op = operations![index - certificates];
                rows.Add($"{op.Id} · {op.LogicalValue} → {op.PhysicalNode} · {op.Resource}[{op.Instance}] · issue {op.Issue} · ready {op.Ready} · occupancy {op.Occupancy} · result latency {op.ResultLatency} · issue interval {op.IssueInterval}");
            }
            coreScheduleAssignments.Text = string.Join("\n", rows);
            bindingScroll.ChangeView(null, 0, null, true);
        }
        // Bounded dialog-local result history. These handles are observations, not
        // durable workspace entries or permission to reuse a result in another run.
        const int MaximumCompletedRuns = 4;
        const long MaximumCompletedCheckpointBytes = 128L * 1024 * 1024;
        bool selectingCompletedRun = false;
        CheckBox useSchedule = new() { Content = "Use retained schedule when publishing clocked RTL",
            IsEnabled = openScheduled is not null && coreHlsProfileFilesPresent };
        Button runCoreProjectHls = new Button { Content = "Capture project and build Core C# HLS…", IsEnabled = false };
        CSharpHlsBuildCoordinator.ProjectSnapshot projectSnapshot = new CSharpHlsBuildCoordinator.ProjectSnapshot();
        TextBlock retentionNotice = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
            Visibility = Visibility.Collapsed };
        CheckBox reuseCapture = new() { Content = "Reuse frozen inputs for another root or architecture (ignore disk changes)",
            IsEnabled = false };
        Button releaseCapture = new() { Content = "Release frozen project and live lease", IsEnabled = false };
        CheckBox keepSnapshot = new() { Content = "Keep import open to compile another root" };
        Button cancelCoreHls = new Button { Content = "Cancel Core run", IsEnabled = false };
        Button stopRamSearch = new Button { Content = "Stop RAM search and show progress", IsEnabled = false };
        CancellationTokenSource? ramSearchStop = null;
        TextBlock coreHlsAvailability = new TextBlock { TextWrapping = TextWrapping.Wrap };
        TextBlock coreProjectCaptureAvailability = new TextBlock { TextWrapping = TextWrapping.Wrap };
        bool coreProjectCaptureAvailable = false;
        string coreProjectCaptureUnavailableReason = "Project capture unavailable: local Core host profile must use schema v3 and pin the Linux SDK/MSBuild/reference-pack runtime. The wizard will not use an ambient SDK.";
        Button copyDiagnostics = new Button { Content = "Copy diagnostics" };
        Button copyResult = new Button { Content = "Copy result path", IsEnabled = false };
        Button openResult = new Button { Content = "Open export folder", IsEnabled = false };
        Button close = new Button { Content = "Close" };
        TextBlock resultText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        TextBlock destinationText = new TextBlock { Text = "Export folder: not selected", TextWrapping = TextWrapping.Wrap };
        Button[] buttons = new[] { selectAll, clear, previousPage, nextPage, analyze, chooseRoot, addRoot, chooseInput, chooseDestination, prepare, export, exportAndRun, runCoreHls, runCoreProjectHls };
        Dictionary<string, CheckBox> projectChecks = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
        Dictionary<(string Project, string File), CheckBox> fileChecks = new Dictionary<(string Project, string File), CheckBox>();

        foreach (Button producerButton in new[] { exportAndRun, runCoreHls, runCoreProjectHls })
            AutomationProperties.SetHelpText(producerButton, producerRouteReason);

        void UpdateExportState()
        {
            export.IsEnabled = !busy && plan is not null && destination is not null && destinationError is null;
            exportAndRun.IsEnabled = producerRouteAvailable && export.IsEnabled && plan is not null && PassiveSourceExport.InspectIntel8080Add(plan).Eligible;
            cancelBridge.IsEnabled = busy && bridgeCancellation is { IsCancellationRequested: false } && !closing;
            cancelCoreHls.IsEnabled = busy && producerCancellation is { IsCancellationRequested: false } && !closing;
            execution.IsEnabled = !busy;
            bool useRequest = execution.SelectedIndex == 0;
            executionStatus.Text = execution.SelectedItem is HlsExecutionModel model
                ? new CompilerExplorationIntent.Execution(model).UnavailableReason
                : "Core determines the applied execution model independently of validation mode.";
            releaseCapture.IsEnabled = !busy && projectSnapshot.CaptureSha256 is not null;
            runCoreHls.IsEnabled = useRequest && producerRouteAvailable && !busy && coreHlsProfileFilesPresent;
            runRamRequest.IsEnabled = useRequest && producerRouteAvailable && !busy && coreHlsProfileFilesPresent;
            temporalRun.IsEnabled = runRamRequest.IsEnabled;
            runCoreProjectHls.IsEnabled = useRequest && producerRouteAvailable && !busy && coreProjectCaptureAvailable;
            reuseCapture.IsEnabled = runCoreProjectHls.IsEnabled && projectSnapshot.CaptureSha256 is not null;
            keepSnapshot.IsEnabled = !busy;
            coreTarget.IsEnabled = !busy && coreHlsProfileFilesPresent;
            CSharpHlsStopStage? stage = coreTarget.SelectedItem as CSharpHlsStopStage?;
            bool scalarPublication = stage is null && useSchedule.IsChecked != true && resumeCoreStage.IsChecked != true;
            reopenProject.IsEnabled = runCoreHls.IsEnabled && scalarPublication && CSharpHlsProducerHost.ReopenDescription is not null;
            reopenReason.Text = CSharpHlsProducerHost.ReopenDescription is null
                ? $"HB reopen blocked · {CSharpHlsProducerHost.BridgeStatus} · deployment must supply approved project pins and a live input lease."
                : !scalarPublication ? "HB reopen requires Publication without a schedule or stage checkpoint."
                : "Reopen checks the current selection and inputs. It cannot establish fresh Csc evidence.";
            resumeCoreStage.IsEnabled = !busy && coreHlsProfileFilesPresent &&
                (stage is not null && scalarV2.IsChecked == true ||
                 stage is CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl ||
                 stage is null && openScheduled is not null);
            scheduledFile.IsEnabled = resumeCoreStage.IsEnabled && resumeCoreStage.IsChecked == true &&
                (scalarV2.IsChecked == true || elastic.IsChecked == true);
            resumeCoreStage.Content = stage is null
                ? "Publish from a saved stage checkpoint"
                : "Resume from saved Schedule or checkpoint";
            ScalarResumeRoute resumeRoute = CSharpHlsProducerHost.ScalarResumeRoute;
            scalarResumeStatus.Text = $"HardwareBridge scalar resume · {resumeRoute.State}\n{resumeRoute.Reason}\n" +
                $"Transition · {CSharpHlsProducerHost.TransitionStageStatus}\n" +
                "Explicit checkpoint and Schedule resume are available for compatible inputs.";
            compareForwarding.IsEnabled = !busy && coreHlsProfileFilesPresent &&
                resumeCoreStage.IsChecked != true && stage is CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl;
            if (stage != CSharpHlsStopStage.Rtl && elastic.IsChecked == true) elastic.IsChecked = false;
            elastic.IsEnabled = !busy && coreHlsProfileFilesPresent && stage == CSharpHlsStopStage.Rtl;
            elasticMode.Visibility = elastic.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            elasticMode.IsEnabled = elastic.IsEnabled;
            scalarV2.IsEnabled = !busy && coreHlsProfileFilesPresent && stage is not null && elastic.IsChecked != true;
            bool mappingAvailable = scalarV2.IsChecked == true && elastic.IsChecked != true &&
                stage is CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl;
            if (!mappingAvailable && scalarMappingV3.IsChecked == true) scalarMappingV3.IsChecked = false;
            if (!mappingAvailable && scalarMappingV4.IsChecked == true) scalarMappingV4.IsChecked = false;
            scalarMappingV3.IsEnabled = !busy && coreHlsProfileFilesPresent && mappingAvailable;
            scalarMappingV4.IsEnabled = !busy && coreHlsProfileFilesPresent && mappingAvailable;
            bool publishMappingAvailable = stage is null && openScheduled is not null &&
                (useSchedule.IsChecked == true || resumeCoreStage.IsChecked == true) && requestedMode is null;
            if (!publishMappingAvailable && publishFixedBindings.IsChecked == true) publishFixedBindings.IsChecked = false;
            publishFixedBindings.IsEnabled = !busy && coreHlsProfileFilesPresent && publishMappingAvailable;
            if (scalarMappingV3.IsChecked == true || scalarMappingV4.IsChecked == true)
            {
                compareForwarding.IsChecked = false;
                compareForwarding.IsEnabled = false;
            }
            wrapper.Visibility = outputStages.Visibility = elastic.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            wrapper.IsEnabled = outputStages.IsEnabled = elastic.IsEnabled;
            saveCoreCheckpoint.IsEnabled = !busy && lastCoreStage is { CheckpointBytes: not null, CheckpointSha256: not null };
            saveStageReport.IsEnabled = !busy && lastCoreStage is { ProducerReport.IsEmpty: false };
            inspectLoops.IsEnabled = inspectModels.IsEnabled = inspectReopened.IsEnabled = !busy;
            saveResumeInput.IsEnabled = !busy && requestedMode is null &&
                stage is CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl &&
                lastCoreStage is { Elastic: null, MemoryBirCheckpointSha256: null, StageKeys.Count: >= 2,
                    ScheduleInputSha256.Length: 64 };
            saveCoreSchedule.IsEnabled = !busy && lastCoreStage?.StoredSchedule is not null;
            useSchedule.IsEnabled = stage is null && resumeCoreStage.IsChecked != true &&
                !busy && openScheduled is not null && coreHlsProfileFilesPresent;
            coreHlsAvailability.Text = !producerRouteAvailable ? producerRouteReason : coreHlsProfileFilesPresent
                ? "Core HLS host profiles found. Runtime pins and isolation are validated before one-use approval."
                : "Core producer unavailable: machine-local Core host profile or external-tool sandbox profile is missing.";
            coreProjectCaptureAvailability.Text = !producerRouteAvailable ? producerRouteReason : coreProjectCaptureAvailable
                ? "Evaluated project capture is available through the separately hash-pinned Linux SDK/MSBuild and reference-pack runtime."
                : coreProjectCaptureUnavailableReason;
            exportHint.Text = busy ? "Working…" : destinationError is not null ? destinationError : selected.Count == 0
                ? "Select one or more source files, then review the draft plan."
                : plan is null ? "Next: select Review draft plan to inspect dependencies and files."
                : destination is null ? "Next: choose an export folder outside the approved read roots."
                : "Review the plan below, then select Export draft.";
        }
        void ValidateDestination()
        {
            destinationError = null;
            if (destination is not null)
            {
                try
                {
                    PassiveSourceExport.ValidateDestination(new WorkspaceScope(workspaceRoot, additionalRoots), destination, acceptedPath());
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    destinationError = "Export folder unavailable: " + ex.Message + " Choose a folder outside all approved read roots and publications.";
                }
            }
            UpdateExportState();
        }

        void RefreshScope()
        {
            inputText.Text = "Input: " + input;
            scopeText.Text = "Read root to approve: " + workspaceRoot +
                (additionalRoots.Count == 0 ? "" : "\nAdditional read roots: " + string.Join("; ", additionalRoots));
        }
        void SetBusy(bool value)
        {
            busy = value || closing;
            value = busy;
            foreach (Button? button in buttons) button.IsEnabled = !value;
            rows.IsEnabled = !value;
            UpdateExportState();
        }
        void InvalidatePlan()
        {
            plan = null;
            resultPath = null; resultText.Text = ""; copyResult.IsEnabled = false; openResult.IsEnabled = false;
            exportOutcome = "Export has not been attempted for the current selection.";
            summary.Text = $"Selected source files: {selected.Count}. Required dependencies may add files to the export.";
            UpdateExportState();
        }
        void UpdateProjectChecks()
        {
            updating = true;
            foreach ((string? project, CheckBox? check) in projectChecks)
            {
                System.Collections.Immutable.ImmutableArray<string> files = inventory?.Projects.First(p => StringComparer.OrdinalIgnoreCase.Equals(p.Path, project)).SourceFiles ?? [];
                int count = files.Count(f => selected.Contains((project, f)));
                check.IsChecked = files.Length == 0 || count == 0 ? false : count == files.Length ? true : null;
            }
            updating = false;
        }
        void Populate(bool changed = true)
        {
            updating = true;
            rows.Items.Clear(); projectChecks.Clear(); fileChecks.Clear();
            int pages = Math.Max(1, (entries.Length + PageSize - 1) / PageSize);
            page = Math.Clamp(page, 0, pages - 1);
            pageText.Text = $"Page {page + 1} / {pages}";
            foreach ((InventoryProject Project, string? File) entry in entries.Skip(page * PageSize).Take(PageSize))
            {
                InventoryProject project = entry.Project;
                if (entry.File is null)
                {
                    TextBlock projectLabel = new TextBlock { Text = Path.GetFileName(project.Path), TextWrapping = TextWrapping.Wrap };
                    CheckBox projectCheck = new CheckBox { Content = projectLabel, IsThreeState = true, HorizontalAlignment = HorizontalAlignment.Stretch };
                ToolTipService.SetToolTip(projectCheck, project.Path);
                AutomationProperties.SetName(projectCheck, "Select project " + project.Path);
                projectChecks[project.Path] = projectCheck;
                rows.Items.Add(projectCheck);
                projectCheck.Click += (_, _) =>
                {
                    if (updating || busy) return;
                    bool on = projectCheck.IsChecked == true;
                    foreach (string sourceFile in project.SourceFiles)
                    { (string Path, string sourceFile) projectKey = (project.Path, sourceFile); if (on) selected.Add(projectKey); else selected.Remove(projectKey); }
                    Populate();
                };
                continue;
                }
                string file = entry.File;
                (string Path, string file) key = (project.Path, file);
                TextBlock fileLabel = new TextBlock { Text = Path.GetRelativePath(Path.GetDirectoryName(project.Path)!, file), TextWrapping = TextWrapping.Wrap };
                CheckBox fileCheck = new CheckBox { Content = fileLabel, Margin = new Thickness(20, 0, 0, 0), IsChecked = selected.Contains(key), HorizontalAlignment = HorizontalAlignment.Stretch };
                    ToolTipService.SetToolTip(fileCheck, file);
                    AutomationProperties.SetName(fileCheck, "Select source file " + file);
                    fileChecks[key] = fileCheck;
                    fileCheck.Checked += (_, _) => { if (updating || busy) return; selected.Add(key); InvalidatePlan(); UpdateProjectChecks(); };
                    fileCheck.Unchecked += (_, _) => { if (updating || busy) return; selected.Remove(key); InvalidatePlan(); UpdateProjectChecks(); };
                    rows.Items.Add(fileCheck);
            }
            updating = false; UpdateProjectChecks(); if (changed) InvalidatePlan();
        }
        void InvalidateInventory()
        {
            inventory = null; entries = []; page = 0; selected.Clear(); rows.Items.Clear(); results.Items.Clear(); diagnosticLines.Clear();
            projectChecks.Clear(); fileChecks.Clear(); InvalidatePlan();
        }
        void ShowIssues(IEnumerable<InventoryIssue> issues)
        {
            results.Items.Clear();
            diagnosticLines.Clear();
            foreach (InventoryIssue issue in issues)
                diagnosticLines.Add($"{issue.Code}: {issue.Message}\n{issue.ReferringProject} → {issue.OriginalReference}\n{issue.ResolvedPath}");
            foreach (string line in diagnosticLines.Take(200))
                results.Items.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
            if (diagnosticLines.Count > 200) results.Items.Add("Further diagnostics omitted from this view; Copy diagnostics includes all entries.");
        }
        void ShowError(Exception ex)
        {
            if (ex is CSharpHlsBackendException failedRun && !Retired())
                observeBackendFailure?.Invoke(failedRun.Failure);
            results.Items.Clear();
            if (ex is StudioRunPolicyRouteRefusedException preflight)
            {
                string detail = preflight.Message;
                diagnosticLines.Add(detail);
                results.Items.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
                status.Text = "C# HLS policy preflight refused.";
                return;
            }
            if (ex is BridgeRetentionException bridgeError &&
                (bridgeError.Status == BridgeRetentionStatus.CommitUnknown || bridgeError.UncertainAdvance is not null))
            {
                string details = DescribeBridgeRetentionFailure(bridgeError);
                diagnosticLines.Add(details);
                results.Items.Add(new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
                status.Text = "HardwareBridge revision needs review. The previous workspace remains open.";
                return;
            }
            if (ex is CSharpHlsHostException hostError)
            {
                if (hostError.PartialRamSearch is { } prefix)
                {
                    string detail = RamArchitecturePresentation.DescribeInterruptedPrefix(prefix);
                    diagnosticLines.Add(detail);
                    results.Items.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
                    status.Text = "RAM search interrupted. The previous workspace remains open.";
                    return;
                }
                if (hostError.Kind == CSharpHlsHostFailure.CommitUnknown)
                {
                    diagnosticLines.Add(hostError.Message);
                    results.Items.Add(new TextBlock { Text = hostError.Message,
                        TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
                    status.Text = "Core publication needs review. The previous workspace remains open.";
                    if (hostError.UnconfirmedApprovalNonce is { } nonce && publicationSession.HoldsAttempt(nonce))
                    {
                        status.Text += " Original staging held for review.";
                        Button inspect = new Button { Content = "Read original publication pointer once" };
                        inspect.Click += (_, _) => _ = RunActionAsync(async () =>
                        {
                            inspect.IsEnabled = false;
                            CSharpHlsPublicationSession.Observation? observed = await publicationSession.ObserveOnceAsync(nonce, token);
                            if (Retired() || observed is null || !publicationSession.HoldsAttempt(nonce)) return;
                            string attempt = observed.PublicationAttemptId is { } id ? $"Attempt {id:N}\n" : string.Empty;
                            if (observed.PublicationAttemptId is not null && observed.ProposalSha256 is not null &&
                                observed.AuthenticatedCommit is null)
                                attempt += $"Expected predecessor {observed.PredecessorManifestSha256 ?? "absent"}\n";
                            string authenticated = observed.AuthenticatedCommit is { } committed
                                ? $"\nAuthenticated Core committed response {committed.ResponseSha256}\nManifest {committed.ManifestSha256}" +
                                  $"\nProcess exit {committed.ProcessExitCode}, truncated={committed.OutputTruncated}"
                                : "\nCommit unconfirmed.";
                            if (observed.AuthenticatedCommit?.PublicationClaimAttemptId is { } claim)
                                authenticated += $"\nAuthenticated claim {claim:N}";
                            string detail = attempt + $"Request {observed.RequestSha256}\nProposed {observed.ProposalSha256 ?? "unavailable"}" +
                                $"\nCurrent {observed.CurrentSha256 ?? observed.State.ToString()}" + authenticated + "\nNo publication admitted.";
                            diagnosticLines.Add(detail);
                            results.Items.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
                        });
                        results.Items.Add(inspect);
                    }
                    return;
                }
                if (hostError.PartialScalarHwir is { } partial)
                {
                    results.Items.Add(new TextBlock { Text = "BackendFailed · PartialHwir · publication and verification NotRun" });
                    Button save = new Button { Content = $"Save partial HWIR checkpoint · {partial.Sha256}" };
                    save.Click += (_, _) => _ = RunActionAsync(() => SaveCoreStageFileAsync(partial.Sha256 + ".cw-stage", partial.Bytes));
                    results.Items.Add(save);
                }
                string? label = hostError.Kind switch
                {
                    CSharpHlsHostFailure.DiagnosticOnly => "CWHLS3010 · Capture review only",
                    CSharpHlsHostFailure.GeneratorRouteRefused => "CWHLS4001 · Generator route refused",
                    CSharpHlsHostFailure.Cancelled => "Core operation cancelled",
                    // Detail within an already typed refusal. This text never selects a route.
                    CSharpHlsHostFailure.CaptureBindingRefused when
                        hostError.Message.Contains("sdkClosureComplete=false", StringComparison.Ordinal) =>
                        "CWHLS3011 · Incomplete SDK/import closure",
                    CSharpHlsHostFailure.CaptureBindingRefused => "CWHLS3011 · Capture binding refused",
                    CSharpHlsHostFailure.ProjectCaptureRefused => "CWHLS3001 · Project capture refused",
                    CSharpHlsHostFailure.GeneratorAdmissionRefused => "CWHLS1017 · Generator or trust evidence refused",
                    CSharpHlsHostFailure.PolicyRefused when hostError.PolicyRefusal is { } refusal =>
                        RunPolicyPresentation.RefusalDetails(refusal) +
                        $"\nRequest {refusal.RequestSha256}\nSnapshot {refusal.SnapshotSha256}" +
                        $"\nAttempt {refusal.Attempt?.ToString() ?? "EvidenceUnavailable"}" +
                        $"\nAttempt digest {refusal.AttemptSha256 ?? "EvidenceUnavailable"} · diagnostic only",
                    CSharpHlsHostFailure.PolicyRefused => hostError.Message,
                    CSharpHlsHostFailure.SearchTimedOut => "Host search time budget exhausted",
                    CSharpHlsHostFailure.UnsupportedCapability => "Required producer capability unavailable",
                    _ => null
                };
                if (label is not null)
                {
                    diagnosticLines.Add(label);
                    results.Items.Add(new TextBlock { Text = label + " · publication not established",
                        TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
                }
            }
            if (ex is CSharpHlsBackendException or CSharpHlsHostException { RetainedStages.Count: > 0 })
            {
                diagnosticLines.Add(ex.Message);
                results.Items.Add(new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap });
                IReadOnlyList<CSharpHlsPartialRamStage> stages = ex is CSharpHlsBackendException backend ? backend.RetainedStages :
                    ((CSharpHlsHostException)ex).RetainedStages;
                foreach (CSharpHlsPartialRamStage stage in stages)
                {
                    results.Items.Add(PartialStage(stage));
                }
                status.Text = ex is CSharpHlsBackendException ? "Core backend failed." : "RAM resume refused · previous publication unchanged.";
                return;
            }
            diagnosticLines.Add(ex.ToString());
            results.Items.Add(new TextBlock { Text = ex.ToString(), TextWrapping = TextWrapping.Wrap });
            status.Text = "Action failed. See the details below.";
        }
        static async Task WriteReceiptAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
        {
            await using FileStream stream = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                65536, FileOptions.Asynchronous | FileOptions.WriteThrough);
            await stream.WriteAsync(bytes, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }
        static (CSharpHlsProjectCaptureHostReceipt Receipt, string Sha) VerifyProjectLineage(
            CSharpHlsProducerRun run, string? captureSha, string requestSha)
        {
            CSharpHlsProjectCaptureHostReceipt captureHostReceipt = run.HostReceipt.ProjectCaptureReceipt ??
                throw new InvalidDataException("Producer host receipt did not retain the approved project capture receipt.");
            string captureHostReceiptSha = Convert.ToHexString(SHA256.HashData(
                JsonSerializer.SerializeToUtf8Bytes(captureHostReceipt,
                    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false })))
                .ToLowerInvariant();
            if (!string.Equals(captureHostReceiptSha, run.HostReceipt.ProjectCaptureReceiptSha256,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Producer host receipt is not bound to the exact Core project capture receipt.");
            if (run.HostReceipt.GeneratorRouteReceipt is { } routeReceipt)
            {
                byte[] routeReceiptBytes = run.HostReceipt.GeneratorRouteReceiptBytes ??
                    throw new InvalidDataException("Producer host receipt omitted the raw Core generator-route receipt bytes.");
                string routeReceiptSha = Convert.ToHexString(SHA256.HashData(routeReceiptBytes));
                if (routeReceiptBytes.Length is < 1 or > CSharpHlsGeneratorRouteHost.MaximumReceiptBytes ||
                    !string.Equals(routeReceiptSha, run.HostReceipt.GeneratorRouteReceiptSha256,
                        StringComparison.OrdinalIgnoreCase) ||
                    !GeneratorRouteReceiptBytesAgree(routeReceiptBytes, routeReceipt) ||
                    routeReceipt.Schema != CSharpHlsGeneratorRouteHost.ReceiptSchema || routeReceipt.Status != "Ready" ||
                    routeReceipt.Evidence != "StructuralOnly" || routeReceipt.Execution != "NotEstablished" ||
                    !string.Equals(routeReceipt.CaptureSha256, captureHostReceipt.CaptureSha256,
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(routeReceipt.AttachedCaptureSha256, captureSha,
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(routeReceipt.FinalHlsRequestSha256, requestSha,
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Core generator route receipt SHA or capture/request lineage does not match this project publication.");
            }
            else if (run.HostReceipt.GeneratorRouteReceiptBytes is not null ||
                     run.HostReceipt.GeneratorRouteReceiptSha256 is not null ||
                     !string.Equals(captureHostReceipt.CaptureSha256, captureSha,
                         StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Producer receipt has inconsistent generator-route state or does not bind the exact project capture.");
            return (captureHostReceipt, captureHostReceiptSha);
        }

        async Task<CSharpHlsScheduledInput?> PickScheduleAsync(CancellationToken actionToken,
            CSharpHlsStopStage? stage, Action<CSharpHlsStageObservation> selectOrigin)
        {
            FileOpenPicker picker = new(window.AppWindow.Id);
            picker.FileTypeFilter.Add(".json");
            string? schedulePath = (await picker.PickSingleFileAsync())?.Path;
            if (schedulePath is null || Retired()) return null;
            byte[] bytes = await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(schedulePath, 1024 * 1024, actionToken);
            CSharpHlsScheduledInput scheduled = new CSharpHlsScheduledInput(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)),
                stage is null or CSharpHlsStopStage.Rtl) { StopAfter = stage };
            if (elastic.IsChecked == true)
            {
                int mode = elasticMode.SelectedIndex;
                if (stage != CSharpHlsStopStage.Rtl || mode != 1 && resumeCoreStage.IsChecked == true ||
                    compareForwarding.IsChecked == true || !double.IsInteger(outputStages.Value) ||
                    outputStages.Value is < 0 or > 16)
                    throw new InvalidDataException("Elastic requires RTL, 0–16 stages and no forwarding comparison. Only v2 creation accepts a scalar checkpoint.");
                CSharpHlsStageCheckpoint? replay = null;
                CSharpHlsStageCheckpoint? parent = null;
                if (mode == 2)
                {
                    if (lastCoreStage is not { Elastic.CheckpointSha256: { } pin, CheckpointBytes: { } saved } origin)
                        throw new InvalidDataException("Select a retained Elastic v2 run.");
                    selectOrigin(origin);
                    replay = new(pin, saved);
                    parent = origin.Elastic.RtlParent ??
                        throw new InvalidDataException("Elastic replay requires its retained RTL parent.");
                }
                if (mode == 3)
                {
                    FileOpenPicker open = new(window.AppWindow.Id);
                    open.FileTypeFilter.Add(".cw-stage");
                    string? file = (await open.PickSingleFileAsync())?.Path;
                    if (file is null || Retired()) return null;
                    replay = new(Path.GetFileNameWithoutExtension(file).ToLowerInvariant(),
                        await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(file,
                            CSharpHlsProducerHost.MaximumStageCheckpointBytes, actionToken));
                    string parentPin = await CSharpHlsProducerHost.ElasticParentAddressAsync(replay, actionToken);
                    string parentFile = Path.Combine(Path.GetDirectoryName(file)!, parentPin + ".cw-stage");
                    if (!File.Exists(parentFile))
                        throw new InvalidDataException($"Blocked · missing RTL parent {parentPin}.cw-stage beside the Elastic checkpoint.");
                    parent = new(parentPin, await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(
                        parentFile, CSharpHlsProducerHost.MaximumStageCheckpointBytes, actionToken));
                }
                scheduled = scheduled with { Elastic = new(wrapper.Text, (int)outputStages.Value, mode != 0, replay?.Sha256),
                    ElasticReplay = replay, ElasticParent = parent };
                if (resumeCoreStage.IsChecked != true) return scheduled;
            }
            else if (stage is not null && scalarV2.IsChecked == true)
                scheduled = scheduled with { ScalarV2 = true, ScalarMappingV3 = scalarMappingV3.IsChecked == true,
                    ScalarMappingV4 = scalarMappingV4.IsChecked == true };
            else if (stage is null && publishFixedBindings.IsChecked == true)
                scheduled = scheduled with { FixedBindingV4 = true };
            bool retainInput = scheduled.ScalarV2 || scheduled.Elastic?.Persistent == true;
            if ((retainInput || stage is null or CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl) &&
                resumeCoreStage.IsChecked == true)
            {
                CSharpHlsStageObservation? previous = lastCoreStage;
                bool canResumeCheckpoint = previous is { CheckpointBytes: not null, CheckpointSha256: not null,
                    MemoryBirCheckpointBytes: null, Elastic: null };
                bool canResumeSchedule = !retainInput && stage is not null && previous?.StoredSchedule is not null;
                if (previous is not null && (canResumeCheckpoint || canResumeSchedule))
                {
                    ComboBox source = new ComboBox { Header = "Resume source" };
                    source.Items.Add("Choose a saved file…");
                    if (canResumeCheckpoint) source.Items.Add("Selected run · checkpoint");
                    if (canResumeSchedule) source.Items.Add("Selected run · Schedule");
                    source.SelectedIndex = 0;
                    if (!await ConfirmAsync(new ContentDialog
                    {
                        XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                        Title = "Resume with current constraints",
                        Content = new StackPanel { Spacing = 8, Children =
                        {
                            new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
                                Text = $"{previous.Stage} · {previous.Invocation}\nRequest {previous.RequestSha256}\nSnapshot {previous.SnapshotSha256}\nCore checks compatibility. No automatic recapture or retry." },
                            source
                        } },
                        PrimaryButtonText = "Continue", CloseButtonText = "Cancel"
                    }, actionToken)) return null;
                    if (source.SelectedIndex > 0)
                    {
                        // A retained certificate is stripped for Core resume. Compare
                        // the original selection before conversion and the resulting
                        // constraints if the origin was itself a resumed run.
                        string selectedInput = scheduled.Sha256;
                        if (!retainInput || previous.Stage is not (CSharpHlsStopStage.Bir or CSharpHlsStopStage.Architecture))
                            scheduled = ResumeConstraints(scheduled);
                        if (previous.Stage != CSharpHlsStopStage.Bir &&
                            !string.Equals(previous.ScheduleInputSha256, selectedInput, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(previous.ScheduleInputSha256, scheduled.Sha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Schedule input changed. Start a fresh run or explicitly select a compatible file for Core to validate.");
                        selectOrigin(previous);
                        return canResumeCheckpoint && source.SelectedIndex == 1
                            ? scheduled with { ResumeCheckpoint = new(previous.CheckpointSha256!, previous.CheckpointBytes!) }
                            : scheduled with { ResumeSchedule = previous.StoredSchedule! };
                    }
                }
                FileOpenPicker checkpointPicker = new(window.AppWindow.Id);
                checkpointPicker.FileTypeFilter.Add(".cw-stage");
                if (stage is not null && !retainInput) checkpointPicker.FileTypeFilter.Add(".cw-schedule");
                string? path = (await checkpointPicker.PickSingleFileAsync())?.Path;
                if (path is null || Retired()) return null;
                string digest = Path.GetFileNameWithoutExtension(path);
                bool scheduleEntry = Path.GetExtension(path).Equals(".cw-schedule", StringComparison.OrdinalIgnoreCase);
                if (stage is null && !Path.GetExtension(path).Equals(".cw-stage", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Publication resume requires a Core .cw-stage checkpoint.");
                int maximum = scheduleEntry ? CSharpHlsProducerHost.MaximumStoredScheduleBytes : 64 * 1024 * 1024;
                if (digest.Length != 64 || !digest.All(Uri.IsHexDigit))
                    throw new InvalidDataException("Choose a Core stage record saved under its digest filename.");
                byte[] retained = await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(path, maximum, actionToken);
                if (retainInput && scheduleEntry) throw new InvalidDataException("Stage v2 requires a .cw-stage entry.");
                if (!retainInput || scheduledFile.IsChecked == true) scheduled = ResumeConstraints(scheduled);
                return scheduleEntry
                    ? scheduled with { ResumeSchedule = new(digest, retained) }
                    : scheduled with { ResumeCheckpoint = new(digest, retained) };
            }
            return scheduled with
            {
                CompareForwarding = stage is CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl &&
                    compareForwarding.IsChecked == true,
                RetainSchedule = !scheduled.ScalarV2 && stage == CSharpHlsStopStage.Schedule
            };
        }

        static CSharpHlsScheduledInput ResumeConstraints(CSharpHlsScheduledInput input)
        {
            using JsonDocument document = JsonDocument.Parse(input.Bytes, new JsonDocumentOptions
            {
                MaxDepth = 12,
                AllowDuplicateProperties = false
            });
            JsonElement root = document.RootElement;
            if (root.GetProperty("schema").GetString() != "circuitweave.retained-schedule/v1")
                return input;

            using MemoryStream output = new();
            using (Utf8JsonWriter writer = new(output))
            {
                writer.WriteStartObject();
                foreach (JsonProperty property in root.EnumerateObject())
                {
                    switch (property.Name)
                    {
                        case "schema":
                            writer.WriteString("schema", "circuitweave.schedule-constraints/v1");
                            break;
                        case "certificate":
                            writer.WriteNull("certificate");
                            break;
                        default:
                            property.WriteTo(writer);
                            break;
                    }
                }
                writer.WriteEndObject();
            }
            byte[] constraints = output.ToArray();
            return input with { Bytes = constraints, Sha256 = Convert.ToHexStringLower(SHA256.HashData(constraints)) };
        }

        static string DescribeStageInputs(CSharpHlsScheduledInput scheduled,
            CSharpHlsProducerRunPreview preview, CSharpHlsStageObservation? origin)
        {
            string summary = "\nSchedule input SHA-256 " + scheduled.Sha256;
            if (origin is not null)
            {
                if (!string.Equals(preview.ScheduleSha256, scheduled.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The prepared schedule differs from the selected constraints.");
                if (!string.Equals(origin.RequestSha256, preview.RequestSha256, StringComparison.OrdinalIgnoreCase) ||
                    origin.ProducerImageSha256 != preview.ProducerImageSha256 ||
                    origin.ProducerSourceSnapshotSha256 != preview.ProducerSourceSnapshotSha256 ||
                    origin.ProducerRuntimeIdentitySha256 != preview.ProducerIdentitySha256 ||
                    origin.SystemRuntimeIdentitySha256 != preview.SystemIdentitySha256 ||
                    origin.FirtoolRuntimeIdentitySha256 != preview.FirtoolRuntimeIdentitySha256)
                    throw new InvalidDataException("Selected run differs from the current request or toolchain. Choose another checkpoint or explicitly start a fresh run.");
                summary += $"\nSelected run {origin.Invocation} · snapshot {origin.SnapshotSha256}";
            }
            if (scheduled.StopAfter is { } stage)
                summary += $"\nTarget stage: {stage}";
            if (scheduled.ResumeCheckpoint is { } checkpoint)
                summary += "\nResume checkpoint SHA-256 " + checkpoint.Sha256;
            if (scheduled.ResumeSchedule is { } stored)
                summary += "\nResume Schedule key " + stored.StageKey +
                    "\nStored Schedule SHA-256 " + Convert.ToHexStringLower(SHA256.HashData(stored.Bytes.Span));
            if (scheduled.ResumeCheckpoint is not null || scheduled.ResumeSchedule is not null)
                summary += "\nCore will validate the saved result against these constraints.";
            if (scheduled.CompareForwarding) summary += "\nCompare forwarding allocations";
            if (scheduled.Elastic is { } topology)
                summary += $"\nProbe elastic-v{(topology.Persistent ? 2 : 1)} · GlobalStall · {topology.WrapperModule} · {topology.OutputStages} output stages · CandidateOnly. No fallback." +
                    (topology.ReplaySha256 is { } address ? $"\nReplay {address}\nRTL parent {scheduled.ElasticParent?.Sha256}" : "");
            if (scheduled.ScalarV2) summary += "\nProbe scalar-stage-v2 · retain checkpoint · no fallback.";
            if (scheduled.ScalarMappingV3) summary += "\nScalar mapping v3 · exact mapping required.";
            if (scheduled.ScalarMappingV4) summary += "\nScalar mapping v4 · certified lane and actual resource required.";
            if (scheduled.FixedBindingV4) summary += "\nPublished physical mapping v4 required.";
            return summary;
        }

        void SelectCoreStage(CSharpHlsStageObservation result)
        {
            lastCoreStage = result;
            completedStage.Visibility = Visibility.Visible;
            completedStage.Header = $"Completed result · {result.Stage} · {result.Invocation}";
            List<string> details = new List<string>
            {
                $"{result.Stage} completed · CandidateOnly",
                $"Invocation {result.Invocation}",
                $"Request {result.RequestSha256}",
                $"Snapshot {result.SnapshotSha256}",
                $"Semantic graph {result.SemanticId}",
                $"BIR {result.BirId}"
            };
            if (result.ArchitectureId is { } architecture) details.Add("Architecture " + architecture);
            if (result.ScheduleInputSha256 is { } schedule) details.Add("Schedule input SHA-256 " + schedule);
            if (result.ResumedScheduleKey is { } resumed) details.Add("Reopened Schedule " + resumed);
            if (result.ResumedCheckpointSha256 is { } prior) details.Add("Reopened checkpoint " + prior);
            if (result.MemoryBirCheckpointSha256 is null && result.StageKeys.Count >= 2 &&
                result.StageKeys[0] is { Stage: "Semantic" } semanticKey &&
                result.StageKeys[1] is { Stage: "BIR" } birKey)
            {
                details.Add($"Semantic and BIR stage keys · {semanticKey.Sha256},{birKey.Sha256}");
                details.Add("Core stage keys identify the retained graph. HardwareBridge must resolve ownership and the checkpoint address.");
            }
            if (result.ProducerImageSha256 is { } image) details.Add("Producer image SHA-256 " + image);
            if (result.ProducerSourceSnapshotSha256 is { } source) details.Add("Producer source snapshot SHA-256 " + source);
            if (result.ProducerRuntimeIdentitySha256 is { } runtime) details.Add("Producer runtime " + runtime);
            if (result.FirtoolRuntimeIdentitySha256 is { } toolchain) details.Add("Firtool runtime " + toolchain);
            foreach (string stage in new[] { "Semantic", "BIR", "Architecture", "Schedule", "HWIR", "RTL" })
            {
                CSharpHlsStageKey? key = result.StageKeys.SingleOrDefault(key => key.Stage == stage);
                details.Add(key is null ? $"{stage} · NotRun in this result" : $"{stage} · Completed · {key.Sha256}");
                if (key is not null)
                    details.Add("  Dependencies · " + (key.Dependencies.Count == 0 ? "none" :
                        string.Join(", ", key.Dependencies.Select(dependency =>
                            (result.StageKeys.FirstOrDefault(parent => parent.Sha256 == dependency)?.Stage ?? "Stage key") +
                            " " + dependency))));
            }
            if (result.FixedBindings is { } bindings)
            {
                details.Add($"Fixed bindings {bindings.Sha256} · {bindings.EnabledEdges} enabled edges · II {bindings.InitiationInterval} enabled edges · {bindings.Registers} forwarding registers · dedicated forwarding {bindings.DedicatedForwarding}");
                details.Add($"{bindings.Operations.Count} physical bindings · see schedule assignments and physical bindings.");
            }
            if (result.FixedMapping is { } mapping)
            {
                details.Add($"Fixed mapping {mapping.Sha256} · {mapping.Rows.Count} rows · certificate {mapping.CertificateSha256}");
                details.Add($"Mapping request {mapping.RequestSha256} · snapshot {mapping.SnapshotSha256} · BIR {mapping.BirSha256}");
                details.Add(mapping.MaterializedInstancePathId is { } path && mapping.MaterializedHwirSha256 is { } boundHwir
                    ? $"Materialized instance {path} · checkpoint HWIR {boundHwir}"
                    : "Materialized HWIR instance unavailable for this mapping.");
                foreach (FixedMappingRow? row in mapping.Rows.Take(32))
                {
                    details.Add($"Root {row.SelectionId} · {row.LogicalNodeId} · {row.FileId}[{row.SpanStart}+{row.SpanLength}] · node {row.PhysicalNodeId} · {row.PhysicalResourceId} {row.PortId} · backing {row.BackingId} · version {row.MemoryVersionId} · {row.TimingUnit} {row.StartCycle} · latency {row.LatencyCycles} · occupancy {row.OccupancyCycles} · issue interval {row.IssueIntervalCycles}");
                    if (row.CertifiedResourceId is { } certified)
                        details.Add($"Certified resource {certified} · lane {row.CertifiedResourceInstance?.ToString() ?? "unavailable"} · actual resource {row.BackingId} · actual lane {row.PhysicalResourceId}");
                }
                if (mapping.Rows.Count > 32) details.Add("Additional mapping rows omitted from this view.");
            }
            if (result.HwirSha256 is { } hwir) details.Add("HWIR SHA-256 " + hwir);
            if (result.RtlSha256 is { } rtl) details.Add("RTL SHA-256 " + rtl);
            if (result.CheckpointSha256 is { } checkpoint) details.Add("Checkpoint " + checkpoint);
            if (result.Alternative is { } alternative)
            {
                string primaryMode = result.DedicatedForwarding ? "Dedicated" : "Streaming";
                string alternateMode = alternative.DedicatedForwarding ? "Dedicated" : "Streaming";
                details.Add($"Forwarding registers · {primaryMode} {result.ForwardingRegisters} · {alternateMode} {alternative.ForwardingRegisters}");
                details.Add($"{alternateMode} architecture {alternative.ArchitectureId}");
                details.Add($"{alternateMode} HWIR SHA-256 {alternative.HwirSha256}");
                if (alternative.RtlSha256 is { } alternateRtl)
                    details.Add($"{alternateMode} RTL SHA-256 {alternateRtl}");
            }
            ShowBindingPage(0);
            details.Add("Publication and verification · NotRun");
            if (result.Elastic is { } plan)
            {
                details.Add($"Elastic · {plan.Module} · GlobalStall · {plan.OutputStages} output stages · {plan.OutputRegisterBits} register bits");
                details.Add($"Structural · {plan.UnstalledEdges} unstalled edges · maximum inflight {plan.MaximumInflight} · measured latency and II NotAssessed");
                details.Add($"Elastic architecture {plan.ArchitectureSha256}\nHandshake {plan.HandshakeSha256}\nWrapper {plan.WrapperSha256}");
                if (plan.CheckpointSha256 is not null) details.Add(plan.Replayed ? "Elastic v2 · replayed" : "Elastic v2 · retained");
                foreach (string slot in plan.BufferSummary) details.Add(slot);
                if (plan.CoreCheckpointSha256 is { } parentPin)
                    details.Add($"Core RTL parent checkpoint {parentPin} · fixed pipeline only");
                if (plan.RtlParent is { } parentEntry) details.Add($"RTL parent {parentEntry.Sha256} · included when saving Elastic checkpoint");
                if (plan.WrapperRtl is not null) details.Add("Wrapper SystemVerilog · CandidateOnly\n" + plan.WrapperRtl);
                if (plan.CoreRtl is not null) details.Add("Core SystemVerilog · CandidateOnly\n" + plan.CoreRtl);
            }
            if (result.Stage == CSharpHlsStopStage.Rtl)
                details.Add(StageVariantComparison.Describe(result, completedStageRuns.Items.Cast<ComboBoxItem>()
                    .Select(entry => (CSharpHlsStageObservation)entry.Tag)));
            details.Add("This result belongs to the invocation above. A later failed or cancelled run does not change it.");
            coreStageResult.Text = string.Join("\n", details);
            UpdateExportState();
        }

        completedStageRuns.SelectionChanged += (_, _) =>
        {
            if (!selectingCompletedRun && completedStageRuns.SelectedItem is ComboBoxItem { Tag: CSharpHlsStageObservation result })
                SelectCoreStage(result);
        };

        void ShowCoreStage(CSharpHlsStageObservation result)
        {
            selectingCompletedRun = true;
            try
            {
                ComboBoxItem item = new ComboBoxItem { Content = $"{result.Stage} · {result.Invocation}", Tag = result };
                completedStageRuns.Items.Insert(0, item);
                long CheckpointBytes(CSharpHlsStageObservation observation) =>
                    (observation.Elastic?.RtlParent?.Bytes.Length ?? 0) +
                    (observation.Elastic is { } plan ? plan.Handshake.Length + 2L * ((plan.CoreRtl?.Length ?? 0) + (plan.WrapperRtl?.Length ?? 0)) : 0) +
                    observation.ProducerReport.Length + (observation.CheckpointBytes?.LongLength ?? 0) + (observation.StoredSchedule?.Bytes.Length ?? 0) +
                    (ReferenceEquals(observation.CheckpointBytes, observation.MemoryBirCheckpointBytes)
                        ? 0 : observation.MemoryBirCheckpointBytes?.LongLength ?? 0);
                while (completedStageRuns.Items.Count > MaximumCompletedRuns ||
                    (completedStageRuns.Items.Count > 1 && completedStageRuns.Items.Cast<ComboBoxItem>()
                        .Sum(entry => CheckpointBytes((CSharpHlsStageObservation)entry.Tag)) > MaximumCompletedCheckpointBytes))
                    completedStageRuns.Items.RemoveAt(completedStageRuns.Items.Count - 1);
                completedStageRuns.SelectedItem = item;
            }
            finally { selectingCompletedRun = false; }
            SelectCoreStage(result);
            status.Text = $"Core {result.Stage} stage completed.";
            ReportCoreStage(result.Stage, "Completed · CandidateOnly");
            operationHistory.Add(coreStageActivity.Text + " · " + result.Invocation);
        }

        void ReportCoreStage(CSharpHlsStopStage stage, string activity) =>
            coreStageActivity.Text = $"{stage} · {activity}";

        void ReportCoreStageError(CSharpHlsStopStage? stage, Exception error)
        {
            ShowError(error);
            if (stage is { } target) ReportCoreStage(target, "Failed · " + error.Message);
        }

        async Task<bool> OpenCandidateAsync(Func<CancellationToken, Task<bool>> open,
            CancellationToken token, Action keep, bool projectDelivery = false)
        {
            if (!projectDelivery)
                return await CSharpHlsPublicationHandoff.OpenAndKeepAsync(open, token, keep);
            bool accepted = false;
            CSharpHlsProducerHost.ObservedPin? prior = projectSnapshot.PreviousPin;
            try
            {
                accepted = await CSharpHlsPublicationHandoff.OpenAndKeepAsync(open, token, keep);
                return accepted;
            }
            finally
            {
                var pendingCommit = projectSnapshot.PendingCommitMeasurement;
                try { await projectSnapshot.FinishRetentionAsync(accepted); }
                catch (Exception failure) { ReportCleanup(failure); }
                CSharpHlsProducerHost.ObservedPin? current = CSharpHlsProducerHost.LastConfirmedPin ?? projectSnapshot.PreviousPin;
                string? revisionFailure = null;
                bool refreshedAfterRejection = false;
                if (!accepted && current is not null && !CSharpHlsProducerHost.ObservedPin.SameRevision(prior, current))
                {
                    // The action token can be cancelled after CAS. Read only, with
                    // a separate deadline, after releasing the undelivered lease.
                    using CancellationTokenSource recovery = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    try
                    {
                        await CSharpHlsProducerHost.RefreshAfterRejectedDeliveryAsync(current, recovery.Token);
                        current = CSharpHlsProducerHost.LastConfirmedPin ?? current;
                        refreshedAfterRejection = true;
                        observeRejectedDelivery?.Invoke(current);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        revisionFailure = "HB revision read failed · " + ex.Message;
                    }
                }
                if (!closed && (revisionFailure is not null || CSharpHlsProducerHost.RequiresProjectReopen ||
                    current is not null && !CSharpHlsProducerHost.ObservedPin.SameRevision(prior, current)))
                {
                    retentionNotice.Visibility = Visibility.Visible;
                    retentionNotice.Text = revisionFailure ?? (CSharpHlsProducerHost.RequiresProjectReopen && !refreshedAfterRejection
                        ? "HB revision unconfirmed. Reopen with independently approved project pins before replay."
                        : $"HB confirmed project {current!.ProjectId} · snapshot {current.SnapshotSha256} · capture {current.CaptureSha256}\n" +
                          $"Ledger {current.LedgerSha256 ?? "EvidenceUnavailable"} · generation {current.Generation?.ToString() ?? "unavailable"}\n" +
                          (accepted ? "Studio accepted the publication." :
                              "Studio kept the previous workspace. Reopen with independently approved HB project pins before replay."));
                    if (revisionFailure is null && (!CSharpHlsProducerHost.RequiresProjectReopen || refreshedAfterRejection) &&
                        current is { LedgerSha256: { } ledger } &&
                        pendingCommit is { } pending && CSharpHlsProducerHost.ObservedPin.SameRevision(pending.Pin, current) &&
                        pending.Measurement is { Outcome: StudioBridgeCommitOutcome.Committed, LeaseDelivered: true,
                            Operation: { } operation, RequestSha256: { } request, Origin: { } origin } commitMeasurement &&
                        commitMeasurement.ConfirmedGeneration == current.Generation &&
                        commitMeasurement.ConfirmedLedgerSha256 == ledger)
                    {
                        retentionNotice.Text += FormattableString.Invariant(
                            $"\nMeasured HB {operation} commit and lease delivery · {commitMeasurement.Elapsed.TotalMilliseconds:F3} ms · request {request}\nCorrelation ID {origin.CorrelationId:D}");
                        if (commitMeasurement.ProjectPinMeasurement is { } sample &&
                            sample.CorrelationId == origin.CorrelationId && sample.StopwatchFrequency > 0)
                        {
                            double millisecondsPerTick = 1000.0 / sample.StopwatchFrequency;
                            retentionNotice.Text += FormattableString.Invariant(
                                $"\nHB Stopwatch {sample.StopwatchFrequency} Hz · lock wait {sample.LockAcquisitionTicks * millisecondsPerTick:F3} ms · held {sample.LockHeldTicks * millisecondsPerTick:F3} ms");
                            retentionNotice.Text += FormattableString.Invariant(
                                $"\nLedger read {sample.LedgerReads} calls / {sample.LedgerReadBytes} bytes / {sample.LedgerReadTicks * millisecondsPerTick:F3} ms · commit {sample.LedgerCommits} calls / {sample.LedgerPreparedBytes} bytes / {sample.LedgerCommitTicks * millisecondsPerTick:F3} ms");
                        }
                    }
                    operationHistory.Add(retentionNotice.Text);
                }
            }
        }

        static CSharpHlsAuthenticatedCommitEvidence? MatchingHistoryCommit(CSharpHlsProducerRun run)
        {
            CSharpHlsHostReceipt host = run.HostReceipt;
            return run.AuthenticatedCommit is
                { ProcessExitCode: 0, OutputTruncated: false, PublicationClaimAttemptId: not null } commit &&
                string.Equals(commit.RequestSha256, host.RequestSha256, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(commit.ManifestSha256, host.ManifestSha256, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(commit.ResponseSha256, host.ResponseSha256, StringComparison.OrdinalIgnoreCase)
                    ? commit : null;
        }

        async Task OpenPackedAsync(CSharpHlsProducerRun run, CancellationToken actionToken, Func<CancellationToken, Task>? retain = null)
        {
            if (openPacked is null) throw new InvalidDataException("Missing packed workspace handoff.");
            CSharpHlsHostReceipt host = run.HostReceipt;
            string capture = host.GeneratorRouteReceipt?.AttachedCaptureSha256 ??
                host.ProjectCaptureReceipt?.CaptureSha256 ?? throw new InvalidDataException("Missing packed project capture.");
            VerifyProjectLineage(run, capture, host.RequestSha256);
            ReadOnlyMemory<byte> response = run.ProducerResponse;
            CSharpHlsPackedRunPins pins = new CSharpHlsPackedRunPins(host.ManifestSha256, host.RequestSha256,
                host.ProducerImageSha256, host.ProducerSourceSnapshotSha256)
            {
                HostResponse = response,
                HostResponseSha256 = host.ResponseSha256,
                HostExitCode = host.RequireResultExitCode(response.Span),
                CaptureSha256 = capture,
            };
            bool accepted = await OpenCandidateAsync(
                ct => openPacked(run.PublicationPath, pins, MatchingHistoryCommit(run), retain, ct), actionToken, run.KeepPublication, projectDelivery: retain is not null);
            if (accepted) resultPath = run.PublicationPath;
            status.Text = accepted ? "Packed RTL candidate opened." : "Packed publication was refused.";
        }

        async Task OpenScheduledAsync(CSharpHlsProducerRun run, byte[]? approvedRequest,
            CSharpHlsScheduledInput scheduled, string captureSha256, CancellationToken actionToken, Func<CancellationToken, Task>? retain = null)
        {
            if (openScheduled is null || approvedRequest is null)
                throw new InvalidDataException("Missing scheduled workspace context.");
            CSharpHlsHostReceipt host = run.HostReceipt;
            ReadOnlyMemory<byte> response = run.ProducerResponse;
            if (!host.MatchesResponse(response.Span))
                throw new InvalidDataException("Scheduled response differs from the admitted Host receipt.");
            CSharpHlsScheduledPublication binding = new CSharpHlsScheduledPublication(approvedRequest, host.RequestSha256,
                captureSha256, host.ProducerImageSha256, host.ProducerSourceSnapshotSha256,
                scheduled.Bytes, scheduled.Sha256, scheduled.EmitRtl, host.RequireResultExitCode(response.Span),
                response, host.ResponseSha256, host.ManifestSha256);
            CSharpHlsAuthenticatedCommitEvidence? historyCommit = MatchingHistoryCommit(run);
            string directory = Directory.GetParent(Path.GetDirectoryName(Path.GetFullPath(run.PublicationPath))!)!.FullName;
            await WriteReceiptAsync(Path.Combine(directory, "scheduled-host-receipt.json"),
                JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.studio.scheduled-host-receipt/v1",
                    producerHostReceipt = host, scheduleSha256 = scheduled.Sha256, captureSha256,
                    producerResponse = response, qualification = "CandidateOnly"
                }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }), actionToken);
            bool accepted = await OpenCandidateAsync(
                ct => openScheduled(run.PublicationPath, binding, historyCommit, retain, ct), actionToken, run.KeepPublication, projectDelivery: retain is not null);
            if (!accepted)
            {
                status.Text = "Scheduled publication was not accepted. The current workspace is unchanged.";
                return;
            }
            resultPath = run.PublicationPath;
            string candidateKind = scheduled.EmitRtl ? "Scheduled HWIR and RTL candidate" : "Scheduled HWIR candidate · RTL NotRun";
            resultText.Text = candidateKind + (scheduled.ResumeCheckpoint is null
                ? " · " + scheduled.Sha256
                : " · resumed checkpoint " + scheduled.ResumeCheckpoint.Sha256);
            try
            {
                await ScheduledPublicationReopenStore.SaveAsync(run.PublicationPath, (stream, token) =>
                    CSharpHlsScheduledReopen.WriteAsync(stream, approvedRequest, host.RequestSha256,
                        captureSha256, host.ProducerImageSha256, host.ProducerSourceSnapshotSha256,
                        scheduled.Bytes, scheduled.Sha256, scheduled.EmitRtl, host.RequireResultExitCode(response.Span),
                        response, host.ResponseSha256, host.ManifestSha256, token),
                    CancellationToken.None);
                status.Text = "Scheduled candidate opened in the design catalog and saved for reopening.";
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException or System.Security.SecurityException or JsonException)
            {
                status.Text = "Scheduled candidate opened. Saving recovery context failed · " + error.Message;
                diagnosticLines.Add(error.ToString());
                operationHistory.Add(status.Text + " " + resultPath);
                return;
            }
            operationHistory.Add(status.Text + " " + resultPath);
            if (!Retired() && keepSnapshot.IsChecked != true) closeAfterAction = true;
        }
        void RefreshPlannedOutput()
        {
            if (plan is null || destination is null || destinationError is not null) return;
            try
            {
                string expected = PassiveSourceExport.DestinationPath(plan, destination);
                if (Directory.Exists(expected) || File.Exists(expected))
                {
                    resultText.Text = "An export already exists at:\n" + expected +
                        "\nIt will not be overwritten. Choose another export folder to save this plan again.";
                    export.IsEnabled = false;
                    exportAndRun.IsEnabled = false;
                }
                else
                    resultText.Text = "Output will be saved in a new subfolder:\n" + expected +
                        "\nSelect Export draft to write these files.";
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or NotSupportedException)
            {
                resultText.Text = "Cannot determine output path: " + ex.Message;
            }
        }
        // All event bodies are tracked before the first picker/approval await.
        // Do not release ownership merely because the window is no longer visible.
        Task RunProducerActionAsync(Func<Task> action, bool core = true) => Retired() || busy || actions.CleanupUnconfirmed ||
            core && execution.SelectedIndex != 0
            ? Task.CompletedTask
            : producerRouteAvailable ? RunActionAsync(action) : RefuseProducerActionAsync();

        Task RefuseProducerActionAsync()
        {
            status.Text = producerRouteReason;
            return Task.CompletedTask;
        }

        async Task RunActionAsync(Func<Task> action)
        {
            if (Retired() || actions.CleanupUnconfirmed) return;
            using OwnedOperationGroup.Lease? lease = actions.TryEnter("import-action", exclusive: true);
            if (lease is null) return;
            try { SetBusy(true); await action(); }
            catch (ToolCleanupUnconfirmedException ex) { ReportCleanup(ex); }
            catch (WslCleanupUnconfirmedException ex) { ReportCleanup(ex); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { if (!Retired()) ShowError(ex); }
            finally
            {
                lease.Dispose();
                if (!Retired())
                {
                    SetBusy(false);
                    if (actions.CleanupUnconfirmed) SetBusy(true);
                    if (closeAfterAction && !actions.CleanupUnconfirmed)
                        _ = RequestCloseAsync();
                }
            }
        }

        void ReportCleanup(Exception ex)
        {
            actions.ReportCleanupUnconfirmed();
            reportCleanupUnconfirmed();
            if (!closed) status.Text = "Cleanup unconfirmed · inspect host/staging before retry · " + ex.GetType().Name;
        }


        async Task<bool> ConfirmAsync(ContentDialog dialog, CancellationToken actionToken)
        {
            if (Retired() || actionToken.IsCancellationRequested) return false;
            activeApproval = dialog;
            using CancellationTokenRegistration registration = actionToken.Register(() =>
                dispatcher.TryEnqueue(() =>
                {
                    if (ReferenceEquals(activeApproval, dialog)) dialog.Hide();
                }));
            try
            {
                ContentDialogResult decision = await dialog.ShowAsync();
                return decision == ContentDialogResult.Primary && !Retired() && !actionToken.IsCancellationRequested;
            }
            finally { if (ReferenceEquals(activeApproval, dialog)) activeApproval = null; }
        }

        async Task<bool> ApproveRequestAsync(CSharpHlsProducerRuntimeProfile profile, string capture,
            byte[] context, CancellationToken actionToken, bool projectReplay = false)
        {
            CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
            byte[] digest = await Task.Run(() => SHA256.HashData(context), actionToken);
            if (Retired() || actionToken.IsCancellationRequested) return false;
            string contextPin = Convert.ToHexStringLower(digest);
            string route = projectReplay ? projectSnapshot.AssessReplay(digest) switch
            {
                CSharpHlsBuildCoordinator.ProjectSnapshot.ReplayRoute.ObservedLease =>
                    "Reuse the live HardwareBridge request lease. No new compiler observation.\n",
                CSharpHlsBuildCoordinator.ProjectSnapshot.ReplayRoute.ChangedSemanticContext =>
                    "Changed semantic inputs. Prepare a new request from frozen capture bytes. No HB request reuse or recapture.\n",
                _ => "Prepare from frozen capture bytes. No live HB lease or recapture.\n"
            } : "";
            return await ConfirmAsync(new ContentDialog
            {
                XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                Title = "Prepare a request with pinned Core in WSL?",
                Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text =
                    $"Distribution {profile.Distribution}\nCore runtime lock {profile.LockFileSha256}\n" +
                    $"Capture {capture}\nSemantic context SHA-256 {contextPin}\n" +
                    route + "Allow one request preparation. Compilation, generator execution and publication require separate approval." },
                PrimaryButtonText = "Prepare once", CloseButtonText = "Cancel"
            }, actionToken);
        }

        async Task<string?> PickFolder()
        {
            try { return await ImportTemplatePicker.PickDestinationAsync(window); }
            catch (Exception ex) when (ex is not (ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException)) { if (!Retired()) ShowError(ex); return null; }
        }
        RefreshScope();
        async Task ReleaseCaptureAsync()
        {
            try { await Task.Run(projectSnapshot.Clear); }
            catch (Exception failure) { ReportCleanup(failure); return; }
            if (!Retired()) reuseCapture.IsChecked = false;
        }
        releaseCapture.Click += (_, _) => _ = RunActionAsync(ReleaseCaptureAsync);
        chooseInput.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            string? picked;
            UpdateExportState();
            try { picked = await PickInputAsync(window); }
            catch (Exception ex) when (ex is not (ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException)) { if (!Retired()) ShowError(ex); return; }
            if (picked is null || Retired()) return;
            await ReleaseCaptureAsync();
            if (Retired()) return;
            input = picked; workspaceRoot = Path.GetDirectoryName(Path.GetFullPath(input))!; additionalRoots.Clear();
            InvalidateInventory(); RefreshScope(); ValidateDestination(); status.Text = "Confirm the displayed read root by selecting Analyze projects.";
        });
        chooseRoot.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            string? picked = await PickFolder();
            if (picked is null || Retired()) return;
            if (!string.Equals(Path.TrimEndingDirectorySeparator(picked),
                Path.TrimEndingDirectorySeparator(workspaceRoot), StringComparison.OrdinalIgnoreCase))
                await ReleaseCaptureAsync();
            if (Retired()) return;
            workspaceRoot = picked; InvalidateInventory(); RefreshScope(); ValidateDestination();
            status.Text = "Read root changed. Select Analyze projects to approve and scan it.";
        });
        addRoot.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            string? picked = await PickFolder();
            if (picked is null || Retired()) return;
            if (!additionalRoots.Contains(picked, StringComparer.OrdinalIgnoreCase)) additionalRoots.Add(picked);
            InvalidateInventory(); RefreshScope(); ValidateDestination(); status.Text = "Read roots changed. Select Analyze projects to approve and scan them.";
        });
        chooseDestination.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            string? picked = await PickFolder();
            if (picked is null || Retired()) return;
            resultPath = null; resultText.Text = ""; copyResult.IsEnabled = false; openResult.IsEnabled = false;
            exportOutcome = "Export has not been attempted for the selected destination.";
            destination = picked; destinationText.Text = "Export folder: " + destination;
            ValidateDestination();
            RefreshPlannedOutput();
        });
        analyze.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            InvalidateInventory();
            try
            {
                WorkspaceScope scope = new WorkspaceScope(workspaceRoot, additionalRoots);
                status.Text = "Discovering projects and files without executing MSBuild…";
                (WorkspaceInventory? found, (InventoryProject p, string?)[]? discoveredEntries) = await Task.Run(() =>
                {
                    WorkspaceInventory result = WorkspaceInventoryReader.Discover(input, scope, token);
                    (InventoryProject p, string)[] items = result.Projects.SelectMany(p => p.SourceFiles.Select(file => (p, (string?)file))
                        .Prepend((p, (string?)null))).ToArray();
                    token.ThrowIfCancellationRequested();
                    return (result, items);
                }, token);
                if (Retired()) return;
                inventory = found; entries = discoveredEntries; Populate(); ShowIssues(found.Issues);
                status.Text = $"Found {found.Projects.Length} projects and {found.Issues.Length} issues. Select projects or files. Read roots are distinct from the export folder.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is not (ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException)) { if (!Retired()) ShowError(ex); }
        });
        selectAll.Click += (_, _) => { if (busy || inventory is null) return; foreach (InventoryProject project in inventory.Projects) foreach (string file in project.SourceFiles) selected.Add((project.Path, file)); Populate(); };
        clear.Click += (_, _) => { if (busy) return; selected.Clear(); Populate(); };
        previousPage.Click += (_, _) => { if (!busy) { page--; Populate(false); } };
        nextPage.Click += (_, _) => { if (!busy) { page++; Populate(false); } };
        prepare.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            if (inventory is null || selected.Count == 0) { status.Text = "Analyze first, then select at least one source file."; return; }
            if (inventory.Issues.Any(i => i.Code != "CWSE2004")) { status.Text = "Draft preparation is blocked by inventory issues. Review the diagnostics below."; return; }
            resultPath = null; resultText.Text = ""; copyResult.IsEnabled = false; openResult.IsEnabled = false;
            plan = null;
            try
            {
                WorkspaceScope scope = new WorkspaceScope(workspaceRoot, additionalRoots);
                (string Project, string File)[] selection = selected.ToArray();
                status.Text = "Analyzing source types and required dependencies…";
                (ExportPlan Plan, System.Collections.Immutable.ImmutableArray<string> Diagnostics) prepared = await Task.Run(() =>
                {
                    SourceSnapshot scan = PassiveSourceExport.Scan(input, scope, token);
                    System.Collections.Immutable.ImmutableArray<string> ids = SourceSelection.GetTypeIdsForFiles(scan, selection);
                    return (Plan: PassiveSourceExport.Plan(scan, ids, token), Diagnostics: scan.Diagnostics);
                }, token);
                if (Retired()) return;
                plan = prepared.Plan; results.Items.Clear(); diagnosticLines.Clear();
                foreach (InventoryIssue warning in inventory.Issues)
                    diagnosticLines.Add($"Advisory {warning.Code}: {warning.Message} {warning.ReferringProject} → {warning.OriginalReference} ({warning.ResolvedPath})");
                diagnosticLines.Add("Advisory analysis only: project package references are not resolved. CS diagnostics can reflect missing references and do not block draft export.");
                foreach (string diagnostic in prepared.Diagnostics)
                    diagnosticLines.Add("Advisory analysis: " + diagnostic);
                Intel8080DraftPreflight bridgePreflight = PassiveSourceExport.InspectIntel8080Add(plan);
                diagnosticLines.Add("Intel 8080 ADD Bridge preflight: " + bridgePreflight.Reason);
                if (bridgePreflight.Eligible)
                {
                    diagnosticLines.Add("Draft manifest SHA-256: " + bridgePreflight.DraftManifestSha256);
                    foreach (Intel8080DraftInput inputPin in bridgePreflight.Inputs)
                        diagnosticLines.Add("Bridge draft input: " + inputPin.Project + " · " + inputPin.Source +
                            " · " + inputPin.Bytes + " bytes · SHA-256 " + inputPin.ExportSha256);
                }
                foreach (string required in plan.Preview.Required)
                    diagnosticLines.Add("Required dependency: " + required);
                foreach (ExportFile file in plan.Preview.Files)
                    diagnosticLines.Add("Export file: " + file.Project + " · " + file.Source + " → " + file.Target);
                foreach (string? line in diagnosticLines.Take(200))
                    results.Items.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
                if (diagnosticLines.Count > 200) results.Items.Add("Further entries omitted from view; Copy diagnostics includes all entries.");
                status.Text = $"Draft plan: {plan.Preview.Roots.Length} selected types, {plan.Preview.Required.Length} required dependency types, {plan.Preview.Files.Length} output files. Analysis diagnostics are advisory; dependencies may be incomplete. Compiler not run.";
                exportOutcome = "Export has not been attempted for the current plan.";
                RefreshPlannedOutput();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is not (ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException)) { if (!Retired()) ShowError(ex); }
            finally { if (!Retired()) RefreshPlannedOutput(); }
        });
        async Task ExportAsync(bool runBridge)
        {
            // Defense in depth for the separate staged ADD path; passive export is not a producer action.
            if (runBridge && !RunPolicyPresentation.CanStartImportProducer(producerRoute))
            {
                if (!Retired()) status.Text = producerRouteReason;
                return;
            }
            if (plan is null || destination is null || Retired()) return;
            if (runBridge && !PassiveSourceExport.InspectIntel8080Add(plan).Eligible) return;
            ValidateDestination();
            if (destinationError is not null) { exportOutcome = "Export blocked: " + destinationError; return; }
            bridgeCancellation = runBridge ? CancellationTokenSource.CreateLinkedTokenSource(token) : null;
            CancellationToken actionToken = bridgeCancellation?.Token ?? token;
            UpdateExportState();
            try
            {
                ExportPlan currentPlan = plan; string currentDestination = destination; string? publication = acceptedPath();
                Intel8080BridgeLocalProfile? bridgeProfile = null;
                YosysWslRuntimeProfile? sandboxProfile = null;
                byte[]? projection = null;
                if (runBridge)
                {
                    if (sampleDirectory is null) throw new InvalidDataException("Intel 8080 Bridge setup folder was not found.");
                    bridgeProfile = await Intel8080BridgeLocalProfile.ReadAsync(Path.Combine(sampleDirectory, "intel8080-bridge-profile.local.json"), actionToken);
                    ExternalToolProfile tools = await ExternalToolProfileReader.ReadAsync(Path.Combine(sampleDirectory, "external-tools.local.json"), actionToken);
                    sandboxProfile = tools.YosysWslRuntime ?? throw new InvalidDataException("Pinned WSL sandbox profile is missing.");
                    if (!string.Equals(sandboxProfile.Distribution, bridgeProfile.Distribution, StringComparison.Ordinal))
                        throw new InvalidDataException("Bridge and WSL sandbox distributions differ.");
                    projection = await bridgeProfile.ReadPinnedProjectionAsync(actionToken);
                }
                string expected = PassiveSourceExport.DestinationPath(currentPlan, currentDestination);
                exportOutcome = "Export started. Expected output folder: " + expected;
                operationHistory.Add(exportOutcome);
                status.Text = "Exporting draft files…";
                resultText.Text = exportOutcome;
                string output = await Task.Run(() => PassiveSourceExport.WriteDraft(currentPlan, currentDestination, publication, actionToken), actionToken);
                if (!Retired())
                {
                    resultPath = output; copyResult.IsEnabled = true; openResult.IsEnabled = true;
                    resultText.Text = "Draft source export saved to: " + output;
                    exportOutcome = "Export completed. Output folder: " + output;
                    operationHistory.Add(exportOutcome);
                    status.Text = "Draft source export completed. CompilerHandoffBlocked.";
                    if (runBridge)
                    {
                        status.Text = "Running the pinned Intel 8080 ADD candidate in the isolated host…";
                        Intel8080DraftPreflight preflight = PassiveSourceExport.InspectIntel8080Add(currentPlan);
                        IReadOnlyDictionary<string, byte[]> inputTree = PassiveSourceExport.CreateIntel8080AddInputTree(currentPlan, projection!);
                        string candidate;
                        await using (Intel8080BridgeStagedRuntime staged = await Intel8080BridgeStagedRuntime.CreateAsync(bridgeProfile!.RuntimeDirectory,
                            bridgeProfile.RuntimeLock, bridgeProfile.RuntimeLockSha256, sandboxProfile!, bridgeProfile.NativeDirectory,
                            bridgeProfile.NativeFileSha256, actionToken))
                        {
                            IReadOnlyDictionary<string, byte[]> files = await staged.RunStagedAddAsync(inputTree, bridgeProfile.ProjectionSha256,
                                preflight.DraftManifestSha256!, true, actionToken);
                            actionToken.ThrowIfCancellationRequested();
                            ValidateDestination();
                            if (destinationError is not null) throw new InvalidDataException(destinationError);
                            candidate = await Intel8080BridgeCandidateWriter.WriteAsync(currentDestination, inputTree, files,
                                staged.ProducerAssemblySha256, actionToken);
                        }
                        if (Retired()) return;
                        operationHistory.Add("Intel 8080 ADD candidate saved: " + candidate);
                        resultText.Text = "Unqualified ADD sum candidate saved: " + candidate;
                        plan = null;
                        actionToken.ThrowIfCancellationRequested();
                        if (!await openCandidate(candidate, null, actionToken)) return;
                    }
                    else
                    {
                        plan = null;
                        actionToken.ThrowIfCancellationRequested();
                        if (!await openDraft(Path.Combine(output, "studio.project.json"), actionToken)) return;
                    }
                    if (!Retired()) closeAfterAction = true;
                }
            }
            catch (OperationCanceledException ex) { if (!Retired()) { exportOutcome = "Export cancelled: " + ex.Message; operationHistory.Add(exportOutcome); resultText.Text = exportOutcome; status.Text = "Export cancelled."; } }
            catch (Exception ex) when (ex is not (ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException)) { if (!Retired()) { exportOutcome = "Export failed: " + ex; operationHistory.Add(exportOutcome); resultText.Text = exportOutcome; ShowError(ex); } }
            finally { bridgeCancellation?.Dispose(); bridgeCancellation = null; if (!Retired()) UpdateExportState(); }
        }
        execution.SelectionChanged += (_, _) => UpdateExportState();
        coreTarget.SelectionChanged += (_, _) => UpdateExportState();
        resumeCoreStage.Checked += (_, _) => UpdateExportState();
        elastic.Checked += (_, _) => UpdateExportState();
        scalarV2.Checked += (_, _) => UpdateExportState();
        scalarV2.Unchecked += (_, _) => UpdateExportState();
        scalarMappingV3.Checked += (_, _) => { scalarMappingV4.IsChecked = false; UpdateExportState(); };
        scalarMappingV3.Unchecked += (_, _) => UpdateExportState();
        scalarMappingV4.Checked += (_, _) => { scalarMappingV3.IsChecked = false; UpdateExportState(); };
        scalarMappingV4.Unchecked += (_, _) => UpdateExportState();
        elastic.Unchecked += (_, _) => UpdateExportState();
        resumeCoreStage.Unchecked += (_, _) => UpdateExportState();
        useSchedule.Checked += (_, _) => UpdateExportState();
        useSchedule.Unchecked += (_, _) => UpdateExportState();
        async Task SaveCoreStageFileAsync(string name, ReadOnlyMemory<byte> bytes, CSharpHlsStageCheckpoint? parent = null)
        {
            string? directory = await PickFolder();
            if (directory is null || Retired()) return;
            string path = Path.Combine(directory, name);
            if (parent is not null)
            {
                CSharpHlsStageCheckpoint outer = new CSharpHlsStageCheckpoint(Path.GetFileNameWithoutExtension(name), bytes);
                string pin = await CSharpHlsProducerHost.ElasticParentAddressAsync(outer, token);
                if (pin != parent.Sha256) throw new InvalidDataException("Elastic RTL parent mismatch.");
                string target = Path.Combine(directory, pin + ".cw-stage");
                if (!File.Exists(target))
                {
                    if (await Task.Run(() => Convert.ToHexStringLower(SHA256.HashData(parent.Bytes.Span)), token) != pin)
                        throw new InvalidDataException("The RTL parent differs from its address.");
                    string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        await WriteReceiptAsync(temp, parent.Bytes, token);
                        token.ThrowIfCancellationRequested();
                        File.Move(temp, target);
                    }
                    finally { File.Delete(temp); }
                }
            }
            using StudioSecureFileTree? tree = parent is null ? null : CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureFileTree.Open(directory);
            using FileStream? heldParent = tree?.OpenRegularRead(parent!.Sha256 + ".cw-stage");
            if (heldParent is not null && (heldParent.Length != parent!.Bytes.Length ||
                Convert.ToHexStringLower(await SHA256.HashDataAsync(heldParent, token)) != parent.Sha256))
                throw new InvalidDataException("The saved RTL parent differs from its address.");
            string pending = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                await WriteReceiptAsync(pending, bytes, token);
                token.ThrowIfCancellationRequested();
                File.Move(pending, path);
                status.Text = "Core stage record saved to " + path;
            }
            finally
            {
                File.Delete(pending);
            }
        }
        saveCoreCheckpoint.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            if (lastCoreStage is { CheckpointBytes: { } bytes, CheckpointSha256: { } digest })
                await SaveCoreStageFileAsync(digest + ".cw-stage", bytes, lastCoreStage.Elastic?.RtlParent);
        });
        saveStageReport.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            if (lastCoreStage is { ProducerReport.IsEmpty: false } run)
                await SaveCoreStageFileAsync(run.StdoutSha256.ToLowerInvariant() + ".json", run.ProducerReport);
        });
        inspectReopened.Click += (_, _) => _ = RunActionAsync(() => InspectCoreRecordAsync(false));
        inspectModels.Click += (_, _) => _ = RunActionAsync(() => InspectCoreRecordAsync(true));
        inspectLoops.Click += (_, _) => _ = RunActionAsync(() => InspectCoreRecordAsync(true, ramLoops: true));
        async Task InspectCoreRecordAsync(bool models, bool ramLoops = false)
        {
            FileOpenPicker picker = new(window.AppWindow.Id);
            picker.FileTypeFilter.Add(".json");
            PickFileResult? file = await picker.PickSingleFileAsync();
            if (file is null || Retired()) return;
            TextBox digest = new TextBox { Header = "Independently supplied SHA-256", MaxLength = 64 };
            if (!await ConfirmAsync(new ContentDialog
            {
                XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                Title = models ? "Inspect Core SDK capabilities" : "Inspect historical stage only", Content = digest,
                PrimaryButtonText = "Check bytes", CloseButtonText = "Cancel"
            }, token)) return;
            string expected = digest.Text.Trim();
            if (expected.Length != 64 || !expected.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("A separate SHA-256 pin is required.");
            byte[] bytes = await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(file.Path,
                models ? 16384 : CSharpHlsReopenedStage.MaximumBytes, token);
            if (models)
            {
                if (!(await Task.Run(() => Convert.ToHexString(SHA256.HashData(bytes)), token)).Equals(expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Core capability digest mismatch.");
                if (ramLoops)
                {
                    StudioArchitectureCapabilities.RamLoopLimits limits = await Task.Run(() => StudioArchitectureCapabilities.ReadRamLoopV2(bytes), token);
                    if (Retired() || token.IsCancellationRequested) return;
                    results.Items.Clear();
                    results.Items.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
                        Text = $"RAM loop v2 · SingleFlight · {limits.MaximumEnabledEdges} logical enabled edges · {limits.MaximumPhysicalPhases} physical phases\n" +
                            $"Bank elements · SDK {limits.SdkMaximumBankElements} · published {limits.PublishedMaximumBankElements}\n" +
                            $"Int32 induction · common constant stride · inclusive comparisons · bounds {string.Join(", ", limits.Bounds)}\n" +
                            "One preheader per header · nested budget product(trips + 1) − 1 · conditional latches with forward exit\n" +
                            "Multiple latches exclude writeback overlap · cyclic helper continuation limited to unchecked Int32 left chains" });
                    status.Text = "SDK inventory only · invocation unavailable from this receipt · independent verification NotRun";
                    return;
                }
                IReadOnlyList<StudioArchitectureCapabilities.ExecutionModel> inventory = await Task.Run(() => StudioArchitectureCapabilities.ReadExecutionModels(bytes), token);
                if (Retired() || token.IsCancellationRequested) return;
                results.Items.Clear();
                foreach (StudioArchitectureCapabilities.ExecutionModel? model in inventory)
                    results.Items.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
                        Text = $"{model.Model} · {model.Scope} · {model.Progress}\nTiming source {model.TimingSource} · " +
                            $"fixed II {model.FixedInitiationInterval?.ToString() ?? "unspecified"} · profile {model.HardwareProfile ?? "unspecified"}" });
                status.Text = "SDK inventory only · modulo analytical certificates only · target measurements, publication and verification NotRun";
                return;
            }
            CSharpHlsReopenedStage view = await Task.Run(() => CSharpHlsReopenedStage.Inspect(bytes, expected, token), token);
            if (Retired() || token.IsCancellationRequested) return;
            string report = $"Historical receipt · {view.Format} · {view.Stop} · {view.Status}\n" +
                $"Run {view.Run} · invocation {view.Invocation}\nProject {view.Project} · ledger {view.Ledger} · generation {view.Generation?.ToString() ?? "absent"}\n" +
                $"Request {view.Request}\nSnapshot {view.Snapshot}\n" +
                $"{(view.PartialHwir ? "PartialHwir" : "HWIR")} {view.Hwir ?? "NotRun"} · RTL {view.Rtl ?? "Unavailable"}\n" +
                $"Composition {view.Composition ?? "Unavailable"}\n" +
                (view.Composition is not null && view.Roots.Count == 0 ? "Composition exceeds inline limit.\n" : "") +
                string.Join("\n", view.Roots) +
                "\nPublication and verification NotRun · no fresh Csc · authority not assessed";
            results.Items.Clear();
            results.Items.Add(new TextBlock { Text = report, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap });
            if (view.Mapping.Count > 0)
            {
                TextBlock lines = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
                Button previous = new Button { Content = "Previous bindings" };
                Button next = new Button { Content = "Next bindings" };
                int offset = 0;
                void ShowPage(int start)
                {
                    if (Retired() || start < 0 || start >= view.Mapping.Count) return;
                    offset = start;
                    previous.IsEnabled = offset > 0;
                    next.IsEnabled = offset + 20 < view.Mapping.Count;
                    lines.Text = string.Join("\n", view.Mapping.Skip(offset).Take(20));
                }
                previous.Click += (_, _) => ShowPage(offset - 20);
                next.Click += (_, _) => ShowPage(offset + 20);
                ShowPage(0);
                if (view.Mapping.Count > 20) results.Items.Add(TwoButtons(previous, next));
                results.Items.Add(lines);
            }
            status.Text = "Historical stage inspected. Workspace unchanged.";
        }
        saveResumeInput.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            if (lastCoreStage is not { Elastic: null, MemoryBirCheckpointSha256: null, StageKeys.Count: >= 2,
                    ScheduleInputSha256: { Length: 64 } digest } origin ||
                origin.StageKeys[0].Stage != "Semantic" || origin.StageKeys[1].Stage != "BIR" ||
                coreTarget.SelectedItem is not CSharpHlsStopStage stop) return;
            FileOpenPicker picker = new(window.AppWindow.Id);
            picker.FileTypeFilter.Add(".json");
            string? path = (await picker.PickSingleFileAsync())?.Path;
            if (path is null || Retired()) return;
            byte[] schedule = await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(path,
                StudioArchitectureCapabilities.MaximumResumeScheduleBytes, token);
            ScalarResumeRequest selection = new ScalarResumeRequest(origin.RequestSha256, origin.StageKeys[0].Sha256,
                origin.StageKeys[1].Sha256, stop, new(schedule, digest, stop == CSharpHlsStopStage.Rtl), requestedMode);
            (byte[]? bytes, string? pin) = await Task.Run(() =>
            {
                byte[] encoded = ScalarResumeRoute.EncodeSelection(selection, token);
                return (encoded, Convert.ToHexStringLower(SHA256.HashData(encoded)));
            }, token);
            if (Retired() || !ReferenceEquals(origin, lastCoreStage) || !Equals(coreTarget.SelectedItem, stop)) return;
            await SaveCoreStageFileAsync(pin + ".scalar-resume.json", bytes);
        });
        saveCoreSchedule.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            if (lastCoreStage?.StoredSchedule is { } schedule)
                await SaveCoreStageFileAsync(schedule.StageKey + ".cw-schedule", schedule.Bytes);
        });
        TextBlock ramDetails = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        ComboBox ramVariants = new ComboBox { Header = "RAM variant catalog", HorizontalAlignment = HorizontalAlignment.Stretch };
        TextBlock ramComparison = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        StackPanel ramPanel = new StackPanel { Spacing = 6 };
        ramPanel.Children.Add(ramVariants);
        ramPanel.Children.Add(ramComparison);
        ramPanel.Children.Add(new ScrollViewer { Content = ramDetails, MaxHeight = 320 });
        Expander ramReport = new Expander { Header = "RAM architecture and loop evidence", Visibility = Visibility.Collapsed,
            Content = ramPanel };
        TextBlock structuralText = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Expander structuralPanel = new Expander { Header = "Last structural search · import session only",
            Visibility = Visibility.Collapsed, Content = new ScrollViewer { Content = structuralText, MaxHeight = 360 } };
        List<RamArchitecturePresentation> ramHistory = new List<RamArchitecturePresentation>();
        void SelectRamResult()
        {
            int index = ramVariants.SelectedIndex;
            if ((uint)index >= (uint)ramHistory.Count) return;
            RamArchitecturePresentation selectedRam = ramHistory[index];
            ramDetails.Text = selectedRam.Details;
            ramComparison.Text = selectedRam.Compare(ramHistory);
        }
        ramVariants.SelectionChanged += (_, _) => SelectRamResult();
        void AddRamResult(RamArchitecturePresentation entry)
        {
            ramVariants.SelectedIndex = -1;
            int prior = ramHistory.FindIndex(item => item.Manifest == entry.Manifest && item.Runtime == entry.Runtime);
            if (prior >= 0)
            {
                ramHistory.RemoveAt(prior);
                ramVariants.Items.RemoveAt(prior);
            }
            ramHistory.Insert(0, entry);
            ramVariants.Items.Insert(0, entry.Label);
            if (ramHistory.Count > 8)
            {
                ramHistory.RemoveAt(8);
                ramVariants.Items.RemoveAt(8);
            }
            ramVariants.SelectedIndex = 0;
            SelectRamResult();
            ramReport.Visibility = Visibility.Visible;
            ramReport.IsExpanded = true;
        }
        Button openRamVariant = new Button { Content = "Open saved RAM variant…" };
        Button inspectRamVariant = new Button { Content = "Inspect RAM package / manage HB retention…" };
        openRamVariant.Click += (_, _) => _ = RunActionAsync(() => ReadPackageAsync(true));
        inspectRamVariant.Click += (_, _) => _ = RunActionAsync(() => ReadPackageAsync(false));
        async Task ReadPackageAsync(bool activate)
        {
            FileOpenPicker picker = new FileOpenPicker(window.AppWindow.Id);
            picker.FileTypeFilter.Add(".cw-ram");
            PickFileResult? file = await picker.PickSingleFileAsync();
            if (file is null || Retired()) return;
            string path = file.Path;
            CSharpHlsSavedRamVariant saved = await Task.Run(() => CSharpHlsProducerHost.OpenRamVariantAsync(path, token), token);
            if (!Retired())
            {
                RamArchitecturePresentation entry = RamArchitecturePresentation.Capture(saved.Result, saved.Architecture, saved.Loop, saved.Receipt);
                if (activate)
                {
                    if (saved.RecordSha256 is not { Length: 64 } recordPin)
                        throw new InvalidDataException("Missing RAM package identity.");
                    bool opened = await openCandidate(path, recordPin, token);
                    if (Retired()) return;
                    if (opened) AddRamResult(entry with { Details = $"Root {saved.RootId}\nPackage {recordPin}\n{entry.Details}" });
                    status.Text = opened ? "Opened saved RAM candidate · verification NotRun" :
                        "RAM package refused or superseded · previous workspace retained";
                    return;
                }
                string retention = "Local catalog · cached checkpoints are not authoritative HB retention";
                if (saved.BridgePin is { } pin)
                {
                    retention = $"HB locator · {pin.SourceProjectId} → {pin.VariantProjectId} · {pin.RetentionId}";
                    try
                    {
                        // OpenRamVariantAsync already reacquired the authoritative closure.
                        retention += " · reacquired on open";
                        if (!Retired() && await ConfirmAsync(new ContentDialog
                        {
                            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                            Title = "Retained RAM variant",
                            Content = new TextBlock { TextWrapping = TextWrapping.Wrap,
                                Text = $"{retention}\nCapture {pin.CaptureSha256}\nGraph {pin.CompilerGraphSha256}\n" +
                                    string.Join("\n", pin.Roots.Select(x => $"{x.Stage} {x.StageKeySha256}")) +
                                    "\nRelease removes this HB pin. Saved files remain, but reopen and resume are blocked until authoritative ownership is restored. Authoritative resume will be blocked." },
                            DefaultButton = ContentDialogButton.Close, CloseButtonText = "Keep retained",
                            PrimaryButtonText = "Release this HB pin"
                        }, token))
                        {
                            if (saved.RecordSha256 is not { Length: 64 } approvedRecord)
                                throw new InvalidDataException("Missing approved RAM record pin.");
                            CSharpHlsSavedRamVariant current = await CSharpHlsProducerHost.OpenRamVariantAsync(file.Path, token, approvedRecord);
                            if (!CSharpHlsVariantPin.SameLocator(current.BridgePin, pin) ||
                                current.Receipt.ManifestSha256 != saved.Receipt.ManifestSha256)
                                throw new InvalidDataException("RAM variant changed during release approval. Reopen the current package.");
                            token.ThrowIfCancellationRequested();
                            if (Retired()) return;
                            await CSharpHlsProducerHost.ReleaseRamVariantAsync(current, token);
                            retention += " · released";
                        }
                    }
                    catch (BridgeRetentionException error) { retention += " · " + error.Message; }
                }
                if (!Retired()) AddRamResult(entry with { Details = $"Root {saved.RootId}\n{retention}\n{entry.Details}" });
            }
        }
        async Task<CSharpHlsProducerHost.ArchitectureSearchResult?> SearchAsync(CSharpHlsProducerRuntimeProfile producer, YosysWslRuntimeProfile host,
            byte[] request, CSharpHlsMemoryBirInput? memory, CSharpHlsScheduledInput? schedule,
            string scope, CancellationToken ct, CSharpHlsProjectCaptureHostReceipt? captureReceipt = null)
        {
            CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
            await using CSharpHlsProducerRunPreview preview = await Task.Run(() => CSharpHlsProducerHost.PrepareAsync(
                producer, host, request, ct, captureReceipt, scheduled: schedule, memoryBir: memory, requestedMode: requestedMode), ct);
            string input = await Task.Run(preview.DescribeRequest, ct);
            if (Retired() || !await ConfirmAsync(new ContentDialog
            {
                XamlRoot = ((FrameworkElement)window.Content).XamlRoot, Title = "Approve Core architecture search",
                Content = new ScrollViewer { MaxHeight = 420, Content = new TextBlock { TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true, Text = $"{scope}\n{input}\nRequest {preview.RequestSha256}\nImage {preview.ProducerImageSha256}\nSource {preview.ProducerSourceSnapshotSha256}\nRuntime {preview.ProducerIdentitySha256}\n{preview.Boundary}\nProbe architecture-capabilities/v1 and run once if supported. No publication or verification." } },
                PrimaryButtonText = "Probe and run once", CloseButtonText = "Cancel"
            }, ct) || Retired()) return null;
            ct.ThrowIfCancellationRequested();
            coreStageActivity.Text = "Checking Core architecture capabilities and running approved search…";
            return await Task.Run(() => CSharpHlsProducerHost.SearchArchitectureAsync(preview, preview.ApproveOnce(), ct), ct);
        }

        runRamRequest.Click += (_, _) => _ = RunProducerActionAsync(async () =>
        {
            if (sampleDirectory is null || !producerRouteAvailable || !coreHlsProfileFilesPresent) return;
            using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            producerCancellation = lifetime;
            CancellationToken actionToken = lifetime.Token;
            UpdateExportState();
            try
            {
                string? checkpointPin = null;
                async Task<byte[]?> PickAsync(string extension, int limit)
                {
                    FileOpenPicker picker = new FileOpenPicker(window.AppWindow.Id);
                    picker.FileTypeFilter.Add(extension);
                    string? path = (await picker.PickSingleFileAsync())?.Path;
                    if (path is null || Retired()) return null;
                    byte[] data = await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(path, limit, actionToken);
                    if (extension == ".cw-stage")
                        checkpointPin = await Task.Run(() => Convert.ToHexStringLower(SHA256.HashData(data)), actionToken);
                    if (extension == ".cw-stage" &&
                        !string.Equals(Path.GetFileNameWithoutExtension(path), checkpointPin, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("RAM input changed or checkpoint digest differs from its filename.");
                    return data;
                }
                CheckBox fromCapture = new CheckBox { Content = "Build request from evaluated capture and RAM semantic context" };
                CSharpHlsProjectCaptureHostReceipt? retained = projectSnapshot.Receipt;
                CheckBox fromProject = new CheckBox
                {
                    Content = retained is null ? "No project capture retained" :
                        $"Reuse frozen {retained.ProjectRelativePath} · {retained.TargetFramework} / {retained.Configuration} · ignore disk changes",
                    IsEnabled = retained is not null && coreProjectCaptureAvailable
                };
                fromProject.Checked += (_, _) => fromCapture.IsChecked = false;
                fromCapture.Checked += (_, _) => fromProject.IsChecked = false;
                ComboBox target = new ComboBox { Header = "RAM target" };
                target.Items.Add("Candidate publication with RTL");
                target.Items.Add("BIR checkpoint");
                target.Items.Add("Explore from BIR · HWIR only");
                target.SelectedIndex = 0;
                ComboBox policy = new ComboBox { Header = "Physical allocation" };
                string?[] opcodes = [null, "add", "mul", "add,mul", "mul3"];
                foreach (string label in new[] { "Dedicated", "Shared ADD", "Shared MUL", "Shared ADD and MUL", "Multi-cycle MUL" })
                    policy.Items.Add(label);
                policy.Items.Add("Explicit ADD and MUL capacity");
                policy.SelectedIndex = 0;
                TextBox capacity = new TextBox { Header = "Capacity policy", PlaceholderText = "add2,mul2", MaxLength = 64,
                    Visibility = Visibility.Collapsed };
                void UpdateAllocationSelection()
                {
                    policy.IsEnabled = target.SelectedIndex == 0;
                    capacity.Visibility = policy.IsEnabled && policy.SelectedIndex == opcodes.Length
                        ? Visibility.Visible : Visibility.Collapsed;
                }
                target.SelectionChanged += (_, _) => UpdateAllocationSelection();
                policy.SelectionChanged += (_, _) => UpdateAllocationSelection();
                CheckBox resume = new CheckBox { Content = "Resume a pinned BIR checkpoint (.cw-stage)" };
                CheckBox frontendPinned = new CheckBox { Content = "Include frontend input pin (BIR snapshot v2)" };
                StackPanel options = new StackPanel { Spacing = 8 };
                options.Children.Add(fromCapture);
                options.Children.Add(fromProject);
                options.Children.Add(target);
                options.Children.Add(policy);
                options.Children.Add(capacity);
                options.Children.Add(resume);
                options.Children.Add(frontendPinned);
                ComboBox birSource = new ComboBox { Header = "Search input", SelectedIndex = -1 };
                birSource.Items.Add("Open a pinned BIR checkpoint");
                birSource.Items.Add("Build a fresh BIR with separate approval");
                CSharpHlsStageObservation? previousBir = lastCoreStage is { MemoryBirCheckpointBytes: not null, MemoryBirCheckpointSha256: not null }
                    ? lastCoreStage : null;
                CheckBox reusePreviousBir = new CheckBox { Content = "Replay the last BIR checkpoint" };
                reusePreviousBir.Checked += (_, _) => resume.IsChecked = false;
                resume.Checked += (_, _) => reusePreviousBir.IsChecked = false;
                options.Children.Add(reusePreviousBir);
                if (previousBir is not null) birSource.Items.Add($"Reuse selected BIR · {previousBir.Invocation}");
                birSource.SelectedIndex = previousBir is null ? 0 : 2;
                options.Children.Add(birSource);
                TextBox memorySnapshotPin = new TextBox
                {
                    Header = "Semantic snapshot SHA-256 for a snapshot-bound checkpoint",
                    MaxLength = 64
                };
                options.Children.Add(memorySnapshotPin);
                CheckBox saveVariant = new CheckBox { Content = "Save and open cyclic RAM variant after compilation" };
                options.Children.Add(saveVariant);
                CheckBox retainBridge = new CheckBox { Content = $"Retain exact HB checkpoints · {CSharpHlsProducerHost.BridgeStatus}",
                    IsEnabled = false };
                saveVariant.Checked += (_, _) => retainBridge.IsEnabled = CSharpHlsProducerHost.BridgeStatus == BridgeRetentionStatus.Ready;
                saveVariant.Unchecked += (_, _) => { retainBridge.IsChecked = false; retainBridge.IsEnabled = false; };
                options.Children.Add(retainBridge);
                TextBox ranges = new TextBox { Header = "ADD min-max, MUL min-max · up to 256 pairs", Text = "1-2,1-2", MaxLength = 48 };
                TextBox limits = new TextBox { Header = "All HWIR ADD,MUL operator budgets (optional)", PlaceholderText = "4,2", MaxLength = 21 };
                CheckBox useV3 = new CheckBox { Content = "Enable explicit structural search and exact staged publication when supported (unchecked uses configured format)" };
                TextBox policies = new TextBox { Header = "Explicit physical policies", Text = "add1,mul1", MaxLength = 4096 };
                TextBox maxEdges = new TextBox { Header = "Maximum completion enabled edges", PlaceholderText = "Unbounded", MaxLength = 9 };
                TextBox maxIi = new TextBox { Header = "Maximum initiation interval", PlaceholderText = "Unbounded", MaxLength = 9 };
                TextBox timeBudget = new TextBox { Header = "Host search time budget (seconds, 1–300)", PlaceholderText = "Host default", MaxLength = 3 };
                policies.Visibility = maxEdges.Visibility = maxIi.Visibility = timeBudget.Visibility = Visibility.Collapsed;
                options.Children.Add(useV3);
                TextBox priorityOrder = new TextBox { Header = "Optional ranked RTL preview · ordered objectives",
                    PlaceholderText = "maximumEnabledEdges,registers,muxes", MaxLength = 512,
                    Description = "Use distinct Core objective names. Leave empty for manual resume. Exact publication requires a separate approval after ranking." };
                options.Children.Add(priorityOrder);
                CheckBox publishRanking = new CheckBox { Content = new TextBlock { TextWrapping = TextWrapping.Wrap,
                    Text = "Require ram-ranked-publication-v1 with ranking lineage. Only staged winners are eligible. No fallback." } };
                options.Children.Add(publishRanking);
                CheckBox publishCandidatePin = new CheckBox { Content = "Include exact candidate identity for external target review" };
                options.Children.Add(publishCandidatePin);
                options.Children.Add(policies);
                options.Children.Add(maxEdges);
                options.Children.Add(maxIi);
                options.Children.Add(timeBudget);
                options.Children.Add(ranges);
                options.Children.Add(limits);
                void UpdateSearch()
                {
                    bool batch = target.SelectedIndex == 2;
                    ranges.Visibility = limits.Visibility = batch ? Visibility.Visible : Visibility.Collapsed;
                    useV3.Visibility = batch ? Visibility.Visible : Visibility.Collapsed;
                    policies.Visibility = maxEdges.Visibility = maxIi.Visibility = timeBudget.Visibility = batch && useV3.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                    if (batch && useV3.IsChecked == true) ranges.Visibility = Visibility.Collapsed;
                    priorityOrder.Visibility = policies.Visibility;
                    publishRanking.Visibility = priorityOrder.Visibility;
                    publishRanking.IsEnabled = policies.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(priorityOrder.Text);
                    if (!publishRanking.IsEnabled) publishRanking.IsChecked = false;
                    publishCandidatePin.Visibility = priorityOrder.Visibility;
                    publishCandidatePin.IsEnabled = policies.Visibility == Visibility.Visible &&
                        publishRanking.IsChecked != true && requestedMode is null;
                    if (!publishCandidatePin.IsEnabled) publishCandidatePin.IsChecked = false;
                    resume.Visibility = batch ? Visibility.Collapsed : Visibility.Visible;
                    reusePreviousBir.Visibility = target.SelectedIndex == 1 && previousBir?.Stage == CSharpHlsStopStage.Bir
                        ? Visibility.Visible : Visibility.Collapsed;
                    frontendPinned.Visibility = target.SelectedIndex == 1 && resume.IsChecked != true && reusePreviousBir.IsChecked != true
                        ? Visibility.Visible : Visibility.Collapsed;
                    birSource.Visibility = batch ? Visibility.Visible : Visibility.Collapsed;
                    memorySnapshotPin.Visibility = (batch ? birSource.SelectedIndex == 0 : resume.IsChecked == true)
                        ? Visibility.Visible : Visibility.Collapsed;
                    saveVariant.IsEnabled = target.SelectedIndex != 1;
                    if (!saveVariant.IsEnabled) saveVariant.IsChecked = false;
                }
                useV3.Checked += (_, _) => UpdateSearch();
                priorityOrder.TextChanged += (_, _) => UpdateSearch();
                publishRanking.Checked += (_, _) => UpdateSearch();
                publishRanking.Unchecked += (_, _) => UpdateSearch();
                useV3.Unchecked += (_, _) => UpdateSearch();
                target.SelectionChanged += (_, _) => UpdateSearch();
                resume.Checked += (_, _) => UpdateSearch();
                resume.Unchecked += (_, _) => UpdateSearch();
                birSource.SelectionChanged += (_, _) => UpdateSearch();
                reusePreviousBir.Checked += (_, _) => UpdateSearch();
                reusePreviousBir.Unchecked += (_, _) => UpdateSearch();
                UpdateSearch();
                options.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap,
                    Text = "Choose a RAM request JSON or select capture first, then semantic context. Ranked publication checks the cyclic bank limit of the pinned runtime. Sharing requires a compatible cyclic FSM." });
                if (!await ConfirmAsync(new ContentDialog { XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                    Title = "RAM architecture", Content = new ScrollViewer { Content = options, MaxHeight = 440 }, PrimaryButtonText = "Choose inputs", CloseButtonText = "Cancel" }, actionToken)) return;
                bool bir = target.SelectedIndex == 1;
                bool replayPreviousBir = bir && reusePreviousBir.Visibility == Visibility.Visible && reusePreviousBir.IsChecked == true;
                bool captureFrontendPin = bir && !replayPreviousBir && resume.IsChecked != true && frontendPinned.IsChecked == true;
                bool batch = target.SelectedIndex == 2;
                StudioRamSearch? search = null;
                StudioRamIntent? structuralIntent = batch && useV3.IsChecked == true
                    ? ParseStructuralIntent(policies.Text, limits.Text, maxEdges.Text, maxIi.Text) : null;
                StudioRamBudget? budget = structuralIntent?.Budget;
                string? ranking = structuralIntent is null || string.IsNullOrWhiteSpace(priorityOrder.Text)
                    ? null : CompilerExplorationIntent.RankedRam.ParsePriorities(priorityOrder.Text);
                if (batch && structuralIntent is null) (search, budget) = ParseSearch(ranges.Text, limits.Text);
                TimeSpan? searchTime = structuralIntent is not null && ParseBound(timeBudget.Text) is { } seconds
                    ? seconds <= 300 ? TimeSpan.FromSeconds(seconds) : throw new InvalidDataException("Host search budget exceeds 300 seconds.") : null;
                bool retainBir = !bir && !batch && saveVariant.IsChecked == true;
                string? opcode = bir || batch ? null : policy.SelectedIndex == opcodes.Length ? capacity.Text : opcodes[policy.SelectedIndex];
                if (!bir && !batch && policy.SelectedIndex == opcodes.Length && StudioRamChannelCapacity.Parse(opcode) is null)
                    throw new InvalidDataException("Enter concrete positive ADD and MUL capacities in the form add2,mul2.");
                bool reuseProject = fromProject.IsChecked == true;
                byte[]? selectedInput = reuseProject ? null : await PickAsync(".json", CSharpHlsProducerHost.MaximumRequestBytes);
                if (!reuseProject && selectedInput is null) return;
                CSharpHlsStageCheckpoint? checkpoint = null;
                CSharpHlsStageObservation? origin = replayPreviousBir || batch && birSource.SelectedIndex == 2 ? previousBir : null;
                if (batch ? birSource.SelectedIndex == 0 : resume.IsChecked == true)
                {
                    if (await PickAsync(".cw-stage", 64 * 1024 * 1024) is not { } bytes) return;
                    string snapshotPin = memorySnapshotPin.Text.Trim();
                    checkpoint = new(checkpointPin!, bytes)
                    {
                        ExpectedMemorySnapshotSha256 = snapshotPin.Length == 0 ? null : snapshotPin
                    };
                }
                CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(Path.Combine(sampleDirectory, "csharp-hls-producer.local.json"), actionToken);
                ExternalToolProfile external = await ExternalToolProfileReader.ReadAsync(Path.Combine(sampleDirectory, "external-tools.local.json"), actionToken);
                YosysWslRuntimeProfile host = external.YosysWslRuntime ?? throw new InvalidDataException("Pinned WSL sandbox profile is missing.");
                CSharpHlsProducerRuntimeProfile producer = local.ToRuntimeProfile() with { EnableStageCheckpoints = batch || bir || retainBir || checkpoint is not null,
                    RamStructuralFormat = batch && useV3.IsChecked == true &&
                        local.RamStructuralFormat is not (StudioRamPortLineage.Format or StudioRamStructuralV5.Format or
                            StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2)
                        ? StudioRamStructuralCapabilities.V3 : local.RamStructuralFormat };
                if (host.Distribution != producer.Distribution) throw new InvalidDataException("Core and sandbox distributions differ.");
                CSharpHlsProjectCaptureHostReceipt? captureReceipt = null;
                byte[] request;
                if (reuseProject || fromCapture.IsChecked == true)
                {
                    if (await PickAsync(".json", CSharpHlsProducerHost.MaximumSemanticContextBytes) is not { } context) return;
                    CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
                    byte[] capture;
                    string capturePin;
                    if (reuseProject)
                    {
                        if (retained is null || !ReferenceEquals(retained, projectSnapshot.Receipt))
                            throw new InvalidDataException("The selected project capture is no longer available.");
                        CSharpHlsProjectCaptureRun frozen = await projectSnapshot.ReopenAsync(local.ToCaptureRuntimeProfile(), workspaceRoot,
                            retained.ProjectRelativePath, retained.TargetFramework, retained.Configuration, actionToken);
                        capture = frozen.CaptureBytes;
                        captureReceipt = frozen.HostReceipt;
                        capturePin = frozen.CaptureSha256;
                        if (await Task.Run(() => CSharpHlsGeneratorRouteHost.ClassifyCapture(capture), actionToken)
                            is CSharpHlsGeneratorRouteNeed.RequiredForRoot or CSharpHlsGeneratorRouteNeed.RequiredForProjectGraph)
                            throw new InvalidDataException("RAM replay requires a separately approved generator route for this project.");
                    }
                    else
                    {
                        capture = selectedInput!;
                        capturePin = await Task.Run(() => Convert.ToHexStringLower(SHA256.HashData(capture)), actionToken);
                    }
                    if (!await ApproveRequestAsync(producer, capturePin, context, actionToken, reuseProject)) return;
                    await using CSharpHlsProducerRunPreview derived = await Task.Run(() =>
                    {
                        // Architecture choices stay outside the original request. A failed
                        // renewal must never fall through to a newly prepared request.
                        if (reuseProject && projectSnapshot.ForReplay(context, captureReceipt!) is { } live)
                            return live.PrepareAsync(producer, host, captureReceipt!, null, actionToken, requestedMode);
                        return CSharpHlsProducerHost.PrepareFromCaptureAsync(producer, host,
                            capture, capturePin, context, actionToken, captureReceipt, requestedMode: requestedMode);
                    }, actionToken);
                    if (Retired()) return;
                    request = await Task.Run(derived.CopyRequestBytes, actionToken);
                }
                else request = selectedInput!;
                string ramInput = await Task.Run(() => RamArchitecturePresentation.DescribeInput(request, batch), actionToken);
                if (captureReceipt is not null)
                    ramInput += $"\nFrozen project {captureReceipt.ProjectRelativePath} · {captureReceipt.TargetFramework} / {captureReceipt.Configuration}\nCapture {captureReceipt.CaptureSha256}";
                if (origin is not null)
                {
                    if (!string.Equals(origin.RequestSha256, await Task.Run(() =>
                        Convert.ToHexStringLower(SHA256.HashData(request)), actionToken), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The selected BIR belongs to a different request. Choose its original request or build a fresh BIR.");
                    checkpoint = origin.Stage == CSharpHlsStopStage.Bir ? origin.GetMemoryBirReplayCheckpoint() :
                        new(origin.MemoryBirCheckpointSha256!, origin.MemoryBirCheckpointBytes!);
                }
                CSharpHlsMemoryBirInput intent = new CSharpHlsMemoryBirInput(bir, checkpoint) { SharedOpcode = opcode, RetainBir = retainBir,
                    CaptureFrontendPinnedCheckpoint = captureFrontendPin,
                    Search = search, Budget = search is null ? null : budget,
                    Intent = structuralIntent, SearchTimeBudget = searchTime };
                string allocation = intent.Intent is { } explicitIntent ? $"Structural v3 · {explicitIntent.Argument()} · max edges {explicitIntent.MaximumEnabledEdges} · max II {explicitIntent.MaximumInitiationInterval} · budget {budget?.Argument() ?? "none"} · host time {intent.SearchTimeBudget?.TotalSeconds.ToString() ?? "default"} s" : search is null ? (bir ? "NotRun" : opcode ?? "dedicated") :
                    $"Check Core capabilities, then explore dedicated, shared ADD/MUL, mul3 + {search.Argument()} · operator budget {budget?.Argument() ?? "none"} · no publication";
                Task<bool> Approve(CSharpHlsProducerRunPreview preview) => DispatchAsync<bool>(dispatcher, actionToken, async () =>
                {
                    if (Retired() || actionToken.IsCancellationRequested) return false;
                    preview.BindPublicationSession(publicationSession);
                    if (origin is not null && (origin.ProducerRuntimeIdentitySha256 != preview.ProducerIdentitySha256 ||
                        origin.SystemRuntimeIdentitySha256 != preview.SystemIdentitySha256 ||
                        origin.ProducerImageSha256 != preview.ProducerImageSha256 ||
                        origin.ProducerSourceSnapshotSha256 != preview.ProducerSourceSnapshotSha256 ||
                        origin.FirtoolRuntimeIdentitySha256 != preview.FirtoolRuntimeIdentitySha256))
                        throw new InvalidDataException("BIR runtime revision changed. Select a compatible runtime or build a fresh BIR.");
                    ContentDialog approval = new ContentDialog { XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                        Title = "Approve RAM compilation", PrimaryButtonText = "Run once", CloseButtonText = "Cancel",
                        Content = new ScrollViewer { MaxHeight = 360, Content = new TextBlock { TextWrapping = TextWrapping.Wrap,
                            Text = $"{ramInput}\nLegacyStrict · {preview.RamApprovalSummary}\nAllocation · {(preview.RamIntent?.StopAfterBir == true ? "NotRun" : allocation)}\nRequest {preview.RequestSha256}\nBIR checkpoint {checkpoint?.Sha256 ?? (retainBir ? "Retain from this run" : "none")}\nProducer {preview.ProducerImageSha256}\nSource {preview.ProducerSourceSnapshotSha256}\nRuntime {preview.ProducerIdentitySha256}\nIsolation {preview.Boundary}" } } };
                    bool accepted = await ConfirmAsync(approval, actionToken);
                    if (accepted) coreStageActivity.Text = "RAM · Running · " +
                        (preview.RamIntent?.StopAfterBir == true ? "BIR" : preview.StructuralContract is null ? "RTL candidate" : "HWIR search");
                    return accepted;
                });
                coreStageActivity.Text = "RAM · Preparing approved inputs";
                if (batch)
                {
                    if (birSource.SelectedIndex == 1)
                    {
                        (CSharpHlsStageObservation? Stage, CSharpHlsProducerRun? Run) prefix = await CSharpHlsBuildCoordinator.RunMemoryAsync(producer, host, request,
                            new(true), Approve, actionToken, requestedMode, captureReceipt);
                        actionToken.ThrowIfCancellationRequested();
                        if (Retired() || prefix.Stage is null) return;
                        origin = prefix.Stage;
                        if (origin is not { MemoryBirCheckpointBytes: { } bytes, MemoryBirCheckpointSha256: { } digest })
                            throw new InvalidDataException("Core returned no retained BIR.");
                        ShowCoreStage(origin);
                        checkpoint = new(digest, bytes);
                        intent = intent with { ResumeCheckpoint = checkpoint };
                    }
                    CancellationTokenSource searchStop = new CancellationTokenSource();
                    bool cooperative = producer.RamStructuralFormat == StudioRamFoldedSearchV1.FormatV2;
                    if (cooperative) ramSearchStop = searchStop;
                    CSharpHlsProducerHost.RamExplorationRun? run;
                    bool stopRequested;
                    try
                    {
                        run = await CSharpHlsBuildCoordinator.ExploreMemoryAsync(producer, host, request, intent, Approve,
                            actionToken, requestedMode, report => DispatchAsync<StudioRamStructuralReport.Variant?>(dispatcher, actionToken, async () =>
                            {
                                if (ReferenceEquals(ramSearchStop, searchStop))
                                {
                                    ramSearchStop = null;
                                    stopRamSearch.IsEnabled = false;
                                }
                                if (origin is not null && !string.Equals(origin.SnapshotSha256, report.SnapshotSha256, StringComparison.OrdinalIgnoreCase))
                                    throw new InvalidDataException("Structural search differs from the BIR semantic snapshot.");
                                return Retired() || searchStop.IsCancellationRequested || report.Variants.IsEmpty || ranking is not null
                                    ? null : await SelectStructuralVariantAsync(window, report, actionToken);
                            }), captureReceipt, cooperative ? searchStop.Token : default, cooperative ? () =>
                            {
                                dispatcher.TryEnqueue(() =>
                                {
                                    if (Retired() || actionToken.IsCancellationRequested || !ReferenceEquals(ramSearchStop, searchStop) || searchStop.IsCancellationRequested) return;
                                    stopRamSearch.IsEnabled = true;
                                    coreStageActivity.Text = "Folded RAM · Search running · Stop returns completed progress";
                                });
                            } : null);
                    }
                    finally
                    {
                        if (ReferenceEquals(ramSearchStop, searchStop))
                        {
                            ramSearchStop = null;
                            stopRamSearch.IsEnabled = false;
                        }
                        stopRequested = searchStop.IsCancellationRequested;
                        searchStop.Dispose();
                    }
                    actionToken.ThrowIfCancellationRequested();
                    if (Retired()) return;
                    if (run is null) { coreStageActivity.Text = "RAM · Cancelled before execution"; return; }
                    structuralText.Text = RamArchitecturePresentation.DescribeExploration(run);
                    structuralPanel.Visibility = Visibility.Visible;
                    structuralPanel.IsExpanded = true;
                    coreStageActivity.Text = run.FoldedSearch is { IsPartial: true } partial
                        ? $"Folded RAM · {partial.Status} · {partial.CompletedCount}/{partial.TotalCount} alternatives · Publication NotRun"
                        : $"RAM · {run.SearchStatus} · HWIR search · Publication NotRun";
                    if (run.FoldedSearch?.IsPartial == true || stopRequested) return;
                    if (ranking is not null && run.ReportV3 is { } prior && !prior.Variants.IsEmpty)
                    {
                        CSharpHlsProducerHost.ArchitectureSearchResult? ranked = await SearchAsync(producer, host, request,
                            intent with { RankedPriorities = ranking, RankedBaseline = run }, null,
                            $"ram-ranked-v1 · RTL CandidateOnly\nPriorities {ranking}\n{allocation}\nBIR {prior.BirCheckpointSha256}\nSnapshot {prior.SnapshotSha256}",
                            actionToken, captureReceipt);
                        if (Retired() || actionToken.IsCancellationRequested) return;
                        if (ranked is not null) structuralText.Text = ranked.Summary + "\n\n" + structuralText.Text;
                        coreStageActivity.Text = ranked is null ? "Ranking cancelled · v3 retained" : "Core ranking · publication NotRun";
                        if (ranked?.ExactPlan is not { } exact) return;
                        intent = new(false, checkpoint) { SelectedPlan = exact, SharedOpcode = exact.Row.Metrics.SharedOpcode,
                            PublishRanking = publishRanking.IsChecked == true };
                        allocation = $"Exact Core selection · {exact.Row.Selection} · priorities {ranking}\nRanked report {exact.RankedReportSha256}\nExpected RTL {exact.RankedRtlSha256}\nSeparate publication approval";
                        allocation += intent.PublishRanking
                            ? "\nProbe ram-ranked-publication-v1 and publish with ranking lineage only if supported."
                            : "\nPhysical replay only. Ranking lineage will not be published.";
                    }
                    else
                    {
                        if (run.SelectedPlan is not { } selectedPlan) return;
                        StudioRamStructuralReport.Variant selected = selectedPlan.Row;
                        if (run.CanResumeFolded && run.FoldedSearch?.Alternatives.Single(row => row.Selection == selected.Selection) is { } folded)
                        {
                            (bool Accepted, CSharpHlsStopStage? Stop, bool PublishReview) replay = await SelectFoldedReplayAsync(window, folded, actionToken, allowPublication: true);
                            if (!replay.Accepted || Retired() || actionToken.IsCancellationRequested) return;
                            if (replay.PublishReview)
                            {
                                allocation = RamArchitecturePresentation.DescribeFoldedAlternative(folded) +
                                    $"\nFinal RTL publication with candidate review identity · certificate {folded.CertificateSha256} · HWIR {folded.LoweredHwirSha256} · mapping {folded.MappingSha256}";
                                intent = run.ResumeFoldedPublication(checkpoint!);
                                (CSharpHlsStageObservation? Stage, CSharpHlsProducerRun? Run) published = await CSharpHlsBuildCoordinator.RunMemoryAsync(producer, host, request,
                                    intent, Approve, actionToken, requestedMode, captureReceipt);
                                await using CSharpHlsProducerRun? foldedPublication = published.Run;
                                if (Retired() || actionToken.IsCancellationRequested) return;
                                if (foldedPublication?.FoldedPublication is not { } receipt)
                                    throw new InvalidDataException("Core returned no verified folded publication receipt.");
                                if (receipt.CertificateSha256 != folded.CertificateSha256 ||
                                    receipt.HwirSha256 != folded.LoweredHwirSha256 ||
                                    receipt.MemoryMappingSha256 != folded.MappingSha256)
                                    throw new InvalidDataException("Folded publication differs from the retained search pins.");
                                FolderPicker folderPicker = new FolderPicker(window.AppWindow.Id);
                                PickFolderResult? folder = await folderPicker.PickSingleFolderAsync();
                                if (folder is null || Retired() || actionToken.IsCancellationRequested) return;
                                string destination = Path.Combine(folder.Path, "folded-" + receipt.ManifestSha256);
                                string exportSha256 = await CSharpHlsProducerHost.ExportFoldedPublicationAsync(destination, foldedPublication, actionToken);
                                if (Retired() || actionToken.IsCancellationRequested) return;
                                string result = $"Folded RAM candidate saved\nDirectory {destination}\nExport SHA-256 {exportSha256}\nManifest {receipt.ManifestSha256}\n" +
                                    $"Candidate {receipt.CandidateSha256}\n" +
                                    $"Certificate {receipt.CertificateSha256}\nHWIR {receipt.HwirSha256}\nMapping {receipt.MemoryMappingSha256}\nRTL {receipt.RtlSha256}";
                                ContentDialog savedPublication = new ContentDialog
                                {
                                    XamlRoot = ((FrameworkElement)window.Content).XamlRoot, Title = "Folded RAM publication · CandidateOnly",
                                    Content = new TextBox { Text = result, IsReadOnly = true, AcceptsReturn = true,
                                        TextWrapping = TextWrapping.Wrap, MaxHeight = 360 },
                                    CloseButtonText = "Close"
                                };
                                coreStageActivity.Text = "Folded RAM · Candidate publication exported";
                                using (actionToken.Register(() => window.DispatcherQueue.TryEnqueue(() => savedPublication.Hide())))
                                    await savedPublication.ShowAsync();
                                return;
                            }
                            if (replay.Stop is { } stop)
                            {
                                CSharpHlsMemoryBirInput foldedIntent = run.ResumeFolded(checkpoint!, stop);
                                allocation = RamArchitecturePresentation.DescribeFoldedAlternative(folded) +
                                    $"\nExact {stop} stage · parent checkpoint {folded.ParentHwirCheckpointSha256} · Publication NotRun";
                                (CSharpHlsStageObservation? Stage, CSharpHlsProducerRun? Run) replayResult = await CSharpHlsBuildCoordinator.RunMemoryAsync(producer, host, request,
                                    foldedIntent, Approve, actionToken, requestedMode, captureReceipt);
                                await using CSharpHlsProducerRun? unexpectedPublication = replayResult.Run;
                                if (Retired() || actionToken.IsCancellationRequested) return;
                                if (unexpectedPublication is not null)
                                    throw new InvalidDataException("Folded replay returned a publication.");
                                if (replayResult.Stage is not { } stage)
                                {
                                    coreStageActivity.Text = "Folded RAM replay cancelled before execution";
                                    return;
                                }
                                if (stage.RamWriteback is not { } observed ||
                                    observed.CertificateSha256 != folded.CertificateSha256 ||
                                    observed.HwirSha256 != folded.LoweredHwirSha256 || observed.MemoryMappingSha256 != folded.MappingSha256)
                                    throw new InvalidDataException("Folded replay differs from the retained search pins.");
                                ShowCoreStage(stage);
                                return;
                            }
                        }
                        intent = run.Resume(checkpoint!);
                        allocation = $"{selected.Selection} · exact selected HWIR · separate RTL publication approval\nArchitecture {selected.ArchitectureCheckpointSha256}\nHWIR checkpoint {selected.HwirCheckpointSha256}\nHWIR {selected.HwirSha256}";
                        if (selectedPlan.PinnedComparison is { } comparison)
                        {
                            StudioRamVariantRowV1 comparisonRow = comparison.Rows.Single();
                            string pins = $"Pinned candidate {comparisonRow.Selection} · {comparison.Status}\nRAM search constraints SHA-256 {comparisonRow.ConstraintsSha256}\nTarget evidence status · {comparison.TargetMeasurements}";
                            structuralText.Text += "\n\n" + pins;
                            allocation += "\n" + pins;
                        }
                    }
                }
                if (publishCandidatePin.IsChecked == true)
                {
                    if (intent.SelectedPlan is not { } exact ||
                        exact.Contract.ResultFormat != StudioRamStructuralCapabilities.V3 ||
                        StudioRamStagedPolicy.Parse(exact.Row.Selection) is null)
                        throw new InvalidDataException("A candidate review pin requires an exact staged RAM selection.");
                    intent = intent with { PublishCandidateReviewPin = true };
                    allocation += "\nPublish the exact candidate identity for external target review.";
                }
                (CSharpHlsStageObservation? Stage, CSharpHlsProducerRun? Run) outcome = await CSharpHlsBuildCoordinator.RunMemoryAsync(producer, host, request, intent, Approve, actionToken, requestedMode, captureReceipt);
                await using CSharpHlsProducerRun? candidate = outcome.Run;
                if (Retired() || actionToken.IsCancellationRequested) return;
                if (outcome.Stage is { } observation) ShowCoreStage(observation);
                else if (candidate is not null)
                {
                    RamArchitecturePresentation entry = RamArchitecturePresentation.Capture(candidate);
                    entry = entry with { Details = ramInput + "\n" + entry.Details };
                    if (saveVariant.IsChecked == true && candidate.RamArchitecture is not null)
                    {
                        FolderPicker picker = new FolderPicker(window.AppWindow.Id);
                        PickFolderResult? folder = await picker.PickSingleFolderAsync();
                        if (folder is null && !Retired())
                        {
                            AddRamResult(entry);
                            coreStageActivity.Text = "RAM · Save cancelled · candidate summary only · workspace unchanged";
                            return;
                        }
                        if (folder is not null && !Retired())
                        {
                            string id = candidate.HostReceipt.ManifestSha256.ToLowerInvariant();
                            string destination = Path.Combine(folder.Path, "ram-" + id);
                            string recordSha = await SaveRamWithRecoveryAsync(() => CSharpHlsProducerHost.SaveRecoverableRamVariantAsync(destination,
                                candidate, request, checkpoint?.Sha256, actionToken, retainBir: checkpoint,
                                retainInBridge: retainBridge.IsChecked == true), () => !Retired(), actionToken);
                            if (Retired() || actionToken.IsCancellationRequested) return;
                            bool opened = await openCandidate(Path.Combine(destination, "variant.cw-ram"), recordSha, actionToken);
                            if (Retired() || actionToken.IsCancellationRequested) return;
                            if (opened) AddRamResult(entry);
                            else coreStageActivity.Text = "RAM · Saved · Workspace refused or superseded";
                            if (!Retired()) status.Text = opened ? "Opened RAM candidate · " + id :
                                "Saved RAM candidate · Workspace did not accept the package · " + id;
                            if (!opened) return;
                        }
                    }
                    else if (!Retired()) AddRamResult(entry);
                    if (!Retired()) coreStageActivity.Text = "RAM · CandidateOnly · Verification NotRun";
                }
                else coreStageActivity.Text = "RAM · Cancelled before execution";
            }
            catch (OperationCanceledException) when (actionToken.IsCancellationRequested)
            { if (!Retired()) coreStageActivity.Text = "RAM · Cancelled"; }
            catch (Exception ex) when (ex is not (ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException))
            { if (!Retired()) { coreStageActivity.Text = "RAM · " + ex.Message; ShowError(ex); } }
            finally { producerCancellation = null; if (!Retired()) UpdateExportState(); }
        });
        runCoreHls.Click += (_, _) => _ = RunProducerActionAsync(() => CompileScalarOrCaptureAsync(false));
        reopenProject.Click += (_, _) => _ = RunProducerActionAsync(() => CompileScalarOrCaptureAsync(true));
        async Task CompileScalarOrCaptureAsync(bool reopen)
        {
            if (sampleDirectory is null || !coreHlsProfileFilesPresent) return;
            string? capturePath = null, contextPath = null;
            if (reopen)
            {
                if (coreTarget.SelectedItem is CSharpHlsStopStage || useSchedule.IsChecked == true ||
                    resumeCoreStage.IsChecked == true || CSharpHlsProducerHost.ReopenDescription is not { } description) return;
                if (!await ConfirmAsync(new ContentDialog
                {
                    XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                    Title = "Reopen the deployment’s pinned project?",
                    Content = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
                        Text = description + "\nCheck current inputs through HardwareBridge. No capture, fresh Csc evidence or automatic rebuild. Compilation needs separate approval." },
                    PrimaryButtonText = "Reopen once", CloseButtonText = "Cancel"
                }, token)) return;
            }
            else
            {
                FileOpenPicker capturePicker = new(window.AppWindow.Id);
                capturePicker.FileTypeFilter.Add(".json");
                capturePath = (await capturePicker.PickSingleFileAsync())?.Path;
                if (capturePath is null || Retired()) return;
                FileOpenPicker contextPicker = new(window.AppWindow.Id);
                contextPicker.FileTypeFilter.Add(".json");
                contextPath = (await contextPicker.PickSingleFileAsync())?.Path;
                if (contextPath is null || Retired()) return;
            }
            producerCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            CancellationToken actionToken = producerCancellation.Token;
            UpdateExportState();
            CSharpHlsStopStage? stage = coreTarget.SelectedItem as CSharpHlsStopStage?;
            try
            {
                status.Text = reopen ? "Loading the pinned Core host profile for HardwareBridge reopen…"
                    : "Loading the machine-local Core host profile, exact capture and typed semantic context…";
                CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(
                    Path.Combine(sampleDirectory, "csharp-hls-producer.local.json"), actionToken);
                ExternalToolProfile external = await ExternalToolProfileReader.ReadAsync(
                    Path.Combine(sampleDirectory, "external-tools.local.json"), actionToken);
                YosysWslRuntimeProfile hostProfile = external.YosysWslRuntime ??
                    throw new InvalidDataException("Pinned WSL cgroup and bubblewrap profile is missing.");
                CSharpHlsProducerRuntimeProfile producerProfile = local.ToRuntimeProfile();
                if (!string.Equals(hostProfile.Distribution, producerProfile.Distribution, StringComparison.Ordinal))
                    throw new InvalidDataException("Core producer and WSL host profile distributions differ.");
                byte[] captureBytes = reopen ? [] : await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(capturePath!,
                    CSharpHlsProducerHost.MaximumRequestBytes, actionToken);
                byte[] contextBytes = reopen ? [] : await CSharpHlsProjectCaptureDraft.ReadSemanticContextAsync(contextPath!, actionToken);
                string captureSha256 = reopen ? "" : await Task.Run(() => Convert.ToHexStringLower(SHA256.HashData(captureBytes)), actionToken);
                CSharpHlsScheduledInput? scheduled = null;
                CSharpHlsStageObservation? resumeOrigin = null;
                byte[]? approvedRequest = null;
                bool directPacked = false;
                if (stage is not null || useSchedule.IsChecked == true ||
                    openScheduled is not null && resumeCoreStage.IsChecked == true)
                {
                    scheduled = await PickScheduleAsync(actionToken, stage, value => resumeOrigin = value);
                    if (scheduled is null) return;
                }
                if (scheduled is { ResumeCheckpoint: not null } or { ScalarV2: true } ||
                    stage is CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl)
                    producerProfile = producerProfile with { EnableStageCheckpoints = true };
                status.Text = reopen ? "HardwareBridge is checking the approved selection and current inputs…"
                    : "Core is creating and validating a canonical request from this pinned capture…";
                Task<bool> ApproveProducerAsync(CSharpHlsProducerRunPreview preview) => DispatchAsync<bool>(dispatcher, actionToken, async () =>
                    {
                        if (Retired() || actionToken.IsCancellationRequested) return false;
                        preview.BindPublicationSession(publicationSession);
                        directPacked = preview.IsDirectPacked;
                        if (directPacked && preview.ProjectCaptureReceipt is null)
                            throw new InvalidDataException("Packed publication requires the approved project capture receipt. Use Capture project and build Core C# HLS.");
                        string requestSummary = await Task.Run(preview.DescribeRequest, actionToken);
                        if (Retired() || actionToken.IsCancellationRequested) return false;
                        if (directPacked) requestSummary += "\nPacked clocked RTL candidate";
                        if (scheduled is not null)
                        {
                            requestSummary += DescribeStageInputs(scheduled, preview, resumeOrigin);
                            if (scheduled.StopAfter is null)
                                approvedRequest = await Task.Run(preview.CopyRequestBytes, actionToken);
                            if (Retired() || actionToken.IsCancellationRequested) return false;
                        }
                        ContentDialog approval = new()
                        {
                            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                            Title = requestedMode is null
                                ? "Run pinned Core C# HLS producer (legacy strict route)?"
                                : "Run pinned Core C# HLS producer (" + requestedMode + ")?",
                            Content = new ScrollViewer { MaxHeight = 440, Content = new TextBlock
                            {
                                TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
                                Text = requestSummary + (reopen ? "\nHardwareBridge reopen · " + CSharpHlsProducerHost.ReopenDescription
                                    : "\nCapture SHA-256: " + captureSha256) +
                                    "\nRequest SHA-256: " + preview.RequestSha256 +
                                    "\nCore image SHA-256: " + preview.ProducerImageSha256 +
                                    "\nCore source snapshot SHA-256: " + preview.ProducerSourceSnapshotSha256 +
                                    "\nCore runtime identity: " + preview.ProducerIdentitySha256 +
                                    "\nIsolation: " + preview.Boundary +
                                    "\nThis runs the frozen Core request. It does not build from the selected draft checkboxes."
                            } },
                            PrimaryButtonText = "Run once",
                            CloseButtonText = "Cancel"
                        };
                        bool approved = await ConfirmAsync(approval, actionToken);
                        if (approved && stage is { } running) ReportCoreStage(running, "Running");
                        return approved;
                    });
                if (!reopen && !await ApproveRequestAsync(producerProfile, captureSha256, contextBytes, actionToken)) return;
                if (reopen && (stage is not null || scheduled is not null))
                    throw new InvalidDataException("Reopen requires an unscheduled scalar publication.");
                if (stage is { } requestedStage)
                {
                    ReportCoreStage(requestedStage, "Preparing inputs for approval");
                    CSharpHlsStageObservation? observation = await CSharpHlsBuildCoordinator.BuildStageAsync(
                        producerProfile, hostProfile, captureBytes, captureSha256, contextBytes, ApproveProducerAsync,
                        actionToken, requestedMode, scheduled: scheduled);
                    if (!Retired())
                    {
                        if (observation is null) ReportCoreStage(requestedStage, "Cancelled before execution");
                        else ShowCoreStage(observation);
                    }
                    return;
                }
                CSharpHlsProducerRun? run = reopen
                    ? await CSharpHlsBuildCoordinator.RunReopenedAsync(producerProfile, hostProfile, ApproveProducerAsync,
                        actionToken, requestedMode)
                    : await CSharpHlsBuildCoordinator.RunApprovedFromCaptureAsync(
                    producerProfile, hostProfile, captureBytes, captureSha256, contextBytes, ApproveProducerAsync,
                    actionToken, requestedMode: requestedMode, scheduled: scheduled);
                if (run is null)
                {
                    if (!Retired()) status.Text = "Core C# HLS run cancelled before execution; current publication is unchanged.";
                    return;
                }
                await using (run)
                {
                    actionToken.ThrowIfCancellationRequested();
                    if (scheduled is not null)
                    {
                        await OpenScheduledAsync(run, approvedRequest, scheduled, captureSha256, actionToken);
                        return;
                    }
                    if (directPacked)
                    {
                        await OpenPackedAsync(run, actionToken);
                        return;
                    }
                    status.Text = "Validating the bounded receipt and one loader snapshot…";
                    PreparedScalarPublication preparedScalar = await PreparedScalarPublication.CaptureAsync(run, actionToken);
                    StudioWorkspaceSession session = preparedScalar.Session;
                    StudioCSharpHlsProducerReceipt receipt = session.CSharpHlsProducerReceipt!;
                    if (run.HostReceipt.ProjectCaptureReceipt is not null)
                        VerifyProjectLineage(run, receipt.CaptureSha256, receipt.RequestSha256);
                    string publicationDirectory = Directory.GetParent(
                        Path.GetDirectoryName(Path.GetFullPath(run.PublicationPath))!)!.FullName;
                    string receiptPath = Path.Combine(publicationDirectory, "producer-receipt.json");
                    await WriteReceiptAsync(receiptPath, preparedScalar.ReceiptBytes, actionToken);
                    bool opened = await OpenCandidateAsync(
                        openToken => openCSharpHls(preparedScalar, null, openToken),
                        actionToken, run.KeepPublication);
                    if (!opened)
                    {
                        status.Text = actionToken.IsCancellationRequested
                            ? "Core C# HLS open cancelled; the current workspace was not changed."
                            : "Studio refused the Core publication; the current workspace was not changed.";
                        return;
                    }
                    resultPath = run.PublicationPath;
                    resultText.Text = "Core publication opened · Sources " + preparedScalar.SourceCount +
                        " · HWIR " + session.Artifacts.Count(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) +
                        " · RTL " + session.Artifacts.Count(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog) +
                        " · Candidate only · " + receipt.RequestSha256;
                    status.Text = "Core producer publication accepted through StudioWorkspaceLoader.";
                    operationHistory.Add(status.Text + " " + resultPath);
                    if (!Retired()) closeAfterAction = true;
                }
            }
            catch (OperationCanceledException) when (actionToken.IsCancellationRequested)
            {
                if (!Retired() && stage is { } stopped) ReportCoreStage(stopped, "Cancelled");
                else if (!Retired()) status.Text = "Core C# HLS run cancelled; current publication is unchanged.";
            }
            catch (Exception ex) when (ex is not (ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException))
            { if (!Retired()) ReportCoreStageError(stage, ex); }
            finally
            {
                producerCancellation?.Dispose(); producerCancellation = null;
                if (!Retired()) UpdateExportState();
            }
        }
        async Task<string?> SelectCaptureProjectAsync()
        {
            if (Path.GetExtension(input).Equals(".csproj", StringComparison.OrdinalIgnoreCase))
                return input;

            WorkspaceScope scope = new WorkspaceScope(workspaceRoot, additionalRoots);
            WorkspaceInventory? known = inventory;
            string[] choices = await Task.Run(() =>
            {
                WorkspaceInventory outline = known ?? WorkspaceInventoryReader.Discover(input, scope, token);
                return outline.Projects.Select(p => p.Path)
                    .Where(p => Path.GetExtension(p).Equals(".csproj", StringComparison.OrdinalIgnoreCase))
                    .Select(p => Path.GetRelativePath(workspaceRoot, p))
                    .Where(p => !Path.IsPathRooted(p) && !p.StartsWith("..\\", StringComparison.Ordinal)
                        && !p.StartsWith("../", StringComparison.Ordinal))
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            }, token);
            if (Retired()) return null;
            if (choices.Distinct(StringComparer.OrdinalIgnoreCase).Count() != choices.Length)
                throw new InvalidDataException("Ambiguous project paths differing only by case. Select the exact .csproj directly.");
            ComboBox projects = new ComboBox { Header = "Project under the approved read root", ItemsSource = choices,
                HorizontalAlignment = HorizontalAlignment.Stretch, SelectedIndex = choices.Length == 1 ? 0 : -1 };
            CheckBox browse = new CheckBox { Content = "Choose a .csproj manually", IsChecked = choices.Length == 0 };
            ContentDialog dialog = new ContentDialog
            {
                XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                Title = "Select project for capture",
                Content = new StackPanel { Spacing = 8, Children =
                {
                    new TextBlock { Text = input + "\nStatic outline only. Core captures the selected project. Solution configuration mappings and dependencies have not been evaluated.",
                        TextWrapping = TextWrapping.Wrap },
                    projects, browse
                } },
                PrimaryButtonText = "Continue", CloseButtonText = "Cancel"
            };
            void RefreshChoice()
            {
                projects.IsEnabled = browse.IsChecked != true;
                dialog.IsPrimaryButtonEnabled = browse.IsChecked == true || projects.SelectedItem is string;
            }
            projects.SelectionChanged += (_, _) => RefreshChoice();
            browse.Click += (_, _) => RefreshChoice();
            RefreshChoice();
            if (!await ConfirmAsync(dialog, token)) return null;
            if (browse.IsChecked != true && projects.SelectedItem is string relative)
                return Path.Combine(workspaceRoot, relative);
            FileOpenPicker picker = new(window.AppWindow.Id);
            picker.FileTypeFilter.Add(".csproj");
            return (await picker.PickSingleFileAsync())?.Path;
        }

        runCoreProjectHls.Click += (_, _) => _ = RunProducerActionAsync(async () =>
        {
            // The outer gate rejects busy/reentry before RunActionAsync sets busy for its owned lease.
            if (sampleDirectory is null || !coreProjectCaptureAvailable) return;
            bool replay = reuseCapture.IsChecked == true;
            CSharpHlsProjectCaptureHostReceipt? previousReceipt = projectSnapshot.Receipt;
            bool stageDelivered = false;
            CSharpHlsProjectCaptureHostReceipt? retained = replay ? previousReceipt : null;
            string? selectedProject;
            if (replay)
            {
                if (retained is null || !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(workspaceRoot)),
                    Path.TrimEndingDirectorySeparator(retained.ProjectSourceRoot), StringComparison.OrdinalIgnoreCase))
                {
                    status.Text = "The retained project belongs to a different read root. Select the original root or clear reuse.";
                    return;
                }
                selectedProject = Path.Combine(retained.ProjectSourceRoot, retained.ProjectRelativePath);
            }
            else
            {
                selectedProject = await SelectCaptureProjectAsync();
            }
            if (selectedProject is null || Retired()) return;
            try { _ = CSharpHlsProjectCaptureDraft.ResolveRelativeProject(workspaceRoot, selectedProject); }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IOException)
            {
                ShowError(ex);
                return;
            }

            FileOpenPicker contextPicker = new(window.AppWindow.Id);
            contextPicker.FileTypeFilter.Add(".json");
            string? contextPath = (await contextPicker.PickSingleFileAsync())?.Path;
            if (contextPath is null || Retired()) return;
            CSharpHlsProjectCaptureDraft draft;
            try
            {
                byte[] contextBytes = await CSharpHlsProjectCaptureDraft.ReadSemanticContextAsync(contextPath, token);
                draft = await Task.Run(() => CSharpHlsProjectCaptureDraft.Create(workspaceRoot, selectedProject, contextBytes), token);
                if (Retired()) return;
                if (retained is not null && draft.Configuration != retained.Configuration)
                    throw new InvalidDataException($"The retained project uses {retained.Configuration}. Choose a matching semantic context or capture again.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                if (!Retired()) ShowError(ex);
                return;
            }
            if (Retired()) return;

            ComboBox targetFrameworkPicker = new() { MinWidth = 180, PlaceholderText = "Choose target framework" };
            foreach (string framework in CSharpHlsProducerHost.CaptureTargetFrameworks)
                targetFrameworkPicker.Items.Add(new ComboBoxItem { Content = framework });
            ContentDialog targetDialog = new()
            {
                XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                Title = replay ? "Review retained Core capture" : "Select Core capture target",
                Content = new ScrollViewer { MaxHeight = 440, Content = new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = "Project: " + draft.ProjectPath, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = "Approved read root: " + draft.ReadRoot, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = "Configuration comes from semantic-context v1: " + draft.Configuration, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = "Project capture only. This host cannot override RID or Platform or evaluate solution mappings. Use an approved HB project reopen for an independently pinned selection.", TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = "Requested component · " + draft.Component, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
                        new TextBlock { Text = $"HardwareBridge retention · {CSharpHlsProducerHost.BridgeStatus} · Core resolves the component after capture.", TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = retained is null
                            ? "Choose a manual TFM hint supported by the pinned capture host. Project evaluation is not established yet."
                            : $"Frozen capture {retained.CaptureSha256} · {retained.CapturedSourceCount} sources · disk changes excluded",
                            TextWrapping = TextWrapping.Wrap },
                        targetFrameworkPicker
                    }
                } },
                PrimaryButtonText = "Review capture",
                IsPrimaryButtonEnabled = false,
                CloseButtonText = "Cancel"
            };
            targetFrameworkPicker.SelectionChanged += (_, _) =>
                targetDialog.IsPrimaryButtonEnabled = CSharpHlsProjectCaptureDraft.IsSupportedTargetHint(
                    (targetFrameworkPicker.SelectedItem as ComboBoxItem)?.Content?.ToString());
            if (retained is not null)
            {
                targetFrameworkPicker.SelectedItem = targetFrameworkPicker.Items.OfType<ComboBoxItem>()
                    .SingleOrDefault(item => item.Content?.ToString() == retained.TargetFramework);
                targetFrameworkPicker.IsEnabled = false;
                if (targetFrameworkPicker.SelectedItem is null)
                {
                    status.Text = "The capture host no longer supports the retained target framework.";
                    return;
                }
            }
            if (!await ConfirmAsync(targetDialog, token) || Retired()) return;
            string targetFramework = draft.RequireTargetHint(
                (targetFrameworkPicker.SelectedItem as ComboBoxItem)?.Content?.ToString());

            producerCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            CancellationToken actionToken = producerCancellation.Token;
            CSharpHlsStopStage? stage = coreTarget.SelectedItem as CSharpHlsStopStage?;
            UpdateExportState();
            try
            {
                status.Text = "Validating the pinned Core producer, capture SDK, WSL runtime and project input…";
                CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(
                    Path.Combine(sampleDirectory, "csharp-hls-producer.local.json"), actionToken);
                if (local.Schema is not (CSharpHlsProducerLocalProfile.LocalSchemaWithCaptureRuntime or
                    CSharpHlsProducerLocalProfile.LocalSchemaWithGeneratorRoute or CSharpHlsProducerLocalProfile.LocalSchemaWithDeliveryPipe or CSharpHlsProducerLocalProfile.LocalSchemaWithLiveClaim or CSharpHlsProducerLocalProfile.LocalSchemaWithStreamReceipt) ||
                    local.CaptureRuntimeDirectory is not { Length: > 0 } ||
                    local.CaptureRuntimeLockFilePath is not { Length: > 0 } ||
                    local.CaptureRuntimeLockFileSha256 is not { Length: 64 })
                    throw new InvalidDataException("Project capture requires a v3, v4 or v5 host profile with a separately pinned Linux SDK/MSBuild/reference-pack runtime.");
                ExternalToolProfile external = await ExternalToolProfileReader.ReadAsync(
                    Path.Combine(sampleDirectory, "external-tools.local.json"), actionToken);
                YosysWslRuntimeProfile hostProfile = external.YosysWslRuntime ??
                    throw new InvalidDataException("Pinned WSL cgroup and bubblewrap profile is missing.");
                CSharpHlsProducerRuntimeProfile producerProfile = local.ToRuntimeProfile();
                if (!string.Equals(hostProfile.Distribution, producerProfile.Distribution, StringComparison.Ordinal))
                    throw new InvalidDataException("Core producer and WSL host profile distributions differ.");

                CSharpHlsScheduledInput? scheduled = null;
                CSharpHlsStageObservation? resumeOrigin = null;
                byte[]? approvedRequest = null;
                bool directPacked = false;
                if (stage is not null || useSchedule.IsChecked == true ||
                    openScheduled is not null && resumeCoreStage.IsChecked == true)
                {
                    scheduled = await PickScheduleAsync(actionToken, stage, value => resumeOrigin = value);
                    if (scheduled is null) return;
                }
                if (scheduled is { ResumeCheckpoint: not null } or { ScalarV2: true } ||
                    stage is CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl)
                    producerProfile = producerProfile with { EnableStageCheckpoints = true };
                status.Text = replay ? "Reusing frozen project " + projectSnapshot.CaptureSha256 :
                    "Preparing the bounded project snapshot and pinned evaluator preview…";
                Task<CSharpHlsProjectCaptureApproval?> ApproveCaptureAsync(CSharpHlsProjectCapturePreview capturePreview) =>
                    DispatchAsync<CSharpHlsProjectCaptureApproval?>(dispatcher, actionToken, async () =>
                    {
                        if (Retired() || actionToken.IsCancellationRequested) return null;
                        ContentDialog captureApproval = new()
                        {
                            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                            Title = "Capture this project with the pinned Core SDK?",
                            Content = new TextBlock
                            {
                                TextWrapping = TextWrapping.Wrap,
                                Text = "Project: " + draft.ProjectPath +
                                    "\nApproved read root: " + draft.ReadRoot +
                                    "\nProject input SHA-256: " + capturePreview.ProjectTreeSha256 +
                                    "\nInput files/bytes: " + capturePreview.ProjectInputFileCount + " / " + capturePreview.ProjectInputBytes +
                                    "\nTFM/configuration: " + capturePreview.TargetFramework + " / " + capturePreview.Configuration +
                                    "\nCapture SDK lock identity: " + capturePreview.CaptureRuntimeIdentitySha256 +
                                    "\nCore image SHA-256: " + capturePreview.ProducerImageSha256 +
                                    "\nCore source snapshot SHA-256: " + capturePreview.ProducerSourceSnapshotSha256 +
                                    "\nWSL system identity: " + capturePreview.SystemRuntimeIdentitySha256 +
                                    "\nIsolation: " + capturePreview.Boundary +
                                    "\nThis runs only the pinned Core bounded project-capture profile. Analyzer-bearing captures require a separate pinned generator-route approval, followed by the producer request preview and its one-use approval."
                            },
                            PrimaryButtonText = "Capture once",
                            CloseButtonText = "Cancel"
                        };
                        return await ConfirmAsync(captureApproval, actionToken)
                            ? capturePreview.ApproveOnce() : null;
                    });
                CSharpHlsProducerRunPreview? pendingRetention = null;
                CSharpHlsProducerHost.ObservedPin? approvedPrevious = null;
                async Task CommitRetentionAsync(string request, CancellationToken admissionToken)
                {
                    if (pendingRetention is not { } approved) return;
                    pendingRetention = null;
                    actionToken.ThrowIfCancellationRequested();
                    if (Retired() || !string.Equals(approved.RequestSha256, request, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Completed request no longer matches the approved HB update.");
                    await Task.Run(() => projectSnapshot.RetainObservedAsync(approved, admissionToken, approvedPrevious), admissionToken);
                    actionToken.ThrowIfCancellationRequested();
                }
                Task<bool> ApproveProducerAsync(CSharpHlsProducerRunPreview preview) => DispatchAsync<bool>(dispatcher, actionToken, async () =>
                    {
                        if (Retired() || actionToken.IsCancellationRequested) return false;
                        preview.BindPublicationSession(publicationSession);
                        string requestSummary = preview.ProjectCaptureReceipt is { } projectCaptureReceipt
                            ? "Core project capture · " + projectCaptureReceipt.ProjectRelativePath +
                                " · " + projectCaptureReceipt.TargetFramework + " / " + projectCaptureReceipt.Configuration +
                                " · ProjectEvaluated · " + projectCaptureReceipt.CapturedSourceCount + " source(s)"
                            : "Frozen Core capture · semantic context v1";
                        directPacked = preview.IsDirectPacked;
                        requestSummary += "\n" + await Task.Run(preview.DescribeRequest, actionToken);
                        if (Retired() || actionToken.IsCancellationRequested) return false;
                        if (directPacked) requestSummary += "\nPacked clocked RTL candidate";
                        if (scheduled is not null)
                        {
                            requestSummary += DescribeStageInputs(scheduled, preview, resumeOrigin);
                            if (scheduled.StopAfter is null)
                                approvedRequest = await Task.Run(preview.CopyRequestBytes, actionToken);
                            if (Retired() || actionToken.IsCancellationRequested) return false;
                        }
                        if (replay) requestSummary += "\nFrozen project replay. Changes on disk are excluded.";
                        string generatorSummary = preview.GeneratorRouteReceipt is { } generatorReceipt
                            ? "\nGenerator observation: " + generatorReceipt.GeneratedSourceCount +
                                (generatorReceipt.ZeroOutputObserved ? " generated sources (zero-output result)" : " generated source(s)") +
                                " · " + generatorReceipt.Evidence + " / " + generatorReceipt.Execution
                            : string.Empty;
                        CheckBox retain = new CheckBox();
                        CSharpHlsProducerHost.ObservedPin? previousPin = projectSnapshot.PreviousPin;
                        StackPanel approvalBody = new StackPanel { Spacing = 8 };
                        if (stage is null && !replay && preview.GeneratorRouteReceipt is null &&
                            CSharpHlsProducerHost.ObservedProjectId is { } sourceId)
                        {
                            retain.IsEnabled = !CSharpHlsProducerHost.RequiresProjectReopen;
                            retain.Content = new TextBlock { TextWrapping = TextWrapping.Wrap,
                                Text = !retain.IsEnabled ? "HB commit unknown. Reopen with independently approved project pins before retention." :
                                    (previousPin is null ? $"Pin project {sourceId} in HardwareBridge."
                                    : $"Replace the HardwareBridge pin for {sourceId} only if it still matches snapshot {previousPin.SnapshotSha256} and capture {previousPin.CaptureSha256}.") +
                                    "\nUpdate only after Core returns a candidate. The project pin persists. The live lease ends on release, replacement or dialog close. Each replay requires approval." };
                            approvalBody.Children.Add(retain);
                        }
                        ContentDialog producerApproval = new()
                        {
                            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                            Title = requestedMode is null
                                ? "Run pinned Core C# HLS producer (legacy strict route)?"
                                : "Run pinned Core C# HLS producer (" + requestedMode + ")?",
                            Content = new ScrollViewer { MaxHeight = 440, Content = approvalBody },
                            PrimaryButtonText = "Run once",
                            CloseButtonText = "Cancel"
                        };
                        approvalBody.Children.Add(new TextBlock
                        {
                            TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
                            Text = requestSummary +
                                    "\nProject input SHA-256: " + (preview.ProjectCaptureReceipt?.ProjectTreeSha256 ?? "unavailable") +
                                    "\nCapture SHA-256: " + (preview.ProjectCaptureReceipt?.CaptureSha256 ?? "unavailable") +
                                    "\nCapture SDK lock identity: " + (preview.ProjectCaptureReceipt?.CaptureRuntimeIdentitySha256 ?? "unavailable") +
                                    "\nRequest SHA-256: " + preview.RequestSha256 +
                                    "\nCore image SHA-256: " + preview.ProducerImageSha256 +
                                    "\nIsolation: " + preview.Boundary +
                                    generatorSummary +
                                    (stage is null ? "\nThe publication will open only after receipt and manifest checks pass." : "")
                        });
                        bool approved = await ConfirmAsync(producerApproval, actionToken);
                        if (approved && retain.IsChecked == true)
                        {
                            pendingRetention = preview;
                            approvedPrevious = previousPin;
                        }
                        if (approved && stage is { } running) ReportCoreStage(running, "Running");
                        return approved;
                    });
                Task<CSharpHlsGeneratorRouteApproval?> ApproveGeneratorAsync(CSharpHlsGeneratorRoutePreview routePreview) =>
                    DispatchAsync<CSharpHlsGeneratorRouteApproval?>(dispatcher, actionToken, async () =>
                    {
                        if (Retired() || actionToken.IsCancellationRequested) return null;
                        ContentDialog routeApproval = new()
                        {
                            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                            Title = "Run the pinned Core generator observation route?",
                            Content = new TextBlock
                            {
                                TextWrapping = TextWrapping.Wrap,
                                Text = "Capture SHA-256: " + routePreview.CaptureSha256 +
                                    "\nSemantic context SHA-256: " + routePreview.SemanticContextSha256 +
                                    "\nRoute runtime identity: " + routePreview.RuntimeIdentitySha256 +
                                    "\nHost pins SHA-256: " + routePreview.HostPinsSha256 +
                                    "\nTrusted public key SHA-256: " + routePreview.TrustedPublicKeySha256 +
                                    "\nAttestation key ID: " + routePreview.SigningKeyId +
                                    "\nProducer image SHA-256: " + routePreview.ProducerImageSha256 +
                                    "\nProducer source snapshot SHA-256: " + routePreview.ProducerSourceSnapshotSha256 +
                                    "\nGenerator nodes (dependency-first): " + string.Join(", ", routePreview.GeneratorProjectIds.Select(id => id ?? "<root>")) +
                                    "\nIsolation: " + routePreview.Boundary +
                                    "\nCore will bind the generated-source observation and signed attestation to this capture. Evidence remains StructuralOnly / NotEstablished; this is not semantic or RTL verification."
                            },
                            PrimaryButtonText = "Observe once",
                            CloseButtonText = "Cancel"
                        };
                        return await ConfirmAsync(routeApproval, actionToken)
                            ? routePreview.ApproveOnce() : null;
                    });
                CSharpHlsCaptureRuntimeProfile captureRuntime = local.ToCaptureRuntimeProfile();
                byte[] context = await Task.Run(draft.CopySemanticContext, actionToken);
                if (!await ApproveRequestAsync(producerProfile, replay
                    ? projectSnapshot.CaptureSha256 ?? throw new InvalidDataException("No retained capture.")
                    : "new capture subject to separate project approval · " + draft.RelativeProject,
                    context, actionToken, projectReplay: replay)) return;
                Func<CSharpHlsGeneratorRoutePreview, Task<CSharpHlsGeneratorRouteApproval?>>? approveGenerator =
                    local.GeneratorRouteProfile is null ? null : ApproveGeneratorAsync;
                if (stage is { } requestedStage)
                {
                    ReportCoreStage(requestedStage, "Preparing inputs for approval");
                    CSharpHlsStageObservation? observation = await CSharpHlsBuildCoordinator.BuildProjectStageAsync(
                        producerProfile, hostProfile, captureRuntime, draft.ReadRoot, draft.RelativeProject,
                        targetFramework, draft.Configuration, context, ApproveCaptureAsync, ApproveProducerAsync, actionToken,
                        local.GeneratorRouteProfile, approveGenerator, requestedMode, scheduled, projectSnapshot, replay);

                    if (!Retired())
                    {
                        if (observation is null) ReportCoreStage(requestedStage, "Cancelled before execution");
                        else
                        {
                            ShowCoreStage(observation);
                            stageDelivered = true;
                        }
                    }
                    return;
                }
                CSharpHlsProducerRun? run = await CSharpHlsBuildCoordinator.RunApprovedProjectCaptureAndProduceAsync(
                    producerProfile, hostProfile, captureRuntime, draft.ReadRoot, draft.RelativeProject,
                    targetFramework, draft.Configuration, context, ApproveCaptureAsync, ApproveProducerAsync, actionToken,
                    local.GeneratorRouteProfile, approveGenerator, requestedMode, scheduled, projectSnapshot,
                    reuseSnapshot: replay);
                if (run is null)
                {
                    if (!Retired()) status.Text = "Core project capture, generator route or producer cancelled; current publication is unchanged.";
                    return;
                }
                await using (run)
                {
                    actionToken.ThrowIfCancellationRequested();
                    Task RetainAsync(CancellationToken token) => CommitRetentionAsync(run.HostReceipt.RequestSha256, token);
                    if (scheduled is not null)
                    {
                        CSharpHlsHostReceipt host = run.HostReceipt;
                        string capturePin = host.GeneratorRouteReceipt?.AttachedCaptureSha256 ??
                            host.ProjectCaptureReceipt?.CaptureSha256 ??
                            throw new InvalidDataException("Missing scheduled project capture.");
                        VerifyProjectLineage(run, capturePin, host.RequestSha256);
                        await OpenScheduledAsync(run, approvedRequest, scheduled, capturePin, actionToken, RetainAsync);
                        return;
                    }
                    if (directPacked)
                    {
                        await OpenPackedAsync(run, actionToken, RetainAsync);
                        return;
                    }
                    status.Text = "Validating the Core receipt and one loader snapshot…";
                    PreparedScalarPublication preparedScalar = await PreparedScalarPublication.CaptureAsync(run, actionToken);
                    StudioWorkspaceSession session = preparedScalar.Session;
                    StudioCSharpHlsProducerReceipt receipt = session.CSharpHlsProducerReceipt!;
                    (CSharpHlsProjectCaptureHostReceipt? captureHostReceipt, string? captureHostReceiptSha) = VerifyProjectLineage(
                        run, receipt.CaptureSha256, receipt.RequestSha256);
                    string publicationDirectory = Directory.GetParent(
                        Path.GetDirectoryName(Path.GetFullPath(run.PublicationPath))!)!.FullName;
                    await WriteReceiptAsync(Path.Combine(publicationDirectory, "producer-receipt.json"),
                        preparedScalar.ReceiptBytes, actionToken);
                    byte[] captureReceiptEnvelope = JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        schema = "circuitweave.studio.csharp-hls-project-capture-publication-receipt/v1",
                        captureHostReceipt = captureHostReceipt,
                        captureHostReceiptSha256 = captureHostReceiptSha,
                        producerHostReceipt = run.HostReceipt,
                        requestSha256 = receipt.RequestSha256,
                        publicationManifestSha256 = receipt.ManifestSha256,
                        publicationSnapshotSha256 = receipt.SnapshotSha256
                    }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
                    await WriteReceiptAsync(Path.Combine(publicationDirectory, "capture-host-receipt.json"),
                        captureReceiptEnvelope, actionToken);
                    bool opened = await OpenCandidateAsync(
                        openToken => openCSharpHls(preparedScalar, RetainAsync, openToken),
                        actionToken, run.KeepPublication, projectDelivery: true);
                    if (!opened)
                    {
                        status.Text = actionToken.IsCancellationRequested
                            ? "Core project open cancelled; the current workspace was not changed."
                            : "Studio refused the Core project publication; the current workspace was not changed.";
                        return;
                    }
                    resultPath = run.PublicationPath;
                    resultText.Text = "Core project publication opened · Sources " + preparedScalar.SourceCount +
                        " · HWIR " + session.Artifacts.Count(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) +
                        " · RTL " + session.Artifacts.Count(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog) +
                        " · Candidate only" + (run.HostReceipt.GeneratorRouteReceipt is { } acceptedRoute
                            ? " · generators " + acceptedRoute.GeneratedSourceCount +
                                (acceptedRoute.ZeroOutputObserved ? " (zero-output)" : "") +
                                " · StructuralOnly / NotEstablished"
                            : string.Empty) + " · " + receipt.RequestSha256 + "\nCapture SDK runtime identity " + captureHostReceipt.CaptureRuntimeIdentitySha256 +
                        "\nProject tree " + captureHostReceipt.ProjectTreeSha256 + "\nSDK/import and package closure evidence unavailable" +
                        (run.HostReceipt.GeneratorRouteReceipt is { } closure ? "\nGenerator attestation " + closure.AttestationSha256 + " · StructuralOnly" : "\nGenerator attestation unavailable");
                    status.Text = run.HostReceipt.GeneratorRouteReceipt is { } routeReceiptForStatus
                        ? "Core project capture, signed generator observation (StructuralOnly / NotEstablished) and producer publication accepted through StudioWorkspaceLoader."
                        : "Core project capture and producer publication accepted through StudioWorkspaceLoader.";
                    operationHistory.Add(status.Text + " " + resultPath);
                    if (!Retired() && keepSnapshot.IsChecked != true) closeAfterAction = true;
                }
            }
            catch (OperationCanceledException) when (actionToken.IsCancellationRequested)
            {
                if (!Retired() && stage is { } stopped) ReportCoreStage(stopped, "Cancelled");
                else if (!Retired()) status.Text = "Core project capture/run cancelled; current publication is unchanged.";
            }
            catch (Exception ex) when (ex is not (ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException))
            { if (!Retired()) ReportCoreStageError(stage, ex); }
            finally
            {
                producerCancellation?.Dispose(); producerCancellation = null;
                // Failures before OpenCandidateAsync also retire the rejected draft.
                // A delivered stage can stay frozen for explicitly approved replay.
                if (!replay && !stageDelivered && !ReferenceEquals(previousReceipt, projectSnapshot.Receipt))
                {
                    try { await projectSnapshot.FinishRetentionAsync(false); }
                    catch (Exception failure) { ReportCleanup(failure); }
                }
                if (!Retired())
                {
                    if (keepSnapshot.IsChecked == true && projectSnapshot.Receipt is { } currentReceipt &&
                        !ReferenceEquals(currentReceipt, previousReceipt))
                        reuseCapture.IsChecked = true;
                    UpdateExportState();
                }
            }
        });
        cancelCoreHls.Click += (_, _) => RequestActionCancel(producerCancellation);
        stopRamSearch.Click += (_, _) =>
        {
            if (Retired() || ramSearchStop is not { IsCancellationRequested: false } stop) return;
            stopRamSearch.IsEnabled = false;
            coreStageActivity.Text = "Folded RAM · Stop requested · Waiting for completed progress";
            try { stop.Cancel(); }
            catch (AggregateException ex) { ReportCleanup(ex); }
        };
        export.Click += (_, _) => _ = RunActionAsync(() => ExportAsync(false));
        exportAndRun.Click += (_, _) => _ = RunProducerActionAsync(() => ExportAsync(true), core: false);
        cancelBridge.Click += (_, _) => RequestActionCancel(bridgeCancellation);
        void RequestActionCancel(CancellationTokenSource? source)
        {
            if (Retired() || source is null || source.IsCancellationRequested) return;
            status.Text = "Cancellation requested · waiting for the owned action and cleanup to return.";
            try { source.Cancel(); }
            catch (AggregateException ex) { ReportCleanup(ex); }
            UpdateExportState();
        }
        static Grid TwoButtons(Button first, Button second)
        {
            Grid grid = new Grid { ColumnSpacing = 6 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            first.HorizontalAlignment = HorizontalAlignment.Stretch;
            second.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(second, 1);
            grid.Children.Add(first); grid.Children.Add(second);
            return grid;
        }
        copyDiagnostics.Click += (_, _) =>
        {
            try
            {
                DataPackage data = new DataPackage();
                data.SetText("Input: " + input + "\nRead root: " + workspaceRoot + "\nAdditional roots: " +
                    string.Join("; ", additionalRoots) + "\nExport folder: " + (destination ?? "not selected") +
                    "\nDestination validation: " + (destinationError ?? "no current error") + "\n" + exportOutcome +
                    "\n" + status.Text + "\n" + coreStageActivity.Text +
                    "\n\nSelected completed Core result:\n" + coreStageResult.Text +
                    "\n" + coreScheduleAssignments.Text +
                    "\n\nExport history:\n" + string.Join("\n", operationHistory) +
                    "\n\n" + string.Join("\n\n", diagnosticLines));
                Clipboard.SetContent(data); status.Text = "Diagnostics copied to clipboard.";
            }
            catch (Exception ex) { ShowError(ex); }
        };
        copyResult.Click += (_, _) =>
        {
            if (resultPath is null) return;
            try { DataPackage data = new DataPackage(); data.SetText(resultPath); Clipboard.SetContent(data); status.Text = "Export path copied to clipboard."; }
            catch (Exception ex) { ShowError(ex); }
        };
        openResult.Click += (_, _) => _ = RunActionAsync(async () =>
        {
            if (resultPath is null || destination is null) return;
            try
            {
                PassiveSourceExport.ValidateDestination(new WorkspaceScope(workspaceRoot, additionalRoots), destination, acceptedPath());
                if (!StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(resultPath), Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination))) ||
                    (File.GetAttributes(resultPath) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The export folder is no longer the expected local directory.");
                Windows.Storage.StorageFolder folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(resultPath);
                if (Retired()) return;
                if (!await Windows.System.Launcher.LaunchFolderAsync(folder))
                    throw new IOException("Windows could not open the export folder.");
            }
            catch (Exception ex) { if (!Retired()) ShowError(ex); }
        });
        close.Click += (_, _) => _ = RequestCloseAsync();

        StackPanel header = new StackPanel { Spacing = 6 };
        header.Children.Add(inputText); header.Children.Add(scopeText);
        string requestedModeLabel = requestedMode is null ? "null · LegacyStrict route" :
            Enum.IsDefined(requestedMode.Value) ? requestedMode.Value.ToString() : "Invalid";
        string effectiveModeLabel = requestedMode is null ? "Unknown" : "None";
        header.Children.Add(new TextBlock
        {
            Text = "Requested validation mode: " + requestedModeLabel +
                (requestedMode is null ? "" : " · requested evidence profile: " + (requestedProfile?.ToString() ?? "Unknown")) +
                " · effective mode: " + effectiveModeLabel +
                (producerRouteAvailable ? "" : " · applied policy unavailable · outcome NotRun · publication NotRun") +
                " · " + producerRouteReason,
            TextWrapping = TextWrapping.Wrap
        });
        header.Children.Add(new TextBlock { Text = "Analyze approves the displayed folders for reading. Passive inventory is incomplete; no MSBuild, restore or compiler is run.", TextWrapping = TextWrapping.Wrap });
        header.Children.Add(new TextBlock { Text = "Draft coverage: ExplicitFilesOnly. Full project evaluation is unavailable on this passive route; compile items, conditions, ProjectReference closure, defines, generated sources and package references are not admitted.", TextWrapping = TextWrapping.Wrap });
        header.Children.Add(new TextBlock { Text = "Core uses the root, intent, target and toolchain from the selected semantic context. Stage targets require a pinned fixed-pipeline schedule input. To publish from a checkpoint, select Publication, the original inputs and the saved .cw-stage file. Project capture requires the pinned Linux SDK runtime.", TextWrapping = TextWrapping.Wrap });
        header.Children.Add(new TextBlock { Text = RunPolicyPresentation.LegacyRoute(language) + "\n" +
            RunPolicyPresentation.ReaderOnly(language), TextWrapping = TextWrapping.Wrap });
        header.Children.Add(TwoButtons(chooseInput, chooseRoot)); header.Children.Add(TwoButtons(addRoot, analyze));
        header.Children.Add(status); header.Children.Add(TwoButtons(selectAll, clear));
        header.Children.Add(TwoButtons(previousPage, nextPage)); header.Children.Add(pageText); header.Children.Add(summary);
        StackPanel controls = new StackPanel { Spacing = 6 };
        controls.Children.Add(prepare); controls.Children.Add(TwoButtons(chooseDestination, export));
        controls.Children.Add(TwoButtons(exportAndRun, cancelBridge));
        controls.Children.Add(coreTarget);
        controls.Children.Add(execution);
        controls.Children.Add(executionStatus);
        TextBox temporalBound = new TextBox { Header = "Maximum enabled edges · scalar root", MaxLength = 10,
            PlaceholderText = "Enter a bound to check availability" };
        TextBox temporalTimeout = new TextBox { Header = "Host timeout in seconds (1–120)", Text = "120", MaxLength = 3 };
        TextBlock temporalStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Select a scalar request and interface schedule · 4–18 edges" };
        temporalBound.TextChanged += (_, _) => temporalStatus.Text =
            int.TryParse(temporalBound.Text, out int bound)
                ? new CompilerExplorationIntent.Temporal(bound).UnavailableReason
                : "Enter an integer edge bound. No compiler action will be started.";
        controls.Children.Add(new Expander { Header = "Temporal exploration · HWIR",
            Content = new StackPanel { Spacing = 6, Children = { temporalBound, temporalTimeout, temporalStatus, temporalRun } } });
        temporalRun.Click += (_, _) => _ = RunProducerActionAsync(async () =>
        {
            if (sampleDirectory is null || !coreHlsProfileFilesPresent) return;
            using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            producerCancellation = lifetime;
            CancellationToken ct = lifetime.Token;
            UpdateExportState();
            try
            {
                if (ParseBound(temporalBound.Text) is not int bound || bound is < 4 or > 18)
                    throw new InvalidDataException("Choose 4–18 enabled edges.");
                if (ParseBound(temporalTimeout.Text) is not int timeout || timeout is < 1 or > 120)
                    throw new InvalidDataException("Choose a temporal timeout between 1 and 120 seconds.");
                async Task<byte[]?> PickInput(string prompt, int maximum)
                {
                    coreStageActivity.Text = prompt;
                    FileOpenPicker picker = new FileOpenPicker(window.AppWindow.Id);
                    picker.FileTypeFilter.Add(".json");
                    string? path = (await picker.PickSingleFileAsync())?.Path;
                    ct.ThrowIfCancellationRequested();
                    return path is null || Retired() ? null : await CSharpHlsProjectCaptureDraft.ReadPinnedInputAsync(path, maximum, ct);
                }
                if (await PickInput("Choose scalar request JSON", CSharpHlsProducerHost.MaximumRequestBytes) is not { } request ||
                    await PickInput("Choose interface schedule JSON", 1024 * 1024) is not { } bytes)
                { if (!Retired()) coreStageActivity.Text = "Temporal search cancelled"; return; }
                CSharpHlsScheduledInput schedule = new CSharpHlsScheduledInput(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)), false)
                    { StopAfter = CSharpHlsStopStage.Hwir, TemporalEdges = bound, TemporalTimeoutSeconds = timeout };
                CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(Path.Combine(sampleDirectory, "csharp-hls-producer.local.json"), ct);
                ExternalToolProfile external = await ExternalToolProfileReader.ReadAsync(Path.Combine(sampleDirectory, "external-tools.local.json"), ct);
                YosysWslRuntimeProfile host = external.YosysWslRuntime ?? throw new InvalidDataException("Pinned WSL sandbox profile is missing.");
                CSharpHlsProducerHost.ArchitectureSearchResult? summary = await SearchAsync(local.ToRuntimeProfile() with { EnableStageCheckpoints = false },
                    host, request, null, schedule, $"temporal-structural-v1 · ≤ {bound} enabled edges · host timeout {timeout} s\nInterface only · period 0, no timing or resource overrides\nSchedule {schedule.Sha256}", ct);
                if (Retired() || ct.IsCancellationRequested) return;
                coreStageActivity.Text = summary is null ? "Temporal search cancelled" : "Temporal search · publication NotRun";
                if (summary is null) return;
                structuralText.Text = summary.Summary;
                structuralPanel.Visibility = Visibility.Visible;
                structuralPanel.IsExpanded = true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            { if (!Retired()) coreStageActivity.Text = "Temporal search cancelled"; }
            catch (Exception ex) when (ex is not (ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException))
            { if (!Retired()) { coreStageActivity.Text = "Temporal search refused"; ShowError(ex); } }
            finally { producerCancellation = null; if (!Retired()) UpdateExportState(); }
        });
        controls.Children.Add(useSchedule);
        controls.Children.Add(resumeCoreStage);
        controls.Children.Add(scalarResumeStatus);
        controls.Children.Add(compareForwarding);
        controls.Children.Add(scalarV2);
        controls.Children.Add(scalarMappingV3);
        controls.Children.Add(scalarMappingV4);
        controls.Children.Add(publishFixedBindings);
        controls.Children.Add(scheduledFile);
        controls.Children.Add(elastic);
        controls.Children.Add(elasticMode);
        controls.Children.Add(wrapper);
        controls.Children.Add(outputStages);
        controls.Children.Add(TwoButtons(runCoreHls, cancelCoreHls));
        controls.Children.Add(stopRamSearch);
        controls.Children.Add(reopenProject);
        if (CSharpHlsProducerHost.ReopenDescription is null)
            controls.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap,
                Text = $"HB reopen unavailable · {CSharpHlsProducerHost.BridgeStatus} · requires a pinned project selection, deployment pins and a live input lease." });
        controls.Children.Add(reopenReason);
        controls.Children.Add(runRamRequest);
        controls.Children.Add(openRamVariant);
        controls.Children.Add(inspectRamVariant);
        controls.Children.Add(ramReport);
        controls.Children.Add(structuralPanel);
        controls.Children.Add(coreStageActivity);
        controls.Children.Add(completedStage);
        controls.Children.Add(TwoButtons(saveCoreCheckpoint, saveCoreSchedule));
        controls.Children.Add(saveResumeInput);
        controls.Children.Add(inspectReopened);
        controls.Children.Add(inspectModels);
        controls.Children.Add(inspectLoops);
        controls.Children.Add(saveStageReport);
        controls.Children.Add(coreHlsAvailability);
        controls.Children.Add(runCoreProjectHls);
        controls.Children.Add(keepSnapshot);
        controls.Children.Add(reuseCapture);
        controls.Children.Add(releaseCapture);
        controls.Children.Add(retentionNotice);
        controls.Children.Add(coreProjectCaptureAvailability);
        controls.Children.Add(destinationText); controls.Children.Add(exportHint); controls.Children.Add(resultText);

        Grid body = new Grid { Padding = new Thickness(16), RowSpacing = 6 };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        ScrollViewer headerScroll = new ScrollViewer { Content = header, MaxHeight = 240, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(headerScroll, 0); body.Children.Add(headerScroll);
        Grid.SetRow(rows, 1); body.Children.Add(rows);
        ScrollViewer controlsScroll = new()
        {
            Content = controls, MaxHeight = 300, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(controlsScroll, 2); body.Children.Add(controlsScroll);
        Grid.SetRow(results, 3); body.Children.Add(results);
        StackPanel footer = new StackPanel { Spacing = 6 };
        footer.Children.Add(TwoButtons(copyDiagnostics, copyResult));
        footer.Children.Add(TwoButtons(openResult, close));
        Grid.SetRow(footer, 4); body.Children.Add(footer);
        if (coreHlsProfileFilesPresent && sampleDirectory is not null)
        {
            try
            {
                CSharpHlsProducerLocalProfile localProfile = await CSharpHlsProducerLocalProfile.ReadAsync(
                    Path.Combine(sampleDirectory, "csharp-hls-producer.local.json"), token);
                if (localProfile.Schema is (CSharpHlsProducerLocalProfile.LocalSchemaWithCaptureRuntime or
                        CSharpHlsProducerLocalProfile.LocalSchemaWithGeneratorRoute or CSharpHlsProducerLocalProfile.LocalSchemaWithDeliveryPipe or CSharpHlsProducerLocalProfile.LocalSchemaWithLiveClaim or CSharpHlsProducerLocalProfile.LocalSchemaWithStreamReceipt) &&
                    localProfile.CaptureRuntimeDirectory is { Length: > 0 } captureRuntimeDirectory &&
                    localProfile.CaptureRuntimeLockFilePath is { Length: > 0 } captureRuntimeLockPath &&
                    localProfile.CaptureRuntimeLockFileSha256 is { Length: 64 } &&
                    Directory.Exists(captureRuntimeDirectory) && File.Exists(captureRuntimeLockPath))
                {
                    coreProjectCaptureAvailable = true;
                    coreProjectCaptureUnavailableReason = string.Empty;
                }
                else if (localProfile.CaptureRuntimeDirectory is not null)
                    coreProjectCaptureUnavailableReason = "Project capture unavailable: the pinned capture SDK runtime or lock file is missing.";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            { coreProjectCaptureUnavailableReason = "Project capture unavailable: local runtime profile refused · " + ex.Message; }
        }
        if (ownerToken.IsCancellationRequested)
        {
            window.Close();
            actions.RequestStop();
            return;
        }
        window.Content = body;
        UpdateExportState();
        async Task RequestCloseAsync()
        {
            if (closing || closed) return;
            closing = true;
            SetBusy(true);
            status.Text = "Closing · cancellation requested; waiting for import action and cleanup. Dismiss any native picker.";
            try { cancellation.Cancel(); }
            catch (AggregateException ex) { ReportCleanup(ex); }
            // ConfirmAsync registers an exact-dialog hide; do not hide twice.
            await actions.StopAsync();
            if (closed) return;
            allowClose = true;
            dispatcher.TryEnqueue(() => window.Close());
        }

        void OnClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
        {
            if (allowClose) return;
            args.Cancel = true;
            _ = RequestCloseAsync();
        }
        void OnOwnerClosed(object sender, WindowEventArgs e) { if (!closed) _ = RequestCloseAsync(); }
        void OnClosed(object sender, WindowEventArgs e)
        {
            closed = true;
            try { cancellation.Cancel(); }
            catch (AggregateException ex) { ReportCleanup(ex); }
            actions.RequestStop();
            completion.TrySetResult(null);
        }
        owner.Closed += OnOwnerClosed;
        appWindow.Closing += OnClosing;
        window.Closed += OnClosed;
        using CancellationTokenRegistration ownerRegistration = ownerToken.Register(() =>
            dispatcher.TryEnqueue(() => _ = RequestCloseAsync()));
        try
        {
            window.Activate();
            if (ownerToken.IsCancellationRequested) _ = RequestCloseAsync();
            await completion.Task;
            await actions.StopAsync();
        }
        finally
        {
            owner.Closed -= OnOwnerClosed;
            appWindow.Closing -= OnClosing;
            window.Closed -= OnClosed;
            try { await Task.Run(publicationSession.Dispose); }
            catch (ToolCleanupUnconfirmedException ex) { ReportCleanup(ex); }
            try { await Task.Run(projectSnapshot.Dispose); }
            catch (Exception ex) { ReportCleanup(ex); }
        }
    }

    private static bool GeneratorRouteReceiptBytesAgree(ReadOnlySpan<byte> bytes,
        CSharpHlsGeneratorRouteReceipt receipt)
    {
        using JsonDocument document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement root = document.RootElement;
        string[] fields =
        [
            "schema", "status", "captureSha256", "hostPinsSha256", "attestationKeyId",
            "trustedPublicKeySha256", "steps", "attachedCaptureSha256", "finalHlsRequestSha256",
            "producerImageSha256", "producerSourceSnapshotSha256"
        ];
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != fields.Length)
            return false;
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
            if (!names.Add(property.Name)) return false;
        if (fields.Any(field => !names.Contains(field))) return false;

        string Text(string name) => root.GetProperty(name).ValueKind == JsonValueKind.String
            ? root.GetProperty(name).GetString() ?? string.Empty : string.Empty;
        bool SameDigest(string name, string expected) =>
            string.Equals(Text(name), expected, StringComparison.OrdinalIgnoreCase);
        if (root.GetProperty("steps").ValueKind != JsonValueKind.Array ||
            root.GetProperty("steps").GetArrayLength() != receipt.Steps.Count) return false;
        string[] stepFields =
        [
            "projectId", "inputCaptureSha256", "generatorRequestSha256", "requestDigest",
            "inputSnapshotSha256", "manifestSha256", "attestationSha256", "hostBudgetAttestationSha256",
            "isolationReceiptSha256", "generatedSourceCount", "zeroOutputObserved", "evidence",
            "execution", "attachedCaptureSha256"
        ];
        int index = 0;
        foreach (JsonElement step in root.GetProperty("steps").EnumerateArray())
        {
            if (step.ValueKind != JsonValueKind.Object || step.EnumerateObject().Count() != stepFields.Length ||
                stepFields.Any(field => !step.TryGetProperty(field, out _))) return false;
            string? projectId = step.GetProperty("projectId").ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => step.GetProperty("projectId").GetString(),
                _ => "<invalid>"
            };
            CSharpHlsGeneratorRouteStepReceipt expected = receipt.Steps[index++];
            if (!string.Equals(projectId, expected.ProjectId, StringComparison.Ordinal) ||
                !SameStepDigest(step, "inputCaptureSha256", expected.InputCaptureSha256) ||
                !SameStepDigest(step, "generatorRequestSha256", expected.GeneratorRequestSha256) ||
                !SameStepDigest(step, "requestDigest", expected.RequestDigest) ||
                !SameStepDigest(step, "inputSnapshotSha256", expected.InputSnapshotSha256) ||
                !SameStepDigest(step, "manifestSha256", expected.ManifestSha256) ||
                !SameStepDigest(step, "attestationSha256", expected.AttestationSha256) ||
                !SameStepDigest(step, "hostBudgetAttestationSha256", expected.HostBudgetAttestationSha256) ||
                !SameStepDigest(step, "isolationReceiptSha256", expected.IsolationReceiptSha256) ||
                step.GetProperty("generatedSourceCount").ValueKind != JsonValueKind.Number ||
                step.GetProperty("generatedSourceCount").GetInt32() != expected.GeneratedSourceCount ||
                step.GetProperty("zeroOutputObserved").ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                step.GetProperty("zeroOutputObserved").GetBoolean() != expected.ZeroOutputObserved ||
                step.GetProperty("evidence").GetString() != expected.Evidence ||
                step.GetProperty("execution").GetString() != expected.Execution ||
                !SameStepDigest(step, "attachedCaptureSha256", expected.AttachedCaptureSha256)) return false;
        }
        return Text("schema") == receipt.Schema && Text("status") == receipt.Status &&
            SameDigest("captureSha256", receipt.CaptureSha256) &&
            SameDigest("hostPinsSha256", receipt.HostPinsSha256) &&
            Text("attestationKeyId") == receipt.AttestationKeyId &&
            SameDigest("trustedPublicKeySha256", receipt.TrustedPublicKeySha256) &&
            SameDigest("attachedCaptureSha256", receipt.AttachedCaptureSha256) &&
            SameDigest("finalHlsRequestSha256", receipt.FinalHlsRequestSha256) &&
            SameDigest("producerImageSha256", receipt.ProducerImageSha256) &&
            SameDigest("producerSourceSnapshotSha256", receipt.ProducerSourceSnapshotSha256);

        static bool SameStepDigest(JsonElement step, string property, string expected) =>
            step.GetProperty(property).ValueKind == JsonValueKind.String &&
            string.Equals(step.GetProperty(property).GetString(), expected, StringComparison.OrdinalIgnoreCase);
    }
}
