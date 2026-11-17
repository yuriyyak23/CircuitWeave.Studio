using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using System.Text.Json;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// Built-in semantic smoke with no WinUI window or external artifacts.
/// Invoke --ux02-self-test on Windows. It does NOT substitute for UIA,
/// keyboard focus, Narrator, high-contrast, DPI or real-snapshot testing.
/// </summary>
internal static class Ux02Smoke
{
    internal static int Run(TextWriter output)
    {
        int failed = 0;
        void Check(bool condition, string scenario)
        {
            output.WriteLine((condition ? "PASS " : "FAIL ") + scenario);
            if (!condition) failed++;
        }

        string snapshotA = new string('A', 64);
        string snapshotB = new string('B', 64);
        string artifactDigest = new string('c', 64);
        WorkbenchDocuments initial = WorkbenchDocuments.Initial.Reconcile(snapshotA, 1);
        Check(initial.Active.ViewKind == "Architecture" &&
              WorkbenchNavigation.AvailablePanels.Count == 13 &&
              initial.Tabs.Count == 1, "all 13 views remain available and initial tab is real");
        Check(initial.View("unsupported").IsValid == false &&
              initial.Navigate(initial.View("unsupported")) == initial,
              "view names are closed catalog, not commands");

        (string Label, string Code)[] toolCommands = WorkbenchPaletteCommands.Search(
            WorkbenchNavigation.AvailablePanels, "Tools");
        bool toolCommandFound = toolCommands.Any(c =>
            c.Code == WorkbenchPaletteCommands.ToolCenterCode &&
            c.Label.Contains("Tool Center", StringComparison.Ordinal));
        int toolCenterOpens = 0;
        bool dispatchedToolCenter = WorkbenchPaletteCommands.DispatchToolCenter(
            WorkbenchPaletteCommands.ToolCenterCode, () => toolCenterOpens++);
        Check(toolCommandFound && dispatchedToolCenter && toolCenterOpens == 1,
            "command palette search exposes Tool Center and dispatches its UI-only route once");
        int unsupportedToolCenterOpens = 0;
        Check(!WorkbenchPaletteCommands.DispatchToolCenter("@run", () => unsupportedToolCenterOpens++) &&
              unsupportedToolCenterOpens == 0,
            "unknown palette commands cannot dispatch Tool Center");

        WorkbenchDocuments all = initial;
        foreach (string name in WorkbenchNavigation.AvailablePanels)
            all = all.Navigate(all.View(name));
        Check(all.Tabs.Count == 13 && all.Tabs.All(t => t.Key.IsCurrent(snapshotA, 1)),
            "13 independently keyed tabs open");

        WorkbenchDocumentKey hw = all.View("HWIR Graph");
        WorkbenchDocumentKey artifactA = new WorkbenchDocumentKey("HWIR Graph", snapshotA, 1,
            "hwir-one", artifactDigest);
        WorkbenchDocumentKey artifactB = new WorkbenchDocumentKey("HWIR Graph", snapshotA, 1,
            "hwir-two", artifactDigest);
        all = all.Navigate(artifactA).Navigate(artifactB);
        Check(all.Tabs.Count == WorkbenchNavigation.AvailablePanels.Count + 2 &&
              artifactA.UiKey != artifactB.UiKey,
            "two admitted artifact identities do not collapse by display name");
        all = all.Pin(artifactA);
        Check(all.Close(artifactA).Tabs.Count == WorkbenchNavigation.AvailablePanels.Count + 2 &&
              all.Tabs.First(t => t.Key == artifactA).Pinned,
            "pinned document resists accidental close");
        all = all.Pin(artifactA).Close(artifactA);
        Check(all.Tabs.Count == WorkbenchNavigation.AvailablePanels.Count + 1 &&
              !all.Tabs.Any(t => t.Key == artifactA),
            "unpin permits close");
        int before = all.Tabs.ToList().FindIndex(t => t.Key == hw);
        all = all.Move(hw, 1);
        int after = all.Tabs.ToList().FindIndex(t => t.Key == hw);
        Check(after == before + 1 && all.Active == artifactB,
            "ordered tab move does not change selected identity");

        all = all.ToggleSplit().ShowSecondary(hw);
        Check(all.IsSplit && all.Secondary == hw && all.Active == artifactB,
            "two view identities can coexist in split layout");
        all = all.ToggleSplit();
        Check(!all.IsSplit && all.Secondary is null, "split teardown is reversible");
        WorkbenchDocuments rightIsolated = all.ToggleSplit()
            .SelectSecondary("right-node", ["right-node", "left-node"], 1);
        Check(rightIsolated.SecondarySelectionId == "right-node" &&
              rightIsolated.Active == all.Active &&
              rightIsolated.SelectSecondary("left-node", ["left-node"], 0) == rightIsolated,
            "secondary node selection is independent and rejects stale revision callbacks");
        Check(rightIsolated.Reconcile(snapshotA, 2).SecondarySelectionId is null &&
              rightIsolated.Reconcile(snapshotB, 2).SecondarySelectionId is null,
            "secondary node identity cannot survive watcher or project changes");
        WorkbenchDocuments selectedAsRight = rightIsolated.Activate(rightIsolated.Secondary!);
        Check(!selectedAsRight.IsSplit ||
              selectedAsRight.Secondary != selectedAsRight.Active,
            "promoting secondary tab never renders duplicate panes for one active identity");
        WorkbenchDocuments ordered = all.MoveToIndex(artifactB, 0);
        Check(ordered.Tabs[0].Key == artifactB &&
              ordered.Active == artifactB &&
              ordered.Tabs.Select(t => t.Key).Distinct().Count() == all.Tabs.Count,
            "native drag reorders by stable key without changing active identity");


        WorkbenchDocuments route = initial.Navigate(initial.View("HWIR Graph"))
            .Navigate(initial.View("Source Map"));
        WorkbenchDocuments selected = route.Activate(route.View("HWIR Graph"));
        Check(selected.Back.Count == route.Back.Count && selected.Active.ViewKind == "HWIR Graph",
            "tab activation is independent of route history");
        WorkbenchDocuments prior = selected.GoBack();
        Check(prior.Active.ViewKind == "Architecture", "Back skips identical active route");
        Check(prior.GoForward().Active.ViewKind == "HWIR Graph",
            "Forward recovers route without creating a proof link");
        Check(route.CycleMru().Active.ViewKind == "HWIR Graph" &&
              route.CycleMru(reverse: true).Active.ViewKind == "Architecture",
            "Ctrl+Tab and Ctrl+Shift+Tab cycle MRU in opposite directions");

        WorkbenchDocuments favorite = route.ToggleFavorite(route.View("HWIR Graph"));
        Check(favorite.Favorites.Count == 1 &&
              favorite.ToggleFavorite(route.View("HWIR Graph")).Favorites.Count == 0,
            "favorites toggle without mutating published data");

        WorkbenchDocumentKey objectFavoriteKey = route.View("Architecture") with { SelectionId = "exact-graph-node" };
        WorkbenchDocuments objectFavorites = route.ToggleFavorite(objectFavoriteKey);
        Check(objectFavorites.Favorites.Contains(objectFavoriteKey) &&
              objectFavorites.Reconcile(snapshotB, 2).Favorites.Count == 0,
            "object favorites are scoped to exact workspace/revision, not node display name");
        Check(WorkbenchLayoutStore.Parse(WorkbenchLayoutStore.Serialize(objectFavorites),
            snapshotA, 1, new Dictionary<string, WorkbenchInspectedArtifact>())?.Favorites.Count == 0,
            "object favorite without an admitted graph node is dropped, not name-restored");
        Check(WorkbenchLayoutStore.Parse(WorkbenchLayoutStore.Serialize(objectFavorites),
            snapshotA, 1, new Dictionary<string, WorkbenchInspectedArtifact>(),
            new HashSet<string>(["exact-graph-node"], StringComparer.Ordinal))
                ?.Favorites.Contains(objectFavoriteKey) == true,
            "same admitted revision and exact graph-node ID restore object favorite");
        Check(WorkbenchLayoutStore.Parse(WorkbenchLayoutStore.Serialize(objectFavorites),
            snapshotA, 1, new Dictionary<string, WorkbenchInspectedArtifact>(),
            new HashSet<string>(["same-display-name-different-id"], StringComparer.Ordinal))
                ?.Favorites.Count == 0,
            "same display label but different graph-node ID cannot restore favorite");

        WorkbenchDocumentKey staleKey = new WorkbenchDocumentKey("HWIR Graph", snapshotA, 1, "x", artifactDigest);
        WorkbenchDocuments refreshed = all.Reconcile(snapshotA, 2);
        Check(refreshed.Tabs.All(t => t.Key.ArtifactId is null &&
             t.Key.SnapshotRevision == 2) &&
             refreshed.Back.Count == 0 && refreshed.Forward.Count == 0 &&
             refreshed.Favorites.Count == 0 && refreshed.Secondary is null &&
             refreshed.Navigate(staleKey) == refreshed,
             "watcher revision switch clears artifact selection/history across epochs");
        WorkbenchDocuments swapped = all.Reconcile(snapshotB, 2);
        Check(swapped.Tabs.Count == 1 && swapped.Active.ViewKind == "Architecture" &&
              swapped.Activate(staleKey) == swapped,
              "different project digest drops all selection and artifact keys");

        WorkbenchDocuments empty = initial.Close(initial.Active);
        Check(empty.Tabs.Count == 1 && empty.Active.ViewKind == "Architecture",
            "closing last document retains safe Architecture fallback");

        string serialized = WorkbenchLayoutStore.Serialize(favorite);
        WorkbenchDocuments? restored = WorkbenchLayoutStore.Parse(serialized, snapshotA, 1,
            new Dictionary<string, WorkbenchInspectedArtifact>());
        Check(restored is not null && restored.Active.ViewKind == favorite.Active.ViewKind &&
              restored.Favorites.Count == 1 && restored.Favorites[0].ViewKind == "HWIR Graph" &&
              restored.Back.Count == 0 && restored.Forward.Count == 0,
            "schema-v1 local layout restores views/favorites but not history or evidence");
        Check(WorkbenchLayoutStore.Parse(serialized, snapshotB, 1,
            new Dictionary<string, WorkbenchInspectedArtifact>()) is null,
            "different project identity cannot restore preferences");
        string wrongVersion = serialized.Replace("\"version\":1", "\"version\":99",
            StringComparison.Ordinal);
        Check(WorkbenchLayoutStore.Parse(wrongVersion, snapshotA, 1,
            new Dictionary<string, WorkbenchInspectedArtifact>()) is null,
            "unknown schema version refused");

        WorkbenchDocuments savedArtifactFavorite = route.ToggleFavorite(artifactA);
        Check(WorkbenchLayoutStore.Parse(WorkbenchLayoutStore.Serialize(savedArtifactFavorite),
            snapshotA, 1,
            new Dictionary<string, WorkbenchInspectedArtifact>
                { ["hwir-one"] = new(StudioArtifactKind.HardwareIr, artifactDigest) })
                ?.Favorites.Contains(artifactA) == true,
            "artifact favorite restored only with exact inspected kind and hash");
        Check(WorkbenchLayoutStore.Parse(WorkbenchLayoutStore.Serialize(savedArtifactFavorite),
            snapshotA, 1,
            new Dictionary<string, WorkbenchInspectedArtifact>
                { ["hwir-one"] = new(StudioArtifactKind.FstWaveform, artifactDigest) })
                ?.Favorites.Count == 0,
            "incompatible artifact kind drops saved favorite without opening file");

        WorkbenchDocuments withArtifact = initial.Navigate(artifactA);
        string artifactJson = WorkbenchLayoutStore.Serialize(withArtifact);
        Dictionary<string, WorkbenchInspectedArtifact> admitted = new Dictionary<string, WorkbenchInspectedArtifact>
        {
            ["hwir-one"] = new(StudioArtifactKind.HardwareIr, artifactDigest)
        };
        Check(WorkbenchLayoutStore.Parse(artifactJson, snapshotA, 1, admitted)
            ?.Tabs.Any(t => t.Key == artifactA) == true,
            "inspected matching artifact digest restores read-only tab");
        Check(WorkbenchLayoutStore.Parse(artifactJson, snapshotA, 1,
            new Dictionary<string, WorkbenchInspectedArtifact>
            { ["hwir-one"] = new(StudioArtifactKind.HardwareIr, snapshotB) }) is null,
            "mismatched artifact hash refuses restoration even when ID matches");
        Check(WorkbenchLayoutStore.Parse(artifactJson, snapshotA, 1,
            new Dictionary<string, WorkbenchInspectedArtifact>()) is null,
            "absent inspected artifact refuses restoration");
        Check(WorkbenchLayoutStore.Parse(artifactJson, snapshotA, 1,
            new Dictionary<string, WorkbenchInspectedArtifact>
            { ["hwir-one"] = new(StudioArtifactKind.VcdWaveform, artifactDigest) }) is null,
            "matching artifact SHA cannot restore a waveform as an HWIR view");
        Check(WorkbenchLayoutStore.ScopedPreferencePath(snapshotA) is { } pathA &&
              WorkbenchLayoutStore.ScopedPreferencePath(snapshotB) is { } pathB &&
              !string.Equals(pathA, pathB, StringComparison.Ordinal) &&
              WorkbenchLayoutStore.ScopedPreferencePath("../evil") is null &&
              WorkbenchLayoutStore.ScopedPreferencePath(new string('a', 64) + "/x") is null,
            "layout filenames are distinct per accepted stamp and cannot traverse directories");

        Check(WorkbenchLayoutStore.Parse("{broken", snapshotA, 1, admitted) is null &&
              WorkbenchLayoutStore.Parse(new string('x', WorkbenchLayoutStore.MaxBytes + 1),
                  snapshotA, 1, admitted) is null,
            "corrupt/oversized preferences fail closed");

        StudioArtifactInspection inspectedSv = new StudioArtifactInspection(
            new StudioArtifactReference("sv-a", StudioArtifactKind.SystemVerilog,
                "captured/a.sv", artifactDigest), "inspected/a.sv",
            artifactDigest, true, 32);
        StudioArtifactInspection inspectedOther = new StudioArtifactInspection(
            new StudioArtifactReference("sv-b", StudioArtifactKind.SystemVerilog,
                "captured/b.sv", artifactDigest), "inspected/b.sv",
            artifactDigest, true, 32);
        StudioWorkspaceSession session = new StudioWorkspaceSession(
            "accepted/project.json",
            new StudioProjectManifest(StudioContractVersions.Project, "p", "Published",
                [inspectedSv.Artifact, inspectedOther.Artifact]),
            new StudioGraphSnapshot(StudioContractVersions.Graph, "g", "top", "Graph",
                [], []),
            [inspectedSv, inspectedOther], null, null, null, null, [],
            RtlPreviews: [new StudioRtlPreview("sv-a", "inspected/a.sv",
                artifactDigest, true, 32, "module exact; endmodule", null)]);
        WorkbenchDocumentKey svKey = new WorkbenchDocumentKey("SystemVerilog", snapshotA, 1,
            "sv-a", artifactDigest);
        WorkbenchArtifactDisplay matched = WorkbenchArtifactDocumentProjection.Describe(session, svKey, false);
        Check(matched.Admitted && matched.Preview == "module exact; endmodule" &&
              matched.Status == "StructuralOnly",
            "artifact tab shows only exact inspected decoded RTL preview");
        WorkbenchArtifactDisplay unrelated = WorkbenchArtifactDocumentProjection.Describe(session,
            svKey with { ArtifactId = "sv-b" }, false);
        Check(unrelated.Admitted && unrelated.Preview is null &&
              unrelated.Status.Contains("NoData", StringComparison.Ordinal),
            "second same-type artifact never borrows another artifact preview");
        Check(!WorkbenchArtifactDocumentProjection.Describe(session,
                svKey with { ArtifactSha256 = snapshotB }, false).Admitted &&
              !WorkbenchArtifactDocumentProjection.Describe(session,
                svKey with { ViewKind = "HWIR Graph" }, false).Admitted &&
              !WorkbenchArtifactDocumentProjection.Describe(session, svKey, true).Admitted,
            "wrong bytes/kind/stale session refuse per-artifact content");

        using JsonDocument doc = JsonDocument.Parse(serialized);
        Check(!serialized.Contains("Process.Start", StringComparison.Ordinal) &&
              !serialized.Contains("http:", StringComparison.Ordinal) &&
              doc.RootElement.GetProperty("tabs").EnumerateArray()
                .All(t => t.TryGetProperty("view", out _)),
            "serialized layout contains only declarative whitelisted view selectors");

        output.WriteLine(failed == 0 ? "UX02 semantic smoke: PASS" :
            "UX02 semantic smoke: FAIL " + failed);
        return failed == 0 ? 0 : 1;
    }
}
