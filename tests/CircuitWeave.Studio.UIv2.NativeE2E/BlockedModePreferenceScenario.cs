using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// Reader-only baseline. BASE owns opt-in Program registration. No producer invocation,
// preference-file mutation, simulated receipt, or native acceptance claim.
internal static class BlockedModePreferenceScenario
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(15);
    private static readonly string[] ExplicitModes = ["Prototype", "Engineering", "Qualification"];
    private const string LegacyEn = "Legacy strict";
    private const string LegacyRu = "Старый строгий маршрут";
    // Exact current repository manifest title (StatusBar preview cap is 40).
    private const string SampleTitle = "HybridCPU Studio examples — NOT VERIFIED";

    // Fresh English LegacyStrict disposable account, admitted repository sample,
    // Settings tab closed. Use existing shell action and harness process probe.
    internal static void RunDraftCancellation(
        AutomationElement shell, Action openSettings, Func<HashSet<string>> captureKnownProcesses)
    {
        AssertAcceptedSample(shell);
        HashSet<string> baseline = new(captureKnownProcesses(), StringComparer.OrdinalIgnoreCase);
        OpenPreferences(shell, openSettings);
        AssertSelection(shell, LegacyEn, false, false);
        foreach (string mode in ExplicitModes)
        {
            Choose(shell, mode, false);
            AssertSelection(shell, mode, false, true);
            AssertAcceptedSample(shell);
            AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        }

        Choose(shell, "Русский", false);
        AssertSelection(shell, "Qualification", true, true);
        foreach (string mode in ExplicitModes.Reverse())
        {
            if (mode != "Qualification") Choose(shell, mode, true);
            AssertSelection(shell, mode, true, true);
            AssertAcceptedSample(shell);
            AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        }
        Choose(shell, LegacyRu, true);
        AssertSelection(shell, LegacyRu, true, false);
        Choose(shell, "Prototype", true);
        AssertSelection(shell, "Prototype", true, true);
        Invoke(shell, "Отменить изменения настройки; сохранить принятую публикацию");
        RequireWizardClosed(shell);
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);

        // Reopening, not merely seeing the old status bar, checks draft discard.
        OpenPreferences(shell, openSettings);
        AssertSelection(shell, LegacyEn, false, false);
        Invoke(shell, "Discard setup changes; preserve accepted publication");
        RequireWizardClosed(shell);
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        Console.WriteLine("PASS UIA requested-mode draft, EN/RU labels, cancellation and sample status-bar retention; no new known EDA process at checkpoints.");
        Console.WriteLine("NotRun: keyboard traversal, full process lifetime/isolation, persisted restart, artifact-byte retention, live producer and release acceptance.");
    }

    // Each run starts with an English LegacyStrict disposable account and a freshly
    // admitted exact repository sample. BASE owns real close/drain, re-launch with
    // the same pinned fixture/profile, and cleanup of every spawned app on failure.
    // The returned root is the final restarted shell, not the original window.
    internal static AutomationElement RunPersistedRestart(
        AutomationElement shell, string requestedMode, string expectedApphostSha256,
        bool disposableAccountConfirmed, Action<AutomationElement> openSettings,
        Func<AutomationElement, AutomationElement> restartApp,
        Func<HashSet<string>> captureKnownProcesses)
    {
        if (!disposableAccountConfirmed)
            throw new InvalidOperationException("Persistence scenario requires an explicitly confirmed disposable test account.");
        if (!ExplicitModes.Contains(requestedMode, StringComparer.Ordinal))
            throw new ArgumentException("Expected a blocked explicit mode.", nameof(requestedMode));
        if (expectedApphostSha256.Length != 64 || !expectedApphostSha256.All(Uri.IsHexDigit))
            throw new ArgumentException("Require independently recorded apphost SHA-256.", nameof(expectedApphostSha256));

        HashSet<string> baseline = new(captureKnownProcesses(), StringComparer.OrdinalIgnoreCase);
        AssertAcceptedSample(shell);
        using (Process initial = Process.GetProcessById(shell.Current.ProcessId))
            AssertApphost(initial, expectedApphostSha256);
        OpenPreferences(shell, () => openSettings(shell));
        AssertSelection(shell, LegacyEn, false, false);
        Choose(shell, requestedMode, false);
        AssertSelection(shell, requestedMode, false, true);
        SaveEnglishPreference(shell, requestedMode, blocked: true);
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);

        shell = RestartChecked(shell, restartApp, expectedApphostSha256);
        AssertAcceptedSample(shell);
        OpenPreferences(shell, () => openSettings(shell));
        AssertSelection(shell, requestedMode, false, true);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);

        // Explicitly restore strict through the actual UI; no fallback or direct file write.
        Choose(shell, LegacyEn, false);
        AssertSelection(shell, LegacyEn, false, false);
        SaveEnglishPreference(shell, LegacyEn, blocked: false);
        AssertAcceptedSample(shell);
        shell = RestartChecked(shell, restartApp, expectedApphostSha256);
        AssertAcceptedSample(shell);
        OpenPreferences(shell, () => openSettings(shell));
        AssertSelection(shell, LegacyEn, false, false);
        Invoke(shell, "Discard setup changes; preserve accepted publication");
        RequireWizardClosed(shell);
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        Console.WriteLine("PASS reader-only " + requestedMode + " preference survived verified process replacement; explicit LegacyStrict restoration survived a second replacement.");
        Console.WriteLine("NotRun: live producer, continuous process/OS isolation evidence, actual artifact-byte retention and release acceptance.");
        return shell;
    }

    // Owner prepares a malformed/unknown requested-mode fixture only in a disposable
    // account before startup. Do not repair or overwrite the user's settings file.
    // A caller must separately record fixture bytes and the startup binary/command.
    internal static void RunInvalidPreferenceCancellation(
        AutomationElement shell, bool disposableAccountConfirmed, Action openSettings,
        Func<HashSet<string>> captureKnownProcesses)
    {
        if (!disposableAccountConfirmed)
            throw new InvalidOperationException("Invalid preference scenario requires a disposable test account.");
        AssertAcceptedSample(shell);
        HashSet<string> baseline = new(captureKnownProcesses(), StringComparer.OrdinalIgnoreCase);
        OpenPreferences(shell, openSettings);
        AssertInvalidSelection(shell);
        Choose(shell, LegacyEn, false);
        AssertSelection(shell, LegacyEn, false, false);
        Invoke(shell, "Discard setup changes; preserve accepted publication");
        RequireWizardClosed(shell);
        OpenPreferences(shell, openSettings);
        AssertInvalidSelection(shell);
        Invoke(shell, "Discard setup changes; preserve accepted publication");
        RequireWizardClosed(shell);
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        Console.WriteLine("PASS invalid persisted preference requires explicit choice; cancel did not convert it to LegacyStrict in the UI.");
    }

    private static void AssertInvalidSelection(AutomationElement shell)
    {
        RequireName(shell, "Selected request: Invalid persisted mode · explicit choice required · Refused · unknown persisted mode");
        foreach (string mode in ExplicitModes.Prepend(LegacyEn))
            _ = FindButton(shell, "Choose " + mode);
    }

    private static AutomationElement RestartChecked(AutomationElement previous,
        Func<AutomationElement, AutomationElement> restartApp, string expectedApphostSha256)
    {
        using Process oldProcess = Process.GetProcessById(previous.Current.ProcessId);
        AssertApphost(oldProcess, expectedApphostSha256);
        int oldPid = oldProcess.Id;
        DateTime oldStart = oldProcess.StartTime.ToUniversalTime();
        // Keep a handle to the old process across restart; do not identify exit by PID alone.
        _ = oldProcess.Handle;
        AutomationElement next = restartApp(previous);
        if (!oldProcess.HasExited)
            throw new InvalidOperationException("Restart did not close the old UI process.");
        using Process newProcess = Process.GetProcessById(next.Current.ProcessId);
        DateTime newStart = newProcess.StartTime.ToUniversalTime();
        if (newProcess.Id == oldPid && newStart == oldStart)
            throw new InvalidOperationException("Restart returned the previous process identity.");
        AssertApphost(newProcess, expectedApphostSha256);
        Console.WriteLine($"INFO native process replacement: {oldPid}@{oldStart:O} -> {newProcess.Id}@{newStart:O}");
        return next;
    }

    private static void AssertApphost(Process process, string expectedSha256)
    {
        string path = process.MainModule?.FileName ??
            throw new InvalidOperationException("Cannot inspect the UI process image path.");
        using FileStream stream = File.OpenRead(path);
        string actual = Convert.ToHexString(SHA256.HashData(stream));
        if (!actual.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("UI process image file differs from the independently pinned apphost SHA-256.");
        // This is the on-disk image path digest, not a loaded-memory or isolation attestation.
        Console.WriteLine("INFO apphost image file SHA-256=" + actual);
    }

    private static void OpenPreferences(AutomationElement shell, Action openSettings)
    {
        RequireWizardClosed(shell);
        openSettings();
        RequireName(shell, "Setup step 1 of 6");
        Invoke(shell, "Next setup step");
        RequireName(shell, "Setup step 2 of 6");
    }

    private static void SaveEnglishPreference(AutomationElement shell, string mode, bool blocked)
    {
        for (int step = 3; step <= 6; step++)
        {
            Invoke(shell, "Next setup step");
            RequireName(shell, $"Setup step {step} of 6");
        }
        RequireName(shell, "Requested C# HLS route: " + mode + " · " +
            (blocked ? "Blocked · NotRun" :
                "Supported C# HLS route: existing strict semantics; pinned runtime and explicit approval still required. Not a Qualification result."));
        Invoke(shell, "Save local UI preferences only");
        RequireWizardClosed(shell);
    }

    private static void RequireWizardClosed(AutomationElement shell) =>
        WaitUntil(() => shell.FindFirst(TreeScope.Descendants,
            new OrCondition(
                new PropertyCondition(AutomationElement.NameProperty, "Settings & Setup Wizard"),
                new PropertyCondition(AutomationElement.NameProperty, "Настройки и мастер установки"))) is null,
            "settings wizard closed");

    // Caller opens actual import window using existing source picker; no launch.
    internal static void AssertLegacyImportWindow(AutomationElement wizard)
    {
        RequireName(wizard, "Requested validation mode: LegacyStrict · effective mode: NotEstablished until a run receipt is admitted");
        RequireTextPart(wizard, "pinned runtime and explicit approval still required. Not a Qualification result.");
    }

    // Positive control must precede the blocked checks with the same actual profile.
    // No action invocation; a missing host is not proof of mode-specific refusal.
    internal static void AssertReadyLegacyImportWindow(AutomationElement wizard)
    {
        AssertLegacyImportWindow(wizard);
        RequireEnabled(wizard, "Build from Core request…");
        RequireEnabled(wizard, "Capture project and build Core C# HLS…");
    }

    internal static void AssertReadyLegacySpecializedAdd(AutomationElement wizard) =>
        RequireEnabled(wizard, "Export and run Intel 8080 ADD candidate");

    // Requires independent strict control with ready profiles and enabled Core
    // buttons; missing profiles alone cannot establish mode-specific blocking.
    internal static void AssertBlockedImportWindow(AutomationElement wizard, string requestedMode)
    {
        if (!ExplicitModes.Contains(requestedMode, StringComparer.Ordinal))
            throw new ArgumentException("Expected an explicit reader-only mode.", nameof(requestedMode));
        RequireName(wizard, "Requested validation mode: " + requestedMode +
            " · effective mode: NotEstablished until a run receipt is admitted · route Blocked / NotRun; no automatic fallback");
        RequireTextPart(wizard, "Policy v1: reader only. P/E/Q launch blocked until Core binds the result to the publication and the pair is validated. No automatic fallback.");
        RequireDisabled(wizard, "Build from Core request…");
        RequireDisabled(wizard, "Capture project and build Core C# HLS…");
    }

    // Invoke only after the same eligible disposable ADD export plan was
    // independently established under LegacyStrict. Never click the action.
    internal static void AssertBlockedSpecializedAdd(AutomationElement wizard) =>
        RequireDisabled(wizard, "Export and run Intel 8080 ADD candidate");

    private static void AssertAcceptedSample(AutomationElement shell)
    {
        RequireName(shell, SampleTitle);
        RequireName(shell, "Snapshot 1");
        RequireName(shell, "Structural only · not verified");
    }

    private static void AssertSelection(AutomationElement shell, string title, bool russian, bool blocked)
    {
        string selectedName = (russian ? "Выбрать " : "Choose ") + title +
            (russian ? ", выбрано" : ", selected");
        _ = FindButton(shell, selectedName);
        string prefix = (russian ? "Выбранный запрос: " : "Selected request: ") + title + " · ";
        string status = blocked
            ? russian ? "Заблокирован · NotRun" : "Blocked · NotRun"
            : russian
                ? "Поддерживаемый маршрут C# HLS: существующая строгая семантика; обязательны pinned runtime и явное разрешение. Не результат Qualification."
                : "Supported C# HLS route: existing strict semantics; pinned runtime and explicit approval still required. Not a Qualification result.";
        RequireName(shell, prefix + status);
    }

    private static void Choose(AutomationElement root, string title, bool russian) =>
        Invoke(root, (russian ? "Выбрать " : "Choose ") + title);

    private static void Invoke(AutomationElement root, string name)
    {
        AutomationElement element = FindButton(root, name);
        if (!element.Current.IsEnabled || !element.Current.IsKeyboardFocusable)
            throw new InvalidOperationException("Native action disabled or not keyboard focusable: " + name);
        if (element.Current.IsOffscreen &&
            element.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scroll))
            ((ScrollItemPattern)scroll).ScrollIntoView();
        if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke))
            throw new InvalidOperationException("Missing UIA InvokePattern: " + name);
        ((InvokePattern)invoke).Invoke();
    }

    private static void RequireEnabled(AutomationElement root, string name)
    {
        WaitUntil(() => root.FindFirst(TreeScope.Descendants,
            new AndCondition(new PropertyCondition(AutomationElement.NameProperty, name),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.IsEnabledProperty, true))) is not null,
            "ready strict positive control " + name);
    }

    private static void RequireDisabled(AutomationElement root, string name)
    {
        if (FindButton(root, name).Current.IsEnabled)
            throw new InvalidOperationException("Blocked route still exposes enabled launch control: " + name);
    }

    private static void RequireName(AutomationElement root, string name) =>
        WaitUntil(() => root.FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.NameProperty, name)) is not null,
            "UIA element named " + name);

    private static void RequireTextPart(AutomationElement root, string part) =>
        WaitUntil(() => root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
            .Cast<AutomationElement>().Any(element => element.Current.Name.Contains(part, StringComparison.Ordinal)),
            "accessible text containing " + part);

    private static AutomationElement FindButton(AutomationElement root, string name)
    {
        AutomationElement? match = null;
        WaitUntil(() =>
        {
            AutomationElementCollection matches = root.FindAll(TreeScope.Descendants,
                new AndCondition(new PropertyCondition(AutomationElement.NameProperty, name),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)));
            if (matches.Count != 1) return false;
            match = matches[0];
            return true;
        }, "exactly one UIA button named " + name);
        return match!;
    }

    private static void WaitUntil(Func<bool> predicate, string description)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.Elapsed < WaitLimit)
        {
            try { if (predicate()) return; }
            catch (ElementNotAvailableException) { }
            catch (System.Runtime.InteropServices.COMException) { }
            Thread.Sleep(100);
        }
        throw new TimeoutException("Native UIA observation not established: " + description);
    }

    private static void AssertNoNewObservedProcesses(
        HashSet<string> baseline, Func<HashSet<string>> captureKnownProcesses)
    {
        string[] added = captureKnownProcesses().Where(p => !baseline.Contains(p)).ToArray();
        if (added.Length != 0)
            throw new InvalidOperationException("Unexpected known EDA process at passive checkpoint: " + string.Join(", ", added));
    }
}
