using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.State;

int checks = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new InvalidOperationException(description);
    checks++;
}
var docs = DocumentWorkspace.Initial.NewSnapshot("project")
    .Open(WorkbenchView.Sources).Open(WorkbenchView.Hwir);
var back = (docs with { StageSecondary = WorkbenchView.Sources }).Back();
Check(back.Active == WorkbenchView.Sources && back.StageSecondary is null, "Back clears duplicate split");
var forward = (back with { StageSecondary = WorkbenchView.Hwir }).Forward();
Check(forward.Active == WorkbenchView.Hwir && forward.StageSecondary is null, "Forward clears duplicate split");
var close = (docs with { StageSecondary = WorkbenchView.Sources }).Close(WorkbenchView.Hwir);
Check(close.Active == WorkbenchView.Sources && close.StageSecondary is null, "MRU fallback clears duplicate split");
string shaA = new('a', 64), shaB = new('b', 64);
var a = new StudioArtifactReference("a", StudioArtifactKind.SystemVerilog, "a.sv", shaA, 10);
var b = new StudioArtifactReference("b", StudioArtifactKind.SystemVerilog, "b.sv", shaB, 11);
StudioWorkspaceSession Session(string id) => new("TEST-ONLY/project.json",
    new StudioProjectManifest(StudioContractVersions.Project, id, "TEST-ONLY", [a, b]),
    new StudioGraphSnapshot(StudioContractVersions.Graph, id, "top", "TEST-ONLY", [], []),
    [new(a, "TEST-ONLY/a.sv", shaA, true, 10),
     new(b, "TEST-ONLY/b.sv", shaB, true, 11)],
    null, null, null, null, []);
var session = Session("project");
var keyA = ArtifactDocumentIdentity.Capture(session, docs.Revision, session.Artifacts[0])!;
var keyB = ArtifactDocumentIdentity.Capture(session, docs.Revision, session.Artifacts[1])!;
var mixed = docs.OpenArtifact(session, keyA).OpenArtifact(session, keyB);
Check(mixed.ActiveArtifact == keyB && mixed.Artifacts.Tabs.Count == 2, "exact accepted documents");
var stageSplit = mixed.Activate(WorkbenchView.Hwir).ToggleStageSplit();
Check(stageSplit.StageSecondary is not null && stageSplit.Artifacts.Secondary is null, "stage split");
var artifactSplit = stageSplit.ShowSecondaryArtifact(keyA);
Check(artifactSplit.StageSecondary is null && artifactSplit.Artifacts.Secondary == keyA, "artifact replaces stage split");
var stageAgain = artifactSplit.ToggleStageSplit();
Check(stageAgain.StageSecondary is not null && stageAgain.Artifacts.Secondary is null, "stage replaces artifact split");
var toggled = stageAgain.ToggleArtifactSplit();
Check(toggled.StageSecondary is null && toggled.Artifacts.Secondary is not null, "toggle exclusivity");
var invalid = keyA with { Sha256 = new string('c', 64) };
Check(ReferenceEquals(mixed.OpenArtifact(session, invalid), mixed) &&
    ReferenceEquals(mixed.ActivateArtifact(session, invalid), mixed), "invalid digest true no-op");
var foreignSession = Session("foreign");
var foreign = ArtifactDocumentIdentity.Capture(foreignSession, docs.Revision, foreignSession.Artifacts[0])!;
Check(ReferenceEquals(mixed.OpenArtifact(foreignSession, foreign), mixed) &&
    ReferenceEquals(mixed.ActivateArtifact(foreignSession, foreign), mixed), "foreign session cannot enter workspace");
Check(ReferenceEquals(mixed.PinArtifact(foreign), mixed) &&
    ReferenceEquals(mixed.MoveArtifact(foreign, 0), mixed) &&
    ReferenceEquals(mixed.ShowSecondaryArtifact(foreign), mixed) &&
    ReferenceEquals(mixed.SelectArtifactLine(foreign, 1, 10), mixed), "foreign callbacks are no-op");
var stage = mixed.Activate(mixed.Active);
Check(stage.ActiveArtifact is null && stage.BackHistory.SequenceEqual(mixed.BackHistory) &&
    stage.ForwardHistory.SequenceEqual(mixed.ForwardHistory), "return to underlying stage avoids self history");
var pinned = mixed.PinArtifact(keyB);
Check(ReferenceEquals(pinned.CloseArtifact(keyB), pinned), "pinned close no-op");
var line = mixed.SelectArtifactLine(keyB, 4, 10);
Check(line.Artifacts.LineFor(keyB) == 4 &&
    ReferenceEquals(line.SelectArtifactLine(keyB, 4, 10), line) &&
    ReferenceEquals(line.SelectArtifactLine(keyB, 11, 10), line), "bounded line selection");
var next = mixed.NewSnapshot("project");
Check(next.Artifacts.Tabs.Count == 0 && next.StageSecondary is null &&
    ReferenceEquals(next.OpenArtifact(session, keyA), next), "new revision retires old keys");
Check(DocumentSplitViewport.Measure(double.NaN) == 0 &&
    DocumentSplitViewport.Measure(double.PositiveInfinity) == 0 &&
    DocumentSplitViewport.Measure(-5) == 0, "invalid viewport");
Check(!DocumentSplitViewport.Resolve(759, 50).Fits, "narrow viewport hides secondary");
foreach (int width in new[] { 760, 800, 900, 1200, 1920, int.MaxValue })
foreach (int preferred in new[] { int.MinValue, 30, 50, 70, int.MaxValue })
{
    var layout = DocumentSplitViewport.Resolve(width, preferred);
    Check(layout.Fits && layout.PrimaryWidth >= DocumentSplitViewport.MinimumPaneWidth &&
        width - layout.PrimaryWidth >= DocumentSplitViewport.MinimumPaneWidth &&
        layout.EffectivePercent >= 30 && layout.EffectivePercent <= 70, "bounded panes without overflow");
}
Check(DocumentSplitViewport.Resolve(1200, 50).PrimaryWidth == 600, "equal reset");
Console.WriteLine($"Document workspace synthetic state and viewport: {checks} checks passed; native focus/resize NotRun.");
