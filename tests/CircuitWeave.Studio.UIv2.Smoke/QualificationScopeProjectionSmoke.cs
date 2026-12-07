using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Evidence;

// TEST ONLY: synthetic loader snapshots. No signatures, trust roots or approvals.
internal static class QualificationScopeProjectionSmoke
{
    public static void Run(Action<bool, string> check)
    {
        var empty = QualificationScopeProjector.Build(null, 0, false);
        check(empty.Gate == "Blocked" && empty.Authority == "Missing" &&
              empty.IndependentDecision == "NotEstablished" && !empty.CanLaunch &&
              empty.ProducerDisposition == "NotEstablished",
            "Q missing authority is blocked, not a failed proof or producer claim");
        check(empty.Obligations.Select(x => x.Id).SequenceEqual(
                new[] { "V0", "V1", "V2", "V3", "V4", "V5", "V6", "V7" }) &&
              empty.Obligations.Take(2).All(x => x.Applicability == QualificationApplicability.Required) &&
              empty.Obligations.Skip(2).All(x => x.Applicability == QualificationApplicability.Unknown) &&
              empty.Obligations.All(x => x.EvidenceState == "Missing"),
            "Q baseline obligations distinct from unknown owner scope; never infer N/A");

        string sha = new('a', 64);
        string rtl = new('b', 64);
        var root = new StudioCSharpHlsRoot("test-root", "CandidateOnly", "", "", "test-top",
            "hwir-test", sha, sha, "CandidateOnly", "Unmapped", "rtl-test", rtl, "", "");
        var index = new StudioCSharpHlsDesignIndex("TEST ONLY", sha, sha, root.RootId, [root]);
        var receipt = new StudioCSharpHlsProducerReceipt(sha, null, sha, sha, sha, "hwp-scalar-v1",
            "Release", "net11.0", "TEST ONLY", null, null, root.RootId, true, ["rtl-test"]);
        var project = new StudioProjectManifest(StudioContractVersions.Project, "q-test", "TEST ONLY", []);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "q-graph", "top", "TEST ONLY", [], []);
        var session = new StudioWorkspaceSession("test-only", project, graph, [], null, null, null, null, [],
            CSharpHlsDesignIndex: index, ProjectManifestSha256: sha, CSharpHlsProducerReceipt: receipt);
        var candidate = QualificationScopeProjector.Build(session, 7, false);
        check(candidate.ProducerDisposition == "CandidateOnly" && candidate.Profile == "hwp-scalar-v1" &&
              candidate.CanonicalHwirDigest == sha && candidate.RtlDigest == rtl &&
              candidate.Root.Contains("published default", StringComparison.Ordinal) &&
              candidate.EffectiveMode == "NotEstablished" && candidate.Run == "NotEstablished" &&
              candidate.IndependentDecision == "NotEstablished" && !candidate.CanLaunch,
            "Q exact candidate metadata is displayed without deriving mode/run/qualification");
        var wrongRoot = QualificationScopeProjector.Build(session with
            { SelectedCSharpHlsRootId = "wrong-root" }, 8, false);
        check(wrongRoot.Root == "NotEstablished" && wrongRoot.CanonicalHwirDigest == "NotEstablished" &&
              wrongRoot.RtlDigest == "NotEstablished" && wrongRoot.Mapping == "Unmapped" &&
              !wrongRoot.CanLaunch, "Q unknown selection never falls back to default root");
        var duplicate = QualificationScopeProjector.Build(session with
            { CSharpHlsDesignIndex = index with { Roots = [root, root] } }, 8, false);
        check(duplicate.Root == "NotEstablished" && duplicate.RtlDigest == "NotEstablished",
            "Q ambiguous subject cannot be displayed as exact");
        var stale = QualificationScopeProjector.Build(session, 9, true);
        check(stale.Stale && stale.ManifestDigest == sha && stale.RtlDigest == rtl &&
              stale.Gate == "Blocked" && stale.IndependentDecision == "NotEstablished" && !stale.CanLaunch,
            "Q stale historical facts stay separate from current independent decision");
    }
}
