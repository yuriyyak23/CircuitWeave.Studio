using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model.SecureArtifacts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

// Isolated synthetic reader cases; no production discovery or shared fixture mutation.
// BASE owns registering Run() in the existing smoke entry point.
internal static class ContractRequestBoundPolicySmoke
{
    private static readonly string Request = new('a', 64);
    private static readonly string Snapshot = new('b', 64);
    private static readonly string Image = new('c', 64);
    private static readonly string Source = new('d', 64);
    private const string Profile = "pure-scalar-v1";

    public static void Run()
    {
        RunProducerLifetime();
        ContractCaptureBindingReceiptSmoke.Run();
        ContractTransitionResultSmoke.Run();
        ContractIncomingContextSmoke.Run();
        ContractRequestEnvelopeSmoke.Run();
        ContractDesignCatalogSmoke.Run();
        foreach (StudioCSharpHlsValidationMode mode in Enum.GetValues<StudioCSharpHlsValidationMode>())
        {
            byte[] session = Session(mode);
            byte[] result = Result(mode);
            StudioRunPolicyRequestPins pins = new(Request, Snapshot, Image, Source, Profile, Sha(session));
            Check(CSharpHlsRunPolicyCompatibility.TryReadRequestBoundPair(session, result, mode, pins,
                out StudioRunPolicyPair? pair, out StudioRunPolicyPairRefusal? refusal) &&
                refusal is null && pair is not null && pair.RequestedMode == mode &&
                pair.EffectiveMode == mode && pair.SessionBytesSha256 == Sha(session) &&
                pair.ResultBytesSha256 == Sha(result) && pair.Disposition == "CandidateOnly" &&
                pair.Stages.Single().Outcome == StudioRunPolicyStageOutcome.NotRun &&
                pair.Checks.Single().Outcome == StudioRunPolicyCheckOutcome.Refused,
                "read-only pair preserves refused check and NotRun, never establishes admission");
            Check(CSharpHlsRunPolicyCompatibility.AssessRoute(mode) ==
                StudioRunPolicyRouteStatus.PolicyPublicationUnavailable, "valid pair does not enable route");
            bool blocked = false;
            try { CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(mode); }
            catch (StudioRunPolicyRouteRefusedException e)
            { blocked = e.Status == StudioRunPolicyRouteStatus.PolicyPublicationUnavailable; }
            Check(blocked, "explicit route remains refused");

            Refuse(session, result, mode, pins with { RequestSha256 = new('e', 64) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { SnapshotSha256 = new('e', 64) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { ProducerImageSha256 = new('e', 64) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { ProducerSourceSnapshotSha256 = new('e', 64) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { SemanticProfile = "other-profile" },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { RequestSha256 = Request.ToUpperInvariant() },
                StudioRunPolicyPairRefusal.InvalidExpectedPins);
            Refuse(session, result, mode, pins with { SessionBytesSha256 = "bad" },
                StudioRunPolicyPairRefusal.InvalidExpectedPins);
            Refuse(session, result, mode, null, StudioRunPolicyPairRefusal.InvalidExpectedPins);

            byte[] padded = [.. session, (byte)' '];
            Refuse(padded, result, mode, pins, StudioRunPolicyPairRefusal.SessionBytesMismatch);
            byte[] forgedSession = Session(mode, new('e', 64));
            byte[] forgedResult = Result(mode, new('e', 64));
            Refuse(forgedSession, forgedResult, mode, pins with { SessionBytesSha256 = Sha(forgedSession) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, forgedResult, mode, pins, StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Result(mode, effective: "prototype"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Result(mode, schema: "circuitweave.csharp-hls-run-policy/v0"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Result(mode, schema: "circuitweave.csharp-hls-run-policy/v2"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Result(mode, disposition: "Verified"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Encoding.UTF8.GetBytes("{"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(new byte[CSharpHlsRunPolicyReader.MaximumBytes + 1], result, mode, pins,
                StudioRunPolicyPairRefusal.SessionRefused);
            Refuse(session, new byte[CSharpHlsRunPolicyReader.MaximumBytes + 1], mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, result, (StudioCSharpHlsValidationMode)99, pins,
                StudioRunPolicyPairRefusal.InvalidRequestedMode);
        }
        CheckMalformedTextAndRefusalBounds();
        CheckPassiveCapabilityDiagnostics();
        CheckRootSnapshotAsync().GetAwaiter().GetResult();
        CheckFrozenRunContext();
        CheckProducerReceiptRootBinding();
        CheckVerifiedEvidenceReadAtUse();
        CheckDesignIndexRoleIdentity();
        CheckIncomingGlobalVersionBoundary();
        CheckVersionedProfilePresence();
        CheckApprovedRuntimeBeforeProbeAsync().GetAwaiter().GetResult();
        CheckPreviewApprovalLifecycleAsync().GetAwaiter().GetResult();
        Check(CSharpHlsRunPolicyCompatibility.AssessRoute(null) ==
            StudioRunPolicyRouteStatus.LegacyStrictRouteSupported, "legacy omission preserved");
        Check(CSharpHlsRunPolicyCompatibility.AssessRoute((StudioCSharpHlsValidationMode)99) ==
            StudioRunPolicyRouteStatus.InvalidRequestedMode, "invalid mode cannot fall back");
    }

    private static void RunProducerLifetime()
    {
        // A nonexistent, unique stage keeps this lifetime test independent of runtime tools.
        string Stage() => Path.Combine(Path.GetTempPath(), "cw-lifetime-" + Guid.NewGuid().ToString("N"));
        var disposed = new CSharpHlsProducerRun(Stage(), "unused", [], [], null, null!);
        disposed.DisposeAsync().GetAwaiter().GetResult();
        bool refused = false;
        try { disposed.KeepPublication(); }
        catch (ObjectDisposedException) { refused = true; }
        Check(refused, "disposed producer run cannot retain a removed publication");
        var retained = new CSharpHlsProducerRun(Stage(), "unused", [], [], null, null!);
        retained.KeepPublication();
        retained.KeepPublication();
        retained.DisposeAsync().GetAwaiter().GetResult();
        retained.DisposeAsync().GetAwaiter().GetResult();
        refused = false;
        try { retained.KeepPublication(); }
        catch (ObjectDisposedException) { refused = true; }
        Check(refused, "disposed retained run cannot be retained again");
    }

    private static async Task CheckPreviewApprovalLifecycleAsync()
    {
        // Only synthetic preview metadata and a private temporary directory. No
        // actual runtime capture or WSL process is needed for these ownership checks.
        string root = Path.Combine(Path.GetTempPath(), "cw-preview-ownership-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        CSharpHlsProducerRunPreview NewPreview(string name)
        {
            string stage = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            CSharpHlsProducerRuntimeProfile producer = new("Ubuntu", stage, Path.Combine(stage, "lock.json"),
                Request, new string('a', 40), "/usr/bin/firtool", Image, "1.160.0");
            YosysWslRuntimeProfile system = new("Ubuntu", stage, "synthetic",
                new Dictionary<string, string>(), Snapshot);
            return new CSharpHlsProducerRunPreview(stage, [], Request, producer, Snapshot, Image,
                Source, system, Snapshot, Image, Request);
        }

        static bool ApproveRefused(CSharpHlsProducerRunPreview preview)
        {
            try { _ = preview.ApproveOnce(); return false; }
            catch (InvalidOperationException) { return true; }
        }

        try
        {
            CSharpHlsProducerRunPreview a = NewPreview("a");
            CSharpHlsProducerRunPreview b = NewPreview("b");
            CSharpHlsRunApproval ga = a.ApproveOnce();
            CSharpHlsRunApproval gb = b.ApproveOnce();
            Check(a.PreviewDigest == b.PreviewDigest && ga.Nonce != gb.Nonce,
                "distinct preview instances can have the same digest");
            Check(ApproveRefused(a), "duplicate approval refused");
            FixedOutputToolRunner runner = new("unexpected process");
            bool foreignRefused = false;
            try { _ = await CSharpHlsProducerHost.RunAsync(b, ga, runner); }
            catch (UnauthorizedAccessException) { foreignRefused = true; }
            Check(foreignRefused && runner.Count == 0 && Directory.Exists(b.StageRoot),
                "foreign same-digest grant cannot begin real host route or delete the target stage");
            Check(!a.TryBegin(gb), "foreign grant does not consume another preview's approval");
            Check(a.TryBegin(ga) && b.TryBegin(gb), "both originating grants remain usable after foreign refusal");
            Check(!a.TryBegin(ga), "a consumed grant cannot begin twice");
            Task firstDispose = a.DisposeAsync().AsTask();
            Task secondDispose = a.DisposeAsync().AsTask();
            Check(!firstDispose.IsCompleted && !secondDispose.IsCompleted && Directory.Exists(a.StageRoot),
                "active preview disposal waits for the run and preserves staging");
            a.CompleteRun(publicationTransferred: true);
            await Task.WhenAll(firstDispose, secondDispose);
            Check(Directory.Exists(a.StageRoot) && !a.TryBegin(ga) && ApproveRefused(a),
                "transferred publication survives disposal and terminal preview cannot be reused");
            b.CompleteRun(publicationTransferred: true);
            await b.DisposeAsync();

            CSharpHlsProducerRunPreview racing = NewPreview("racing");
            CSharpHlsRunApproval raceGrant = racing.ApproveOnce();
            bool[] admitted = await Task.WhenAll(Task.Run(() => racing.TryBegin(raceGrant)),
                Task.Run(() => racing.TryBegin(raceGrant)));
            Check(admitted.Count(value => value) == 1, "concurrent run admission has one winner");
            racing.CompleteRun(publicationTransferred: true);
            await racing.DisposeAsync();

            CSharpHlsProducerRunPreview retained = NewPreview("lease-failure");
            Check(retained.TryBegin(retained.ApproveOnce()), "lease failure control owns stage");
            Task waiter = retained.DisposeAsync().AsTask();
            bool releaseRefused = false;
            try { retained.CompleteRun(publicationTransferred: false, new IOException("synthetic lease release failure")); }
            catch (ToolCleanupUnconfirmedException) { releaseRefused = true; }
            bool waiterRefused = false;
            try { await waiter; }
            catch (ToolCleanupUnconfirmedException) { waiterRefused = true; }
            Check(releaseRefused && waiterRefused && Directory.Exists(retained.StageRoot),
                "unconfirmed lease release retains stage and faults all disposal observers");
            bool repeatRefused = false;
            try { await retained.DisposeAsync(); }
            catch (ToolCleanupUnconfirmedException) { repeatRefused = true; }
            Check(repeatRefused && Directory.Exists(retained.StageRoot),
                "terminal cleanup failure is not hidden or silently retried by repeated disposal");

            // Production staging removal is Windows-only. Exercise the real cleanup
            // path there; the portable tests above cover the shared ownership logic.
            if (OperatingSystem.IsWindows())
            {
                CSharpHlsProducerRunPreview idle = NewPreview("idle");
                CSharpHlsRunApproval idleGrant = idle.ApproveOnce();
                await idle.DisposeAsync();
                await idle.DisposeAsync();
                Check(!Directory.Exists(idle.StageRoot) && !idle.TryBegin(idleGrant) && ApproveRefused(idle),
                    "disposed idle preview revokes approval and removes its stage once");

                CSharpHlsProducerRunPreview pending = NewPreview("pending");
                await pending.DisposeAsync();
                Check(!Directory.Exists(pending.StageRoot) && ApproveRefused(pending),
                    "disposed unapproved preview cannot issue approval");

                CSharpHlsProducerRunPreview failed = NewPreview("failed");
                Check(failed.TryBegin(failed.ApproveOnce()), "failure cleanup control owns stage");
                Task failureWaiter = failed.DisposeAsync().AsTask();
                Check(!failureWaiter.IsCompleted && Directory.Exists(failed.StageRoot),
                    "failed run's stage remains until completion");
                failed.CompleteRun(publicationTransferred: false);
                await failureWaiter;
                Check(!Directory.Exists(failed.StageRoot), "failed run performs terminal stage removal");

                CSharpHlsProducerRunPreview cancelled = NewPreview("cancelled");
                CSharpHlsRunApproval cancelledGrant = cancelled.ApproveOnce();
                using CancellationTokenSource cts = new();
                cts.Cancel();
                bool cancelledRefused = false;
                try { _ = await CSharpHlsProducerHost.RunAsync(cancelled, cancelledGrant, runner, cts.Token); }
                catch (OperationCanceledException) { cancelledRefused = true; }
                Check(cancelledRefused && runner.Count == 0 && !Directory.Exists(cancelled.StageRoot),
                    "pre-cancelled admitted RunAsync performs real stage cleanup without runner launch");
                await cancelled.DisposeAsync();
                Check(!cancelled.TryBegin(cancelledGrant), "cancelled run cannot reuse grant");
            }
        }
        finally
        {
            // All preserved/transfer stages above are synthetic, with no external process or lease.
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task CheckApprovedRuntimeBeforeProbeAsync()
    {
        // The real RunAsync uses this same checked invocation seam. The delegate below
        // invokes the existing fake runner only; no WSL paths or process are required.
        CSharpHlsProducerHost.ApprovedRuntimePins approved = new(Request, Image, Source, Snapshot, new string('e', 64));
        string changed = new('f', 64);
        ToolLaunchSpec spec = new("synthetic-runtime-probe", ".", [], new Dictionary<string, string>(), 1024, "", 0);
        FixedOutputToolRunner runner = new("synthetic digest inventory");
        Task Probe(CancellationToken ct) => runner.RunAsync(spec, ct);

        foreach (CSharpHlsProducerHost.ApprovedRuntimePins observed in new[]
        {
            approved with { Producer = changed },
            approved with { Image = changed },
            approved with { Source = changed },
            approved with { System = changed },
            approved with { Firtool = changed },
            approved with { Firtool = new string('z', 64) },
            approved with { Producer = "" },
            default(CSharpHlsProducerHost.ApprovedRuntimePins)
        })
        {
            bool refused = false;
            try
            {
                await CSharpHlsProducerHost.VerifyApprovedRuntimeBeforeProbeAsync(approved, observed, Probe, CancellationToken.None);
            }
            catch (InvalidDataException ex) when (ex.Message.StartsWith("STALE:", StringComparison.Ordinal))
            { refused = true; }
            Check(refused && runner.Count == 0, "stale or malformed observed runtime pins must not invoke fake runner");
        }

        bool malformedApproval = false;
        try
        {
            await CSharpHlsProducerHost.VerifyApprovedRuntimeBeforeProbeAsync(
                approved with { Image = new string('z', 64) }, approved, Probe, CancellationToken.None);
        }
        catch (InvalidDataException ex) when (ex.Message.StartsWith("STALE:", StringComparison.Ordinal))
        { malformedApproval = true; }
        Check(malformedApproval && runner.Count == 0, "malformed approved runtime pin refuses before probe");

        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();
        bool cancelledBefore = false;
        try
        {
            await CSharpHlsProducerHost.VerifyApprovedRuntimeBeforeProbeAsync(approved, approved, Probe, cancelled.Token);
        }
        catch (OperationCanceledException) { cancelledBefore = true; }
        Check(cancelledBefore && runner.Count == 0, "cancelled approved runtime check has zero fake launches");

        await CSharpHlsProducerHost.VerifyApprovedRuntimeBeforeProbeAsync(approved, approved, Probe, CancellationToken.None);
        Check(runner.Count == 1, "matching approved pins invoke probe exactly once");
        await CSharpHlsProducerHost.VerifyApprovedRuntimeBeforeProbeAsync(approved,
            approved with { Producer = approved.Producer.ToUpperInvariant(), Image = approved.Image.ToUpperInvariant() },
            Probe, CancellationToken.None);
        Check(runner.Count == 2, "equivalent SHA-256 casing preserves accepted runtime identity");

        using CancellationTokenSource duringProbe = new();
        StubRunner cancels = new((_, ct) =>
        {
            Check(ct == duringProbe.Token, "probe receives the approved invocation cancellation token");
            duringProbe.Cancel();
            return Task.FromResult(new ToolProcessResult(0, [], [], false));
        });
        bool cancelledAfter = false;
        try
        {
            await CSharpHlsProducerHost.VerifyApprovedRuntimeBeforeProbeAsync(approved, approved,
                ct => cancels.RunAsync(spec, ct), duringProbe.Token);
        }
        catch (OperationCanceledException) { cancelledAfter = true; }
        Check(cancelledAfter && cancels.Count == 1, "cancellation during probe prevents continuation after it returns");

        StubRunner fails = new((_, _) => Task.FromException<ToolProcessResult>(new InvalidDataException("synthetic probe refused")));
        bool probeRefused = false;
        try
        {
            await CSharpHlsProducerHost.VerifyApprovedRuntimeBeforeProbeAsync(approved, approved,
                ct => fails.RunAsync(spec, ct), CancellationToken.None);
        }
        catch (InvalidDataException ex) when (ex.Message == "synthetic probe refused") { probeRefused = true; }
        Check(probeRefused && fails.Count == 1, "probe failure propagates without retry or continuation");
    }

    private static void CheckVersionedProfilePresence()
    {
        // Reuse the already pinned 5.9.0 no-added-input profile from the existing managed smoke.
        // These are synthetic scope/envelope checks, not SDK evaluation or producer acceptance.
        const string profileJson = """
            {"schema":"circuitweave.csharp-hls-nuget-build-effects/v1","profileId":"microsoft-codeanalysis-analyzers-no-added-inputs-v1","packages":[{"packageId":"Microsoft.CodeAnalysis.Analyzers","packageVersion":"5.9.0","archiveSha256":"3a1ff7ec1de65781d47c9c60742f7163a4e9ce9c09c701cd8202ded9a20d4995","archiveSha512":"ktyaB3RA4bupvge2hEB02C8aezUvLXT/JXC5Mn4O7iFGRsp4d2+em4Vt/l+rl1GGB018oZZ3uv9xJjNXqzRFwQ==","propsSha256":"d25190a84a35458f89cf84cec195300b240062949de184bcee55fb17991b4f23","targetsSha256":"235e78ad1fc681ae0d8fe9da3e748a66339914c7be31a6aa39e86e51d22747ba"}],"ruleVersionProperties":[{"name":"MicrosoftCodeAnalysisAnalyzersRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersCorrectnessRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersLibraryRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCompatibilityRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCorrectnessRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDesignRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDocumentationRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisLocalizationRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisPerformanceRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisReleaseTrackingRulesVersion","value":""}],"treatWarningsAsErrors":"false","skipGlobalAnalyzerConfigForPackage":"","skipAddAllResxFilesAsAdditionalFiles":"","embeddedResourceCount":0,"status":"NoAdditionalInputs","addedAnalyzerConfigPaths":[],"addedAdditionalFilePaths":[]}
            """;
        byte[] Encode(JsonObject value) => JsonSerializer.SerializeToUtf8Bytes(value);
        byte[] context = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = "circuitweave.csharp-hls-semantic-context/v1", configuration = "Debug"
        });
        JsonObject Node(string tfm) => new()
        {
            ["targetFramework"] = tfm,
            ["languageVersion"] = "15.0",
            ["outputType"] = "Library",
            ["nullableMode"] = "disable",
            ["implicitUsingsMode"] = "disable",
            ["sources"] = new JsonArray(),
            ["metadataReferences"] = new JsonArray(),
            ["projectReferences"] = new JsonArray()
        };
        JsonObject SnapshotFor(int requestVersion)
        {
            JsonObject snapshot = Node("net11.0");
            snapshot["coverage"] = "ProjectEvaluated";
            snapshot["compileItemMode"] = "SdkDefaults";
            JsonObject child = Node(requestVersion >= 15 ? "net10.0" : "net11.0");
            child["projectId"] = "child";
            if (requestVersion >= 15) child["globalPropertiesToRemove"] = new JsonArray();
            snapshot["projectReferences"] = new JsonArray(child);
            return snapshot;
        }
        JsonObject RequestFor(int version) => new()
        {
            ["schemaVersion"] = "circuitweave.csharp-hls-request/v" + version,
            ["captureSha256"] = Snapshot,
            ["snapshot"] = SnapshotFor(version)
        };
        JsonObject CaptureFor(int version) => new()
        {
            ["schemaVersion"] = "circuitweave.csharp-hls-sdk-project-capture/v" + version,
            ["status"] = "CapturedSdkEvaluatedCompileItems",
            ["coverage"] = "ProjectEvaluated",
            ["targetFramework"] = "net11.0",
            ["configuration"] = "Debug",
            ["graphRoot"] = "/input/project",
            ["useSdkRoslynForCompanion"] = false,
            ["snapshot"] = SnapshotFor(version + 6)
        };
        JsonObject Child(JsonObject envelope) => envelope["snapshot"]!["projectReferences"]![0]!.AsObject();
        void AddProfile(JsonObject envelope)
        {
            Child(envelope)["generatorInputs"] = new JsonObject
            {
                ["nuGetBuildEffects"] = JsonNode.Parse(profileJson)
            };
        }
        void Refuse(Action read, string expected)
        {
            try { read(); }
            catch (InvalidDataException ex) when (ex.Message.Contains(expected, StringComparison.Ordinal)) { return; }
            throw new InvalidOperationException("Expected versioned-profile refusal: " + expected);
        }
        void ReadRequest(JsonObject request) =>
            Check(StudioCSharpHlsRequestCaptureScope.Describe(Encode(request))
                .Contains("2 project node(s)", StringComparison.Ordinal), "profile presence keeps project-node scope");
        void ReadCapture(JsonObject capture)
        {
            _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(Encode(capture), "net11.0", "Debug", "/input/project");
            CSharpHlsProducerHost.ValidateCaptureSemanticContext(Encode(capture), context);
        }
        void RejectCapture(JsonObject capture, string expected)
        {
            Refuse(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(Encode(capture), "net11.0", "Debug", "/input/project"), expected);
            Refuse(() => CSharpHlsProducerHost.ValidateCaptureSemanticContext(Encode(capture), context), expected);
        }

        for (int version = 14; version <= 16; version++)
        {
            JsonObject request = RequestFor(version);
            JsonObject capture = CaptureFor(version - 6);
            if (version == 14)
            {
                Refuse(() => ReadRequest(request), "missing a pinned NuGet");
                RejectCapture(capture, "missing a pinned NuGet");
            }
            else
            {
                ReadRequest(request);
                ReadCapture(capture);
            }
            AddProfile(request);
            AddProfile(capture);
            ReadRequest(request);
            ReadCapture(capture);

            JsonObject badRequest = (JsonObject)request.DeepClone();
            JsonObject badCapture = (JsonObject)capture.DeepClone();
            Child(badRequest)["generatorInputs"]!["nuGetBuildEffects"]!["packages"]![0]!["archiveSha256"] = new string('0', 64);
            Child(badCapture)["generatorInputs"]!["nuGetBuildEffects"]!["packages"]![0]!["archiveSha256"] = new string('0', 64);
            ExpectInvalidData(() => ReadRequest(badRequest));
            ExpectInvalidData(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(Encode(badCapture), "net11.0", "Debug", "/input/project"));
            ExpectInvalidData(() => CSharpHlsProducerHost.ValidateCaptureSemanticContext(Encode(badCapture), context));

            JsonObject misplacedRequest = (JsonObject)request.DeepClone();
            JsonObject misplacedCapture = (JsonObject)capture.DeepClone();
            misplacedRequest["nuGetBuildEffects"] = null;
            misplacedCapture["nuGetBuildEffects"] = null;
            Refuse(() => ReadRequest(misplacedRequest), "outside its versioned project-node location");
            RejectCapture(misplacedCapture, "outside its versioned project-node location");

            if (version >= 15)
            {
                JsonObject emptyRequest = RequestFor(version);
                JsonObject emptyCapture = CaptureFor(version - 6);
                emptyRequest["snapshot"]!["projectReferences"] = new JsonArray();
                emptyCapture["snapshot"]!["projectReferences"] = new JsonArray();
                Refuse(() => ReadRequest(emptyRequest), "non-empty bounded ProjectReference graph");
                RejectCapture(emptyCapture, "non-empty bounded ProjectReference graph");

                JsonObject nullRequest = RequestFor(version);
                JsonObject nullCapture = CaptureFor(version - 6);
                Child(nullRequest)["generatorInputs"] = new JsonObject { ["nuGetBuildEffects"] = null };
                Child(nullCapture)["generatorInputs"] = new JsonObject { ["nuGetBuildEffects"] = null };
                ExpectInvalidData(() => ReadRequest(nullRequest));
                ExpectInvalidData(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(Encode(nullCapture), "net11.0", "Debug", "/input/project"));
                ExpectInvalidData(() => CSharpHlsProducerHost.ValidateCaptureSemanticContext(Encode(nullCapture), context));

                JsonObject wrongFrameworkRequest = RequestFor(version);
                JsonObject wrongFrameworkCapture = CaptureFor(version - 6);
                Child(wrongFrameworkRequest)["frameworkReferenceProfile"] = new JsonObject();
                Child(wrongFrameworkCapture)["frameworkReferenceProfile"] = new JsonObject();
                ExpectInvalidData(() => ReadRequest(wrongFrameworkRequest));
                ExpectInvalidData(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(Encode(wrongFrameworkCapture), "net11.0", "Debug", "/input/project"));
                ExpectInvalidData(() => CSharpHlsProducerHost.ValidateCaptureSemanticContext(Encode(wrongFrameworkCapture), context));
            }
        }

        JsonObject standardRequest = RequestFor(16);
        JsonObject standardCapture = CaptureFor(10);
        Child(standardRequest)["targetFramework"] = "netstandard2.0";
        Child(standardCapture)["targetFramework"] = "netstandard2.0";
        Refuse(() => ReadRequest(standardRequest), "requires frameworkReferenceProfile");
        RejectCapture(standardCapture, "requires frameworkReferenceProfile");

        JsonObject hiddenFrameworkRequest = RequestFor(16);
        JsonObject hiddenFrameworkCapture = CaptureFor(10);
        hiddenFrameworkRequest["frameworkReferenceProfile"] = null;
        hiddenFrameworkCapture["frameworkReferenceProfile"] = null;
        Refuse(() => ReadRequest(hiddenFrameworkRequest), "outside its versioned project-node location");
        RejectCapture(hiddenFrameworkCapture, "outside its versioned project-node location");
    }

    private static void CheckIncomingGlobalVersionBoundary()
    {
        const string requestPrefix = "circuitweave.csharp-hls-request/v";
        const string capturePrefix = "circuitweave.csharp-hls-sdk-project-capture/v";
        byte[] Encode(JsonObject value) => JsonSerializer.SerializeToUtf8Bytes(value);
        JsonObject RequestEnvelope(string version) => new()
        {
            ["schemaVersion"] = requestPrefix + version,
            ["captureSha256"] = Snapshot,
            ["snapshot"] = new JsonObject
            {
                ["coverage"] = "ExplicitFilesOnly",
                ["targetFramework"] = "net11.0",
                ["sources"] = new JsonArray(),
                ["metadataReferences"] = new JsonArray(),
                ["projectReferences"] = new JsonArray()
            }
        };
        JsonObject CaptureEnvelope(string version) => new()
        {
            ["schemaVersion"] = capturePrefix + version,
            ["status"] = "CapturedSdkEvaluatedCompileItems",
            ["coverage"] = "ProjectEvaluated",
            ["targetFramework"] = "net11.0",
            ["configuration"] = "Debug",
            ["snapshot"] = new JsonObject
            {
                ["coverage"] = "ProjectEvaluated",
                ["sources"] = new JsonArray(),
                ["metadataReferences"] = new JsonArray(),
                ["projectReferences"] = new JsonArray()
            }
        };
        byte[] context = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = "circuitweave.csharp-hls-semantic-context/v1", configuration = "Debug"
        });
        void Refuse(Action read, string expected)
        {
            try { read(); }
            catch (InvalidDataException ex) when (ex.Message.Contains(expected, StringComparison.Ordinal)) { return; }
            throw new InvalidOperationException("Expected version-boundary refusal: " + expected);
        }

        Check(StudioCSharpHlsRequestCaptureScope.Describe(Encode(RequestEnvelope("2")))
            .Contains("ExplicitFilesOnly", StringComparison.Ordinal), "legacy request v2 scope stays readable");
        JsonObject validCapture = CaptureEnvelope("1");
        _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(Encode(validCapture), "net11.0", "Debug", "/input/project");
        CSharpHlsProducerHost.ValidateCaptureSemanticContext(Encode(validCapture), context);

        // These are version guards, not full schema or producer-acceptance tests.
        for (int version = 2; version <= 16; version++)
        {
            JsonObject request = RequestEnvelope(version.ToString(System.Globalization.CultureInfo.InvariantCulture));
            CSharpHlsProducerHost.ValidateLegacyRequestVersion(Encode(request));
            foreach (JsonNode? value in new JsonNode?[] { null, new JsonArray(),
                new JsonArray(new JsonObject { ["name"] = "LangVersion", ["value"] = "15.0" }) })
            {
                JsonObject changed = (JsonObject)request.DeepClone();
                changed["snapshot"]!["projectReferences"] = new JsonArray(new JsonObject
                {
                    ["projectReferences"] = new JsonArray(new JsonObject { ["globalPropertiesToAdd"] = value?.DeepClone() })
                });
                byte[] bytes = Encode(changed);
                Refuse(() => StudioCSharpHlsRequestCaptureScope.Describe(bytes), "globalPropertiesToAdd requires request v17");
                Refuse(() => CSharpHlsProducerHost.ValidateLegacyRequestVersion(bytes), "globalPropertiesToAdd requires request v17");
            }
        }

        for (int version = 1; version <= 10; version++)
        {
            JsonObject capture = CaptureEnvelope(version.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (JsonNode? value in new JsonNode?[] { null, new JsonArray(),
                new JsonArray(new JsonObject { ["name"] = "OutputType", ["value"] = "Exe" }) })
            {
                JsonObject changed = (JsonObject)capture.DeepClone();
                changed["snapshot"]!["projectReferences"] = new JsonArray(new JsonObject
                {
                    ["projectReferences"] = new JsonArray(new JsonObject { ["globalPropertiesToAdd"] = value?.DeepClone() })
                });
                byte[] bytes = Encode(changed);
                Refuse(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(bytes, "net11.0", "Debug", "/input/project"),
                    "globalPropertiesToAdd requires Core capture v11");
                Refuse(() => CSharpHlsProducerHost.ValidateCaptureSemanticContext(bytes, context),
                    "globalPropertiesToAdd requires Core capture v11");
            }
        }

        foreach (string version in new[] { "1", "02", "+2", "2 ", " 2", "17", "18" })
        {
            byte[] bytes = Encode(RequestEnvelope(version));
            Refuse(() => StudioCSharpHlsRequestCaptureScope.Describe(bytes), "schema version is not supported");
            Refuse(() => CSharpHlsProducerHost.ValidateLegacyRequestVersion(bytes), "schema version is not supported");
        }
        foreach (string version in new[] { "01", "11", "12" })
        {
            byte[] bytes = Encode(CaptureEnvelope(version));
            ExpectInvalidData(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(bytes, "net11.0", "Debug", "/input/project"));
            ExpectInvalidData(() => CSharpHlsProducerHost.ValidateCaptureSemanticContext(bytes, context));
        }

        JsonObject rootRequest = RequestEnvelope("2");
        rootRequest["globalPropertiesToAdd"] = null;
        Refuse(() => StudioCSharpHlsRequestCaptureScope.Describe(Encode(rootRequest)), "globalPropertiesToAdd requires request v17");
        Refuse(() => CSharpHlsProducerHost.ValidateLegacyRequestVersion(Encode(rootRequest)), "globalPropertiesToAdd requires request v17");
        JsonObject rootCapture = CaptureEnvelope("1");
        rootCapture["globalPropertiesToAdd"] = null;
        Refuse(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(Encode(rootCapture), "net11.0", "Debug", "/input/project"),
            "globalPropertiesToAdd requires Core capture v11");
        Refuse(() => CSharpHlsProducerHost.ValidateCaptureSemanticContext(Encode(rootCapture), context),
            "globalPropertiesToAdd requires Core capture v11");

        byte[] duplicateRequest = Encoding.UTF8.GetBytes(
            "{\"schemaVersion\":\"" + requestPrefix + "17\",\"schemaVersion\":\"" + requestPrefix + "2\"}");
        ExpectInvalidData(() => StudioCSharpHlsRequestCaptureScope.Describe(duplicateRequest));
        Refuse(() => CSharpHlsProducerHost.ValidateLegacyRequestVersion(duplicateRequest), "duplicate schemaVersion");
        byte[] duplicateCapture = Encoding.UTF8.GetBytes(
            "{\"schemaVersion\":\"" + capturePrefix + "11\",\"schemaVersion\":\"" + capturePrefix + "1\"}");
        Refuse(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(duplicateCapture, "net11.0", "Debug", "/input/project"),
            "duplicate schemaVersion");
        Refuse(() => CSharpHlsProducerHost.ValidateCaptureSemanticContext(duplicateCapture, context), "duplicate schemaVersion");
    }

    private static void CheckDesignIndexRoleIdentity()
    {
        // Canonical synthetic v2/v3 index metadata only. Unmapped roots do not
        // require opening a HWIR file; this test proves reader identity, not publication.
        byte[] hwir = [1, 2, 3];
        byte[] rtl = [4, 5, 6];
        string hwirSha = Sha(hwir), rtlSha = Sha(rtl), companion = new('e', 64);
        StudioArtifactInspection Inspect(string id, StudioArtifactKind kind, byte[] bytes)
        {
            string relative = id + ".json";
            var reference = new StudioArtifactReference(id, kind, relative, Sha(bytes), bytes.LongLength);
            return new(reference, Path.Combine(Path.GetTempPath(), relative), Sha(bytes), true, bytes.LongLength);
        }
        byte[] map = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = CSharpHlsDesignIndexReader.LocationMapSchema, snapshotSha256 = Snapshot,
            companionSha256 = companion, roots = new[]
            {
                new
                {
                    rootId = "A", status = "Unmapped", reason = "candidate only",
                    symbolIdentitySha256 = (string?)null, sourcePath = (string?)null, sourceSha256 = (string?)null,
                    sourceSpanStart = (int?)null, sourceSpanLength = (int?)null, sourceSpanSha256 = (string?)null,
                    sourceLine = (int?)null, sourceColumn = (int?)null, hwirArtifactId = (string?)null,
                    canonicalHwirSha256 = (string?)null, hwirOutputNodeId = (string?)null, rtlArtifactId = (string?)null,
                    rtlArtifactSha256 = (string?)null, rtlModule = (string?)null, rtlSignal = (string?)null,
                    rtlLine = (int?)null, rtlColumn = (int?)null
                }
            }
        });
        StudioArtifactInspection mapRow = Inspect(CSharpHlsDesignIndexReader.LocationMapArtifactId,
            StudioArtifactKind.CandidateRunProvenance, map);
        StudioArtifactInspection hwirRow = Inspect("root-hwir", StudioArtifactKind.HardwareIr, hwir);
        StudioArtifactInspection rtlRow = Inspect("root-rtl", StudioArtifactKind.SystemVerilog, rtl);
        StudioArtifactInspection WrongRole(StudioArtifactInspection row) =>
            row with { Artifact = row.Artifact with { Kind = StudioArtifactKind.SourceMap } };
        foreach (bool v3 in new[] { false, true })
        {
            string schema = v3 ? CSharpHlsDesignIndexReader.SchemaV3 : CSharpHlsDesignIndexReader.SchemaV2;
            byte[] index = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema, snapshotSha256 = Snapshot, companionSha256 = companion, defaultRootId = "A",
                roots = new[]
                {
                    new
                    {
                        rootId = "A", status = "CandidateHwirPublished", code = "ok", message = "candidate",
                        symbolIdentitySha256 = (string?)null, sourcePath = (string?)null, sourceSha256 = (string?)null,
                        declarationStart = (int?)null, declarationLength = (int?)null, moduleName = "ModuleA",
                        designArtifactId = hwirRow.Artifact.Id, designArtifactSha256 = hwirSha,
                        canonicalHwirSha256 = hwirSha, validatorDigest = (string?)null,
                        rtlStatus = "CandidateOnly", rtlMapping = "Unmapped", rtlArtifactId = rtlRow.Artifact.Id,
                        rtlArtifactSha256 = rtlSha, rtlCode = "ok", rtlMessage = "candidate",
                        diagnostics = (object[]?)null, diagnosticsTruncated = false,
                        sourceHwirMappingStatus = "Unmapped", sourceHwirMappings = (object[]?)null,
                        sourceHwirMappingsOmitted = 0
                    }
                }, sourceOffsetUnit = "utf16"
            });
            StudioArtifactInspection indexRow = Inspect(CSharpHlsDesignIndexReader.ArtifactId,
                StudioArtifactKind.CandidateRunProvenance, index);
            StudioArtifactInspection[] rows = v3
                ? [indexRow, hwirRow, rtlRow, mapRow] : [indexRow, hwirRow, rtlRow];
            byte[] location = v3 ? map : [];
            StudioCSharpHlsDesignIndex Read(StudioArtifactInspection[] current) =>
                CSharpHlsDesignIndexReader.Read(index, current, location);
            StudioCSharpHlsDesignIndex accepted = Read(rows);
            Check(accepted.Schema == schema && accepted.DefaultRootId == "A" &&
                accepted.Roots.Single().HwirArtifactId == hwirRow.Artifact.Id &&
                accepted.Roots.Single().RtlArtifactId == rtlRow.Artifact.Id,
                "canonical design-index metadata keeps its unique root and artifact roles");
            foreach (StudioArtifactInspection row in rows)
            {
                ExpectInvalidData(() => Read([.. rows, WrongRole(row)]));
                ExpectInvalidData(() => Read([WrongRole(row), .. rows]));
                ExpectInvalidData(() => Read([.. rows, row]));
                ExpectInvalidData(() => Read(rows.Select(item => item == row ? WrongRole(row) : item).ToArray()));
            }
            if (v3)
                CheckCapturedDesignIndexHwir(index, map, indexRow, hwirRow, rtlRow, mapRow);
            if (!v3)
            {
                // A wrong-kind reserved map is not equivalent to absence in v2.
                ExpectInvalidData(() => Read([.. rows, WrongRole(mapRow)]));
                ExpectInvalidData(() => Read([.. rows, mapRow]));
            }
        }
    }

    private static void CheckCapturedDesignIndexHwir(byte[] index, byte[] map,
        StudioArtifactInspection indexRow, StudioArtifactInspection hwirRow,
        StudioArtifactInspection rtlRow, StudioArtifactInspection mapRow)
    {
        const string source = "public static int F() => 1;";
        const string sourcePath = "F.cs";
        string sourceSha = Sha(Encoding.UTF8.GetBytes(source)), identity = new('f', 64);
        byte[] hwir = JsonSerializer.SerializeToUtf8Bytes(new
        {
            domain = "CircuitWeave/HWIR/canonical/v1", schemaVersion = "hwir/v0.1",
            modules = new[] { new { id = "ModuleA", nodes = Array.Empty<object>(),
                origin = new { path = sourcePath, assembly = "Test", type = "T", member = "F",
                    identityDigest = identity, role = "Primary", spanStart = 0, spanLength = source.Length,
                    line = 1, column = 1 } } }
        });
        string hwirSha = Sha(hwir);
        JsonObject partial = JsonNode.Parse(index)!.AsObject();
        JsonObject root = partial["roots"]![0]!.AsObject();
        root["symbolIdentitySha256"] = identity;
        root["sourcePath"] = sourcePath;
        root["sourceSha256"] = sourceSha;
        root["designArtifactSha256"] = hwirSha;
        root["canonicalHwirSha256"] = hwirSha;
        root["sourceHwirMappingStatus"] = "Partial";
        root["sourceHwirMappings"] = JsonSerializer.SerializeToNode(new[]
        {
            new { sourcePath, sourceSha256 = sourceSha, sourceSpanStart = 0,
                sourceSpanLength = source.Length, sourceSpanSha256 = sourceSha,
                sourceLine = 1, sourceColumn = 1, sourceSymbol = "T.F",
                sourceIdentitySha256 = identity, sourceRole = "Primary", hwirElementKind = "module",
                hwirElementId = "ModuleA", canonicalHwirSha256 = hwirSha }
        });
        byte[] partialBytes = JsonSerializer.SerializeToUtf8Bytes(partial);
        string directory = Path.Combine(Path.GetTempPath(), "cw-captured-hwir-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string original = Path.Combine(directory, "original.json");
            string captured = Path.Combine(directory, "captured.json");
            File.WriteAllBytes(original, hwir);
            File.WriteAllBytes(captured, hwir);
            StudioArtifactInspection Pin(StudioArtifactInspection row, byte[] bytes) =>
                row with { Artifact = row.Artifact with { Sha256 = Sha(bytes), ByteLength = bytes.LongLength },
                    ActualSha256 = Sha(bytes), ActualSize = bytes.LongLength };
            StudioArtifactInspection[] inspections =
                [Pin(indexRow, partialBytes), Pin(hwirRow, hwir) with { AbsolutePath = original }, rtlRow, mapRow];
            StudioSourceInventory inventory = new("test", "Release", Snapshot,
                [new("T", "Test", "Class", 1, [],
                    [new("M:T.F()", "Method", null, [new(sourcePath, 1, 1)])])],
                CapturedSourceFiles: [new(sourcePath, sourceSha, Encoding.UTF8.GetByteCount(source), sourcePath)]);
            Dictionary<string, string> sources = new(StringComparer.Ordinal) { [sourcePath] = source };
            Dictionary<string, string> pinned = new(StringComparer.Ordinal) { [hwirRow.Artifact.Id] = captured };
            StudioCSharpHlsDesignIndex Read(CancellationToken token = default) =>
                new CSharpHlsDesignIndexReader.CapturedIndex(partialBytes, inspections).Complete(map,
                    sources, null, inventory, pinned, token);
            Check(Read().DefaultRootId == "A", "captured v3 source-HWIR mapping accepts exact bytes");
            byte[] mutation = hwir.ToArray();
            mutation[0] ^= 1;
            File.WriteAllBytes(original, mutation);
            Check(Read().DefaultRootId == "A", "same-size original replacement cannot affect captured mapping");
            File.Delete(original);
            Check(Read().DefaultRootId == "A", "deleted original is not reopened by captured mapping");
            File.WriteAllBytes(captured, mutation);
            ExpectInvalidData(() => Read());
            File.WriteAllBytes(captured, [.. hwir, (byte)' ']);
            ExpectInvalidData(() => Read());
            using (FileStream stream = File.Create(captured))
                stream.SetLength(32L * 1024 * 1024 + 1);
            ExpectInvalidData(() => Read());
            File.WriteAllBytes(captured, hwir);
            pinned.Clear();
            File.WriteAllBytes(original, hwir);
            ExpectInvalidData(() => Read());
            pinned.Add(hwirRow.Artifact.Id, captured);
            using CancellationTokenSource cancelled = new();
            cancelled.Cancel();
            bool cancelledRead = false;
            try { _ = Read(cancelled.Token); }
            catch (OperationCanceledException) { cancelledRead = true; }
            Check(cancelledRead, "captured design-index reader observes cancellation");
            Check(Read().DefaultRootId == "A", "captured mapping remains valid after refusal cases");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void CheckVerifiedEvidenceReadAtUse()
    {
        // Minimal v1 evidence and atomic metadata, real files in a private
        // workspace. No actual producer, source admission or execution.
        string directory = Path.Combine(Path.GetTempPath(), "cw-receipt-read-" + Guid.NewGuid().ToString("N"));
        string studioSnapshot = new('1', 64), manifestSha = new('2', 64), companion = new('3', 64);
        string subdir = Path.Combine(directory, "snapshots", studioSnapshot);
        Directory.CreateDirectory(subdir);
        try
        {
            List<StudioArtifactInspection> artifacts = [];
            StudioArtifactInspection Write(string id, StudioArtifactKind kind, byte[] bytes)
            {
                string relative = "snapshots/" + studioSnapshot + "/" + id + ".json";
                string absolute = Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar));
                File.WriteAllBytes(absolute, bytes);
                StudioArtifactReference reference = new(id, kind, relative, Sha(bytes), bytes.LongLength);
                StudioArtifactInspection inspection = new(reference, absolute, Sha(bytes), true, bytes.LongLength);
                artifacts.Add(inspection);
                return inspection;
            }
            object Pin(StudioArtifactInspection item) => new { artifactId = item.Artifact.Id, sha256 = item.ActualSha256 };
            StudioArtifactInspection inventory = Write("csharp-hls-source-inventory", StudioArtifactKind.SourceInventory,
                Encoding.UTF8.GetBytes("""{"schema":"circuitweave.source-coverage-index/v1","captureVerification":{"rootProject":"not-captured"},"capturedSourceFiles":[]}"""));
            StudioArtifactInspection captured = Write("csharp-hls-captured-sources", StudioArtifactKind.CapturedSources,
                JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.captured-sources/v1", inventorySha256 = inventory.ActualSha256, files = Array.Empty<object>() }));
            StudioArtifactInspection classification = Write("csharp-hls-source-classification", StudioArtifactKind.CandidateRunProvenance, [1]);
            StudioArtifactInspection hwir = Write("root-hwir", StudioArtifactKind.HardwareIr, [2]);
            StudioArtifactInspection preview = Write("hwir", StudioArtifactKind.HardwareIr, [3]);
            StudioArtifactInspection sourceMap = Write("source-map", StudioArtifactKind.SourceMap, [4]);
            StudioArtifactInspection indexArtifact = Write(CSharpHlsDesignIndexReader.ArtifactId, StudioArtifactKind.CandidateRunProvenance, [5]);
            StudioCSharpHlsRoot root = new("A", "CandidateHwirPublished", "ok", "candidate", "ModuleA",
                hwir.Artifact.Id, hwir.ActualSha256, hwir.ActualSha256, "NotRun", "Unmapped",
                null, null, "not-run", "not run");
            StudioCSharpHlsDesignIndex index = new(CSharpHlsDesignIndexReader.SchemaV2, Snapshot, companion, "A", [root]);
            byte[] evidenceBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = CSharpHlsPublicationEvidenceReader.Schema, status = "CandidateOnly", verificationStatus = "NotRun",
                requestSha256 = Request, captureSha256 = (string?)null, producerImageSha256 = Image,
                producerSourceSnapshotSha256 = Source, snapshotSha256 = Snapshot, companionSha256 = companion,
                sourceInventory = Pin(inventory), capturedSources = Pin(captured), sourceClassification = Pin(classification),
                rootId = "A", canonicalHwirSha256 = hwir.ActualSha256, hwir = Pin(hwir), designIndex = Pin(indexArtifact),
                rtlStatus = "NotRun", rtlMapping = "Unmapped", rtl = (object?)null
            });
            StudioArtifactInspection evidence = Write(CSharpHlsPublicationEvidenceReader.ArtifactId,
                StudioArtifactKind.CandidateRunProvenance, evidenceBytes);
            JsonObject atomicObject = JsonNode.Parse(evidenceBytes)!.AsObject();
            atomicObject["schema"] = "circuitweave.csharp-hls-atomic-receipt/v1";
            byte[] atomicBytes = JsonSerializer.SerializeToUtf8Bytes(atomicObject);
            StudioArtifactInspection atomic = Write("csharp-hls-atomic-receipt", StudioArtifactKind.CandidateRunProvenance, atomicBytes);
            StudioProjectManifest manifest = new(StudioContractVersions.Project, "project", "test",
                artifacts.Select(item => item.Artifact).ToArray(), preview.Artifact.Id);
            StudioGraphSnapshot graph = new(StudioContractVersions.Graph, "graph", "module:ModuleA",
                "test", [], [], Trust: StudioDocumentTrust.StructuralOnly);
            StudioWorkspaceSession session = new(Path.Combine(directory, "studio.project.json"),
                manifest, graph, artifacts.ToArray(), null, null, null, null, [],
                CSharpHlsDesignIndex: index, ProjectManifestSha256: manifestSha);
            byte[] receipt = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = CSharpHlsProducerReceiptReader.Schema, status = "CandidateOnly",
                requestSha256 = Request, snapshotSha256 = Snapshot, companionSha256 = companion,
                profileId = "hwp-scalar-v1", configuration = "Release", targetFramework = "net11.0", producerVersion = "1",
                producerImageSha256 = Image, producerSourceSnapshotSha256 = Source,
                toolchain = new { backendId = "circt" }, root = new { id = "A", module = "ModuleA" },
                sourceIdentity = new { repository = "fixture", commit = new string('a', 40) },
                rootResolution = Array.Empty<object>(),
                designIndex = new { schema = index.Schema, artifactId = indexArtifact.Artifact.Id,
                    sha256 = indexArtifact.ActualSha256, defaultRootId = "A", roots = new[] {
                    new { rootId = "A", status = root.Status, designArtifactId = hwir.Artifact.Id,
                        designArtifactSha256 = hwir.ActualSha256, canonicalHwirSha256 = hwir.ActualSha256,
                        rtlStatus = "NotRun", rtlMapping = "Unmapped", rtlArtifactId = (string?)null, rtlArtifactSha256 = (string?)null } } },
                sourceClassification = Pin(classification),
                hwir = new { artifactId = preview.Artifact.Id, previewSha256 = preview.ActualSha256, canonicalSha256 = hwir.ActualSha256 },
                sourceMap = new { artifactId = sourceMap.Artifact.Id, previewSha256 = sourceMap.ActualSha256 },
                rtl = new { status = "NotRun", mapping = "Unmapped", artifactId = (string?)null, sha256 = (string?)null },
                verification = new { status = "NotRun", independentlyVerified = false },
                manifestSha256 = manifestSha, studioSnapshotSha256 = studioSnapshot
            });
            StudioCSharpHlsProducerReceipt Read(StudioWorkspaceSession current) =>
                CSharpHlsProducerReceiptReader.Read(receipt, Request, current, Image, Source, atomic.ActualSha256);
            Check(string.Equals(Read(session).AtomicReceiptSha256, atomic.ActualSha256, StringComparison.OrdinalIgnoreCase) &&
                CSharpHlsPublicationEvidenceReader.Read(session, Request, Image, Source).RtlStatus == "NotRun",
                "v1 publication evidence and atomic receipt read real manifest-relative verified bytes");
            foreach (var item in new[] { evidence, inventory, captured, atomic })
            {
                byte[] original = File.ReadAllBytes(item.AbsolutePath);
                byte[] changed = original.ToArray();
                changed[0] ^= 1;
                File.WriteAllBytes(item.AbsolutePath, changed);
                ExpectInvalidData(() => Read(session));
                File.WriteAllBytes(item.AbsolutePath, [.. original, (byte)' ']);
                ExpectInvalidData(() => Read(session));
                File.WriteAllBytes(item.AbsolutePath, original);
                string substitute = Path.Combine(directory, "outside-snapshot.json");
                File.WriteAllBytes(substitute, original);
                ExpectInvalidData(() => Read(session with { Artifacts = session.Artifacts.Select(row =>
                    row.Artifact.Id == item.Artifact.Id ? row with { AbsolutePath = substitute } : row).ToArray() }));
                File.Delete(substitute);
            }
            StudioArtifactInspection duplicate = inventory with { Artifact = inventory.Artifact with { Kind = StudioArtifactKind.HardwareIr } };
            ExpectInvalidData(() => Read(session with { Artifacts = [.. session.Artifacts, duplicate],
                Project = manifest with { Artifacts = [.. manifest.Artifacts, duplicate.Artifact] } }));
            // Linux supports unprivileged symlinks. Windows symlink creation can
            // require privilege; do not silently count that vector as executed.
            string moved = subdir + "-moved";
            Directory.Move(subdir, moved);
            bool linked = false;
            try
            {
                try { Directory.CreateSymbolicLink(subdir, moved); linked = true; }
                catch (Exception ex) when (OperatingSystem.IsWindows() &&
                    (ex is IOException or UnauthorizedAccessException))
                { Console.WriteLine("NOTRUN CONTRACT receipt ancestor symlink: Windows link creation unavailable."); }
                ExpectInvalidData(() => Read(session));
            }
            finally
            {
                if (linked) Directory.Delete(subdir);
                Directory.Move(moved, subdir);
            }
            Check(string.Equals(Read(session).AtomicReceiptSha256, atomic.ActualSha256, StringComparison.OrdinalIgnoreCase),
                "restored exact manifest-relative bytes remain readable");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void CheckProducerReceiptRootBinding()
    {
        // Synthetic loaded metadata, not a publication writer or real host evidence.
        string companion = new('1', 64), manifestSha = new('2', 64), studioSnapshot = new('3', 64);
        string previewSha = new('4', 64), rootSha = new('5', 64), otherSha = new('6', 64);
        string rtlSha = new('7', 64), otherRtlSha = new('8', 64), indexSha = new('9', 64);
        StudioArtifactInspection Artifact(string id, StudioArtifactKind kind, string sha) =>
            new(new(id, kind, "snapshots/" + studioSnapshot + "/" + id + ".json", sha, 16),
                id + ".json", sha, true, 16);
        StudioArtifactInspection[] artifacts =
        [
            Artifact(CSharpHlsDesignIndexReader.ArtifactId, StudioArtifactKind.CandidateRunProvenance, indexSha),
            Artifact("hwir", StudioArtifactKind.HardwareIr, previewSha),
            Artifact("root-a", StudioArtifactKind.HardwareIr, rootSha),
            Artifact("root-b", StudioArtifactKind.HardwareIr, otherSha),
            Artifact("source-map", StudioArtifactKind.SourceMap, Request),
            Artifact("csharp-hls-source-classification", StudioArtifactKind.CandidateRunProvenance, Snapshot),
            Artifact("rtl-a", StudioArtifactKind.SystemVerilog, rtlSha),
            Artifact("rtl-b", StudioArtifactKind.SystemVerilog, otherRtlSha)
        ];
        StudioCSharpHlsRoot a = new("A", "CandidateHwirPublished", "ok", "candidate", "ModuleA",
            "root-a", rootSha, rootSha, "CandidateOnly", "Unmapped", "rtl-a", rtlSha, "ok", "candidate");
        StudioCSharpHlsRoot b = new("B", "CandidateHwirPublished", "ok", "candidate", "ModuleB",
            "root-b", otherSha, otherSha, "CandidateOnly", "Unmapped", "rtl-b", otherRtlSha, "ok", "candidate");
        StudioCSharpHlsDesignIndex index = new(CSharpHlsDesignIndexReader.SchemaV2, Snapshot, companion, "A", [a, b]);
        StudioProjectManifest manifest = new(StudioContractVersions.Project, "project", "test",
            artifacts.Select(item => item.Artifact).ToArray(), "hwir");
        StudioGraphSnapshot graph = new(StudioContractVersions.Graph, "graph", "module:ModuleA",
            "test", [], [], Trust: StudioDocumentTrust.StructuralOnly);
        StudioWorkspaceSession session = new("studio.project.json", manifest, graph, artifacts,
            null, null, null, null, [], CSharpHlsDesignIndex: index, ProjectManifestSha256: manifestSha);
        object RootRow(StudioCSharpHlsRoot root) => new
        {
            rootId = root.RootId, status = root.Status, designArtifactId = root.HwirArtifactId,
            designArtifactSha256 = root.HwirSha256, canonicalHwirSha256 = root.CanonicalHwirSha256,
            rtlStatus = root.RtlStatus, rtlMapping = root.RtlMapping,
            rtlArtifactId = root.RtlArtifactId, rtlArtifactSha256 = root.RtlSha256
        };
        byte[] receipt = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = CSharpHlsProducerReceiptReader.Schema, status = "CandidateOnly",
            requestSha256 = Request, snapshotSha256 = Snapshot, companionSha256 = companion,
            profileId = "hwp-scalar-v1", configuration = "Release", targetFramework = "net11.0", producerVersion = "1",
            producerImageSha256 = Image, producerSourceSnapshotSha256 = Source,
            toolchain = new { backendId = "circt" }, root = new { id = "A", module = "ModuleA" },
            sourceIdentity = new { repository = "fixture", commit = new string('a', 40) },
            rootResolution = Array.Empty<object>(),
            designIndex = new { schema = index.Schema, artifactId = CSharpHlsDesignIndexReader.ArtifactId,
                sha256 = indexSha, defaultRootId = "A", roots = new[] { RootRow(a), RootRow(b) } },
            sourceClassification = new { artifactId = "csharp-hls-source-classification", sha256 = Snapshot },
            hwir = new { artifactId = "hwir", previewSha256 = previewSha, canonicalSha256 = rootSha },
            sourceMap = new { artifactId = "source-map", previewSha256 = Request },
            rtl = new { status = "CandidateOnly", mapping = "Unmapped", artifactId = "rtl-a", sha256 = rtlSha },
            verification = new { status = "NotRun", independentlyVerified = false },
            manifestSha256 = manifestSha, studioSnapshotSha256 = studioSnapshot
        });
        var admitted = CSharpHlsProducerReceiptReader.Read(receipt, Request, session, Image, Source);
        Check(admitted.DefaultRootId == "A" && admitted.RtlCandidatePublished &&
            admitted.RtlArtifactIds.Count == 2 && admitted.PublicationEvidence is null,
            "legacy candidate receipt binds distinct preview/canonical and two root RTL pins");
        void Reject(Action<JsonObject> mutate)
        {
            JsonObject changed = JsonNode.Parse(receipt)!.AsObject();
            mutate(changed);
            ExpectInvalidData(() => CSharpHlsProducerReceiptReader.Read(
                JsonSerializer.SerializeToUtf8Bytes(changed), Request, session, Image, Source));
        }
        Reject(json => json["companionSha256"] = Source);
        Reject(json => json["designIndex"]!["schema"] = CSharpHlsDesignIndexReader.SchemaV3);
        Reject(json => json["root"]!["id"] = "B");
        Reject(json => json["root"]!["module"] = "ModuleB");
        Reject(json => json["hwir"]!["canonicalSha256"] = previewSha);
        Reject(json => json["designIndex"]!["roots"]![1]!["canonicalHwirSha256"] = rootSha);
        Reject(json => { json["rtl"]!["artifactId"] = "rtl-b"; json["rtl"]!["sha256"] = otherRtlSha; });
        Reject(json => json["rtl"]!["status"] = "NotRun");
        Reject(json => { json["rtl"]!["artifactId"] = null; json["rtl"]!["sha256"] = null; });
        void RejectSession(StudioWorkspaceSession changed) => ExpectInvalidData(() =>
            CSharpHlsProducerReceiptReader.Read(receipt, Request, changed, Image, Source));
        RejectSession(session with { CSharpHlsDesignIndex = index with { Roots = [a, a, b] } });
        StudioArtifactInspection indexInspection = artifacts[0];
        RejectSession(session with { Artifacts = [.. artifacts, indexInspection with
            { Artifact = indexInspection.Artifact with { Kind = StudioArtifactKind.HardwareIr } }] });
        RejectSession(session with { Project = manifest with { Artifacts = [.. manifest.Artifacts,
            indexInspection.Artifact with { Kind = StudioArtifactKind.HardwareIr }] } });
        RejectSession(session with { Artifacts = artifacts.Select(item => item.Artifact.Id == "root-b"
            ? item with { Artifact = item.Artifact with { Sha256 = rootSha } } : item).ToArray() });
        RejectSession(session with { Project = manifest with { Artifacts = manifest.Artifacts.Select(item =>
            item.Id == "root-b" ? item with { MediaType = "different/role" } : item).ToArray() } });
        foreach (string reserved in new[] { CSharpHlsPublicationEvidenceReader.ArtifactId, "csharp-hls-atomic-receipt" })
        {
            StudioArtifactInspection wrongKind = Artifact(reserved, StudioArtifactKind.HardwareIr, Source);
            RejectSession(session with { Artifacts = [.. artifacts, wrongKind],
                Project = manifest with { Artifacts = [.. manifest.Artifacts, wrongKind.Artifact] } });
            RejectSession(session with { Project = manifest with { Artifacts = [.. manifest.Artifacts, wrongKind.Artifact] } });
        }
    }

    private static void CheckFrozenRunContext()
    {
        // Synthetic exact byte domains, not a valid Core compile request or an
        // approved producer scope. No host is constructed.
        byte[] requestBytes = Encoding.UTF8.GetBytes("request-A");
        byte[] snapshotBytes = Encoding.UTF8.GetBytes("snapshot-A");
        string requestSha = Sha(requestBytes), snapshotSha = Sha(snapshotBytes);
        foreach (StudioCSharpHlsValidationMode mode in Enum.GetValues<StudioCSharpHlsValidationMode>())
        {
            using CancellationTokenSource owner = new();
            using CancellationTokenSource other = new();
            StudioRunSelectionIdentity selection = new(7, owner.Token, "project", "node",
                "net11.0", "Release", "root", "M(ushort)", "intent");
            StudioRunPolicyCapabilityScope scope = new(mode, Profile, "Combinational",
                "target", "rtl", "tool", "version", CSharpHlsRunPolicyReader.Schema, "capture", "host");
            StudioRunPolicyCapabilityPins runtime = new(Image, Source, Request, Snapshot, new('e', 64), new('f', 64));
            byte[] session = Mutate(Session(mode, requestSha), Snapshot, snapshotSha);
            byte[] result = Mutate(Result(mode, requestSha), Snapshot, snapshotSha);
            StudioRunPolicyRequestPins request = new(requestSha, snapshotSha, Image, Source, Profile, Sha(session));
            StudioRunCapturePins capture = new("circuitweave.csharp-hls-request/v16",
                new('1', 64), new('2', 64), new('3', 64), new('4', 64), new('5', 64));

            Check(StudioCSharpHlsFrozenRunContext.TryFreeze(mode, selection, scope, runtime, request, capture,
                requestBytes, snapshotBytes, session, out var context, out var refusal) &&
                context is not null && refusal is null, "exact independent identity freezes");
            var frozen = context!;
            Check(frozen.RequestedMode == mode && frozen.RouteStatus == StudioRunPolicyRouteStatus.PolicyPublicationUnavailable &&
                frozen.ExpectedSession.RunId == "csharp-hls-produce-v1-" + requestSha &&
                frozen.RecheckIdentity(mode, selection, scope, runtime, request, capture) is null,
                "frozen context has exact requested identity, never execution permission");
            Check(CSharpHlsRunPolicyCompatibility.TryReadRequestBoundPair(session, result, frozen.RequestedMode,
                frozen.RequestPins, out var pair, out _) && pair?.Disposition == "CandidateOnly",
                "existing diagnostic reader uses independently frozen expectations");

            void Reject(StudioFrozenRunRefusal expected, StudioCSharpHlsValidationMode? wanted,
                StudioRunSelectionIdentity? selected, StudioRunPolicyCapabilityScope? scoped,
                StudioRunPolicyCapabilityPins? pinnedRuntime, StudioRunPolicyRequestPins? pinnedRequest,
                StudioRunCapturePins? pinnedCapture, byte[]? rawSession = null)
            {
                Check(!StudioCSharpHlsFrozenRunContext.TryFreeze(wanted, selected, scoped, pinnedRuntime,
                    pinnedRequest, pinnedCapture, requestBytes, snapshotBytes, rawSession ?? session,
                    out var rejected, out var why) && rejected is null && why == expected,
                    "freeze refuses: " + expected);
            }

            Reject(StudioFrozenRunRefusal.InvalidRequestedMode, null, selection, scope, runtime, request, capture);
            Reject(StudioFrozenRunRefusal.InvalidRequestedMode, (StudioCSharpHlsValidationMode)99, selection, scope, runtime, request, capture);
            Reject(StudioFrozenRunRefusal.InvalidSelection, mode, selection with { OperationToken = default }, scope, runtime, request, capture);
            Reject(StudioFrozenRunRefusal.InvalidSelection, mode, selection with { SemanticSignature = "" }, scope, runtime, request, capture);
            Reject(StudioFrozenRunRefusal.UnsupportedPolicySchema, mode, selection, scope with { PolicySchema = "v2" }, runtime, request, capture);
            Reject(StudioFrozenRunRefusal.InvalidRuntimePins, mode, selection, scope, null, request, capture);
            Reject(StudioFrozenRunRefusal.InvalidRequestPins, mode, selection, scope, runtime, request with { SessionBytesSha256 = "bad" }, capture);
            Reject(StudioFrozenRunRefusal.InconsistentPins, mode, selection, scope, runtime, request with { ProducerImageSha256 = new('0', 64) }, capture);
            Reject(StudioFrozenRunRefusal.InconsistentPins, mode, selection, scope, runtime, request with { SemanticProfile = "other" }, capture);
            Reject(StudioFrozenRunRefusal.InvalidCapturePins, mode, selection, scope, runtime, request, capture with { CaptureSha256 = "bad" });
            Reject(StudioFrozenRunRefusal.RequestBytesMismatch, mode, selection, scope, runtime, request with { RequestSha256 = Request }, capture);
            Reject(StudioFrozenRunRefusal.SnapshotBytesMismatch, mode, selection, scope, runtime, request with { SnapshotSha256 = Snapshot }, capture);
            byte[] forged = Mutate(session, requestSha, Request);
            Reject(StudioFrozenRunRefusal.SessionRefused, mode, selection, scope, runtime,
                request with { SessionBytesSha256 = Sha(forged) }, capture, forged);
            Reject(StudioFrozenRunRefusal.SessionBytesMismatch, mode, selection, scope, runtime, request, capture, [.. session, (byte)' ']);

            Check(frozen.RecheckIdentity(mode, selection with { OperationEpoch = 8 }, scope, runtime, request, capture) ==
                StudioFrozenRunRefusal.OperationMismatch, "new epoch needs new context");
            Check(frozen.RecheckIdentity(mode, selection with { OperationToken = other.Token }, scope, runtime, request, capture) ==
                StudioFrozenRunRefusal.OperationMismatch, "same epoch different token refuses");
            foreach (var changed in new[]
            {
                selection with { ProjectId = "other" }, selection with { ProjectNodeId = "other" },
                selection with { TargetFramework = "net10.0" }, selection with { Configuration = "Debug" },
                selection with { SemanticRoot = "other" }, selection with { SemanticSignature = "other" },
                selection with { IntentId = "other" }
            })
                Check(frozen.RecheckIdentity(mode, changed, scope, runtime, request, capture) ==
                    StudioFrozenRunRefusal.SelectionMismatch, "selection identity change refuses");
            Check(frozen.RecheckIdentity(mode, selection, scope with { Target = "other" }, runtime, request, capture) ==
                StudioFrozenRunRefusal.ScopeMismatch, "target change refuses");
            Check(frozen.RecheckIdentity(mode, selection, scope, runtime with { ToolSha256 = Request }, request, capture) ==
                StudioFrozenRunRefusal.RuntimePinsMismatch, "tool change refuses");
            Check(frozen.RecheckIdentity(mode, selection, scope, runtime, request with { RequestSha256 = Request }, capture) ==
                StudioFrozenRunRefusal.RequestPinsMismatch, "request pin change refuses");
            foreach (var changed in new[]
            {
                capture with { RequestSchema = "circuitweave.csharp-hls-request/v15" },
                capture with { CaptureSha256 = Request }, capture with { SemanticContextSha256 = Request },
                capture with { FirtoolRuntimeIdentitySha256 = Request },
                capture with { ProjectCaptureReceiptSha256 = null },
                capture with { GeneratorRouteReceiptSha256 = Request }
            })
                Check(frozen.RecheckIdentity(mode, selection, scope, runtime, request, changed) ==
                    StudioFrozenRunRefusal.CapturePinsMismatch, "capture and receipt changes refuse");
            Check(frozen.CheckInputBytes(Encoding.UTF8.GetBytes("request-B"), snapshotBytes, session) ==
                StudioFrozenRunRefusal.RequestBytesMismatch, "raw request mutation refuses");
            Check(frozen.CheckInputBytes(requestBytes, Encoding.UTF8.GetBytes("snapshot-B"), session) ==
                StudioFrozenRunRefusal.SnapshotBytesMismatch, "raw snapshot mutation refuses");
            Check(frozen.CheckInputBytes(requestBytes, snapshotBytes, [.. session, (byte)' ']) ==
                StudioFrozenRunRefusal.SessionBytesMismatch, "raw session mutation refuses");
            Check(frozen.CheckInputBytes(requestBytes, snapshotBytes, []) ==
                StudioFrozenRunRefusal.SessionRefused, "empty session refuses");
            Check(frozen.CheckInputBytes(requestBytes, snapshotBytes, session) is null,
                "unchanged raw inputs recheck");
            owner.Cancel();
            Check(frozen.RecheckIdentity(mode, selection, scope, runtime, request, capture) ==
                StudioFrozenRunRefusal.OperationCancelled &&
                frozen.CheckInputBytes(requestBytes, snapshotBytes, session) == StudioFrozenRunRefusal.OperationCancelled,
                "cancelled operation cannot recheck as current");
        }
    }

    private static async Task CheckRootSnapshotAsync()
    {
        // A real temporary artifact, never a project executable. Existing secure
        // reader supports Windows/Linux x64; unsupported hosts fail closed.
        string directory = Path.Combine(Path.GetTempPath(), "cw-root-snapshot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "root.json");
            byte[] original = Encoding.UTF8.GetBytes("""{"schemaVersion":"hwir/v0.1","topModule":"A","modules":[{"id":"A","name":"A"}]}""");
            byte[] replacement = Encoding.UTF8.GetBytes("""{"schemaVersion":"hwir/v0.1","topModule":"B","modules":[{"id":"B","name":"B"}]}""");
            Check(original.Length == replacement.Length, "same-length replacement fixture");
            await File.WriteAllBytesAsync(path, original);
            StudioArtifactReference reference = new("hwir-root", StudioArtifactKind.HardwareIr,
                "root.json", Sha(original), original.LongLength);
            StudioArtifactInspection inspection = new(reference, path, Sha(original), true, original.LongLength);
            StudioVerifiedArtifact verified = await new StudioSecureArtifactReader().ReadVerifiedAsync(directory, reference);
            // Deterministic replacement AFTER capture, BEFORE parsing. The legacy
            // path reader sees B; the verified snapshot reader must see only A.
            await File.WriteAllBytesAsync(path, replacement);
            HwirGraphImport importer = new();
            var changedPath = await importer.ReadAsync(path);
            var captured = importer.ReadVerifiedSnapshot(verified);
            Check(changedPath.Success && changedPath.Value!.TopModuleId == "module:B" &&
                captured.Success && captured.Value!.TopModuleId == "module:A",
                "verified graph consumes captured bytes even after same-length path replacement");
            await File.WriteAllBytesAsync(path, original);

            StudioCSharpHlsRoot root = new("root", "CandidateHwirPublished", "ok", "candidate",
                "A", reference.Id, Sha(original), Sha(original), "NotRun", "Unmapped",
                null, null, "not-run", "not run");
            StudioCSharpHlsDesignIndex index = new(CSharpHlsDesignIndexReader.SchemaV2,
                Snapshot, Source, root.RootId, [root]);
            StudioProjectManifest manifest = new(StudioContractVersions.Project, "test", "test",
                [reference], reference.Id);
            StudioWorkspaceSession session = new(Path.Combine(directory, "studio.project.json"),
                manifest, captured.Value!, [inspection], null, null, null, null, [],
                CSharpHlsDesignIndex: index);
            var selected = await CSharpHlsRootSelection.SelectAsync(session, root.RootId);
            Check(selected.Success && selected.Value!.Graph.TopModuleId == "module:A" &&
                selected.Value.SelectedCSharpHlsRootId == root.RootId &&
                session.SelectedCSharpHlsRootId is null && selected.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
                "selection preserves original accepted session and structural-only graph");

            async Task Refused(StudioWorkspaceSession candidate, string message)
            {
                var result = await CSharpHlsRootSelection.SelectAsync(candidate, root.RootId);
                Check(!result.Success && result.Value is null, message);
            }

            await File.WriteAllBytesAsync(path, replacement);
            await Refused(session, "changed current bytes must refuse selection");
            await File.WriteAllBytesAsync(path, original);
            await Refused(session with { CSharpHlsDesignIndex = index with
                { Roots = [root with { HwirSha256 = Sha(replacement) }] } },
                "root raw pin must match manifest and inspection");
            await Refused(session with { CSharpHlsDesignIndex = index with { Roots = [root, root] } },
                "duplicate root is refused without SingleOrDefault exception");
            await Refused(session with { Artifacts = [inspection, inspection with
                { Artifact = reference with { Kind = StudioArtifactKind.SystemVerilog } }] },
                "duplicate artifact id across roles refused");
            await Refused(session with { Project = manifest with { Artifacts = [reference, reference] } },
                "duplicate manifest artifact id refused");
            await Refused(session with { Artifacts = [inspection with { HasDeclaredDigest = false }] },
                "missing declared digest refuses");
            await Refused(session with { Artifacts = [inspection with { AbsolutePath = Path.Combine(directory, "other.json") }] },
                "inspection path cannot substitute manifest-relative path");
            StudioArtifactReference oversized = reference with { ByteLength = StudioSecureArtifactReader.HardMaximumBytes + 1 };
            await Refused(session with { Project = manifest with { Artifacts = [oversized] },
                Artifacts = [inspection with { Artifact = oversized, ActualSize = oversized.ByteLength!.Value }] },
                "oversized artifact refused before reading");
            await Refused(session with { CSharpHlsDesignIndex = index with { Roots = [root with
                { ExactRtlLocation = new("source.cs", 1, 1, "A:missing", "A", "out", 1, 1) }] } },
                "exact endpoint absent from captured graph refuses");

            using CancellationTokenSource cancelled = new();
            cancelled.Cancel();
            try
            {
                await CSharpHlsRootSelection.SelectAsync(session, root.RootId, cancelled.Token);
                throw new InvalidOperationException("cancelled selection must not return success");
            }
            catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void CheckPassiveCapabilityDiagnostics()
    {
        DateTimeOffset now = new(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
        foreach (StudioCSharpHlsValidationMode mode in Enum.GetValues<StudioCSharpHlsValidationMode>())
        {
            // Synthetic opaque identifiers; not an approved scope or installed capability.
            StudioRunPolicyCapabilityScope scope = new(mode, Profile, "Combinational",
                "test-target", "rtl", "test-tool", "test-version", CSharpHlsRunPolicyReader.Schema,
                "test-capture-protocol", "test-host-protocol");
            StudioRunPolicyCapabilityPins pins = new(Image, Source, Request, Snapshot, new('e', 64), new('f', 64));
            StudioRunPolicyPassiveCapability observation = new(scope, pins, now.AddMinutes(-1), now.AddMinutes(1));

            void Expect(StudioRunPolicyCapabilityDiagnostic expected, StudioRunPolicyCapabilityScope? wanted,
                StudioRunPolicyCapabilityPins? frozen, StudioRunPolicyPassiveCapability? observed,
                DateTimeOffset? at = null)
            {
                var assessment = CSharpHlsRunPolicyCapability.Assess(mode, wanted, frozen, observed, at ?? now);
                Check(assessment.RouteStatus == StudioRunPolicyRouteStatus.PolicyPublicationUnavailable &&
                    assessment.Diagnostic == expected, "explicit route remains closed: " + expected);
            }

            Expect(StudioRunPolicyCapabilityDiagnostic.ScopeNotSelected, null, null, null);
            Expect(StudioRunPolicyCapabilityDiagnostic.ExpectedPinsUnavailable, scope, null, null);
            Expect(StudioRunPolicyCapabilityDiagnostic.PassiveObservationUnavailable, scope, pins, null);
            Expect(StudioRunPolicyCapabilityDiagnostic.PassiveMatchUnapproved, scope, pins, observation);
            Expect(StudioRunPolicyCapabilityDiagnostic.ObservationNotCurrent, scope, pins, observation,
                observation.RecheckAfter);
            Expect(StudioRunPolicyCapabilityDiagnostic.ObservationNotCurrent, scope, pins,
                observation with { ObservedAt = now.AddSeconds(1) });
            Expect(StudioRunPolicyCapabilityDiagnostic.ObservationNotCurrent, scope, pins,
                observation with { RecheckAfter = observation.ObservedAt });
            Expect(StudioRunPolicyCapabilityDiagnostic.InvalidScope, scope with { Target = " target" }, pins, observation);
            Expect(StudioRunPolicyCapabilityDiagnostic.InvalidScope, scope with { ToolVersion = new('v', 257) }, pins, observation);
            Expect(StudioRunPolicyCapabilityDiagnostic.InvalidScope, scope with { StageId = "" }, pins, observation);
            Expect(StudioRunPolicyCapabilityDiagnostic.InvalidScope, scope with { Mode = (StudioCSharpHlsValidationMode)99 }, pins, observation);
            Expect(StudioRunPolicyCapabilityDiagnostic.ExpectedPinsUnavailable, scope,
                pins with { ProducerImageSha256 = Image.ToUpperInvariant() }, observation);
            Expect(StudioRunPolicyCapabilityDiagnostic.InvalidPassiveObservation, scope, pins,
                observation with { Pins = null! });
            Expect(StudioRunPolicyCapabilityDiagnostic.UnsupportedPolicySchema, scope with { PolicySchema = "v0" }, pins, observation);
            Expect(StudioRunPolicyCapabilityDiagnostic.UnsupportedPolicySchema, scope, pins,
                observation with { Scope = scope with { PolicySchema = "v2" } });
            foreach (var changed in new[]
            {
                scope with { Mode = mode == StudioCSharpHlsValidationMode.Prototype ?
                    StudioCSharpHlsValidationMode.Engineering : StudioCSharpHlsValidationMode.Prototype },
                scope with { SemanticProfile = "other-profile" }, scope with { ExecutionModel = "CycleExact" },
                scope with { Target = "other-target" }, scope with { StageId = "hwir" },
                scope with { ToolId = "other-tool" }, scope with { ToolVersion = "Test-version" },
                scope with { CaptureProtocol = "other-capture" }, scope with { HostProtocol = "other-host" }
            })
                Expect(StudioRunPolicyCapabilityDiagnostic.ScopeMismatch, scope, pins, observation with { Scope = changed });
            foreach (var changed in new[]
            {
                pins with { ProducerImageSha256 = new('0', 64) },
                pins with { ProducerSourceSnapshotSha256 = new('0', 64) },
                pins with { ProducerIdentitySha256 = new('0', 64) },
                pins with { CaptureRuntimeLockSha256 = new('0', 64) },
                pins with { SystemIdentitySha256 = new('0', 64) },
                pins with { ToolSha256 = new('0', 64) }
            })
                Expect(StudioRunPolicyCapabilityDiagnostic.RuntimePinsMismatch, scope, pins, observation with { Pins = changed });

            var omitted = CSharpHlsRunPolicyCapability.Assess(null, scope, pins, observation, now);
            Check(omitted.RouteStatus == StudioRunPolicyRouteStatus.InvalidRequestedMode &&
                omitted.Diagnostic == StudioRunPolicyCapabilityDiagnostic.InvalidRequestedMode,
                "explicit scope cannot be converted to legacy omission");
            var invalid = CSharpHlsRunPolicyCapability.Assess((StudioCSharpHlsValidationMode)99, scope, pins, observation, now);
            Check(invalid.RouteStatus == StudioRunPolicyRouteStatus.InvalidRequestedMode &&
                invalid.Diagnostic == StudioRunPolicyCapabilityDiagnostic.InvalidRequestedMode,
                "unknown explicit request refuses regardless of observation");
        }
        var legacy = CSharpHlsRunPolicyCapability.Assess(null, null, null, null, now);
        Check(legacy.RouteStatus == StudioRunPolicyRouteStatus.LegacyStrictRouteSupported &&
            legacy.Diagnostic == StudioRunPolicyCapabilityDiagnostic.LegacyRouteOnly,
            "legacy omission retains strict route only");
    }

    private static void CheckMalformedTextAndRefusalBounds()
    {
        const StudioCSharpHlsValidationMode mode = StudioCSharpHlsValidationMode.Prototype;
        byte[] session = Session(mode);
        byte[] result = Result(mode);
        StudioRunPolicyRequestPins pins = new(Request, Snapshot, Image, Source, Profile, Sha(session));
        StudioCSharpHlsRunPolicySession expected = CSharpHlsRunPolicyReader.ReadSession(session, "Prototype");

        foreach (byte[] malformed in new[]
        {
            InvalidUtf8(session, Profile, [0xC0, 0xAF]), // overlong encoding
            InvalidUtf8(session, "semanticProfile", [0xED, 0xA0, 0x80]), // UTF-8 surrogate
            Mutate(session, Profile, @"\uD800"),
            Mutate(session, "semanticProfile", @"\uDC00"),
            Mutate(session, Profile, @"\uD800\u0041"),
            AppendMember(Mutate(session, "\"requestedMode\":\"Prototype\"", "\"requestedMode\":\"Engineering\""),
                "\"nested\":" + new string('[', 9) + "0" + new string(']', 9)),
            AppendMember(session, "\"run\\u0049d\":\"duplicate\"")
        })
        {
            Check(!CSharpHlsRunPolicyReader.TryReadSession(malformed, "Prototype", out var read, out var refusal) &&
                  read is null && refusal == StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope,
                "malformed session returns invalid-envelope refusal");
            ExpectInvalidData(() => CSharpHlsRunPolicyReader.ReadSession(malformed, "Prototype"));
            Refuse(malformed, result, mode, pins with { SessionBytesSha256 = Sha(malformed) },
                StudioRunPolicyPairRefusal.SessionRefused);
        }

        foreach (byte[] malformed in new[]
        {
            InvalidUtf8(result, "compile-inputs", [0xF4, 0x90, 0x80, 0x80]), // out of Unicode range
            InvalidUtf8(result, "semanticProfile", [0x80]), // stray continuation
            Mutate(result, "compile-inputs", @"\uDC00"),
            Mutate(result, "outcome", @"\uD800"),
            Mutate(result, "compile-inputs", @"\uD800\u0041"),
            AppendMember(Mutate(result, "\"effectiveMode\":\"Prototype\"", "\"effectiveMode\":\"Engineering\""),
                "\"nested\":" + new string('[', 9) + "0" + new string(']', 9)),
            AppendMember(result, "\"run\\u0049d\":\"duplicate\""),
            AppendMember(Mutate(result, "\"effectiveMode\":\"Prototype\"", "\"effectiveMode\":\"Engineering\""),
                "\"unknown\":\"\\uD800\"")
        })
        {
            Check(!CSharpHlsRunPolicyReader.TryReadResult(malformed, expected, out var read, out var refusal) &&
                  read is null && refusal == StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope,
                "malformed result returns invalid-envelope refusal");
            ExpectInvalidData(() => CSharpHlsRunPolicyReader.ReadResult(malformed, expected));
            Refuse(session, malformed, mode, pins, StudioRunPolicyPairRefusal.ResultRefused);
        }

        // Direct result readers also enforce the existing snapshot digest grammar,
        // even when a caller constructs the expected session rather than reading it.
        byte[] badDigest = Mutate(result, Snapshot, Snapshot.ToUpperInvariant());
        var badExpected = expected with { SnapshotSha256 = Snapshot.ToUpperInvariant() };
        Check(!CSharpHlsRunPolicyReader.TryReadResult(badDigest, badExpected, out var invalid, out var invalidRefusal) &&
              invalid is null && invalidRefusal == StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope,
            "result cannot echo a malformed caller-supplied snapshot digest");

        byte[] validUnicode = Mutate(result, "compile-inputs", @"check-\uD83D\uDE00-\uFFFD");
        Check(CSharpHlsRunPolicyCompatibility.TryReadRequestBoundPair(session, validUnicode, mode, pins,
                  out var pair, out var pairRefusal) && pairRefusal is null &&
              pair!.Checks.Single().Id == "check-\U0001F600-\uFFFD" &&
              pair.ResultBytesSha256 == Sha(validUnicode),
            "valid supplementary scalar and actual replacement character are not malformed text");
        Check(!CSharpHlsRunPolicyReader.TryReadResult(Result(mode, effective: "Engineering"), expected,
                  out _, out var mismatch) && mismatch == StudioCSharpHlsRunPolicyRefusal.EffectiveModeMismatch,
            "well-formed mode mismatch retains existing typed refusal");
    }

    private static byte[] Mutate(byte[] bytes, string marker, string replacement)
    {
        string text = Encoding.UTF8.GetString(bytes);
        Check(text.Contains(marker, StringComparison.Ordinal), "mutation marker is present");
        return Encoding.UTF8.GetBytes(text.Replace(marker, replacement, StringComparison.Ordinal));
    }

    private static byte[] AppendMember(byte[] bytes, string member)
    {
        string text = Encoding.UTF8.GetString(bytes);
        Check(text.EndsWith('}'), "fixture is an object");
        return Encoding.UTF8.GetBytes(text[..^1] + "," + member + "}");
    }

    private static byte[] InvalidUtf8(byte[] bytes, string marker, byte[] invalid)
    {
        string text = Encoding.UTF8.GetString(bytes);
        int index = text.IndexOf(marker, StringComparison.Ordinal);
        Check(index >= 0, "invalid UTF-8 mutation marker is present");
        return [.. Encoding.UTF8.GetBytes(text[..index]), .. invalid,
            .. Encoding.UTF8.GetBytes(text[(index + marker.Length)..])];
    }

    private static void ExpectInvalidData(Action read)
    {
        try { read(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("direct reader must refuse malformed input with InvalidDataException");
    }

    private static byte[] Session(StudioCSharpHlsValidationMode mode, string? request = null) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = CSharpHlsRunPolicyReader.Schema,
            runId = "csharp-hls-produce-v1-" + (request ?? Request),
            requestedMode = mode.ToString(), snapshotSha256 = Snapshot,
            producerId = "csharp-hls-produce-v1:" + Image + ":" + Source, semanticProfile = Profile
        });

    private static byte[] Result(StudioCSharpHlsValidationMode mode, string? request = null,
        string? effective = null, string? schema = null, string disposition = "CandidateOnly") =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = schema ?? CSharpHlsRunPolicyReader.Schema,
            runId = "csharp-hls-produce-v1-" + (request ?? Request),
            requestedMode = mode.ToString(), effectiveMode = effective ?? mode.ToString(),
            snapshotSha256 = Snapshot, producerId = "csharp-hls-produce-v1:" + Image + ":" + Source,
            semanticProfile = Profile, disposition,
            checks = new[] { new { id = "compile-inputs", reason = "RequiredInput", outcome = "Refused" } },
            stageResults = new[] { new { id = "rtl", outcome = "NotRun" } }
        });

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Refuse(byte[] session, byte[] result, StudioCSharpHlsValidationMode mode,
        StudioRunPolicyRequestPins? pins, StudioRunPolicyPairRefusal expected) =>
        Check(!CSharpHlsRunPolicyCompatibility.TryReadRequestBoundPair(session, result, mode, pins,
            out StudioRunPolicyPair? pair, out StudioRunPolicyPairRefusal? refusal) &&
            pair is null && refusal == expected, "expected refusal: " + expected);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
