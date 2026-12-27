using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Studio.Integration;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;
using HybridCPU.Compiler.HardwareBridge.SourceSnapshot;

if (Environment.GetEnvironmentVariable("CW_PACKED_CANDIDATE_READER") == "1")
{
#if PINNED_STUDIO_LOCAL_PROVIDER
    if (!OperatingSystem.IsWindows())
        throw new PlatformNotSupportedException("The Local Host packed reader caller requires Windows.");
    await PackedCandidateReaderProgram.RunAsync();
#else
    throw new InvalidOperationException("Packed CandidateOnly reader requires a pinned Studio ToolProviders build.");
#endif
}
else if (Environment.GetEnvironmentVariable("CW_LIVE_PROCESS_CRASH_RECOVER_ONLY") == "1")
{
    await LiveLocalPublication.VerifyProcessCrashRecoveryAsync();
}
else if (Environment.GetEnvironmentVariable("CW_LIVE_STALE_LEDGER_RACE") == "1")
{
    await LiveLocalPublication.RunStaleLedgerRaceAsync();
}
else if (Environment.GetEnvironmentVariable("CW_LIVE_MEASURE_COST") == "1")
{
    var before = CoreHlsLedgerCountersV1.Read();
    long started = Stopwatch.GetTimestamp();
    bool returned = false;
    try
    {
        await RunWithOwnerLifetimeAsync();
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
    await RunWithOwnerLifetimeAsync();
}

static async Task RunWithOwnerLifetimeAsync()
{
    using var ownerLifetime = new CancellationTokenSource();
    await LiveLocalPublication.RunAsync(ownerToken: ownerLifetime.Token, disconnectOwner: ownerLifetime.Cancel);
}

public static class LiveLocalPublication
{
    public static async Task RunStaleLedgerRaceAsync()
    {
        const string projectId = "csharp-hls-local-a43966528b148e6ffad53cc9e8137557ba19a643";
        string outputParent = Path.GetFullPath(Environment.GetEnvironmentVariable("CW_LIVE_OUTPUT_PARENT")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "CW-S2", "stale-ledger-race"));
        Directory.CreateDirectory(outputParent);
        string authorityRoot = Path.Combine(outputParent, "authority-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(authorityRoot);
        byte[] authorityKey = RandomNumberGenerator.GetBytes(32);
        string keyPath = Path.Combine(outputParent, "lost-ack-authority.key");
        CoreHlsProjectPinV1 initialPredecessor;
        using (var seed = new CoreHlsCaptureEngineV1(authorityRoot, authorityKey, create: true))
        {
            initialPredecessor = seed.ReadProjectPin(projectId);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "StaleLedgerRaceAuthorityCreatedByHost",
                authorityRoot,
                authorityKeySha256 = Sha(authorityKey),
                predecessor = initialPredecessor
            }));
        }
        if (initialPredecessor.Retention is not null)
            throw new InvalidDataException("Fresh stale-race authority unexpectedly has a project predecessor.");
        File.WriteAllBytes(keyPath, authorityKey);
        Environment.SetEnvironmentVariable("CW_SHARED_AUTHORITY_ROOT", authorityRoot);
        Environment.SetEnvironmentVariable("CW_LIVE_OUTPUT_PARENT", outputParent);
        foreach (string name in new[]
        {
            "CW_LIVE_EXTENDED_POLICY", "CW_LIVE_LOST_ACK", "CW_LIVE_LOST_ACK_EXIT", "CW_LIVE_DEFER_WORKSPACE_COMMIT",
            "CW_LIVE_GC_ACTIVE_READER", "CW_LIVE_GC_RELEASED_CAPTURE", "CW_LIVE_INTERRUPT_LEDGER_INSTALL",
            "CW_LIVE_CANCEL_BEFORE_CAS", "CW_LIVE_CANCEL_AFTER_CAS", "CW_LIVE_EXPIRE_BEFORE_CAS",
            "CW_LIVE_MUTATE_STAGED_BEFORE_CAS", "CW_LIVE_OWNER_DISCONNECT_BEFORE_CAS",
            "CW_LIVE_DUPLICATE_AUTHORIZATION", "CW_LIVE_DUPLICATE_READER_CLAIM", "CW_LIVE_COLLECT_ONLY",
            "CW_LIVE_COLLECT_BEFORE_ADMISSION", "CW_LIVE_RECOVER_ONLY"
        })
            Environment.SetEnvironmentVariable(name, null);

        string readyFile = Path.Combine(outputParent, "held-scope-authorized.json");
        string releaseFile = Path.Combine(outputParent, "release-held-scope.json");
        using var heldLifetime = new CancellationTokenSource();
        Task held = RunAsync(ownerToken: heldLifetime.Token, staleLedgerRole: "held",
            staleReadyFile: readyFile, staleReleaseFile: releaseFile);
        DateTimeOffset readyDeadline = DateTimeOffset.UtcNow.AddMinutes(2);
        while (!File.Exists(readyFile))
        {
            if (held.IsCompleted)
            {
                await held.ConfigureAwait(false);
                throw new InvalidDataException("The held Host scope ended before publication authorization.");
            }
            if (DateTimeOffset.UtcNow >= readyDeadline)
                throw new TimeoutException("The held Host scope did not reach authorization in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(100)).ConfigureAwait(false);
        }
        using JsonDocument heldEvidence = JsonDocument.Parse(File.ReadAllBytes(readyFile));
        string heldPredecessorManifest = heldEvidence.RootElement.GetProperty("predecessorManifestSha256").GetString() ?? "<none>";
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "StaleLedgerRaceHeldScopeReady",
            invocationId = heldEvidence.RootElement.GetProperty("invocationId").GetString(),
            attemptId = heldEvidence.RootElement.GetProperty("attemptId").GetString(),
            claimId = heldEvidence.RootElement.GetProperty("claimId").GetString(),
            leaseId = heldEvidence.RootElement.GetProperty("leaseId").GetString(),
            predecessorManifestSha256 = heldPredecessorManifest
        }));

        Exception? winnerFailure = null;
        try
        {
            await RunAsync(staleLedgerRole: "winner").ConfigureAwait(false);
        }
        catch (Exception error)
        {
            winnerFailure = error;
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                status = "StaleLedgerRaceWinnerFailed", error = error.ToString()
            }));
        }
        string winnerEvidencePath = Path.Combine(outputParent, "stale-ledger-winner.json");
        bool winnerEvidenceValid = false;
        if (File.Exists(winnerEvidencePath))
        {
            using JsonDocument winnerEvidence = JsonDocument.Parse(File.ReadAllBytes(winnerEvidencePath));
            JsonElement winner = winnerEvidence.RootElement;
            string winnerPredecessorManifest = winner.GetProperty("predecessorManifestSha256").GetString() ?? "<none>";
            winnerEvidenceValid = winner.GetProperty("status").GetString() == "CrossProjectIntegrated" &&
                winner.GetProperty("accepted").GetBoolean() &&
                winner.GetProperty("generation").GetInt64() == 1 &&
                winnerPredecessorManifest == (heldPredecessorManifest == "<none>" ? "<none>" : heldPredecessorManifest) &&
                winner.GetProperty("commitSha").GetString() is { Length: 64 };
        }
        if (!winnerEvidenceValid || File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
            winnerFailure ??= new InvalidDataException("The second Host scope did not leave exactly one confirmed publication winner.");
        if (winnerFailure is null)
        {
            File.WriteAllText(releaseFile, JsonSerializer.Serialize(new
            {
                winnerCompleted = true,
                winnerEvidencePath,
                winnerEvidenceSha256 = Sha(File.ReadAllBytes(winnerEvidencePath)),
                completedUtc = DateTimeOffset.UtcNow
            }, JsonSerializerOptions.Web));
            await held.ConfigureAwait(false);
        }
        else
        {
            heldLifetime.Cancel();
            try { await held.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        if (winnerFailure is not null)
            throw new InvalidOperationException("The second Host scope did not complete as the stale-race winner.", winnerFailure);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "StaleLedgerRaceCompleted",
            heldPredecessorManifestSha256 = heldPredecessorManifest,
            winnerCompleted = true,
            authorityRoot
        }));
    }

    public static Task VerifyProcessCrashRecoveryAsync()
    {
        string readyFile = Path.GetFullPath(Environment.GetEnvironmentVariable("CW_LIVE_PROCESS_CRASH_READY_FILE")
            ?? throw new InvalidDataException("Missing process termination ready record."));
        using JsonDocument ready = JsonDocument.Parse(File.ReadAllBytes(readyFile));
        JsonElement record = ready.RootElement;
        if (record.GetProperty("schema").GetString() != "circuitweave.local-host-process-termination-ready/v1")
            throw new InvalidDataException("The process termination record has an unknown schema.");
        string authorityRoot = Path.GetFullPath(record.GetProperty("authorityRoot").GetString()
            ?? throw new InvalidDataException("Missing authority root."));
        string keyPath = Path.GetFullPath(record.GetProperty("authorityKeyPath").GetString()
            ?? throw new InvalidDataException("Missing authority key path."));
        byte[] key = File.ReadAllBytes(keyPath);
        if (key.Length != 32 || Sha(key) != record.GetProperty("authorityKeySha256").GetString())
            throw new InvalidDataException("The recovered authority key does not match the Host record.");
        if (record.GetProperty("preparedPresent").GetBoolean())
            throw new InvalidDataException("The Host recorded a prepared authority before process termination.");
        LocalAdmissionContext admission = record.GetProperty("admission").Deserialize<LocalAdmissionContext>(JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Missing admitted Host context.");
        if (DateTimeOffset.UtcNow < admission.DeadlineUtc)
            throw new InvalidOperationException("Authority recovery must wait until the original Host lease deadline.");

        string authorityFile = Path.Combine(authorityRoot, "authority.v1");
        string beforeRecoverySha = Sha(File.ReadAllBytes(authorityFile));
        if (beforeRecoverySha != admission.AdmittedRevision.LedgerSha256)
            throw new InvalidDataException("Authority changed after the child was terminated and before recovery.");
        if (File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
            throw new InvalidDataException("An unresolved authority preparation exists after process termination.");

        CoreHlsProjectPinV1 recovered;
        using (var workspace = new CoreHlsCaptureEngineV1(authorityRoot, key, create: false))
            recovered = workspace.ReadProjectPin(admission.Predecessor.ProjectId);
        string afterRecoverySha = Sha(File.ReadAllBytes(authorityFile));
        bool preparedAfterRecovery = File.Exists(Path.Combine(authorityRoot, "authority.prepared"));
        string outputParent = Path.GetDirectoryName(readyFile)
            ?? throw new InvalidDataException("Missing process evidence directory.");
        bool capabilityPresent = File.Exists(Path.Combine(outputParent, "published-applied-run-capability-v1.json")) ||
            File.Exists(Path.Combine(outputParent, "published-extended-local-capability-v1.json"));
        bool publicationUnchanged = recovered.Generation == admission.Predecessor.Generation &&
            recovered.Retention == admission.Predecessor.Retention;
        bool leaseExpiredAndReaped = afterRecoverySha != beforeRecoverySha;
        bool success = publicationUnchanged && leaseExpiredAndReaped && !preparedAfterRecovery && !capabilityPresent;
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schema = "circuitweave.local-host-process-termination-recovery/v1",
            status = success ? "HostProcessTerminatedAuthorityRecoveredNoCommit" : "HostProcessTerminationRecoveryRefused",
            childProcessId = record.GetProperty("processId").GetInt32(),
            invocationId = admission.InvocationId,
            attemptId = admission.AttemptId,
            claimId = admission.ClaimId,
            leaseId = admission.LeaseId,
            deadlineUtc = admission.DeadlineUtc,
            requestSha256 = admission.IntentSha256,
            snapshotSha256 = admission.Compilation.SemanticSnapshotSha256,
            policySha256 = admission.PolicySha256,
            captureSha256 = admission.CaptureSha256,
            producerImageSha256 = admission.HostExecution?.CoreCliSha256,
            producerSourceSnapshotSha256 = admission.HostExecution?.ProducerSourceSnapshotSha256,
            documentPins = record.GetProperty("documents"),
            beforeRecoveryAuthoritySha256 = beforeRecoverySha,
            afterRecoveryAuthoritySha256 = afterRecoverySha,
            predecessor = admission.Predecessor,
            admittedRevision = admission.AdmittedRevision,
            recoveredRevision = recovered,
            leaseExpiredAndReaped,
            publicationUnchanged,
            preparedAfterRecovery,
            capabilityPresent,
            cas = "NotRunAfterChildTermination",
            readerDelivery = "NotRunAfterChildTermination"
        }));
        if (!success) Environment.ExitCode = 2;
        return Task.CompletedTask;
    }

    /// <summary>Runs a publication using the pinned local deployment and an optional owning workspace callback.</summary>
    public static async Task RunAsync(string? requestedProject = null, StudioCSharpHlsValidationMode? requestedMode = null,
        string? requestedProfile = null,
        Func<StudioWorkspaceSession, StudioAppliedRunV2, Action, CancellationToken, Task>? workspaceOwner = null,
        CancellationToken ownerToken = default, Action? disconnectOwner = null,
        string? staleLedgerRole = null, string? staleReadyFile = null, string? staleReleaseFile = null)
    {
        bool terminateAfterAuthorization = Environment.GetEnvironmentVariable("CW_LIVE_PROCESS_TERMINATE_AFTER_AUTH") == "1";
        string? processCrashReadyFile = Environment.GetEnvironmentVariable("CW_LIVE_PROCESS_CRASH_READY_FILE");
        if (terminateAfterAuthorization && (Environment.GetEnvironmentVariable("CW_LIVE_PROCESS_CRASH_ARM") != "LOCAL-HOST-PROCESS-TERMINATION-V1" || string.IsNullOrWhiteSpace(processCrashReadyFile)))
            throw new InvalidDataException("Process termination mode is not armed by the supervisor; refusing before authority or capture work.");
        const string provisionedProject = @"C:\Users\Yuriy\Desktop\8080-emulator-net-master\emu8080.Core\emu8080.Core.csproj";
        string project = requestedProject is null ? provisionedProject : Path.GetFullPath(requestedProject);
        if (!string.Equals(project, provisionedProject, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("This Host deployment has no approved capture context for the selected project.");
        if (requestedMode is not null && requestedMode != StudioCSharpHlsValidationMode.Engineering)
            throw new InvalidDataException("This Host deployment supports Engineering mode.");
        const string sdk = @"C:\Program Files\dotnet\sdk\11.0.101";
        const string graph = @"C:\Users\Yuriy\Desktop\HybridCPU Compilers\artifacts\HardwareBridge\BuildCache\bin\EvaluatedProjectGraph\EvaluatedProjectGraph.dll";
        string core = Environment.GetEnvironmentVariable("CW_LIVE_CORE_IMAGE") ?? @"C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Cli\bin\Release\net11.0\CircuitWeave.Cli.dll";
        const string context = @"C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\CW-Local8080\1f958ec1636d4e0dbbe09ee0ce0f2fcf\capture\getvalue-semantic-context.json";
        if (!File.Exists(context))
            throw new FileNotFoundException("The provisioned Local semantic context is missing.", context);
        const string standardPolicyPath = @"C:\Users\Yuriy\AppData\Local\CircuitWeave\LocalRetention\1ec1fe762fdf47aaba158a4b48466f08\policy.json";
        const string stagedWorkspace = LocalProjectHost.HostGeneratedStagedWorkspace;
        bool resumeScalar = Environment.GetEnvironmentVariable("CW_LIVE_SCALAR_RESUME") == "1";
        string? approvalActorPath = Environment.GetEnvironmentVariable("CW_LIVE_SCALAR_RESUME_APPROVER_EXE");
        string? approvalActorSha = Environment.GetEnvironmentVariable("CW_LIVE_SCALAR_RESUME_APPROVER_SHA256");
        if (resumeScalar)
        {
            if (approvalActorPath is null || !Path.IsPathFullyQualified(approvalActorPath) ||
                approvalActorSha is not { Length: 64 } || !approvalActorSha.All(char.IsAsciiHexDigitLower))
                throw new InvalidDataException("X2 requires a deployment-pinned external approver executable and lowercase SHA-256.");
            approvalActorPath = Path.GetFullPath(approvalActorPath);
            if (!string.Equals(Path.GetExtension(approvalActorPath), ".exe", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(approvalActorPath) ||
                string.Equals(approvalActorPath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The X2 approver must be a present external deployment executable.");
        }
        else if (approvalActorPath is not null || approvalActorSha is not null)
            throw new InvalidDataException("X2 approver inputs require explicit CW_LIVE_SCALAR_RESUME=1 opt-in.");
#if !PINNED_STUDIO_LOCAL_PROVIDER
        if (resumeScalar)
            throw new InvalidOperationException("X2 requires the SHA-pinned Studio ToolProviders deployment.");
#endif
        LocalMsBuildCompiler.ScalarResumeSelectionApprover? approveSelection = resumeScalar
            ? (candidate, deadlineUtc, approvalToken) => RequestDeploymentScalarApprovalAsync(
                approvalActorPath!, approvalActorSha!, candidate, deadlineUtc, approvalToken)
            : null;
        LocalAdmissionContext? pairedResumeAdmission = null;
        LocalPublicationScope.PublicationDocument? pairedResumeStage = null;
        string? pairedResumeSelectionSha256 = null;
#if PINNED_STUDIO_LOCAL_PROVIDER
        CircuitWeave.Studio.ToolProviders.External.CSharpHlsProducerHost.LocalScalarResumeRetentionObserver? observePairedResume =
            resumeScalar ? (admission, stage, selection, observationToken) =>
            {
                observationToken.ThrowIfCancellationRequested();
                pairedResumeAdmission = admission;
                pairedResumeStage = stage;
                pairedResumeSelectionSha256 = selection.Sha256;
                return Task.CompletedTask;
            } : null;
#endif
        string outputParent = Path.GetFullPath(Environment.GetEnvironmentVariable("CW_LIVE_OUTPUT_PARENT")
            ?? @"C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\CW-Local8080\live-v2");
        const string projectId = "csharp-hls-local-a43966528b148e6ffad53cc9e8137557ba19a643";
        bool lostAck = Environment.GetEnvironmentVariable("CW_LIVE_LOST_ACK") == "1";
        bool deferWorkspaceCommit = Environment.GetEnvironmentVariable("CW_LIVE_DEFER_WORKSPACE_COMMIT") == "1";
        bool deferredCommitRefused = false;
        bool gcActiveReader = Environment.GetEnvironmentVariable("CW_LIVE_GC_ACTIVE_READER") == "1";
        bool gcReleasedCapture = Environment.GetEnvironmentVariable("CW_LIVE_GC_RELEASED_CAPTURE") == "1";
        bool interruptLedgerInstall = Environment.GetEnvironmentVariable("CW_LIVE_INTERRUPT_LEDGER_INSTALL") == "1";
        bool cancelBeforeCas = Environment.GetEnvironmentVariable("CW_LIVE_CANCEL_BEFORE_CAS") == "1";
        bool cancelAfterCas = Environment.GetEnvironmentVariable("CW_LIVE_CANCEL_AFTER_CAS") == "1";
        bool expireBeforeCas = Environment.GetEnvironmentVariable("CW_LIVE_EXPIRE_BEFORE_CAS") == "1";
        bool mutateStagedBeforeCas = Environment.GetEnvironmentVariable("CW_LIVE_MUTATE_STAGED_BEFORE_CAS") == "1";
        bool disconnectBeforeCas = Environment.GetEnvironmentVariable("CW_LIVE_OWNER_DISCONNECT_BEFORE_CAS") == "1";
        bool duplicateAuthorization = Environment.GetEnvironmentVariable("CW_LIVE_DUPLICATE_AUTHORIZATION") == "1";
        bool revokeLocalLeaseAfterAuthorization = Environment.GetEnvironmentVariable("CW_LIVE_REVOKE_LOCAL_LEASE_AFTER_AUTH") == "1";
        bool revokeLocalLeaseAfterCas = Environment.GetEnvironmentVariable("CW_LIVE_REVOKE_LOCAL_LEASE_AFTER_CAS") == "1";
        bool duplicateReaderClaim = Environment.GetEnvironmentVariable("CW_LIVE_DUPLICATE_READER_CLAIM") == "1";
        LocalAdmissionContext? staleLedgerAdmission = null;
        string? staleLedgerAuthoritySha = null;
        LocalAdmissionContext? duplicateAdmission = null;
        string? duplicateAuthoritySha = null;
        LocalAdmissionContext? disconnectAdmission = null;
        string? disconnectAuthoritySha = null;
        LocalAdmissionContext? mutationAdmission = null;
        string? mutationOriginalSha = null, mutationChangedSha = null, mutationAuthoritySha = null;
        bool mutationObserved = false;
        LocalAdmissionContext? revokedLeaseAdmission = null;
        string? revokedLeaseAuthorityBeforeSha = null;
        CoreHlsProjectPinV1? revokedLeaseFinalRevision = null;
        bool deadlineWaitStarted = false;
        Guid? deadlineLeaseId = null;
        DateTimeOffset? deadlineUtc = null;
        string? deadlineStageSha = null;
        int? deadlineStageLength = null;
        string? deadlineCaptureSha = null;
        string? deadlineAuthoritySha = null;
        CoreHlsProjectPinV1? deadlinePredecessor = null;
        CoreHlsProjectPinV1? deadlineAdmission = null;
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
            string recordedUiCallbackDiagnostic = meta.RootElement.TryGetProperty("uiCallbackDiagnosticUntrusted", out JsonElement uiOutcomeElement)
                ? uiOutcomeElement.GetString() ?? "NotRecorded"
                : "NotRecorded";
            if (recordedUiCallbackDiagnostic is not ("CompletedAndPinsMatched" or "NotConfirmed" or "NotRecorded"))
                throw new InvalidDataException("Persisted UI callback diagnostic has an unknown value.");
            bool readerAcceptanceObservedDiagnostic = false;
            if (meta.RootElement.TryGetProperty("readerAcceptanceObservedDiagnostic", out JsonElement readerAcceptanceElement))
            {
                if (readerAcceptanceElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw new InvalidDataException("Persisted reader acceptance diagnostic is not a JSON boolean.");
                readerAcceptanceObservedDiagnostic = readerAcceptanceElement.GetBoolean();
            }
            if (recordedUiCallbackDiagnostic == "CompletedAndPinsMatched")
            {
                var publication = recovery.Proposal.Publication;
                if (!readerAcceptanceObservedDiagnostic ||
                    meta.RootElement.GetProperty("uiInvocationId").GetGuid() != publication.InvocationId ||
                    meta.RootElement.GetProperty("uiAttemptId").GetGuid() != publication.AttemptId ||
                    meta.RootElement.GetProperty("uiClaimId").GetGuid() != publication.ClaimId ||
                    !string.Equals(meta.RootElement.GetProperty("uiAppliedRunManifestSha256").GetString(),
                        publication.AppliedRunManifestSha256, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(meta.RootElement.GetProperty("uiWorkspaceManifestSha256").GetString(),
                        publication.WorkspaceManifestSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Persisted UI callback outcome differs from the original Local publication pins.");
            }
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
                receipt.AuthorityGeneration, casRepeats = 0, casConfirmed = true,
                readerAcceptanceObservedDiagnostic,
                recordedUiCallbackDiagnosticUntrusted = recordedUiCallbackDiagnostic,
                uiCallbackDiagnosticTrust = "UntrustedLocalRecoverySidecar"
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
        string processCrashKeyPath = Path.Combine(outputParent, "process-crash-authority.key");
        if (terminateAfterAuthorization)
        {
            if (sharedAuthorityRoot is not null || string.IsNullOrWhiteSpace(processCrashReadyFile))
                throw new InvalidDataException("Process termination probe requires a fresh authority and a ready-file path.");
            using var keyOutput = new FileStream(processCrashKeyPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            keyOutput.Write(authorityKey);
            keyOutput.Flush(flushToDisk: true);
        }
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
        string uiCallbackDiagnostic = "NotConfirmed";
        int deliveryActive = 0;
        int consumerAcceptCount = 0;
        Action? deferredAction = null;
        var consumer = new LiveAcceptedPublicationConsumer(value =>
        {
            Interlocked.Increment(ref consumerAcceptCount);
            accepted = value;
        });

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
            claim, (confirmed, token) =>
            {
                token.ThrowIfCancellationRequested();
                var session = inspectedSession ?? throw new InvalidDataException("Missing inspected Studio workspace.");
                if (confirmed.Expected.ClaimId != claim ||
                    !string.Equals(session.ProjectManifestSha256, confirmed.Expected.WorkspaceManifestSha256,
                        StringComparison.OrdinalIgnoreCase))
                    throw new StudioTrustedPublicationAdapter.RefusedException(
                        StudioTrustedPublicationAdapter.RefusalReason.PinMismatch,
                        "The inspected workspace differs from the original Host claim.");
                return Task.FromResult(session);
            }, consumer, AcceptWorkspace);
#endif

        async Task<bool> Authorize(LocalPublicationScope.PublicationAuthorizationRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.Admission.ClaimId != claim)
                return false;
            return true;
        }

        async Task Consume(LocalPublicationScope.ConfirmedPublicationContext confirmed, Action revalidate, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Interlocked.CompareExchange(ref deliveryActive, 1, 0) != 0)
                throw new StudioTrustedPublicationAdapter.RefusedException(
                    StudioTrustedPublicationAdapter.RefusalReason.DuplicateClaim,
                    "The original Host claim is already being delivered.");
            try
            {
                deferredAction = null;
                await ConsumeCore(confirmed, revalidate, token).ConfigureAwait(false);
            }
            finally
            {
                Volatile.Write(ref deliveryActive, 0);
            }
        }

        async Task ConsumeCore(LocalPublicationScope.ConfirmedPublicationContext confirmed, Action revalidate, CancellationToken token)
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
#if PINNED_STUDIO_LOCAL_PROVIDER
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
            try
            {
                await deliverWorkspace();
                if (accepted is null)
                    throw new InvalidDataException("The Studio consumer callback completed without a reader acceptance.");
                var appliedBinding = accepted.Binding;
                if (appliedBinding.InvocationId != expected.InvocationId ||
                    appliedBinding.AttemptId != expected.AttemptId ||
                    appliedBinding.ClaimId != expected.ClaimId ||
                    !string.Equals(appliedBinding.Documents.Manifest, expected.Documents.Manifest,
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(appliedBinding.WorkspaceManifestSha256, expected.WorkspaceManifestSha256,
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The completed Studio callback outcome differs from the original Host publication pins.");
                uiCallbackDiagnostic = "CompletedAndPinsMatched";
                if (duplicateReaderClaim)
                {
                    var originalAccepted = accepted ?? throw new InvalidDataException("Missing original reader acceptance.");
                    string authorityBeforeRepeat = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    revalidate();
                    try
                    {
                        await deliverWorkspace();
                        throw new InvalidDataException("The original Studio adapter accepted the same claim twice.");
                    }
                    catch (StudioTrustedPublicationAdapter.RefusedException refusal) when (
                        refusal.Reason == StudioTrustedPublicationAdapter.RefusalReason.DuplicateClaim)
                    {
                        string authorityAfterRepeat = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                        revalidate();
                        if (consumerAcceptCount != 1 || !ReferenceEquals(accepted, originalAccepted) ||
                            authorityBeforeRepeat != authorityAfterRepeat || capabilityBytes is not null)
                            throw new InvalidDataException("Duplicate reader claim changed acceptance or authority.");
                        Console.WriteLine(JsonSerializer.Serialize(new
                        {
                            status = "DuplicateReaderClaimRefused", expected.InvocationId, expected.AttemptId,
                            expected.ClaimId, a.LeaseId, expected.RequestSha256, expected.SnapshotSha256,
                            policySha256 = expected.Documents.Policy, expected.ProducerImageSha256, expected.ProducerSourceSnapshotSha256,
                            expected.WorkspaceManifestSha256, expected.LedgerSha256, expected.Generation,
                            commitSha256 = confirmed.Commit.Sha256, authorityBeforeRepeat, authorityAfterRepeat,
                            consumerAcceptCount, reason = refusal.Reason.ToString(), casRepeats = 0,
                            capabilityReplacement = false
                        }));
                    }
                }
            }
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
                if (resumeScalar &&
                    (pairedResumeAdmission is not { } pairedAdmission || pairedResumeStage is null ||
                     pairedResumeSelectionSha256 is null || pairedAdmission.InvocationId != a.InvocationId ||
                     pairedAdmission.AttemptId != a.AttemptId || pairedAdmission.ClaimId != a.ClaimId ||
                     pairedAdmission.LeaseId != a.LeaseId || pairedAdmission.CaptureSha256 != a.CaptureSha256 ||
                     pairedAdmission.AdmittedRevision != a.AdmittedRevision ||
                     pairedAdmission.Compilation.ApprovedScalarSelectionSha256 != pairedResumeSelectionSha256 ||
                     pairedResumeSelectionSha256 != approvalSha ||
                     pairedResumeStage.Sha256 != a.HostExecution?.CandidateResultSha256))
                    throw new InvalidDataException("Paired X2 evidence differs from the current retained Host admission.");
                if (expireBeforeCas)
                {
                    var staged = pairedResumeStage ?? await scope.ReadAdmittedCompilationStageAsync(token);
                    deadlineLeaseId = a.LeaseId;
                    deadlineUtc = a.DeadlineUtc;
                    deadlineStageSha = staged.Sha256;
                    deadlineStageLength = staged.Bytes.Length;
                    deadlineCaptureSha = a.CaptureSha256;
                    deadlinePredecessor = a.Predecessor;
                    deadlineAdmission = a.AdmittedRevision;
                    deadlineAuthoritySha = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "HostDeadlineWaitStarted", a.InvocationId, a.AttemptId, a.ClaimId, a.LeaseId,
                        a.IntentSha256, a.DeadlineUtc, a.PolicySha256, a.CaptureSha256, a.Predecessor,
                        a.AdmittedRevision, snapshotSha256 = a.Compilation.SemanticSnapshotSha256,
                        producerImageSha256 = a.HostExecution?.CoreCliSha256,
                        producerSourceSnapshotSha256 = a.HostExecution?.ProducerSourceSnapshotSha256,
                        retainedStageSha256 = staged.Sha256, authoritySha256 = deadlineAuthoritySha
                    }));
                    deadlineWaitStarted = true;
                    TimeSpan remaining = a.DeadlineUtc - DateTimeOffset.UtcNow;
                    if (remaining > TimeSpan.Zero)
                    {
                        try { await Task.Delay(remaining + TimeSpan.FromSeconds(1), token).ConfigureAwait(false); }
                        catch (OperationCanceledException) when (token.IsCancellationRequested && DateTimeOffset.UtcNow >= a.DeadlineUtc) { }
                    }
                    if (DateTimeOffset.UtcNow < a.DeadlineUtc)
                        throw new InvalidDataException("The Local Host deadline did not expire during the retained-stage wait.");
                    try
                    {
                        _ = await scope.ReadAdmittedCompilationStageAsync(CancellationToken.None).ConfigureAwait(false);
                        throw new InvalidDataException("The admitted stage remained readable after the original Host deadline.");
                    }
                    catch (OperationCanceledException) { }
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "HostDeadlineExpiredBeforeCas", invocation, attempt, claim, deadlineLeaseId,
                        deadlineUtc, retainedStageSha256 = deadlineStageSha, retainedStageLength = deadlineStageLength,
                        authorityShaBeforeExpiry = deadlineAuthoritySha
                    }));
                    return;
                }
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
                    var retainedStage = pairedResumeStage ?? await scope.ReadAdmittedCompilationStageAsync(token);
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
                    var stage = pairedResumeStage ?? await scope.ReadAdmittedCompilationStageAsync(token);
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "RetainedCompilationStageRead", a.AttemptId, a.LeaseId,
                        stage.Sha256, byteLength = stage.Bytes.Length, isolationReceiptSha256 = isolation?.Sha256,
                        approvedScalarSelectionSha256 = pairedResumeSelectionSha256,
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
                if (revokeLocalLeaseAfterAuthorization)
                {
                    revokedLeaseAdmission = a;
                    revokedLeaseAuthorityBeforeSha = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    revokedLeaseFinalRevision = scope.RevokeAuthorizedLocalLease(auth, token);
                    string authorityAfterRevoke = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    if (revokedLeaseFinalRevision.LedgerSha256 != authorityAfterRevoke ||
                        revokedLeaseFinalRevision == a.AdmittedRevision ||
                        File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
                        throw new InvalidDataException("Explicit Local lease revocation did not produce one resolved authority revision.");
                    byte[] refusalEvidence = JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        schema = "circuitweave.local-host-lease-revocation/v1",
                        status = "HostLeaseRevokedAfterAuthorizationBeforeCas",
                        invocationId = a.InvocationId, attemptId = a.AttemptId, claimId = a.ClaimId, leaseId = a.LeaseId,
                        deadlineUtc = a.DeadlineUtc, requestSha256 = a.IntentSha256,
                        snapshotSha256 = a.Compilation.SemanticSnapshotSha256, policySha256 = a.PolicySha256,
                        producerImageSha256 = a.HostExecution?.CoreCliSha256,
                        producerSourceSnapshotSha256 = a.HostExecution?.ProducerSourceSnapshotSha256,
                        captureSha256 = a.CaptureSha256, predecessor = a.Predecessor,
                        admittedRevision = a.AdmittedRevision, authorityBeforeSha256 = revokedLeaseAuthorityBeforeSha,
                        finalRevision = revokedLeaseFinalRevision, authorityAfterSha256 = authorityAfterRevoke,
                        documents = new
                        {
                            policy = new { auth.Policy.Sha256, byteLength = auth.Policy.Bytes.Length },
                            session = new { auth.Session.Sha256, byteLength = auth.Session.Bytes.Length },
                            execution = new { auth.Execution.Sha256, byteLength = auth.Execution.Bytes.Length },
                            result = new { auth.Result.Sha256, byteLength = auth.Result.Bytes.Length },
                            appliedRunManifest = new { auth.AppliedRunManifest.Sha256, byteLength = auth.AppliedRunManifest.Bytes.Length },
                            outerWorkspaceManifest = new { auth.WorkspaceManifest.Sha256, byteLength = auth.WorkspaceManifest.Bytes.Length }
                        },
                        cas = "NotRun", commitProposalPresent = false, publication = "NotRun", readerDelivery = "NotRun"
                    }, JsonSerializerOptions.Web);
                    string evidencePath = Path.Combine(outputParent, "local-host-lease-revocation.json");
                    await File.WriteAllBytesAsync(evidencePath, refusalEvidence, token);
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "HostLeaseRevokedAfterAuthorizationBeforeCas", a.InvocationId, a.AttemptId, a.ClaimId, a.LeaseId,
                        requestSha256 = a.IntentSha256, snapshotSha256 = a.Compilation.SemanticSnapshotSha256,
                        policySha256 = a.PolicySha256, producerImageSha256 = a.HostExecution?.CoreCliSha256,
                        producerSourceSnapshotSha256 = a.HostExecution?.ProducerSourceSnapshotSha256,
                        authorityBeforeSha256 = revokedLeaseAuthorityBeforeSha, finalRevision = revokedLeaseFinalRevision,
                        authorityAfterSha256 = authorityAfterRevoke, evidenceSha256 = Sha(refusalEvidence),
                        cas = "NotRun", commitProposalPresent = false, publication = "NotRun", readerDelivery = "NotRun"
                    }));
                }
                if (terminateAfterAuthorization)
                {
                    var crashEvidence = new
                    {
                        schema = "circuitweave.local-host-process-termination-ready/v1",
                        processId = Environment.ProcessId,
                        authorityRoot,
                        authorityKeyPath = processCrashKeyPath,
                        authorityKeySha256 = Sha(authorityKey),
                        authorityBeforeSha256 = openedAuthoritySha,
                        authorityAfterAuthorizationSha256 = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1"))),
                        admission = a,
                        documents = new
                        {
                            policySha256 = auth.Policy.Sha256,
                            sessionSha256 = auth.Session.Sha256,
                            executionSha256 = auth.Execution.Sha256,
                            resultSha256 = auth.Result.Sha256,
                            appliedRunManifestSha256 = auth.AppliedRunManifest.Sha256,
                            workspaceManifestSha256 = auth.WorkspaceManifest.Sha256,
                            runtimeInventorySha256 = auth.RuntimeInventory.Sha256,
                            isolationReceiptSha256 = auth.IsolationReceipt.Sha256,
                            compilationSha256 = auth.Compilation.Sha256,
                            producerProvenanceSha256 = auth.ProducerProvenance.Sha256
                        },
                        preparedPresent = File.Exists(Path.Combine(authorityRoot, "authority.prepared")),
                        readyUtc = DateTimeOffset.UtcNow
                    };
                    byte[] readyBytes = JsonSerializer.SerializeToUtf8Bytes(crashEvidence, JsonSerializerOptions.Web);
                    string readyPath = Path.GetFullPath(processCrashReadyFile
                        ?? throw new InvalidDataException("Missing process termination ready-file path."));
                    string readyTemporary = readyPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    using (var readyOutput = new FileStream(readyTemporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        readyOutput.Write(readyBytes);
                        readyOutput.Flush(flushToDisk: true);
                    }
                    File.Move(readyTemporary, readyPath);
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "HostProcessTerminationReadyAfterAuthorization",
                        processId = Environment.ProcessId,
                        attempt = a.AttemptId,
                        readyFileSha256 = Sha(readyBytes)
                    }));
                    Console.Out.Flush();
                    await Task.Delay(Timeout.InfiniteTimeSpan).ConfigureAwait(false);
                    throw new InvalidOperationException("Supervised process termination probe unexpectedly resumed.");
                }
                if (staleLedgerRole is not null)
                {
                    if (staleLedgerRole is not ("held" or "winner"))
                        throw new InvalidDataException("Invalid stale-ledger race role.");
                    staleLedgerAdmission = a;
                    staleLedgerAuthoritySha = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "StaleLedgerScopeAuthorized", role = staleLedgerRole,
                        a.InvocationId, a.AttemptId, a.ClaimId, a.LeaseId, a.DeadlineUtc,
                        a.IntentSha256, a.CaptureSha256, a.PolicySha256,
                        snapshotSha256 = a.Compilation.SemanticSnapshotSha256,
                        producerImageSha256 = a.HostExecution?.CoreCliSha256,
                        producerSourceSnapshotSha256 = a.HostExecution?.ProducerSourceSnapshotSha256,
                        a.PredecessorManifestSha256, a.Predecessor, a.AdmittedRevision,
                        authoritySha256 = staleLedgerAuthoritySha
                    }));
                    if (staleLedgerRole == "held")
                    {
                        string readyFile = staleReadyFile
                            ?? throw new InvalidDataException("Missing stale-ledger readiness path.");
                        string releaseFile = staleReleaseFile
                            ?? throw new InvalidDataException("Missing stale-ledger release path.");
                        File.WriteAllText(readyFile, JsonSerializer.Serialize(new
                        {
                            a.InvocationId, a.AttemptId, a.ClaimId, a.LeaseId,
                            a.PredecessorManifestSha256, a.Predecessor, a.AdmittedRevision,
                            authoritySha256 = staleLedgerAuthoritySha
                        }, JsonSerializerOptions.Web));
                        while (!File.Exists(releaseFile))
                        {
                            token.ThrowIfCancellationRequested();
                            if (DateTimeOffset.UtcNow >= a.DeadlineUtc)
                                throw new TimeoutException("The held stale-ledger Host scope reached its original deadline.");
                            await Task.Delay(TimeSpan.FromMilliseconds(100), token).ConfigureAwait(false);
                        }
                        Console.WriteLine(JsonSerializer.Serialize(new
                        {
                            status = "StaleLedgerHeldScopeReleased", a.InvocationId, a.AttemptId,
                            releaseFileSha256 = Sha(File.ReadAllBytes(releaseFile))
                        }));
                    }
                }
                if (duplicateAuthorization)
                {
                    duplicateAdmission = a;
                    duplicateAuthoritySha = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "DuplicateAuthorizationRequested", a.InvocationId, a.AttemptId, a.ClaimId, a.LeaseId,
                        a.IntentSha256, a.PolicySha256, a.DeadlineUtc, a.CaptureSha256,
                        snapshotSha256 = a.Compilation.SemanticSnapshotSha256,
                        producerImageSha256 = a.HostExecution?.CoreCliSha256,
                        producerSourceSnapshotSha256 = a.HostExecution?.ProducerSourceSnapshotSha256,
                        authoritySha256 = duplicateAuthoritySha, a.Predecessor, a.AdmittedRevision
                    }));
                    _ = await scope.AuthorizePublicationClaimAsync(docs, token);
                    throw new InvalidDataException("Duplicate authorization was unexpectedly accepted.");
                }
                if (disconnectBeforeCas)
                {
                    disconnectAdmission = a;
                    disconnectAuthoritySha = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "OwnerDisconnectRequested", a.InvocationId, a.AttemptId, a.ClaimId, a.LeaseId,
                        a.IntentSha256, a.PolicySha256, a.DeadlineUtc, a.CaptureSha256,
                        snapshotSha256 = a.Compilation.SemanticSnapshotSha256,
                        producerImageSha256 = a.HostExecution?.CoreCliSha256,
                        producerSourceSnapshotSha256 = a.HostExecution?.ProducerSourceSnapshotSha256,
                        authoritySha256 = disconnectAuthoritySha, a.Predecessor, a.AdmittedRevision
                    }));
                    (disconnectOwner ?? throw new InvalidDataException("Missing owner lifetime."))();
                    token.ThrowIfCancellationRequested();
                }
                if (mutateStagedBeforeCas)
                {
                    string stagedPath = Path.Combine(actualWorkspace, "snapshots", address, "csharp-hls-applied-run-result-v2.json");
                    byte[] original = File.ReadAllBytes(stagedPath);
                    if (Sha(original) != auth.Result.Sha256 || original.Length < 2)
                        throw new InvalidDataException("The staged result does not match the authorized bytes.");
                    byte[] changed = original.ToArray();
                    changed[0] ^= 1;
                    File.WriteAllBytes(stagedPath, changed);
                    mutationAdmission = a;
                    mutationOriginalSha = Sha(original);
                    mutationChangedSha = Sha(File.ReadAllBytes(stagedPath));
                    mutationAuthoritySha = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    mutationObserved = true;
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "StagedResultMutatedAfterAuthorization", a.InvocationId, a.AttemptId, a.ClaimId, a.LeaseId,
                        a.IntentSha256, a.PolicySha256, a.DeadlineUtc, snapshotSha256 = a.Compilation.SemanticSnapshotSha256,
                        producerImageSha256 = a.HostExecution?.CoreCliSha256,
                        producerSourceSnapshotSha256 = a.HostExecution?.ProducerSourceSnapshotSha256,
                        originalSha256 = mutationOriginalSha, changedSha256 = mutationChangedSha,
                        authoritySha256 = mutationAuthoritySha, a.Predecessor, a.AdmittedRevision
                    }));
                }
                if (cancelBeforeCas)
                {
                    releasedCaptureSha = a.CaptureSha256;
                    hostCancellation.Cancel();
                }
                using var ledgerReader = interruptLedgerInstall
                    ? File.Open(Path.Combine(authorityRoot, "authority.v1"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                    : null;
                CoreHlsLocalPublicationReceipt casReceipt = await scope.CommitAndDeliverAuthorizedPublicationAsync(auth, token);
                if (revokeLocalLeaseAfterCas)
                {
                    string authorityAtCasSha = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    string? capabilityAtCasSha = capabilityBytes is null ? null : Sha(capabilityBytes);
                    string? refusalType = null;
                    string? refusalMessage = null;
                    try
                    {
                        _ = scope.RevokeAuthorizedLocalLease(auth, token);
                    }
                    catch (InvalidDataException refusal)
                    {
                        refusalType = refusal.GetType().FullName;
                        refusalMessage = refusal.Message;
                    }
                    string authorityAfterCasRevokeSha = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
                    string? capabilityAfterRevokeSha = capabilityBytes is null ? null : Sha(capabilityBytes);
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "CasFirstRevokeDiagnostics", refusalType, refusalMessage,
                        authorityAtCasSha, authorityAfterCasRevokeSha, receiptLedgerSha = casReceipt.LedgerSha256,
                        generation = casReceipt.AuthorityGeneration ?? casReceipt.Publication.Generation, accepted = accepted is not null,
                        acceptedCommitPresent = acceptedCommitBytes is not null,
                        capabilityPresent = capabilityBytes is not null, capabilityAfterRevokeSha
                    }));
                    if (refusalType != typeof(InvalidDataException).FullName ||
                        refusalMessage != "Lease revocation does not match the original Host authorization and admission." ||
                        authorityAfterCasRevokeSha != authorityAtCasSha || capabilityAtCasSha is null ||
                        capabilityAfterRevokeSha != capabilityAtCasSha || casReceipt.LedgerSha256 != authorityAtCasSha ||
                        accepted is null || acceptedCommitBytes is null)
                        throw new InvalidDataException("CAS-first Local lease revocation did not produce the expected bounded no-change refusal.");
                    byte[] evidence = JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        schema = "circuitweave.local-host-lease-revocation/v1",
                        status = "HostLeaseRevokeRefusedAfterConfirmedCas",
                        invocationId = a.InvocationId, attemptId = a.AttemptId, claimId = a.ClaimId, leaseId = a.LeaseId,
                        deadlineUtc = a.DeadlineUtc, requestSha256 = a.IntentSha256,
                        snapshotSha256 = a.Compilation.SemanticSnapshotSha256, policySha256 = a.PolicySha256,
                        producerImageSha256 = a.HostExecution?.CoreCliSha256,
                        producerSourceSnapshotSha256 = a.HostExecution?.ProducerSourceSnapshotSha256,
                        captureSha256 = a.CaptureSha256, predecessor = a.Predecessor, admittedRevision = a.AdmittedRevision,
                        documents = new
                        {
                            policy = new { auth.Policy.Sha256, byteLength = auth.Policy.Bytes.Length },
                            session = new { auth.Session.Sha256, byteLength = auth.Session.Bytes.Length },
                            execution = new { auth.Execution.Sha256, byteLength = auth.Execution.Bytes.Length },
                            result = new { auth.Result.Sha256, byteLength = auth.Result.Bytes.Length },
                            appliedRunManifest = new { auth.AppliedRunManifest.Sha256, byteLength = auth.AppliedRunManifest.Bytes.Length },
                            outerWorkspaceManifest = new { auth.WorkspaceManifest.Sha256, byteLength = auth.WorkspaceManifest.Bytes.Length }
                        },
                        cas = "CommittedOnce", ledgerSha256 = casReceipt.LedgerSha256,
                        generation = casReceipt.AuthorityGeneration ?? casReceipt.Publication.Generation,
                        commit = new { sha256 = casReceipt.Publication.AppliedRunManifestSha256,
                            workspaceManifestSha256 = casReceipt.Publication.WorkspaceManifestSha256 },
                        readerDelivery = "Accepted", acceptedCommitSha256 = Sha(acceptedCommitBytes),
                        authorityAtCasSha256 = authorityAtCasSha,
                        refusal = new { type = refusalType, message = refusalMessage },
                        authorityAfterRevokeSha256 = authorityAfterCasRevokeSha,
                        capabilitySha256 = capabilityAtCasSha, capabilityAfterRevokeSha256 = capabilityAfterRevokeSha
                    }, JsonSerializerOptions.Web);
                    string evidencePath = Path.Combine(outputParent, "local-host-lease-revocation-after-cas.json");
                    await File.WriteAllBytesAsync(evidencePath, evidence, token);
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        status = "HostLeaseRevokeRefusedAfterConfirmedCas", a.InvocationId, a.AttemptId,
                        a.ClaimId, a.LeaseId, ledgerSha256 = casReceipt.LedgerSha256,
                        generation = casReceipt.AuthorityGeneration ?? casReceipt.Publication.Generation, authorityAtCasSha,
                        authorityAfterRevokeSha256 = authorityAfterCasRevokeSha,
                        capabilitySha256 = capabilityAtCasSha, capabilityAfterRevokeSha256 = capabilityAfterRevokeSha,
                        refusalType, refusalMessage,
                        evidenceSha256 = Sha(evidence)
                    }));
                }
            },
            new LocalCompilerHost.ImagePin(policyPath, policySha),
            new LocalCompilerHost.ImagePin(provenancePath, provenanceSha), Authorize, stagedWorkspace,
#if PINNED_STUDIO_LOCAL_PROVIDER
            Consume, approveSelection, observePairedResume);
#else
            Consume);
#endif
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
        catch (InvalidOperationException error) when (duplicateAuthorization && duplicateAdmission is not null &&
            error.Message == "Local publication claim authorization is single-use.")
        {
            var admission = duplicateAdmission;
            var after = workspace.ReadProjectPin(projectId);
            string authorityAfter = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
            if (accepted is not null || capabilityBytes is not null || duplicateAuthoritySha is null ||
                after.Retention != admission.Predecessor.Retention || after.Generation != admission.Predecessor.Generation ||
                after.LedgerSha256 != authorityAfter || File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
                throw new InvalidDataException("Duplicate authorization changed publication authority.", error);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "DuplicateAuthorizationRefusedBeforeCas", reason = error.Message, admission.InvocationId,
                admission.AttemptId, admission.ClaimId, admission.LeaseId, admission.IntentSha256, admission.PolicySha256,
                admission.DeadlineUtc, admission.CaptureSha256, snapshotSha256 = admission.Compilation.SemanticSnapshotSha256,
                producerImageSha256 = admission.HostExecution?.CoreCliSha256,
                producerSourceSnapshotSha256 = admission.HostExecution?.ProducerSourceSnapshotSha256,
                authorityBeforeSha256 = duplicateAuthoritySha, authorityAfterSha256 = authorityAfter,
                admission.Predecessor, admission.AdmittedRevision, after,
                cas = "NotRun", publication = "NotRun", readerDelivery = "NotRun", commitProposalPresent = false
            }));
            Environment.ExitCode = 0;
            return;
        }
        catch (CoreHlsPinConflictException error) when (staleLedgerRole == "held" && staleLedgerAdmission is not null)
        {
            var admission = staleLedgerAdmission;
            var after = workspace.ReadProjectPin(projectId);
            string authorityAfter = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
            if (accepted is not null || capabilityBytes is not null || staleLedgerAuthoritySha is null ||
                after.LedgerSha256 == admission.AdmittedRevision.LedgerSha256 ||
                after.LedgerSha256 != authorityAfter || File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
                throw new InvalidDataException("Stale ledger refusal did not preserve the single committed winner.", error);
            string winnerEvidencePath = Path.Combine(outputParent, "stale-ledger-winner.json");
            if (!File.Exists(winnerEvidencePath))
                throw new InvalidDataException("Stale ledger refusal has no confirmed winner record.", error);
            using JsonDocument winnerEvidence = JsonDocument.Parse(File.ReadAllBytes(winnerEvidencePath));
            JsonElement winner = winnerEvidence.RootElement;
            string heldPredecessorManifest = admission.PredecessorManifestSha256 ?? "<none>";
            string winnerPredecessorManifest = winner.GetProperty("predecessorManifestSha256").GetString() ?? "<none>";
            if (winner.GetProperty("status").GetString() != "CrossProjectIntegrated" ||
                !winner.GetProperty("accepted").GetBoolean() ||
                winnerPredecessorManifest != heldPredecessorManifest ||
                winner.GetProperty("generation").GetInt64() != 1)
                throw new InvalidDataException("Held and winning Host scopes did not share the publication predecessor.", error);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "StaleLedgerRefusedBeforeCas", reason = error.Message,
                admission.InvocationId, admission.AttemptId, admission.ClaimId, admission.LeaseId,
                admission.DeadlineUtc, admission.IntentSha256, admission.CaptureSha256, admission.PolicySha256,
                snapshotSha256 = admission.Compilation.SemanticSnapshotSha256,
                producerImageSha256 = admission.HostExecution?.CoreCliSha256,
                producerSourceSnapshotSha256 = admission.HostExecution?.ProducerSourceSnapshotSha256,
                admission.PredecessorManifestSha256, admission.Predecessor, admission.AdmittedRevision,
                authorityAtAuthorizationSha256 = staleLedgerAuthoritySha,
                authorityAfterCleanupSha256 = authorityAfter, after,
                sharedPublicationPredecessor = heldPredecessorManifest,
                winnerInvocationId = winner.GetProperty("invocation").GetString(),
                winnerAttemptId = winner.GetProperty("attempt").GetString(),
                winnerClaimId = winner.GetProperty("claim").GetString(),
                winnerLeaseId = winner.GetProperty("lease").GetString(),
                winnerCommitSha256 = winner.GetProperty("commitSha").GetString(),
                winnerGeneration = winner.GetProperty("generation").GetInt64(),
                winnerAuthoritySha256 = winner.GetProperty("finalAuthoritySha256").GetString(),
                winnerEvidenceSha256 = Sha(File.ReadAllBytes(winnerEvidencePath)),
                cas = "NotRun", publication = "NotRun", readerDelivery = "NotRun", commitProposalPresent = false
            }));
            Environment.ExitCode = 0;
            return;
        }
        catch (InvalidDataException error) when (mutationObserved && error.Message == "Workspace capture digest mismatch.")
        {
            var admission = mutationAdmission ?? throw new InvalidDataException("Missing original mutation admission.");
            var after = workspace.ReadProjectPin(projectId);
            string authorityAfter = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
            if (accepted is not null || capabilityBytes is not null || mutationOriginalSha == mutationChangedSha ||
                after.Retention != admission.Predecessor.Retention || after.Generation != admission.Predecessor.Generation ||
                after.LedgerSha256 != authorityAfter || File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
                throw new InvalidDataException("Staged mutation refusal changed publication authority.", error);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "StagedBytesRefusedBeforeCas", reason = error.Message, admission.InvocationId, admission.AttemptId,
                admission.ClaimId, admission.LeaseId, admission.IntentSha256, admission.PolicySha256,
                admission.DeadlineUtc, snapshotSha256 = admission.Compilation.SemanticSnapshotSha256,
                producerImageSha256 = admission.HostExecution?.CoreCliSha256,
                producerSourceSnapshotSha256 = admission.HostExecution?.ProducerSourceSnapshotSha256,
                originalSha256 = mutationOriginalSha, changedSha256 = mutationChangedSha,
                authorityBeforeSha256 = mutationAuthoritySha, authorityAfterSha256 = authorityAfter,
                admission.Predecessor, admission.AdmittedRevision, after,
                cas = "NotRun", publication = "NotRun", readerDelivery = "NotRun", commitProposalPresent = false
            }));
            Environment.ExitCode = 0;
            return;
        }
        catch (OperationCanceledException error) when (disconnectBeforeCas && ownerToken.IsCancellationRequested && disconnectAdmission is not null)
        {
            var admission = disconnectAdmission;
            var after = workspace.ReadProjectPin(projectId);
            string authorityAfter = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
            if (accepted is not null || capabilityBytes is not null || disconnectAuthoritySha is null ||
                after.Retention != admission.Predecessor.Retention || after.Generation != admission.Predecessor.Generation ||
                after.LedgerSha256 != authorityAfter || File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
                throw new InvalidDataException("Owner disconnect changed publication authority.", error);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "OwnerDisconnectRefusedBeforeCas", admission.InvocationId, admission.AttemptId,
                admission.ClaimId, admission.LeaseId, admission.IntentSha256, admission.PolicySha256,
                admission.DeadlineUtc, snapshotSha256 = admission.Compilation.SemanticSnapshotSha256,
                producerImageSha256 = admission.HostExecution?.CoreCliSha256,
                producerSourceSnapshotSha256 = admission.HostExecution?.ProducerSourceSnapshotSha256,
                authorityBeforeSha256 = disconnectAuthoritySha, authorityAfterSha256 = authorityAfter,
                admission.Predecessor, admission.AdmittedRevision, after,
                cas = "NotRun", publication = "NotRun", readerDelivery = "NotRun", commitProposalPresent = false
            }));
            Environment.ExitCode = 0;
            return;
        }
        catch (LocalPublicationScope.LocalPublicationLeaseRevokedException error) when
            (revokeLocalLeaseAfterAuthorization && revokedLeaseAdmission is not null && revokedLeaseFinalRevision is not null)
        {
            var admission = revokedLeaseAdmission;
            var after = workspace.ReadProjectPin(projectId);
            string authorityAfter = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
            if (accepted is not null || capabilityBytes is not null || revokedLeaseAuthorityBeforeSha is null ||
                error.AttemptId != admission.AttemptId || error.ClaimId != admission.ClaimId || error.LeaseId != admission.LeaseId ||
                error.AuthorityRevision != revokedLeaseFinalRevision || after != revokedLeaseFinalRevision ||
                after.LedgerSha256 != authorityAfter || File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
                throw new InvalidDataException("Explicit Host lease revocation did not refuse the original CAS without side effects.", error);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "HostLeaseRevocationRefusedBeforeCas", reason = error.Message,
                admission.InvocationId, admission.AttemptId, admission.ClaimId, admission.LeaseId,
                admission.DeadlineUtc, admission.IntentSha256, admission.CaptureSha256, admission.PolicySha256,
                snapshotSha256 = admission.Compilation.SemanticSnapshotSha256,
                producerImageSha256 = admission.HostExecution?.CoreCliSha256,
                producerSourceSnapshotSha256 = admission.HostExecution?.ProducerSourceSnapshotSha256,
                admission.Predecessor, admission.AdmittedRevision,
                authorityBeforeSha256 = revokedLeaseAuthorityBeforeSha, authorityAfterSha256 = authorityAfter,
                finalRevision = revokedLeaseFinalRevision, after,
                cas = "NotRun", publication = "NotRun", readerDelivery = "NotRun", commitProposalPresent = false
            }));
            Environment.ExitCode = 0;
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
        catch (OperationCanceledException) when (expireBeforeCas && deadlineWaitStarted && DateTimeOffset.UtcNow >= deadlineUtc)
        {
            string finalDeadlineAuthoritySha = Sha(File.ReadAllBytes(Path.Combine(authorityRoot, "authority.v1")));
            string captureSha = deadlineCaptureSha
                ?? throw new InvalidDataException("The original Local claim has no pinned capture after deadline expiry.");
            var predecessor = deadlinePredecessor ?? throw new InvalidDataException("Missing original project revision.");
            var admission = deadlineAdmission ?? throw new InvalidDataException("Missing admitted project revision.");
            var afterCleanup = workspace.ReadProjectPin(projectId);
            if (accepted is not null || deadlineAuthoritySha is null || afterCleanup.Retention != predecessor.Retention ||
                afterCleanup.Generation != predecessor.Generation || afterCleanup.LedgerSha256 != finalDeadlineAuthoritySha ||
                File.Exists(Path.Combine(authorityRoot, "authority.prepared")))
                throw new InvalidDataException("Host deadline refusal changed authority or left a publication proposal.");
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "HostDeadlineRefusedBeforeCas", invocation, attempt, claim, deadlineLeaseId,
                deadlineUtc, retainedStageSha256 = deadlineStageSha, retainedStageLength = deadlineStageLength,
                captureSha256 = captureSha, authorityBeforeSha256 = deadlineAuthoritySha,
                authorityAfterSha256 = finalDeadlineAuthoritySha, predecessor, admission, afterCleanup,
                authorityChangedByCleanup = finalDeadlineAuthoritySha != deadlineAuthoritySha,
                publicationRetentionUnchanged = true,
                publication = "NotRun", cas = "NotRun", commitProposalPresent = false
            }));
            Environment.ExitCode = 0;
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
            if (invocation is not { } recoveredInvocation ||
                recovery.Proposal.Publication.InvocationId != recoveredInvocation ||
                recovery.Proposal.Publication.AttemptId != recoveredAttempt ||
                recovery.Proposal.Publication.ClaimId != claim)
                throw new InvalidDataException("Lost ACK recovery differs from the original invocation, attempt or claim.", error);
            string recoveredWorkspace = Path.Combine(outputParent, recoveredAttempt.ToString("N"), "capture", "scalar-stage.json.design-workspace");
            if (!cancelAfterCas && Environment.GetEnvironmentVariable("CW_LIVE_LOST_ACK_EXIT") == "1")
            {
                string manifestPath = Path.Combine(outputParent, "lost-ack-recovery-manifest.json");
                try
                {
                    File.WriteAllBytes(Path.Combine(outputParent, "lost-ack-authority.key"), authorityKey);
                    File.WriteAllBytes(manifestPath, recoveryWorkspaceManifest);
                    File.WriteAllText(Path.Combine(outputParent, "lost-ack-recovery.json"), JsonSerializer.Serialize(new
                    {
                        authorityRoot, recoveredWorkspace, manifestPath, recovery,
                        uiCallbackDiagnosticUntrusted = uiCallbackDiagnostic,
                        readerAcceptanceObservedDiagnostic = accepted is not null,
                        uiInvocationId = accepted?.Binding.InvocationId,
                        uiAttemptId = accepted?.Binding.AttemptId,
                        uiClaimId = accepted?.Binding.ClaimId,
                        uiAppliedRunManifestSha256 = accepted?.Binding.Documents.Manifest,
                        uiWorkspaceManifestSha256 = accepted?.Binding.WorkspaceManifestSha256
                    }, JsonSerializerOptions.Web));
                }
                catch (Exception writeFailure) when (writeFailure is IOException or UnauthorizedAccessException)
                {
                    error.Data["CircuitWeave.HardwareBridge.LocalRecoveryWriteFailure"] = writeFailure;
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
                    throw;
                }
                Console.WriteLine(JsonSerializer.Serialize(new { status = "LostAckPersisted", invocation, attempt, claim, publicationGeneration = recovery.Proposal.Publication.Generation, casConfirmed = true, readerAcceptanceObservedDiagnostic = accepted is not null, uiCallbackDiagnosticUntrusted = uiCallbackDiagnostic, uiCallbackDiagnosticTrust = "UntrustedLocalRecoverySidecar" }));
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
                casRepeats = 0, casConfirmed = true, readerAcceptanceObservedDiagnostic = accepted is not null,
                uiCallbackDiagnosticUntrusted = uiCallbackDiagnostic,
                uiCallbackDiagnosticTrust = "InProcessObserved",
                uiInvocationId = accepted?.Binding.InvocationId,
                uiAttemptId = accepted?.Binding.AttemptId,
                uiClaimId = accepted?.Binding.ClaimId,
                uiAppliedRunManifestSha256 = accepted?.Binding.Documents.Manifest,
                uiWorkspaceManifestSha256 = accepted?.Binding.WorkspaceManifestSha256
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
        if (staleLedgerRole == "winner" && staleLedgerAdmission is not null)
        {
            File.WriteAllText(Path.Combine(outputParent, "stale-ledger-winner.json"), JsonSerializer.Serialize(new
            {
                status = "CrossProjectIntegrated", accepted = accepted is not null,
                invocation, attempt, claim, lease = staleLedgerAdmission.LeaseId,
                predecessorManifestSha256 = staleLedgerAdmission.PredecessorManifestSha256,
                commitSha, ledgerSha, generation, workspaceSha, appliedManifestSha,
                finalAuthoritySha256 = finalAuthoritySha
            }, JsonSerializerOptions.Web));
        }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "CrossProjectIntegrated", writerReady = true, integrated = true, capabilitySha,
            invocation, attempt, claim, commitSha, ledgerSha, generation, workspaceSha, appliedManifestSha,
            scalarResume = resumeScalar ? "HostAdmitted" : "NotRequested",
            approvedScalarSelectionSha256 = pairedResumeSelectionSha256,
            retainedScalarStageSha256 = pairedResumeStage?.Sha256,
            commitDocumentSha = commitSha, commitLength, accepted = accepted is not null,
            authority = "Local", publication = "Committed", reader = "applied-run/v2 draft 1",
            openedAuthoritySha, finalAuthoritySha,
            staleLedgerRole,
            staleLedgerPredecessorManifestSha256 = staleLedgerAdmission?.PredecessorManifestSha256,
            staleLedgerAdmissionRevision = staleLedgerAdmission?.AdmittedRevision,
            staleLedgerCaptureSha256 = staleLedgerAdmission?.CaptureSha256
        }));
    }

    private sealed record DeploymentScalarResumeApprovalRequest(string Schema, string RequestId,
        DateTimeOffset DeadlineUtc, string CandidateSha256, int CandidateByteLength, string CandidateBase64);

    private static async Task<LocalCompilerHost.ImagePin?> RequestDeploymentScalarApprovalAsync(string actorPath,
        string actorSha256, ImmutableArray<byte> candidate, DateTimeOffset deadlineUtc, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (candidate.IsDefaultOrEmpty || candidate.Length > 4096 || deadlineUtc <= DateTimeOffset.UtcNow)
            return null;
        if (!Path.IsPathFullyQualified(actorPath) || actorSha256 is not { Length: 64 } ||
            !actorSha256.All(char.IsAsciiHexDigitLower) ||
            !string.Equals(Path.GetExtension(actorPath), ".exe", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Path.GetFullPath(actorPath), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("X2 requires a separately pinned deployment approver executable.");

        await using var actorImage = new FileStream(actorPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, useAsync: true);
        string actualActorSha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(actorImage, token).ConfigureAwait(false));
        if (actualActorSha256 != actorSha256)
            throw new InvalidDataException("Deployment approver executable differs from its supplied SHA-256.");

        string candidateSha256 = Convert.ToHexStringLower(SHA256.HashData(candidate.AsSpan()));
        string requestId = Guid.NewGuid().ToString("N");
        byte[] requestBytes = JsonSerializer.SerializeToUtf8Bytes(new DeploymentScalarResumeApprovalRequest(
            "circuitweave.local-scalar-resume-approval-request/v1", requestId, deadlineUtc,
            candidateSha256, candidate.Length, Convert.ToBase64String(candidate.AsSpan())), JsonSerializerOptions.Web);
        if (requestBytes.Length + 1 > 8192)
            throw new InvalidDataException("X2 approval request exceeds its 8192-byte transport bound.");

        var startInfo = new ProcessStartInfo
        {
            FileName = actorPath,
            WorkingDirectory = Path.GetDirectoryName(actorPath)!,
            UseShellExecute = false,
            StartSuspended = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.Environment.Clear();
        foreach (string platformName in new[] { "SystemRoot", "WINDIR", "PATH", "TEMP", "TMP" })
            if (Environment.GetEnvironmentVariable(platformName) is { } platformValue)
                startInfo.Environment[platformName] = platformValue;

        using var actor = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        using SafeFileHandle actorJob = CreateKillOnCloseJob();
        bool actorStarted = false;
        bool actorAssigned = false;
        try
        {
            if (!actor.Start())
                throw new InvalidOperationException("The deployment approval actor did not start.");
            actorStarted = true;
            if (actor.Id == Environment.ProcessId)
                throw new InvalidOperationException("The deployment approval actor did not start as a separate process.");
            if (!AssignProcessToJobObject(actorJob, actor.Handle))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not contain the deployment approval actor.");
            actorAssigned = true;
            Task<byte[]> outputTask = ReadBoundedProcessStreamAsync(actor.StandardOutput.BaseStream, 8192, token);
            Task<byte[]> errorTask = ReadBoundedProcessStreamAsync(actor.StandardError.BaseStream, 4096, token);
            actor.SafeHandle.Resume();
            await actor.StandardInput.BaseStream.WriteAsync(requestBytes, token).ConfigureAwait(false);
            await actor.StandardInput.BaseStream.WriteAsync(new byte[] { (byte)'\n' }, token).ConfigureAwait(false);
            await actor.StandardInput.BaseStream.FlushAsync(token).ConfigureAwait(false);
            actor.StandardInput.Close();

            Task exitTask = actor.WaitForExitAsync(token);
            Task completed = await Task.WhenAny(exitTask, outputTask, errorTask).ConfigureAwait(false);
            if (completed == outputTask) _ = await outputTask.ConfigureAwait(false);
            if (completed == errorTask) _ = await errorTask.ConfigureAwait(false);
            await exitTask.ConfigureAwait(false);
            if (!EnsureActorJobDrained(actorJob))
                throw new InvalidDataException("Deployment approval actor left descendants; the job was terminated and response refused.");
            byte[] responseBytes = await outputTask.ConfigureAwait(false);
            _ = await errorTask.WaitAsync(TimeSpan.FromSeconds(5), token).ConfigureAwait(false);
            if (actor.ExitCode != 0 || responseBytes.Length == 0)
                return null;

            using JsonDocument responseDocument = JsonDocument.Parse(responseBytes,
                new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            JsonElement root = responseDocument.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Deployment approval response must be one JSON object.");
            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (JsonProperty property in root.EnumerateObject())
                if (!fields.TryAdd(property.Name, property.Value))
                    throw new InvalidDataException("Deployment approval response contains a duplicate field.");
            string[] allowed = ["schema", "requestId", "candidateSha256", "decision", "approvedSelectionPath",
                "approvedSelectionSha256", "refusalCode"];
            if (fields.Keys.Any(name => !allowed.Contains(name, StringComparer.Ordinal)))
                throw new InvalidDataException("Deployment approval response contains an unsupported field.");
            string ReadString(string name, int maximumLength, bool required = true)
            {
                if (!fields.TryGetValue(name, out JsonElement value))
                {
                    if (!required) return "";
                    throw new InvalidDataException($"Deployment approval response omitted {name}.");
                }
                if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } parsed || parsed.Length > maximumLength)
                    throw new InvalidDataException($"Deployment approval response has an invalid {name}.");
                return parsed;
            }

            if (ReadString("schema", 96) != "circuitweave.local-scalar-resume-approval-response/v1" ||
                ReadString("requestId", 64) != requestId || ReadString("candidateSha256", 64) != candidateSha256)
                throw new InvalidDataException("Deployment approval response is not bound to this exact request and candidate.");
            string decision = ReadString("decision", 16);
            if (decision == "Refused")
            {
                if (fields.ContainsKey("approvedSelectionPath") || fields.ContainsKey("approvedSelectionSha256"))
                    throw new InvalidDataException("Refused deployment response must not carry an approval pin.");
                _ = ReadString("refusalCode", 128, required: false);
                return null;
            }
            if (decision != "Approved" || fields.ContainsKey("refusalCode"))
                throw new InvalidDataException("Deployment approval response has an unsupported decision.");

            string approvedPath = ReadString("approvedSelectionPath", 2048);
            string approvedSha256 = ReadString("approvedSelectionSha256", 64);
            if (!Path.IsPathFullyQualified(approvedPath) || approvedSha256.Length != 64 ||
                !approvedSha256.All(char.IsAsciiHexDigitLower))
                throw new InvalidDataException("Approved selection must include an absolute path and lowercase SHA-256.");
            approvedPath = Path.GetFullPath(approvedPath);
            byte[] approvedBytes = await ReadBoundedFileAsync(approvedPath, 4096, token).ConfigureAwait(false);
            if (Convert.ToHexStringLower(SHA256.HashData(approvedBytes)) != approvedSha256 ||
                !approvedBytes.AsSpan().SequenceEqual(candidate.AsSpan()))
                throw new InvalidDataException("Deployment-approved selection bytes do not match the exact X2 candidate and pin.");
            return new LocalCompilerHost.ImagePin(approvedPath, approvedSha256);
        }
        catch
        {
            if (actorAssigned)
            {
                try
                {
                    if (WaitForSingleObject(actorJob, 0) != 0)
                    {
                        _ = TerminateJobObject(actorJob, 0xC000013A);
                        if (WaitForSingleObject(actorJob, 5000) != 0)
                            throw new TimeoutException("Deployment approval job did not drain within five seconds after termination.");
                    }
                }
                catch (Exception cleanupFailure)
                {
                    // The job handle remains kill-on-close and is disposed below.
                    actorJob.Dispose();
                    throw new IOException("Deployment approval actor cleanup could not be confirmed.", cleanupFailure);
                }
            }
            else if (actorStarted)
            {
                try { actor.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                try { actor.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult(); }
                catch (Exception cleanupFailure) when (cleanupFailure is TimeoutException or InvalidOperationException) { }
            }
            actorJob.Dispose();
            throw;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int informationClass,
        ref JobObjectExtendedLimitInformation information, uint informationLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeFileHandle handle, uint milliseconds);

    private static SafeFileHandle CreateKillOnCloseJob()
    {
        SafeFileHandle job = CreateJobObject(IntPtr.Zero, null);
        if (job.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the deployment actor job object.");
        var limits = new JobObjectExtendedLimitInformation
        {
            BasicLimitInformation = new JobObjectBasicLimitInformation { LimitFlags = 0x00002000 }
        };
        if (SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf<JobObjectExtendedLimitInformation>()))
            return job;
        int error = Marshal.GetLastWin32Error();
        job.Dispose();
        throw new Win32Exception(error, "Could not configure deployment actor cleanup.");
    }

    private static bool EnsureActorJobDrained(SafeFileHandle job)
    {
        uint wait = WaitForSingleObject(job, 5000);
        if (wait == 0) return true;
        if (wait != 258)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not observe deployment actor job completion.");
        if (!TerminateJobObject(job, 0xC000013A))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not terminate deployment actor descendants.");
        if (WaitForSingleObject(job, 5000) != 0)
            throw new TimeoutException("Deployment actor descendants did not drain within five seconds after termination.");
        return false;
    }

    private static async Task<byte[]> ReadBoundedFileAsync(string path, int maximumBytes, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: Math.Min(maximumBytes, 4096), useAsync: true);
        if (stream.Length > maximumBytes)
            throw new InvalidDataException("Deployment-approved selection exceeds its 4096-byte bound.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Deployment-approved selection changed while it was read.");
        return bytes;
    }

    private static async Task<byte[]> ReadBoundedProcessStreamAsync(Stream stream, int maximumBytes, CancellationToken token)
    {
        using var output = new MemoryStream(Math.Min(maximumBytes, 4096));
        byte[] buffer = new byte[1024];
        while (true)
        {
            int read = await stream.ReadAsync(buffer, token).ConfigureAwait(false);
            if (read == 0) return output.ToArray();
            if (output.Length + read > maximumBytes)
                throw new InvalidDataException("Deployment approval actor exceeded a bounded output stream.");
            output.Write(buffer, 0, read);
        }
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
