using CircuitWeave.Studio.ToolProviders.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal enum PythonRuntimePanelOperation
{
    Inventory,
    Recheck,
    PackageMetadata,
    DeclarationReview
}

internal static class PythonRuntimePanelStatus
{
    internal const string CancellationRequested =
        "Cancellation requested · waiting for the current Python metadata operation to stop.";

    internal static string Cancelled(PythonRuntimePanelOperation operation) => operation switch
    {
        PythonRuntimePanelOperation.Inventory => "Inventory cancelled · no new byte snapshot was accepted.",
        PythonRuntimePanelOperation.Recheck => "Recheck cancelled · the existing snapshot was not refreshed; current files remain unverified.",
        PythonRuntimePanelOperation.PackageMetadata => "Package read cancelled · no new package observations were accepted.",
        PythonRuntimePanelOperation.DeclarationReview => "Declaration check cancelled · no new comparison was accepted.",
        _ => "Python metadata operation cancelled · no new result was accepted."
    };
}

internal sealed class PythonRuntimePanelCancellationState
{
    private CancellationTokenSource? explicitlyCancelledOperation;
    private PythonRuntimePanelOperation operationKind;

    internal void Request(CancellationTokenSource operation, PythonRuntimePanelOperation kind)
    {
        explicitlyCancelledOperation = operation;
        operationKind = kind;
    }

    internal void Invalidate() => explicitlyCancelledOperation = null;

    internal bool TryTakeCompletion(CancellationTokenSource operation, out string message)
    {
        if (!ReferenceEquals(explicitlyCancelledOperation, operation))
        {
            message = string.Empty;
            return false;
        }

        explicitlyCancelledOperation = null;
        message = PythonRuntimePanelStatus.Cancelled(operationKind);
        return true;
    }
}

internal sealed record PythonRuntimePanelProps(InstalledToolDeclaration? PythonEdaDeclaration);

internal sealed class PythonRuntimePanel : Component<PythonRuntimePanelProps>
{
    private CancellationTokenSource? operation;
    private readonly PythonRuntimePanelCancellationState cancellationState = new();
    private PythonRuntimePanelOperation activeOperation;

    private void FinishOperation(CancellationTokenSource run, Action<bool>? setBusy,
        Action<string>? setMessage)
    {
        if (!ReferenceEquals(operation, run)) return;
        operation = null;
        setBusy?.Invoke(false);
        if (cancellationState.TryTakeCompletion(run, out string cancellationMessage))
            setMessage?.Invoke(cancellationMessage);
    }

    public override Element Render()
    {
        (string? python, Action<string>? setPython) = UseState("");
        (string? venv, Action<string>? setVenv) = UseState("");
        (PythonRuntimeSnapshot? snapshot, Action<PythonRuntimeSnapshot?>? setSnapshot) = UseState<PythonRuntimeSnapshot?>(null);
        (PythonRuntimeComparison? comparison, Action<PythonRuntimeComparison?>? setComparison) = UseState<PythonRuntimeComparison?>(null);
        (IReadOnlyList<PythonPackageObservation>? packages, Action<IReadOnlyList<PythonPackageObservation>?>? setPackages) = UseState<IReadOnlyList<PythonPackageObservation>?>(null);
        (PythonEdaPackageInspection? declarationReview, Action<PythonEdaPackageInspection?>? setDeclarationReview) =
            UseState<PythonEdaPackageInspection?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState("Select separate base Python and venv directories. No code is executed.");
        void Invalidate()
        {
            cancellationState.Invalidate();
            operation?.Cancel(); setSnapshot(null); setComparison(null); setPackages(null); setDeclarationReview(null);
            setMessage("Selection changed · NotRun.");
        }
        async Task ReviewDeclarationAsync()
        {
            if (operation is not null || snapshot is null) return;
            activeOperation = PythonRuntimePanelOperation.DeclarationReview;
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true);
            setDeclarationReview(null);
            try
            {
                PythonEdaPackageInspection result = await Task.Run(() =>
                    PythonEdaPackageInspector.InspectAsync(Props.PythonEdaDeclaration, snapshot, run.Token), run.Token);
                if (!run.IsCancellationRequested)
                {
                    setDeclarationReview(result);
                    setMessage("Local declaration compared with captured metadata only · no imports, execution, resolver or launch permission.");
                }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { if (!run.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { FinishOperation(run, setBusy, setMessage); }
        }
        async Task ReadPackagesAsync()
        {
            if (operation is not null || snapshot is null) return;
            activeOperation = PythonRuntimePanelOperation.PackageMetadata;
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true); setPackages(null);
            try
            {
                IReadOnlyList<PythonPackageObservation> result = await Task.Run(() => PythonPackageInventory.ReadAsync(snapshot, run.Token), run.Token);
                if (!run.IsCancellationRequested) { setPackages(result); setMessage("Declared metadata only · selected metadata hashes matched the captured inventory · no execution authorized."); }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { if (!run.IsCancellationRequested) setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); }
            finally { FinishOperation(run, setBusy, setMessage); }
        }
        async Task CaptureAsync(bool recheck)
        {
            if (operation is not null) return;
            activeOperation = recheck ? PythonRuntimePanelOperation.Recheck : PythonRuntimePanelOperation.Inventory;
            using CancellationTokenSource run = new CancellationTokenSource(); operation = run; setBusy(true);
            try
            {
                if (recheck && snapshot is not null)
                {
                    PythonRuntimeComparison diff = await Task.Run(() => snapshot.CompareCurrentAsync(run.Token), run.Token);
                    if (!run.IsCancellationRequested)
                    {
                        setComparison(diff);
                        if (diff.Added + diff.Removed + diff.Changed != 0)
                        { setPackages(null); setDeclarationReview(null); }
                        setMessage(diff.Added + diff.Removed + diff.Changed == 0
                            ? "Observed files match · no execution authorized."
                            : "STALE · observed files differ · no execution authorized.");
                    }
                    return;
                }
                setSnapshot(null); setComparison(null); setPackages(null); setDeclarationReview(null); setMessage("Hashing selected trees · no code is executed…");
                PythonRuntimeSnapshot result = await Task.Run(() => PythonRuntimeSnapshot.CaptureAsync(python.Trim(), venv.Trim(), run.Token), run.Token);
                if (run.IsCancellationRequested) return;
                setSnapshot(result); setMessage("Byte inventory only · no version, publisher or execution authorization established.");
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { if (!run.IsCancellationRequested) { setComparison(null); setSnapshot(null); setPackages(null); setDeclarationReview(null); setMessage("Blocked · " + WorkbenchPreview.Text(ex.Message, 512)); } }
            finally { FinishOperation(run, setBusy, setMessage); }
        }
        UseEffect(() => () => { cancellationState.Invalidate(); operation?.Cancel(); operation = null; }, Array.Empty<object>());
        return VStack(6,
            TextBlock("Python runtime inventory · candidate").Bold().FontSize(20),
            TextBlock("Explicit byte inventory only; system libraries, environment and plugin behavior are not qualified."),
            TextBox(python, value => { setPython(value); Invalidate(); }, placeholderText: "Absolute base Python directory").AutomationName("Python base directory"),
            TextBox(venv, value => { setVenv(value); Invalidate(); }, placeholderText: "Absolute Python venv directory").AutomationName("Python venv directory"),
            HStack(6, Button("Inventory Python trees", () => _ = CaptureAsync(false))
                    .AutomationName("Capture a bounded SHA-256 inventory of the selected Python trees; does not execute code")
                    .IsEnabled(!busy),
                Button("Recheck Python trees", () => _ = CaptureAsync(true))
                    .AutomationName("Compare the selected Python trees with the captured inventory")
                    .IsEnabled(!busy && snapshot is not null),
                Button("Read package metadata", () => _ = ReadPackagesAsync())
                    .AutomationName("Read package metadata from the captured Python inventory without importing or executing packages")
                    .IsEnabled(!busy && snapshot is not null),
                Button("Compare python-eda declaration", () => _ = ReviewDeclarationAsync())
                    .AutomationName("Compare the local python-eda declaration with captured metadata only")
                    .IsEnabled(!busy && snapshot is not null),
                Button("Cancel inventory", () =>
                    {
                        if (operation is not { } active) return;
                        cancellationState.Request(active, activeOperation);
                        setMessage(PythonRuntimePanelStatus.CancellationRequested);
                        active.Cancel();
                    })
                    .AutomationName("Cancel the current Python inventory or metadata operation")
                    .IsEnabled(busy)),
            TextBlock(message).AutomationName("Python runtime inspection status"),
            snapshot is null ? Empty() : TextBlock($"{snapshot.FileSha256.Count} files · SHA-256 {snapshot.IdentitySha256} · NOT RUN")
                .AutomationName("Captured Python tree file count and inventory SHA-256; version and execution remain NotRun"),
            snapshot is null ? Empty() : TextBlock("python-eda declaration: " +
                (Props.PythonEdaDeclaration is null ? "NOT DECLARED" : "untrusted installed-dev-only metadata; not a pin")),
            declarationReview is null ? Empty() : VStack(4,
                TextBlock("Declaration comparison · " + declarationReview.State +
                    " · runtime snapshot " + declarationReview.RuntimeSnapshotSha256 +
                    " · launch capability: " + declarationReview.GrantsLaunchCapability).Bold(),
                ForEach(declarationReview.Requirements, requirement => TextBlock(
                    WorkbenchPreview.Text(requirement.Name, 128) + " · expected " +
                    WorkbenchPreview.Text(requirement.ExpectedVersion, 128) + " · observed " +
                    WorkbenchPreview.Text(requirement.ObservedVersion ?? "MISSING", 128) +
                    " · " + (requirement.Matches ? "MATCH" : "MISMATCH"))
                    .WithKey("python-declaration-" + requirement.Name))),
            packages is null ? Empty() : VStack(4,
                TextBlock($"{packages.Count} declared distributions · versions are unverified metadata").Bold(),
                ForEach(packages, package => TextBlock(WorkbenchPreview.Text(package.Name, 200) + " · " +
                    WorkbenchPreview.Text(package.Version, 200) + " · " + WorkbenchPreview.Text(package.MetadataPath, 300))
                    .WithKey(package.MetadataPath))),
            comparison is null ? Empty() : VStack(4,
                TextBlock($"Added {comparison.Added} · removed {comparison.Removed} · changed {comparison.Changed} · first 100 shown"),
                ForEach(comparison.Examples.Select((item, index) => (item, index)), row =>
                    TextBlock(row.item.Change + " · " + WorkbenchPreview.Text(row.item.Path, 512)).WithKey("python-diff-" + row.index))));
    }
}
