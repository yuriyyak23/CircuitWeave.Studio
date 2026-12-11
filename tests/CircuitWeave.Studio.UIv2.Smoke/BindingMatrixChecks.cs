using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.State;

internal static class BindingMatrixChecks
{
    internal static void Run(Action<bool, string> check)
    {
        CheckCsrCapture(check);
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
            ManifestContentSha256 = a, LockContentSha256 = b,
            LockDocument = new BindingsLockDocument(d, d, d, d,
                new Dictionary<string, BindingLockDetails>(StringComparer.Ordinal)
                { ["bind-1"] = lockDetails })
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
            new ArtifactDocumentIdentity("test-only", 3, "binding-file", a), "bind-1",
            LockArtifactId: "binding-lock", LockSha256: b);
        check(selection.Resolve(matrix, 3) is not null, "S02 exact selection");
        check(selection.Resolve(matrix, 4) is null, "S02 old revision refused");
        check(selection.Resolve(matrix with { LockSha256 = a }, 3) is null,
            "S02 changing accepted lock SHA clears exact Inspector selection");
        check((selection with { Document = selection.Document with { Sha256 = b } })
            .Resolve(matrix, 3) is null, "S02 wrong manifest hash refused");
        var selectedRow = matrix.Rows[0];
        check(selection.Resolve(matrix with { Rows = [selectedRow, selectedRow] }, 3) is null,
            "S02 duplicate selected rows refuse instead of throwing");
        check(selection.Resolve(matrix with { Rows = [selectedRow,
            selectedRow with { ManifestSha256 = b }] }, 3) is null,
            "S02 duplicate binding ID in another digest domain refuses");
        var unrelatedRow = selectedRow with
        { Entry = selectedRow.Entry with { BindingId = "other" } };
        check(selection.Resolve(matrix with { Rows = [selectedRow, unrelatedRow] }, 3) == selectedRow &&
            selection.Resolve(matrix with { Rows = [selectedRow,
                unrelatedRow with { ManifestArtifactId = "other-manifest" }] }, 3) is null,
            "S02 valid sibling permits selection but mixed manifest sibling refuses");
        check(selection.Resolve(matrix with { Rows = Enumerable.Repeat(selectedRow,
                BindingMatrixProjection.MaxRows + 1).ToArray() }, 3) is null &&
            (selection with { BindingId = "" }).Resolve(matrix, 3) is null,
            "S02 over-budget and blank selection refuse");
        check(Load(report with { ManifestContentSha256 = b }).Availability ==
            BindingMatrixAvailability.Stale, "S02 manifest re-read drift blocked");
        check(Load(report with { LockContentSha256 = a }).Availability ==
            BindingMatrixAvailability.Stale, "S02 lock re-read drift blocked");
        check(Load(report with { LockDocument = report.LockDocument! with { ManifestDigest = b } })
            .Availability == BindingMatrixAvailability.Blocked,
            "S02 wrong digest-pinned manifest/lock pair is Blocked, not compatible");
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
        // S02 test-only 2,000-row budget. Ordering, filters and page counts must remain deterministic.
        var many = Enumerable.Range(0, 2000).Reverse().Select(i =>
            entry with
            {
                BindingId = $"binding-{i:0000}",
                DeclaredManifestStatus = i % 3 == 0 ? "blocked" :
                    i % 3 == 1 ? "proposed" : "verified",
                BlockReason = i % 3 == 0 ? "producer-authored reason only" : null,
                LockMatch = i % 17 == 0 ? BindingLockMatch.Stale :
                    i % 3 == 2 ? BindingLockMatch.Uncheckable : BindingLockMatch.ManifestMatched,
                Hardware = hardware with { ResultWidth = i % 2 == 0 ? 32 : 64 }
            }).ToArray();
        var large = Load(report with { Bindings = many });
        check(large.Availability == BindingMatrixAvailability.Inspected &&
            large.Rows.Count == 2000, "S02 2000-row fixture admitted within 4096-row cap");
        check(BindingMatrixProjection.Count(large.Rows, "", "All") == 2000 &&
            BindingMatrixProjection.Count(large.Rows, "", "Qualified") == 0 &&
            BindingMatrixProjection.Count(large.Rows, "", "Unresolved") == 2000,
            "S02 unqualified and unresolved filters are trust-preserving");
        check(BindingMatrixProjection.Count(large.Rows, "", "All", "candidate") == 2000 &&
            BindingMatrixProjection.Count(large.Rows, "", "All", "unknown-provider") == 0,
            "S02 exact provider filter does not infer provider identity");
        check(BindingMatrixProjection.Count(large.Rows, "", "Lock conflict") > 0 &&
            BindingMatrixProjection.Filter(large.Rows, "", "Lock conflict", "Lock", 0)
                .All(x => x.Entry.LockMatch == BindingLockMatch.Stale),
            "S02 reader-only lock conflict filter");
        check(BindingMatrixProjection.Filter(large.Rows, "", "All", "Source", 0)
            .Select(x => x.BindingId).SequenceEqual(
                Enumerable.Range(0, 35).Select(i => $"binding-{i:0000}")),
            "S02 stable ordinal sort, independent of producer row order");
        check(BindingMatrixProjection.Filter(large.Rows, "", "All", "Source", 57).Count == 5 &&
            BindingMatrixProjection.Filter(large.Rows, "", "All", "Source", 58).Count == 0,
            "S02 last bounded page and out-of-range page");
        check(BindingMatrixProjection.Filter(large.Rows, "", "All", "Width", 0,
            descending: true).All(x => x.Entry.Hardware.ResultWidth == 64),
            "S02 descending typed numeric width");
        check(Load(report with { Bindings = Enumerable.Range(0, BindingMatrixProjection.MaxRows + 1)
            .Select(i => entry with { BindingId = $"over-{i:0000}" }).ToArray() }).Availability ==
            BindingMatrixAvailability.Blocked, "S02 over-budget 4097 refused");
        check(large.Rows.All(x => x.Qualification == "Unqualified") &&
            large.Rows.Where(x => x.ReasonCode == "PRODUCER_BLOCKED")
                .All(x => x.ReasonOrigin.Contains("Producer-authored", StringComparison.Ordinal)),
            "S02 producer free text is not independently validated");

        // Cached order and bounded pages retain the legacy filter/sort semantics.
        var prepared = BindingMatrixProjection.PrepareRows(large, "", "All", "Source");
        var firstPage = BindingMatrixProjection.GetPage(prepared, -1);
        var lastPage = BindingMatrixProjection.GetPage(prepared, int.MaxValue);
        check(firstPage.MatchCount == 2000 && firstPage.PageCount == 58 &&
            firstPage.Index == 0 && firstPage.Rows.SequenceEqual(
                BindingMatrixProjection.Filter(large.Rows, "", "All", "Source", 0)),
            "S02 prepared rows preserve first page and clamp negative index");
        check(lastPage.Index == 57 && lastPage.Rows.Count == 5 &&
            lastPage.Rows.SequenceEqual(BindingMatrixProjection.Filter(
                large.Rows, "", "All", "Source", 57)),
            "S02 prepared rows preserve last page and clamp excessive index");
        var preparedWidths = BindingMatrixProjection.PrepareRows(large, "", "All", "Width",
            descending: true);
        check(BindingMatrixProjection.GetPage(preparedWidths, 1).Rows.SequenceEqual(
            BindingMatrixProjection.Filter(large.Rows, "", "All", "Width", 1, descending: true)),
            "S02 prepared rows preserve descending numeric sort and tie break");
        var emptyPage = BindingMatrixProjection.GetPage(
            BindingMatrixProjection.PrepareRows(large, "", "Qualified", "Source"), 7);
        check(emptyPage.MatchCount == 0 && emptyPage.PageCount == 1 &&
            emptyPage.Index == 0 && emptyPage.Rows.Count == 0,
            "S02 prepared Qualified filter cannot invent qualification");
        check(BindingMatrixProjection.GetPage(
            BindingMatrixProjection.PrepareRows(matrix, "", "All", "Source"), 8).Rows.Count == 1,
            "S02 replacement single-row matrix clamps prior page");
        check(BindingMatrixProjection.PrepareRows(null, "", "All", "Source").Count == 0 &&
            BindingMatrixProjection.PrepareRows(large with
            { Availability = BindingMatrixAvailability.Stale }, "", "All", "Source").Count == 0,
            "S02 no or stale snapshot cannot prepare rows");
        var atLimit = Load(report with { Bindings = Enumerable.Range(0, BindingMatrixProjection.MaxRows)
            .Select(i => entry with { BindingId = $"limit-{i:0000}" }).ToArray() });
        var preparedLimit = BindingMatrixProjection.PrepareRows(atLimit, "", "All", "Source");
        check(preparedLimit.Count == BindingMatrixProjection.MaxRows &&
            BindingMatrixProjection.GetPage(preparedLimit, int.MaxValue).Rows.Count == 1,
            "S02 exactly 4096 rows retain the final bounded page");
        var overBudget = preparedLimit.Concat(preparedLimit.Take(1)).ToArray();
        check(BindingMatrixProjection.PrepareRows(atLimit with { Rows = overBudget },
            "", "All", "Source").Count == 0 &&
            BindingMatrixProjection.GetPage(overBudget, 0).Rows.Count == 0,
            "S02 direct projection refuses over-budget inputs");

        // Same displayed provider ID is not a proof of unique IP provider identity.
        var providerCollision = Load(report with { Bindings =
        [
            entry,
            entry with
            {
                BindingId = "bind-2",
                Implementation = implementation with { ProviderVersion = "different-version" }
            }
        ] });
        check(BindingMatrixProjection.Count(providerCollision.Rows, "", "All", "candidate") == 2 &&
            BindingMatrixProjection.Count(providerCollision.Rows, "", "Qualified") == 0,
            "S02 provider display-name collision is not independently qualified");
        var declaredVersions = BindingTriageProjection.Build(providerCollision);
        check(declaredVersions.Providers.Count == 2 &&
            declaredVersions.Providers.All(x => x.Key == "candidate") &&
            declaredVersions.Providers.Select(x => x.ProviderVersion)
                .OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(
                    new[] { "1.0", "different-version" }),
            "S02 provider triage keeps separately authored versions distinct");
        check(BindingMatrixProjection.Count(providerCollision.Rows, "", "All", "candidate",
            exactProvider: true, providerVersion: "1.0", exactVersion: true) == 1 &&
            BindingMatrixProjection.Count(providerCollision.Rows, "", "All", "candidate",
            exactProvider: true, providerVersion: "different-version", exactVersion: true) == 1,
            "S02 click-through restricts exact provider ID plus version");
        check(BindingMatrixProjection.Count(providerCollision.Rows, "", "All", "candidate",
            exactProvider: true, providerVersion: "not-a-version", exactVersion: true) == 0,
            "S02 missing provider version cannot silently join another declared version");
        check(BindingMatrixProjection.PrepareRows(providerCollision, "", "All", "Source",
            "candidate", exactProvider: true, providerVersion: "1.0", exactVersion: true)
            .SequenceEqual(BindingMatrixProjection.Filter(providerCollision.Rows, "", "All",
                "Source", 0, "candidate", exactProvider: true, providerVersion: "1.0",
                exactVersion: true)), "S02 prepared rows preserve exact provider/version filter");



        // Stage III pure triage uses only the accepted, bounded v0.2 authoring rows.
        var triage = BindingTriageProjection.Build(large);
        check(triage.Total == 2000 &&
            triage.Blocked + triage.Unknown + triage.Proposed == 2000 &&
            triage.Reasons.Sum(g => g.Total) == 2000 &&
            triage.Providers.Sum(g => g.Total) == 2000,
            "S02 triage partitions all 2000 accepted authoring rows without promoting evidence");
        check(triage.Reasons.All(g => g.Origin.Contains("unqualified", StringComparison.OrdinalIgnoreCase) ||
            g.Origin.Contains("verification", StringComparison.OrdinalIgnoreCase) ||
            g.Origin.Contains("trust gate", StringComparison.OrdinalIgnoreCase)),
            "S02 triage reasons retain their declared or structural origins");
        check(triage.Reasons.SequenceEqual(triage.Reasons.OrderByDescending(g => g.Blocked)
            .ThenByDescending(g => g.Unknown).ThenByDescending(g => g.Total)
            .ThenBy(g => g.Key, StringComparer.Ordinal)),
            "S02 reason groups sorted deterministically");
        var blockedGroup = triage.Reasons.First(g => g.Key == "PRODUCER_BLOCKED");
        check(BindingMatrixProjection.Count(large.Rows, "", "All", reasonCode: blockedGroup.Key) ==
            blockedGroup.Total &&
            BindingMatrixProjection.Filter(large.Rows, "", "All", "Source", 0,
                reasonCode: blockedGroup.Key).All(r => r.ReasonCode == blockedGroup.Key),
            "S02 clicking a reason selects exactly its reader/authoring code");
        check(BindingMatrixProjection.Count(large.Rows, "", "Reader issue") == triage.LockIssues,
            "S02 reader-issue lens agrees with triage lock state");
        check(BindingTriageProjection.Build(BindingMatrixSnapshot.Empty("test",
            BindingMatrixAvailability.Blocked, "bad SHA")).Total == 0,
            "S02 blocked matrix cannot emit triage counts");
        check(BindingTriageProjection.Build(large with
            { Rows = large.Rows.Concat(large.Rows).ToArray() }).Total == 0,
            "S02 over-budget or ambiguous triage input is refused");

        var triageRow = matrix.Rows[0];
        check(BindingTriageProjection.Build(matrix with { Rows =
            [triageRow with { ManifestArtifactId = "foreign" }] }).Total == 0 &&
            BindingTriageProjection.Build(matrix with { Rows =
            [triageRow with { ManifestSha256 = b }] }).Total == 0,
            "S02 triage refuses mixed manifest identity and digest");
        check(BindingTriageProjection.Build(matrix with { Rows =
            [triageRow with { ReasonCode = "" }] }).Total == 0 &&
            BindingTriageProjection.Build(matrix with { Rows =
            [triageRow with { Resolution = (BindingMatrixResolution)99 }] }).Total == 0,
            "S02 triage refuses malformed reason or resolution without fabricated counts");
        var reorderedTriage = BindingTriageProjection.Build(large with
            { Rows = large.Rows.Reverse().ToArray() });
        check(reorderedTriage.Reasons.SequenceEqual(triage.Reasons) &&
            reorderedTriage.Providers.SequenceEqual(triage.Providers),
            "S02 group counts and first exact ordinal binding are independent of input order");

        var similarProvider = Load(report with { Bindings =
        [
            entry,
            entry with { BindingId = "another", Implementation =
                implementation with { ProviderId = "candidate-next" } }
        ] });
        check(BindingMatrixProjection.Count(similarProvider.Rows, "", "All", "candidate") == 2 &&
            BindingMatrixProjection.Count(similarProvider.Rows, "", "All", "candidate",
                exactProvider: true) == 1,
            "S02 triage exact provider grouping never joins prefix-colliding provider IDs");
        check(BindingMatrixProjection.Count(similarProvider.Rows, "", "Provider missing") == 0 &&
            BindingMatrixProjection.Count(Load(report with { Bindings =
            [
                entry with { Implementation = implementation with { ProviderId = null } }
            ] }).Rows, "", "Provider missing") == 1,
            "S02 missing provider ID is not treated as a real provider");

        BindingArtifactChoiceChecks.Run(check, session);
        BindingLockComparisonChecks.Run(check, matrix, report);

    }

    private static void CheckCsrCapture(Action<bool, string> check)
    {
        const string projectId = "hybridcpu-csr-access";
        const string receiptId = "csr-access-run-receipt";
        const string runId = "csr-access-run-hwir";
        const string previewId = "preview";
        const string outputId = "csr-access-rtl";
        string receiptSha = new('a', 64), runSha = new('b', 64);
        string previewSha = new('c', 64), outputSha = new('d', 64);

        static StudioArtifactInspection Pin(string id, StudioArtifactKind kind, string sha) =>
            new(new StudioArtifactReference(id, kind, id + ".txt", sha, 16), id + ".txt", sha, true, 16);

        var pin = Pin(receiptId, StudioArtifactKind.CandidateRunProvenance, receiptSha);
        var run = Pin(runId, StudioArtifactKind.CandidateRunProvenance, runSha);
        var preview = Pin(previewId, StudioArtifactKind.HardwareIr, previewSha);
        var output = Pin(outputId, StudioArtifactKind.SystemVerilog, outputSha);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture", "top", "test-only", [], []);
        var project = new StudioProjectManifest(StudioContractVersions.Project, projectId, "test-only",
            [pin.Artifact, run.Artifact, preview.Artifact, output.Artifact], DefaultGraphArtifactId: previewId);
        var receipt = new StudioCsrCandidateRunReceipt(projectId, "test-only", receiptSha, "candidate-rtl-simulated",
            "StructuralOnly", [], 1, 1, "reported only", "test", receiptSha, receiptSha, "test", receiptSha,
            [new(outputId, outputSha)], runSha, previewSha, true);
        var session = new StudioWorkspaceSession("fixture", project, graph, [pin, run, preview, output],
            null, null, null, null, [], CsrCandidateRunReceipt: receipt,
            CsrCandidateRunHwir: new(runId, runSha, graph, true));

        check(CsrCaptureProjection.IsAdmitted(session, 1, false) &&
            CsrCaptureProjection.ResolveRunGraph(session, 1, false)?.ArtifactId == runId &&
            !CsrCaptureProjection.IsAdmitted(session, 1, true),
            "S02 CSR capture admits exact candidate pins only for a current view");

        var aliased = Pin("receipt-alias", StudioArtifactKind.CandidateRunProvenance, receiptSha);
        check(!CsrCaptureProjection.IsAdmitted(session with
        {
            Project = project with { Artifacts = [aliased.Artifact, run.Artifact, preview.Artifact, output.Artifact] },
            Artifacts = [aliased, run, preview, output]
        }, 1, false), "S02 equivalent receipt bytes on another artifact ID cannot replace the receipt");

        check(CsrCaptureProjection.ResolveRunGraph(session with
        {
            Artifacts = [pin, run with { ActualSize = run.ActualSize + 1 }, preview, output]
        }, 1, false) is null, "S02 wrong run graph size refuses structural drill-down");
    }
}
