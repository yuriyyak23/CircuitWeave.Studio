using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.Integration;
using System.Threading.Tasks;

internal static class ShellModePreferenceGrammarSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("SHELL mode preference smoke: " + name);
            checks++;
        }

        static string Settings(int version, string extra = "") =>
            "{\"Version\":" + version +
            ",\"Language\":\"English\",\"Theme\":\"System\",\"Density\":\"Balanced\"," +
            "\"ReducedMotion\":true,\"Recent\":[]" + extra + "}";

        static string Mode(string jsonValue) => ",\"CSharpHlsRequestedMode\":" + jsonValue;
        static UiCSharpHlsModePreference Parse(int version, string extra = "") =>
            UiPreferenceStore.Parse(Settings(version, extra)).CSharpHlsRequestedMode;

        Check(Parse(1) == UiCSharpHlsModePreference.LegacyStrict, "v1 omission");
        Check(Parse(2) == UiCSharpHlsModePreference.Invalid, "v2 omission");
        foreach (var (canonical, expected) in new[]
        {
            ("LegacyStrict", UiCSharpHlsModePreference.LegacyStrict),
            ("Prototype", UiCSharpHlsModePreference.Prototype),
            ("Engineering", UiCSharpHlsModePreference.Engineering),
            ("Qualification", UiCSharpHlsModePreference.Qualification),
            ("Invalid", UiCSharpHlsModePreference.Invalid)
        })
        {
            Check(Parse(2, Mode(JsonSerializer.Serialize(canonical))) == expected,
                "v2 canonical " + canonical);
            Check(Parse(1, Mode(JsonSerializer.Serialize(canonical))) == UiCSharpHlsModePreference.Invalid,
                "v1 explicit " + canonical);
        }

        foreach (string invalidJsonValue in new[]
        {
            "null", "0", "1", "2", "3", "true", "[]", "{}",
            "\"0\"", "\"1\"", "\"2\"", "\"3\"", "\"4\"", "\"+0\"", "\"-0\"",
            "\"legacystrict\"", "\"PROTOTYPE\"", "\"engineering\"", "\"qualification\"",
            "\" LegacyStrict\"", "\"LegacyStrict \"", "\"Prototype\\t\"",
            "\"LegacyStrict, Prototype\"", "\"\"", "\"Unknown\""
        })
        {
            Check(Parse(2, Mode(invalidJsonValue)) == UiCSharpHlsModePreference.Invalid,
                "v2 refuses " + invalidJsonValue);
            Check(Parse(1, Mode(invalidJsonValue)) == UiCSharpHlsModePreference.Invalid,
                "v1 refuses explicit " + invalidJsonValue);
        }

        Check(Parse(1, ",\"cSharpHlsRequestedMode\":\"Prototype\"") == UiCSharpHlsModePreference.Invalid,
            "v1 wrong-case property is not omission");
        Check(Parse(2, Mode("\"LegacyStrict\"") + ",\"cSharpHlsRequestedMode\":\"Prototype\"") ==
            UiCSharpHlsModePreference.Invalid, "case alias cannot coexist with canonical mode");
        Check(Parse(2, Mode("\"Prototype\"") + Mode("\"LegacyStrict\"")) ==
            UiCSharpHlsModePreference.Invalid, "duplicate mode is ambiguous");
        Check(Parse(2, Mode("\"LegacyStrict\"") + Mode("\"LegacyStrict\"")) ==
            UiCSharpHlsModePreference.Invalid, "duplicate identical mode also refuses");
        Check(Parse(1, ",\"Version\":1") == UiCSharpHlsModePreference.Invalid, "duplicate version");
        Check(Parse(1, ",\"version\":2") == UiCSharpHlsModePreference.Invalid, "version alias");
        Check(Parse(3, Mode("\"LegacyStrict\"")) == UiCSharpHlsModePreference.Invalid, "unknown version");
        Check(UiPreferenceStore.Parse("{bad-json").CSharpHlsRequestedMode ==
            UiCSharpHlsModePreference.Invalid, "malformed JSON");

        var assessmentTime = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
        // Same gate invoked by all three producer handlers before their action delegate.
        foreach (var preference in Enum.GetValues<UiCSharpHlsModePreference>()
            .Append((UiCSharpHlsModePreference)999))
        {
            var frozenMode = RunPolicyPresentation.ToCoordinatorMode(preference);
            var route = RunPolicyPresentation.AssessImportProducer(frozenMode, assessmentTime);
            bool strict = preference == UiCSharpHlsModePreference.LegacyStrict;
            Check(RunPolicyPresentation.CanStartImportProducer(route) == strict,
                "producer button gate " + preference);
            foreach (UiLanguage language in new[] { UiLanguage.English, UiLanguage.Russian })
            foreach (string actionName in new[] { "Core request", "Core project", "staged ADD" })
            {
                int entered = 0, refused = 0;
                string? reason = null;
                RunPolicyPresentation.RunImportProducerActionAsync(route,
                    () => { entered++; return Task.CompletedTask; },
                    message => { refused++; reason = message; }, language).GetAwaiter().GetResult();
                Check(entered == (strict ? 1 : 0) && refused == (strict ? 0 : 1),
                    "producer action gate " + preference + " " + language + " " + actionName);
                Check(strict ? reason is null : reason ==
                    RunPolicyPresentation.ImportProducerReason(route, language) &&
                    reason!.Contains("fallback", StringComparison.Ordinal),
                    "producer refusal matches displayed reason " + preference + " " + language + " " + actionName);
            }
        }
        var frozenInvalid = RunPolicyPresentation.AssessImportProducer(RunPolicyPresentation.ToCoordinatorMode(Parse(2)), assessmentTime);
        var nextPreference = Parse(2, Mode("\"LegacyStrict\""));
        Check(!RunPolicyPresentation.CanStartImportProducer(frozenInvalid) &&
            RunPolicyPresentation.CanStartImportProducer(
                RunPolicyPresentation.AssessImportProducer(RunPolicyPresentation.ToCoordinatorMode(nextPreference), assessmentTime)),
            "new valid preference does not mutate prior invalid dialog intent");
        Check(RunPolicyPresentation.ImportProducerReason(
            RunPolicyPresentation.AssessImportProducer(StudioCSharpHlsValidationMode.Prototype, assessmentTime), UiLanguage.Russian)
            .Contains("Заблокирован", StringComparison.Ordinal) &&
            RunPolicyPresentation.ImportProducerReason(frozenInvalid, UiLanguage.English)
            .StartsWith("Refused", StringComparison.Ordinal), "blocked and invalid reasons distinguished");
        int unknownEntered = 0;
        RunPolicyPresentation.RunImportProducerActionAsync(null,
            () => { unknownEntered++; return Task.CompletedTask; }, _ => { }, UiLanguage.English).GetAwaiter().GetResult();
        Check(unknownEntered == 0 && !RunPolicyPresentation.CanStartImportProducer(null), "absent assessment fail closed");

        // Omission must be a compile-time error at the nested capture boundary.
        // Null remains an explicit legacy request, not an implicit default.
        var captureModeParameter = typeof(CircuitWeave.Studio.UIv2.Import.CSharpHlsBuildCoordinator)
            .GetMethod(nameof(CircuitWeave.Studio.UIv2.Import.CSharpHlsBuildCoordinator.RunApprovedFromCaptureAsync))!
            .GetParameters().Single(parameter => parameter.Name == "requestedMode");
        Check(!captureModeParameter.IsOptional && !captureModeParameter.HasDefaultValue &&
            captureModeParameter.ParameterType == typeof(StudioCSharpHlsValidationMode?),
            "nested capture requires explicitly supplied nullable requested mode");

        // Deliberately invalid host arguments: no host, approval or process may be reached.
        // For explicit legacy, callback validation is the first non-policy guard.
        bool legacyReachedCallbackValidation = false;
        try
        {
            CircuitWeave.Studio.UIv2.Import.CSharpHlsBuildCoordinator.RunApprovedFromCaptureAsync(
                null!, null!, default, "", default, null!, System.Threading.CancellationToken.None,
                requestedMode: null).GetAwaiter().GetResult();
        }
        catch (ArgumentNullException ex) when (ex.ParamName == "approve")
        {
            legacyReachedCallbackValidation = true;
        }
        Check(legacyReachedCallbackValidation, "explicit legacy capture reaches callback validation without host");

        foreach (var explicitMode in RunPolicyPresentation.Modes.Append((StudioCSharpHlsValidationMode)99))
        {
            bool refusedBeforeCallbackValidation = false;
            try
            {
                CircuitWeave.Studio.UIv2.Import.CSharpHlsBuildCoordinator.RunApprovedFromCaptureAsync(
                    null!, null!, default, "", default, null!, System.Threading.CancellationToken.None,
                    requestedMode: explicitMode).GetAwaiter().GetResult();
            }
            catch (StudioRunPolicyRouteRefusedException ex)
            {
                refusedBeforeCallbackValidation = ex.Status == CSharpHlsRunPolicyCompatibility.AssessRoute(explicitMode);
            }
            Check(refusedBeforeCallbackValidation, "nested capture refuses before callback validation " + explicitMode);
        }

        // Test-only opaque identifiers and pins; production never manufactures these.
        var scope = new StudioRunPolicyCapabilityScope(StudioCSharpHlsValidationMode.Prototype,
            "test-semantic", "test-execution", "test-target", "test-stage", "test-tool", "test-version",
            CSharpHlsRunPolicyReader.Schema, "test-capture", "test-host");
        var pins = new StudioRunPolicyCapabilityPins(new string('a', 64), new string('b', 64),
            new string('c', 64), new string('d', 64), new string('e', 64), new string('f', 64));
        var observation = new StudioRunPolicyPassiveCapability(scope, pins,
            assessmentTime.AddMinutes(-1), assessmentTime.AddMinutes(1));

        void AssessCase(string name, StudioCSharpHlsValidationMode? mode, StudioRunPolicyCapabilityScope? selected,
            StudioRunPolicyCapabilityPins? expectedPins, StudioRunPolicyPassiveCapability? observed,
            StudioRunPolicyRouteStatus routeStatus, StudioRunPolicyCapabilityDiagnostic diagnostic)
        {
            var assessment = RunPolicyPresentation.AssessImportProducer(mode, assessmentTime, selected, expectedPins, observed);
            Check(assessment.RouteStatus == routeStatus && assessment.Diagnostic == diagnostic, name + " typed result");
            bool legacy = routeStatus == StudioRunPolicyRouteStatus.LegacyStrictRouteSupported;
            Check(RunPolicyPresentation.CanStartImportProducer(assessment) == legacy, name + " eligibility");
            foreach (UiLanguage lang in new[] { UiLanguage.English, UiLanguage.Russian })
            {
                string display = RunPolicyPresentation.ImportProducerReason(assessment, lang);
                Check(display.Contains(diagnostic + ":", StringComparison.Ordinal) &&
                    display.Contains(RunPolicyPresentation.CapabilityDiagnosticReason(diagnostic, lang), StringComparison.Ordinal),
                    name + " typed localized reason " + lang);
                int entered = 0, refused = 0;
                RunPolicyPresentation.RunImportProducerActionAsync(assessment,
                    () => { entered++; return Task.CompletedTask; },
                    reason => { if (reason == display) refused++; }, lang).GetAwaiter().GetResult();
                Check(entered == (legacy ? 1 : 0) && refused == (legacy ? 0 : 1), name + " action " + lang);
            }
        }

        const StudioRunPolicyRouteStatus blocked = StudioRunPolicyRouteStatus.PolicyPublicationUnavailable;
        const StudioRunPolicyRouteStatus invalid = StudioRunPolicyRouteStatus.InvalidRequestedMode;
        const StudioCSharpHlsValidationMode prototype = StudioCSharpHlsValidationMode.Prototype;
        AssessCase("legacy", null, null, null, null, StudioRunPolicyRouteStatus.LegacyStrictRouteSupported,
            StudioRunPolicyCapabilityDiagnostic.LegacyRouteOnly);
        AssessCase("legacy with scope", null, scope, null, null, invalid, StudioRunPolicyCapabilityDiagnostic.InvalidRequestedMode);
        AssessCase("legacy with pins", null, null, pins, null, invalid, StudioRunPolicyCapabilityDiagnostic.InvalidRequestedMode);
        AssessCase("legacy with observation", null, null, null, observation, invalid, StudioRunPolicyCapabilityDiagnostic.InvalidRequestedMode);
        AssessCase("invalid mode", (StudioCSharpHlsValidationMode)999, scope, pins, observation,
            invalid, StudioRunPolicyCapabilityDiagnostic.InvalidRequestedMode);
        AssessCase("no selected scope", prototype, null, pins, observation, blocked, StudioRunPolicyCapabilityDiagnostic.ScopeNotSelected);
        AssessCase("invalid selected scope", prototype, scope with { Target = "" }, pins, observation,
            blocked, StudioRunPolicyCapabilityDiagnostic.InvalidScope);
        AssessCase("wrong scope mode", prototype, scope with { Mode = StudioCSharpHlsValidationMode.Engineering }, pins, observation,
            blocked, StudioRunPolicyCapabilityDiagnostic.InvalidScope);
        AssessCase("unsupported selected schema", prototype, scope with { PolicySchema = "test-unsupported" }, pins, observation,
            blocked, StudioRunPolicyCapabilityDiagnostic.UnsupportedPolicySchema);
        AssessCase("missing expected pins", prototype, scope, null, observation, blocked, StudioRunPolicyCapabilityDiagnostic.ExpectedPinsUnavailable);
        AssessCase("invalid expected pins", prototype, scope, pins with { ToolSha256 = "bad" }, observation,
            blocked, StudioRunPolicyCapabilityDiagnostic.ExpectedPinsUnavailable);
        AssessCase("no observation", prototype, scope, pins, null, blocked, StudioRunPolicyCapabilityDiagnostic.PassiveObservationUnavailable);
        AssessCase("invalid observation", prototype, scope, pins, observation with { Pins = null! },
            blocked, StudioRunPolicyCapabilityDiagnostic.InvalidPassiveObservation);
        AssessCase("unsupported observed schema", prototype, scope, pins, observation with { Scope = scope with { PolicySchema = "test-unsupported" } },
            blocked, StudioRunPolicyCapabilityDiagnostic.UnsupportedPolicySchema);
        AssessCase("scope mismatch", prototype, scope, pins, observation with { Scope = scope with { ToolId = "other" } },
            blocked, StudioRunPolicyCapabilityDiagnostic.ScopeMismatch);
        AssessCase("pins mismatch", prototype, scope, pins, observation with { Pins = pins with { ToolSha256 = new string('0', 64) } },
            blocked, StudioRunPolicyCapabilityDiagnostic.RuntimePinsMismatch);
        AssessCase("expired observation", prototype, scope, pins, observation with { RecheckAfter = assessmentTime },
            blocked, StudioRunPolicyCapabilityDiagnostic.ObservationNotCurrent);
        AssessCase("future observation", prototype, scope, pins, observation with { ObservedAt = assessmentTime.AddSeconds(1) },
            blocked, StudioRunPolicyCapabilityDiagnostic.ObservationNotCurrent);
        foreach (var mode in RunPolicyPresentation.Modes)
        {
            var selected = scope with { Mode = mode };
            AssessCase("exact passive match " + mode, mode, selected, pins, observation with { Scope = selected },
                blocked, StudioRunPolicyCapabilityDiagnostic.PassiveMatchUnapproved);
        }

        foreach (UiLanguage lang in new[] { UiLanguage.English, UiLanguage.Russian })
        {
            var diagnostics = Enum.GetValues<StudioRunPolicyCapabilityDiagnostic>();
            var localized = diagnostics.Select(value => RunPolicyPresentation.CapabilityDiagnosticReason(value, lang)).ToArray();
            Check(localized.All(reason => !string.IsNullOrWhiteSpace(reason)) &&
                localized.Distinct(StringComparer.Ordinal).Count() == diagnostics.Length, "distinct complete diagnostic vocabulary " + lang);
            Check(!localized.Contains(RunPolicyPresentation.CapabilityDiagnosticReason((StudioRunPolicyCapabilityDiagnostic)999, lang)),
                "unknown diagnostic explicitly distinguished " + lang);
        }

        string root = Path.Combine(Path.GetTempPath(), "cw-shell-mode-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string file = Path.Combine(root, "preferences.json");
            File.WriteAllText(file, Settings(1));
            Check(UiPreferenceStore.Load(file).CSharpHlsRequestedMode == UiCSharpHlsModePreference.LegacyStrict,
                "load actual v1 omission");
            foreach (UiCSharpHlsModePreference mode in Enum.GetValues<UiCSharpHlsModePreference>())
            {
                var value = UiUserPreferences.Default with { CSharpHlsRequestedMode = mode };
                Check(UiPreferenceStore.TrySave(value, out _, file), "save " + mode);
                using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(file));
                Check(saved.RootElement.GetProperty("Version").GetInt32() == 2 &&
                    saved.RootElement.GetProperty("CSharpHlsRequestedMode").GetString() == mode.ToString(),
                    "canonical v2 serialization " + mode);
                Check(UiPreferenceStore.Load(file).CSharpHlsRequestedMode == mode, "reopen " + mode);
            }

            var valid = UiUserPreferences.Default with
                { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Engineering };
            Check(UiPreferenceStore.TrySave(valid, out _, file), "save last-good");
            byte[] original = File.ReadAllBytes(file);
            Check(!UiPreferenceStore.TrySave(valid with
                { CSharpHlsRequestedMode = (UiCSharpHlsModePreference)999 }, out _, file) &&
                File.ReadAllBytes(file).SequenceEqual(original), "invalid enum write preserves exact bytes");
            Check(!UiPreferenceStore.TrySave(valid with { Recent = null! }, out _, file) &&
                File.ReadAllBytes(file).SequenceEqual(original), "invalid payload preserves exact bytes");

            string blockedPath = Path.Combine(root, "blocked.json");
            Directory.CreateDirectory(blockedPath);
            Check(!UiPreferenceStore.TrySave(valid, out _, blockedPath) &&
                Directory.Exists(blockedPath) && File.ReadAllBytes(file).SequenceEqual(original),
                "failed replacement does not alter last-good or destination directory");
            Check(!Directory.EnumerateFiles(root, ".uiv2-*.tmp").Any(), "failed write cleans temporary file");

            string link = Path.Combine(root, "linked.json");
            bool created = false;
            try
            {
                File.CreateSymbolicLink(link, file);
                created = true;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or NotSupportedException)
            {
                Console.WriteLine("SKIP SHELL preference symlink read/write: temporary link unavailable.");
            }
            if (created)
            {
                try
                {
                    Check(UiPreferenceStore.Load(link).CSharpHlsRequestedMode ==
                        UiCSharpHlsModePreference.Invalid, "linked settings read refuses");
                    Check(!UiPreferenceStore.TrySave(UiUserPreferences.Default, out _, link) &&
                        File.ReadAllBytes(file).SequenceEqual(original) &&
                        File.ResolveLinkTarget(link, false) is not null,
                        "linked settings write refuses without changing target or link");
                }
                finally { File.Delete(link); }
            }

            File.WriteAllText(file, Settings(2, Mode("\"0\"")));
            Check(UiPreferenceStore.Load(file).CSharpHlsRequestedMode == UiCSharpHlsModePreference.Invalid,
                "numeric string on disk does not downgrade on restart");
            var refused = UiPreferenceStore.Load(file);
            Check(UiPreferenceStore.TrySave(refused, out _, file) &&
                UiPreferenceStore.Load(file).CSharpHlsRequestedMode == UiCSharpHlsModePreference.Invalid,
                "persisted refusal stays Invalid after restart");
        }
        finally { Directory.Delete(root, recursive: true); }
        return checks;
    }
}
