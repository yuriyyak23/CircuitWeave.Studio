namespace CircuitWeave.Studio.WinUI.Components.Onboarding;

/// <summary>
/// WinUI-local, non-GUI regression harness. Invoked by --ux16-self-test before
/// Reactor initializes. Tests pure state transitions and bounded preferences,
/// not actual Windows visual-tree, keyboard, Narrator or loader integration.
/// </summary>
internal static class Ux16Smoke
{
    internal static int Run(TextWriter writer)
    {
        try
        {
            static void Require(bool value, string message)
            {
                if (!value) throw new InvalidDataException("UX16 self-test: " + message);
            }

            OnboardingFacts empty = new OnboardingFacts(false, false, false, false, false,
                false, false, false, false, false, 0, 0);
            IReadOnlyList<GuidedTask> emptyTasks = OnboardingAssessment.Tasks(empty);
            Require(emptyTasks.Count == 5 && emptyTasks.All(x => !x.CanOpen),
                "NoProject cannot navigate to unsupported published artifacts");
            Require(emptyTasks.Last().Status.StartsWith("Blocked", StringComparison.Ordinal),
                "physical route must remain blocked");

            OnboardingFacts sourceOnly = empty with { Project = true, Source = true };
            IReadOnlyList<GuidedTask> sourceTasks = OnboardingAssessment.Tasks(sourceOnly);
            Require(!sourceTasks.Single(x => x.Id == "source").CanOpen &&
                sourceTasks.Single(x => x.Id == "source").Reason.Contains("inventory"),
                "source-only must use bounded inline inventory, never a missing source-map tab");
            Require(!sourceTasks.Single(x => x.Id == "architecture").CanOpen &&
                !sourceTasks.Single(x => x.Id == "waveform").CanOpen,
                "source inventory must not invent hardware or waveform artifacts");

            OnboardingFacts installed = empty with { ToolPins = true, RuntimeDeclarations = true };
            Require(OnboardingAssessment.Tasks(installed).All(x => !x.CanOpen),
                "configured tool pins must never grant a workflow");
            Require(OnboardingAssessment.Prerequisites(installed)
                    .Any(x => x.Contains("NOT GRANTED", StringComparison.Ordinal)),
                "tool permission is independent of pins/runtime");

            OnboardingFacts real = new OnboardingFacts(true, false, true, true, true,
                true, true, true, true, true, 9, 180);
            IReadOnlyList<GuidedTask> activeTasks = OnboardingAssessment.Tasks(real);
            Require(activeTasks.Count(x => x.CanOpen) == 4 &&
                !activeTasks.Single(x => x.Id == "physical").CanOpen,
                "published structural/RTL/VCD/diagnostic facts cannot enable physical GUI");
            OnboardingFacts publishedCandidate = real with { PhysicalCandidateCount = 1 };
            GuidedTask candidateTask = OnboardingAssessment.Tasks(publishedCandidate)
                .Single(t => t.Id == "physical");
            Require(candidateTask.CanOpen && candidateTask.TargetPanel == "Physical" &&
                candidateTask.Status.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
                candidateTask.Reason.Contains("NOT parsed", StringComparison.Ordinal),
                "published digest candidate permits only passive, unqualified physical inventory");
            OnboardingFacts absentProject = empty with { PhysicalCandidateCount = 1 };
            Require(!OnboardingAssessment.Tasks(absentProject).Single(t => t.Id == "physical").CanOpen,
                "unbound physical candidate cannot become a project observation");
            OnboardingFacts blockedTools = real with { ToolSetupBlocked = true };
            Require(OnboardingAssessment.Prerequisites(blockedTools)
                .Any(t => t.Contains("Tools setup: BLOCKED", StringComparison.Ordinal)),
                "startup tool validation error must be displayed as blocked");
            OnboardingFacts stale = publishedCandidate with { Stale = true };
            Require(OnboardingAssessment.Tasks(stale).All(x => !x.CanOpen),
                "stale snapshot must not retain enabled navigation buttons");
            Require(OnboardingAssessment.Tasks(stale).Any(x => x.Status.Contains("Stale")),
                "stale reason must be textual");
            string diagnostics = OnboardingAssessment.SafeDiagnostics(real);
            Require(!diagnostics.Contains("C:\\", StringComparison.Ordinal) &&
                !diagnostics.Contains("SHA-256", StringComparison.Ordinal) &&
                !diagnostics.Contains("Verified: true", StringComparison.Ordinal),
                "clipboard report cannot contain absolute paths, digests or a proof claim");

            string directory = Path.Combine(Path.GetTempPath(), "cw-ux16-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(directory);
                string project = Path.Combine(directory, "studio.project.json");
                // A dummy manifest path is sufficient to exercise preferences only.
                // It is never admitted as a StudioWorkspaceSession or hardware artifact.
                File.WriteAllText(project, "{}");
                Require(OnboardingRecentStore.TryRememberValidated(project, directory),
                    "accepted-path preference persistence");
                Require(OnboardingRecentStore.Read(directory) is [{ Available: true }],
                    "recent item presence is checked on read");
                File.Delete(project);
                Require(OnboardingRecentStore.Read(directory) is [{ Available: false }],
                    "disappearing recent publication is marked unavailable");
                string history = Path.Combine(directory, "ux16-recent-publications.v1.json");
                File.WriteAllText(history, "{corrupt");
                Require(OnboardingRecentStore.Read(directory).Count == 0,
                    "corrupt preferences fail closed");
                File.WriteAllText(history, System.Text.Json.JsonSerializer.Serialize(
                    Enumerable.Repeat(project, 7).ToArray()));
                Require(OnboardingRecentStore.Read(directory).Count == 0,
                    "over-limit history must fail closed");
                File.WriteAllText(history, "[\"malicious.exe\"]");
                Require(OnboardingRecentStore.Read(directory).Count == 0,
                    "non-manifest user preferences cannot authorize arbitrary paths");
                Require(OnboardingHintsStore.TrySave(false, directory) &&
                    !OnboardingHintsStore.ReadEnabled(directory),
                    "hints opt-out persists");
                Require(OnboardingHintsStore.TrySave(true, directory) &&
                    OnboardingHintsStore.ReadEnabled(directory),
                    "hints may be re-enabled");
            }
            finally
            {
                try { Directory.Delete(directory, recursive: true); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            writer.WriteLine("UX16 bounded non-GUI model/prefs smoke: PASS (NoProject, source-only, pins, stale, physical-candidate-only, tool blocked, real facts, malformed prefs, privacy).");
            return 0;
        }
        catch (Exception error)
        {
            writer.WriteLine("UX16 bounded non-GUI smoke: FAIL — " + error.GetType().Name + ": " + error.Message);
            return 1;
        }
    }
}
