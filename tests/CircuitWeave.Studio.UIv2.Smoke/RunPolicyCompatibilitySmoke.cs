using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Settings;

internal static class RunPolicyCompatibilitySmoke
{
    internal static async Task<int> RunAsync()
    {
        int count = 0;
        void Check(bool condition, string name)
        {
            count++;
            if (!condition) throw new InvalidOperationException("Run-policy compatibility smoke: " + name);
        }
        byte[] sessionBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "csharp-hls-run-policy-v1-session-prototype.json"));
        byte[] resultBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "csharp-hls-run-policy-v1-result-prototype.json"));
        var expected = new StudioCSharpHlsRunPolicySession("policy-smoke-run", "Prototype", new string('a', 64),
            "policy-smoke-producer", "scalar-static-root-v1");
        const StudioCSharpHlsValidationMode prototype = StudioCSharpHlsValidationMode.Prototype;
        Check(CSharpHlsRunPolicyCompatibility.AssessRoute(null) == StudioRunPolicyRouteStatus.LegacyStrictRouteSupported,
            "absence selects the existing strict route, not Qualification");
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(null);
        Check(RunPolicyPresentation.ToCoordinatorMode(UiCSharpHlsModePreference.LegacyStrict) is null &&
              RunPolicyPresentation.ToCoordinatorMode(UiCSharpHlsModePreference.Prototype) == StudioCSharpHlsValidationMode.Prototype &&
              RunPolicyPresentation.ToCoordinatorMode(UiCSharpHlsModePreference.Engineering) == StudioCSharpHlsValidationMode.Engineering &&
              RunPolicyPresentation.ToCoordinatorMode(UiCSharpHlsModePreference.Qualification) == StudioCSharpHlsValidationMode.Qualification &&
              CSharpHlsRunPolicyCompatibility.AssessRoute(
                  RunPolicyPresentation.ToCoordinatorMode(UiCSharpHlsModePreference.Invalid)) ==
                  StudioRunPolicyRouteStatus.InvalidRequestedMode,
            "preference maps explicit modes without fallback; unknown stays invalid");
        Check(RunPolicyPresentation.Modes.SequenceEqual(Enum.GetValues<StudioCSharpHlsValidationMode>()),
            "three validation modes");
        Check(RunPolicyPresentation.ExecutionModels.Select(x => x.ToString()).SequenceEqual(
            new[] { "Combinational", "CycleExact", "FixedLatency", "AutoScheduled", "Pipelined", "Elastic" }),
            "six separate execution models");
        Check(CSharpHlsRunPolicyCompatibility.TryReadPair(sessionBytes, resultBytes, prototype, expected,
            out var pair, out var refusal) && pair is not null && refusal is null, "shared v1 fixture");
        Check(pair!.RequestedMode == prototype && pair.EffectiveMode == prototype &&
            pair.SchemaVersion == CSharpHlsRunPolicyReader.Schema && pair.Disposition == "CandidateOnly", "typed echo, not admission");
        Check(pair.Session == expected && pair.SessionBytesSha256 == Convert.ToHexStringLower(SHA256.HashData(sessionBytes)) &&
            pair.ResultBytesSha256 == Convert.ToHexStringLower(SHA256.HashData(resultBytes)), "observed exact raw hashes");
        Check(pair.Checks.Single().Reason == StudioRunPolicyReason.Provenance &&
            pair.Checks.Single().Outcome == StudioRunPolicyCheckOutcome.Warning &&
            pair.Stages.Single().Outcome == StudioRunPolicyStageOutcome.NotRun, "typed warning and NotRun preserved");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(sessionBytes, resultBytes, prototype,
            expected with { SnapshotSha256 = new string('b', 64) }, out var refusedPair, out refusal) &&
            refusedPair is null && refusal == StudioRunPolicyPairRefusal.SessionIdentityMismatch,
            "matched sidecars cannot replace independently expected snapshot");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(sessionBytes, resultBytes, prototype,
            expected with { RunId = "other" }, out refusedPair, out refusal) &&
            refusedPair is null && refusal == StudioRunPolicyPairRefusal.SessionIdentityMismatch,
            "matched sidecars from another run refused");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(sessionBytes, resultBytes, (StudioCSharpHlsValidationMode)99,
            expected, out refusedPair, out refusal) && refusedPair is null &&
            refusal == StudioRunPolicyPairRefusal.InvalidRequestedMode, "invalid mode refused before parse");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(sessionBytes, resultBytes, StudioCSharpHlsValidationMode.Qualification,
            expected, out refusedPair, out refusal) && refusedPair is null &&
            refusal == StudioRunPolicyPairRefusal.SessionRefused, "P cannot be read as Q");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(new byte[CSharpHlsRunPolicyReader.MaximumBytes + 1], resultBytes,
            prototype, expected, out refusedPair, out refusal) && refusedPair is null &&
            refusal == StudioRunPolicyPairRefusal.SessionRefused, "existing bounded reader limit retained");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(sessionBytes, [], prototype, expected,
            out refusedPair, out refusal) && refusedPair is null && refusal == StudioRunPolicyPairRefusal.ResultRefused,
            "missing result cannot become a legacy fallback");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(sessionBytes,
            new byte[CSharpHlsRunPolicyReader.MaximumBytes + 1], prototype, expected, out refusedPair, out refusal) &&
            refusedPair is null && refusal == StudioRunPolicyPairRefusal.ResultRefused, "result size bound retained");
        byte[] Mutate(byte[] bytes, Action<JsonObject> edit)
        {
            JsonObject obj = JsonNode.Parse(bytes)!.AsObject();
            edit(obj);
            return Encoding.UTF8.GetBytes(obj.ToJsonString());
        }
        void RefuseResult(string name, Action<JsonObject> mutate)
        {
            Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(sessionBytes, Mutate(resultBytes, mutate), prototype,
                expected, out var rejected, out var why) && rejected is null &&
                why == StudioRunPolicyPairRefusal.ResultRefused, name);
        }
        RefuseResult("unknown mandatory version", r => r["schemaVersion"] = "v999");
        RefuseResult("unknown mandatory field", r => r["executionModel"] = "Combinational");
        RefuseResult("effective mode substitution", r => r["effectiveMode"] = "Engineering");
        RefuseResult("result from another snapshot", r => r["snapshotSha256"] = new string('b', 64));
        RefuseResult("result from another producer", r => r["producerId"] = "other");
        RefuseResult("promotion", r => r["disposition"] = "Verified");
        RefuseResult("integrity warning", r => r["checks"] = JsonNode.Parse("""[{"id":"digest","reason":"Integrity","outcome":"Warning"}]"""));
        RefuseResult("unknown reason", r => r["checks"] = JsonNode.Parse("""[{"id":"digest","reason":"5","outcome":"Passed"}]"""));
        RefuseResult("unknown stage state", r => r["stageResults"] = JsonNode.Parse("""[{"id":"rtl","outcome":"Unknown"}]"""));
        RefuseResult("duplicate stage", r => r["stageResults"] = JsonNode.Parse("""[{"id":"rtl","outcome":"NotRun"},{"id":"rtl","outcome":"Passed"}]"""));
        RefuseResult("oversized string", r => r["checks"] = new JsonArray(new JsonObject
        { ["id"] = new string('x', 257), ["reason"] = "Semantic", ["outcome"] = "Passed" }));
        RefuseResult("oversized row count", r => r["stageResults"] = new JsonArray(
            Enumerable.Range(0, 129).Select(i => (JsonNode)new JsonObject
            { ["id"] = "stage-" + i, ["outcome"] = "NotRun" }).ToArray()));
        foreach (var mode in new[] { StudioCSharpHlsValidationMode.Engineering, StudioCSharpHlsValidationMode.Qualification })
        {
            byte[] alternateSession = Mutate(sessionBytes, s => s["requestedMode"] = mode.ToString());
            byte[] alternateResult = Mutate(resultBytes, r =>
            {
                r["requestedMode"] = mode.ToString();
                r["effectiveMode"] = mode.ToString();
                r["checks"] = JsonNode.Parse("""[{"id":"input","reason":"RequiredInput","outcome":"Refused"}]""");
            });
            Check(CSharpHlsRunPolicyCompatibility.TryReadPair(alternateSession, alternateResult, mode,
                expected with { RequestedMode = mode.ToString() }, out var alternate, out _) &&
                alternate!.EffectiveMode == mode && alternate.Disposition == "CandidateOnly" &&
                alternate.Checks.Single().Outcome == StudioRunPolicyCheckOutcome.Refused,
                "reader preserves " + mode + " refusal without promoting disposition");
            if (mode == StudioCSharpHlsValidationMode.Qualification)
            {
                Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(alternateSession,
                    Mutate(alternateResult, r => r["checks"] = JsonNode.Parse("""[{"id":"origin","reason":"Provenance","outcome":"Warning"}]""")),
                    mode, expected with { RequestedMode = mode.ToString() }, out _, out _), "Q warning refused");
            }
        }

        string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        byte[] engineeringSessionBytes = File.ReadAllBytes(Path.Combine(fixtureRoot,
            "csharp-hls-run-policy-v1-session-engineering.json"));
        byte[] engineeringResultBytes = File.ReadAllBytes(Path.Combine(fixtureRoot,
            "csharp-hls-run-policy-v1-result-engineering.json"));
        byte[] qualificationSessionBytes = File.ReadAllBytes(Path.Combine(fixtureRoot,
            "csharp-hls-run-policy-v1-session-qualification.json"));
        byte[] qualificationResultBytes = File.ReadAllBytes(Path.Combine(fixtureRoot,
            "csharp-hls-run-policy-v1-result-qualification.json"));
        Check(Convert.ToHexStringLower(SHA256.HashData(engineeringSessionBytes)) ==
              "ff10abccc6d3d21cacd507382fb77fc22d99a4331808a0bac49d92dc62942998" &&
              Convert.ToHexStringLower(SHA256.HashData(engineeringResultBytes)) ==
              "babbb5775403d4f1cd9b37ae3e0b4c0f9305d6cb243fc9b0e644e30f27c4015c",
            "shared Engineering Core/HB/Studio fixture bytes are exact");
        Check(Convert.ToHexStringLower(SHA256.HashData(qualificationSessionBytes)) ==
              "9ee59db3305d6640c89e4e4ec75f48337bd3a5fb95fbe719e13bc0e32f7cc9ec" &&
              Convert.ToHexStringLower(SHA256.HashData(qualificationResultBytes)) ==
              "c7805a69ad3a3b2dd3511ed420628467ecb3e03198c83d3225e37e8dff063a0e",
            "shared Qualification Core/HB/Studio fixture bytes are exact");
        var engineeringExpected = new StudioCSharpHlsRunPolicySession("policy-smoke-engineering", "Engineering",
            new string('b', 64), "policy-smoke-producer-engineering", "scalar-static-root-v1");
        Check(CSharpHlsRunPolicyCompatibility.TryReadPair(engineeringSessionBytes, engineeringResultBytes,
                StudioCSharpHlsValidationMode.Engineering, engineeringExpected, out var engineeringPair, out _) &&
              engineeringPair!.RequestedMode == StudioCSharpHlsValidationMode.Engineering &&
              engineeringPair.EffectiveMode == StudioCSharpHlsValidationMode.Engineering &&
              engineeringPair.Disposition == "CandidateOnly" &&
              engineeringPair.Checks.Single().Reason == StudioRunPolicyReason.Provenance &&
              engineeringPair.Checks.Single().Outcome == StudioRunPolicyCheckOutcome.Warning,
            "shared Engineering warning remains CandidateOnly with exact requested/effective echo");
        var qualificationExpected = new StudioCSharpHlsRunPolicySession("policy-smoke-qualification", "Qualification",
            new string('c', 64), "policy-smoke-producer-qualification", "scalar-static-root-v1");
        Check(CSharpHlsRunPolicyCompatibility.TryReadPair(qualificationSessionBytes, qualificationResultBytes,
                StudioCSharpHlsValidationMode.Qualification, qualificationExpected, out var qualificationPair, out _) &&
              qualificationPair!.RequestedMode == StudioCSharpHlsValidationMode.Qualification &&
              qualificationPair.EffectiveMode == StudioCSharpHlsValidationMode.Qualification &&
              qualificationPair.Disposition == "CandidateOnly" &&
              qualificationPair.Checks.Single().Outcome == StudioRunPolicyCheckOutcome.Refused,
            "shared Qualification refusal remains CandidateOnly with exact requested/effective echo");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(qualificationSessionBytes,
                Mutate(qualificationResultBytes, r => r["checks"] = JsonNode.Parse(
                    """[{"id":"qualification-basis","reason":"Qualification","outcome":"Warning"}]""")),
                StudioCSharpHlsValidationMode.Qualification, qualificationExpected, out refusedPair, out _) &&
              refusedPair is null,
            "Qualification warning mutation is refused");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(qualificationSessionBytes,
                Mutate(qualificationResultBytes, r => r["disposition"] = "Verified"),
                StudioCSharpHlsValidationMode.Qualification, qualificationExpected, out refusedPair, out _) &&
              refusedPair is null,
            "Qualification result cannot promote CandidateOnly disposition");
        Check(!CSharpHlsRunPolicyCompatibility.TryReadPair(engineeringSessionBytes, engineeringResultBytes,
                StudioCSharpHlsValidationMode.Qualification, engineeringExpected, out refusedPair, out _) &&
              refusedPair is null,
            "Engineering pair cannot be read as Qualification");

        // Exercise the real UI coordinator entry points. Invalid/null profiles and
        // callbacks deliberately fail if a new-mode request ever reaches legacy.
        int approvals = 0;
        async Task AssertRefused(Func<Task> action, StudioRunPolicyRouteStatus status, string name)
        {
            bool refused = false;
            try { await action(); }
            catch (StudioRunPolicyRouteRefusedException ex) { refused = ex.Status == status; }
            Check(refused && approvals == 0, name);
        }
        foreach (var mode in RunPolicyPresentation.Modes.Append((StudioCSharpHlsValidationMode)99))
        {
            var status = Enum.IsDefined(mode) ? StudioRunPolicyRouteStatus.PolicyPublicationUnavailable :
                StudioRunPolicyRouteStatus.InvalidRequestedMode;
            Check(CSharpHlsRunPolicyCompatibility.AssessRoute(mode) == status, "typed launch assessment " + mode);
            bool directRouteRefused = false;
            try { CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(mode); }
            catch (StudioRunPolicyRouteRefusedException ex) { directRouteRefused = ex.Status == status; }
            Check(directRouteRefused, "route gate refuses explicitly requested " + mode);
            await AssertRefused(() => CSharpHlsBuildCoordinator.RunApprovedAsync(null!, null!, default,
                _ => { approvals++; return Task.FromResult(true); }, CancellationToken.None, requestedMode: mode),
                status, "frozen request route refuses before host " + mode);
            await AssertRefused(() => CSharpHlsBuildCoordinator.RunApprovedFromCaptureAsync(null!, null!, default,
                "", default, _ => { approvals++; return Task.FromResult(true); }, CancellationToken.None, requestedMode: mode),
                status, "capture route refuses before host " + mode);
            await AssertRefused(() => CSharpHlsBuildCoordinator.RunApprovedProjectCaptureAndProduceAsync(null!, null!,
                null!, "", "", "", "", default,
                _ => { approvals++; throw new InvalidOperationException("unexpected capture approval"); },
                _ => { approvals++; return Task.FromResult(true); }, CancellationToken.None, requestedMode: mode),
                status, "project evaluation route refuses before host " + mode);
        }
        Check(RunPolicyPresentation.Modes.All(m => RunPolicyPresentation.Availability(m, UiLanguage.English) == "Blocked · NotRun"),
            "no fake selectable modes");
        Check(RunPolicyPresentation.AcceptedPolicy(UiLanguage.English).Contains("NotEstablished", StringComparison.Ordinal) &&
            !RunPolicyPresentation.CompactAcceptedPolicy(UiLanguage.English).Contains("Qualification", StringComparison.Ordinal),
            "no mode inferred from accepted receipt or local preference");
        Check(RunPolicyPresentation.ExecutionVocabulary(UiLanguage.Russian).Contains("не перечень доступных", StringComparison.Ordinal) &&
            RunPolicyPresentation.AcceptedExecution(UiLanguage.English).Contains("not resolved", StringComparison.Ordinal),
            "execution vocabulary is not capability or inferred model");
        return count;
    }
}
