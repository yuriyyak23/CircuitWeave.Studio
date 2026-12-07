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
        string rawHwir = new('c', 64);
        var hw = new StudioArtifactReference("hwir-test", StudioArtifactKind.HardwareIr, "hwir.json", rawHwir, 10);
        var rv = new StudioArtifactReference("rtl-test", StudioArtifactKind.SystemVerilog, "rtl.sv", rtl, 12);
        StudioArtifactInspection Inspect(StudioArtifactReference item) =>
            new(item, "TEST-ONLY/" + item.RelativePath, item.Sha256!, true, item.ByteLength!.Value);
        var root = new StudioCSharpHlsRoot("test-root", "CandidateHwirPublished", "", "", "test-top",
            hw.Id, rawHwir, sha, "CandidateOnly", "Unmapped", rv.Id, rtl, "", "");
        var index = new StudioCSharpHlsDesignIndex(CSharpHlsDesignIndexReader.Schema, sha, sha, root.RootId, [root]);
        var receipt = new StudioCSharpHlsProducerReceipt(sha, null, sha, sha, sha, "hwp-scalar-v1",
            "Release", "net11.0", "TEST ONLY", null, null, root.RootId, true, ["rtl-test"]);
        var project = new StudioProjectManifest(StudioContractVersions.Project, "q-test", "TEST ONLY", [hw, rv]);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "q-graph", "top", "TEST ONLY", [], []);
        var session = new StudioWorkspaceSession("test-only", project, graph, [Inspect(hw), Inspect(rv)], null, null, null, null, [],
            CSharpHlsDesignIndex: index, ProjectManifestSha256: sha, CSharpHlsProducerReceipt: receipt);
        var candidate = QualificationScopeProjector.Build(session, 7, false);
        check(candidate.ProducerDisposition == "CandidateOnly" && candidate.Profile == "hwp-scalar-v1" &&
              candidate.CanonicalHwirDigest == sha && candidate.HwirArtifactDigest == rawHwir &&
              candidate.RtlDigest == rtl && candidate.ProducerBinding == "MatchingPublicationMetadataOnly" &&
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
        QualificationScopePreview WithRoot(StudioCSharpHlsRoot changed) =>
            QualificationScopeProjector.Build(session with
            { CSharpHlsDesignIndex = index with { Roots = [changed] } }, 8, false);
        var refused = WithRoot(root with { Status = "Refused", RtlStatus = "Refused" });
        check(refused.RootState == "Refused" && refused.HwirState == "Refused" &&
            refused.RtlState == "Refused" && refused.HwirArtifactDigest == "NotEstablished" &&
            refused.CanonicalHwirDigest == "NotEstablished" && refused.RtlDigest == "NotEstablished",
            "Q refused root cannot display attached candidate digest as accepted");
        var partial = WithRoot(root with { RtlStatus = "NotRun", RtlArtifactId = null, RtlSha256 = null });
        check(partial.HwirArtifactDigest == rawHwir && partial.RtlState == "NotRun" &&
            partial.RtlDigest == "NotEstablished", "Q partial root retains HWIR without substituting RTL");
        check(WithRoot(root with { HwirSha256 = rtl }).CanonicalHwirDigest == "NotEstablished" &&
            WithRoot(root with { HwirArtifactId = rv.Id, HwirSha256 = rtl }).HwirState == "MismatchedOrMissing",
            "Q mismatched digest or cross-kind HWIR cannot establish candidate subject");
        check(WithRoot(root with { RtlSha256 = sha }).RtlDigest == "NotEstablished" &&
            WithRoot(root with { RtlArtifactId = hw.Id, RtlSha256 = rawHwir }).RtlState == "MismatchedOrMissing",
            "Q mismatched or cross-kind RTL is not accepted");
        foreach (var mutated in new[]
        {
            session with { Artifacts = [Inspect(hw), Inspect(rv), Inspect(rv)] },
            session with { Artifacts = [Inspect(hw), Inspect(rv) with { ActualSize = 11 }] },
            session with { Project = project with { Artifacts = [hw] } },
            session with { Project = project with { Artifacts = [hw, rv, rv] } }
        })
            check(QualificationScopeProjector.Build(mutated, 8, false).RtlDigest == "NotEstablished",
                "Q ambiguous, wrong-size or nonmanifest RTL cannot be presented as exact");
        foreach (var mutated in new[]
        {
            receipt with { ManifestSha256 = rtl },
            receipt with { SnapshotSha256 = rtl },
            receipt with { DefaultRootId = "other" },
            receipt with { RequestSha256 = "bad" }
        })
        {
            var mismatch = QualificationScopeProjector.Build(session with { CSharpHlsProducerReceipt = mutated }, 8, false);
            check(mismatch.ProducerBinding == "MismatchedOrMissing" &&
                mismatch.ProducerDisposition == "NotEstablished" &&
                mismatch.ProducerRequestDigest == "NotEstablished" && !mismatch.CanLaunch,
                "Q mismatched receipt cannot claim publication binding");
        }
        var stale = QualificationScopeProjector.Build(session, 9, true);
        check(stale.Stale && stale.ManifestDigest == sha && stale.RtlDigest == rtl &&
              stale.Gate == "Blocked" && stale.IndependentDecision == "NotEstablished" && !stale.CanLaunch,
            "Q stale historical facts stay separate from current independent decision");
    }
}
