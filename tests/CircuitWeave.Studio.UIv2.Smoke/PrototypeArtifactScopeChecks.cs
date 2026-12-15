using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.Source;

// TEST ONLY: synthetic already-loaded session models, not compiler or native evidence.
internal static class PrototypeArtifactScopeChecks
{
    internal static int Run()
    {
        int count = 0;
        void Check(bool ok, string name)
        {
            count++;
            if (!ok) throw new InvalidOperationException("P-ui artifact scope: " + name);
        }
        string a = new('a', 64), b = new('b', 64), c = new('c', 64), d = new('d', 64);
        var h0 = new StudioArtifactReference("h0", StudioArtifactKind.HardwareIr, "h0.json", a, 10);
        var h1 = new StudioArtifactReference("h1", StudioArtifactKind.HardwareIr, "h1.json", b, 11);
        var r0 = new StudioArtifactReference("r0", StudioArtifactKind.SystemVerilog, "r0.sv", c, 12);
        var r1 = new StudioArtifactReference("r1", StudioArtifactKind.SystemVerilog, "r1.sv", d, 13);
        var project = new StudioProjectManifest(StudioContractVersions.Project, "fixture", "TEST ONLY",
            [h0, h1, r0, r1], "h0");
        StudioArtifactInspection Inspect(StudioArtifactReference item) =>
            new(item, "TEST-ONLY/" + item.RelativePath, item.Sha256!, true, item.ByteLength!.Value);
        StudioRtlPreview Preview(StudioArtifactReference item) =>
            new(item.Id, "TEST-ONLY/" + item.RelativePath, item.Sha256!, true, item.ByteLength!.Value, "module m; endmodule", null);
        StudioGraphSnapshot Graph(string name) =>
            new(StudioContractVersions.Graph, "hwir:" + name, "module:" + name, "TEST ONLY",
                [new StudioGraphNode("module:" + name, name, StudioGraphNodeKind.Module)], []);
        StudioCSharpHlsRoot Root(string id, string module, StudioArtifactReference hw, StudioArtifactReference rtl) =>
            new(id, "CandidateHwirPublished", "CWHLS0000", "TEST ONLY", module,
                hw.Id, hw.Sha256, a, "CandidateOnly", "Unmapped", rtl.Id, rtl.Sha256, "CWHLS0000", "TEST ONLY");
        var root0 = Root("zero", "m0", h0, r0);
        var root1 = Root("one", "m1", h1, r1);
        var idx = new StudioCSharpHlsDesignIndex(CSharpHlsDesignIndexReader.Schema, a, b, "zero", [root0, root1]);
        var receipt = new StudioCSharpHlsProducerReceipt(a, b, a, d, b, "fixture-profile",
            "Release", "net11.0", "fixture", null, null, "zero", true, ["r0", "r1"]);
        var original = new StudioWorkspaceSession("TEST-ONLY/studio.project.json", project, Graph("m0"),
            [Inspect(h0), Inspect(h1), Inspect(r0), Inspect(r1)], null, null, null, null, [],
            RtlPreviews: [Preview(r0), Preview(r1)], CSharpHlsDesignIndex: idx, ProjectManifestSha256: d,
            CSharpHlsProducerReceipt: receipt);
        var selected = original with { Graph = Graph("m1"), SelectedCSharpHlsRootId = "one" };
        var first = HwirGraphCapture.Inspect(original, 7).Capture;
        var second = HwirGraphCapture.Inspect(selected, 7).Capture;
        Check(first?.ArtifactId == "h0" && second?.ArtifactId == "h1" &&
            second.Sha256 == b && second.CanonicalHwirSha256 == a && second.SelectedRootId == "one",
            "explicit nondefault root uses exact artifact and distinct digest domains");
        Check(!first!.IsCurrent(selected, 7) && !second!.IsCurrent(selected, 8) &&
            second.IsCurrent(selected, 7), "root/revision replacement invalidates earlier graph identity");
        Check(HwirGraphCapture.Inspect(selected with { Graph = original.Graph }, 7).Capture is null,
            "wrong top name refuses selected-root graph");

        // A module and a different node kind with the same endpoint ID make
        // the top ambiguous, even though exactly one node is a module.
        var top = selected.Graph.Nodes.Single();
        var topCollision = new StudioGraphNode(top.Id, "conflicting endpoint", StudioGraphNodeKind.Register);
        var ambiguousTop = selected with
        {
            Graph = selected.Graph with { Nodes = [top, topCollision] }
        };
        var reverseTop = selected with
        {
            Graph = selected.Graph with { Nodes = [topCollision, top] }
        };
        Check(HwirGraphCapture.Inspect(ambiguousTop, 7).Capture is null &&
            HwirGraphCapture.Inspect(reverseTop, 7).Capture is null &&
            !second!.IsCurrent(ambiguousTop, 7),
            "cross-kind top ID collision refuses capture in either order and retires prior selection");
        var legacyTop = original.Graph.Nodes.Single();
        Check(HwirGraphCapture.Inspect(original with
        {
            Graph = original.Graph with
            { Nodes = [legacyTop, new StudioGraphNode(legacyTop.Id, "port", StudioGraphNodeKind.InputPort)] }
        }, 7).Capture is null,
            "legacy publication-wide graph also requires a unique top endpoint");
        Check(HwirGraphCapture.Inspect(selected with
        {
            Graph = selected.Graph with { Nodes = [top, top] }
        }, 7).Capture is null &&
            HwirGraphCapture.Inspect(selected with
        {
            Graph = selected.Graph with { Nodes = [topCollision] }
        }, 7).Capture is null,
            "duplicate modules and non-module-only top are both unsupported");
        var ambiguousOther = selected with
        {
            Graph = selected.Graph with { Nodes = [top,
                new StudioGraphNode("other", "duplicate A", StudioGraphNodeKind.Register),
                new StudioGraphNode("other", "duplicate B", StudioGraphNodeKind.Register)] }
        };
        Check(HwirGraphCapture.Inspect(ambiguousOther, 7).Capture is not null &&
            HwirGraphProjection.Index.Create(ambiguousOther.Graph).Find("other") is null,
            "unrelated ambiguous endpoints retain structural preview without selectable duplicate IDs");
        Check(HwirGraphCapture.Inspect(selected with
        {
            SelectedCSharpHlsRootId = " ",
            CSharpHlsDesignIndex = idx with { Roots = [root0, root1 with { RootId = " " }] }
        }, 7).Capture is null,
            "blank explicitly selected root cannot match a malformed blank index entry");
        Check(HwirGraphCapture.Inspect(selected with { SelectedCSharpHlsRootId = "absent" }, 7).Capture is null &&
            HwirGraphCapture.Inspect(selected with { CSharpHlsDesignIndex = idx with { Roots = [root1, root1] } }, 7).Capture is null,
            "absent or ambiguous root cannot fall back");
        Check(HwirGraphCapture.Inspect(selected with { CSharpHlsDesignIndex = idx with { Roots = [root0, root1 with { HwirSha256 = a }] } }, 7).Capture is null,
            "mixed HWIR digest refused");
        var docs = RtlWorkspaceProjection.From(selected, 7);
        Check(RtlWorkspaceProjection.From(original, 7).Count == 2 &&
            docs.Count == 1 && docs[0].Identity.ArtifactId == "r1" && docs[0].CanDisplay,
            "publication-wide legacy read-only view preserved; explicit root exact RTL only");
        Check(RtlArtifactSelection.Resolve(docs, "fixture", 7,
            new RtlDocumentIdentity("fixture", 7, "r0", c), false) is null &&
            RtlArtifactSelection.Resolve(docs, "fixture", 7, docs[0].Identity, true) is null,
            "foreign or stale RTL selection refused");
        var partial = selected with { CSharpHlsDesignIndex = idx with
            { Roots = [root0, root1 with { RtlStatus = "NotRun", RtlArtifactId = null, RtlSha256 = null }] } };
        Check(RtlWorkspaceProjection.From(partial, 7).Count == 0 &&
            RtlWorkspaceProjection.DescribeScope(partial, [], 7, false).StartsWith("NotRun") &&
            HwirGraphCapture.Inspect(partial, 7).Capture is not null,
            "partial HWIR has no substituted RTL");
        var mixedRoot = root1 with { RtlSha256 = c };
        var mixedIndex = idx with { Roots = [root0, mixedRoot] };
        var mixed = selected with { CSharpHlsDesignIndex = mixedIndex };
        Check(!RtlWorkspaceProjection.From(mixed, 7).Single().CanDisplay &&
            RtlWorkspaceProjection.From(selected with { RtlPreviews = [Preview(r0)] }, 7).All(row => !row.CanDisplay),
            "mixed digest and missing selected preview refused");
        var crossKind = selected with { CSharpHlsDesignIndex = idx with
            { Roots = [root0, root1 with { HwirArtifactId = "r1", HwirSha256 = d }] } };
        Check(HwirGraphCapture.Inspect(crossKind, 7).Capture is null &&
            SourceAdmissionProjection.BuildForSession(crossKind, false).Single(row => row.Label == "HWIR artifact identity")
                .Value.StartsWith("Unavailable"), "RTL artifact cannot masquerade as HWIR role");
        Check(RtlWorkspaceProjection.DescribeScope(selected, docs, 7, true).StartsWith("Stale") &&
            RtlWorkspaceProjection.DescribeScope(selected, docs, 7, false).Contains("proof NotRun"),
            "scope never promotes qualification or stale state");
        var refusedRoot = root1 with
        {
            RtlStatus = "Refused", RtlArtifactId = null, RtlSha256 = null,
            RtlCode = "CWHLS2105"
        };
        var refusedIndex = idx with { Roots = [root0, refusedRoot] };
        var refused = selected with { CSharpHlsDesignIndex = refusedIndex };
        Check(RtlWorkspaceProjection.From(refused, 7).Count == 0 &&
            RtlWorkspaceProjection.DescribeScope(refused, [], 7, false).StartsWith("Refused"),
            "refused RTL never substitutes another root");

        var duplicateRtl = selected with
        {
            Artifacts = [Inspect(h0), Inspect(h1), Inspect(r0), Inspect(r1), Inspect(r1)]
        };
        var duplicateDocs = RtlWorkspaceProjection.From(duplicateRtl, 7);
        Check(duplicateDocs.Count == 2 && duplicateDocs.All(row => !row.CanDisplay),
            "duplicate inspected RTL identities cannot display");

        var missingRtl = selected with { Artifacts = [Inspect(h0), Inspect(h1), Inspect(r0)] };
        Check(RtlWorkspaceProjection.From(missingRtl, 7).Count == 0 &&
            RtlWorkspaceProjection.DescribeScope(missingRtl, [], 7, false).StartsWith("Unavailable"),
            "missing selected artifact never displays sibling RTL");

        // A re-selected root is still a new graph view, even at the same UI revision.
        var reselected = selected with { Graph = Graph("m1") };
        Check(!second!.IsCurrent(reselected, 7) &&
            HwirGraphCapture.Inspect(reselected, 7).Capture?.IsCurrent(reselected, 7) == true,
            "repeat root selection retires previous graph reference");

        var nextDocs = RtlWorkspaceProjection.From(selected, 8);
        Check(nextDocs.Count == 1 && nextDocs[0].Identity.Revision == 8 &&
            RtlArtifactSelection.Resolve(nextDocs, "fixture", 8, docs[0].Identity, false) is null,
            "new revision refuses prior RTL identity");

        // A header must not advertise CandidateOnly availability merely because
        // an arbitrary cached document is displayable.
        var foreignRootDocs = RtlWorkspaceProjection.From(original, 7)
            .Where(item => item.Identity.ArtifactId == "r0").ToArray();
        Check(foreignRootDocs.Length == 1 && foreignRootDocs[0].CanDisplay &&
            RtlWorkspaceProjection.DescribeScope(selected, foreignRootDocs, 7, false).StartsWith("Unavailable"),
            "foreign root document cannot establish selected-root availability");
        Check(RtlWorkspaceProjection.DescribeScope(selected, docs, 8, false).StartsWith("Unavailable") &&
            RtlWorkspaceProjection.DescribeScope(selected, nextDocs, 8, false).Contains("proof NotRun") &&
            RtlWorkspaceProjection.DescribeScope(selected, docs, 0, false).StartsWith("Unavailable"),
            "scope uses accepted revision, not cached document revision");
        var wrongProject = selected with { Project = project with { ProjectId = "foreign-project" } };
        Check(RtlWorkspaceProjection.DescribeScope(wrongProject, docs, 7, false).StartsWith("Unavailable"),
            "foreign project document cannot establish scope");
        var changedText = docs[0] with { Text = "module changed; endmodule" };
        var changedSize = docs[0] with { Size = docs[0].Size + 1 };
        Check(RtlWorkspaceProjection.DescribeScope(selected, [changedText], 7, false).StartsWith("Unavailable") &&
            RtlWorkspaceProjection.DescribeScope(selected, [changedSize], 7, false).StartsWith("Unavailable"),
            "same identity with different decoded text or size is not the current preview");
        Check(RtlWorkspaceProjection.DescribeScope(missingRtl, docs, 7, false).StartsWith("Unavailable") &&
            RtlWorkspaceProjection.DescribeScope(mixed, docs, 7, false).StartsWith("Unavailable") &&
            RtlWorkspaceProjection.DescribeScope(duplicateRtl, docs, 7, false).StartsWith("Unavailable"),
            "cached display cannot bypass absent, mixed or duplicate inspected identity");
        Check(RtlWorkspaceProjection.DescribeScope(refused, docs, 7, false).StartsWith("Refused") &&
            RtlWorkspaceProjection.DescribeScope(partial, docs, 7, false).StartsWith("NotRun") &&
            RtlWorkspaceProjection.DescribeScope(selected, docs, 7, true).StartsWith("Stale"),
            "explicit refusal, missing stage and stale states precede cached preview");
        // Root provenance is a separate identity dimension even if two
        // roots publish the exact same inspected RTL artifact and bytes.
        var sharedRoot = root0 with { RtlArtifactId = r1.Id, RtlSha256 = r1.Sha256 };
        var shared = selected with
        {
            CSharpHlsDesignIndex = idx with { Roots = [sharedRoot, root1] }
        };
        var sharedOther = shared with { SelectedCSharpHlsRootId = "zero", Graph = Graph("m0") };
        var sharedDocs = RtlWorkspaceProjection.From(shared, 7);
        var otherDocs = RtlWorkspaceProjection.From(sharedOther, 7);
        Check(sharedDocs.Single().CanDisplay && otherDocs.Single().CanDisplay &&
            sharedDocs[0].Identity.ArtifactId == otherDocs[0].Identity.ArtifactId &&
            sharedDocs[0].Identity.Sha256 == otherDocs[0].Identity.Sha256 &&
            sharedDocs[0].Identity.SelectedRootId == "one" &&
            otherDocs[0].Identity.SelectedRootId == "zero" &&
            sharedDocs[0].Identity != otherDocs[0].Identity,
            "shared RTL bytes never collapse separate selected root identities");
        Check(RtlArtifactSelection.Resolve(otherDocs, "fixture", 7, sharedDocs[0].Identity,
            false, allowInitialSelection: true) is null &&
            RtlArtifactSelection.Resolve(otherDocs, "fixture", 7, otherDocs[0].Identity, false) == otherDocs[0] &&
            RtlWorkspaceProjection.DescribeScope(sharedOther, sharedDocs, 7, false).StartsWith("Unavailable"),
            "same-byte root switch invalidates prior selection and scope header without fallback");
        var publicationWide = RtlWorkspaceProjection.From(shared with { SelectedCSharpHlsRootId = null }, 7)
            .Single(doc => doc.Identity.ArtifactId == r1.Id);
        Check(publicationWide.CanDisplay && publicationWide.Identity.SelectedRootId is null &&
            publicationWide.Identity != sharedDocs[0].Identity &&
            RtlWorkspaceProjection.DescribeScope(shared, [publicationWide], 7, false).StartsWith("Unavailable"),
            "publication-wide inspection cannot stand in for selected-root document identity");
        Check(sharedDocs[0].Identity.ProducerTop == "m1" &&
            sharedDocs[0].Identity.HwirArtifactId == h1.Id &&
            sharedDocs[0].Identity.HwirSha256 == b &&
            sharedDocs[0].Identity.CanonicalHwirSha256 == a,
            "retain reported top and distinct raw/canonical HWIR pins");
        foreach (var changedRoot in new[]
        {
            root1 with { ModuleName = "changed" },
            root1 with { HwirArtifactId = "changed-hwir" },
            root1 with { HwirSha256 = c },
            root1 with { CanonicalHwirSha256 = d }
        })
        {
            var changed = shared with { CSharpHlsDesignIndex = idx with { Roots = [sharedRoot, changedRoot] } };
            var changedDocs = RtlWorkspaceProjection.From(changed, 7);
            Check(changedDocs.Count == 1 && changedDocs[0].Identity != sharedDocs[0].Identity &&
                RtlArtifactSelection.Resolve(changedDocs, "fixture", 7, sharedDocs[0].Identity, false) is null &&
                RtlWorkspaceProjection.DescribeScope(changed, sharedDocs, 7, false).StartsWith("Unavailable"),
                "reported root provenance change invalidates cached RTL even when bytes are unchanged");
        }
        var sameDigestCase = shared with
        {
            CSharpHlsDesignIndex = idx with
            { Roots = [sharedRoot, root1 with { HwirSha256 = b.ToUpperInvariant(), CanonicalHwirSha256 = a.ToUpperInvariant() }] }
        };
        Check(RtlWorkspaceProjection.From(sameDigestCase, 7).Single().Identity == sharedDocs[0].Identity,
            "hexadecimal case alone does not fragment root HWIR identity");
        var blank = shared with
        {
            SelectedCSharpHlsRootId = " ",
            CSharpHlsDesignIndex = idx with { Roots = [sharedRoot, root1 with { RootId = " " }] }
        };
        Check(RtlWorkspaceProjection.From(blank, 7).Count == 0 &&
            RtlWorkspaceProjection.DescribeScope(blank, sharedDocs, 7, false).StartsWith("Blocked"),
            "blank explicit root cannot match a malformed blank index entry");
        foreach (string status in new[] { "NotRun", "Refused" })
        {
            var contradictory = shared with
            {
                CSharpHlsDesignIndex = idx with { Roots = [sharedRoot, root1 with { RtlStatus = status }] }
            };
            Check(RtlWorkspaceProjection.From(contradictory, 7).Count == 0 &&
                RtlWorkspaceProjection.DescribeScope(contradictory, sharedDocs, 7, false).StartsWith("Blocked"),
                "status without RTL cannot silently describe contradictory nonempty pins");
        }
        // Retained publication pins must also retire an otherwise identical
        // root/RTL document without treating a receipt or digest as proof.
        Check(sharedDocs[0].Identity.DesignIndexSchema == idx.Schema &&
            sharedDocs[0].Identity.SnapshotSha256 == idx.SnapshotSha256 &&
            sharedDocs[0].Identity.CompanionSha256 == idx.CompanionSha256 &&
            sharedDocs[0].Identity.PublicationManifestSha256 == d &&
            publicationWide.Identity.DesignIndexSchema is null &&
            publicationWide.Identity.PublicationManifestSha256 is null,
            "root-scoped documents carry retained publication pins; unscoped inspection stays unscoped");
        foreach (var changedPublication in new[]
        {
            shared with { CSharpHlsDesignIndex = shared.CSharpHlsDesignIndex! with
                { Schema = CSharpHlsDesignIndexReader.SchemaV2 } },
            shared with { CSharpHlsDesignIndex = shared.CSharpHlsDesignIndex! with { SnapshotSha256 = c } },
            shared with { CSharpHlsDesignIndex = shared.CSharpHlsDesignIndex! with { CompanionSha256 = c } },
            shared with { ProjectManifestSha256 = c }
        })
        {
            var changedDocs = RtlWorkspaceProjection.From(changedPublication, 7);
            Check(changedDocs.Count == 1 && changedDocs[0].CanDisplay &&
                changedDocs[0].Identity != sharedDocs[0].Identity &&
                RtlArtifactSelection.Resolve(changedDocs, "fixture", 7, sharedDocs[0].Identity, false) is null &&
                RtlWorkspaceProjection.DescribeScope(changedPublication, sharedDocs, 7, false).StartsWith("Unavailable"),
                "publication pin change invalidates old root document and cached scope");
        }
        Check(sharedDocs[0].HwirObservation == RtlHwirObservation.InspectedByteIdentity &&
            publicationWide.HwirObservation == RtlHwirObservation.Unscoped &&
            RtlWorkspaceProjection.DescribeScope(shared, sharedDocs, 7, false)
                .Contains("HWIR byte identity inspected"),
            "matching raw HWIR identity is observed separately from root-scoped RTL display");
        foreach (var inconsistentHwir in new[]
        {
            shared with { Artifacts = shared.Artifacts.Where(i => i.Artifact.Id != h1.Id).ToArray() },
            shared with { Artifacts = shared.Artifacts.Append(Inspect(h1)).ToArray() },
            shared with { Project = shared.Project with { Artifacts = shared.Project.Artifacts.Append(h1).ToArray() } },
            shared with { Artifacts = shared.Artifacts.Select(i => i.Artifact.Id == h1.Id
                ? i with { ActualSha256 = c } : i).ToArray() },
            shared with { CSharpHlsDesignIndex = shared.CSharpHlsDesignIndex! with
                { Roots = [sharedRoot, root1 with { HwirArtifactId = r1.Id, HwirSha256 = d }] } },
            shared with { Artifacts = shared.Artifacts.Select(i => i.Artifact.Id == h1.Id
                ? i with { ActualSize = i.ActualSize + 1 } : i).ToArray() }
        })
        {
            var inspection = RtlWorkspaceProjection.From(inconsistentHwir, 7);
            Check(inspection.Count == 1 && inspection[0].CanDisplay &&
                inspection[0].HwirObservation == RtlHwirObservation.Unavailable &&
                RtlWorkspaceProjection.DescribeScope(inconsistentHwir, inspection, 7, false)
                    .Contains("HWIR byte identity unavailable") &&
                RtlWorkspaceProjection.DescribeScope(inconsistentHwir, sharedDocs, 7, false)
                    .StartsWith("Unavailable"),
                "inconsistent HWIR cannot claim inspected identity or reuse old scope; RTL bytes remain viewable");
        }
        var wrongGraphOnly = shared with { Graph = Graph("unrelated") };
        Check(RtlWorkspaceProjection.From(wrongGraphOnly, 7).Single().HwirObservation ==
            RtlHwirObservation.InspectedByteIdentity &&
            HwirGraphCapture.Inspect(wrongGraphOnly, 7).Capture is null,
            "HWIR byte observation is not the graph/top consistency check");
        // Synthetic retained reader results: these do not exercise the v3
        // decoder or establish a real source/HWIR/RTL mapping.
        var location = new StudioCSharpHlsRtlLocation("src/m1.cs", 2, 3,
            "result-node", "m1", "result", 1, 1);
        var mappedRoot = root1 with { RtlMapping = "ExactLocationCandidate", ExactRtlLocation = location };
        var mapped = shared with
        {
            CSharpHlsDesignIndex = idx with
            { Schema = CSharpHlsDesignIndexReader.SchemaV3, Roots = [sharedRoot, mappedRoot] }
        };
        var mappedDoc = RtlWorkspaceProjection.From(mapped, 7).Single();
        Check(mappedDoc.CanDisplay && mappedDoc.LocationObservation == RtlLocationObservation.ExactLocationCandidate &&
            mappedDoc.LocationCandidate == location && mappedDoc.LocationObservationText.Contains("read-only"),
            "retain one scoped v3 exact location as an unqualified read-only observation");
        Check(RtlWorkspaceProjection.From(shared, 7).Single().LocationObservation == RtlLocationObservation.Unmapped &&
            publicationWide.LocationObservation == RtlLocationObservation.Unscoped &&
            publicationWide.LocationCandidate is null,
            "unmapped and publication-wide states never invent a candidate");
        var movedLocation = mapped with
        {
            CSharpHlsDesignIndex = mapped.CSharpHlsDesignIndex! with
            { Roots = [sharedRoot, mappedRoot with { ExactRtlLocation = location with { RtlColumn = 2 } }] }
        };
        var movedDocs = RtlWorkspaceProjection.From(movedLocation, 7);
        Check(movedDocs[0].Identity != mappedDoc.Identity &&
            RtlArtifactSelection.Resolve(movedDocs, "fixture", 7, mappedDoc.Identity, false) is null &&
            RtlWorkspaceProjection.DescribeScope(movedLocation, [mappedDoc], 7, false).StartsWith("Unavailable"),
            "a changed retained endpoint retires old document identity even with identical bytes");
        foreach (var unsupportedMap in new[]
        {
            mapped with { CSharpHlsDesignIndex = mapped.CSharpHlsDesignIndex! with
                { Schema = CSharpHlsDesignIndexReader.SchemaV2 } },
            mapped with { CSharpHlsDesignIndex = mapped.CSharpHlsDesignIndex! with
                { Roots = [sharedRoot, mappedRoot with { ExactRtlLocation = null }] } },
            mapped with { CSharpHlsDesignIndex = mapped.CSharpHlsDesignIndex! with
                { Roots = [sharedRoot, mappedRoot with { RtlMapping = "Unmapped" }] } },
            mapped with { CSharpHlsDesignIndex = mapped.CSharpHlsDesignIndex! with
                { Roots = [sharedRoot, mappedRoot with { RtlMapping = "Future" }] } },
            mapped with { CSharpHlsDesignIndex = mapped.CSharpHlsDesignIndex! with
                { Roots = [sharedRoot, mappedRoot with { ExactRtlLocation = location with { RtlLine = 0 } }] } },
            mapped with { Artifacts = mapped.Artifacts.Where(i => i.Artifact.Id != h1.Id).ToArray() }
        })
        {
            var observation = RtlWorkspaceProjection.From(unsupportedMap, 7).Single();
            Check(observation.CanDisplay && observation.LocationObservation == RtlLocationObservation.Unavailable &&
                observation.LocationCandidate is null,
                "inconsistent schema, status, endpoint or HWIR pin cannot display an exact location");
        }
        var unavailableRtl = mapped with { RtlPreviews = [] };
        var unavailableDoc = RtlWorkspaceProjection.From(unavailableRtl, 7).Single();
        Check(!unavailableDoc.CanDisplay && unavailableDoc.LocationObservation == RtlLocationObservation.Unavailable &&
            unavailableDoc.LocationCandidate is null,
            "missing decoded RTL preview prevents location presentation");
        var siblingMapped = mapped with { SelectedCSharpHlsRootId = "zero", Graph = Graph("m0") };
        var siblingDoc = RtlWorkspaceProjection.From(siblingMapped, 7).Single();
        Check(siblingDoc.LocationObservation == RtlLocationObservation.Unmapped &&
            siblingDoc.LocationCandidate is null && siblingDoc.Identity != mappedDoc.Identity,
            "same RTL bytes in a sibling root cannot inherit the mapped endpoint");
        return count;
    }
}
