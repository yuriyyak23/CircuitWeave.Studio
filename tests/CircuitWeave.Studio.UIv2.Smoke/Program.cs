using System.Diagnostics;
using CircuitWeave.Studio.UIv2.Analytics;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.UIv2.Evidence;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Integrations;
using CircuitWeave.Studio.UIv2.Optimization;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Localization;
using System.Text;
using CircuitWeave.Studio.UIv2.Traceability;
using CircuitWeave.Studio.UIv2.Qa;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Panels;

bool runPolicyCompatibilityOnly = args.Length == 1 && args[0] == "--run-policy-compatibility";
bool processIsolationReceiptOnly = args.Length == 1 && args[0] == "--process-isolation-receipt-v1";
bool ownedOperationStateOnly = args.Length == 1 && args[0] == "--owned-operation-state";
bool toolOperationStateOnly = args.Length == 1 && args[0] == "--tool-operation-state";
bool physicalOperationStateOnly = args.Length == 1 && args[0] == "--physical-operation-state";
bool workspaceLoadCoordinatorOnly = args.Length == 1 && args[0] == "--workspace-load-coordinator";
bool freshGetHighLastGood = args.Length == 4 && args[0] == "--fresh-gethigh-r3-last-good";

bool freshGetValueRetention = args.Length == 4 && args[0] == "--fresh-getvalue-r3-workspace-retention";
bool acceptedWorkspaceStateOnly = args.Length == 1 && args[0] == "--accepted-workspace-state";
bool traceabilityPublication = args.Length == 2 && args[0] == "--traceability-publication";
bool traceabilityPublicationRefusal = args.Length == 2 && args[0] == "--expect-traceability-refusal";
bool csharpHlsPublicationHandoff = args.Length == 1 && args[0] == "--csharp-hls-publication-handoff";
bool syntheticAluOrdinaryImport = (args.Length is 1 or 2) && args[0] == "--synthetic-alu-ordinary-import";
if (args.Length != 0 && !syntheticAluOrdinaryImport && !traceabilityPublication && !traceabilityPublicationRefusal && !csharpHlsPublicationHandoff && !acceptedWorkspaceStateOnly && !workspaceLoadCoordinatorOnly && !freshGetHighLastGood && !freshGetValueRetention && !physicalOperationStateOnly && !toolOperationStateOnly && !ownedOperationStateOnly && !runPolicyCompatibilityOnly && !processIsolationReceiptOnly)
{
    throw new ArgumentException("Usage: run without arguments for contract fixtures, --accepted-workspace-state for isolated UI-STATE-03 checks, --workspace-load-coordinator for isolated UI-STATE-04 checks, --fresh-gethigh-r3-last-good <studio.project.json> <loader-receipt.json> <new-isolation-root> for pinned r3 refusal/cancellation retention checks, --physical-operation-state for isolated UI-STATE-05 checks, --tool-operation-state for isolated UI-STATE-06 checks, --owned-operation-state for isolated UI-STATE-07 checks, --run-policy-compatibility for isolated UI-MODE-01/UI-COMPAT-01 checks, --csharp-hls-publication-handoff for project-open handoff checks, --synthetic-alu-ordinary-import <studio.project.json> for SyntheticOnly structural import/refusal checks, --traceability-publication <studio.project.json> to inspect a real publication, or --expect-traceability-refusal <studio.project.json> to check a strict loader refusal.");
}

int checks = 0;
void Check(bool ok, string name)
{
    checks++;
    if (!ok) throw new InvalidOperationException("UIv2 smoke failed: " + name);
}

if (runPolicyCompatibilityOnly)
{
    Console.WriteLine($"UI-MODE-01/UI-COMPAT-01 smoke passed: {await RunPolicyCompatibilitySmoke.RunAsync()} checks.");
    return;
}

if (processIsolationReceiptOnly)
{
    Console.WriteLine($"Process-isolation receipt v1 smoke passed: {ProcessIsolationReceiptV1Smoke.Run()} checks.");
    return;
}

if (syntheticAluOrdinaryImport)
{
    string projectPath = args.Length == 2 ? args[1] :
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "SyntheticAlu", "studio.project.json");
    Console.WriteLine($"SyntheticOnly ALU ordinary UIv2 import smoke passed: {await SyntheticAluOrdinaryImportSmoke.RunAsync(projectPath)} checks.");
    return;
}

if (ownedOperationStateOnly)
{
    Console.WriteLine($"UI-STATE-07 smoke passed: {await OwnedOperationStateSmoke.RunAsync()} checks.");
    return;
}

if (toolOperationStateOnly)
{
    Console.WriteLine($"UI-STATE-06 smoke passed: {await ToolOperationStateSmoke.RunAsync()} checks.");
    return;
}

if (physicalOperationStateOnly)
{
    Console.WriteLine($"UI-STATE-05 smoke passed: {await PhysicalOperationStateSmoke.RunAsync()} checks.");
    return;
}

if (workspaceLoadCoordinatorOnly)
{
    int coordinatorChecks = await WorkspaceLoadCoordinatorSmoke.RunAsync();
    Console.WriteLine($"UI-STATE-04 smoke passed: {coordinatorChecks} checks.");
    return;
}

if (freshGetValueRetention)
{
    int freshChecks = await FreshGetValueR3WorkspaceSmoke.RunAsync(args[1], args[2], args[3]);
    Console.WriteLine($"Fresh GetValue r3 workspace retention smoke passed: {freshChecks} checks.");
    return;
}

if (freshGetHighLastGood)
{
    int freshChecks = await WorkspaceLoadCoordinatorSmoke.RunFreshGetHighR3Async(
        args[1], args[2], args[3]);
    Console.WriteLine($"Fresh GetHigh r3 last-good smoke passed: {freshChecks} checks.");
    return;
}

checks += AcceptedWorkspaceStateSmoke.Run();
if (acceptedWorkspaceStateOnly)
{
    Console.WriteLine($"UI-STATE-03 smoke passed: {checks} checks.");
    return;
}

checks += await WorkspaceLoadCoordinatorSmoke.RunAsync();
checks += await PhysicalOperationStateSmoke.RunAsync();
checks += await ToolOperationStateSmoke.RunAsync();
checks += await OwnedOperationStateSmoke.RunAsync();
// BASE: run merged lane-owned synthetic tests in the default pure suite only.
if (args.Length == 0)
{
    void RunLaneSmoke(string name, Action run)
    {
        int before = checks;
        run();
        Console.WriteLine($"PASS managed {name}: {checks - before} checks.");
    }

    RunLaneSmoke(nameof(ShellModePreferenceGrammarSmoke), () => checks += ShellModePreferenceGrammarSmoke.Run());
    RunLaneSmoke(nameof(EngineeringReadOnlySmoke), () => checks += EngineeringReadOnlySmoke.Run());
    RunLaneSmoke(nameof(EngineeringSourcePinSmoke), () => checks += EngineeringSourcePinSmoke.Run());
    RunLaneSmoke(nameof(PrototypeSourceAdmissionChecks), () => checks += PrototypeSourceAdmissionChecks.Run());
    RunLaneSmoke(nameof(PrototypeArtifactScopeChecks), () => checks += PrototypeArtifactScopeChecks.Run());
    RunLaneSmoke(nameof(QualificationScopeProjectionSmoke), () => QualificationScopeProjectionSmoke.Run(Check));
    RunLaneSmoke(nameof(FpgaQualificationScopeSmoke), () => FpgaQualificationScopeSmoke.Run(Check));
    RunLaneSmoke(nameof(AsicQualificationScopeSmoke), () => AsicQualificationScopeSmoke.Run(Check));
    RunLaneSmoke(nameof(CommonUiLocalizationSmoke), () => checks += CommonUiLocalizationSmoke.Run());
    RunLaneSmoke(nameof(SyntaxPaletteChecks), () => checks += SyntaxPaletteChecks.Run());

    // Adapt the production projection to the owner-authored fixture's neutral DTOs.
    // No copy of production selection, cancellation or pagination logic.
    static OperationPresentationSmoke.Page ToSmokePage(DiagnosticDisplayPage page) =>
        new(page.Total, page.Matches, page.Scanned, page.SearchComplete, page.PageIndex,
            page.Rows.Select(row => (row.Index, row.Preview)).ToArray());
    RunLaneSmoke(nameof(OperationPresentationSmoke), () => checks += OperationPresentationSmoke.Run(
        (tools, physical) => OperationPresentation.Build(tools, physical).Rows
            .Select(row => new OperationPresentationSmoke.Row(row.Lane.ToString(), row.RunId,
                row.Phase, row.Outcome, row.CanRequestCancel, row.HandedOff)).ToArray(),
        (renderedTools, renderedPhysical, liveTools, livePhysical) =>
            OperationPresentation.MatchesCancelable(
                OperationPresentation.Build(renderedTools, renderedPhysical).Rows
                    .Single(row => row.Lane == OperationDisplayLane.Graphviz),
                liveTools, livePhysical),
        (diagnostics, query, page, token) =>
            ToSmokePage(DiagnosticPresentation.Read(diagnostics, query, page, token))));
    RunLaneSmoke(nameof(OperationPresentationSmoke) + ".RunIndex", () =>
        checks += OperationPresentationSmoke.RunIndex((diagnostics, query, token) =>
        {
            var index = DiagnosticPresentation.BuildIndex(diagnostics, query, token);
            return (source, page, pageToken) =>
                ToSmokePage(DiagnosticPresentation.ReadPage(source, index, page, pageToken));
        }));
}

checks += await RunPolicyCompatibilitySmoke.RunAsync();

// UI-STATE / UI-LIFE: exact per-gate ticket ownership and shutdown.
using (var owner = new ProjectLoadGate())
using (var other = new ProjectLoadGate())
{
    Check(!owner.IsCurrent(new OperationTicket(0, CancellationToken.None)), "unstarted gate has no current ticket");
    var first = owner.Begin();
    var foreign = other.Begin();
    Check(first.Epoch == foreign.Epoch && owner.IsCurrent(first) &&
          other.IsCurrent(foreign), "independent gates can have equal epochs");
    Check(!owner.IsCurrent(new OperationTicket(first.Epoch, foreign.Token)) &&
          !owner.IsCurrent(new OperationTicket(first.Epoch, CancellationToken.None)) &&
          !other.IsCurrent(new OperationTicket(foreign.Epoch, first.Token)), "foreign or default token cannot own a gate");
    var replacementTicket = owner.Begin();
    Check(first.Token.IsCancellationRequested &&
          !owner.IsCurrent(new OperationTicket(replacementTicket.Epoch, first.Token)) &&
          !owner.IsCurrent(new OperationTicket(first.Epoch, replacementTicket.Token)) &&
          owner.IsCurrent(replacementTicket) &&
          other.IsCurrent(foreign), "replacement cancels only its own previous ticket");
    owner.Cancel();
    Check(replacementTicket.Token.IsCancellationRequested && !owner.IsCurrent(replacementTicket),
        "cancel invalidates exact ticket");
    var final = owner.Begin();
    Check(owner.IsCurrent(final), "a new operation can start after cancellation");
    owner.Dispose();
    owner.Dispose();
    Check(final.Token.IsCancellationRequested && !owner.IsCurrent(final) &&
          other.IsCurrent(foreign), "shutdown cancels current ticket and leaves other gate alone");
    bool refusedAfterDispose = false;
    try { owner.Begin(); }
    catch (ObjectDisposedException) { refusedAfterDispose = true; }
    Check(refusedAfterDispose, "disposed gate refuses new operation");
}

// UI-STATE-02: simulate dispatcher delivery after replacement, cancellation and shutdown.
using (var deliveryGate = new ProjectLoadGate())
{
    var callbacks = new Queue<Action>();
    int resultWrites = 0;
    bool running = true;
    var obsoleteTicket = deliveryGate.Begin();
    callbacks.Enqueue(() => deliveryGate.TryApply(obsoleteTicket, () => resultWrites++));
    callbacks.Enqueue(() => deliveryGate.TryApply(obsoleteTicket, () => running = false));
    var activeTicket = deliveryGate.Begin();
    while (callbacks.Count > 0) callbacks.Dequeue()();
    Check(resultWrites == 0 && running, "superseded result and finally cannot alter replacement operation");
    Check(deliveryGate.TryApply(activeTicket, () => resultWrites++) && resultWrites == 1,
        "current result applies on delivery");
    deliveryGate.Cancel();
    Check(!deliveryGate.TryApply(activeTicket, () => running = false) && running,
        "late cancel callback cannot overwrite explicit cancellation UI");
    var shutdownTicket = deliveryGate.Begin();
    deliveryGate.Dispose();
    Check(!deliveryGate.TryApply(shutdownTicket, () => resultWrites++) && resultWrites == 1,
        "queued shutdown callback cannot mutate UI");
}
{
    object acceptedView = new();
    object otherView = new();
    AcceptedWorkspaceIdentity<object> initialIdentity = default;
    Check(initialIdentity.Matches(null, 0), "initial no-project identity");
    AcceptedWorkspaceIdentity<object> acceptedIdentity = new(acceptedView, 1);
    Check(acceptedIdentity.Matches(acceptedView, 1) &&
          !acceptedIdentity.Matches(acceptedView, 2) &&
          !acceptedIdentity.Matches(otherView, 1), "accepted identity requires reference and revision");
    AcceptedWorkspaceIdentity<object> changedRoot = new(otherView, 1);
    Check(!changedRoot.Matches(acceptedView, 1) && changedRoot.Matches(otherView, 1),
        "root switch at same revision invalidates old callbacks");
    AcceptedWorkspaceIdentity<object> closedIdentity = new(null, 2);
    Check(!closedIdentity.Matches(otherView, 1) && closedIdentity.Matches(null, 2),
        "cleared workspace cannot match previous accepted callback");
}

int handoffKeepCalls = 0;
int handoffOpenCalls = 0;
bool handoffAccepted = await CSharpHlsPublicationHandoff.OpenAndKeepAsync(
    _ =>
    {
        handoffOpenCalls++;
        return Task.FromResult(true);
    },
    CancellationToken.None,
    () => handoffKeepCalls++);
Check(handoffAccepted && handoffOpenCalls == 1 && handoffKeepCalls == 1,
    "C# HLS publication is retained only after accepted open");

handoffKeepCalls = 0;
bool handoffRefused = await CSharpHlsPublicationHandoff.OpenAndKeepAsync(
    _ => Task.FromResult(false),
    CancellationToken.None,
    () => handoffKeepCalls++);
Check(!handoffRefused && handoffKeepCalls == 0,
    "refused C# HLS publication is not retained as opened");

using (var handoffCancelled = new CancellationTokenSource())
{
    var handoffStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    handoffKeepCalls = 0;
    Task<bool> opening = CSharpHlsPublicationHandoff.OpenAndKeepAsync(async token =>
    {
        handoffStarted.TrySetResult(true);
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        return true;
    }, handoffCancelled.Token, () => handoffKeepCalls++);
    await handoffStarted.Task;
    handoffCancelled.Cancel();
    bool canceledOutcome = await opening;
    Check(!canceledOutcome && handoffKeepCalls == 0,
        "cancellation during C# HLS open keeps prior session and does not retain candidate");
}

using (var lateCancel = new CancellationTokenSource())
{
    handoffKeepCalls = 0;
    bool committedBeforeCancel = await CSharpHlsPublicationHandoff.OpenAndKeepAsync(_ =>
    {
        lateCancel.Cancel();
        return Task.FromResult(true);
    }, lateCancel.Token, () => handoffKeepCalls++);
    Check(committedBeforeCancel && handoffKeepCalls == 1,
        "late cancellation cannot discard already accepted C# HLS publication");
}

using (var preCancelled = new CancellationTokenSource())
{
    preCancelled.Cancel();
    handoffOpenCalls = 0;
    handoffKeepCalls = 0;
    bool preCancelledOutcome = await CSharpHlsPublicationHandoff.OpenAndKeepAsync(_ =>
    {
        handoffOpenCalls++;
        return Task.FromResult(true);
    }, preCancelled.Token, () => handoffKeepCalls++);
    Check(!preCancelledOutcome && handoffOpenCalls == 0 && handoffKeepCalls == 0,
        "pre-cancelled C# HLS open does not start or retain a candidate");
}

if (csharpHlsPublicationHandoff)
{
    Console.WriteLine("UIv2 C# HLS publication handoff smoke PASS (accepted/refused/cancelled, no native UI).");
    return;
}

checks += ComparisonSmoke.Run();
checks += SourceEditorS01Checks.Run();
checks += SourceLocalizationSmoke.Run();
checks += SettingsLocalizationSmoke.Run();
checks += BindingsLocalizationSmoke.Run();
checks += HwirLocalizationSmoke.Run();
checks += ImportTemplateSmoke.Run();
checks += SourceStageThreeChecks.Run();
checks += OverviewCapabilitiesSmoke.Run();
checks += OverviewFocusPolicySmoke.Run();
checks += ToolProfileSmoke.Run();
checks += ToolCenterLayoutSmoke.Run();
checks += BindingMatrixLayoutSmoke.Run();
checks += ComparisonLayoutSmoke.Run();
checks += SourceWorkspaceLayoutSmoke.Run();
checks += SimulationWorkspaceLayoutSmoke.Run();
checks += await ArtifactTextPreviewSmoke.RunAsync();
checks += ManifestWatchSmoke.Run();
if (OperatingSystem.IsWindows())
{
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (!File.Exists(Path.Combine(root.FullName, "samples", "HybridCPU", "HybridCPU.cwsolution")))
        root = root.Parent ?? throw new InvalidOperationException("HybridCPU sample is unavailable.");
    string samplePath = Path.Combine(root.FullName, "samples", "HybridCPU", "HybridCPU.cwsolution");
    var sample = StudioSolutionFile.Read(samplePath);
    var admission = await new StudioWorkspaceLoader().OpenAsync(sample.Publication);
    var sampleSourceIndex = SourceWorkspaceIndex.ForAcceptedSession(admission.Value);
    var sampleEntry = sampleSourceIndex.Entries.FirstOrDefault(e => e.TextState == SourceTextState.Available);
    Check(admission.Success && SourceDocumentIdentity.Capture(admission.Value, 1, sampleEntry) is not null &&
        sampleEntry is not null && sampleSourceIndex.OpenText(sampleEntry)?.Lines.Any(l => l.Text.Contains("unchecked(")) == true,
        "HybridCPU sample admits and displays hash-bound C# source: " + admission.Error);
    var sampleSession = admission.Value!;
    // V2-CI-01: use a disposable copy of the exact repository sample, never mutate its publication.
    var integrityDirectory = Directory.CreateTempSubdirectory("cw-hybridcpu-integrity-");
    try
    {
        string sampleRoot = Path.GetDirectoryName(sample.Publication)!;
        string[] payloadPaths =
        [
            "scalar_addw.structural.hwir.json", "scalar_addw.sample.vcd",
            "hybridcpu.concept.graph.json", "CSharpSample/sample-source-inventory.json",
            "CSharpSample/sample-captured-sources.json", "scalar_addw.sample.mlir",
            "scalar_addw.sample.sv", "sample-verification.txt", "sample-physical.txt",
            "sample-bindings.json"
        ];
        foreach (string relative in payloadPaths.Append("studio.project.json"))
        {
            string target = Path.Combine(integrityDirectory.FullName, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(sampleRoot, relative), target);
        }
        string copiedManifest = Path.Combine(integrityDirectory.FullName, "studio.project.json");
        var loader = new StudioWorkspaceLoader();
        Check((await loader.OpenAsync(copiedManifest)).Success,
            "V2-CI-01 unchanged sample copy admits through ordinary loader");
        foreach (string relative in payloadPaths.Where(p => p.StartsWith("CSharpSample/", StringComparison.Ordinal)))
        {
            string target = Path.Combine(integrityDirectory.FullName, relative);
            byte[] original = File.ReadAllBytes(target);
            byte[] sameSize = (byte[])original.Clone();
            // Alter one ASCII space to a tab: valid JSON whitespace, different digest, same length.
            int space = Array.IndexOf(sameSize, (byte)' ');
            Check(space >= 0, "V2-CI-01 sample contains JSON whitespace");
            sameSize[space] = (byte)'\t';
            File.WriteAllBytes(target, sameSize);
            Check(!(await loader.OpenAsync(copiedManifest)).Success,
                "V2-CI-01 same-size mutation refused: " + relative);
            File.WriteAllBytes(target, original.Append((byte)' ').ToArray());
            Check(!(await loader.OpenAsync(copiedManifest)).Success,
                "V2-CI-01 wrong length refused: " + relative);
            string normalized = Encoding.UTF8.GetString(original).Replace("\r\n", "\n", StringComparison.Ordinal);
            Check(Encoding.UTF8.GetByteCount(normalized) < original.Length,
                "V2-CI-01 fixture contains manifest-bound CRLF bytes");
            File.WriteAllBytes(target, Encoding.UTF8.GetBytes(normalized));
            Check(!(await loader.OpenAsync(copiedManifest)).Success,
                "V2-CI-01 normalized payload refused: " + relative);
            File.Delete(target);
            Check(!(await loader.OpenAsync(copiedManifest)).Success,
                "V2-CI-01 missing payload refused: " + relative);
            File.WriteAllBytes(target, original);
            Check((await loader.OpenAsync(copiedManifest)).Success,
                "V2-CI-01 original bytes restored in disposable copy: " + relative);
        }
        // A manifest hash is necessary but not sufficient: a payload in the
        // wrong role or from a different inventory must not be joined even when
        // the disposable manifest's outer byte pins are all self-consistent.
        const string inventoryRelative = "CSharpSample/sample-source-inventory.json";
        const string capturedRelative = "CSharpSample/sample-captured-sources.json";
        string inventoryPath = Path.Combine(integrityDirectory.FullName, inventoryRelative);
        string capturedPath = Path.Combine(integrityDirectory.FullName, capturedRelative);
        byte[] manifestBytes = File.ReadAllBytes(copiedManifest);
        byte[] inventoryBytes = File.ReadAllBytes(inventoryPath);
        byte[] capturedBytes = File.ReadAllBytes(capturedPath);
        async Task<StudioLoadResult<StudioWorkspaceSession>> LoadRepinnedSample(string relative, byte[] payload)
        {
            File.WriteAllBytes(Path.Combine(integrityDirectory.FullName, relative), payload);
            var modified = System.Text.Json.Nodes.JsonNode.Parse(manifestBytes)!.AsObject();
            var pin = modified["artifacts"]!.AsArray().Single(a =>
                a?["relativePath"]?.GetValue<string>() == relative)!;
            pin["sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();
            pin["byteLength"] = payload.LongLength;
            File.WriteAllText(copiedManifest, modified.ToJsonString());
            return await loader.OpenAsync(copiedManifest);
        }
        try
        {
            // The inventory is itself valid JSON with correct pins, but is not
            // a captured-sources payload. The manifest assigns the wrong role.
            var wrongRole = await LoadRepinnedSample(capturedRelative, inventoryBytes);
            Check(!wrongRole.Success &&
                wrongRole.Error?.Contains("Captured sources inventory identity differs", StringComparison.Ordinal) == true,
                "V2-CI-01 repinned wrong-role payload rejected: " + wrongRole.Error);
            File.WriteAllBytes(capturedPath, capturedBytes);
            // Change only a valid metadata field in a separate synthetic copy
            // of the inventory. Captured bytes still reference the original
            // inventory hash. No old publication or historical pin is changed.
            var anotherInventory = System.Text.Json.Nodes.JsonNode.Parse(inventoryBytes)!.AsObject();
            anotherInventory["configuration"] = "DifferentSample";
            var mixed = await LoadRepinnedSample(inventoryRelative,
                Encoding.UTF8.GetBytes(anotherInventory.ToJsonString()));
            Check(!mixed.Success &&
                mixed.Error?.Contains("Captured sources inventory identity differs", StringComparison.Ordinal) == true,
                "V2-CI-01 mixed inventory/captured publication rejected with correct outer pins: " + mixed.Error);
        }
        finally
        {
            File.WriteAllBytes(inventoryPath, inventoryBytes);
            File.WriteAllBytes(capturedPath, capturedBytes);
            File.WriteAllBytes(copiedManifest, manifestBytes);
        }
        var restoredSample = await loader.OpenAsync(copiedManifest);
        Check(restoredSample.Success && restoredSample.Value?.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            restoredSample.Value.CapturedSourceTexts?.Count == 1,
            "V2-CI-01 original publication restored with unqualified captured text");
    }
    finally
    {
        integrityDirectory.Delete(recursive: true);
    }
    var sampleEvidence = EvidenceMatrixProjector.Build(sampleSession, 1, false);
    Check(sampleEvidence.Rows.Count == 1 &&
        sampleEvidence.Rows[0].Identity?.ArtifactId == "sample-verification.txt" &&
        sampleEvidence.Rows[0].Status == EvidenceRowStatus.Unqualified,
        "Verification exposes the pinned raw verification report and excludes the physical report");
    var sampleBindings = CircuitWeave.Studio.BindingsExplorer.BindingsManifestInspector.ParseManifest(
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(sample.Publication)!, "sample-bindings.json")));
    Check(sampleSession.MlirPreviews?.Any() == true && sampleSession.RtlPreviews?.Any() == true &&
        CircuitWeave.Studio.UIv2.Waveforms.WaveformArtifactAssociation.FindUnique(sampleSession.Artifacts,
            sampleSession.Signals, sampleSession.Timeline) is not null &&
        sampleSession.Artifacts.Count(a => a.Artifact.Kind == StudioArtifactKind.VerificationReport) == 2 &&
        sampleBindings is not null, "HybridCPU sample includes inspected stage previews and a pinned waveform");

    var saveDirectory = Directory.CreateTempSubdirectory("cw-solution-roundtrip-");
    string savePath = Path.Combine(saveDirectory.FullName, "Saved.cwsolution");
    try
    {
        sample.Write(savePath);
        var restored = StudioSolutionFile.Read(savePath);
        var tabs = restored.RestoreTabs(DocumentWorkspace.Initial);
        Check(restored.Publication == sample.Publication &&
            restored.CSharpInputs.SequenceEqual(sample.CSharpInputs) &&
            tabs.Active == WorkbenchView.Sources && tabs.Tabs.Contains(WorkbenchView.Hwir),
            "Studio solution preserves relative links and stage tabs after reopening");
        File.WriteAllText(savePath, """{"schema":"unsupported"}""");
        bool rejected;
        try { _ = StudioSolutionFile.Read(savePath); rejected = false; }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Unknown Studio solution version is refused");
    }
    finally
    {
        File.Delete(savePath);
        saveDirectory.Delete();
    }
}
// UXV2-QA: TEST-ONLY CI observations; not a claim that these steps ran.
// A workflow conclusion alone cannot convert missing/skipped smoke to PASS.
var syntheticCiPass = CiEvidenceGate.Assess("success",
    [new CiQaStep(CiEvidenceGate.BuildStep, "success"),
     new CiQaStep(CiEvidenceGate.SmokeStep, "success")], jobLogsReadable: true);
var ciWithoutSteps = CiEvidenceGate.Assess("failure", [], jobLogsReadable: false);
var ciWithoutSmoke = CiEvidenceGate.Assess("success",
    [new CiQaStep(CiEvidenceGate.BuildStep, "success"),
     new CiQaStep(CiEvidenceGate.SmokeStep, "skipped")], jobLogsReadable: true);
Check(syntheticCiPass.CanClaimPass &&
      !ciWithoutSteps.CanClaimPass &&
      ciWithoutSteps.Overall == CiQaOutcome.InfrastructureUnknown &&
      !ciWithoutSmoke.CanClaimPass &&
      ciWithoutSmoke.Smoke == CiQaOutcome.NotRun,
    "UXV2-QA no CI PASS from absent job steps/logs or skipped smoke");
Check(StageCatalog.All.Count == 8, "stage count");
Check(StageCatalog.All.Select(s => s.View).Distinct().Count() == 8, "unique routes");
Check(StageCatalog.All.Select(s => s.Id).SequenceEqual(Enum.GetValues<StageId>()), "stage order");
Check(StageCatalog.All.All(s => s.Tools.Length > 0), "tool labels");
Check(ToolRouteCatalog.All.Any(t => t.Id == "gtkwave"), "viewer route inventory");
Check(ToolRouteCatalog.All.Single(t => t.Id == "verible").Policy ==
      "Pinned explicit lint/format on admitted RTL",
    "Verible catalog reflects the existing explicit admitted-RTL actions");
Check(ToolRouteCatalog.All.Single(t => t.Id == "verilator").Policy ==
      "Pinned version probe only; compile/simulation blocked",
    "Verilator catalog distinguishes its version probe from unavailable compile/simulation");
Check(ToolRouteCatalog.All.Single(t => t.Id == "iverilog").Policy.Contains("compile-only", StringComparison.Ordinal) &&
      ToolRouteCatalog.All.Single(t => t.Id == "iverilog").Policy.Contains("vvp not launched", StringComparison.Ordinal),
    "Icarus route advertises compile-only without simulation");
var docs = DocumentWorkspace.Initial;
Check(docs.Active == WorkbenchView.Overview, "overview initial");
docs = docs.Open(WorkbenchView.Hwir).Open(WorkbenchView.Rtl);
Check(docs.Tabs.Count == 3 && docs.Active == WorkbenchView.Rtl, "opened documents");
docs = docs.Close(WorkbenchView.Hwir);
Check(docs.Tabs.Count == 2 && docs.Active == WorkbenchView.Rtl, "close another tab");
docs = docs.Close(WorkbenchView.Overview);
Check(docs.Tabs.Contains(WorkbenchView.Overview), "overview permanent");
var next = docs.NewSnapshot();
Check(next.Tabs.Count == 1 && next.Revision == docs.Revision + 1, "revision reset");

var recentTabs = DocumentWorkspace.Initial
    .Open(WorkbenchView.Hwir).Open(WorkbenchView.Rtl).Open(WorkbenchView.Sources);
Check(recentTabs.Recent.SequenceEqual([
    WorkbenchView.Sources, WorkbenchView.Rtl, WorkbenchView.Hwir, WorkbenchView.Overview]),
    "UXV2-DOCS recent view order is deterministic");
Check(recentTabs.CycleRecent().Active == WorkbenchView.Rtl,
    "UXV2-DOCS Ctrl+Tab selects previous active document");
Check(recentTabs.CycleRecent(true).Active == WorkbenchView.Overview,
    "UXV2-DOCS reverse MRU selects least recently activated open view");
Check(recentTabs.Activate(WorkbenchView.Rtl).Recent[0] == WorkbenchView.Rtl &&
      recentTabs.Activate(WorkbenchView.Rtl).Recent.Distinct().Count() == 4,
    "UXV2-DOCS activate existing tab moves it to MRU front without duplicates");
var closedActive = recentTabs.Close(WorkbenchView.Sources);
Check(closedActive.Active == WorkbenchView.Rtl &&
      !closedActive.Tabs.Contains(WorkbenchView.Sources) &&
      !closedActive.Recent.Contains(WorkbenchView.Sources),
    "UXV2-DOCS closing active tab selects last live document");
Check(recentTabs.Close(WorkbenchView.Overview) == recentTabs,
    "UXV2-DOCS project overview tab cannot be closed");
Check(recentTabs.Activate((WorkbenchView)300) == recentTabs &&
      recentTabs.Open((WorkbenchView)300) == recentTabs,
    "UXV2-DOCS invalid enum cannot create route");
var revalidatedTabs = recentTabs.NewSnapshot();
Check(revalidatedTabs.Tabs.SequenceEqual([WorkbenchView.Overview]) &&
      revalidatedTabs.Recent.SequenceEqual([WorkbenchView.Overview]) &&
      revalidatedTabs.Revision == recentTabs.Revision + 1,
    "UXV2-DOCS new accepted revision drops all previous tab history");
Check(CommandPaletteIndex.Find("systemverilog").SequenceEqual([WorkbenchView.Rtl]) &&
      CommandPaletteIndex.Find("unmatched lookup").Count == 0,
    "UXV2-DOCS quick open contains only known route IDs");
Check(CommandPaletteIndex.FindCommands("Open").Contains(StudioCommandId.OpenPublication) &&
      !CommandPaletteIndex.FindCommands("Open").Contains(StudioCommandId.Find),
    "UXV2-DOCS command palette includes only allowlisted UI actions");
Check(CommandPaletteIndex.FindCommands(new string('x', 129)).Count == 0 &&
      CommandPaletteIndex.Find(new string('x', 129)).Count == 0,
    "UXV2-DOCS bounded query length rejects overly long search");
Check(WorkspaceShortcutIndex.Resolve("O", true, false, false) ==
      WorkspaceShortcut.OpenPublication &&
      WorkspaceShortcutIndex.Resolve("Tab", true, false, false) ==
      WorkspaceShortcut.NextRecent &&
      WorkspaceShortcutIndex.Resolve("Tab", true, true, false) ==
      WorkspaceShortcut.PreviousRecent &&
      WorkspaceShortcutIndex.Resolve("W", true, false, false) ==
      WorkspaceShortcut.CloseActive,
    "UXV2-DOCS native shell key chord mapping");
Check(WorkspaceShortcutIndex.Resolve("P", true, false, false) ==
      WorkspaceShortcut.QuickOpen &&
      WorkspaceShortcutIndex.Resolve("P", true, true, false) ==
      WorkspaceShortcut.CommandPalette &&
      WorkspaceShortcutIndex.Resolve("Escape", false, false, false) ==
      WorkspaceShortcut.DismissPalette,
    "UXV2-DOCS quick navigation shortcuts and escape");
Check(WorkspaceShortcutIndex.Resolve("F", true, false, false) ==
      WorkspaceShortcut.None &&
      WorkspaceShortcutIndex.Resolve("F12", false, false, false) ==
      WorkspaceShortcut.ExactDefinition &&
      WorkspaceShortcutIndex.Resolve("P", true, false, true) ==
      WorkspaceShortcut.None,
    "UXV2-TRACE stage-local Ctrl+F remains reserved; F12 routed through strict gate");

// UXV2-SETTINGS: three focused, TEST-ONLY checks. No published bytes or EDA execution.
var defaults = UiUserPreferences.Default;
var malformedModePreferences = UiPreferenceStore.Parse("{bad-json");
var unknownModePreferences = UiPreferenceStore.Parse(
    "{\"Version\":2,\"Language\":\"English\",\"Theme\":\"System\",\"Density\":\"Balanced\",\"ReducedMotion\":true," +
    "\"ProfilePath\":null,\"ReportPath\":null,\"InstallRoot\":null,\"Recent\":[],\"CSharpHlsRequestedMode\":\"Unknown\"}");
var structurallyInvalidV1Preferences = UiPreferenceStore.Parse(
    "{\"Version\":1,\"Language\":\"English\",\"Theme\":\"Unknown\",\"Density\":\"Balanced\",\"ReducedMotion\":true,\"Recent\":[]}");
Check(UiPreferenceStore.Parse("{\"Version\":1,\"Language\":\"Russian\",\"Theme\":\"Dark\",\"Density\":\"Compact\",\"ReducedMotion\":true,\"Recent\":[]}")
          .CSharpHlsRequestedMode == UiCSharpHlsModePreference.LegacyStrict &&
      defaults.CSharpHlsRequestedMode == UiCSharpHlsModePreference.LegacyStrict &&
      structurallyInvalidV1Preferences.CSharpHlsRequestedMode == UiCSharpHlsModePreference.Invalid &&
      malformedModePreferences.CSharpHlsRequestedMode == UiCSharpHlsModePreference.Invalid &&
      unknownModePreferences.CSharpHlsRequestedMode == UiCSharpHlsModePreference.Invalid &&
      UiPreferenceStore.Load(Path.Combine(Path.GetTempPath(), "nonexistent-uiv2-settings-" +
          Guid.NewGuid().ToString("N"), "settings.json")) == defaults &&
      !PassiveSetupInspection.NotRun.Approved,
    "SET: v1/missing settings retain legacy strict; malformed or unknown mode refuses without approval");

string danglingLinkRoot = Path.Combine(Path.GetTempPath(), "cwstudio-dangling-mode-link-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(danglingLinkRoot);
string danglingLinkPath = Path.Combine(danglingLinkRoot, "preferences.json");
bool danglingLinkCreated = false;
try
{
    File.CreateSymbolicLink(danglingLinkPath, Path.Combine(danglingLinkRoot, "missing-target.json"));
    danglingLinkCreated = true;
}
catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or NotSupportedException)
{
    Console.WriteLine("SKIP dangling preference symlink check: this Windows account cannot create the temporary link.");
}
if (danglingLinkCreated)
{
    try
    {
        Check(UiPreferenceStore.Load(danglingLinkPath).CSharpHlsRequestedMode == UiCSharpHlsModePreference.Invalid,
            "SET: dangling preference symlink refuses instead of selecting LegacyStrict");
    }
    finally
    {
        File.Delete(danglingLinkPath);
        Directory.Delete(danglingLinkRoot);
    }
}
else
{
    Directory.Delete(danglingLinkRoot);
}

string pickedSetupProfile = Path.Combine(Path.GetTempPath(), "external-tools.local.json");
using (var setupPickerGate = new ProjectLoadGate())
{
    var firstSetupPick = setupPickerGate.Begin();
    var latestSetupPick = setupPickerGate.Begin();
    Check(UiPreferenceStore.StagePickedPath(defaults, "profile", pickedSetupProfile,
              setupPickerGate.IsCurrent(firstSetupPick)) is null &&
          UiPreferenceStore.StagePickedPath(defaults, "profile", null,
              setupPickerGate.IsCurrent(latestSetupPick)) is null &&
          UiPreferenceStore.StagePickedPath(defaults, "profile", pickedSetupProfile,
              setupPickerGate.IsCurrent(latestSetupPick)) ==
              (defaults with { ProfilePath = pickedSetupProfile }),
        "SET: only a current non-cancelled picker stages a path hint");
    setupPickerGate.Cancel();
    Check(UiPreferenceStore.StagePickedPath(defaults, "profile", pickedSetupProfile,
              setupPickerGate.IsCurrent(latestSetupPick)) is null &&
          UiPreferenceStore.StagePickedPath(defaults, "profile", "wrong.json", true) is null,
        "SET: invalidated setup picker and invalid profile hint leave preferences unchanged");
}

byte[] originalArtifact = Encoding.UTF8.GetBytes("module cpu; // original SystemVerilog\nendmodule");
byte[] unmodified = originalArtifact.ToArray();
var russianUi = defaults with { Language = UiLanguage.Russian };
Check(UiStrings.Overview(russianUi.Language) == "Обзор проекта" &&
      originalArtifact.SequenceEqual(unmodified) &&
      UiPreferenceStore.Parse("{\"Version\":1,\"Language\":\"Russian\",\"Theme\":\"Dark\",\"Density\":\"Compact\",\"ReducedMotion\":true,\"Recent\":[]}")
          .Language == UiLanguage.Russian,
    "SET: UI language is bounded and never transforms C#/SV artifact bytes");

string settingsRoot = Path.Combine(Path.GetTempPath(), "cwstudio-settings-smoke-" + Guid.NewGuid().ToString("N"));
string settingsFile = Path.Combine(settingsRoot, "preferences.json");
var persistDraft = defaults with
{
    Language = UiLanguage.Russian, Theme = UiThemeChoice.Dark,
    Density = VisualDensity.Compact, ReducedMotion = false,
    CSharpHlsRequestedMode = UiCSharpHlsModePreference.Engineering,
    ProfilePath = pickedSetupProfile,
    Recent = [Path.Combine(Path.GetTempPath(), "fixture", "studio.project.json")]
};
try
{
    bool saved = UiPreferenceStore.TrySave(persistDraft, out _, settingsFile);
    var reopened = UiPreferenceStore.Load(settingsFile);
    string serializedSettings = Encoding.UTF8.GetString(File.ReadAllBytes(settingsFile));
    Check(saved && reopened.Language == persistDraft.Language && reopened.Theme == persistDraft.Theme &&
          reopened.Density == persistDraft.Density && reopened.ReducedMotion == persistDraft.ReducedMotion &&
          reopened.CSharpHlsRequestedMode == persistDraft.CSharpHlsRequestedMode &&
          reopened.ProfilePath == persistDraft.ProfilePath && reopened.Recent.SequenceEqual(persistDraft.Recent) &&
          serializedSettings.Contains("\"Version\":2", StringComparison.Ordinal) &&
          serializedSettings.Contains("\"CSharpHlsRequestedMode\":\"Engineering\"", StringComparison.Ordinal),
        "SET: versioned requested mode and UI preferences survive reopening the local settings file");
    byte[] validSettings = File.ReadAllBytes(settingsFile);
    bool rejectedNullRecent = !UiPreferenceStore.TrySave(persistDraft with { Recent = null! }, out _, settingsFile);
    Check(rejectedNullRecent && File.ReadAllBytes(settingsFile).SequenceEqual(validSettings) &&
          UiPreferenceStore.Load(settingsFile).Recent.SequenceEqual(persistDraft.Recent),
        "SET: null Recent list is rejected without throwing or replacing the last valid settings bytes");
    bool rejectedNullPreferences = !UiPreferenceStore.TrySave(null!, out _, settingsFile);
    Check(rejectedNullPreferences && File.ReadAllBytes(settingsFile).SequenceEqual(validSettings) &&
          UiPreferenceStore.Load(settingsFile).Recent.SequenceEqual(persistDraft.Recent),
        "SET: null preferences are rejected without throwing or replacing the last valid settings bytes");
}
finally
{
    if (Directory.Exists(settingsRoot)) Directory.Delete(settingsRoot, recursive: true);
}

var acceptedPaths = Enumerable.Range(0, 8).Select(i =>
    Path.Combine(Path.GetTempPath(), "fixture" + i, "studio.project.json")).ToArray();
var remembered = defaults;
foreach (string acceptedPath in acceptedPaths)
    remembered = UiPreferenceStore.RememberAccepted(remembered, acceptedPath);
var afterRefusedOrCancel = remembered; // Only successful loader admission calls RememberAccepted.
Check(remembered.Recent.Count == 6 && remembered.Recent[0] == acceptedPaths[^1] &&
      remembered.Recent.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 6 &&
      ReferenceEquals(afterRefusedOrCancel, remembered) &&
      DocumentWorkspace.Initial.NewSnapshot("accepted").ProjectId == "accepted",
    "WELCOME: six bounded recent hints; refusal/cancel cannot mutate accepted state");

foreach (var status in Enum.GetValues<DisplayTrust>())
    Check(!TrustPresentation.GrantsHardwareVerification(status), "no proof: " + status);
Check(!UiSafetyPolicy.CanExecuteExternalTools && !UiSafetyPolicy.CanCompileSources, "no executor");
Check(!UiSafetyPolicy.CanVerifyHardware, "no proof grant");
Check(UiSafetyPolicy.Preview(new string('x', 100), 20).Length > 20, "bounded preview");
Check(new UiLayoutState(ExplorerWidth: 999).Normalize().ExplorerWidth == 480, "layout bounds");
checks += WorkspaceLayoutLocalizationSmoke.Run();
UiLayoutState layout = new(InspectorVisible: true, OutputVisible: true);
UiLayoutState resized = layout.ResizePane(UiLayoutPane.Explorer, 252, 10_000)
    .ResizePane(UiLayoutPane.Inspector, 292, 10_000)
    .ResizePane(UiLayoutPane.Output, 152, -10_000);
Check(resized == new UiLayoutState(InspectorVisible: true, OutputVisible: true,
        ExplorerWidth: 480, InspectorWidth: 220, OutputHeight: 400) &&
    resized.Normalize() == resized,
    "pane drag directions and persistence bounds agree");

UiLayoutState hidden = new();
Check(hidden.ResizePane(UiLayoutPane.Inspector, 292, -20) == hidden &&
    hidden.ResizePane(UiLayoutPane.Explorer, 252, double.NaN) == hidden,
    "hidden panes and invalid pointer deltas preserve layout");
UiLayoutState keyboardResized = layout.ResizePaneByKeyboard(UiLayoutPane.Explorer, -8)
    .ResizePaneByKeyboard(UiLayoutPane.Inspector, 32)
    .ResizePaneByKeyboard(UiLayoutPane.Output, 8);
Check(keyboardResized.ExplorerWidth == 244 && keyboardResized.InspectorWidth == 324 &&
    keyboardResized.OutputHeight == 160 &&
    keyboardResized.ResizePaneByKeyboard(UiLayoutPane.Explorer, -8_000) ==
        keyboardResized.ResizePaneByKeyboard(UiLayoutPane.Explorer, 0, toMinimum: true) &&
    keyboardResized.ResizePaneByKeyboard(UiLayoutPane.Output, 0, toMaximum: true).OutputHeight == 400 &&
    hidden.ResizePaneByKeyboard(UiLayoutPane.Inspector, 8) == hidden,
    "keyboard pane resizing uses bounded steps, Home/End limits, and visibility");
Check(new SelectionIdentity("p", 2, "n").IsCurrent("p", 2, ["n"]), "exact node");
Check(!new SelectionIdentity("p", 2, "n").IsCurrent("p", 3, ["n"]), "old selection");
Check(!new ArtifactDocumentIdentity("p", 2, "a", new string('1',64))
    .IsCurrent("p", 2, "a", new string('2',64)), "wrong artifact digest");
// UXV2-DOCS exact artifact tabs: three targeted state/identity negatives.
// Synthetic test-only inspected records are NOT hardware evidence.
var exactSha = new string('a', 64);
var otherSha = new string('b', 64);
var declaredRtl = new StudioArtifactReference(
    "rtl-a", StudioArtifactKind.SystemVerilog, "rtl-a.sv", exactSha, 42);
var declaredOther = new StudioArtifactReference(
    "rtl-b", StudioArtifactKind.SystemVerilog, "rtl-b.sv", otherSha, 40);
var inspectedRtl = new StudioArtifactInspection(
    declaredRtl, "C:\\fixture\\rtl-a.sv", exactSha, true, 42);
var inspectedOther = new StudioArtifactInspection(
    declaredOther, "C:\\fixture\\rtl-b.sv", otherSha, true, 40);
var artifactSession = new StudioWorkspaceSession(
    "C:\\fixture\\studio.project.json",
    new StudioProjectManifest(StudioContractVersions.Project, "p", "TEST-ONLY",
        [declaredRtl, declaredOther]),
    new StudioGraphSnapshot(StudioContractVersions.Graph, "p", "top", "TEST-ONLY", [], []),
    [inspectedRtl, inspectedOther], null, null, null, null, []);
var artifactDocs = DocumentWorkspace.Initial.NewSnapshot("p");
var artifactA = ArtifactDocumentIdentity.Capture(artifactSession, artifactDocs.Revision, inspectedRtl)!;
var artifactB = ArtifactDocumentIdentity.Capture(artifactSession, artifactDocs.Revision, inspectedOther)!;
Check(artifactA is not null && artifactB is not null &&
    !(artifactA with { Sha256 = otherSha }).IsAdmitted(artifactSession, artifactDocs.Revision) &&
    !(artifactA with { Revision = artifactDocs.Revision - 1 }).IsAdmitted(
        artifactSession, artifactDocs.Revision) &&
    !artifactA.IsAdmitted(artifactSession with
        { Artifacts = [inspectedRtl, inspectedRtl, inspectedOther] }, artifactDocs.Revision),
    "UXV2-DOCS wrong SHA, stale revision and duplicate inspection fail closed");
artifactDocs = artifactDocs.OpenArtifact(artifactSession, artifactA)
    .OpenArtifact(artifactSession, artifactB)
    .SelectArtifactLine(artifactB, 2, 5)
    .ToggleArtifactSplit();
var splitClosed = artifactDocs.CloseArtifact(artifactA);
Check(artifactDocs.Artifacts.Secondary == artifactA &&
    splitClosed.Artifacts.Secondary is null &&
    splitClosed.ActiveArtifact == artifactB &&
    splitClosed.Artifacts.LineFor(artifactB) == 2,
    "UXV2-DOCS close secondary split falls back without leaking selection");
var orderedDocs = artifactDocs.Open(WorkbenchView.Rtl)
    .ActivateArtifact(artifactSession, artifactB).PinArtifact(artifactB);
int artifactStart = orderedDocs.Tabs.Count;
var artifactDrop = orderedDocs.ResolveArtifactDrop(
    orderedDocs, artifactStart + 1, artifactStart, outside: false);
var movedDocs = artifactDrop is { } move
    ? orderedDocs.MoveArtifact(move.Key, move.Index) : orderedDocs;
Check(movedDocs.Artifacts.Tabs.Select(t => t.Key).SequenceEqual([artifactB, artifactA]) &&
    movedDocs.Artifacts.Tabs[0].Pinned && movedDocs.ActiveArtifact == artifactB &&
    movedDocs.Artifacts.Secondary == artifactA && movedDocs.Artifacts.LineFor(artifactB) == 2 &&
    movedDocs.Tabs.SequenceEqual(orderedDocs.Tabs),
    "DOCS-01 valid artifact drag preserves selection, split, pin and stage order");
Check(orderedDocs.ResolveArtifactDrop(orderedDocs, 0, artifactStart, outside: false) is null &&
    orderedDocs.ResolveArtifactDrop(orderedDocs, artifactStart, 0, outside: false) is null &&
    orderedDocs.ResolveArtifactDrop(orderedDocs, artifactStart, artifactStart + 1, outside: true) is null,
    "DOCS-01 stage, cross-section and outside drops are refused");
Check(orderedDocs.ResolveArtifactDrop(orderedDocs.NewSnapshot("p"),
    artifactStart, artifactStart + 1, outside: false) is null,
    "DOCS-01 an old drag cannot reorder a new snapshot");
var badLayout = UiLayoutStore.Parse("not-json");
var resetLayout = UiLayoutStore.Restore(artifactDocs, artifactSession, badLayout);
Check(badLayout is null && resetLayout.Revision == artifactDocs.Revision &&
    resetLayout.Artifacts.Tabs.Count == 0 && resetLayout.ActiveArtifact is null,
    "UXV2-DOCS malformed persisted layout safely resets at current epoch");
var pinnedLayoutSource = artifactDocs.PinArtifact(artifactA);
var savedArtifactLayout = UiLayoutStore.Capture(pinnedLayoutSource, layout);
var nextArtifactRevision = artifactDocs.NewSnapshot("p");
var restoredArtifactLayout = UiLayoutStore.Restore(nextArtifactRevision, artifactSession,
    UiLayoutStore.Parse(UiLayoutStore.Serialize(savedArtifactLayout)));
Check(restoredArtifactLayout.Revision == nextArtifactRevision.Revision &&
    restoredArtifactLayout.Artifacts.Tabs.Select(t => t.Key.ArtifactId)
        .SequenceEqual(["rtl-a", "rtl-b"]) &&
    restoredArtifactLayout.Artifacts.Tabs.All(t => t.Key.Revision == nextArtifactRevision.Revision) &&
    restoredArtifactLayout.Artifacts.Tabs[0].Pinned &&
    restoredArtifactLayout.ActiveArtifact?.ArtifactId == "rtl-b" &&
    restoredArtifactLayout.Artifacts.Secondary?.ArtifactId == "rtl-a" &&
    restoredArtifactLayout.Artifacts.Tabs.All(t =>
        t.Key.Sha256 == (t.Key.ArtifactId == "rtl-a" ? exactSha : otherSha) &&
        t.Key.ViewKind == nameof(StudioArtifactKind.SystemVerilog)),
    "UXV2-DOCS exact tabs re-admit at the new revision and restore order, pin, active and secondary identities");
var wrongShaLayout = savedArtifactLayout with
{
    Artifacts = savedArtifactLayout.Artifacts.Select(t => t.ArtifactId == "rtl-a"
        ? t with { Sha256 = otherSha } : t).ToArray()
};
var refusedWrongShaRestore = UiLayoutStore.Restore(nextArtifactRevision, artifactSession, wrongShaLayout);
var missingArtifactSession = artifactSession with { Artifacts = [inspectedRtl] };
var refusedMissingRestore = UiLayoutStore.Restore(nextArtifactRevision, missingArtifactSession,
    savedArtifactLayout);
Check(refusedWrongShaRestore.Artifacts.Tabs.Count == 0 &&
      refusedWrongShaRestore.ActiveArtifact is null &&
      refusedMissingRestore.Artifacts.Tabs.Count == 0 && refusedMissingRestore.ActiveArtifact is null &&
      refusedWrongShaRestore.Revision == nextArtifactRevision.Revision &&
      refusedMissingRestore.Revision == nextArtifactRevision.Revision,
    "UXV2-DOCS wrong SHA or missing artifact rejects the entire restore without leaking an old-revision tab");

using var gate = new ProjectLoadGate();
var t1 = gate.Begin();
Check(gate.IsCurrent(t1), "active load");
var t2 = gate.Begin();
Check(!gate.IsCurrent(t1) && gate.IsCurrent(t2),
    "superseded load");
gate.Cancel();
Check(!gate.IsCurrent(t2), "cancelled load");


// S01 pure/contract negative smoke. These are TEST-ONLY DTOs, not producer evidence.
const string hashA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
const string hashB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
const string fileA = "C:\\fixture\\AssemblyA\\Add.cs";
const string fileB = "C:\\fixture\\AssemblyB\\Add.cs";
const string overloadInt = "M:Demo.Add.Sum(System.Int32)";
const string overloadLong = "M:Demo.Add.Sum(System.Int64)";
StudioSourceInventorySymbol MakeType(string assembly, string path) =>
    new("Demo.Add", assembly, "Class", 2,
        [new StudioSourceInventoryDeclaration(path, 1, 1, 2)],
        [
            new StudioSourceInventoryMember(overloadInt, "Method", 0,
                [new StudioSourceInventoryMemberLocation(path, 2, 5)]),
            new StudioSourceInventoryMember(overloadLong, "Method", null,
                [new StudioSourceInventoryMemberLocation(path, 3, 5)])
        ]);
var inventory = new StudioSourceInventory("demo", "test-only", hashA,
    [MakeType("AssemblyA", fileA), MakeType("AssemblyB", fileB)],
    CapturedSourceFiles: [
        new StudioCapturedSourceFile(fileA, hashA, 53),
        new StudioCapturedSourceFile(fileB, hashB, 53)
    ]);
var textA = "class Add {\n  int Sum(int x) => x;\n  long Sum(long x) => x;\n}";
var textB = "class Add {\n  int Sum(int x) => x+1;\n  long Sum(long x) => x+1;\n}";
var captured = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    { [fileA] = textA, [fileB] = textB };
var sourceIndex = SourceWorkspaceIndex.Create(inventory, captured);
Check(sourceIndex.Entries.Count == 6, "two assemblies and same-name overloads preserved");
Check(sourceIndex.Entries.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() == 6,
    "no cross-assembly/overload key collision");
Check(sourceIndex.Find(overloadInt).Count == 2, "full method ID search preserves assembly");
Check(sourceIndex.Find(fileA).Count == 3, "file path search");
Check(sourceIndex.Find("AssemblyB").Count == 3, "assembly search");
Check(sourceIndex.Find("Demo.Add").Count == 6, "type search");
var tree = sourceIndex.VisibleTree("", new HashSet<string>());
Check(tree.Count == 10 &&
    tree.Count(x => x.Level == SourceTreeLevel.Assembly) == 2 &&
    tree.Count(x => x.Level == SourceTreeLevel.Namespace) == 2 &&
    tree.Count(x => x.Level == SourceTreeLevel.Type) == 2 &&
    tree.Count(x => x.Level == SourceTreeLevel.Member) == 4, "hierarchy includes all identities");
var collapsedAssembly = new HashSet<string> { tree[0].Key };
Check(sourceIndex.VisibleTree("", collapsedAssembly).Count == 6,
    "expanded tree collapses one assembly without changing source identity");
Check(sourceIndex.VisibleTree(overloadLong, collapsedAssembly).Count == 8,
    "filter searches full IDs and exposes collapsed matched parents");
Check(SourceWorkspaceIndex.Create(null, null).Entries.Count == 0, "no inventory");
Check(SourceWorkspaceIndex.Create(inventory, null).Entries.All(x =>
    x.TextState == SourceTextState.InventoryOnly), "inventory but no captured text");
Check(SourceWorkspaceIndex.Create(inventory, new Dictionary<string, string>()).Entries
    .Any(x => x.TextState == SourceTextState.NoText), "declared captured file with missing text");
var chosen = sourceIndex.Entries.Single(x =>
    x.Assembly == "AssemblyA" && x.MemberId == overloadLong);
Check(chosen.TextState == SourceTextState.Available && sourceIndex.OpenText(chosen) is not null,
    "exact accepted captured file projection");

var codeView = SourceDocumentModel.Create("test-only", hashA, textA, 2000);
var solutionFixture = Directory.CreateTempSubdirectory("cw-solution-");
string solutionFixturePath = Path.Combine(solutionFixture.FullName, "Test.slnx");
string projectFixturePath = Path.Combine(solutionFixture.FullName, "Core.csproj");
string sourceFixturePath = Path.Combine(solutionFixture.FullName, "Example.cs");
try
{
    File.WriteAllText(solutionFixturePath,
        """<Solution><Project Path="Core.csproj"/><Project Path="../Outside.csproj"/></Solution>""");
    File.WriteAllText(projectFixturePath, """<Project><ItemGroup><PackageReference Include="Example"/></ItemGroup></Project>""");
    File.WriteAllText(sourceFixturePath, "class Example {}");
    var preview = SolutionOutline.Read(solutionFixturePath, CancellationToken.None);
    Check(preview.Children[0].Children[0].Children.Single().Label == "Example" &&
        preview.Children[0].Children[1].Children.Single().Label == "Example.cs" &&
        preview.Children[1].Label.Contains("unavailable", StringComparison.Ordinal),
        "Solution preview lists declared dependencies and local files but refuses out-of-scope projects");
    File.WriteAllText(solutionFixturePath,
        """<Solution><Project Path="Core.csproj"/><Project Path="Core.csproj"/></Solution>""");
    var duplicatePreview = SolutionOutline.Read(solutionFixturePath, CancellationToken.None);
    Check(duplicatePreview.Children.Length == 2 &&
        duplicatePreview.Children.All(node => node.Label.Contains("duplicate reference",
            StringComparison.Ordinal) && node.Children.Length == 0),
        "Solution preview preserves duplicate project declarations as ambiguous instead of silently collapsing them");
    File.WriteAllText(solutionFixturePath,
        """<Solution><Project Path="Core.csproj"/><Project Path="./Core.csproj"/></Solution>""");
    var aliasedDuplicatePreview = SolutionOutline.Read(solutionFixturePath, CancellationToken.None);
    Check(aliasedDuplicatePreview.Children.Length == 2 &&
        aliasedDuplicatePreview.Children.All(node => node.Label.Contains("duplicate reference",
            StringComparison.Ordinal) && node.Children.Length == 0),
        "Solution preview treats normalized path aliases as ambiguous duplicate declarations");
    File.WriteAllText(projectFixturePath, """<!DOCTYPE Project [<!ENTITY x SYSTEM "file:///missing">]><Project>&x;</Project>""");
    Check(SolutionOutline.Read(projectFixturePath, CancellationToken.None).Label.Contains("unavailable",
        StringComparison.Ordinal), "Solution preview refuses DTDs");
}
finally
{
    File.Delete(solutionFixturePath);
    File.Delete(projectFixturePath);
    File.Delete(sourceFixturePath);
    solutionFixture.Delete();
}
string syntaxText = "/* comment\r\n" + string.Concat(Enumerable.Repeat("still comment\r\n", 119)) +
    "end */ class C { string s = \"// literal\"; int n = 42; }";
var syntaxDoc = SourceDocumentModel.Create("test-only.cs", hashA, syntaxText);
var syntaxLine = syntaxDoc.VisibleWindow(121).Single();
var syntaxSpans = CSharpSyntaxColors.Create(syntaxDoc, CancellationToken.None).ForLine(syntaxLine);
Check(syntaxSpans.Select(span => (span.Kind, syntaxLine.Text[span.Span.Start..span.Span.End]))
        .SequenceEqual(new[] { (SourceSyntaxKind.Comment, "end */"), (SourceSyntaxKind.Keyword, "class"),
            (SourceSyntaxKind.Keyword, "string"), (SourceSyntaxKind.Literal, "\"// literal\""),
            (SourceSyntaxKind.Keyword, "int"), (SourceSyntaxKind.Number, "42") }),
    "C# syntax preserves offsets across pages and distinguishes comments, strings and numbers");
Check(codeView.Lines.Count == 4 && codeView.FindFirst("SUM(LONG") == 3,
    "line split and literal case-insensitive search");
Check(codeView.Window(3).First().Number == 3 &&
      codeView.Window(1000).First().Number == 4, "go to line is bounded");
Check(SourceDocumentModel.Create("test-only", hashA, new string('z', 1000), 128).Truncated,
    "oversized decoded text preview truncated");
Check(SourceDocumentModel.Create("test-only", hashA, textA).FindFirst("") is null,
    "empty literal source search disabled");
using (var cancelSource = new CancellationTokenSource())
{
    cancelSource.Cancel();
    bool cancelled = false;
    try { _ = SourceWorkspaceIndex.Create(inventory, captured, cancelSource.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "cancellation prevents stale projection");
}
var invalidInventory = inventory with
{
    CapturedSourceFiles = [new StudioCapturedSourceFile(fileA, "not-a-sha", 53)]
};
var invalid = SourceWorkspaceIndex.Create(invalidInventory, captured);
Check(invalid.Entries.Any(x => x.File == fileA && x.TextState == SourceTextState.Unsupported),
    "invalid source hash cannot show accepted preview");
var oversized = inventory with
{
    CapturedSourceFiles = [new StudioCapturedSourceFile(fileA, hashA, 2 * 1024 * 1024 + 1)]
};
Check(SourceWorkspaceIndex.Create(oversized, captured).Entries.Any(e =>
    e.File == fileA && e.TextState == SourceTextState.Unsupported),
    "oversized source cannot show preview");
// The loader normally rejects incorrect raw SHA/size before the session exists.
var acceptedGraph = new StudioGraphSnapshot(StudioContractVersions.Graph,
    "project-1", "root", "TEST-ONLY", [], [], Trust: StudioDocumentTrust.StructuralOnly);
var manifest = new StudioProjectManifest(StudioContractVersions.Project, "project-1",
    "TEST-ONLY", []);
var sourceMap = new StudioImportedSourceMap(StudioContractVersions.SourceMap,
    "project-1", "partial", [
        new StudioImportedSourceMapping("node-1",
            new StudioSourceLocation("repo", "commit", "Add.cs", 2, 5, "Demo.Add.Sum"),
            "AssemblyA", hashA, "candidate")
    ]);
var capturedArtifact = new StudioArtifactReference("captured", StudioArtifactKind.CapturedSources,
    "capture.json", hashA, 123);
var testSession = new StudioWorkspaceSession("test-only", manifest, acceptedGraph,
    [new StudioArtifactInspection(capturedArtifact, "test-only-capture", hashA, true, 123)],
    sourceMap, null, null, null, [], SourceInventory: inventory,
    CapturedSourceTexts: captured);
var sourceSelection = SourceWorkspaceSelection.Capture(testSession, 8, chosen);
Check(sourceSelection is not null && sourceSelection.IsCurrent(testSession, 8) &&
    !sourceSelection.IsCurrent(testSession, 9), "source selection invalidates on revision");
Check(SourceWorkspaceSelection.Capture(testSession with { Artifacts = [] }, 8, chosen) is null,
    "uninspected artifact cannot provide source selection");
Check(!sourceSelection!.IsCurrent(testSession with { Artifacts = [] }, 8),
    "removed artifact invalidates source selection");
Check(!sourceSelection.IsCurrent(testSession with
    { Artifacts = [new StudioArtifactInspection(capturedArtifact, "test-only-capture", hashB, true, 123)] }, 8),
    "wrong inspected artifact SHA invalidates source selection");
Check(!sourceSelection.IsCurrent(testSession with
    { SourceInventory = inventory with { CapturedSourceFiles =
        [new StudioCapturedSourceFile(fileA, hashB, 53)] } }, 8),
    "changed source file SHA invalidates exact selection");
Check(SourceHwirJump.BlockReason(testSession,
    sourceSelection, 8, false).Contains("blocked"),
    "candidate source-map does not authorize guessed HWIR jump");
Check(SourceHwirJump.BlockReason(testSession,
    sourceSelection, 9, false).Contains("revision"),
    "mismatched source revision blocks jump");
Check(SourceHwirJump.BlockReason(testSession,
    sourceSelection, 8, true).Contains("Stale"),
    "stale source map blocks jump");
Check(SourceHwirJump.BlockReason(testSession with { SourceMap = null },
    sourceSelection, 8, false).Contains("No accepted"),
    "absent source map blocks jump");

/* S04 test-only synthetic fixtures. Never represent a producer run or hardware proof. */
const string MlirPath = "/test-only/accepted/input.mlir";
string goodDigest = new string('a', 64);
string badDigest = new string('b', 64);
string mlirText = "module {\\n  hw.module @Leaf() {\\n    hw.output\\n  }\\n}\\n"
    .Replace("\\n", "\n");
var inspectedMlir = new OptimizationArtifactCapture(
    "mlir-a", MlirPath, goodDigest, 77, true, goodDigest, 77);
var capturedMlir = new OptimizationPreviewCapture(
    "mlir-a", MlirPath, goodDigest, 77, true, mlirText, null);
OptimizationPreviewDocument ProjectOne(
    OptimizationArtifactCapture artifact, params OptimizationPreviewCapture[] previews) =>
    OptimizationPreviewProjector.Capture("project-a", 11, [artifact], previews).Single();

var renderedMlir = ProjectOne(inspectedMlir, capturedMlir);
Check(renderedMlir.HasText, "S04 admitted MLIR preview visible");
Check(renderedMlir.Markers.Count == 2, "S04 lexical module grouping");
Check(renderedMlir.Lines.Count >= 3, "S04 bounded decoded rows");
Check(OptimizationPreviewProjector.Search(renderedMlir, "hw.module").Count == 1,
    "S04 search captured text");
Check(OptimizationPreviewProjector.Page(renderedMlir, 999).Count > 0,
    "S04 bounded page clamping");
Check(renderedMlir.Detail.Contains("no admitted pass journal", StringComparison.Ordinal),
    "S04 no fake pass timeline from MLIR blob");
Check(!renderedMlir.Detail.Contains("Completed", StringComparison.Ordinal),
    "S04 no invented pass completion");
Check(renderedMlir.Key.IsCurrent("project-a", 11, "mlir-a", goodDigest),
    "S04 exact artifact view identity");
Check(!renderedMlir.Key.IsCurrent("project-a", 12, "mlir-a", goodDigest),
    "S04 stale accepted revision rejected");
Check(!renderedMlir.Key.IsCurrent("project-b", 11, "mlir-a", goodDigest),
    "S04 cross-project selection rejected");
Check(!renderedMlir.Key.IsCurrent("project-a", 11, "mlir-a", badDigest),
    "S04 wrong SHA rejected");
Check(!renderedMlir.Key.IsCurrent("project-a", 11, "mlir-a", goodDigest, "pass-diff"),
    "S04 view kind is part of key");

Check(!ProjectOne(inspectedMlir).HasText, "S04 no preview is not a pass history");
Check(!ProjectOne(inspectedMlir, capturedMlir with { Sha256 = badDigest }).HasText,
    "S04 MLIR preview mismatch rejected");
Check(!ProjectOne(inspectedMlir, capturedMlir with { Size = 78 }).HasText,
    "S04 changed MLIR byte length rejected");
Check(!ProjectOne(inspectedMlir, capturedMlir with { AbsolutePath = "/test-only/other" }).HasText,
    "S04 foreign preview path rejected");
Check(!ProjectOne(inspectedMlir, capturedMlir, capturedMlir).HasText,
    "S04 ambiguous duplicate previews rejected");
Check(!ProjectOne(inspectedMlir with { DeclaredSha256 = badDigest }, capturedMlir).HasText,
    "S04 declared/observed digest mismatch rejected");
Check(!ProjectOne(inspectedMlir with { DeclaredSize = 78 }, capturedMlir).HasText,
    "S04 declared/observed size mismatch rejected");
Check(!ProjectOne(inspectedMlir with { ActualSha256 = "no sha" }, capturedMlir).HasText,
    "S04 invalid inspected digest rejected");
Check(!ProjectOne(inspectedMlir, capturedMlir with { Text = null, UnavailableReason = "Too large" }).HasText,
    "S04 loader-unavailable text remains unsupported");
var duplicateArtifacts = OptimizationPreviewProjector.Capture(
    "project-a", 11, [inspectedMlir, inspectedMlir], [capturedMlir]);
Check(duplicateArtifacts.Count == 2 && duplicateArtifacts.All(d => !d.HasText),
    "S04 ambiguous artifact identities cannot be used");

var longMlir = ProjectOne(inspectedMlir,
    capturedMlir with { Text = new string('q', 60_000) });
Check(longMlir.Truncated, "S04 large MLIR bounded and labeled");
Check(longMlir.Lines[0].Text.Length <= OptimizationPreviewProjector.MaxLineCharacters,
    "S04 per-line projection bounded");
var denseMlir = ProjectOne(inspectedMlir,
    capturedMlir with { Text = string.Concat(Enumerable.Repeat("hw.module @x\\n", 1200))
        .Replace("\\n", "\n") });
Check(denseMlir.Markers.Count <= OptimizationPreviewProjector.MaxMarkers,
    "S04 lexical module markers capped");
Check(OptimizationPreviewProjector.Search(denseMlir, "hw.module").Count <=
    OptimizationPreviewProjector.MaxHits, "S04 search results capped");
Check(OptimizationPreviewProjector.Search(denseMlir, new string('a', 129)).Count == 0,
    "S04 overlong search fails closed");


// S03 TEST-ONLY contract and bounded projection checks; not hardware evidence.
// S03 test-only structural fixtures: these are NOT compiled hardware,
// producer evidence, or verification success.
//
string shaA = new('a', 64);
string shaB = new('b', 64);
StudioGraphNode top = new("module:top", "top", StudioGraphNodeKind.Module);
StudioGraphNode op = new("op", "Add", StudioGraphNodeKind.Operation, "top", "32");
StudioGraphNode port = new("port", "out", StudioGraphNodeKind.OutputPort, "top", "32");
StudioGraphSnapshot Graph(IEnumerable<StudioGraphNode> nodes,
    IEnumerable<StudioGraphEdge>? edges = null, string topId = "module:top",
    string schema = StudioContractVersions.Graph) =>
    new(schema, "test-only:s03", topId, "TEST-ONLY graph",
        nodes.ToArray(), edges?.ToArray() ?? [],
        Trust: StudioDocumentTrust.StructuralOnly);

StudioWorkspaceSession Session(StudioGraphSnapshot graph,
    string actualSha, long actualSize = 128L,
    string? declaredSha = null, long? declaredSize = null)
{
    var artifact = new StudioArtifactReference("hw-1", StudioArtifactKind.HardwareIr,
        "test-only.hwir.json", declaredSha ?? shaA, declaredSize ?? 128L);
    var manifest = new StudioProjectManifest(StudioContractVersions.Project,
        "test-only-project", "TEST ONLY / no hardware proof", [artifact], "hw-1");
    return new StudioWorkspaceSession("TEST-ONLY/studio.project.json", manifest, graph,
        [new StudioArtifactInspection(artifact, "TEST-ONLY/test-only.hwir.json",
            actualSha, true, actualSize)], null, null, null, null, []);
}

var basic = Graph([top, op, port],
    [new("edge:real", "op", "port", StudioGraphEdgeKind.Drives)]);
var accepted = Session(basic, shaA);
var analyticsKinds = EngineeringAnalyticsProjection.Build(accepted, 7, false).Rows
    .Where(row => row.Group == "HWIR node kind").ToArray();
Check(analyticsKinds.Length == 3 && analyticsKinds.Sum(row => row.Value) == 3 &&
      analyticsKinds.All(row => row.Availability == "UI-derived / Unqualified" &&
          row.Origin is { Sha256: var digest } && digest == shaA),
    "Analytics kind counts use the exact admitted graph origin");
Check(!EngineeringAnalyticsProjection.Build(Session(basic, shaB), 7, false).Rows
          .Any(row => row.Group == "HWIR node kind") &&
      EngineeringAnalyticsProjection.Build(accepted, 7, true).Rows.Count == 0,
    "Analytics kind breakdown excludes wrong-SHA and stale graph captures");
var vcdArtifact = new StudioArtifactReference("analytics-vcd", StudioArtifactKind.VcdWaveform,
    "analytics.vcd", shaA, 42);
var vcdInspection = new StudioArtifactInspection(vcdArtifact, "TEST-ONLY/analytics.vcd", shaA, true, 42);
var analyticsVcdCatalog = new StudioSignalCatalog("test-only/v1", "analytics.vcd",
    [new("top.flag", "!", 1, "wire"), new("top.flagAlias", "!", 1, "wire"),
     new("top.bus", "#", 65, "wire")]);
var analyticsVcdSession = accepted with
{
    Project = accepted.Project with { Artifacts = [.. accepted.Project.Artifacts, vcdArtifact] },
    Artifacts = [.. accepted.Artifacts, vcdInspection],
    Signals = analyticsVcdCatalog,
    Timeline = new StudioVcdTimeline("test-only/v1", analyticsVcdCatalog, [], 0)
};
var vcdWidths = EngineeringAnalyticsProjection.Build(analyticsVcdSession, 7, false).Rows
    .Where(row => row.Group == "VCD declared width").ToArray();
Check(vcdWidths.Select(row => row.Value).SequenceEqual(new long?[] { 2, 0, 0, 0, 1 }) &&
      vcdWidths.All(row => row.Origin is { ArtifactId: "analytics-vcd", ByteLength: 42 } &&
          row.Origin.Sha256 == shaA),
    "Analytics VCD width distribution uses catalog entries including aliases and measured zero buckets");
Check(!EngineeringAnalyticsProjection.Build(analyticsVcdSession with { Project = accepted.Project }, 7, false)
          .Rows.Any(row => row.Group == "VCD declared width") &&
      EngineeringAnalyticsProjection.Build(analyticsVcdSession, 7, true).Rows.Count == 0,
    "Analytics VCD distribution requires a current manifest-bound artifact");
var (graphCapture, description) = HwirGraphCapture.Inspect(accepted, 7);
Check(graphCapture is not null && description.Contains("StructuralOnly"), "S03 exact accepted graph identity");
Check(graphCapture!.IsCurrent(accepted, 7), "S03 current artifact/revision");
Check(!graphCapture.IsCurrent(accepted, 8), "S03 old revision rejected");
Check(!graphCapture.IsCurrent(Session(basic with { SnapshotId = "other" }, shaA), 7),
    "S03 changed graph reference rejected");
Check(HwirGraphCapture.Inspect(null, 7).Capture is null, "S03 NoProject");
Check(HwirGraphCapture.Inspect(Session(basic, shaB), 7).Capture is null,
    "S03 wrong declared SHA");
Check(HwirGraphCapture.Inspect(Session(basic, shaA, actualSize: 129), 7).Capture is null,
    "S03 wrong declared size");
Check(HwirGraphCapture.Inspect(basicSessionWithoutArtifacts(), 7).Capture is null,
    "S03 NoArtifact");
var graphArtifactCollision = new StudioArtifactReference("hw-1",
    StudioArtifactKind.VerificationReport, "collision-report.json", shaB, 129);
var graphArtifactCollisionInspection = new StudioArtifactInspection(
    graphArtifactCollision, "TEST-ONLY/collision-report.json", shaB, true, 129);
Check(HwirGraphCapture.Inspect(accepted with
    {
        Artifacts = [.. accepted.Artifacts, graphArtifactCollisionInspection]
    }, 7).Capture is null &&
      HwirGraphCapture.Inspect(accepted with
    {
        Project = accepted.Project with
        { Artifacts = [.. accepted.Project.Artifacts, graphArtifactCollision] }
    }, 7).Capture is null &&
      HwirGraphCapture.Inspect(accepted with
    {
        Project = accepted.Project with { Artifacts = [] }
    }, 7).Capture is null,
    "S03 graph requires a unique exact manifest member across IDs and kinds");
Check(HwirGraphCapture.Inspect(Session(basic with { TopModuleId = "missing" }, shaA), 7)
    .Capture is null, "S03 missing TopModule");
Check(HwirGraphCapture.Inspect(Session(basic with { SchemaVersion = "unknown/v9" }, shaA), 7)
    .Capture is null, "S03 unsupported graph schema");

StudioWorkspaceSession basicSessionWithoutArtifacts() =>
    accepted with { Artifacts = Array.Empty<StudioArtifactInspection>() };

StudioGraphNode duplicate = new("op", "same ID", StudioGraphNodeKind.Register, "top");
var ambiguous = Graph([top, op, duplicate, port],
    [new("good", "module:top", "port", StudioGraphEdgeKind.Data),
     new("ambiguous", "op", "port", StudioGraphEdgeKind.Data),
     new("dangling", "unknown", "port", StudioGraphEdgeKind.Data),
     new("duplicate", "port", "module:top", StudioGraphEdgeKind.Clock),
     new("duplicate", "port", "module:top", StudioGraphEdgeKind.Clock)]);
// TEST-ONLY source-map bytes with exact project/revision/artifact digests.
var mapArtifact = new StudioArtifactReference("map-1", StudioArtifactKind.SourceMap,
    "TEST-ONLY/source-map.json", shaB, 100);
var mappedSession = accepted with
{
    Project = accepted.Project with { Artifacts = [.. accepted.Project.Artifacts, mapArtifact] },
    Artifacts = [.. accepted.Artifacts,
        new StudioArtifactInspection(mapArtifact, "TEST-ONLY/source-map.json", shaB, true, 100)],
    SourceMap = new StudioImportedSourceMap(StudioContractVersions.SourceMap,
        "test-only-project", "partial",
        [new StudioImportedSourceMapping("op",
            new StudioSourceLocation("repo", "commit", "A.cs", 2, 3, "Add"),
            "test-assembly", shaA, "candidate")])
};
var association = ExactSourceTargets.Resolve(mappedSession, 7, "op");
Check(association is not null &&
    association.GraphDocument.Revision == 7 &&
    association.GraphDocument.Sha256 == shaA &&
    association.SourceMapDocument.Sha256 == shaB &&
    ExactSourceTargets.Resolve(mappedSession with { Graph = ambiguous }, 7, "op") is null &&
    ExactSourceTargets.Resolve(mappedSession with
    {
        Artifacts = [.. accepted.Artifacts,
            new StudioArtifactInspection(mapArtifact, "TEST-ONLY/source-map.json", shaA, true, 100)]
    }, 7, "op") is null,
    "S03 duplicate graph ID/wrong map SHA -> Unmapped");

var idx = HwirGraphProjection.Index.Create(ambiguous);
Check(idx.Find("op") is null && idx.IssueCount == 4,
    "S03 duplicate node / edge and dangling edge quarantined");
var visible = idx.Project(null, null, HwirGraphProjection.GroupBy.Module,
    new HashSet<string>(), 1, false, false);
Check(visible.Edges.Count == 1 && visible.Edges[0].Edge.Id == "good",
    "S03 no phantom wires");
Check(idx.Project(null, null, HwirGraphProjection.GroupBy.Module,
    new HashSet<string>(), 1, false, false,
    edgeKindFilter: StudioGraphEdgeKind.Reset).Edges.Count == 0,
    "S03 filter is published edge-kind only");
Check(idx.Project(null, null, HwirGraphProjection.GroupBy.Module,
    new HashSet<string>(), 1, false, false,
    nodeFilter: n => n.Kind is StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort)
    .Nodes.All(n => n.Node.Kind == StudioGraphNodeKind.OutputPort),
    "S03 ports filter is explicit enum kind");

var instance = new StudioGraphNode("inst", "unresolved child",
    StudioGraphNodeKind.Instance, "top", Properties: new Dictionary<string, string>
    { ["targetModule"] = "unknown", ["targetStatus"] = "unresolved" });
var unresolved = Graph([top, instance]);
Check(HwirGraphProjection.Index.Create(unresolved).Project(null, null,
    HwirGraphProjection.GroupBy.Module, new HashSet<string>(), 1, false, false)
    .Edges.Count == 0, "S03 unresolved instance does not invent an edge");
try
{
    HwirGraphProjection.Index.Create(Graph([top,
        new("bad", "bad", (StudioGraphNodeKind)999, "top")]));
    Check(false, "S03 reject unknown numeric kind");
}
catch (ArgumentException) { Check(true, "S03 reject unknown numeric kind"); }

using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try { HwirGraphProjection.Index.Create(basic, cancelled.Token);
        Check(false, "S03 cancelled index"); }
    catch (OperationCanceledException) { Check(true, "S03 cancelled index"); }
    try { idx.Project(null, null, HwirGraphProjection.GroupBy.Module,
        new HashSet<string>(), 1, false, false, cancellationToken: cancelled.Token);
        Check(false, "S03 cancelled projection"); }
    catch (OperationCanceledException) { Check(true, "S03 cancelled projection"); }
}

checks += S03DirectedLayoutSmoke.Run();
checks += S03GraphWindowSmoke.Run();
checks += S03SearchNavigationSmoke.Run();

// 10k-node benchmark runs ONLY when the smoke executable is actually executed.
// No p95 host measurement is asserted by adding this source to a PR.
var scaleNodes = new List<StudioGraphNode> { top };
for (int i = 0; i < 10_000; i++)
    scaleNodes.Add(new StudioGraphNode("n" + i.ToString("D5"), "op" + i,
        StudioGraphNodeKind.Operation, "top", "32"));
var scaleEdges = new List<StudioGraphEdge>();
for (int i = 0; i < 9_999; i++)
    scaleEdges.Add(new StudioGraphEdge("e" + i, "n" + i.ToString("D5"),
        "n" + (i + 1).ToString("D5"), StudioGraphEdgeKind.Data));
var scaleGraph = Graph(scaleNodes, scaleEdges);
long beforeBytes = GC.GetTotalMemory(forceFullCollection: true);
var times = new List<double>();
HwirGraphProjection.Index? largeIndex = null;
for (int iteration = 0; iteration < 8; iteration++)
{
    var watch = Stopwatch.StartNew();
    largeIndex = HwirGraphProjection.Index.Create(scaleGraph);
    var sample = HwirDirectedLayout.Arrange(largeIndex.Project("n00001", null,
        HwirGraphProjection.GroupBy.Module, new HashSet<string>(), 2, true, false));
    watch.Stop();
    times.Add(watch.Elapsed.TotalMilliseconds);
    Check(sample.Nodes.Count <= HwirGraphProjection.MaxVisibleNodes &&
          sample.Edges.Count <= HwirGraphProjection.MaxVisibleEdges,
        "S03 10k bounded native rendering slice");
}
long afterBytes = GC.GetTotalMemory(forceFullCollection: true);
Check(largeIndex!.UniqueNodeCount == 10_001 &&
      largeIndex.ValidEdgeCount == 9_999, "S03 10k exact indexed identities");
var ordered = times.OrderBy(x => x).ToArray();
double p95 = ordered[(int)Math.Ceiling(ordered.Length * 0.95) - 1];
Console.WriteLine($"S03 TEST-ONLY 10k index + 2-hop projection p95={p95:F2} ms " +
    $"({ordered.Length} runs); retained memory delta={afterBytes - beforeBytes} bytes. " +
    "Record actual host and GUI results separately.");


BindingMatrixChecks.Run(Check);
checks += RtlS05Smoke.Run();
#region S07 test-only negative contract fixtures — never real hardware evidence
const string testShaReport = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
const string testShaReceipt = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
const string testShaHwir = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
const string testShaSource = "dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd";
var testGraph = new StudioGraphSnapshot(StudioContractVersions.Graph,
    "test-only-snapshot", "top", "TEST ONLY", [], []);
var reportRef = new StudioArtifactReference("report-A", StudioArtifactKind.VerificationReport,
    "reports/report-A.json", testShaReport, 32, "application/json");
var receiptRef = new StudioArtifactReference("receipt-A", StudioArtifactKind.CandidateRunProvenance,
    "reports/receipt-A.json", testShaReceipt, 64, "application/json");
var reportInspected = new StudioArtifactInspection(reportRef, "/test-only/report-A.json",
    testShaReport, true, 32);
var receiptInspected = new StudioArtifactInspection(receiptRef, "/test-only/receipt-A.json",
    testShaReceipt, true, 64);
var testProject = new StudioProjectManifest(StudioContractVersions.Project, "project-A",
    "TEST ONLY — not a verification run", [reportRef, receiptRef]);
var testCandidate = new StudioFormalRunCandidate("receipt-A", testShaReceipt,
    "sby", "producer-declared-version", "same-property-name", "PASS",
    "report-A", testShaReport, 1, "UNQUALIFIED");
StudioWorkspaceSession Fixture(IReadOnlyList<StudioArtifactInspection> artifacts,
    IReadOnlyList<StudioFormalRunCandidate>? candidates,
    StudioPublishedBuildState? buildState = null) =>
    new("/test-only/studio.project.json", testProject, testGraph, artifacts,
        null, null, null, null, [], BuildState: buildState, FormalRunCandidates: candidates);
var good = Fixture([reportInspected, receiptInspected], [testCandidate]);

var overviewNoProject = StageOverviewProjector.Build(null, false);
Check(overviewNoProject.Count == 8 && overviewNoProject.All(row =>
    row.Artifact == OverviewArtifactState.NoProject &&
    row.Execution == OverviewExecutionState.Unknown &&
    row.Evidence == OverviewEvidenceState.Unknown &&
    row.Tool == OverviewToolState.NotInspected),
    "UX P0 no project four independent unknown axes");
Check(overviewNoProject.Select(row => row.Stage.View).Distinct().Count() == 8,
    "UX P0 stage routes remain unique");
var overviewWithReport = StageOverviewProjector.Build(good, false);
var reportStage = overviewWithReport.Single(row => row.Stage.Id == StageId.Verification);
Check(reportStage.Artifact == OverviewArtifactState.Inspected &&
    reportStage.ObservedItems == 1 &&
    reportStage.Evidence == OverviewEvidenceState.Unqualified &&
    reportStage.Execution == OverviewExecutionState.Unknown,
    "UX P0 producer PASS cannot promote execution or proof");
Check(overviewWithReport.Where(row => row.Stage.Id != StageId.Verification)
        .All(row => row.Evidence == OverviewEvidenceState.Unknown),
    "UX P0 adjacent stage does not inherit producer claim");
Check(overviewWithReport.All(row => row.Tool == OverviewToolState.NotInspected),
    "UX P0 advertised tools do not mean installed or approved");
Check(overviewWithReport.Single(row => row.Stage.Id == StageId.Physical).Artifact ==
      OverviewArtifactState.NotAssessed,
    "UX P0 no physical adapter must not imply absent or signoff");
var overviewEmpty = StageOverviewProjector.Build(Fixture([], []), false);
Check(overviewEmpty.Single(row => row.Stage.Id == StageId.Verification).Artifact ==
      OverviewArtifactState.Absent &&
      overviewEmpty.All(row => row.Evidence == OverviewEvidenceState.Unknown),
    "UX P0 absent publication reports do not imply verification NotRun");
var overviewStale = StageOverviewProjector.Build(good, true);
Check(overviewStale.All(row => row.Artifact == OverviewArtifactState.Stale &&
    row.Execution == OverviewExecutionState.Unknown &&
    row.Evidence == OverviewEvidenceState.Unknown &&
    row.NextAction.Contains("Revalidate", StringComparison.Ordinal)),
    "UX P0 stale accepted capture cannot retain affirmative evidence");

var m = EvidenceMatrixProjector.Build(good, 4, false);
Check(EvidenceMatrixProjector.Build(Fixture([reportInspected], [testCandidate]), 4, false)
        .Rows.Single().FailReason.Contains("receipt", StringComparison.Ordinal) &&
    EvidenceMatrixProjector.Build(Fixture([receiptInspected], [testCandidate]), 4, false)
        .Rows.Single().FailReason.Contains("report", StringComparison.Ordinal),
    "S07 distinguishes unavailable formal receipt from unavailable report");
Check(m.Rows.Count == 1 && m.Rows[0].Method == EvidenceMethod.Formal,
    "S07 candidate produces exact report row");
Check(m.Rows[0].ProducerReport.Contains("PASS") &&
      m.Rows[0].Status == EvidenceRowStatus.Unqualified &&
      !m.Rows[0].IsIndependentlyQualified, "S07 producer PASS is not Verified");
Check(m.Filter(null, EvidenceRowStatus.Qualified).Count == 0,
    "S07 no manufactured Qualified");
Check(m.Rows[0].GoldenDigest == "Unknown" && m.Rows[0].RtlDigest == "Unknown" &&
      m.Rows[0].Assumptions == "Unknown" && m.Rows[0].Coverage == "Unknown",
    "S07 missing Golden, RTL, assumptions, coverage fail closed");
Check(m.Rows[0].Scope.Contains("producer-declared") &&
      m.Rows[0].FailReason.Contains("Unqualified"),
    "S07 bounded formal cannot become unbounded equivalence");
Check(!m.Rows[0].CanNavigateToMismatch && m.Rows[0].MismatchLink.Contains("Unmapped"),
    "S07 witness without admitted trace relation cannot navigate");
Check(m.Rows[0].Identity!.IsCurrent(good, 4, false) &&
      !m.Rows[0].Identity!.IsCurrent(good, 5, false) &&
      !m.Rows[0].Identity!.IsCurrent(good, 4, true),
    "S07 identity bound to revision and stale state");
Check(!m.Rows[0].Identity!.IsCurrent(
    good with { Project = testProject with { ProjectId = "different-project" } }, 4, false),
    "S07 same named report in different project is not current");
var duplicateManifest = good with {
    Project = testProject with { Artifacts = [reportRef, reportRef, receiptRef] }
};
Check(EvidenceMatrixProjector.Build(duplicateManifest, 4, false).Rows[0].Status ==
      EvidenceRowStatus.Blocked, "S07 duplicate manifest artifact identity blocks");
var duplicatedCandidates = EvidenceMatrixProjector.Build(
    Fixture([reportInspected, receiptInspected], [testCandidate, testCandidate]), 4, false);
Check(duplicatedCandidates.Rows.Count == 2 &&
      duplicatedCandidates.Rows.All(row => row.Status == EvidenceRowStatus.Blocked &&
                                           row.Identity is null) &&
      duplicatedCandidates.Rows.Select(row => row.Key).Distinct().Count() == 2,
    "S07 duplicate producer candidate has no selection identity or key collision");
var staleMatrix = EvidenceMatrixProjector.Build(good, 4, true);
Check(staleMatrix.Rows[0].ArtifactState == EvidenceArtifactState.Stale &&
      !staleMatrix.Rows[0].Identity!.IsCurrent(good, 4, true),
    "S07 stale accepted bytes never navigable");
var wrongReport = reportInspected with { ActualSha256 = testShaHwir };
var bad = Fixture([wrongReport, receiptInspected], [testCandidate]);
Check(EvidenceMatrixProjector.Build(bad, 4, false).Rows[0].Status == EvidenceRowStatus.Blocked &&
      EvidenceMatrixProjector.Build(bad, 4, false).Rows[0].Identity is null,
    "S07 wrong report SHA blocks inspection");
var wrongSize = reportInspected with { ActualSize = 31 };
Check(EvidenceMatrixProjector.Build(Fixture([wrongSize, receiptInspected], [testCandidate]), 4, false)
      .Rows[0].Status == EvidenceRowStatus.Blocked,
    "S07 wrong report size blocks inspection");
Check(EvidenceMatrixProjector.Build(Fixture([reportInspected], [testCandidate]), 4, false)
      .Rows[0].Status == EvidenceRowStatus.Blocked,
    "S07 missing receipt blocks inspection");
var alternativeTarget = new StudioPublishedBuildState("cwstudio.build-state/v1",
    "project-A", "build-A", "candidateOnly", testShaHwir, testShaSource,
    null, "different-target", "different-family", "backend", null, [], "TEST ONLY");
var targetMatrix = EvidenceMatrixProjector.Build(
    Fixture([reportInspected, receiptInspected], [testCandidate], alternativeTarget), 4, false);
Check(targetMatrix.Rows[0].Status == EvidenceRowStatus.Unqualified &&
      targetMatrix.Rows[0].Target.Contains("target digest, clock and mode Unknown"),
    "S07 mismatched target/clock/mode cannot be silently proven");
var noCandidate = EvidenceMatrixProjector.Build(
    Fixture([reportInspected], []), 4, false);
Check(noCandidate.Rows[0].Method == EvidenceMethod.Unknown &&
      noCandidate.Rows[0].Status == EvidenceRowStatus.Unqualified &&
      noCandidate.Rows[0].Scope.StartsWith("Unknown"),
    "S07 opaque or truncated report has no inferred claim or PASS");
Check(!noCandidate.Rows[0].CanNavigateToMismatch,
    "S07 same property name cannot open unrelated trace");
var absent = EvidenceMatrixProjector.Build(Fixture([], []), 4, false);
Check(absent.Rows[0].Status == EvidenceRowStatus.NotRun,
    "S07 absent reports are NotRun");
Check(EvidenceMatrixProjector.Build(null, 0, false).Rows[0].Status ==
      EvidenceRowStatus.NotRun, "S07 no project");
var many = Enumerable.Range(0, 140).Select(i =>
{
    var reference = reportRef with { Id = "test-only-" + i };
    return new StudioArtifactInspection(reference, "/test-only/" + i, testShaReport, true, 32);
}).ToArray();
var bounded = EvidenceMatrixProjector.Build(Fixture(many, []), 4, false);
Check(bounded.Rows.Count == EvidenceMatrixProjector.MaxRows &&
      bounded.TotalRows == 140 && bounded.Truncated, "S07 bounded report projection");
#endregion

checks += OptimizationS04Smoke.Run();
TraceabilityF12Smoke.Run(Check);
EvidenceS07Smoke.Run(Check);
WaveformSmoke.Run(Check);
RetireObservationSmoke.Run(Check);
PhysicalWorkspaceSmoke.Run(Check);
if (traceabilityPublication)
{
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader()
        .OpenAsync(Path.GetFullPath(args[1]));
    Check(loaded.Success && loaded.Value is not null,
        "real source-rich publication is admitted through StudioWorkspaceLoader: " +
        (loaded.Error ?? "no loader diagnostic"));
    StudioWorkspaceSession session = loaded.Value!;
    TraceabilitySnapshot traceability = TraceabilityProjector.Build(session, 1, false);
    Check(traceability.Admitted && traceability.ScopeAdmitted,
        "real source map and default HWIR graph have exact inspected publication identities");
    Check(!traceability.Truncated && traceability.Rows.Count == traceability.TotalRows &&
          traceability.TotalRows <= TraceabilityProjector.MaxProjectedRows,
        "large real source map fits the bounded traceability projection and remains searchable");
    Check(session.SourceMap is { Mappings.Count: > 0 } &&
          session.SourceMap.Mappings.All(mapping => mapping.Source is not null &&
              !string.IsNullOrWhiteSpace(mapping.GraphNodeId)),
        "real source-map rows preserve source locations and explicit graph-node endpoints");
    Check(session.SourceMap!.Mappings.All(mapping =>
              TraceabilityProjector.RtlRelation(new TraceRelationRow("audit", mapping.GraphNodeId,
                  mapping, TraceRelationStatus.ExactPublished, "audit")) ==
              TraceRtlRelationStatus.Unmapped) &&
          session.SourceMap.Mappings.All(mapping =>
              TraceabilityProjector.CandidateRtlSignalHint(new TraceRelationRow("audit",
                  mapping.GraphNodeId, mapping, TraceRelationStatus.ExactPublished, "audit")) is null),
        "current Core source map has no exact RTL lineage; missing bindings remain Unmapped");
    Check(traceability.Rows.Where(row => row.Mapping is not null).All(row =>
              TraceabilityProjector.SourceArtifactRelation(row) == TraceSourceArtifactStatus.Unmapped),
        "real SourceMap rows do not claim captured-source artifact identity without a producer crosswalk");
    if (session.RtlText is not null && session.RtlArtifactPath is not null)
    {
        string selectedRtlPath = Path.GetFullPath(session.RtlArtifactPath);
        StudioArtifactInspection[] selectedRtl = session.Artifacts.Where(item =>
            Path.GetFullPath(item.AbsolutePath).Equals(selectedRtlPath,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)).ToArray();
        Check(selectedRtl is [{ Artifact.Kind: StudioArtifactKind.SystemVerilog, HasDeclaredDigest: true }] &&
              selectedRtl[0].Artifact.ByteLength == selectedRtl[0].ActualSize &&
              string.Equals(selectedRtl[0].Artifact.Sha256, selectedRtl[0].ActualSha256,
                  StringComparison.OrdinalIgnoreCase),
            "real selected Icarus source resolves to one exact manifest-pinned RTL artifact");
        bool activeInclude = CircuitWeave.Studio.ToolProviders.External.IverilogSourcePolicy
            .HasActiveIncludeDirective(session.RtlText);
        Console.WriteLine("Selected RTL include-closure gate: " +
            (activeInclude ? "BlockedActiveInclude" : "ClosedSingleFile") +
            " · exact admitted source text inspected; no runner invoked.");
    }
    StudioImportedSourceMapping[] f12Samples = session.SourceMap.Mappings
        .Where(mapping => mapping.Source.Line is > 0).Take(4).ToArray();
    bool hasExactSourceSpans = session.SourceMap.Mappings.Any(mapping => mapping.Source.Line is > 0);
    if (hasExactSourceSpans)
    {
        Check(f12Samples.Length > 0 && f12Samples.All(mapping =>
                  ExactSourceTargets.Resolve(session, mapping.GraphNodeId, 1, false) is not null),
            "real publication rows with source spans retain exact SHA-bound F12 targets");
    }
    else
    {
        Check(session.SourceMap.Mappings.All(mapping =>
                  ExactSourceTargets.Resolve(session, mapping.GraphNodeId, 1, false) is null),
            "real publication without source spans fails closed for F12 navigation");
    }
    int exact = traceability.Rows.Count(row => row.Status == TraceRelationStatus.ExactPublished);
    int ambiguousCount = traceability.Rows.Count(row => row.Status == TraceRelationStatus.Ambiguous);
    int unmapped = traceability.Rows.Count(row => row.Status == TraceRelationStatus.Unmapped);
    int notAvailable = traceability.Rows.Count(row => row.Status == TraceRelationStatus.NotAvailable);
    Check(exact == session.SourceMap.Mappings.Count && ambiguousCount == 0 &&
          unmapped == traceability.TotalRows - session.SourceMap.Mappings.Count &&
          notAvailable == 0,
        "real source-map rows retain exact graph endpoints and graph-only nodes stay Unmapped");
    int rtlEndpointRows = session.SourceMap.Mappings.Count(mapping =>
        !string.IsNullOrWhiteSpace(mapping.RtlSignal));
    Console.WriteLine($"Real publication traceability: project={session.Project.ProjectId}; map={session.SourceMap.Mappings.Count}; projected={traceability.TotalRows}; ExactPublished map rows={exact}; Source artifact links=Unmapped; Ambiguous={ambiguousCount}; Unmapped graph rows={unmapped}; NotAvailable={notAvailable}; RTL candidate endpoint rows={rtlEndpointRows}; F12 rows={f12Samples.Length}.");
}
if (traceabilityPublicationRefusal)
{
    StudioLoadResult<StudioWorkspaceSession> refused = await new StudioWorkspaceLoader()
        .OpenAsync(Path.GetFullPath(args[1]));
    Check(!refused.Success && refused.Value is null &&
        refused.Error?.Contains("C# HLS design-index v3 requires one admitted RTL location map.",
            StringComparison.Ordinal) == true,
        "design-index v3 without its location map is strictly refused");
    Console.WriteLine("Expected UIv2 loader refusal observed: missing design-index v3 RTL location map.");
    return;
}
Console.WriteLine("UIv2 pure contract smoke: " + checks + " checks passed (no Windows GUI tested).");

internal static class FreshGetValueR3WorkspaceSmoke
{
    public static async Task<int> RunAsync(string manifestPath, string loaderReceiptPath, string isolatedRootPath)
    {
        int checks = 0;
        void Check(bool ok, string name) { checks++; if (!ok) throw new InvalidOperationException("Fresh GetValue r3 retention: " + name); Console.WriteLine("PASS: " + name); }
        static string Hash(byte[] b) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(b));
        const string manifestSha = "5d44ecfd3724f1f95c29bb6293581c1c5a82a2e8114281ad1dad0fcaf9c97697";
        const string receiptSha = "86483d07bf1e95bd9e2cd43101756e61b81c31005850da4ea8ed5600d12a15bd";
        string m = Path.GetFullPath(manifestPath), rp = Path.GetFullPath(loaderReceiptPath), root = Path.GetFullPath(isolatedRootPath);
        if (Directory.Exists(root) || File.Exists(root)) throw new IOException("Isolation root must be new.");
        byte[] mb = await File.ReadAllBytesAsync(m), rb = await File.ReadAllBytesAsync(rp);
        Check(mb.Length == 6325 && Hash(mb) == manifestSha, "exact GetValue manifest bytes");
        Check(rb.Length == 18455 && Hash(rb) == receiptSha, "exact positive loader receipt bytes");
        using var doc = System.Text.Json.JsonDocument.Parse(mb);
        var arts = doc.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
        Check(arts.Length == 20, "manifest contains all 20 exact artifact pins");
        Directory.CreateDirectory(root);
        async Task<string> Copy(string folder, bool corrupt)
        {
            string dst = Path.Combine(root, folder); Directory.CreateDirectory(dst);
            foreach (var a in arts)
            {
                string rel = a.GetProperty("relativePath").GetString()!;
                string src = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(m)!, rel));
                byte[] b = await File.ReadAllBytesAsync(src);
                Check(b.Length == a.GetProperty("byteLength").GetInt32() && Hash(b) == a.GetProperty("sha256").GetString(), "source pin " + a.GetProperty("id").GetString());
                if (corrupt && rel == "artifacts/candidate-graph.json") b = [.. b, 0];
                string outp = Path.GetFullPath(Path.Combine(dst, rel)); Directory.CreateDirectory(Path.GetDirectoryName(outp)!); await File.WriteAllBytesAsync(outp,b);
            }
            string outm=Path.Combine(dst,"studio.project.json"); await File.WriteAllBytesAsync(outm,mb); return outm;
        }
        var gateway=new ReadOnlyProjectGateway();
        var load=await gateway.OpenAsync(m,CancellationToken.None);
        Check(load.Success && load.Value is not null && load.Value.Project.ProjectId=="actual8080-getvalue-r3-candidateonly-20261211" && load.Value.Artifacts.Count==20,"ordinary loader accepts exact fresh GetValue project");
        var session=load.Value!;
        var bindings=BindingMatrixSnapshot.Empty(session.Project.ProjectId,BindingMatrixAvailability.NoArtifact,"Pinned candidate has no binding artifact.");
        var documents=DocumentWorkspace.Initial.NewSnapshot(session.Project.ProjectId).Open(WorkbenchView.Hwir);
        using var gate=new ProjectLoadGate(); var ticket=gate.Begin();
        var accepted=AcceptedWorkspaceState.Initial.TryAccept(AcceptedWorkspaceState.Initial.Identity,gate,ticket,ticket.Token,session,bindings,documents) ?? throw new InvalidOperationException("accept failed");
        var coordinator=new WorkspaceLoadCoordinator(gateway.OpenAsync,gateway.OpenCSharpHlsAsync,(s,_)=>Task.FromResult(BindingMatrixSnapshot.Empty(s.Project.ProjectId,BindingMatrixAvailability.NoArtifact,"No binding artifact.")));
        string refusalPath=await Copy("refusal",true); var refusalTicket=gate.Begin();
        var refusal=await coordinator.PrepareAsync(new(refusalPath),documents,[],refusalTicket.Token);
        Check(refusal.Status==WorkspaceLoadStatus.Refused && refusal.Prepared is null,"mutated copied graph refused");
        Check(ReferenceEquals(accepted.TryRetainAfterUnprepared(accepted.Identity,gate,refusalTicket,refusal),accepted),"refusal preserves accepted object");
        string cancelPath=await Copy("cancel",false); var entered=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); var release=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cc=new WorkspaceLoadCoordinator(gateway.OpenAsync,gateway.OpenCSharpHlsAsync,async(s,_)=>{entered.TrySetResult(true); await release.Task; return BindingMatrixSnapshot.Empty(s.Project.ProjectId,BindingMatrixAvailability.NoArtifact,"No binding artifact.");});
        var ct=gate.Begin(); var pending=cc.PrepareAsync(new(cancelPath),documents,[],ct.Token); await entered.Task.WaitAsync(TimeSpan.FromSeconds(30)); gate.RequestCancellation(); release.TrySetResult(true);
        var cancelled=(await pending.WaitAsync(TimeSpan.FromSeconds(30))).AtDelivery(gate.Owns(ct),ct.Token);
        Check(cancelled.Status==WorkspaceLoadStatus.Cancelled && cancelled.Prepared is null,"binding barrier cancellation");
        Check(ReferenceEquals(accepted.TryRetainAfterUnprepared(accepted.Identity,gate,ct,cancelled),accepted) && ReferenceEquals(accepted.Session,session) && ReferenceEquals(accepted.Documents,documents) && ReferenceEquals(accepted.Bindings,bindings) && accepted.Identity.Revision==documents.Revision && !accepted.IsStale,"cancellation preserves exact session/documents/bindings/revision/freshness");
        Console.WriteLine($"PIN manifest={mb.Length}/{manifestSha}; loaderReceipt={rb.Length}/{receiptSha}; isolated={root}"); return checks;
    }
}
