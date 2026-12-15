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
        checks += PassiveBatchChecksAsync().GetAwaiter().GetResult();
        return checks;
    }

    private static async Task<int> PassiveBatchChecksAsync()
    {
        int checks = 0;
        void Check(bool ok, string name)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Passive batch smoke: " + name);
        }
        const string sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        string root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "tool-batch-test-only"));
        ExternalToolProfileEntry Entry(string id) => new(id, "1.0", Path.Combine(root, id + ".exe"), sha);
        ExternalToolProfileEntry[] entries = [Entry("graphviz"), Entry("circt"), Entry("vvp"), Entry("missing"), Entry("denied")];
        var settings = new ExternalToolStartupSettings(Path.Combine(root, "profile.json"),
            Path.Combine(root, "report.json"), new ExternalToolProfile(Path.Combine(root, "report.json"), entries),
            [], "Unrelated setup fault", false, "", [], null);
        var snapshot = PassiveToolProfile.FromSettings(settings, true);
        var plan = PassiveToolInspectionPlan.Create(snapshot)!;
        Check(plan is not null && plan.Entries.Count == entries.Length && snapshot.Readiness == ToolReadiness.Blocked,
            "a globally blocked but parsed profile can be passively inspected without changing policy");
        Check(PassiveToolInspectionPlan.Create(snapshot, "CIRCT")?.Entries.Single().Id == "circt" &&
            PassiveToolInspectionPlan.Create(snapshot, "not-a-pin") is null,
            "selected ID resolves only against exact current profile membership");
        Check(PassiveToolInspectionPlan.Create(PassiveToolProfile.MarkStale(snapshot)) is null &&
            PassiveToolInspectionPlan.Create(snapshot with { Pins = snapshot.Pins.Take(1).ToArray() }) is null &&
            PassiveToolInspectionPlan.Create(snapshot with { Pins = [.. snapshot.Pins, snapshot.Pins[0]] }) is null &&
            PassiveToolInspectionPlan.Create(snapshot with { Pins = snapshot.Pins.Select(p =>
                p with { ExecutablePath = Path.Combine(root, "different.exe") }).ToArray() }) is null,
            "stale, incomplete, duplicate and substituted row path refuse before any reader");
        int calls = 0, active = 0, maximum = 0;
        var bothEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var progress = new System.Collections.Concurrent.ConcurrentQueue<PassiveToolInspectionProgress>();
        async Task<DeclaredExecutableObservation> Fake(string path, CancellationToken token)
        {
            Interlocked.Increment(ref calls);
            int now = Interlocked.Increment(ref active);
            int seen;
            do { seen = Volatile.Read(ref maximum); }
            while (now > seen && Interlocked.CompareExchange(ref maximum, now, seen) != seen);
            if (now == 2) bothEntered.TrySetResult();
            try
            {
                await bothEntered.Task.WaitAsync(token);
                token.ThrowIfCancellationRequested();
                return Path.GetFileNameWithoutExtension(path) switch
                {
                    "missing" => throw new FileNotFoundException(),
                    "denied" => throw new UnauthorizedAccessException(),
                    "circt" => new(path, 42, sha, false),
                    "vvp" => new(path, 42, new string('b', 64), true),
                    _ => new(path, 42, sha, true)
                };
            }
            finally { Interlocked.Decrement(ref active); }
        }
        var result = await PassiveToolInspectionBatch.RunAsync(plan!, Fake,
            new InlineProgress<PassiveToolInspectionProgress>(progress.Enqueue), CancellationToken.None,
            TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
        Check(calls == entries.Length && maximum == 2 && active == 0 && result.Completed == entries.Length,
            "bounded parallel readers drain before batch completion");
        Check(result.Rows.Select(row => row.Outcome).SequenceEqual(new[]
            { ToolExecutableOutcome.Matched, ToolExecutableOutcome.UnsupportedPe,
              ToolExecutableOutcome.IdentityMismatch, ToolExecutableOutcome.NotFound, ToolExecutableOutcome.AccessDenied }),
            "matched, unsupported image, hash mismatch, missing and permission refusal stay distinct");
        Check(progress.Count == entries.Length && progress.All(p => ReferenceEquals(p.Plan, plan)) &&
            result.Rows.All(row => row.CheckedUtc is not null),
            "per-pin progress and timestamps carry exact plan identity");
        Check(progress.All(p => plan!.AcceptsProgress(snapshot, p)) &&
            !plan!.AcceptsProgress(snapshot with { }, progress.First()) &&
            !plan.AcceptsProgress(snapshot, progress.First() with
            { Diagnostic = progress.First().Diagnostic with { Id = "foreign" } }),
            "exact plan and snapshot reject stale or foreign progress");
        // The existing root calls IsCurrent before reporting completion and
        // ApplyCurrent for the actual projection. Reject malformed envelopes at both.
        Check(result.IsCurrent(snapshot), "complete exact ordered result is admitted");
        var badRows = new[]
        {
            result.Rows.Take(1).ToArray(),
            result.Rows.Reverse().ToArray(),
            result.Rows.Select((row, i) => i == 1 ? result.Rows[0] : row).ToArray(),
            result.Rows.Select((row, i) => i == 0 ? row with { Id = "foreign" } : row).ToArray(),
            result.Rows.Select((row, i) => i == 0 ? row with { Id = row.Id.ToUpperInvariant() } : row).ToArray()
        };
        Check(badRows.All(rows =>
        {
            var malformed = result with { Rows = rows };
            return !malformed.IsCurrent(snapshot) &&
                ReferenceEquals(PassiveToolInspectionBatch.ApplyCurrent(snapshot, malformed), snapshot);
        }), "truncated, reordered, duplicate, foreign and case-substituted result envelopes refuse atomically");
        var falseMatches = new[]
        {
            result.Rows[0] with { ObservedSha256 = new string('b', 64) },
            result.Rows[0] with { WindowsX64Pe = false },
            result.Rows[0] with { ObservedBytes = null },
            result.Rows[0] with { CheckedUtc = null }
        };
        Check(falseMatches.All(row =>
        {
            var malformed = result with { Rows = [row, .. result.Rows.Skip(1)] };
            return !malformed.IsCurrent(snapshot) &&
                ReferenceEquals(PassiveToolInspectionBatch.ApplyCurrent(snapshot, malformed), snapshot) &&
                !plan!.AcceptsProgress(snapshot, new(plan, row));
        }), "inconsistent matched evidence refuses terminal projection and progress");
        var impossible = result with
        {
            Rows = [result.Rows[0] with { Outcome = ToolExecutableOutcome.NotRun }, .. result.Rows.Skip(1)]
        };
        Check(!impossible.IsCurrent(snapshot) &&
            !((result with { Cancelled = true, DeadlineExpired = true }).IsCurrent(snapshot)) &&
            !((result with { Rows = [result.Rows[0] with { Outcome = ToolExecutableOutcome.Cancelled },
                .. result.Rows.Skip(1)] }).IsCurrent(snapshot)),
            "unstarted or cancelled rows require compatible batch disposition");
        var applied = PassiveToolInspectionBatch.ApplyCurrent(snapshot, result);
        Check(applied.Pins.All(pin => pin.Readiness == ToolReadiness.Blocked) &&
            applied.Pins[0].ExecutableDiagnostic?.Outcome == ToolExecutableOutcome.Matched &&
            !applied.CanApproveOrRun && applied.Approval == "NotRun",
            "passive observations remain separate from blocked execution capability");
        Check(ReferenceEquals(PassiveToolInspectionBatch.ApplyCurrent(applied, result), applied),
            "old batch cannot update replacement snapshots");
        var replacement = snapshot with { };
        Check(ReferenceEquals(PassiveToolInspectionBatch.ApplyCurrent(replacement, result), replacement),
            "even same-pin replacement snapshot rejects old result");
        Check(PassiveToolProfile.MarkStale(applied).Pins.All(pin => pin.ExecutableDiagnostic is null),
            "profile replacement invalidates observations");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var never = await PassiveToolInspectionBatch.RunAsync(plan!, (_, _) =>
            throw new InvalidOperationException("cancelled batch started a reader"), null, cancelled.Token,
            TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
        Check(never.Cancelled && never.Rows.All(row => row.Outcome == ToolExecutableOutcome.NotRun) &&
            ReferenceEquals(PassiveToolInspectionBatch.ApplyCurrent(snapshot, never), snapshot),
            "pre-cancelled batch never reads and cannot publish");

        var one = PassiveToolInspectionPlan.Create(snapshot, "graphviz")!;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var midCancel = new CancellationTokenSource();
        var pending = PassiveToolInspectionBatch.RunAsync(one, async (path, _) =>
        {
            entered.SetResult();
            await release.Task;
            return new(path, 42, sha, true);
        }, null, midCancel.Token, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        midCancel.Cancel();
        Check(!pending.IsCompleted, "cancellation does not release a still-running reader");
        release.SetResult();
        var late = await pending;
        Check(late.Cancelled && late.Rows.Single().Outcome == ToolExecutableOutcome.Cancelled &&
            ReferenceEquals(PassiveToolInspectionBatch.ApplyCurrent(snapshot, late), snapshot),
            "late return after cancellation never becomes matched or published");

        var timeout = await PassiveToolInspectionBatch.RunAsync(one, async (path, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new(path, 42, sha, true);
        }, null, CancellationToken.None, TimeSpan.FromMilliseconds(20), TimeSpan.FromSeconds(5));
        Check(!timeout.Cancelled && !timeout.DeadlineExpired &&
            timeout.Rows.Single().Outcome == ToolExecutableOutcome.TimedOut,
            "cooperative per-pin timeout remains distinct from user cancellation");
        var deadline = await PassiveToolInspectionBatch.RunAsync(plan!, async (path, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new(path, 42, sha, true);
        }, null, CancellationToken.None, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(20));
        Check(deadline.DeadlineExpired && !deadline.Cancelled &&
            deadline.Rows.All(row => row.Outcome is ToolExecutableOutcome.NotRun or ToolExecutableOutcome.TimedOut) &&
            deadline.Rows.Count(row => row.Outcome == ToolExecutableOutcome.TimedOut) <= PassiveToolInspectionBatch.MaximumConcurrency,
            "whole-batch deadline leaves unstarted rows NotRun, never completed");
        var retry = await PassiveToolInspectionBatch.RunAsync(one, (path, _) =>
            Task.FromResult(new DeclaredExecutableObservation(path, 42, sha, true)),
            null, CancellationToken.None, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
        Check(retry.Rows.Single().Outcome == ToolExecutableOutcome.Matched &&
            !retry.Cancelled && !retry.DeadlineExpired,
            "retry after cancellation/timeout can complete with a new owner operation");
        var refusal = await PassiveToolInspectionBatch.RunAsync(one, (_, _) =>
            throw new InvalidDataException("test-only damaged image"), null, CancellationToken.None,
            TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
        Check(refusal.Rows.Single().Outcome == ToolExecutableOutcome.ReadFailed,
            "bounded reader refusal does not turn into a match");
        var configured = PassiveToolProfile.FromSettings(settings with { Problem = null }, true);
        var configuredPlan = PassiveToolInspectionPlan.Create(configured, "graphviz")!;
        var configuredMatch = await PassiveToolInspectionBatch.RunAsync(configuredPlan, (path, _) =>
            Task.FromResult(new DeclaredExecutableObservation(path, 42, sha, true)), null,
            CancellationToken.None, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
        Check(PassiveToolInspectionBatch.ApplyCurrent(configured, configuredMatch).Pins[0].Readiness ==
            ToolReadiness.Configured, "batch match cannot promote a configured executable to action-ready");
        var inspected = PassiveToolProfile.RecordInspection(configured, "graphviz",
            new(entries[0].ExecutablePath, 42, sha, true));
        Check(inspected.Pins[0].ExecutableDiagnostic is { Outcome: ToolExecutableOutcome.Matched, WindowsX64Pe: true },
            "existing manual inspection publishes observed SHA/PE evidence");
        var recheckPlan = PassiveToolInspectionPlan.Create(inspected, "graphviz")!;
        var recheck = await PassiveToolInspectionBatch.RunAsync(recheckPlan, (path, _) =>
            Task.FromResult(new DeclaredExecutableObservation(path, 42, new string('b', 64), true)), null,
            CancellationToken.None, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
        Check(PassiveToolInspectionBatch.ApplyCurrent(inspected, recheck).Pins[0].Readiness == ToolReadiness.Blocked,
            "failed recheck removes old inspected readiness");
        var automatic = new PassiveToolAutoCheck();
        Check(!automatic.TryClaim(false, 1, eligible: true) &&
            !automatic.TryClaim(true, 1, eligible: false),
            "hidden Tool Center and busy lane cannot consume automatic opportunity");
        Check(automatic.TryClaim(true, 1, eligible: true) &&
            !automatic.TryClaim(true, 1, eligible: true),
            "opening admits one automatic batch, render/terminal/cancellation never repeat it");
        automatic.Observe(true, 1);
        Check(!automatic.TryClaim(true, 1, eligible: true),
            "same profile result and repeated observation do not rearm");
        Check(!automatic.TryClaim(true, 2, eligible: false) &&
            automatic.TryClaim(true, 2, eligible: true) &&
            !automatic.TryClaim(true, 2, eligible: true),
            "profile change while old lane drains waits for admission, then starts once");
        long priorVisit = automatic.VisitVersion;
        automatic.Observe(false, 2);
        automatic.Observe(true, 2);
        Check(automatic.VisitVersion != priorVisit &&
            automatic.TryClaim(true, 2, eligible: true),
            "foreground revisit rearms same profile even if renders coalesce");
        automatic.Observe(false, 3);
        Check(!automatic.TryClaim(false, 4, eligible: true) &&
            automatic.TryClaim(true, 4, eligible: true),
            "hidden profile refresh waits for next foreground visit");

        // Exercise the same owner used by StudioRoot, without a second runner
        // or UI dispatcher. Admission still belongs to the actual operation lane.
        var owner = new ToolCenterProfileOwner();
        long epoch1 = owner.BeginRefresh("first", visible: true);
        Check(owner.State.Loading && owner.State.SelectedProfile == "first" &&
            !owner.CanPlan(epoch1, owner.State.Snapshot),
            "owner publishes loading/epoch/selection atomically and refuses inspection");
        Check(owner.TryCompleteRefresh(epoch1, configured) && !owner.State.Loading &&
            ReferenceEquals(owner.State.Snapshot, configured),
            "current load installs exact snapshot and retires loading together");
        var oldPlan = owner.TryBeginBatch(epoch1, configured, visible: true, automatic: true)!;
        Check(oldPlan is not null && owner.OwnsBatch(epoch1, oldPlan) &&
            owner.TryBeginBatch(epoch1, configured, visible: true, automatic: false) is null,
            "one active plan across automatic and manual routes");
        var firstProgress = new PassiveToolInspectionProgress(oldPlan, configuredMatch.Rows.Single());
        Check(owner.TryReport(epoch1, oldPlan, firstProgress, out int firstCount) && firstCount == 1 &&
            !owner.TryReport(epoch1, oldPlan, firstProgress, out int duplicateCount) && duplicateCount == 1,
            "duplicate progress cannot inflate reported count");
        long epoch2 = owner.BeginRefresh("second", visible: true);
        var replacementProfile = configured with { };
        Check(epoch2 != epoch1 && owner.State.Loading && owner.HasActiveBatch &&
            !owner.TryCompleteRefresh(epoch1, configured) && !owner.TryEndRefresh(epoch1) &&
            !owner.TryReport(epoch1, oldPlan, firstProgress, out _),
            "refresh rejects old load/progress without prematurely releasing active plan");
        Check(owner.TryCompleteRefresh(epoch2, replacementProfile) &&
            !owner.CanPlan(epoch2, replacementProfile) &&
            !owner.TryApplyBatch(epoch1, oldPlan, configuredMatch),
            "new profile cannot claim lane before old exact finally");
        long beforeRelease = owner.State.ReleaseVersion;
        Check(owner.ReleaseBatch(oldPlan) && !owner.ReleaseBatch(oldPlan) &&
            owner.State.ReleaseVersion == beforeRelease + 1 &&
            owner.CanPlan(epoch2, replacementProfile),
            "exact old finally releases once and wakes new profile");
        var currentPlan = owner.TryBeginBatch(epoch2, replacementProfile, visible: true, automatic: true)!;
        Check(currentPlan is not null && !owner.ReleaseBatch(oldPlan) &&
            !owner.TryApplyBatch(epoch2, currentPlan, configuredMatch) &&
            owner.OwnsBatch(epoch2, currentPlan),
            "foreign result and retired finally cannot mutate replacement plan");
        var currentResult = await PassiveToolInspectionBatch.RunAsync(currentPlan,
            (path, _) => Task.FromResult(new DeclaredExecutableObservation(path, 42, sha, true)),
            null, CancellationToken.None, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
        Check(!owner.TryApplyBatch(epoch2, currentPlan, currentResult with { Cancelled = true }) &&
            owner.TryApplyBatch(epoch2, currentPlan, currentResult) &&
            !ReferenceEquals(owner.State.Snapshot, replacementProfile) &&
            !owner.State.Snapshot.CanApproveOrRun && owner.State.Snapshot.Approval == "NotRun",
            "current terminal observation applies once, cancellation and approval remain separate");
        Check(owner.ReleaseBatch(currentPlan) &&
            owner.TryBeginBatch(epoch2, owner.State.Snapshot, visible: true, automatic: true) is null,
            "terminal/release does not rearm the same automatic visit");
        var manualPlan = owner.TryBeginBatch(epoch2, owner.State.Snapshot, visible: true, automatic: false)!;
        Check(manualPlan is not null && owner.ReleaseBatch(manualPlan),
            "manual retry is not blocked by consumed auto opportunity");
        var observedProfile = owner.State.Snapshot;
        Check(!owner.TryRecordInspection(epoch1, configured, "graphviz",
            new(entries[0].ExecutablePath, 42, sha, true)) &&
            owner.TryRecordInspection(epoch2, observedProfile, "graphviz",
                new(entries[0].ExecutablePath, 42, sha, true)) &&
            !owner.TryRefuseInspection(epoch2, observedProfile, "graphviz", "stale"),
            "single-pin routes share exact current owner and refuse old completions");

        var unstarted = new PassiveToolInspectionResult(recheckPlan,
            [ToolExecutableDiagnostic.Failure("graphviz", ToolExecutableOutcome.NotRun, "TOOL_INSPECTION_NOT_RUN")],
            false, true);
        var partial = PassiveToolInspectionBatch.ApplyCurrent(inspected, unstarted);
        Check(partial.Pins[0].ExecutableDiagnostic?.Outcome == ToolExecutableOutcome.NotRun &&
            partial.Pins[0].Readiness == ToolReadiness.Configured &&
            partial.Approval == "NotRun" && !partial.CanApproveOrRun,
            "deadline-unstarted row cannot present old match or inspected readiness");
        return checks;
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
