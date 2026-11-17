using CircuitWeave.Studio.WinUI.Components;

var checks = 0;
void Check(bool condition, string label)
{
    checks++;
    if (!condition) throw new Exception("FAIL: " + label);
    Console.WriteLine("PASS: " + label);
}

void Throws<T>(Action action, string label) where T : Exception
{
    try { action(); }
    catch (T) { Check(true, label); return; }
    Check(false, label);
}

// Component state snapshot, all existing panels and deterministic tab behavior.
var initial = WorkbenchNavigation.Initial;
Check(initial.ActiveTab == "Architecture" && initial.Tabs.Count == 1 &&
      initial.SnapshotRevision == 0, "initial immutable navigation snapshot");
Check(WorkbenchNavigation.AvailablePanels.Count == 11 &&
      WorkbenchNavigation.AvailablePanels.Contains("Retire Traces") &&
      WorkbenchNavigation.AvailablePanels.Contains("Source Map"),
    "all eleven legacy panels are exposed");

var state = initial.Navigate("Source Map").Navigate("SystemVerilog").Navigate("Waveforms");
Check(state.Tabs.SequenceEqual(["Architecture", "Source Map", "SystemVerilog", "Waveforms"]),
    "open independent ordered tabs");
Check(state.Navigate("Source Map").Tabs.Count == 4 &&
      state.Navigate("Source Map").ActiveTab == "Source Map",
    "reactivate existing tab without duplicate");

state = state.ReconcileSnapshot("project|a", ["top", "alu", "lane6"], "top");
var firstRevision = state.SnapshotRevision;
state = state.SelectNode("lane6", ["top", "alu", "lane6"], firstRevision);
Check(state.SelectedNodeId == "lane6" && firstRevision == 1,
    "valid node selection uses accepted snapshot epoch");

state = state.Navigate("Source Map").Close("Source Map");
Check(state.ActiveTab == "SystemVerilog" && state.SelectedNodeId == "lane6",
    "close active tab activates adjacent without losing selection");
state = state.Navigate("Source Map");
Check(state.ActiveTab == "Source Map" && state.SelectedNodeId == "lane6",
    "close/reopen retains valid selection");
Check(state.SelectNode("obsolete", ["top", "alu", "lane6"], state.SnapshotRevision)
      .SelectedNodeId == "lane6", "missing node ignored");

state = state.ReconcileSnapshot("project|a", ["top", "lane6"], "top");
Check(state.SelectedNodeId == "lane6" && state.SnapshotRevision == 2,
    "refresh same project retains selection but advances snapshot revision");
Check(state.SelectNode("top", ["top", "lane6"], firstRevision).SelectedNodeId == "lane6",
    "old UI callback ignored even when ID reused in new snapshot");
Check(state.SelectNode(null, ["top", "lane6"], firstRevision).SelectedNodeId == "lane6",
    "stale clear-selection event ignored");
state = state.SelectNode("top", ["top", "lane6"], state.SnapshotRevision);
Check(state.SelectedNodeId == "top",
    "new UI callback with matching revision may select node");
state = state.SelectNode("lane6", ["top", "lane6"], state.SnapshotRevision);
state = state.ReconcileSnapshot("project|a", ["top", "alu"], "top");
Check(state.SelectedNodeId == "top", "removed selection falls back to top");
state = state.ReconcileSnapshot("different-project|b", ["top", "alu"], "alu");
Check(state.SelectedNodeId == "alu", "project switch resets node selection");
state = state.ReconcileSnapshot("different-project|c", [], "absent");
Check(state.SelectedNodeId is null, "empty graph clears selection");

Check(state.Close("not-an-open-tab") == state, "unknown tab close is a no-op");
Check(WorkbenchNavigation.Initial.Close("Architecture").Tabs.SequenceEqual(["Architecture"]),
    "last tab close safely restores Architecture");
Check(!state.ShowExplorer(false).ExplorerVisible &&
      !state.ShowInspector(false).InspectorVisible,
    "responsive pane toggles preserve immutable state");
Throws<ArgumentOutOfRangeException>(() => state.Navigate("Forged Verification PASS"),
    "unknown panel rejected");
Throws<ArgumentException>(() => state.ReconcileSnapshot("", ["top"], "top"),
    "empty identity rejected");
Throws<ArgumentNullException>(() => state.SelectNode("top", null!, state.SnapshotRevision),
    "null visible-node set rejected");

// Malicious/missing/oversized display values never change imported source data.
var longText = new string('R', 100_000);
var clipped = WorkbenchPreview.Text(longText, 128);
var surrogateClipped = WorkbenchPreview.Text(new string('a', 15) + "🚀" + new string('b', 20), 16);
Check(surrogateClipped.StartsWith(new string('a', 15) + "\n", StringComparison.Ordinal) &&
      !surrogateClipped.Any(char.IsSurrogate), "preview must not split a Unicode surrogate pair");
Check(longText.Length == 100_000 && clipped.StartsWith(new string('R', 128)) &&
      clipped.Contains("UNQUALIFIED") && clipped.Length < 256,
    "long textual preview bounded without rewriting artifact");
Check(WorkbenchPreview.Text(null).Contains("NOT RUN") &&
      WorkbenchPreview.Text("0/1/X/Z") == "0/1/X/Z",
    "missing artifact explicit and 4-state values untouched");
Throws<ArgumentOutOfRangeException>(() => WorkbenchPreview.Text("abc", 8),
    "invalid preview limit rejected");

// User requests outrank automatic refresh; stale tickets can never commit.
// Important: CancellationToken must remain inspectable after its CTS.Dispose().
using (var gate = new WorkbenchLoadGate())
{
    Check(gate.IsAlive && !gate.Cancel(), "fresh gate has no request to cancel");
    var manual = gate.Begin();
    var originalToken = manual.Token;
    Check(manual.Origin == WorkbenchLoadOrigin.User && gate.IsCurrent(manual),
        "manual load owns active generation");
    Check(gate.TryBeginAutomatic() is null && gate.IsCurrent(manual),
        "watcher must not interrupt manual project open");

    var supersedingManual = gate.Begin();
    Check(originalToken.IsCancellationRequested && !gate.IsCurrent(manual) &&
          gate.IsCurrent(supersedingManual),
        "new deliberate open invalidates earlier manual load");
    gate.Complete(manual);
    Check(originalToken.IsCancellationRequested,
        "captured cancellation token readable after ticket CTS disposal");
    Check(gate.TryBeginAutomatic() is null && gate.IsCurrent(supersedingManual),
        "repeated watcher notifications never preempt manual refresh");
    gate.Complete(supersedingManual);
    Check(!gate.IsCurrent(supersedingManual), "completed ticket no longer current");

    var auto1 = gate.TryBeginAutomatic();
    Check(auto1 is not null && auto1.Origin == WorkbenchLoadOrigin.Watcher,
        "watcher can run after manual request completes");
    var auto2 = gate.TryBeginAutomatic();
    Check(auto2 is not null && auto1!.Token.IsCancellationRequested &&
          !gate.IsCurrent(auto1) && gate.IsCurrent(auto2),
        "watcher bursts latest-request-wins");
    var manualAgain = gate.Begin();
    Check(auto2!.Token.IsCancellationRequested && gate.IsCurrent(manualAgain),
        "manual request supersedes in-flight watcher refresh");
    gate.Complete(auto1);
    gate.Complete(auto2);
    Check(gate.IsCurrent(manualAgain), "old completion cannot revoke new owner");
    Check(gate.Cancel() && manualAgain.Token.IsCancellationRequested &&
          !gate.IsCurrent(manualAgain), "explicit Cancel invalidates active user load");
    gate.Complete(manualAgain);
    Check(!gate.Cancel(), "repeat Cancel is harmless");

    var onShutdown = gate.Begin();
    var stored = onShutdown.Token;
    gate.Dispose();
    Check(!gate.IsAlive && stored.IsCancellationRequested &&
          !gate.IsCurrent(onShutdown), "dispose cancels in-flight request and rejects late result");
    gate.Complete(onShutdown);
    Check(stored.IsCancellationRequested, "token remains readable after window disposal");
    Check(gate.TryBeginAutomatic() is null, "disposed watcher cannot start new work");
    Throws<ObjectDisposedException>(() => gate.Begin(), "disposed user load refused");
}

Console.WriteLine($"S06 workbench state audit smoke: {checks} checks PASS");
