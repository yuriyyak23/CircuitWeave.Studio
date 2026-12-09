using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;

internal static class BindingMatrixLayoutSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Binding matrix layout smoke: " + name);
        }

        Check(BindingMatrixLayoutProjection.ForWidth(420) == BindingMatrixLayoutMode.Compact &&
            BindingMatrixLayoutProjection.ForWidth(759.9) == BindingMatrixLayoutMode.Compact,
            "narrow matrix uses stacked contract cards");
        Check(BindingMatrixLayoutProjection.ForWidth(760) == BindingMatrixLayoutMode.Wide &&
            BindingMatrixLayoutProjection.ForWidth(1200) == BindingMatrixLayoutMode.Wide,
            "threshold and wide matrix preserve sortable table");
        Check(BindingMatrixLayoutProjection.ForWidth(double.NaN) == BindingMatrixLayoutMode.Wide &&
            BindingMatrixLayoutProjection.ForWidth(double.PositiveInfinity) == BindingMatrixLayoutMode.Wide,
            "invalid width keeps stable layout");
        var compact = BindingMatrixLayoutMode.Compact;
        var wide = BindingMatrixLayoutMode.Wide;
        Check(BindingMatrixLayoutProjection.ResolveWidth(759.75, wide) == compact,
            "fractional crossing from wide to compact is not suppressed");
        Check(BindingMatrixLayoutProjection.ResolveWidth(760.0, compact) == wide &&
            BindingMatrixLayoutProjection.ResolveWidth(760.25, compact) == wide,
            "fractional crossing back to wide includes exact boundary");
        Check(BindingMatrixLayoutProjection.ResolveWidth(759.99, compact) == compact &&
            BindingMatrixLayoutProjection.ResolveWidth(760.01, wide) == wide,
            "valid measurements within the current mode keep the layout");
        foreach (double invalid in new[] { 0d, -1d, double.NaN,
                     double.NegativeInfinity, double.PositiveInfinity })
        {
            Check(BindingMatrixLayoutProjection.ResolveWidth(invalid, compact) == compact &&
                BindingMatrixLayoutProjection.ResolveWidth(invalid, wide) == wide,
                "invalid/unmeasured width preserves either previously measured layout");
        }
        var stacked = new BindingWorkspaceLayout(wide, true);
        var sideBySide = new BindingWorkspaceLayout(wide, false);
        Check(BindingMatrixLayoutProjection.ResolveWorkspace(420, sideBySide) ==
            new BindingWorkspaceLayout(compact, true), "narrow matrix and triage stack");
        Check(BindingMatrixLayoutProjection.ResolveWorkspace(760, sideBySide) == stacked &&
            BindingMatrixLayoutProjection.ResolveWorkspace(900, sideBySide) == stacked,
            "wide matrix does not imply enough room for both triage panels");
        Check(BindingMatrixLayoutProjection.ResolveWorkspace(999.99, sideBySide) == stacked &&
            BindingMatrixLayoutProjection.ResolveWorkspace(1000, stacked) == sideBySide,
            "triage uses its own exact fractional boundary");
        Check(BindingMatrixLayoutProjection.ResolveWorkspace(1200, stacked) == sideBySide,
            "wide triage keeps both columns");
        foreach (double invalid in new[] { 0d, -1d, double.NaN,
                     double.NegativeInfinity, double.PositiveInfinity })
        {
            Check(BindingMatrixLayoutProjection.ResolveWorkspace(invalid, stacked) == stacked &&
                BindingMatrixLayoutProjection.ResolveWorkspace(invalid, sideBySide) == sideBySide &&
                BindingMatrixLayoutProjection.ResolveWorkspace(invalid, new(compact, true)) ==
                    new BindingWorkspaceLayout(compact, true),
                "unmeasured size retains both layout decisions");
        }
        Check(BindingMatrixLayoutProjection.DeclaredTiming(0, 1) == ("0", "1"),
            "zero latency and declared II are preserved independently");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(3, 1) == ("3", "1") &&
            BindingMatrixLayoutProjection.DeclaredTiming(3, 5) == ("3", "5"),
            "II is not inferred from latency or clamped to it");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(3, null) == ("3", "N/A"),
            "missing II remains unavailable");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(null, 2) == ("N/A", "2"),
            "missing latency does not erase the declared II");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(null, null) == ("N/A", "N/A"),
            "missing timing declarations do not become zero or one");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(int.MaxValue, int.MaxValue) ==
            ("2147483647", "2147483647"), "large declared values remain exact");
        string a = new('a', 64), b = new('b', 64);
        var firstRef = new StudioArtifactReference("first", StudioArtifactKind.HardwareBindings,
            "first.json", a, 120);
        var secondRef = new StudioArtifactReference("second", StudioArtifactKind.HardwareBindings,
            "second.json", b, 130);
        var first = new StudioArtifactInspection(firstRef, "first.json", a, true, 120);
        var second = new StudioArtifactInspection(secondRef, "second.json", b, true, 130);
        var project = new StudioProjectManifest(StudioContractVersions.Project, "fixture",
            "TEST ONLY", [firstRef, secondRef]);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture",
            "none", "fixture", [], []);
        var session = new StudioWorkspaceSession("studio.project.json",
            project, graph, [first, second], null, null, null, null, []);
        StudioArtifactInspection[] items = [first, second];
        var selection = new BindingArtifactPickerSelection(session, 3, second);
        Check(BindingArtifactPickerSelection.SelectedIndex(session, 3, items, null) == 0 &&
            BindingArtifactPickerSelection.AtIndex(items, 0) is null,
            "multiple candidates never select the first implicitly");
        Check(BindingArtifactPickerSelection.SelectedIndex(session, 3, items, selection) == 2 &&
            ReferenceEquals(BindingArtifactPickerSelection.AtIndex(items, 2), second),
            "explicit choice resolves the exact accepted inspection");
        Check(BindingArtifactPickerSelection.SelectedIndex(session, 3, [second, first], selection) == 1,
            "reordered inventory preserves identity, not position");
        Check(BindingArtifactPickerSelection.SelectedIndex(session, 3, [first, second with { }], selection) == 0,
            "replaced inspection is not the previous explicit choice");
        Check(BindingArtifactPickerSelection.SelectedIndex(session with { }, 3, items, selection) == 0,
            "same revision and equal session facts do not preserve old selection");
        Check(BindingArtifactPickerSelection.SelectedIndex(session, 4, items, selection) == 0,
            "revision change invalidates explicit choice");
        Check(BindingArtifactPickerSelection.SelectedIndex(session, 3, [second, second], selection) == 0,
            "ambiguous reference does not resolve a selection");
        Check(BindingArtifactPickerSelection.AtIndex(items, -1) is null &&
            BindingArtifactPickerSelection.AtIndex(items, 3) is null &&
            BindingArtifactPickerSelection.AtIndex(items, int.MinValue) is null &&
            BindingArtifactPickerSelection.AtIndex(items, int.MaxValue) is null,
            "invalid indices never clamp to a real candidate");
        Check(BindingArtifactPickerSelection.SelectedIndex(session, 3, [first], null) == 0 &&
            ReferenceEquals(BindingArtifactPickerSelection.AtIndex([first], 0), first) &&
            BindingArtifactPickerSelection.AtIndex([first], 1) is null,
            "single candidate remains unambiguous");
        Check(BindingArtifactPickerSelection.AtIndex([], 0) is null,
            "absent optional lock never becomes a candidate");
        StudioArtifactInspection[] oversized = Enumerable.Repeat(first,
            BindingArtifactSelection.MaxSelectable + 1).ToArray();
        Check(BindingArtifactPickerSelection.SelectedIndex(session, 3, oversized, selection) == 0 &&
            BindingArtifactPickerSelection.AtIndex(oversized, 1) is null,
            "oversized inventory refuses presentation selection");
        return checks;
    }
}
