using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.State;

int count = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new InvalidOperationException(description);
    count++;
}
string sha = new('a', 64);
var a = new StudioArtifactReference("a", StudioArtifactKind.SystemVerilog, "a.sv", sha, 10);
var session = new StudioWorkspaceSession("TEST-ONLY/project.json",
    new StudioProjectManifest(StudioContractVersions.Project, "project", "TEST-ONLY", [a]),
    new StudioGraphSnapshot(StudioContractVersions.Graph, "project", "top", "TEST-ONLY", [], []),
    [new(a, "TEST-ONLY/a.sv", sha, true, 10)], null, null, null, null, []);
var key = ArtifactDocumentIdentity.Capture(session, 1, session.Artifacts[0])!;
var request = new ArtifactDocumentViewRequest(session, 1, key);
Check(request.IsCurrent(session, 1, key, false), "exact session revision and key");
Check(!request.IsCurrent(session, 1, key, true), "stale");
Check(!request.IsCurrent(session with { }, 1, key, false), "equal but distinct session");
Check(!request.IsCurrent(session, 2, key, false), "different revision");
Check(!request.IsCurrent(session, 1, key with { ArtifactId = "b" }, false), "different artifact");
Check(!request.IsCurrent(session, 1, key with { Sha256 = new string('b', 64) }, false), "different digest");
Check(!request.IsCurrent(session, 1, key with { ViewKind = "Mlir" }, false), "different kind");
Check(!request.IsCurrent(null, 1, key, false), "retired session");
var retry = new ArtifactDocumentViewRequest(session, 1, key);
Check(!ReferenceEquals(retry, request) && retry.IsCurrent(session, 1, key, false),
    "retry uses fresh request identity for same admitted context");
Console.WriteLine($"Artifact document synthetic scope: {count} checks passed; native focus/reader lifecycle NotRun.");
