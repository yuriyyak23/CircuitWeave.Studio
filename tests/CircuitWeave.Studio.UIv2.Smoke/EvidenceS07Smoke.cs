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

            check(Refuses(selected, session, 8, false) &&
                  Refuses(selected, session, 7, true),
                "S07 report cannot survive stale epoch or revision");
            check(Refuses(selected, session with
            {
                Artifacts = [inspected with { ActualSize = bytes.Length + 1 }]
            }, 7, false), "S07 wrong admitted size fails closed");
            check(Refuses(selected, session with
            {
                Artifacts = [inspected with { ActualSha256 = otherSha }]
            }, 7, false), "S07 wrong admitted SHA fails closed");
            check(Refuses(selected, session with
            {
                Project = project with { Artifacts = [artifact, artifact] }
            }, 7, false), "S07 duplicate report identity fails closed");
            check(Refuses(selected, session with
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
