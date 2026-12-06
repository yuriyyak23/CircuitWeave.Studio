using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;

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
        var expected = new StudioCSharpHlsRunPolicySession("run-1", "Prototype", new string('a', 64),
            "core-dev", "pure-scalar-v1");
        const StudioCSharpHlsValidationMode prototype = StudioCSharpHlsValidationMode.Prototype;
        Check(CSharpHlsRunPolicyCompatibility.AssessRoute(null) == StudioRunPolicyRouteStatus.LegacyStrictRouteSupported,
            "absence selects the existing strict route, not Qualification");
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(null);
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
