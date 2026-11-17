using CircuitWeave.Studio.WinUI.Components;
using CircuitWeave.Studio.WinUI.DesignSystem;

namespace CircuitWeave.Studio.WinUI.Shell;

/// <summary>
/// Deterministic UI-state and load-ownership checks; no manifest/EDA/GUI work.
/// Run on a suitable Windows .NET 11 host with --ux01-self-test.
/// This is not a substitute for click-through, DPI or Narrator acceptance.
/// </summary>
internal static class Ux01Smoke
{
    internal static int Run(TextWriter output)
    {
        int failures = 0;
        void Check(bool condition, string name)
        {
            output.WriteLine((condition ? "PASS " : "FAIL ") + name);
            if (!condition) failures++;
        }

        foreach (ShellPreset preset in Enum.GetValues<ShellPreset>())
        {
            ShellLayoutState result = ShellLayoutState.Default.Apply(preset);
            Check(result.ExplorerWidth is >= ShellLayoutState.MinSide and <= ShellLayoutState.MaxSide &&
                  result.InspectorWidth is >= ShellLayoutState.MinSide and <= ShellLayoutState.MaxSide,
                  "finite side bounds " + preset);
            Check(preset != ShellPreset.Fullscreen || result.Focused,
                  "fullscreen is UI-only focus " + preset);
        }

        ShellLayoutState before = ShellLayoutState.Default
            .ResizeExplorer(320)
            .ResizeInspector(300) with { BottomVisible = true };
        ShellLayoutState focus = before.EnterFocus();
        Check(focus.Focused && focus.Restore() == before, "focus/restore exact pane state");
        Check(before.Apply(ShellPreset.Waveform).Restore() == before,
            "preset/restore exact prior state");
        Check(focus.Apply(ShellPreset.Verification).Restore() == before &&
              focus.Apply(ShellPreset.Fullscreen).Restore() == before,
            "preset changes cannot strand the user in a nested fullscreen");
        Check(new ShellLayoutState(ShellPreset.Fullscreen, true, true, false,
                240, 270, 112, Focused: true).Restore() == ShellLayoutState.Default,
            "orphaned fullscreen safely restores default");
        Check(before.ResizeExplorer(-100).ExplorerWidth == ShellLayoutState.MinSide &&
              before.ResizeInspector(1e8).InspectorWidth == ShellLayoutState.MaxSide &&
              before.ResizeBottom(double.NaN).BottomHeight == ShellLayoutState.MinBottom,
              "out-of-range / nonfinite resize clamps");
        Check(ShellLayoutStore.Parse(null) == ShellLayoutState.Default &&
              ShellLayoutStore.Parse("broken!") == ShellLayoutState.Default &&
              ShellLayoutStore.Parse("{\"Version\":2,\"Preset\":\"Debug\"}") == ShellLayoutState.Default &&
              ShellLayoutStore.Parse("{\"Version\":1,\"Preset\":\"Fullscreen\",\"Explorer\":true,\"Inspector\":true,\"Bottom\":false,\"ExplorerWidth\":200,\"InspectorWidth\":240,\"BottomHeight\":100}") == ShellLayoutState.Default &&
              ShellLayoutStore.Parse("{\"Version\":1,\"Preset\":\"0\",\"Explorer\":true,\"Inspector\":true,\"Bottom\":false,\"ExplorerWidth\":200,\"InspectorWidth\":240,\"BottomHeight\":100}") == ShellLayoutState.Default,
              "corrupt, wrong version, numeric preset and fullscreen fail closed");
        const string valid = "{\"Version\":1,\"Preset\":\"Debug\",\"Explorer\":true,\"Inspector\":false,\"Bottom\":true,\"ExplorerWidth\":999,\"InspectorWidth\":1,\"BottomHeight\":80}";
        ShellLayoutState parsed = ShellLayoutStore.Parse(valid);
        Check(ShellLayoutStore.Parse(valid[..^1] + ",\"Executable\":\"tool.exe\"}") ==
                  ShellLayoutState.Default &&
              ShellLayoutStore.Parse(valid.Replace("\"BottomHeight\":80", "\"BottomHeightOther\":80")) ==
                  ShellLayoutState.Default &&
              ShellLayoutStore.Parse(valid.Replace("\"BottomHeight\":80", "\"BottomHeight\":80,\"BottomHeight\":90")) ==
                  ShellLayoutState.Default,
            "unknown, missing and duplicate preference keys fail closed");
        Check(parsed.Preset == ShellPreset.Debug && parsed.ExplorerWidth == ShellLayoutState.MaxSide &&
              parsed.InspectorWidth == ShellLayoutState.MinSide && parsed.BottomVisible,
              "bounded versioned layout preference; no widget identifiers");

        WorkbenchNavigation original = WorkbenchNavigation.Initial.ReconcileSnapshot("workspace|digest-A", ["node-A"], "node-A");
        WorkbenchNavigation accepted = original.ReconcileSnapshot("workspace|digest-B", ["node-B"], "node-B");
        WorkbenchNavigation lateClick = accepted.SelectNode("node-A", ["node-A"], original.SnapshotRevision);
        Check(lateClick == accepted && accepted.SelectedNodeId == "node-B",
            "stale selection cannot cross admitted snapshot revision");
        WorkbenchNavigation reused = original.ReconcileSnapshot("workspace|digest-B",
            ["node-A", "node-B"], "node-A");
        Check(reused.SelectNode("node-B", ["node-A", "node-B"],
                original.SnapshotRevision) == reused &&
              reused.SelectedNodeId == "node-A",
            "stale click to an existing ID is rejected after snapshot revision change");
        WorkbenchNavigation sameWorkspace = original.ReconcileSnapshot("workspace|digest-A", ["node-A"], "node-A");
        Check(sameWorkspace.SelectedNodeId == "node-A", "same-workspace selection reconciles");
        WorkbenchNavigation unmapped = accepted.SelectNode("node-UNKNOWN", ["node-B"], accepted.SnapshotRevision);
        Check(unmapped == accepted, "unknown exact relation cannot select");
        Check(StudioStatusSemantics.FromReceipt("Blocked") == StudioDisplayStatus.Blocked &&
              StudioStatusSemantics.FromReceipt("Stale") == StudioDisplayStatus.Stale &&
              !StudioStatusSemantics.ImpliesIndependentVerification(StudioDisplayStatus.StructuralOnly),
              "blocked/stale/structural are never hardware proof");

        using (WorkbenchLoadGate gate = new WorkbenchLoadGate())
        {
            WorkbenchLoadTicket manual = gate.Begin();
            Check(gate.TryBeginAutomatic() is null && gate.IsCurrent(manual),
                "watcher cannot preempt manual load");
            Check(gate.Cancel() && !gate.IsCurrent(manual) && manual.Token.IsCancellationRequested,
                "cancel invalidates ticket without replacing accepted workspace");
            gate.Complete(manual);
            WorkbenchLoadTicket? automatic = gate.TryBeginAutomatic();
            Check(automatic is not null && gate.IsCurrent(automatic),
                "automatic reload is admitted only without manual owner");
            WorkbenchLoadTicket secondManual = gate.Begin();
            Check(!gate.IsCurrent(automatic!) && gate.IsCurrent(secondManual),
                "manual request supersedes watcher");
            gate.Complete(automatic!);
            gate.Complete(secondManual);
        }

        output.WriteLine(failures == 0 ? "UX01 state smoke: PASS" :
            "UX01 state smoke: FAIL " + failures);
        return failures == 0 ? 0 : 1;
    }
}
