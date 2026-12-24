using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;
using HybridCPU.Compiler.HardwareBridge.SourceSnapshot;

if (Environment.GetEnvironmentVariable("CW_LIVE_MEASURE_COST") == "1")
{
    var before = CoreHlsLedgerCountersV1.Read();
    long started = Stopwatch.GetTimestamp();
    bool returned = false;
    try
    {
        await LiveLocalPublication.RunAsync();
        returned = true;
    }
    finally
    {
        long wallTicks = Stopwatch.GetTimestamp() - started;
        var after = CoreHlsLedgerCountersV1.Read();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "LocalCallerCostSample", stopwatchFrequency = Stopwatch.Frequency, wallTicks,
            processId = Environment.ProcessId, returned, exitCode = returned ? Environment.ExitCode : (int?)null,
            ledgerBefore = before, ledgerAfter = after
        }));
    }
}
else
{
    await LiveLocalPublication.RunAsync();
}

public static class LiveLocalPublication
{
    /// <summary>Runs a publication using the pinned local deployment and an optional owning workspace callback.</summary>
    public static async Task RunAsync(string? requestedProject = null, StudioCSharpHlsValidationMode? requestedMode = null,
        string? requestedProfile = null,
        Func<StudioWorkspaceSession, StudioAppliedRunV2, Action, CancellationToken, Task>? workspaceOwner = null,
        CancellationToken ownerToken = default)
    {
        const string provisionedProject = @"C:\Users\Yuriy\Desktop\8080-emulator-net-master\emu8080.Core\emu8080.Core.csproj";
        string project = requestedProject is null ? provisionedProject : Path.GetFullPath(requestedProject);
        if (!string.Equals(project, provisionedProject, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("This Host deployment has no approved capture context for the selected project.");
        if (requestedMode is not null && requestedMode != StudioCSharpHlsValidationMode.Engineering)
            throw new InvalidDataException("This Host deployment supports Engineering mode.");
        const string sdk = @"C:\Program Files\dotnet\sdk\11.0.101";
        const string graph = @"C:\Users\Yuriy\Desktop\HybridCPU Compilers\artifacts\HardwareBridge\BuildCache\bin\EvaluatedProjectGraph\EvaluatedProjectGraph.dll";
        string core = Environment.GetEnvironmentVariable("CW_LIVE_CORE_IMAGE") ?? @"C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Cli\bin\Release\net11.0\CircuitWeave.Cli.dll";
        const string context = @"C:\Users\Yuriy\Desktop\CW-Local8080\1f958ec1636d4e0dbbe09ee0ce0f2fcf\capture\getvalue-semantic-context.json";
        const string standardPolicyPath = @"C:\Users\Yuriy\AppData\Local\CircuitWeave\LocalRetention\1ec1fe762fdf47aaba158a4b48466f08\policy.json";
        const string stagedWorkspace = LocalProjectHost.HostGeneratedStagedWorkspace;
        string outputParent = Path.GetFullPath(Environment.GetEnvironmentVariable("CW_LIVE_OUTPUT_PARENT")
            ?? @"C:\Users\Yuriy\Desktop\CW-Local8080\live-v2");
        const string projectId = "csharp-hls-local-a43966528b148e6ffad53cc9e8137557ba19a643";
        bool lostAck = Environment.GetEnvironmentVariable("CW_LIVE_LOST_ACK") == "1";
        bool deferWorkspaceCommit = Environment.GetEnvironmentVariable("CW_LIVE_DEFER_WORKSPACE_COMMIT") == "1";
        bool deferredCommitRefused = false;
        bool gcActiveReader = Environment.GetEnvironmentVariable("CW_LIVE_GC_ACTIVE_READER") == "1";
        bool gcReleasedCapture = Environment.GetEnvironmentVariable("CW_LIVE_GC_RELEASED_CAPTURE") == "1";
        bool interruptLedgerInstall = Environment.GetEnvironmentVariable("CW_LIVE_INTERRUPT_LEDGER_INSTALL") == "1";
        bool cancelBeforeCas = Environment.GetEnvironmentVariable("CW_LIVE_CANCEL_BEFORE_CAS") == "1";
        bool cancelAfterCas = Environment.GetEnvironmentVariable("CW_LIVE_CANCEL_AFTER_CAS") == "1";
        using var hostCancellation = CancellationTokenSource.CreateLinkedTokenSource(ownerToken);
        bool recoverOnly = Environment.GetEnvironmentVariable("CW_LIVE_RECOVER_ONLY") == "1";

        Directory.CreateDirectory(outputParent);
        if (recoverOnly)
        {
            string recoveryMetaPath = Path.Combine(outputParent, "lost-ack-recovery.json");
            using JsonDocument meta = JsonDocument.Parse(File.ReadAllBytes(recoveryMetaPath));
            string recoverAuthorityRoot = meta.RootElement.GetProperty("authorityRoot").GetString()!;
            string recoveredWorkspace = meta.RootElement.GetProperty("recoveredWorkspace").GetString()!;
            string manifestPath = meta.RootElement.GetProperty("manifestPath").GetString()!;
            var recovery = meta.RootElement.GetProperty("recovery").Deserialize<CoreHlsLocalPublicationRecoveryPin>(JsonSerializerOptions.Web)
                ?? throw new InvalidDataException("Missing persisted publication recovery pin.");
            byte[] recoverAuthorityKey = File.ReadAllBytes(Path.Combine(outputParent, "lost-ack-authority.key"));
            byte[] manifest = File.ReadAllBytes(manifestPath);
            var receipt = CoreHlsCaptureEngineV1.ReconcileLocalPublication(recoverAuthorityRoot, recoverAuthorityKey, recovery,
                recoveredWorkspace, manifest, token: CancellationToken.None);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "RestartRecovered", receipt.Publication.InvocationId, receipt.Publication.AttemptId,
                receipt.Publication.ClaimId, publicationGeneration = receipt.Publication.Generation,
                receipt.Publication.PredecessorManifestSha256, receipt.Publication.AppliedRunManifestSha256,
                receipt.Publication.WorkspaceManifestSha256, receipt.LedgerSha256,
                receipt.AuthorityGeneration, casRepeats = 0
            }));
            return;
        }
        string? extendedPolicyPath = Environment.GetEnvironmentVariable("CW_LIVE_EXTENDED_POLICY");
        string policyPath = extendedPolicyPath ?? standardPolicyPath;
        byte[] policyBytes = File.ReadAllBytes(policyPath);
        using var policy = JsonDocument.Parse(policyBytes);
        string profile = extendedPolicyPath is null ? "Standard" : "ExtendedLocal";
        if (requestedProfile is not null && requestedProfile != profile)
            throw new InvalidDataException("The selected evidence profile differs from the provisioned policy.");
        if (policy.RootElement.GetProperty("profile").GetString() != profile)
            throw new InvalidDataException("Policy profile differs from the requested Local profile.");
        string[] observations = policy.RootElement.GetProperty("declaredObservations").EnumerateArray()
            .Select(row => row.GetString() ?? throw new InvalidDataException("Missing observation ID.")).ToArray();
        string[] required = policy.RootElement.GetProperty("requiredChecks").EnumerateArray()
            .Select(row => row.GetString() ?? throw new InvalidDataException("Missing required check ID.")).ToArray();
        string policySha = Sha(policyBytes);
        string coreRevision = ReadRevision("CW_LIVE_CORE_REVISION");
        string hbRevision = ReadRevision("CW_LIVE_HB_REVISION");
        string studioRevision = ReadRevision("CW_LIVE_STUDIO_REVISION");
        string provenancePath = Environment.GetEnvironmentVariable("CW_LIVE_PRODUCER_PROVENANCE")
            ?? throw new InvalidDataException("Missing Host-owned producer provenance path.");
        byte[] provenanceBytes = File.ReadAllBytes(provenancePath);
        string provenanceSha = Sha(provenanceBytes);
        string? sharedAuthorityRoot = Environment.GetEnvironmentVariable("CW_SHARED_AUTHORITY_ROOT");
        byte[] authorityKey = sharedAuthorityRoot is null
            ? RandomNumberGenerator.GetBytes(32)
            : File.ReadAllBytes(Path.Combine(outputParent, "lost-ack-authority.key"));
        string authorityRoot = sharedAuthorityRoot ?? Path.Combine(outputParent, "authority-" + Guid.NewGuid().ToString("N"));
        if (sharedAuthorityRoot is null) Directory.CreateDirectory(authorityRoot);
        using var workspace = new CoreHlsCaptureEngineV1(authorityRoot, authorityKey, sharedAuthorityRoot is null);
        bool observeAuthority = Environment.GetEnvironmentVariable("CW_LIVE_OBSERVE_AUTHORITY") == "1";
        string? openedAuthoritySha = observeAuthority ? Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1"))) : null;
        if (Environment.GetEnvironmentVariable("CW_LIVE_COLLECT_ONLY") == "1")
        {
            if (sharedAuthorityRoot is null)
                throw new InvalidDataException("Collection requires an existing Local authority.");
            workspace.CollectUnleasedCaptures(hostCancellation.Token);
            Console.WriteLine(JsonSerializer.Serialize(new { status = "LocalStoreCollected", completedUtc = DateTimeOffset.UtcNow }));
            return;
        }
        if (sharedAuthorityRoot is not null && Environment.GetEnvironmentVariable("CW_LIVE_COLLECT_BEFORE_ADMISSION") == "1")
        {
            workspace.CollectUnleasedCaptures(hostCancellation.Token);
            Console.WriteLine(JsonSerializer.Serialize(new { status = "LocalStoreCollectedBeforeAdmission" }));
        }
        Guid claim = Guid.NewGuid();
        StudioAppliedRunV2? accepted = null;
        StudioWorkspaceSession? inspectedSession = null;
        string? capabilitySha = null;
        byte[]? capabilityBytes = null;
        byte[]? acceptedCommitBytes = null;
        byte[]? recoveryWorkspaceManifest = null;
        string? commitSha = null;
        string? ledgerSha = null;
        string? workspaceSha = null;
        string? appliedManifestSha = null;
        long generation = 0;
        int commitLength = 0;
        Guid? invocation = null;
        Guid? attempt = null;
        string? releasedCaptureSha = null;
        LocalPublicationScope? releasedScope = null;
        string? releasedStageSha = null;
        CoreHlsLocalPublicationReceipt? cancelledReceipt = null;

        async Task<bool> Authorize(LocalPublicationScope.PublicationAuthorizationRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.Admission.ClaimId != claim)
                return false;
            return true;
        }

        async Task Consume(LocalPublicationScope.ConfirmedPublicationContext confirmed, Action revalidate, CancellationToken token)
        {
            revalidate();
            if (cancelAfterCas)
            {
                cancelledReceipt = confirmed.Receipt;
                hostCancellation.Cancel();
                token.ThrowIfCancellationRequested();
            }
            var a = confirmed.Authorization.Admission;
            var e = a.HostExecution ?? throw new InvalidDataException("Missing Host execution facts.");
            var expected = confirmed.Expected;
            var docs = confirmed.Authorization;
            var session = inspectedSession ?? throw new InvalidDataException("Missing inspected Studio workspace.");
            var consumer = new LiveAcceptedPublicationConsumer(value => accepted = value);
            Action? deferredAction = null;
            Task AcceptWorkspace(StudioWorkspaceSession heldSession, StudioAppliedRunV2 publication,
                Action acceptForCommit, CancellationToken deliveryToken)
            {
                if (!ReferenceEquals(heldSession, inspectedSession))
                    throw new InvalidDataException("The delivered workspace was superseded.");
                deliveryToken.ThrowIfCancellationRequested();
                if (workspaceOwner is not null)
                    return workspaceOwner(heldSession, publication, acceptForCommit, deliveryToken);
                if (deferWorkspaceCommit) deferredAction = acceptForCommit;
                else acceptForCommit();
                return Task.CompletedTask;
            }
#if PINNED_STUDIO_LOCAL_PROVIDER
            var deliver = CircuitWeave.Studio.ToolProviders.External.CSharpHlsProducerHost.BindLocalPublicationConsumer(
                (_, _) => Task.FromResult(session), consumer, AcceptWorkspace);
            Func<Task> deliverWorkspace = () => deliver(confirmed, revalidate, token);

#else
            var studioExpected = new StudioAppliedRunV2ExpectedContext(
                new(expected.Documents.Policy, expected.Documents.Session, expected.Documents.Execution,
                    expected.Documents.Result, expected.Documents.Manifest, expected.Documents.Commit),
                expected.InvocationId, expected.AttemptId, expected.ClaimId,
                new(StudioCSharpHlsValidationMode.Engineering, expected.Requested.Profile, expected.Requested.RequirementsVersion,
                    expected.Requested.ProviderIds),
                expected.RequestSha256, expected.SnapshotSha256, expected.SemanticProfile,
                expected.ProducerImageSha256, expected.ProducerSourceSnapshotSha256,
                expected.RuntimeInventorySha256, expected.CompilationSha256, expected.IsolationReceiptSha256,
                expected.DesignSetSha256, expected.WorkspaceManifestSha256, expected.PredecessorManifestSha256,
                expected.DeadlineUtc, expected.LedgerSha256, expected.Generation, expected.AuthorityScope,
                expected.CommitConfirmed);
            var delivery = new StudioTrustedPublicationAdapter.TrustedPublicationDelivery(
                new(docs.Policy.Bytes.ToArray(), docs.Session.Bytes.ToArray(), docs.Execution.Bytes.ToArray(), docs.Result.Bytes.ToArray(),
                    docs.AppliedRunManifest.Bytes.ToArray(), confirmed.Commit.Bytes.ToArray()),
                expected.WorkspaceManifestSha256, studioExpected);
            var adapter = new StudioTrustedPublicationAdapter(_ => Task.FromResult<StudioTrustedPublicationAdapter.TrustedPublicationDelivery?>(delivery),
                consumer, revalidate);
            Func<Task> deliverWorkspace = () => adapter.AcceptWorkspaceAsync(session, AcceptWorkspace, token);
#endif
            try { await deliverWorkspace(); }
            catch (StudioTrustedPublicationAdapter.RefusedException refusal) when (deferWorkspaceCommit &&
                refusal.Reason == StudioTrustedPublicationAdapter.RefusalReason.ConsumerRejected && deferredAction is not null)
            {
                try { deferredAction(); }
                catch (StudioTrustedPublicationAdapter.RefusedException late) when (
                    late.Reason == StudioTrustedPublicationAdapter.RefusalReason.DeliveryUnavailable && accepted is null)
                {
                    deferredCommitRefused = true;
                }
                throw;
            }
#if PINNED_STUDIO_LOCAL_PROVIDER
            Console.WriteLine(JsonSerializer.Serialize(new { status = "PinnedStudioLocalProviderAccepted", expected.AttemptId }));
#endif
            if (accepted is null)
                throw new InvalidDataException("The Studio consumer did not acknowledge publication.");
            if (lostAck)
                throw new IOException("Simulated lost Studio ACK after reader acceptance.");
            var capability = StudioAppliedRunV2Capability.Create(accepted,
                coreRevision, hbRevision, studioRevision,
                "net11.0 Release SDK 11.0.101",
                ["dotnet build --no-restore", "LocalProjectHost.RunForPublicationAsync", "StudioTrustedPublicationAdapter.AcceptAsync"],
                DateTimeOffset.UtcNow);
            revalidate();
            capabilityBytes = capability.Bytes;
            acceptedCommitBytes = confirmed.Commit.Bytes.ToArray();
            capabilitySha = capability.Sha256;
            commitSha = confirmed.Commit.Sha256;
            ledgerSha = expected.LedgerSha256;
            workspaceSha = expected.WorkspaceManifestSha256;
            appliedManifestSha = expected.Documents.Manifest;
            generation = expected.Generation;
            commitLength = confirmed.Commit.Bytes.Length;
        }

        try
        {
#if PINNED_STUDIO_LOCAL_PROVIDER
        await CircuitWeave.Studio.ToolProviders.External.CSharpHlsProducerHost.RunLocalPublicationAsync(
#else
        await LocalProjectHost.RunForPublicationAsync(
#endif
            project, sdk, graph, core, outputParent,
            hostCancellation.Token, context, Sha(File.ReadAllBytes(context)), workspace, projectId, claim,
            async (scope, token) =>
            {
                var a = scope.ReadAdmissionContext(token);
                invocation = a.InvocationId;
                attempt = a.AttemptId;
                if (Environment.GetEnvironmentVariable("CW_LIVE_READ_PREDECESSOR_BIR") == "1")
                {
                    var bir = scope.ReadPredecessorBir(token);
                    Console.WriteLine(JsonSerializer.Serialize(new { status = "LocalPredecessorBirRead", attempt,
                        a.LeaseId, a.PredecessorManifestSha256, bir.Sha256, byteLength = bir.Bytes.Length }));
                }
                if (Environment.GetEnvironmentVariable("CW_LIVE_RENEW_STORE_LEASE") == "1")
                {
                    DateTimeOffset renewedUntil = scope.RenewStoreLease(token);
                    var renewed = scope.ReadAdmissionContext(token);
                    if (renewed.LeaseId != a.LeaseId || renewed.CaptureSha256 != a.CaptureSha256 || renewedUntil > a.DeadlineUtc)
                        throw new InvalidDataException("Local store lease renewal did not preserve the Host admission binding.");
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "LocalStoreLeaseRenewed", a.AttemptId, a.LeaseId,
                        captureSha256 = renewed.CaptureSha256, renewedUntilUtc = renewedUntil
                    }));
                }
                if (gcReleasedCapture)
                {
                    var retainedStage = await scope.ReadAdmittedCompilationStageAsync(token);
                    releasedStageSha = retainedStage.Sha256;
                    releasedScope = scope;
                    releasedCaptureSha = a.CaptureSha256;
                    return;
                }
                if (gcActiveReader)
                {
                    string capturePath = Path.Combine(authorityRoot, a.CaptureSha256 + ".capture");
                    using var reader = File.Open(capturePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    using var collector = new CoreHlsCaptureEngineV1(authorityRoot, authorityKey, create: false);
                    collector.CollectUnleasedCaptures(token);
                    string readback = Convert.ToHexStringLower(await SHA256.HashDataAsync(reader, token));
                    if (readback != a.CaptureSha256 || !File.Exists(capturePath))
                        throw new InvalidDataException("Collection did not preserve the leased capture.");
                    Console.WriteLine(JsonSerializer.Serialize(new { status = "GcReaderPreserved", a.AttemptId, a.CaptureSha256, readback }));
                }
                var isolation = await scope.ReadVerifiedCompilerIsolationAsync(token);
                var evaluated = required.Select(id =>
                {
                    bool passed = a.VerifiedAdmissionChecks.Contains(id, StringComparer.Ordinal) ||
                        id == "types-widths" && a.Compilation.VerifiedHwirTypesAndWidths ||
                        id == "interfaces" && a.Compilation.VerifiedHwirInterface ||
                        id == "csharp-semantics" && a.Compilation.VerifiedSemanticAdmission ||
                        id == "effect-order" && a.Compilation.VerifiedPureScalarEffects ||
                        id == "cfg-ssa-bir" && a.Compilation.BehavioralBoundarySha256 is not null ||
                        id == "alias" && a.Compilation.VerifiedAliasFreeScalarBoundary ||
                        (id is "scheduling" or "allocation") && a.Compilation.VerifiedStaticSchedule ||
                        id == "reuse" && (a.Compilation.VerifiedFreshCompile || a.Compilation.VerifiedResumedCompile) ||
                        id == "isolation" && isolation is not null;
                    return new { id, outcome = passed ? "Passed" : "NotRun", reasonCode = passed ? null : "ExecutionAssessmentUnavailable" };
                }).ToArray();
                string[] missingChecks = evaluated.Where(check => check.outcome != "Passed").Select(check => check.id).ToArray();
                if (missingChecks.Length != 0)
                {
                    var stage = await scope.ReadAdmittedCompilationStageAsync(token);
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "RetainedCompilationStageRead", a.AttemptId, a.LeaseId,
                        stage.Sha256, byteLength = stage.Bytes.Length, isolationReceiptSha256 = isolation?.Sha256,
                        a.Compilation.BehavioralBoundarySha256
                    }));
                    throw new RequiredExecutionAssessmentUnavailable(a.VerifiedAdmissionChecks, missingChecks, a.Compilation.CompilationTrace);
                }

                var execution = a.HostExecution ?? throw new InvalidDataException("Missing Host execution pins.");
                string? design = a.Compilation.DesignIndexSha256;
                string? producerSource = execution.ProducerSourceSnapshotSha256;
                if (design is null || producerSource is null || execution.RuntimeInventorySha256 is null || execution.IsolationReceiptSha256 is null)
                    throw new InvalidDataException("Missing exact publication pins.");
                DateTimeOffset deadline = a.DeadlineUtc;
                string deadlineText = deadline.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", System.Globalization.CultureInfo.InvariantCulture);
                object selection = new { mode = "Engineering", profile, requirementsVersion = "1", providerIds = Array.Empty<string>() };
                byte[] session = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.csharp-hls-applied-run-session/v2", invocationId = a.InvocationId.ToString("N"), attemptId = a.AttemptId.ToString("N"),
                    requestSha256 = a.IntentSha256, snapshotSha256 = a.Compilation.SemanticSnapshotSha256, semanticProfile = a.Compilation.SemanticProfile,
                    producerImageSha256 = execution.CoreCliSha256, producerSourceSnapshotSha256 = producerSource,
                    runtimeInventorySha256 = execution.RuntimeInventorySha256, predecessorManifestSha256 = a.PredecessorManifestSha256,
                    deadlineUtc = deadlineText, policySha256 = policySha, requested = selection
                }, JsonSerializerOptions.Web);
                string sessionSha = Sha(session);
                var checks = evaluated
                    .Concat(observations.Select(id => new { id, outcome = "NotRun", reasonCode = (string?)"ObservationUnavailable" })).ToArray();
                byte[] executionDoc = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.csharp-hls-applied-run-execution/v2", sessionSha256 = sessionSha,
                    runtimeInventorySha256 = execution.RuntimeInventorySha256, compilationSha256 = execution.CandidateResultSha256,
                    isolationReceiptSha256 = execution.IsolationReceiptSha256, checks
                }, JsonSerializerOptions.Web);
                string executionSha = Sha(executionDoc);
                byte[] result = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.csharp-hls-applied-run-result/v2", executionSha256 = executionSha, applied = selection,
                    authority = "Local", compilation = "CandidateOnly", verification = "Passed", publication = "PendingCommit",
                    evidence = observations.Length == 0 ? "Complete" : "Incomplete", qualification = "NotRequested"
                }, JsonSerializerOptions.Web);
                string resultSha = Sha(result);
                byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.csharp-hls-applied-run-manifest/v2", sessionSha256 = sessionSha, policySha256 = policySha,
                    executionSha256 = executionSha, resultSha256 = resultSha, runtimeInventorySha256 = execution.RuntimeInventorySha256, designSetSha256 = design
                }, JsonSerializerOptions.Web);
                string actualWorkspace = scope.StagedWorkspace ?? throw new InvalidDataException("Missing Host staged workspace.");
                (byte[] outer, string address) = AddAppliedRunArtifacts(actualWorkspace,
                    [
                        ("csharp-hls-applied-run-policy-v2", policyBytes, "candidateRunProvenance"),
                        ("csharp-hls-applied-run-session-v2", session, "candidateRunProvenance"),
                        ("csharp-hls-applied-run-execution-v2", executionDoc, "candidateRunProvenance"),
                        ("csharp-hls-applied-run-result-v2", result, "candidateRunProvenance"),
                        ("csharp-hls-applied-run-manifest-v2", manifest, "candidateRunProvenance")
                    ]);
                var docs = new LocalPublicationScope.StagedPublicationDocuments(policyBytes, session, executionDoc, result, manifest, outer);
                string pointerPath = Path.Combine(actualWorkspace, "studio.project.json");
                string outerSha = Sha(outer);
                await using (var pointer = new FileStream(pointerPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await pointer.WriteAsync(outer, token);
                var inspectedWorkspace = await new StudioWorkspaceLoader().OpenPinnedAsync(pointerPath, outerSha, token);
                if (!inspectedWorkspace.Success || !string.Equals(inspectedWorkspace.Value?.ProjectManifestSha256,
                    outerSha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Studio refused the staged workspace: " + inspectedWorkspace.Error);
                inspectedSession = inspectedWorkspace.Value;
                Console.WriteLine(JsonSerializer.Serialize(new { status = "StudioWorkspaceInspected", attempt, workspaceSha = outerSha }));
                recoveryWorkspaceManifest = outer;
                var auth = await scope.AuthorizePublicationClaimAsync(docs, token);
                if (cancelBeforeCas)
                {
                    releasedCaptureSha = a.CaptureSha256;
                    hostCancellation.Cancel();
                }
                using var ledgerReader = interruptLedgerInstall
                    ? File.Open(Path.Combine(authorityRoot, "authority.v1"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                    : null;
                await scope.CommitAndDeliverAuthorizedPublicationAsync(auth, token);
            },
            new LocalCompilerHost.ImagePin(policyPath, policySha),
            new LocalCompilerHost.ImagePin(provenancePath, provenanceSha), Authorize, stagedWorkspace,
            Consume);
        }
        catch (LocalScalarResumeRefusedException refusal)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.project-reuse-refusal/v1", status = "Refused", code = "CWHLS3001",
                reasonCode = "Incompatible", detailCode = refusal.Reason.ToString(), attemptId = refusal.AttemptId,
                hasFreshCscEvidence = false, compilation = refusal.Reason == LocalScalarResumeRefusalReason.ResultPinMismatch ? "Refused" : "NotRun", verification = "NotRun", publication = "NotRun",
                openedAuthoritySha, refusedAuthoritySha = observeAuthority ? Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1"))) : null
            }));
            Environment.ExitCode = 2;
            return;
        }
        catch (RequiredExecutionAssessmentUnavailable refusal)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.csharp-hls-local-publication-refusal/v1",
                status = "Refused", code = "CWHLS2010", requestedMode = "Engineering", requestedProfile = profile,
                requirementsVersion = "1", appliedMode = (string?)null, appliedProfile = (string?)null,
                authority = "None", reasonCode = "AppliedRunAuthorityUnavailable",
                compilation = "CandidateOnly", verification = "NotRun", publication = "NotRun"
            }));
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                invocation, attempt, claim, refusal.VerifiedAdmissionChecks, refusal.MissingChecks, refusal.CompilationTrace
            }));
            Environment.ExitCode = 2;
            return;
        }
        catch (OperationCanceledException) when (cancelBeforeCas && hostCancellation.IsCancellationRequested)
        {
            string captureSha = releasedCaptureSha ?? throw new InvalidDataException("Missing authorized capture.");
            string capturePath = Path.Combine(authorityRoot, captureSha + ".capture");
            if (accepted is not null || !File.Exists(capturePath) || File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
                throw new InvalidDataException("Pre-CAS cancellation did not leave the expected uncommitted capture.");
            workspace.CollectUnleasedCaptures();
            if (File.Exists(capturePath))
                throw new InvalidDataException("The cancelled capture still has a store pin.");
            Console.WriteLine(JsonSerializer.Serialize(new { status = "CancelledBeforeCas", invocation, attempt, claim, captureSha }));
            return;
        }
        catch (CoreHlsAdvanceUncertainException error) when (interruptLedgerInstall && error.LocalPublicationRecovery is not null)
        {
            var recovery = error.LocalPublicationRecovery;
            if (attempt is not { } interruptedAttempt || recoveryWorkspaceManifest is null || accepted is not null ||
                recovery.Proposal.Publication.AttemptId != interruptedAttempt || recovery.Proposal.Publication.ClaimId != claim)
                throw new InvalidDataException("Uncertain Advance lost the original Local publication pins.", error);
            string staged = Path.Combine(outputParent, interruptedAttempt.ToString("N"), "capture", "scalar-stage.json.design-workspace");
            var receipt = CoreHlsCaptureEngineV1.ReconcileLocalPublication(authorityRoot, authorityKey, recovery,
                staged, recoveryWorkspaceManifest);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "UncertainAdvanceRecovered", invocation, attempt, claim, receipt.LedgerSha256,
                receipt.Publication.Generation, receipt.Publication.WorkspaceManifestSha256,
                receipt.Publication.AppliedRunManifestSha256, casRepeats = 0
            }));
            return;
        }
        catch (Exception error) when (deferredCommitRefused || (lostAck && accepted is not null) ||
            (cancelAfterCas && error is OperationCanceledException && hostCancellation.IsCancellationRequested))
        {
            var recovery = error.Data["CircuitWeave.HardwareBridge.ConfirmedLocalPublication"] as CoreHlsLocalPublicationRecoveryPin
                ?? throw new InvalidDataException("Lost ACK did not retain a publication recovery pin.", error);
            if (attempt is not { } recoveredAttempt || recoveryWorkspaceManifest is null)
                throw new InvalidDataException("Lost ACK recovery lacks the original attempt or workspace manifest.", error);
            string recoveredWorkspace = Path.Combine(outputParent, recoveredAttempt.ToString("N"), "capture", "scalar-stage.json.design-workspace");
            if (!cancelAfterCas && Environment.GetEnvironmentVariable("CW_LIVE_LOST_ACK_EXIT") == "1")
            {
                string manifestPath = Path.Combine(outputParent, "lost-ack-recovery-manifest.json");
                File.WriteAllBytes(Path.Combine(outputParent, "lost-ack-authority.key"), authorityKey);
                File.WriteAllBytes(manifestPath, recoveryWorkspaceManifest);
                File.WriteAllText(Path.Combine(outputParent, "lost-ack-recovery.json"), JsonSerializer.Serialize(new
                {
                    authorityRoot, recoveredWorkspace, manifestPath, recovery
                }, JsonSerializerOptions.Web));
                Console.WriteLine(JsonSerializer.Serialize(new { status = "LostAckPersisted", invocation, attempt, claim, publicationGeneration = recovery.Proposal.Publication.Generation, readerAcceptedBeforeAckLoss = accepted is not null }));
                return;
            }
            var receipt = CoreHlsCaptureEngineV1.ReconcileLocalPublication(authorityRoot, authorityKey, recovery,
                recoveredWorkspace, recoveryWorkspaceManifest, token: CancellationToken.None);
            if (cancelAfterCas && (receipt != cancelledReceipt || accepted is not null || capabilityBytes is not null))
                throw new InvalidDataException("Post-CAS cancellation did not preserve the original receipt without delivery.", error);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = deferredCommitRefused ? "DeferredCommitRefusedAndRecovered" : cancelAfterCas ? "CancelledAfterCasRecovered" : "LostAckRecovered", invocation, attempt, claim, receipt.Publication.AppliedRunManifestSha256,
                receipt.Publication.WorkspaceManifestSha256, receipt.LedgerSha256, receipt.AuthorityGeneration, publicationGeneration = receipt.Publication.Generation,
                casRepeats = 0, readerAcceptedBeforeAckLoss = accepted is not null
            }));
            return;
        }

        if (gcReleasedCapture)
        {
            string captureSha = releasedCaptureSha ?? throw new InvalidDataException("Missing admitted capture.");
            var expiredScope = releasedScope ?? throw new InvalidDataException("Missing original publication scope.");
            try
            {
                await expiredScope.ReadAdmittedCompilationStageAsync();
                throw new InvalidDataException("Retained stage remained readable after Host scope disposal.");
            }
            catch (ObjectDisposedException) { }

            string capturePath = Path.Combine(authorityRoot, captureSha + ".capture");
            if (!File.Exists(capturePath) || accepted is not null)
                throw new InvalidDataException("Expected the released capture before collection and no publication.");
            workspace.CollectUnleasedCaptures();
            if (File.Exists(capturePath))
                throw new InvalidDataException("Collection did not reclaim the released capture.");
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "GcReleasedCaptureReclaimed", invocation, attempt, claim, captureSha,
                retainedStageSha256 = releasedStageSha, postReleaseRead = "ObjectDisposedException"
            }));
            return;
        }

        if (capabilityBytes is null || capabilitySha is null || acceptedCommitBytes is null ||
            recoveryWorkspaceManifest is null || attempt is not { } acceptedAttempt ||
            Sha(acceptedCommitBytes) != commitSha || Sha(recoveryWorkspaceManifest) != workspaceSha)
            throw new InvalidDataException("The Host completed without an accepted publication capability.");
        string captureDirectory = Path.Combine(outputParent, acceptedAttempt.ToString("N"), "capture");
        using (var commitFile = new FileStream(Path.Combine(captureDirectory, "applied-run-v2.commit.json"),
            FileMode.CreateNew, FileAccess.Write, FileShare.None))
            commitFile.Write(acceptedCommitBytes);
        using (var manifestFile = new FileStream(Path.Combine(captureDirectory, "applied-run-v2.workspace-manifest.json"),
            FileMode.CreateNew, FileAccess.Write, FileShare.None))
            manifestFile.Write(recoveryWorkspaceManifest);
        string destination = Path.Combine(outputParent, extendedPolicyPath is null
            ? "published-applied-run-capability-v1.json" : "published-extended-local-capability-v1.json");
        string pendingCapability = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(pendingCapability, capabilityBytes);
            File.Move(pendingCapability, destination, overwrite: true);
        }
        finally { File.Delete(pendingCapability); }

        string? finalAuthoritySha = observeAuthority ? Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1"))) : null;
        Console.WriteLine(JsonSerializer.Serialize(new { status = "CrossProjectIntegrated", writerReady = true, integrated = true, capabilitySha, invocation, attempt, claim, commitSha, ledgerSha, generation, workspaceSha, appliedManifestSha, commitDocumentSha = commitSha, commitLength, accepted = accepted is not null, authority = "Local", publication = "Committed", reader = "applied-run/v2 draft 1", openedAuthoritySha, finalAuthoritySha }));
    }

    static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    static string ReadRevision(string name)
    {
        string? revision = Environment.GetEnvironmentVariable(name);
        if (revision is not { Length: 40 } || !revision.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException($"Expected a full Git revision in {name}.");
        return revision;
    }

    static (byte[] OuterManifest, string Address) AddAppliedRunArtifacts(string workspace,
        (string Id, byte[] Bytes, string Kind)[] additions)
    {
        string snapshots = Path.Combine(workspace, "snapshots");
        string original = Directory.GetDirectories(snapshots).Single();
        var detached = JsonNode.Parse(File.ReadAllText(Path.Combine(original, "studio.project.json")))?.AsObject()
            ?? throw new InvalidDataException("Invalid generated Studio manifest.");
        var artifacts = detached["artifacts"]?.AsArray() ?? throw new InvalidDataException("Missing Studio artifacts.");
        foreach (var (id, bytes, kind) in additions)
        {
            string name = id + ".json";
            File.WriteAllBytes(Path.Combine(original, name), bytes);
            artifacts.Add(new JsonObject
            {
                ["id"] = id, ["kind"] = kind, ["relativePath"] = name,
                ["sha256"] = Sha(bytes), ["byteLength"] = bytes.LongLength, ["mediaType"] = "application/json"
            });
        }
        byte[] detachedBytes = JsonSerializer.SerializeToUtf8Bytes(detached, JsonSerializerOptions.Web);
        File.WriteAllBytes(Path.Combine(original, "studio.project.json"), detachedBytes);
        var files = Directory.GetFiles(original).OrderBy(Path.GetFileName, StringComparer.Ordinal).ToArray();
        var digest = new StringBuilder("CircuitWeave/StudioSnapshot/v2\n");
        foreach (string file in files)
            digest.Append(Path.GetFileName(file)).Append(':').Append(new FileInfo(file).Length).Append(':')
                .Append(Sha(File.ReadAllBytes(file))).Append('\n');
        string address = Sha(Encoding.UTF8.GetBytes(digest.ToString()));
        string destination = Path.Combine(snapshots, address);
        Directory.Move(original, destination);
        foreach (JsonObject artifact in detached["artifacts"]!.AsArray().Cast<JsonObject>())
            artifact["relativePath"] = "snapshots/" + address + "/" + artifact["relativePath"]!.GetValue<string>();
        byte[] outer = JsonSerializer.SerializeToUtf8Bytes(detached, JsonSerializerOptions.Web);
        return (outer, address);
    }
}

sealed class LiveAcceptedPublicationConsumer(Action<StudioAppliedRunV2> accept) : IAcceptedPublicationConsumer
{
    public void Accept(StudioAppliedRunV2 publication) => accept(publication);
}

sealed class RequiredExecutionAssessmentUnavailable(ImmutableArray<string> verifiedAdmissionChecks,
    string[] missingChecks, LocalCompilationTrace? compilationTrace) : InvalidOperationException
{
    internal ImmutableArray<string> VerifiedAdmissionChecks { get; } = verifiedAdmissionChecks;
    internal string[] MissingChecks { get; } = missingChecks;
    internal LocalCompilationTrace? CompilationTrace { get; } = compilationTrace;
}
