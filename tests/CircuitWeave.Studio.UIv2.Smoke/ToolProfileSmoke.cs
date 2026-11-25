using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Tooling;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Waveforms;

// Pure TEST-ONLY fixtures; no EDA, process runner or host approval is constructed.
internal static class ToolProfileSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string name)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("UXV2-TOOLS smoke: " + name);
        }

        const string executable = "C:\\test-only\\graphviz\\dot.exe";
        const string report = "C:\\test-only\\installation-report.json";
        const string sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string wrong = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var missing = new ExternalToolStartupSettings(executable, report,
            null, [], "Local profile not found.", false, "", [], null);
        var empty = PassiveToolProfile.FromSettings(missing, profileFileExists: false);
        Check(empty.Readiness == ToolReadiness.NotFound && empty.Pins.Count == 0 &&
            !empty.CanApproveOrRun && empty.Approval == "NotRun",
            "no-profile startup is NotFound and cannot authorize a process");

        var pin = new ExternalToolProfileEntry("graphviz", "1.0", executable, sha);
        var profile = new ExternalToolProfile(report, [pin], GraphvizRuntime:
            new GraphvizRuntimeProfile("C:\\test-only\\graphviz\\plugins",
                new Dictionary<string, string>(), sha));
        var settings = new ExternalToolStartupSettings("C:\\test-only\\external-tools.local.json",
            report, profile, [], null, false, "", [], null);
        var configured = PassiveToolProfile.FromSettings(settings, profileFileExists: true);
        Check(!GraphvizActionPolicy.CanRun(configured, loading: false,
                currentWorkspace: true, running: false),
            "Graphviz action stays disabled until the executable SHA is explicitly inspected");

        const string nextpnrSuite = "C:\\test-only\\oss-cad-suite";
        var nextpnrPin = new ExternalToolProfileEntry("nextpnr-ice40", "bundle-fixture",
            Path.Combine(nextpnrSuite, "bin", "nextpnr-ice40.exe"), sha);
        Dictionary<string, string> nextpnrRuntimeFiles = NextpnrIce40RuntimeSnapshot.RequiredFileKeys
            .ToDictionary(key => key, _ => sha, StringComparer.Ordinal);
        var nextpnrRuntime = new NextpnrIce40RuntimeProfile(nextpnrSuite, nextpnrRuntimeFiles, sha,
            Path.Combine(nextpnrSuite, "lib", "python3.11"), wrong, 10535, 250381978);
        Dictionary<string, string> nextpnrTargetFiles = new(StringComparer.Ordinal)
        {
            [NextpnrIce40TargetDataSnapshot.ChipDatabaseFile] = sha,
            [NextpnrIce40TargetDataSnapshot.TimingFile] = wrong
        };
        string nextpnrTargetIdentity = NextpnrIce40TargetDataSnapshot.ComputeIdentity(nextpnrTargetFiles);
        var nextpnrTargetData = new NextpnrIce40TargetDataProfile(
            Path.Combine(nextpnrSuite, "share", "icebox"), nextpnrTargetFiles, nextpnrTargetIdentity);
        var nextpnrProfile = new ExternalToolProfile(report, [nextpnrPin],
            NextpnrIce40Runtime: nextpnrRuntime, NextpnrIce40TargetData: nextpnrTargetData);
        ToolProfileSnapshot nextpnrSnapshot = PassiveToolProfile.FromSettings(settings with
        {
            Profile = nextpnrProfile,
            NextpnrRuntimeInventoryDeferred = true
        }, profileFileExists: true);
        ToolProfileRow nextpnrRow = nextpnrSnapshot.Pins.Single();
        Check(nextpnrRow.RuntimeDirectory == nextpnrSuite && nextpnrRow.RuntimeIdentity == sha &&
            nextpnrRow.RuntimePins.Count == 50 &&
            nextpnrRow.EmbeddedRuntimeSummary is { } pythonSummary &&
            nextpnrRow.TargetDataIdentity == nextpnrTargetIdentity &&
            nextpnrRow.TargetDataIdentity != nextpnrRow.RuntimeIdentity &&
            nextpnrRow.TargetDataPins?.Count == 2 &&
            nextpnrRow.TargetDataPins.Any(x => x.Key == NextpnrIce40TargetDataSnapshot.ChipDatabaseFile) &&
            nextpnrRow.TargetDataPins.Any(x => x.Key == NextpnrIce40TargetDataSnapshot.TimingFile) &&
            pythonSummary.Contains("10535 files", StringComparison.Ordinal) &&
            pythonSummary.Contains("250381978 bytes", StringComparison.Ordinal) &&
            pythonSummary.Contains(wrong, StringComparison.Ordinal),
            "Tool Center exposes separate nextpnr runtime, Python and HX8K target-data identities without merging their pins");
        Check(nextpnrSnapshot.Readiness == ToolReadiness.Configured &&
            nextpnrSnapshot.Guidance.Contains("Full nextpnr runtime inventory", StringComparison.Ordinal) &&
            nextpnrSnapshot.Guidance.Contains("revalidated before its explicit --version action", StringComparison.Ordinal),
            "deferred nextpnr runtime is disclosed as unverified and rechecked before the explicit action");
        Check(NextpnrVersionActionPolicy.CanRun(nextpnrSnapshot, busy: false, actionAvailable: true) &&
            !NextpnrVersionActionPolicy.CanRun(nextpnrSnapshot, busy: true, actionAvailable: true) &&
            !NextpnrVersionActionPolicy.CanRun(nextpnrSnapshot, busy: false, actionAvailable: false) &&
            !NextpnrVersionActionPolicy.CanRun(PassiveToolProfile.MarkStale(nextpnrSnapshot), false, true),
            "nextpnr identity action requires an idle current configured profile and callback");
        ToolProfileRow nextpnrWithoutData = PassiveToolProfile.FromSettings(
            settings with
            {
                Profile = new ExternalToolProfile(report, [nextpnrPin], NextpnrIce40Runtime: nextpnrRuntime)
            }, profileFileExists: true).Pins.Single();
        Check(nextpnrWithoutData.TargetDataIdentity is null && nextpnrWithoutData.TargetDataPins is null,
            "Tool Center does not fabricate HX8K target-data pins when the profile omits them");
        ToolProfileSnapshot nextpnrWithoutRuntime = PassiveToolProfile.FromSettings(settings with
        {
            Profile = new ExternalToolProfile(report, [nextpnrPin])
        }, profileFileExists: true);
        Check(!NextpnrVersionActionPolicy.CanRun(nextpnrWithoutRuntime, false, true) &&
            !NextpnrVersionActionPolicy.CanRun(nextpnrSnapshot with
            {
                Readiness = ToolReadiness.Blocked,
                Pins = nextpnrSnapshot.Pins.Select(row => row with { Readiness = ToolReadiness.Blocked }).ToArray()
            }, false, true),
            "nextpnr identity action stays disabled without runtime closure or a runnable pin");
        var wrongObservation = new DeclaredExecutableObservation(executable, 120, wrong, true);
        var blocked = PassiveToolProfile.RecordInspection(configured, "graphviz", wrongObservation);
        Check(blocked.Pins.Single().Readiness == ToolReadiness.Blocked &&
            blocked.Pins.Single().ReasonCode == "TOOL_SHA_OR_PE_MISMATCH" &&
            !blocked.CanApproveOrRun && !GraphvizActionPolicy.CanRun(blocked, false, true, false),
            "wrong executable hash is Blocked and cannot enable Graphviz");

        var matchingObservation = new DeclaredExecutableObservation(executable, 120, sha, true);
        var inspected = PassiveToolProfile.RecordInspection(configured, "graphviz", matchingObservation);
        Check(GraphvizActionPolicy.CanRun(inspected, false, true, false) &&
            !GraphvizActionPolicy.CanRun(inspected, loading: true, currentWorkspace: true, running: false) &&
            !GraphvizActionPolicy.CanRun(inspected, loading: false, currentWorkspace: false, running: false) &&
            !GraphvizActionPolicy.CanRun(inspected, loading: false, currentWorkspace: true, running: true),
            "Graphviz action requires a current workspace, inspected pin, completed profile load, and idle host");
        string? identity = GraphvizActionPolicy.ProfileIdentity(inspected);
        var replacedGraphvizPin = profile with { Tools = [pin with { ExecutableSha256 = wrong }] };
        var changedIdentity = PassiveToolProfile.FromSettings(
            settings with { Profile = replacedGraphvizPin }, profileFileExists: true);
        Check(identity is { Length: 64 } &&
            GraphvizActionPolicy.ProfileIdentity(changedIdentity) != identity &&
            GraphvizActionPolicy.ProfileIdentity(PassiveToolProfile.MarkStale(inspected)) is null,
            "Graphviz candidate identity changes with exact profile pins and clears when stale");

        const string gtkExecutable = "C:\\test-only\\gtkwave\\bin\\gtkwave.exe";
        var gtkPin = new ExternalToolProfileEntry("gtkwave", "3.3.118", gtkExecutable, sha);
        var gtkRuntime = new GtkWaveRuntimeProfile("C:\\test-only\\gtkwave\\bin",
            new Dictionary<string, string> { ["gtkwave.exe"] = sha }, wrong);
        var gtkProfile = new ExternalToolProfile(report, [gtkPin], GtkWaveRuntime: gtkRuntime);
        var gtkSettings = settings with { Profile = gtkProfile };
        var gtkConfigured = PassiveToolProfile.FromSettings(gtkSettings, profileFileExists: true);
        Check(!GtkWaveActionPolicy.CanPrepare(gtkConfigured, false, true, false),
            "GTKWave preview stays disabled until its exact executable pin is inspected");
        var gtkWrong = PassiveToolProfile.RecordInspection(gtkConfigured, "gtkwave",
            new DeclaredExecutableObservation(gtkExecutable, 120, wrong, true));
        Check(gtkWrong.Pins.Single().Readiness == ToolReadiness.Blocked &&
            !GtkWaveActionPolicy.CanPrepare(gtkWrong, false, true, false),
            "GTKWave wrong SHA remains blocked from preview and launch");
        var gtkInspected = PassiveToolProfile.RecordInspection(gtkConfigured, "gtkwave",
            new DeclaredExecutableObservation(gtkExecutable, 120, sha, true));
        string? gtkIdentity = GtkWaveActionPolicy.ProfileIdentity(gtkInspected);
        Check(GtkWaveActionPolicy.CanPrepare(gtkInspected, false, true, false) &&
            !GtkWaveActionPolicy.CanPrepare(gtkInspected, true, true, false) &&
            !GtkWaveActionPolicy.CanPrepare(gtkInspected, false, false, false) &&
            !GtkWaveActionPolicy.CanPrepare(gtkInspected, false, true, true) &&
            gtkIdentity is { Length: 64 } &&
            GtkWaveActionPolicy.ProfileIdentity(PassiveToolProfile.MarkStale(gtkInspected)) is null,
            "GTKWave preparation requires current inspected pin, loaded profile and idle current publication");
        var stale = PassiveToolProfile.MarkStale(configured);
        var ignored = PassiveToolProfile.RecordInspection(stale, "graphviz", matchingObservation);
        Check(ignored.Readiness == ToolReadiness.Stale &&
            ignored.Pins.Single().Readiness == ToolReadiness.Stale &&
            ignored.Approval == "NotRun" && !ignored.CanApproveOrRun &&
            !GraphvizActionPolicy.CanRun(ignored, false, true, false),
            "cancelled/superseded inspection never grants approval");
        var selection = new ToolProfileDetailsSelection(settings, "graphviz");
        var manyPins = configured.Pins.Single() with
        {
            RuntimePins = Enumerable.Range(0, 33)
                .Select(index => new KeyValuePair<string, string>($"pin-{index}", sha)).ToArray()
        };
        Check(ToolProfileDetailsSelection.RuntimePage(manyPins, 1).Count == 16 &&
            ToolProfileDetailsSelection.RuntimePage(manyPins, int.MaxValue).Single().Key == "pin-32",
            "runtime declarations are accessible beyond the first page within fixed page bounds");

        var replaced = PassiveToolProfile.FromSettings(settings with { }, profileFileExists: true);
        Check(ReferenceEquals(selection.Resolve(configured), configured.Pins.Single()) &&
            selection.Resolve(stale) is null && selection.Resolve(replaced) is null,
            "details cannot follow the same tool ID across stale or replaced profile captures");
        var secondSettings = settings with
        {
            ProfilePath = "C:\\test-only\\other\\external-tools.local.json"
        };
        var second = PassiveToolProfile.FromSettings(secondSettings, profileFileExists: true);
        Check(ReferenceEquals(configured.CurrentSettings, settings) &&
            ReferenceEquals(second.CurrentSettings, secondSettings) &&
            stale.CurrentSettings is null && ToolProfileSnapshot.NotLoaded.CurrentSettings is null,
            "passive setup inventory follows the current Tool Center capture only");

        string root = Path.Combine(Path.GetTempPath(), "cw-profile-hint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
        string profileDirectory = Path.Combine(root, "profiles", "nextpnr");
        Directory.CreateDirectory(profileDirectory);
        string profilePath = Path.Combine(profileDirectory, "external-tools.local.json");
            UiUserPreferences? cancelled = UiPreferenceStore.StagePickedPath(
                UiUserPreferences.Default, "profile", null, isCurrent: true);
            UiUserPreferences? rejected = UiPreferenceStore.StagePickedPath(
                UiUserPreferences.Default, "profile", Path.Combine(root, "other.json"), isCurrent: true);
            UiUserPreferences? selectedProfile = UiPreferenceStore.StagePickedPath(
                UiUserPreferences.Default, "profile", profilePath, isCurrent: true);
            var setupDraft = UiUserPreferences.Default with
            {
                Language = UiLanguage.Russian,
                Theme = UiThemeChoice.Dark,
                Density = VisualDensity.Compact,
                ReducedMotion = false,
                ProfilePath = Path.Combine(root, "previous", "external-tools.local.json"),
                Recent = [Path.Combine(root, "project", "studio.project.json")]
            };
            UiUserPreferences reconciled = UiPreferenceStore.ReconcileProfileSelection(
                setupDraft, selectedProfile!);
            Check(ReferenceEquals(SettingsWizardDraftPolicy.SelectDraft(
                    settingsTabAlreadyOpen: true, setupDraft, UiUserPreferences.Default), setupDraft) &&
                ReferenceEquals(SettingsWizardDraftPolicy.SelectDraft(
                    settingsTabAlreadyOpen: false, setupDraft, UiUserPreferences.Default), UiUserPreferences.Default) &&
                ReferenceEquals(SettingsWizardDraftPolicy.SelectDraft(
                    settingsTabAlreadyOpen: true, null, UiUserPreferences.Default), UiUserPreferences.Default),
                "re-entering an open Settings tab resumes its staged draft while a new or closed tab starts from saved preferences");
            Check(reconciled.ProfilePath == profilePath &&
                reconciled.Language == setupDraft.Language && reconciled.Theme == setupDraft.Theme &&
                reconciled.Density == setupDraft.Density &&
                reconciled.ReducedMotion == setupDraft.ReducedMotion &&
                reconciled.Recent.SequenceEqual(setupDraft.Recent),
                "Tool Center profile selection survives a later Finish without discarding other staged Settings values");
            string preferenceFile = Path.Combine(root, "preferences.json");
            bool finishSaved = UiPreferenceStore.TrySave(reconciled, out _, preferenceFile);
            UiUserPreferences finished = UiPreferenceStore.Load(preferenceFile);
            Check(finishSaved && finished.ProfilePath == profilePath &&
                finished.Language == setupDraft.Language && finished.Theme == setupDraft.Theme &&
                finished.Density == setupDraft.Density &&
                finished.ReducedMotion == setupDraft.ReducedMotion &&
                finished.Recent.SequenceEqual(setupDraft.Recent),
                "Settings Finish round-trip preserves the reconciled profile and staged preferences");
            byte[] validPreferenceBytes = File.ReadAllBytes(preferenceFile);
            UiUserPreferences[] invalidEnums =
            [
                finished with { Language = (UiLanguage)int.MaxValue },
                finished with { Theme = (UiThemeChoice)int.MaxValue },
                finished with { Density = (VisualDensity)int.MaxValue }
            ];
            foreach (UiUserPreferences invalid in invalidEnums)
            {
                bool invalidRejected = !UiPreferenceStore.TrySave(invalid, out string invalidReason, preferenceFile);
                Check(invalidRejected && invalidReason == "Invalid local settings" &&
                    File.ReadAllBytes(preferenceFile).SequenceEqual(validPreferenceBytes) &&
                    UiPreferenceStore.Load(preferenceFile).Theme == finished.Theme,
                    "undefined preference enum is rejected without replacing the prior valid settings");
            }
            bool saved = selectedProfile is not null &&
                UiPreferenceStore.TrySave(selectedProfile, out _, preferenceFile);
            Check(cancelled is null && rejected is null && saved &&
                UiPreferenceStore.Load(preferenceFile).ProfilePath == profilePath,
                "Tool Center picker commits a separately stored nested profile path hint and it survives a settings reload");

            string blocker = Path.Combine(root, "not-a-directory");
            File.WriteAllText(blocker, "TEST-ONLY");
            bool denied = !UiPreferenceStore.TrySave(selectedProfile!, out string failure,
                Path.Combine(blocker, "preferences.json"));
            Check(denied && failure.Length > 0 &&
                UiPreferenceStore.Load(preferenceFile).ProfilePath == profilePath,
                "failed preference save reports failure and leaves the previously saved profile hint intact");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
        return checks;
    }
}
