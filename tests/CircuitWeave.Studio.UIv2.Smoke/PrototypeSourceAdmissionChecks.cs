using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Source;

// Synthetic read-only projection checks; no admission, actual execution or hardware evidence.
internal static class PrototypeSourceAdmissionChecks
{
    internal static int Run()
    {
        int count = 0;
        void Check(bool value, string name)
        {
            count++;
            if (!value) throw new InvalidOperationException("P-ui source facts: " + name);
        }
        string Value(StudioWorkspaceSession? session, string label, bool stale = false) =>
            SourceAdmissionProjection.BuildForSession(session, stale).Single(row => row.Label == label).Value;

        string sha = new('a', 64), other = new('b', 64);
        var artifact = new StudioArtifactReference("hwir", StudioArtifactKind.HardwareIr, "fixture.json", sha, 10);
        var project = new StudioProjectManifest(StudioContractVersions.Project, "fixture", "TEST ONLY", [artifact]);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture", "graph-top", "TEST ONLY", [], []);
        var root = new StudioCSharpHlsRoot("root", "candidate", "CWHLS1017", "TEST ONLY",
            "module", "hwir", sha, other, "NotRun", "Unmapped", null, null, "CWHLS2105", "TEST ONLY");
        var index = new StudioCSharpHlsDesignIndex(CSharpHlsDesignIndexReader.Schema, sha, other, "root", [root]);
        var receipt = new StudioCSharpHlsProducerReceipt(other, sha, sha, other, sha,
            "fixture-profile", "Release", "net11.0", "fixture", null, null, "root", false, []);
        var session = new StudioWorkspaceSession("TEST-ONLY/studio.project.json", project, graph,
            [new StudioArtifactInspection(artifact, "TEST-ONLY/fixture.json", sha, true, 10)],
            null, null, null, null, [], CSharpHlsDesignIndex: index, ProjectManifestSha256: other,
            CSharpHlsProducerReceipt: receipt) { SelectedCSharpHlsRootId = "root" };
        Check(Value(session, "Target framework (receipt)") == "net11.0" &&
            Value(session, "Selected design root") == "root" &&
            Value(session, "HWIR graph top ID") == "graph-top" &&
            Value(session, "Root diagnostic (producer)") == "CWHLS1017", "typed receipt/root facts only");
        Check(Value(session, "HWIR artifact identity").Contains("inspected byte identity only") &&
            Value(session, "RTL artifact identity") == "Not published for selected root" &&
            Value(session, "Fresh run / effective mode").StartsWith("Not established"), "partial artifact is not a complete run");
        Check(Value(null, "Core receipt facts") == "Not available" &&
            Value(session with { CSharpHlsProducerReceipt = null }, "Core receipt facts").StartsWith("Not established"),
            "no receipt or raw handoff cannot become a bound receipt");
        Check(Value(session with { ProjectManifestSha256 = sha }, "Core receipt facts").StartsWith("Not established") &&
            Value(session with { CSharpHlsDesignIndex = index with { SnapshotSha256 = other } }, "Core receipt facts").StartsWith("Not established"),
            "mixed manifest and snapshot identities");
        Check(Value(session with { SelectedCSharpHlsRootId = "foreign" }, "Selected design root").StartsWith("Unknown") &&
            Value(session with { SelectedCSharpHlsRootId = null }, "Selected design root").StartsWith("Unknown") &&
            Value(session with { CSharpHlsDesignIndex = index with { Roots = [root, root] } }, "Selected design root").StartsWith("Unknown"),
            "wrong, absent or ambiguous root never defaults");
        Check(Value(session with { Artifacts = [] }, "HWIR artifact identity").StartsWith("Unavailable") &&
            Value(session with { Artifacts = [session.Artifacts[0] with { ActualSha256 = other }] }, "HWIR artifact identity").StartsWith("Unavailable"),
            "missing or mixed inspected artifact");
        Check(Value(session, "Core receipt facts", stale: true).StartsWith("Stale") &&
            !SourceAdmissionProjection.BuildForSession(session, true).Any(row => row.Label == "Target framework (receipt)"),
            "retained stale snapshot never supplies current receipt facts");
        Check(Value(session, "Capture required inputs").StartsWith("Not established") &&
            Value(session, "Independent source provenance").StartsWith("Not established"),
            "missing generator input is not a provenance warning");
        return count;
    }
}
