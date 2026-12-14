using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Evidence;

/// <summary>S07-B pure/headless tests. Files are synthetic TEST ONLY, not hardware evidence.</summary>
internal static class EvidenceS07Smoke
{
    public static void Run(Action<bool, string> check)
    {
        const string otherSha = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";
        string sha = new('a', 64);
        var id = new EvidenceRowIdentity("project-test", 7, "report-test", sha, "VerificationReport");
        var row = new EvidenceMatrixRow("report:report-test", id, "TEST ONLY property",
            "bounded", EvidenceMethod.Formal, "PASS (producer)", "Unknown",
            EvidenceRowStatus.Unqualified, "No independent verifier", "report-test");
        var matrix = new EvidenceMatrixSnapshot([row], 1, false, "project-test", 7, false);
        var table = EvidenceTableProjection.Select(matrix, null, null,
            "independent verifier", "Status", 42);
        check(table.Rows.Count == 1 && table.Page == 0 && table.Pages == 1,
            "S07 search, sort and bounded page clamp");
        check(EvidenceTableProjection.Select(matrix, null, null,
            "missing claim", "Claim", 0).Matches == 0, "S07 search no invented rows");
        check(EvidenceTableProjection.Select(matrix, null, EvidenceRowStatus.Qualified,
            "", "Claim", 0).Matches == 0, "S07 producer PASS not independently qualified");
        check(EvidenceTableProjection.Compare(matrix,
            matrix with { Revision = 8 }).ExactMatches == 1,
            "S07 identical digest-bound report matches across revisions without proof");
        var metadataChanged = matrix with
        {
            Revision = 8,
            Rows = [row with { Scope = "different bounded scope",
                ProducerReport = "FAIL (producer)" }]
        };
        check(EvidenceTableProjection.Compare(matrix, metadataChanged)
              .ChangedRows.Count == 1,
            "S07 exact bytes permit metadata diff but not verdict promotion");
        var altered = matrix with
        {
            Rows = [row with { Identity = id with { Sha256 = otherSha } }],
            Revision = 8
        };
        var comparison = EvidenceTableProjection.Compare(matrix, altered);
        check(comparison.ExactMatches == 0 && comparison.OnlyLeft == 1 &&
              comparison.OnlyRight == 1,
            "S07 changed SHA never equates same-named property claims");
        check(EvidenceTableProjection.Compare(matrix,
            altered with { ProjectId = "other-project" }).ExactMatches == 0,
            "S07 different projects never joined by matching names");

        foreach (var incomplete in new[]
        {
            matrix with { Truncated = true, TotalRows = 2 },
            matrix with { InventoryRefused = true },
            matrix with { TotalRows = 2 }
        })
        {
            var leftIncomplete = EvidenceTableProjection.Compare(incomplete, matrix);
            var rightIncomplete = EvidenceTableProjection.Compare(matrix, incomplete);
            check(!leftIncomplete.InventoryComplete && !rightIncomplete.InventoryComplete &&
                  leftIncomplete.ChangedRows.Count == 0 && rightIncomplete.ChangedRows.Count == 0 &&
                  leftIncomplete.Explanation.Contains("unavailable", StringComparison.Ordinal),
                "S07 incomplete inventory never reports whole-snapshot matches or absences");
        }
        // TEST ONLY: an ambiguous or refused inventory is not an empty inventory.
        foreach (var invalid in new[]
        {
            matrix with { Rows = [row, row], TotalRows = 2 },
            matrix with { Rows = [row, row with
                { Identity = id with { Sha256 = sha.ToUpperInvariant() } }], TotalRows = 2 },
            matrix with { Rows = [row, row with
                { Identity = id with { Sha256 = otherSha } }], TotalRows = 2 },
            matrix with { Rows = [row with { Identity = id with { Sha256 = "not-a-digest" } }] },
            matrix with { Rows = [row with { Identity = id with { Sha256 = new string('g', 64) } }] },
            matrix with { Rows = [row with { Identity = id with { ProjectId = "other-project" } }] },
            matrix with { Rows = [row with { Identity = id with { ArtifactId = "" } }] },
            matrix with { Rows = [row with { Identity = id with { ViewKind = "Code" } }] },
            matrix with { Rows = [row with { ReportSha256 = otherSha }] },
            matrix with { Rows = [row with { Identity = null, Status = EvidenceRowStatus.Blocked }] },
            matrix with { Rows = [row with { Key = "no-reports", Identity = null,
                Status = EvidenceRowStatus.NotRun, Method = EvidenceMethod.Unknown,
                ArtifactIds = "None", ReportSha256 = sha }] },
            matrix with { Rows = [row, row with { Identity = null }], TotalRows = 2 }
        })
        {
            foreach (var refused in new[] { EvidenceTableProjection.Compare(invalid, matrix),
                         EvidenceTableProjection.Compare(matrix, invalid) })
                check(!refused.InventoryComplete && refused.ExactMatches == 0 &&
                      refused.OnlyLeft == 0 && refused.OnlyRight == 0 &&
                      refused.TotalChangedRows == 0 && refused.ChangedRows.Count == 0 &&
                      refused.Explanation.Contains("unavailable", StringComparison.Ordinal),
                    "S07 ambiguous/invalid identity on either side refuses counts and deltas");
        }

        var empty = matrix with { Rows = [new EvidenceMatrixRow("no-reports", null,
            "No verification evidence", "Unknown", EvidenceMethod.Unknown, "NotRun", "NotRun",
            EvidenceRowStatus.NotRun, "No verification report is published.", "None")] };
        var emptyComparison = EvidenceTableProjection.Compare(empty, matrix);
        check(emptyComparison.InventoryComplete && emptyComparison.ExactMatches == 0 &&
              emptyComparison.OnlyLeft == 0 && emptyComparison.OnlyRight == 1,
            "S07 explicit empty-inventory placeholder remains comparable");
        var normalized = EvidenceTableProjection.Compare(matrix,
            matrix with { Rows = [row with { Identity = id with { Sha256 = sha.ToUpperInvariant() } }] });
        check(normalized.InventoryComplete && normalized.ExactMatches == 1 &&
              normalized.TotalChangedRows == 0,
            "S07 raw report SHA hex case does not change byte identity");
        var otherProject = EvidenceTableProjection.Compare(matrix, matrix with
        {
            ProjectId = "other-project",
            Rows = [row with { Identity = id with { ProjectId = "other-project" } }]
        });
        check(otherProject.InventoryComplete && !otherProject.SameProject &&
              otherProject.ExactMatches == 0 && otherProject.OnlyLeft == 1 && otherProject.OnlyRight == 1,
            "S07 valid distinct projects retain separate report identities");

        foreach (var (changed, field) in new (EvidenceMatrixRow, string)[]
        {
            (row with { IndependentEvidence = "TEST ONLY observation" }, nameof(EvidenceMatrixRow.IndependentEvidence)),
            (row with { IndependentVerifier = "TEST ONLY authority label" }, nameof(EvidenceMatrixRow.IndependentVerifier)),
            (row with { Target = "TEST ONLY different target" }, nameof(EvidenceMatrixRow.Target)),
            (row with { RtlDigest = otherSha }, nameof(EvidenceMatrixRow.RtlDigest)),
            (row with { Assumptions = "TEST ONLY changed domain" }, nameof(EvidenceMatrixRow.Assumptions)),
            (row with { Coverage = "TEST ONLY changed coverage" }, nameof(EvidenceMatrixRow.Coverage)),
            (row with { ArtifactState = EvidenceArtifactState.Stale }, nameof(EvidenceMatrixRow.ArtifactState)),
            (row with { Status = EvidenceRowStatus.Qualified }, nameof(EvidenceMatrixRow.Status))
        })
        {
            var diff = EvidenceTableProjection.Compare(matrix, matrix with { Rows = [changed] });
            check(diff.InventoryComplete && diff.ExactMatches == 1 && diff.TotalChangedRows == 1 &&
                  diff.ChangedRows.Single().ChangedFields.SequenceEqual(new[] { field }) &&
                  diff.Explanation.Contains(field, StringComparison.Ordinal) &&
                  !changed.IsIndependentlyQualified && !changed.CanNavigateToMismatch,
                "S07 same report bytes expose metadata-only changes, never infer authority");
        }
        check(row.Status == EvidenceRowStatus.Unqualified && !row.IsIndependentlyQualified,
            "S07 comparison does not mutate or promote source evidence");

        var manyRows = Enumerable.Range(0, 40).Select(i => row with
        {
            Identity = id with { ArtifactId = "delta-" + i }
        }).ToArray();
        var many = matrix with { Rows = manyRows, TotalRows = manyRows.Length };
        var manyChanged = many with { Rows = manyRows.Select(r => r with { Scope = "changed" }).ToArray() };
        var manyDelta = EvidenceTableProjection.Compare(many, manyChanged);
        check(manyDelta.InventoryComplete && manyDelta.TotalChangedRows == 40 &&
              manyDelta.ChangedRows.Count == 32,
            "S07 metadata delta total is distinct from retained preview");

        // Explicit reader exercises actual captured bytes and again checks manifest identity.
        string root = Directory.CreateTempSubdirectory("cws07-test-only-").FullName;
        try
        {
            string reportDirectory = Path.Combine(root, "reports");
            Directory.CreateDirectory(reportDirectory);
            string file = Path.Combine(reportDirectory, "report.json");
            string content = "{\"rawProducerStatus\":\"PASS\",\"note\":\"TEST ONLY\"}\n";
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            File.WriteAllBytes(file, bytes);
            string actualSha = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var artifact = new StudioArtifactReference("report-1",
                StudioArtifactKind.VerificationReport, "reports/report.json",
                actualSha, bytes.Length, "application/json");
            var inspected = new StudioArtifactInspection(artifact, file,
                actualSha, true, bytes.Length);
            var project = new StudioProjectManifest(StudioContractVersions.Project,
                "project-test", "TEST ONLY", [artifact]);
            var graph = new StudioGraphSnapshot(StudioContractVersions.Graph,
                "test-graph", "top", "TEST ONLY", [], []);
            var session = new StudioWorkspaceSession(Path.Combine(root, "studio.project.json"),
                project, graph, [inspected], null, null, null, null, []);
            // The memo dependency uses reference identity, not record equality.
            var memoKey = new EvidenceProjectionKey(session, 7, false);
            var sameMemoKey = new EvidenceProjectionKey(session, 7, false);
            var memoReplacement = session with { };
            var replacementMemoKey = new EvidenceProjectionKey(memoReplacement, 7, false);
            check(memoKey.Equals(sameMemoKey) && ((object)memoKey).Equals(sameMemoKey) &&
                  memoKey.GetHashCode() == sameMemoKey.GetHashCode(),
                "S07 memo dependency is stable for the same accepted session/revision/freshness");
            check(!memoKey.Equals(replacementMemoKey) && !((object)memoKey).Equals(replacementMemoKey),
                "S07 memo dependency rejects an equal-looking replacement session at the same revision");
            check(!memoKey.Equals(new EvidenceProjectionKey(session, 8, false)) &&
                  !memoKey.Equals(new EvidenceProjectionKey(session, 7, true)) &&
                  !memoKey.Equals(new EvidenceProjectionKey(null, 7, false)),
                "S07 memo dependency invalidates on revision, stale and missing-session changes");
            var memoProjection = memoKey.Build();
            var replacementMemoProjection = replacementMemoKey.Build();
            check(memoProjection.Matrix.IsBoundTo(session) &&
                  !memoProjection.Matrix.IsBoundTo(memoReplacement) &&
                  replacementMemoProjection.Matrix.IsBoundTo(memoReplacement) &&
                  !replacementMemoProjection.Matrix.IsBoundTo(session),
                "S07 rebuilt projections are bound to their exact accepted session");
            check(memoProjection.Matrix.Rows.Single().Status == EvidenceRowStatus.Unqualified &&
                  memoProjection.Qualification.Gate == "Blocked",
                "S07 memo projection never promotes producer evidence into qualification");
            var staleMemoProjection = new EvidenceProjectionKey(session, 7, true).Build();
            check(staleMemoProjection.Matrix.Stale && staleMemoProjection.Qualification.Stale &&
                  staleMemoProjection.Qualification.Gate == "Blocked",
                "S07 stale memo dependency builds a stale blocked projection");
            var missingMemoProjection = new EvidenceProjectionKey(null, 7, false).Build();
            check(missingMemoProjection.Matrix.Rows.Single().Status == EvidenceRowStatus.NotRun &&
                  missingMemoProjection.Qualification.Gate == "Blocked",
                "S07 missing session does not retain previous evidence or qualification");

            var readRow = memoProjection.Matrix.Rows.Single();
            var readSelection = new EvidenceInspectorSelection(session, 7, readRow.Key);
            var readA = EvidenceReadScope.Resolve(null, memoKey, readSelection, readRow);
            check(readA is not null && ReferenceEquals(readA,
                  EvidenceReadScope.Resolve(readA, memoKey, readSelection, readRow)) &&
                  EvidenceReadScope.CanStart(readA, readA, null, false),
                "S07 unchanged rendered report selection can start a read");
            object readOwner = new();
            check(!EvidenceReadScope.CanStart(readA, readA, readOwner, false) &&
                  EvidenceReadScope.CanComplete(readA, readA, readOwner, readOwner, false, false),
                "S07 one report owner until completion");
            var readB = EvidenceReadScope.Resolve(readA, memoKey, readSelection with { }, readRow);
            var readAgainA = EvidenceReadScope.Resolve(readB, memoKey, readSelection, readRow);
            check(!ReferenceEquals(readA, readB) && !ReferenceEquals(readA, readAgainA) &&
                  !EvidenceReadScope.CanComplete(readA, readAgainA, readOwner, readOwner, false, false),
                "S07 A-B-A or equal-looking re-selection cannot revive a late report");
            check(EvidenceReadScope.Resolve(readA, replacementMemoKey, readSelection, readRow) is null &&
                  EvidenceReadScope.Resolve(readA, new EvidenceProjectionKey(session, 8, false), readSelection, readRow) is null &&
                  EvidenceReadScope.Resolve(readA, new EvidenceProjectionKey(session, 7, true), readSelection, readRow) is null,
                "S07 stale or replaced accepted context invalidates report scope");
            check(!EvidenceReadScope.CanComplete(readA, readA, readOwner, readOwner, true, false) &&
                  !EvidenceReadScope.CanComplete(readA, readA, readOwner, new object(), false, false) &&
                  !EvidenceReadScope.CanComplete(readA, null, readOwner, readOwner, false, false),
                "S07 canceled, foreign owner and unmounted completion refused");
            var unknownMatrix = matrix with { Rows = [row with { Method = EvidenceMethod.Unknown, Status = EvidenceRowStatus.Unknown }] };
            check(EvidenceTableProjection.Select(unknownMatrix, EvidenceMethod.Unknown, EvidenceRowStatus.Unknown,
                  "", "Claim", 0).Matches == 1 &&
                  EvidenceTableProjection.Select(unknownMatrix, null, EvidenceRowStatus.Qualified,
                  "", "Claim", 0).Matches == 0,
                "S07 Unknown method/status remains filterable, not qualified");

            check(EvidenceWorkspaceLayout.ResolveCompact(849.9, false) &&
                  !EvidenceWorkspaceLayout.ResolveCompact(850, true) &&
                  EvidenceWorkspaceLayout.ResolveCompact(0, true) &&
                  !EvidenceWorkspaceLayout.ResolveCompact(double.NaN, false),
                "S07 exact DIP threshold and invalid measurement retention");
            check(EvidenceWorkspaceLayout.ShowInlineInspector(true, true) &&
                  !EvidenceWorkspaceLayout.ShowInlineInspector(true, false) &&
                  !EvidenceWorkspaceLayout.ShowInlineInspector(false, true),
                "S07 compact inspector replaces content only when explicitly open");
            check(EvidenceWorkspaceLayout.SideInspectorWidth(true, true) == 0 &&
                  EvidenceWorkspaceLayout.SideInspectorWidth(false, false) == 0 &&
                  EvidenceWorkspaceLayout.SideInspectorWidth(false, true) == 290,
                "S07 wide inspector reserves width only while open");
            var blockedSession = session with
            {
                Artifacts = [inspected with { ActualSha256 = otherSha }]
            };
            var blockedMatrix = EvidenceMatrixProjector.Build(blockedSession, 7, false);
            var blockedRow = blockedMatrix.Rows.Single();
            var diagnostic = new EvidenceInspectorSelection(blockedSession, 7, blockedRow.Key);
            check(diagnostic.Resolve(blockedMatrix, blockedSession, 7, false) is
                { Status: EvidenceRowStatus.Blocked, Identity: null, FailReason.Length: > 0 },
                "S07 blocked report exposes diagnostic details without read authorization");
            check(diagnostic.Resolve(blockedMatrix, session, 7, false) is null &&
                  diagnostic.Resolve(blockedMatrix, blockedSession, 8, false) is null &&
                  diagnostic.Resolve(blockedMatrix, blockedSession, 7, true) is null &&
                  diagnostic.Resolve(blockedMatrix with { Rows = [blockedRow, blockedRow] },
                      blockedSession, 7, false) is null,
                "S07 diagnostic selection rejects replacement sessions, stale revisions and duplicate keys");
            var replacementBlocked = blockedSession with { };
            var replacementBlockedMatrix = EvidenceMatrixProjector.Build(replacementBlocked, 7, false);
            check(diagnostic.Resolve(replacementBlockedMatrix, blockedSession, 7, false) is null &&
                  diagnostic.PrepareDiagnosticCopy(replacementBlockedMatrix, blockedSession, 7, false) is null &&
                  diagnostic.Resolve(EvidenceMatrixProjector.Build(blockedSession, 7, false),
                      blockedSession, 7, false) is not null,
                "S07 diagnostic cannot consume replacement matrix with identical project/revision/key");

            var copyMatrix = blockedMatrix with
            {
                Rows = [blockedRow with { FailReason = "Diagnostic\r\nStatus: PASS " + new string('x', 512),
                    Assumptions = "not part of clipboard summary" }]
            };
            string? copy = diagnostic.PrepareDiagnosticCopy(copyMatrix, blockedSession, 7, false);
            check(copy is not null && copy.Split('\n').Length == 6 &&
                  copy.Contains("\nRevision: 7\nStatus: Blocked\n", StringComparison.Ordinal) &&
                  copy.Contains("Diagnostic  Status: PASS", StringComparison.Ordinal) &&
                  copy.EndsWith("…", StringComparison.Ordinal) &&
                  !copy.Contains("not part of clipboard summary", StringComparison.Ordinal),
                "S07 copy preserves scoped status and bounds producer text to one field");
            check(diagnostic.PrepareDiagnosticCopy(copyMatrix, session, 7, false) is null &&
                  diagnostic.PrepareDiagnosticCopy(copyMatrix, blockedSession, 8, false) is null &&
                  diagnostic.PrepareDiagnosticCopy(copyMatrix, blockedSession, 7, true) is null &&
                  diagnostic.PrepareDiagnosticCopy(copyMatrix with { Rows = [blockedRow, blockedRow] },
                      blockedSession, 7, false) is null,
                "S07 copy rejects replaced, stale and ambiguous selections");

            var projected = EvidenceMatrixProjector.Build(session, 7, false);
            var selected = projected.Rows.Single().Identity!;
            var displayed = EvidenceReportReader.ReadAsync(session, selected, 7, false)
                .GetAwaiter().GetResult();
            check(displayed.Text.Contains("PASS", StringComparison.Ordinal) &&
                  displayed.Observation.Contains("Unknown", StringComparison.Ordinal) &&
                  projected.Rows[0].Status == EvidenceRowStatus.Unqualified,
                "S07 SHA-bound producer PASS text remains unqualified");
            check(displayed.NextOffset is null && displayed.ByteLength == bytes.Length,
                "S07 bounded capture reports true byte count and page end");

            bool Refuses(EvidenceRowIdentity key, StudioWorkspaceSession s,
                long revision, bool stale, int offset = 0)
            {
                try
                {
                    EvidenceReportReader.ReadAsync(s, key, revision, stale, offset)
                        .GetAwaiter().GetResult();
                    return false;
                }
                catch (InvalidDataException) { return true; }
                catch (ArgumentOutOfRangeException) { return true; }
            }

            // Test-only rebinding for metadata negatives: do not let the new
            // session-instance guard mask any earlier role/digest/path assertions.
            EvidenceRowIdentity BoundForTest(EvidenceRowIdentity key, StudioWorkspaceSession s) =>
                key with { SessionPin = new WeakReference<StudioWorkspaceSession>(s) };
            bool RefusesMetadata(EvidenceRowIdentity key, StudioWorkspaceSession s,
                long revision, bool stale) => Refuses(BoundForTest(key, s), s, revision, stale);

            var sameSessionKey = EvidenceMatrixProjector.Build(session, 7, false).Rows.Single().Identity!;
            var replacementSession = session with { };
            var replacementKey = EvidenceMatrixProjector.Build(replacementSession, 7, false).Rows.Single().Identity!;
            check(!ReferenceEquals(session, replacementSession) &&
                  selected.SameSelection(sameSessionKey, session) &&
                  sameSessionKey.IsCurrent(session, 7, false) &&
                  displayed.Identity.SameSelection(sameSessionKey, session),
                "S07 same-session re-projection keeps report selection and loaded page current");
            check(!selected.IsCurrent(replacementSession, 7, false) &&
                  !selected.SameSelection(replacementKey, replacementSession) &&
                  Refuses(selected, replacementSession, 7, false) &&
                  replacementKey.IsCurrent(replacementSession, 7, false) &&
                  !replacementKey.IsCurrent(session, 7, false),
                "S07 identical report bytes and revision do not authorize a replacement session");
            var unbound = new EvidenceRowIdentity(session.Project.ProjectId, 7,
                artifact.Id, actualSha, "VerificationReport");
            check(!unbound.IsCurrent(session, 7, false) && Refuses(unbound, session, 7, false),
                "S07 a scalar report identity without session custody is not readable");
            check(EvidenceTableProjection.Compare(projected,
                    EvidenceMatrixProjector.Build(replacementSession, 7, false)).ExactMatches == 1,
                "S07 historical identical-byte comparison remains available without current selection custody");

            check(Refuses(selected, session, 8, false) &&
                  Refuses(selected, session, 7, true),
                "S07 report cannot survive stale epoch or revision");
            check(RefusesMetadata(selected, session with
            {
                Artifacts = [inspected with { ActualSize = bytes.Length + 1 }]
            }, 7, false), "S07 wrong admitted size fails closed");
            check(RefusesMetadata(selected, session with
            {
                Artifacts = [inspected with { ActualSha256 = otherSha }]
            }, 7, false), "S07 wrong admitted SHA fails closed");
            check(RefusesMetadata(selected, session with
            {
                Project = project with { Artifacts = [artifact, artifact] }
            }, 7, false), "S07 duplicate report identity fails closed");
            var sameIdOther = artifact with { RelativePath = "reports/other.json" };
            var duplicateManifestId = session with
            {
                Project = project with { Artifacts = [artifact, sameIdOther] }
            };
            check(!BoundForTest(selected, duplicateManifestId).IsCurrent(duplicateManifestId, 7, false) &&
                RefusesMetadata(selected, duplicateManifestId, 7, false) &&
                EvidenceMatrixProjector.Build(duplicateManifestId, 7, false).Rows.Single().Identity is null,
                "S07 distinct manifest entries with same ID cannot authorize direct or matrix inspection");

            var duplicateInspection = session with
            {
                Artifacts = [inspected, inspected with { AbsolutePath = Path.Combine(root, "other.json") }]
            };
            var duplicateRows = EvidenceMatrixProjector.Build(duplicateInspection, 7, false).Rows;
            check(duplicateRows.Count == 1 && duplicateRows[0].Status == EvidenceRowStatus.Blocked &&
                duplicateRows[0].Identity is null && duplicateRows[0].ReportSha256 is null &&
                RefusesMetadata(selected, duplicateInspection, 7, false),
                "S07 duplicate raw report IDs give one blocked diagnostic, not arbitrary selectable bytes");

            foreach (string media in new[] { "nextpnr/fpga-text/v1", "NEXTPNR/unknown",
                "opensta/unknown", "OPENROAD/placement-text/v1" })
            {
                var physical = artifact with { MediaType = media };
                var physicalSession = session with
                {
                    Project = project with { Artifacts = [physical] },
                    Artifacts = [inspected with { Artifact = physical }]
                };
                check(!BoundForTest(selected, physicalSession).IsCurrent(physicalSession, 7, false) &&
                    RefusesMetadata(selected, physicalSession, 7, false) &&
                    EvidenceMatrixProjector.Build(physicalSession, 7, false).Rows.Single().Identity is null,
                    "S07 physical report namespace cannot bypass matrix via direct reader");
            }
            var nonReport = artifact with { Kind = StudioArtifactKind.HardwareIr };
            var nonReportSession = session with
            {
                Project = project with { Artifacts = [nonReport] },
                Artifacts = [inspected with { Artifact = nonReport }]
            };
            check(!BoundForTest(selected, nonReportSession).IsCurrent(nonReportSession, 7, false) &&
                RefusesMetadata(selected, nonReportSession, 7, false),
                "S07 report identity cannot authorize another artifact kind");

            var receipt = new StudioArtifactReference("receipt-1", StudioArtifactKind.CandidateRunProvenance,
                "reports/receipt.json", otherSha, 16, "application/json");
            var receiptInspection = new StudioArtifactInspection(receipt,
                Path.Combine(reportDirectory, "receipt.json"), otherSha, true, 16);
            var candidate = new StudioFormalRunCandidate(receipt.Id, otherSha, "sby", "test",
                "test-scope", "PASS", artifact.Id, actualSha, 0, "UNQUALIFIED");
            var candidateSession = session with
            {
                Project = project with { Artifacts = [artifact, receipt] },
                Artifacts = [inspected, receiptInspection],
                FormalRunCandidates = [candidate]
            };
            var candidateRow = EvidenceMatrixProjector.Build(candidateSession, 7, false).Rows.Single();
            var candidateKey = candidateRow.Identity!;
            check(candidateKey.IsCurrent(candidateSession, 7, false) &&
                !selected.IsCurrent(candidateSession, 7, false) &&
                candidateRow.Status == EvidenceRowStatus.Unqualified,
                "S07 exact candidate metadata stays inspectable and unqualified");
            foreach (var changed in new[]
            {
                candidateSession with { Artifacts = [inspected] },
                candidateSession with { Artifacts = [inspected, receiptInspection with { ActualSha256 = actualSha }] },
                candidateSession with { FormalRunCandidates = [candidate with { ReportSha256 = otherSha }] },
                candidateSession with { FormalRunCandidates = [candidate, candidate] },
                candidateSession with { Project = project with { Artifacts = [artifact, receipt, receipt with { RelativePath = "reports/other-receipt.json" }] } }
            })
            {
                check(!BoundForTest(candidateKey, changed).IsCurrent(changed, 7, false) &&
                    RefusesMetadata(candidateKey, changed, 7, false) &&
                    EvidenceMatrixProjector.Build(changed, 7, false).Rows.All(r =>
                        r.Identity is null && r.Status == EvidenceRowStatus.Blocked),
                    "S07 inconsistent candidate cannot bypass receipt binding through direct raw reader");
            }

            var manyInspections = Enumerable.Range(0, EvidenceMatrixProjector.MaxRows + 1)
                .Select(i => inspected with { Artifact = artifact with { Id = $"report-{i:D4}" } })
                .ToArray();
            var manySession = session with
            {
                Project = project with { Artifacts = manyInspections.Select(x => x.Artifact).ToArray() },
                Artifacts = manyInspections
            };
            var prefix = EvidenceMatrixProjector.Build(manySession, 7, false);
            check(prefix.Truncated && !prefix.InventoryRefused &&
                  prefix.TotalRows == EvidenceMatrixProjector.MaxRows + 1 &&
                  prefix.Rows.Count == EvidenceMatrixProjector.MaxRows &&
                  prefix.Rows[0].Identity?.ArtifactId == "report-0000" &&
                  prefix.Rows.All(r => r.Status == EvidenceRowStatus.Unqualified),
                "S07 deterministic row prefix preserves exact total and unqualified status");
            var lateDuplicate = manySession with
            {
                Artifacts = [..manyInspections, manyInspections[0] with
                    { Artifact = manyInspections[0].Artifact with { Kind = StudioArtifactKind.HardwareIr } }]
            };
            var lateRow = EvidenceMatrixProjector.Build(lateDuplicate, 7, false).Rows[0];
            check(lateRow.Identity is null && lateRow.Status == EvidenceRowStatus.Blocked &&
                  RefusesMetadata(prefix.Rows[0].Identity!, lateDuplicate, 7, false),
                "S07 duplicate cross-role inspection beyond visible prefix refuses first report");

            var filler = receipt with { Id = "non-report" };
            var fillerInspection = receiptInspection with { Artifact = filler };
            var atLimit = session with
            {
                Project = project with { Artifacts = [artifact, ..Enumerable.Repeat(filler,
                    EvidenceMatrixProjector.MaxInventoryItems - 1)] },
                Artifacts = [inspected, ..Enumerable.Repeat(fillerInspection,
                    EvidenceMatrixProjector.MaxInventoryItems - 1)]
            };
            var atLimitRow = EvidenceMatrixProjector.Build(atLimit, 7, false).Rows.Single();
            check(atLimitRow.Identity?.IsCurrent(atLimit, 7, false) == true &&
                  atLimitRow.Status == EvidenceRowStatus.Unqualified,
                "S07 exact inventory ceiling permits a unique report");
            foreach (var oversized in new[]
            {
                atLimit with { Project = atLimit.Project with { Artifacts = [..atLimit.Project.Artifacts, filler] } },
                atLimit with { Artifacts = [..atLimit.Artifacts, fillerInspection] },
                session with { FormalRunCandidates = Enumerable.Repeat(candidate,
                    EvidenceMatrixProjector.MaxInventoryItems + 1).ToArray() }
            })
            {
                var refused = EvidenceMatrixProjector.Build(oversized, 7, false);
                check(refused.InventoryRefused && refused.Truncated && refused.TotalRows == 0 &&
                      refused.Rows.Single() is { Identity: null, Status: EvidenceRowStatus.Blocked } &&
                      RefusesMetadata(selected, oversized, 7, false) &&
                      !EvidenceTableProjection.Compare(projected, refused).InventoryComplete,
                    "S07 over-budget manifest, inspections or candidates refuse inventory and direct read");
            }

            check(RefusesMetadata(selected, session with
            {
                Artifacts = [inspected with { AbsolutePath = Path.Combine(root, "outside.json") }]
            }, 7, false), "S07 changed path cannot escape accepted root");
            check(Refuses(selected, session, 7, false, -1),
                "S07 invalid text offset is rejected");

            File.WriteAllText(file, content.Replace("PASS", "FAIL",
                StringComparison.Ordinal));
            check(Refuses(selected, session, 7, false),
                "S07 mutated report bytes after admission are stale");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try
            {
                EvidenceReportReader.ReadAsync(session, selected, 7, false,
                    cancellationToken: cancelled.Token).GetAwaiter().GetResult();
                check(false, "S07 cancellation must prevent work");
            }
            catch (OperationCanceledException)
            {
                check(true, "S07 cancellation prevents report capture");
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
