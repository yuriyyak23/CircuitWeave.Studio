using CircuitWeave.Studio.WinUI.Components;
using CircuitWeave.Studio.WinUI.DesignSystem;

namespace CircuitWeave.Studio.WinUI.Accessibility;

/// <summary>
/// WinUI-local, non-GUI regression checks; does not assert Windows UIA/DPI PASS.
/// Run on a compatible Windows host with --ux14-self-test.
/// </summary>
internal static class Ux14Smoke
{
    internal static int Run(TextWriter output)
    {
        int failures = 0;
        void Check(bool condition, string scenario)
        {
            output.WriteLine((condition ? "PASS " : "FAIL ") + scenario);
            if (!condition) failures++;
        }

        Check(Ux14Keyboard.Resolve("P", true, false, false) == Ux14Shortcut.QuickOpen, "Ctrl+P quick open");
        Check(Ux14Keyboard.Resolve("P", true, true, false) == Ux14Shortcut.Commands, "Ctrl+Shift+P commands");
        Check(Ux14Keyboard.Resolve("F", true, false, false) == Ux14Shortcut.Find, "Ctrl+F scoped find");
        Check(Ux14Keyboard.Resolve("Tab", true, false, false) == Ux14Shortcut.NextTab, "Ctrl+Tab next view");
        Check(Ux14Keyboard.Resolve("F12", false, false, false) == Ux14Shortcut.Definition, "F12 gate");
        Check(Ux14Keyboard.Resolve("Left", false, false, true) == Ux14Shortcut.Back, "Alt+Left back");
        Check(Ux14Keyboard.Resolve("Right", false, false, true) == Ux14Shortcut.Forward, "Alt+Right forward");
        Check(Ux14Keyboard.Resolve("Escape", false, false, false) == Ux14Shortcut.Escape, "Escape transient/cancel");
        Check(Ux14Keyboard.Resolve("C", true, false, false) == Ux14Shortcut.None &&
              Ux14Keyboard.Resolve("V", true, false, false) == Ux14Shortcut.None &&
              Ux14Keyboard.Resolve("P", true, false, true) == Ux14Shortcut.None,
              "do not hijack text editing or system chords");
        Check(Ux14ShortcutPolicy.CanCycle(true, 1, 3),
              "UX02 Ctrl+Tab uses document MRU even with one legacy tab");
        Check(!Ux14ShortcutPolicy.CanCycle(true, 5, 1),
              "UX02 Ctrl+Tab refuses one document despite legacy tabs");
        Check(Ux14ShortcutPolicy.CanCycle(false, 3, 1),
              "legacy Ctrl+Tab uses legacy tab list");
        Check(Ux14ShortcutPolicy.CanTravel(true, true, false, false),
              "UX02 Alt+Left uses UX02 history, not stale/empty UX14 history");
        Check(!Ux14ShortcutPolicy.CanTravel(true, false, true, true),
              "UX02 empty history cannot navigate with legacy entries");
        Check(!Ux14ShortcutPolicy.CanTravel(false, true, false, true),
              "legacy history fails closed on obsolete revision");
        Check(Ux14ShortcutPolicy.CanTravel(false, false, true, true),
              "legacy history travels only inside accepted revision");
        Ux14History current = Ux14History.Empty(4).Push("Architecture", "HWIR Graph", 4)
            .Push("HWIR Graph", "Verification", 4);
        (Ux14History? back, string? destination) = current.Travel("Verification", 4, true);
        Check(destination == "HWIR Graph", "back selects real view");
        (Ux14History? forward, string? restored) = back.Travel("HWIR Graph", 4, false);
        Check(restored == "Verification", "forward restores real view");
        Check(forward.Travel("Verification", 5, true).Destination is null,
              "snapshot revision invalidates navigation history");
        Ux14History bounded = Ux14History.Empty(2);
        for (int i = 0; i < 200; i++)
            bounded = bounded.Push("Architecture", "HWIR Graph", 2);
        Check(bounded.Back.Count == Ux14History.Limit, "history bounded to 32 entries");
        foreach (string panel in WorkbenchNavigation.AvailablePanels)
        {
            Check(!string.IsNullOrWhiteSpace(Ux14ShellText.Panel(panel, false)) &&
                  !string.IsNullOrWhiteSpace(Ux14ShellText.Panel(panel, true)),
                  "RU/EN shell: " + panel);
        }
        Check(Ux14ExactDefinition.Resolve(null, null, "known", false) is null,
              "F12 refuses absent published source-map data");
        Check(Ux14ExactDefinition.Resolve(null, null, "known", true) is null,
              "F12 refuses stale or missing accepted workspace");
        Check(Ux14ShellText.Panel("Traceability", true) == "Прослеживаемость" &&
              Ux14ShellText.Panel("Physical", true) == "Физические отчёты" &&
              Ux14ShellText.Panel("Engineering Analytics", true) == "Инженерная аналитика",
              "merged UX06/UX10/UX17 shell views have RU/EN labels");
        Check(Ux14ShellText.Panel("module wire_32", true) == "module wire_32",
              "technical artifact identifier unchanged");
        foreach (StudioDisplayStatus status in new[] {
                     StudioDisplayStatus.NotRun, StudioDisplayStatus.Blocked,
                     StudioDisplayStatus.Unqualified, StudioDisplayStatus.Stale })
        {
            StudioStatusSpec spec = StudioStatusSemantics.Describe(status);
            Check(!string.Equals(spec.English, spec.Russian, StringComparison.Ordinal) &&
                  !StudioStatusSemantics.ImpliesIndependentVerification(status),
                  "separate translated non-proving trust status: " + status);
        }
        Check(StudioAppearanceStore.Parse(
                """{"Version":1,"Theme":"Dark","Density":"Balanced","CodeFont":"Consolas","CodeSize":18,"ReduceMotion":true}""") ==
              new StudioAppearance(StudioThemeChoice.Dark, StudioDensity.Balanced,
                  "Consolas", 18, true), "bounded code font and reduce-motion parse");
        Check(StudioAppearanceStore.Parse(
                """{"Version":1,"Theme":"Dark","Density":"Balanced","CodeFont":"C:/untrusted.ttf"}""") ==
              StudioAppearance.Default, "arbitrary font path rejected");
        Check(StudioAppearanceStore.Parse(
                """{"Version":1,"Theme":"Dark","Density":"Balanced","CodeSize":1000}""") ==
              StudioAppearance.Default, "oversized code text preference rejected");
        Check(StudioStatusSemantics.Describe(StudioDisplayStatus.Unqualified).English !=
              StudioStatusSemantics.Describe(StudioDisplayStatus.Blocked).English &&
              Ux14ShellText.StatusMeaning(StudioDisplayStatus.Unqualified) !=
              Ux14ShellText.StatusMeaning(StudioDisplayStatus.Blocked) &&
              Ux14ShellText.StatusMeaning(StudioDisplayStatus.NotRun) !=
              Ux14ShellText.StatusMeaning(StudioDisplayStatus.Blocked),
              "distinct Narrator descriptions for no-run, unqualified, blocked");

        output.WriteLine(failures == 0 ? "UX14 semantic smoke: PASS" :
            "UX14 semantic smoke: FAIL " + failures);
        return failures == 0 ? 0 : 1;
    }
}
