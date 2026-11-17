using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Integrations;

int checks = 0;
void Check(bool ok, string name)
{
    checks++;
    if (!ok) throw new InvalidOperationException("UIv2 smoke failed: " + name);
}
Check(StageCatalog.All.Count == 8, "stage count");
Check(StageCatalog.All.Select(s => s.View).Distinct().Count() == 8, "unique routes");
Check(StageCatalog.All.Select(s => s.Id).SequenceEqual(Enum.GetValues<StageId>()), "stage order");
Check(StageCatalog.All.All(s => s.Tools.Length > 0), "tool labels");
Check(ToolRouteCatalog.All.Any(t => t.Id == "gtkwave"), "viewer route inventory");
var docs = DocumentWorkspace.Initial;
Check(docs.Active == WorkbenchView.Overview, "overview initial");
docs = docs.Open(WorkbenchView.Hwir).Open(WorkbenchView.Rtl);
Check(docs.Tabs.Count == 3 && docs.Active == WorkbenchView.Rtl, "opened documents");
docs = docs.Close(WorkbenchView.Hwir);
Check(docs.Tabs.Count == 2 && docs.Active == WorkbenchView.Rtl, "close another tab");
docs = docs.Close(WorkbenchView.Overview);
Check(docs.Tabs.Contains(WorkbenchView.Overview), "overview permanent");
var next = docs.NewSnapshot();
Check(next.Tabs.Count == 1 && next.Revision == docs.Revision + 1, "revision reset");
foreach (var status in Enum.GetValues<DisplayTrust>())
    Check(!TrustPresentation.GrantsHardwareVerification(status), "no proof: " + status);
Check(!UiSafetyPolicy.CanExecuteExternalTools && !UiSafetyPolicy.CanCompileSources, "no executor");
Check(!UiSafetyPolicy.CanVerifyHardware, "no proof grant");
Check(UiSafetyPolicy.Preview(new string('x', 100), 20).Length > 20, "bounded preview");
Check(new UiLayoutState(ExplorerWidth: 999).Normalize().ExplorerWidth == 480, "layout bounds");
Check(new SelectionIdentity("p", 2, "n").IsCurrent("p", 2, ["n"]), "exact node");
Check(!new SelectionIdentity("p", 2, "n").IsCurrent("p", 3, ["n"]), "old selection");
Check(!new ArtifactDocumentIdentity("p", 2, "a", new string('1',64))
    .IsCurrent("p", 2, "a", new string('2',64)), "wrong artifact digest");
using var gate = new ProjectLoadGate();
var t1 = gate.Begin();
Check(gate.IsCurrent(t1.Epoch, t1.Token), "active load");
var t2 = gate.Begin();
Check(!gate.IsCurrent(t1.Epoch, t1.Token) && gate.IsCurrent(t2.Epoch, t2.Token),
    "superseded load");
gate.Cancel();
Check(!gate.IsCurrent(t2.Epoch, t2.Token), "cancelled load");
PhysicalWorkspaceSmoke.Run(Check);
Console.WriteLine("UIv2 pure contract smoke: " + checks + " checks passed (no Windows GUI tested).");
