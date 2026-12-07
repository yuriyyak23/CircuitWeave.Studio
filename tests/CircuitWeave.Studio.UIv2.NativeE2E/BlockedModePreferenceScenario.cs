using System.Diagnostics;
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

    // Fresh English LegacyStrict disposable account, admitted repository sample,
    // Settings tab closed. Use existing shell action and harness process probe.
    internal static void RunDraftCancellation(
        AutomationElement shell, Action openSettings, Func<HashSet<string>> captureKnownProcesses)
    {
        AssertAcceptedSample(shell);
        HashSet<string> baseline = new(captureKnownProcesses(), StringComparer.OrdinalIgnoreCase);
        openSettings();
        Invoke(shell, "Next setup step");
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
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);

        // Reopening, not merely seeing the old status bar, checks draft discard.
        openSettings();
        Invoke(shell, "Next setup step");
        AssertSelection(shell, LegacyEn, false, false);
        Invoke(shell, "Discard setup changes; preserve accepted publication");
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        Console.WriteLine("PASS UIA requested-mode draft, EN/RU labels, cancellation and sample status-bar retention; no new known EDA process at checkpoints.");
        Console.WriteLine("NotRun: keyboard traversal, full process lifetime/isolation, persisted restart, artifact-byte retention, live producer and release acceptance.");
    }

    // Caller opens actual import window using existing source picker; no launch.
    internal static void AssertLegacyImportWindow(AutomationElement wizard)
    {
        RequireName(wizard, "Requested validation mode: LegacyStrict · effective mode: NotEstablished until a run receipt is admitted");
        RequireTextPart(wizard, "pinned runtime and explicit approval still required. Not a Qualification result.");
    }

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
        RequireName(shell, "HybridCPU Studio examples");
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
