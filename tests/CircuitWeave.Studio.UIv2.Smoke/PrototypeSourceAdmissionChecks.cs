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
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture", "graph-top", "TEST ONLY",
            [new StudioGraphNode("graph-top", "module", StudioGraphNodeKind.Module)], []);
        var root = new StudioCSharpHlsRoot("root", "CandidateHwirPublished", "CWHLS1017", "TEST ONLY",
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
        // Byte pins remain valid in these synthetic graph mutations. The source
        // projection must not confuse inspected bytes with the selected graph.
        var wrongTop = graph with
        {
            Nodes = [new StudioGraphNode("graph-top", "sibling-module", StudioGraphNodeKind.Module)]
        };
        var wrongGraph = session with { Graph = wrongTop };
        Check(Value(wrongGraph, "HWIR graph top ID").StartsWith("Unavailable") &&
            Value(wrongGraph, "HWIR artifact identity").Contains("inspected byte identity only") &&
            Value(wrongGraph, "Canonical HWIR SHA-256 (root)").StartsWith(other) &&
            Value(wrongGraph, "RTL artifact identity") == "Not published for selected root",
            "mismatched graph does not erase byte observations or substitute RTL");
        Check(Value(session with { Graph = graph with { TopModuleId = "absent" } },
            "HWIR graph top ID").StartsWith("Unavailable"), "missing graph top refuses");
        var duplicateTop = graph with { Nodes = [graph.Nodes[0], graph.Nodes[0]] };
        Check(Value(session with { Graph = duplicateTop }, "HWIR graph top ID").StartsWith("Unavailable"),
            "ambiguous graph top refuses");
        Check(Value(session with { Graph = graph with { SchemaVersion = "unknown/v9" } },
            "HWIR graph top ID").StartsWith("Unavailable"), "unsupported graph contract refuses");
        Check(Value(session with { Graph = graph with { Nodes = [] } }, "HWIR graph top ID").StartsWith("Unavailable"),
            "empty graph cannot report a top");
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
        var inventory = new StudioSourceInventory("fixture.csproj", "Release", sha, [],
            ProducerCheckedFiles: 1, SourceCaptureSha256: other,
            CapturedSourceFiles: [new StudioCapturedSourceFile("/fixture.cs", sha, 10)],
            ProducerRootProjectStatus: "matched", ProducerCheckedImports: 1,
            ImportInventorySha256: sha, ProducerMetadataReferenceMode: "executing-runtime",
            ProducerMetadataReferenceCount: 2,
            GeneratedSourceFiles: [new StudioGeneratedSourceFile("Generated.cs", sha, 10, "fixture", "Generated.cs")],
            GeneratedSourceProvenance: new StudioGeneratedSourceProvenance("/generator.json", sha, other, "opt-in-unqualified"));
        string baseCommit = new('c', 40);
        var bridge = new StudioBridgeProvenance(sha, other, sha, other, "fixture.cs",
            "capturedWorkingTree", baseCommit, other);
        var observed = session with { SourceInventory = inventory, BridgeProvenance = bridge };
        Check(Value(observed, "Inventory source capture SHA-256") == other &&
            Value(observed, "Capture SHA-256 (receipt)") == sha &&
            Value(observed, "Project overlay").StartsWith("Producer-reported") &&
            Value(observed, "Import inventory SHA-256") == sha,
            "inventory/receipt capture domains and project overlay stay separate");
        Check(Value(observed, "Metadata reference report").Contains("2 · executing-runtime") &&
            Value(observed, "Metadata reference report").Contains("not exact Csc references") &&
            Value(observed, "Csc consumption / SDK closure").StartsWith("Not established"),
            "runtime reference report cannot establish Csc consumption");
        Check(Value(observed, "Generator output identities").StartsWith("1 listed") &&
            Value(observed, "Generator provenance manifest SHA-256").Contains("opt-in-unqualified") &&
            Value(observed, "Generator dependency / analyzer crosswalk").StartsWith("Not established") &&
            Value(observed, "Signed zero-output attestation").StartsWith("Not established"),
            "generator outputs and report do not establish closure or attestation");
        Check(Value(observed, "Recorded bridge source origin").StartsWith("capturedWorkingTree") &&
            Value(observed, "Bridge base commit") == baseCommit + " · base only" &&
            Value(observed, "Bridge original source SHA-256") == other &&
            Value(observed, "Independent source revision").StartsWith("Not established"),
            "bridge origin is not an independent revision");
        var wrongBridge = bridge with { SourceCaptureSha256 = sha };
        var mixedOrigin = observed with { BridgeProvenance = wrongBridge };
        Check(Value(mixedOrigin, "Recorded bridge source origin").StartsWith("Not established") &&
            Value(mixedOrigin, "Bridge base commit") == "Not established",
            "mixed bridge capture identity does not expose a base as current");
        var emptyGeneration = inventory with { GeneratedSourceFiles = [] };
        var empty = observed with { SourceInventory = emptyGeneration };
        Check(Value(empty, "Generator output identities").Contains("not signed zero-output") &&
            Value(empty, "Generator provenance manifest SHA-256").StartsWith("Not established"),
            "empty outputs cannot be promoted to attested zero-output");
        var incompleteInventory = inventory with
        {
            ProducerRootProjectStatus = "not-captured", SourceCaptureSha256 = null,
            ProducerMetadataReferenceMode = null, GeneratedSourceFiles = null,
            GeneratedSourceProvenance = null
        };
        var incomplete = observed with { SourceInventory = incompleteInventory };
        Check(Value(incomplete, "Project overlay").StartsWith("Not captured") &&
            Value(incomplete, "Import inventory SHA-256").StartsWith("Not established") &&
            Value(incomplete, "Metadata reference report").StartsWith("Not established") &&
            Value(incomplete, "Capture required inputs").StartsWith("Not established"),
            "missing required inputs remain distinct from origin gaps");
        var draftInventory = inventory with { IsLocalDraft = true };
        var draft = observed with { SourceInventory = draftInventory };
        Check(Value(draft, "Capture input facts").StartsWith("Not available") &&
            Value(observed, "Capture input facts", stale: true).StartsWith("Stale") &&
            !SourceAdmissionProjection.BuildForSession(observed, true).Any(row => row.Label == "Bridge base commit") &&
            !SourceAdmissionProjection.BuildForSession(draft, false).Any(row => row.Label == "Inventory source capture SHA-256"),
            "stale and local drafts suppress retained capture and origin pins");
        Check(Value(session, "Capture input facts").StartsWith("Not published") &&
            Value(session, "Metadata reference report").StartsWith("Not established") &&
            Value(session, "Recorded bridge source origin").StartsWith("Not established"),
            "receipt alone is not capture inventory or bridge origin");
        // Synthetic loaded-model mutations: status/pin contradictions are not
        // valid wire publications and must not be presented as published bytes.
        StudioWorkspaceSession WithRoot(StudioCSharpHlsRoot replacement) =>
            session with { CSharpHlsDesignIndex = index with { Roots = [replacement] } };
        Check(Value(session, "Root status (producer)") == "CandidateHwirPublished" &&
            Value(session, "RTL status (producer)") == "NotRun" &&
            Value(session, "Canonical HWIR SHA-256 (root)").StartsWith(other) &&
            Value(session, "HWIR artifact identity").Contains("inspected byte identity only"),
            "partial root keeps reported canonical and inspected artifact identities distinct");
        var refusedRoot = root with
        {
            Status = "Refused", HwirArtifactId = null, HwirSha256 = null, CanonicalHwirSha256 = null,
            ModuleName = null, RtlStatus = "Refused"
        };
        var refusedSession = WithRoot(refusedRoot);
        Check(Value(refusedSession, "Root status (producer)") == "Refused" &&
            Value(refusedSession, "HWIR artifact identity") == "Not published for selected root" &&
            Value(refusedSession, "Published module name") == "Not published" &&
            Value(refusedSession, "HWIR graph top ID") == "Not published" &&
            Value(refusedSession, "Canonical HWIR SHA-256 (root)") == "Not established",
            "refused root does not inherit published graph or canonical identity");
        Check(Value(WithRoot(root with { Status = "NeedsContract" }), "HWIR artifact identity").StartsWith("Unavailable") &&
            Value(WithRoot(root with { Status = "unknown" }), "Root status (producer)") == "Unknown / unsupported" &&
            Value(WithRoot(root with { CanonicalHwirSha256 = null }), "HWIR artifact identity").StartsWith("Unavailable") &&
            Value(WithRoot(root with { HwirArtifactId = null }), "HWIR artifact identity").StartsWith("Unavailable"),
            "contradictory status and missing required pins fail closed");
        var rtlArtifact = new StudioArtifactReference("rtl", StudioArtifactKind.SystemVerilog, "fixture.sv", other, 11);
        var completeRoot = root with { RtlStatus = "CandidateOnly", RtlArtifactId = "rtl", RtlSha256 = other };
        var complete = WithRoot(completeRoot) with
        {
            Project = project with { Artifacts = [artifact, rtlArtifact] },
            Artifacts = [session.Artifacts[0], new StudioArtifactInspection(rtlArtifact, "TEST-ONLY/fixture.sv", other, true, 11)],
            CSharpHlsProducerReceipt = receipt with { RtlCandidatePublished = true, RtlArtifactIds = ["rtl"] }
        };
        Check(Value(complete, "RTL artifact identity").Contains("inspected byte identity only"),
            "candidate RTL needs matching selected root, HWIR and receipt membership");
        Check(Value(complete with { CSharpHlsProducerReceipt = receipt }, "RTL artifact identity").StartsWith("Unavailable") &&
            Value(complete with { CSharpHlsProducerReceipt = receipt with { RtlCandidatePublished = true, RtlArtifactIds = ["sibling"] } },
                "RTL artifact identity").StartsWith("Unavailable") &&
            Value(complete with { Artifacts = [complete.Artifacts[1]] }, "RTL artifact identity").StartsWith("Unavailable"),
            "missing or sibling receipt membership and absent HWIR cannot establish candidate RTL");
        var wrongRtlStatus = completeRoot with { RtlStatus = "Refused" };
        var contradictory = complete with { CSharpHlsDesignIndex = index with { Roots = [wrongRtlStatus] } };
        Check(Value(contradictory, "RTL status (producer)") == "Refused" &&
            Value(contradictory, "RTL artifact identity").StartsWith("Unavailable"),
            "refused RTL with retained pins cannot advertise publication");
        var large = artifact with { ByteLength = 32L * 1024 * 1024 + 1 };
        var overBudget = session with
        {
            Project = project with { Artifacts = [large] },
            Artifacts = [new StudioArtifactInspection(large, "TEST-ONLY/fixture.json", sha, true, large.ByteLength!.Value)]
        };
        Check(Value(overBudget, "HWIR artifact identity").StartsWith("Unavailable"),
            "source projection respects existing inspected artifact budget");
        return count;
    }
}
