using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.State;

internal static class BindingMatrixChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // Synthetic DTO fixture: tests UI status gates, NOT hardware qualification.
        string a = new('a', 64), b = new('b', 64), d = new('d', 64);
        var manifestRef = new StudioArtifactReference("binding-file", StudioArtifactKind.HardwareBindings,
            "binding.json", a, 120);
        var lockRef = new StudioArtifactReference("binding-lock", StudioArtifactKind.ToolchainLock,
            "lock.json", b, 100);
        var project = new StudioProjectManifest(StudioContractVersions.Project, "test-only",
            "TEST ONLY / NOT VERIFIED", [manifestRef, lockRef]);
        var manifest = new StudioArtifactInspection(manifestRef, "C:\\tests\\binding.json", a, true, 120);
        var lockFile = new StudioArtifactInspection(lockRef, "C:\\tests\\lock.json", b, true, 100);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture",
            "none", "test-only", [], []);
        var session = new StudioWorkspaceSession("C:\\tests\\studio.project.json",
            project, graph, [manifest, lockFile], null, null, null, null, []);
        var source = new BindingSourceIdentity("repo", "commit", "file.cs", "assembly",
            "Namespace.Type", "Tick", "method", ["int"], "int", 0, d, d);
        var hardware = new BindingHardwareIntent("ip_tick", "combinational", "sem",
            32, "unsigned", "wrap", 0, 1, "clk", "reset");
        var implementation = new BindingImplementationIntent("provider", "Component",
            "candidate", "1.0", "top");
        var policy = new BindingPolicyIntent("sv", "target", ["independent"]);
        var lockDetails = new BindingLockDetails(d, d, d, "proposed");
        var entry = new BindingInspectorEntry("bind-1", 1, "proposed", null,
            source, hardware, implementation, policy, 0, d,
            BindingLockMatch.ManifestMatched, lockDetails);
        var report = new BindingsInspection(BindingsInspectionAvailability.Available,
            [entry], d, d, d, d, [], true, true)
        {
            ManifestContentSha256 = a, LockContentSha256 = b
        };
        BindingMatrixSnapshot Load(BindingsInspection inspection) =>
            BindingMatrixProjection.FromInspection(session, manifest, lockFile, inspection);
        var matrix = Load(report);
        check(matrix.Availability == BindingMatrixAvailability.Inspected, "S02 exact bytes inspected");
        check(matrix.Rows.Count == 1 && matrix.Rows[0].Resolution == BindingMatrixResolution.Proposed,
            "S02 proposed not resolved");
        check(matrix.Rows[0].Qualification == "Unqualified" &&
            BindingMatrixProjection.Filter(matrix.Rows, "", "Qualified", "Source", 0).Count == 0,
            "S02 authoring cannot qualify");
        check(matrix.Rows[0].Interface.Contains("ports N/A", StringComparison.Ordinal),
            "S02 no invented v0.2 ports");
        check(matrix.Rows[0].Timing.Contains("protocol N/A", StringComparison.Ordinal),
            "S02 no invented protocol");
        check(BindingMatrixProjection.Filter(matrix.Rows, "bind-1", "Proposed", "Source", 0).Count == 1,
            "S02 exact ID search");
        check(BindingMatrixProjection.Filter(matrix.Rows, "unknown", "All", "Provider", 0).Count == 0,
            "S02 negative search");
        var selection = new BindingRowSelection(
            new ArtifactDocumentIdentity("test-only", 3, "binding-file", a), "bind-1");
        check(selection.Resolve(matrix, 3) is not null, "S02 exact selection");
        check(selection.Resolve(matrix, 4) is null, "S02 old revision refused");
        check((selection with { Document = selection.Document with { Sha256 = b } })
            .Resolve(matrix, 3) is null, "S02 wrong manifest hash refused");
        check(Load(report with { ManifestContentSha256 = b }).Availability ==
            BindingMatrixAvailability.Stale, "S02 manifest re-read drift blocked");
        check(Load(report with { LockContentSha256 = a }).Availability ==
            BindingMatrixAvailability.Stale, "S02 lock re-read drift blocked");
        check(Load(report with { Bindings = [entry, entry] }).Availability ==
            BindingMatrixAvailability.Blocked, "S02 duplicated ID blocked");
        check(Load(report with { Bindings = [entry with { LockMatch = BindingLockMatch.Stale }] })
            .Rows[0].Resolution == BindingMatrixResolution.Blocked, "S02 stale lock blocked");
        check(Load(report with { Bindings = [entry with { LockMatch = BindingLockMatch.Missing }] })
            .Rows[0].Resolution == BindingMatrixResolution.Blocked, "S02 missing lock blocked");
        check(Load(report with { Bindings = [entry with { LockMatch = BindingLockMatch.Uncheckable }] })
            .Rows[0].Resolution == BindingMatrixResolution.Unknown, "S02 unpinned lock unknown");
        check(Load(report with { Bindings = [entry with { DeclaredManifestStatus = "verified" }] })
            .Rows[0].Resolution == BindingMatrixResolution.Unknown, "S02 producer verified not proof");
        check(Load(report with { Bindings = [entry with { BlockReason = "width mismatch" }] })
            .Rows[0].Resolution == BindingMatrixResolution.Blocked,
            "S02 published authoring block reason shown, not resolved");
    }
}
