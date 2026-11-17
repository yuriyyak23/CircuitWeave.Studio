// SPDX-License-Identifier: GPL-3.0-only
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Components;

static void Check(bool passed, string description)
{
    if (!passed) throw new Exception("UX09 invariant failed: " + description);
}

const string raw = "Raw PASS:\r\nCompletedUnqualified — NOT A PROOF";
string digest = new string('a', 64);
string other = new string('b', 64);
var project = new StudioProjectManifest(StudioContractVersions.Project, "project", "Fixture",
    [], DefaultGraphArtifactId: "hwir");
var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "snapshot", "top",
    "Fixture", [], [], Trust: StudioDocumentTrust.StructuralOnly);
var hwir = new StudioArtifactInspection(
    new StudioArtifactReference("hwir", StudioArtifactKind.HardwareIr, "snapshots/hwir.json", digest),
    "/fixture/snapshots/hwir.json", digest, true, 100);
var report = new StudioArtifactInspection(
    new StudioArtifactReference("report", StudioArtifactKind.VerificationReport,
        "reports/formal.log", digest), "/fixture/reports/formal.log", digest, true, 101);
var sidecar = new StudioPublishedBuildState("cwstudio.build-state/v1", "project", "build1",
    "candidateOnly", digest, null, null, "target", "family", "backend", null,
    [new StudioPublishedStage("formal", "completed", raw),
     new StudioPublishedStage("security", "refused", "reason from producer"),
     new StudioPublishedStage("simulation", "notRun", "not started")],
    "candidateOnly");

StudioWorkspaceSession Session(
    IReadOnlyList<StudioArtifactInspection>? artifacts = null,
    StudioPublishedBuildState? build = null,
    IReadOnlyList<string>? diagnostics = null) =>
    new("/fixture/studio.project.json", project, graph, artifacts ?? [],
        null, null, null, null, diagnostics ?? [], BuildState: build);

// Accepted identities do NOT confer formal qualification.
var qualifiedBytes = Session([hwir, report], sidecar, ["importer message verbatim"]);
var observed = VerificationProjection.Build(qualifiedBytes, null);
Check(observed.BuildStateBoundToHwir, "sidecar bound to exact declared/inspected HWIR");
Check(observed.Trust.Contains("UNQUALIFIED", StringComparison.Ordinal), "formal trust not promoted");
Check(observed.Stages.Count == 3, "published stages retained");
Check(observed.Problems.Any(p => p.Source == "formal" &&
    p.Severity.Contains("UNQUALIFIED", StringComparison.Ordinal) && p.Message == raw &&
    p.Code == "completed"), "raw PASS remains exact observation and never verified");
Check(observed.Problems.Any(p => p.Severity.StartsWith("Refused", StringComparison.Ordinal) &&
    p.Message == "reason from producer"), "producer refusal remains distinct");
Check(observed.Problems.Any(p => p.Severity.StartsWith("NotRun", StringComparison.Ordinal) &&
    p.Message == "not started"), "producer-declared NotRun is distinct");
Check(observed.Problems.Any(p => p.Message == "importer message verbatim" && p.Code is null &&
    p.Severity.Contains("unclassified", StringComparison.Ordinal)),
    "opaque importer diagnostics cannot be guessed as parser errors");
Check(VerificationProjection.IsDigestBound(report), "valid declared manifest SHA is byte-bound");
Check(!VerificationProjection.IsDigestBound(report with { HasDeclaredDigest = false }),
    "undeclared SHA cannot be trusted");
Check(!VerificationProjection.IsDigestBound(report with {
    Artifact = report.Artifact with { Sha256 = other }
}), "foreign report digest is not bound");
Check(!VerificationProjection.IsDigestBound(report with { ActualSha256 = "not-a-sha" }),
    "invalid SHA never matches a declaration");

// Regression: missing sidecar / missing report is NOT a tool NotRun claim.
var empty = VerificationProjection.Build(Session(), null);
Check(empty.Execution.StartsWith("Unknown", StringComparison.Ordinal) &&
    empty.Evidence.StartsWith("NoArtifact", StringComparison.Ordinal),
    "missing data must remain Unknown/NoArtifact, not NotRun");

// Regression: a sidecar for another HWIR/project is not a current-stage result.
var wrongHwir = VerificationProjection.Build(
    Session([hwir with { ActualSha256 = other }, report], sidecar), null);
Check(!wrongHwir.BuildStateBoundToHwir &&
    wrongHwir.Execution.StartsWith("Unverifiable", StringComparison.Ordinal) &&
    wrongHwir.Problems.Any(p => p.Category == "Identity"),
    "HWIR SHA mismatch fails closed");
Check(!VerificationProjection.IsCurrentHwirStageSource(Session([hwir],
    sidecar with { ProjectId = "another project" })), "foreign project stage refused");
Check(!VerificationProjection.IsCurrentHwirStageSource(Session(
    [hwir with { HasDeclaredDigest = false }], sidecar)),
    "undeclared HWIR digest cannot bind sidecar");

var stale = VerificationProjection.Build(qualifiedBytes, "watcher changed");
Check(stale.Problems.Any(p => p.Category == "Stale") &&
    stale.Trust.Contains("STALE", StringComparison.Ordinal), "stale reason visible");

// UX-160: preview budget bounds allocations while retaining true record count.
var large = VerificationProjection.Build(Session([hwir], sidecar,
    Enumerable.Range(0, VerificationProjection.ProblemPreviewBudget + 1000)
        .Select(i => "diagnostic-" + i).ToArray()), null);
Check(large.IncompleteProblemsPreview &&
    large.Problems.Count == VerificationProjection.ProblemPreviewBudget &&
    large.TotalProblemRecords > large.Problems.Count, "large problem list bounded");
Check(large.Problems.Any(p => p.Key == "stage:0"),
    "typed stage observations are retained ahead of large importer diagnostics");

// UX-162: no source hop without exact capture, bridge and mapped identity.
var origin = new StudioSourceLocation("repo", "commit", "source.cs", 1, 1, "Sample.Foo");
var mapping = new StudioImportedSourceMapping("graph-node", origin, "assembly", digest, "method");
var member = new StudioSourceInventoryMember("M:Sample.Foo()", "method", null,
    [new StudioSourceInventoryMemberLocation("/fixture/source.cs", 1, 1)]);
var symbol = new StudioSourceInventorySymbol("Sample", "assembly", "class", 1,
    [], Members: [member]);
var inventory = new StudioSourceInventory("project", "Debug", digest, [symbol],
    SourceCaptureSha256: digest,
    CapturedSourceFiles: [new StudioCapturedSourceFile("/fixture/source.cs", digest, 13)]);
var bridge = new StudioBridgeProvenance(digest, digest, digest, digest,
    "source.cs", "capturedWorkingTree", "commit", digest);
var captured = Session([hwir]) with {
    SourceMap = new StudioImportedSourceMap("cwstudio.sourcemap/v1", "snapshot", "partial", [mapping]),
    SourceInventory = inventory,
    BridgeProvenance = bridge,
    CapturedSourceTexts = new Dictionary<string, string> {
        ["/fixture/source.cs"] = "void Foo() {}"
    }
};
Check(VerificationProjection.HasExactCapturedSource(captured, origin, digest),
    "exact published location and captured bridge may display local excerpt");
Check(!VerificationProjection.HasExactCapturedSource(
    captured with { BridgeProvenance = null }, origin, digest),
    "missing independent bridge denies source hop");
Check(!VerificationProjection.HasExactCapturedSource(captured, origin, other),
    "wrong source digest denies navigation");
Check(!VerificationProjection.HasExactCapturedSource(captured, origin with {
    RelativePath = "../source.cs"
}, digest), "source path traversal refused");
Check(!VerificationProjection.HasExactCapturedSource(captured with {
    SourceMap = new StudioImportedSourceMap("cwstudio.sourcemap/v1", "snapshot", "partial",
        [mapping, mapping])
}, origin, digest), "ambiguous duplicate source mapping refused");

var summary = VerificationProjection.ExportUnqualifiedSummary(qualifiedBytes, observed);
Check(summary.StartsWith("UNQUALIFIED", StringComparison.Ordinal) &&
    summary.Contains("NOT AN ATTESTATION", StringComparison.Ordinal) &&
    summary.Contains("reports/formal.log", StringComparison.Ordinal) &&
    summary.Contains(digest, StringComparison.Ordinal) &&
    !summary.Contains("Formal Verified", StringComparison.Ordinal),
    "explicit review text is not a certificate and preserves real report identities");
Check(VerificationProjection.ExportUnqualifiedSummary(qualifiedBytes, large)
    .Contains("INCOMPLETE", StringComparison.Ordinal),
    "huge preview limitation is never hidden");
Check(!VerificationProjection.HasExactCapturedSource(captured with {
    BridgeProvenance = bridge with { SourceCaptureSha256 = null }
}, origin, digest), "missing capture identity must deny source navigation");
var manyReports = Enumerable.Range(0, VerificationProjection.ExportEvidenceBudget + 2)
    .Select(i => report with { Artifact = report.Artifact with { Id = "report-" + i } })
    .ToArray();
var manySession = Session(manyReports);
var manySummary = VerificationProjection.ExportUnqualifiedSummary(manySession,
    VerificationProjection.Build(manySession, null));
Check(manySummary.Contains("INCOMPLETE: first 128 report references", StringComparison.Ordinal),
    "evidence export must disclose incomplete references");
Console.WriteLine("UX09: bounded pure-projection regression assertions passed (no WinUI/EDA invoked).");
