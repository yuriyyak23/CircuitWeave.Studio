// SPDX-License-Identifier: GPL-3.0-only
// EXT11 is a standalone measurement executable; not an EDA runner or verification authority.
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Export.GraphLayouts;
using CircuitWeave.Studio.GraphNavigation;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.SnapshotIndex;
using CircuitWeave.Studio.Traces.VcdIndex;

internal static class Program
{
    private const long MiB = 1024L * 1024;
    private static int _passed;

    private static async Task<int> Main(string[] args)
    {
        try
        {
            Report("environment", new
            {
                os = RuntimeInformation.OSDescription,
                architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                runtime = RuntimeInformation.FrameworkDescription,
                cpus = Environment.ProcessorCount,
                sdk = "from global.json; inspect dotnet --info separately",
                graphviz = "not invoked unless explicit approval",
                wellen = "NOT RUN: no supported pinned native .NET ABI in EXT11",
                elkjs = "NOT RUN: no audited isolated JS runner in EXT11"
            });
            if (args.Length == 1 && args[0] == "--test")
            {
                await RegressionAsync();
                Report("test_summary", new { status = "PASS", groups = _passed, corpus = "synthetic controls and real temporary file IO; NOT a representative EDA corpus" });
                return 0;
            }
            if (args.Length > 0 && args[0] == "--bench")
            {
                await BenchmarkAsync(args.Skip(1).ToArray());
                return 0;
            }
            throw new ArgumentException("Usage: --test OR --bench --project ABSOLUTE --project-sha256 LOWERCASE_SHA256 [--vcd ABSOLUTE --vcd-sha256 LOWERCASE_SHA256] [--approve-graphviz --graphviz-exe ABSOLUTE --graphviz-sha256 LOWERCASE_SHA256 --graphviz-version EXACT_VERSION]");
        }
        catch (Exception ex)
        {
            Report("failure", new { status = "FAIL_OR_BLOCKED", exception = ex.GetType().Name, diagnostic = ex.Message });
            return 1;
        }
    }

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    private static void Reject<T>(Action action, string label) where T : Exception
    {
        try { action(); }
        catch (T) { Pass(label); return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name + ": " + label);
    }

    private static async Task RejectAsync<T>(Func<Task> action, string label) where T : Exception
    {
        try { await action(); }
        catch (T) { Pass(label); return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name + ": " + label);
    }

    private static void Pass(string label)
    {
        _passed++;
        Report("test", new { status = "PASS", label });
    }

    private static StudioGraphSnapshot Graph(int children, string snapshot = "ext11-fixture")
    {
        var nodes = new List<StudioGraphNode>(children + 1)
        {
            new("module:top", "Top", StudioGraphNodeKind.Module)
        };
        var edges = new List<StudioGraphEdge>(children * 2);
        for (int i = 0; i < children; i++)
        {
            string id = "op:" + i.ToString("D6", CultureInfo.InvariantCulture);
            nodes.Add(new(id, "identical display label", StudioGraphNodeKind.Operation, "module:top"));
            edges.Add(new("a:" + id, "module:top", id, StudioGraphEdgeKind.Data));
            edges.Add(new("b:" + id, id, "module:top", StudioGraphEdgeKind.Clock));
        }
        return new(StudioContractVersions.Graph, snapshot, "module:top", "EXT11 synthetic",
            nodes, edges, null, StudioDocumentTrust.StructuralOnly);
    }

    private static async Task RegressionAsync()
    {
        var small = Graph(3);
        var first = GraphNavigationIndex.Create(small);
        Check(first.NodeCount == 4 && first.EdgeCount == 6 &&
              first.GetChildren("module:top", take: 2).HasMore &&
              first.GetChildren("module:top", offset: 2).TotalCount == 3,
              "CSR indexed paging");
        Pass("CSR paged navigation");

        Reject<InvalidDataException>(() => GraphNavigationIndex.Create(small with
        {
            Nodes = small.Nodes.Concat(new[] { small.Nodes[1] }).ToArray()
        }), "duplicate node ID");
        Reject<InvalidDataException>(() => GraphNavigationIndex.Create(small with
        {
            Nodes = new CountOnlyList<StudioGraphNode>(GraphNavigationIndex.MaximumNodes + 1)
        }), "oversized graph count rejected before materialization");
        Reject<ArgumentOutOfRangeException>(() =>
            new SnapshotIndexLimits(MaxArtifactBytes: 33 * MiB).Validate(),
            "oversized artifact read limit rejected");
        Reject<InvalidDataException>(() => GraphNavigationIndex.Create(small with
        {
            Edges = small.Edges.Concat(new[] { small.Edges[0] }).ToArray()
        }), "duplicate edge ID");
        Reject<InvalidDataException>(() => GraphNavigationIndex.Create(small with
        {
            Nodes = small.Nodes.Select((n, i) => i == 1
                ? n with { DisplayName = new string('X', GraphNavigationIndex.MaximumLabelLength + 1) }
                : n).ToArray()
        }), "oversized node label");
        Reject<InvalidDataException>(() => GraphNavigationIndex.Create(small with
        {
            Edges = small.Edges.Select((e, i) => i == 0
                ? e with { Label = new string('Y', GraphNavigationIndex.MaximumLabelLength + 1) }
                : e).ToArray()
        }), "oversized edge label");
        Reject<InvalidDataException>(() => GraphNavigationIndex.Create(small with
        {
            Edges = new[] { new StudioGraphEdge("bad", "module:top", "missing", StudioGraphEdgeKind.Data) }
        }), "missing edge endpoint");

        var json = JsonSerializer.Serialize(small, StudioJson.Options);
        var duplicateJson = json.Replace("\"snapshotId\":", "\"snapshotId\":\"forged\",\"snapshotId\":", StringComparison.Ordinal);
        Reject<JsonException>(() => StudioJson.DeserializeStrict<StudioGraphSnapshot>(
            Encoding.UTF8.GetBytes(duplicateJson)), "malformed duplicate JSON property");
        Reject<JsonException>(() => StudioJson.DeserializeStrict<StudioGraphSnapshot>(
            Encoding.UTF8.GetBytes("{unclosed")), "malformed graph JSON");

        var state = GraphNavigationState.Initial(first).Select(first, "op:000000");
        var newer = GraphNavigationIndex.Create(Graph(1, small.SnapshotId) with
        {
            Nodes = new[]
            {
                new StudioGraphNode("module:top", "Top", StudioGraphNodeKind.Module),
                new StudioGraphNode("different", "identical display label", StudioGraphNodeKind.Operation, "module:top")
            },
            Edges = Array.Empty<StudioGraphEdge>()
        });
        Reject<InvalidOperationException>(() => state.Select(newer, "different"),
            "stale selection from old instance rejected");
        var rebound = state.Rebind(newer, "graph");
        Check(rebound.SelectedNodeId is null && rebound.HighlightedGraphNodeId is null &&
              rebound.FocusNodeId == newer.TopModuleId && rebound.InferredSignalId is null,
            "stale IDs must clear without display-name matching");
        Pass("rebinding same SnapshotId does not resurrect stale selection");

        using (var alreadyCancelled = new CancellationTokenSource())
        {
            alreadyCancelled.Cancel();
            Reject<OperationCanceledException>(() =>
                GraphNavigationIndex.Create(small, alreadyCancelled.Token),
                "pre-cancelled index build");
        }
        using (var race = new CancellationTokenSource())
        {
            var input = Graph(4096);
            var wrapped = input with
            {
                Nodes = new CancelOnReadList<StudioGraphNode>(input.Nodes, race, 2048)
            };
            Reject<OperationCanceledException>(() =>
                GraphNavigationIndex.Create(wrapped, race.Token),
                "mid-build cancellation race");
        }
        using (var readCancelled = new CancellationTokenSource())
        {
            readCancelled.Cancel();
            Reject<OperationCanceledException>(() =>
                first.GetIncidentEdges("module:top", cancellationToken: readCancelled.Token),
                "cancelled pagination");
        }

        var fixture = Graph(20_000);
        var (indexed, construction) = await MeasureAsync("synthetic_graph_csr_build_20k",
            () => Task.FromResult(GraphNavigationIndex.Create(fixture)));
        Check(indexed.NodeCount == fixture.Nodes.Count &&
              indexed.EdgeCount == fixture.Edges.Count,
              "index size mismatch");
        // CI guardrails, NOT measured baselines on production EDA artifacts.
        Check(construction.ElapsedMs < 30_000 && construction.AllocatedBytes < 768 * MiB,
              "synthetic CSR guardrail: 30s or 768MiB gross allocations exceeded");

        var sample = fixture.Nodes.Take(64).Select(n => n.Id).ToArray();
        var (indexedCount, csr) = await MeasureAsync("synthetic_csr_64_queries",
            () => Task.FromResult(sample.Sum(id => (long)indexed.GetIncidentEdges(id).TotalCount)));
        var (scanCount, scan) = await MeasureAsync("synthetic_linear_scan_64_queries",
            () => Task.FromResult(sample.Sum(id => (long)fixture.Edges.Count(e =>
                e.FromId == id || e.ToId == id))));
        Check(indexedCount == scanCount, "CSR and linear baseline disagree on incident edge counts");
        var checkedEdges = CheckExactIncidentPages(indexed, fixture, sample.Take(8));
        Report("page_integrity", new { corpus = "SYNTHETIC_CONTROL_NOT_EDA",
            checkedNodeIds = 8, checkedEdges });
        // The oracle must reject an equal-sized edge set whose ID was replaced:
        // comparing TotalCount alone would incorrectly pass this negative case.
        var forgedEdges = fixture.Edges.Select((edge, i) =>
            i == 0 ? edge with { Id = "forged:" + edge.Id } : edge).ToArray();
        Reject<InvalidOperationException>(() =>
            CheckExactIncidentPages(indexed, fixture with { Edges = forgedEdges },
                new[] { "module:top" }),
            "edge-page oracle catches substituted identity with unchanged count");
        Report("comparison", new { dataKind = "SYNTHETIC_CONTROL_NOT_EDA",
            indexedQueriesMs = csr.ElapsedMs, linearBaselineMs = scan.ElapsedMs,
            csrBuildNodesPerSecond = Rate(indexed.NodeCount, construction.ElapsedMs),
            indexedCount, scanCount });
        Pass("synthetic 20k / 40k CSR regression budget and exact linear baseline");

        await DiskAndCacheRegressionAsync();
        await VcdRegressionAsync();
    }

    // Validate full page contents, not only TotalCount: totals can match while
    // selection order, omitted edges or repeated pages are wrong.
    private static long CheckExactIncidentPages(
        GraphNavigationIndex index, StudioGraphSnapshot graph, IEnumerable<string> ids)
    {
        long compared = 0;
        foreach (var nodeId in ids)
        {
            var expected = graph.Edges.Where(e => e.FromId == nodeId || e.ToId == nodeId)
                .Select(e => e.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
            var next = 0;
            while (next < expected.Length)
            {
                var page = index.GetIncidentEdges(nodeId, offset: next, take: 128);
                Check(page.TotalCount == expected.Length &&
                      page.Items.Length > 0, "CSR returned inconsistent page total/length");
                for (var i = 0; i < page.Items.Length; i++)
                    Check(next + i < expected.Length &&
                          page.Items[i].Id == expected[next + i],
                          "CSR page ordering, identity or contents differ from source");
                next += page.Items.Length;
            }
            var tail = index.GetIncidentEdges(nodeId, offset: next, take: 128);
            Check(tail.Items.IsEmpty && !tail.HasMore &&
                  tail.TotalCount == expected.Length,
                  "CSR page terminal boundary is inconsistent");
            compared += next;
        }
        return compared;
    }

    private static SnapshotBuildIdentity UnqualifiedBuild(StudioWorkspaceSession accepted) =>
        new(SnapshotIndexContract.Version, "ext11-benchmark-not-a-producer-build",
            "benchmark", "portable", "ext11-read-only", null, null, null,
            accepted.SourceMap?.Mappings.Select(m => m.SourceIdentityDigest)
                .Distinct(StringComparer.Ordinal).ToArray() ?? Array.Empty<string>());

    private static async Task DiskAndCacheRegressionAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "cwstudio-ext11-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var hwir = """
                {"schemaVersion":"hwir/v0.1","topModule":"top","modules":[
                  {"id":"top","name":"top","ports":[],"nodes":[
                     {"id":"add","opcode":"add_wrap","operands":["a","b"]}
                  ],"instances":[]}
                ]}
                """;
            var data = Encoding.UTF8.GetBytes(hwir);
            var digest = Sha(data);
            var folder = Path.Combine(root, "snapshots", digest);
            Directory.CreateDirectory(folder);
            var artifactPath = Path.Combine(folder, "hwir-preview.json");
            await File.WriteAllBytesAsync(artifactPath, data);
            var artifact = new StudioArtifactReference("hwir", StudioArtifactKind.HardwareIr,
                "snapshots/" + digest + "/hwir-preview.json", digest, data.Length);
            var manifest = new StudioProjectManifest(StudioContractVersions.Project,
                "ext11-project", "immutable test fixture", new[] { artifact }, "hwir");
            var manifestPath = Path.Combine(root, "studio.project.json");
            await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, StudioJson.Options));
            var opened = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
            Check(opened.Success && opened.Value is not null, "real fixture admission failed");
            var accepted = opened.Value!;
            var identity = UnqualifiedBuild(accepted);
            var reader = new SnapshotIndexReader();
            var first = await reader.ReadAsync(accepted, identity);
            Check(first.EvidenceStatus == StudioEvidenceStatus.NotRun &&
                  first.Trust == StudioDocumentTrust.StructuralOnly &&
                  first.Telemetry.FilesHashed == 1 && first.GraphDigest.Length == 64,
                  "snapshot digest / trust / byte pin invariant");
            var rebuilt = await reader.ReadAsync(accepted, identity);
            Check(first.CacheDigest == rebuilt.CacheDigest, "digest instability");
            var cache = new SnapshotLruCache(4 * MiB);
            Check(ReferenceEquals(first, cache.Remember(first)), "cache insertion");
            Check(ReferenceEquals(first, cache.Remember(rebuilt)), "cache should hit for identical pins");
            Check(cache.Telemetry.Hits == 1 && cache.Telemetry.EntryCount == 1, "cache hit telemetry");
            cache.Invalidate();
            Check(cache.Telemetry.EntryCount == 0 && cache.Telemetry.ResidentBytes == 0,
                  "invalidation must clear resident references");
            Pass("real pinned artifact reader and immutable digest/LRU invariants");

            await File.AppendAllTextAsync(artifactPath, "tamper");
            await RejectAsync<InvalidDataException>(() => reader.ReadAsync(accepted, identity),
                "post-admission artifact tamper rejected");
            await File.WriteAllBytesAsync(artifactPath, data);
            await File.AppendAllTextAsync(manifestPath, " ");
            var byteChanged = await reader.ReadAsync(accepted, identity);
            Check(first.ManifestId != byteChanged.ManifestId &&
                  first.CacheDigest != byteChanged.CacheDigest,
                  "manifest byte change must not reuse immutable digest/cache key");
            Pass("semantically equal republished manifest has distinct byte digest");
            var changedManifest = (await File.ReadAllTextAsync(manifestPath))
                .Replace("immutable test fixture", "changed without readmission",
                    StringComparison.Ordinal);
            await File.WriteAllTextAsync(manifestPath, changedManifest);
            await RejectAsync<InvalidDataException>(() => reader.ReadAsync(accepted, identity),
                "semantically changed manifest rejected after admission");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task VcdRegressionAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), "cwstudio-ext11-" + Guid.NewGuid().ToString("N") + ".vcd");
        try
        {
            const string valid = """
                $date now $end
                $version EXT11 $end
                $timescale 1ns $end
                $scope module top $end
                $var wire 1 ! clk $end
                $upscope $end
                $enddefinitions $end
                #0
                0!
                #10
                1!
                """;
            var reader = new VcdIndexedReader();
            await File.WriteAllTextAsync(path, "$bogus $end\n");
            var malformed = await reader.BuildIndexAsync(path);
            Check(!malformed.Success && malformed.Value is null, "malformed VCD accepted");
            Pass("malformed VCD fails closed");
            await File.WriteAllTextAsync(path, valid);
            var indexed = await reader.BuildIndexAsync(path);
            Check(indexed.Success && indexed.Value is not null, "valid VCD fixture was rejected");
            var page = await reader.ReadRangeAsync(indexed.Value!, 0, 10);
            Check(page.Success && page.Value is not null, "valid VCD range unavailable");
            await File.AppendAllTextAsync(path, "#11\n0!\n");
            var stale = await reader.ReadRangeAsync(indexed.Value!, 0, 12);
            Check(!stale.Success && stale.Value is null, "stale VCD cursor not invalidated");
            Pass("VCD sparse index and stale-file refusal");
            Check(VcdIndexedReader.MaxFileBytes == 1024L * 1024 * 1024,
                  "VCD 1GiB refusal contract changed");
            Pass("1GiB VCD limit asserted; NO 1GiB parse/perf claim");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static async Task BenchmarkAsync(string[] args)
    {
        var options = Parse(args);
        var path = Required(options, "--project");
        var pin = Required(options, "--project-sha256");
        await VerifyPinAsync(path, pin, StudioJson.MaxProjectBytes);
        var admitted = await MeasureAsync("workspace_admission", () =>
            new StudioWorkspaceLoader().OpenAsync(path));
        Check(admitted.Value.Success && admitted.Value.Value is not null,
            "project admission refused: " + admitted.Value.Error);
        var accepted = admitted.Value.Value!;
        Report("corpus", new
        {
            projectManifestSha256 = pin,
            graphSnapshotId = accepted.Graph.SnapshotId,
            graphNodes = accepted.Graph.Nodes.Count,
            graphEdges = accepted.Graph.Edges.Count,
            declaredArtifacts = accepted.Project.Artifacts.Count,
            source = "USER_SUPPLIED_SHA256_PINNED_CORPUS_UNQUALIFIED",
            representativeEdaOrigin = "NOT_ESTABLISHED_BY_PIN",
            trust = "STRUCTURAL_ONLY_NOT_VERIFIED"
        });

        var identity = UnqualifiedBuild(accepted);
        var (snapshot, snapshotMetric) = await MeasureAsync("snapshot_revalidate_and_hash",
            () => new SnapshotIndexReader().ReadAsync(accepted, identity));
        Check(snapshot.EvidenceStatus == StudioEvidenceStatus.NotRun &&
              snapshot.Trust == StudioDocumentTrust.StructuralOnly,
              "unexpected evidence promotion");
        var cache = new SnapshotLruCache(256 * MiB);
        var (_, cacheMissMetric) = await MeasureAsync("cache_miss",
            () => Task.FromResult(cache.Remember(snapshot)));
        // A same-reference hit proves only dictionary lookup and obscures the cost
        // of the mandatory byte-pin revalidation. Use a new, independently built
        // immutable index before measuring an actual cache lookup.
        var (revalidated, revalidationMetric) = await MeasureAsync(
            "snapshot_revalidate_before_cache_hit",
            () => new SnapshotIndexReader().ReadAsync(accepted, identity));
        Check(!ReferenceEquals(snapshot, revalidated) &&
              revalidated.CacheDigest == snapshot.CacheDigest &&
              revalidated.GraphDigest == snapshot.GraphDigest,
              "revalidation must create independent but identical indexed data");
        var (cached, cacheHitMetric) = await MeasureAsync("cache_hit_revalidated",
            () => Task.FromResult(cache.Remember(revalidated)));
        Check(ReferenceEquals(snapshot, cached) && cache.Telemetry.Hits == 1,
              "cache must deduplicate independently revalidated immutable indexes");
        Report("cache_comparison", new
        {
            cacheDigest = snapshot.CacheDigest, graphDigest = snapshot.GraphDigest,
            hashedBytes = snapshot.Telemetry.BytesHashed,
            filesHashed = snapshot.Telemetry.FilesHashed,
            estimatedResidentBytes = snapshot.EstimatedBytes,
            bytesRehashedPerSecond = Rate(snapshot.Telemetry.BytesHashed, snapshotMetric.ElapsedMs),
            cacheMissMs = cacheMissMetric.ElapsedMs,
            revalidationBeforeHitMs = revalidationMetric.ElapsedMs,
            cacheHitMs = cacheHitMetric.ElapsedMs,
            cacheHitIncludesRevalidation = false,
            evidence = "NotRun"
        });

        var (nav, navMetric) = await MeasureAsync("graph_csr_build",
            () => Task.FromResult(GraphNavigationIndex.Create(accepted.Graph)));
        Check(navMetric.ElapsedMs <= 60_000 && navMetric.AllocatedBytes <= 1536 * MiB,
              "large-graph provisional guardrail (60s, 1536MiB gross allocated) exceeded");
        var sample = accepted.Graph.Nodes.Select(n => n.Id)
            .OrderBy(id => id, StringComparer.Ordinal).Take(64).ToArray();
        var (indexedCount, queryMetric) = await MeasureAsync("graph_csr_incident_64",
            () => Task.FromResult(sample.Sum(id => (long)nav.GetIncidentEdges(id).TotalCount)));
        var (baselineCount, baselineMetric) = await MeasureAsync("graph_linear_baseline_64",
            () => Task.FromResult(sample.Sum(id =>
                (long)accepted.Graph.Edges.Count(e => e.FromId == id || e.ToId == id))));
        Check(indexedCount == baselineCount, "CSR differs from exact-edge linear scan baseline");
        var checkedEdges = CheckExactIncidentPages(nav, accepted.Graph, sample);
        Report("page_integrity", new { corpus = "USER_SUPPLIED_UNQUALIFIED",
            checkedNodeIds = sample.Length, checkedEdges, pageSize = 128 });
        Report("graph_comparison", new
        {
            nodeCount = nav.NodeCount, edgeCount = nav.EdgeCount,
            csrBuildMs = navMetric.ElapsedMs,
            csrBuildNodesPerSecond = Rate(nav.NodeCount, navMetric.ElapsedMs),
            csrQueriesMs = queryMetric.ElapsedMs,
            linearQueriesMs = baselineMetric.ElapsedMs,
            sameCounts = true, measuredQueries = sample.Length,
            caveat = "linear exact-edge scan is an algorithmic control, not a separate production cache"
        });

        // A deterministic injected cancellation on the real admitted graph data,
        // not a claim about OS scheduling or EDA backend interrupt latency.
        if (accepted.Graph.Nodes.Count > 1024)
        {
            using var cancel = new CancellationTokenSource();
            var interrupted = accepted.Graph with
            {
                Nodes = new CancelOnReadList<StudioGraphNode>(
                    accepted.Graph.Nodes, cancel, 1024)
            };
            var (caughtCancellation, cancellationMetric) = await MeasureAsync(
                "real_graph_injected_cancellation",
                () =>
                {
                    try { GraphNavigationIndex.Create(interrupted, cancel.Token); }
                    catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                    {
                        return Task.FromResult(true);
                    }
                    return Task.FromResult(false);
                });
            Check(caughtCancellation,
                  "GraphNavigationIndex returned an index after input-triggered cancellation");
            Report("cancellation", new { status = "PASS_INJECTED_ONLY",
                elapsedMs = cancellationMetric.ElapsedMs,
                nodeCount = accepted.Graph.Nodes.Count,
                injectionAtNodeIndex = 1024,
                note = "deterministic cancellation injection, not real user/event latency" });
        }
        else
            Report("cancellation", new { status = "NOT_RUN",
                reason = "real admitted graph has 1024 or fewer nodes" });

        if (options.TryGetValue("--vcd", out var vcd))
        {
            var vcdPin = Required(options, "--vcd-sha256");
            await VerifyPinAsync(vcd, vcdPin, VcdIndexedReader.MaxFileBytes - 1);
            var reader = new VcdIndexedReader();
            var (indexedVcd, vcdMetric) = await MeasureAsync("vcd_sparse_index",
                () => reader.BuildIndexAsync(vcd));
            Check(indexedVcd.Success && indexedVcd.Value is not null,
                  "VCD fallback refused input: " + indexedVcd.Error);
            var vcdIndex = indexedVcd.Value!;
            var (range, rangeMetric) = await MeasureAsync("vcd_first_range",
                () => reader.ReadRangeAsync(vcdIndex, 0, vcdIndex.LastTimestamp,
                    pageSize: 256));
            Check(range.Success && range.Value is not null, "VCD range failed: " + range.Error);
            Report("vcd_comparison", new
            {
                vcdSha256 = vcdPin, bytes = vcdIndex.ByteLength,
                events = vcdIndex.EventCount, checkpoints = vcdIndex.CheckpointCount,
                buildMs = vcdMetric.ElapsedMs, firstRangeMs = rangeMetric.ElapsedMs,
                vcdIndexedBytesPerSecond = Rate(vcdIndex.ByteLength, vcdMetric.ElapsedMs),
                externalWellen = "NOT_RUN", exact1GiB = "BLOCKED_BY_CURRENT_VCD_LIMIT"
            });
            await VerifyPinAsync(vcd, vcdPin, VcdIndexedReader.MaxFileBytes - 1);
        }
        else if (options.ContainsKey("--vcd-sha256"))
            throw new ArgumentException("--vcd-sha256 requires --vcd");
        else
            Report("vcd_comparison", new { status = "NOT_RUN", reason = "no pinned real VCD supplied" });

        if (options.ContainsKey("--approve-graphviz"))
        {
            var toolPath = Required(options, "--graphviz-exe");
            var toolSha = Required(options, "--graphviz-sha256");
            var toolVersion = Required(options, "--graphviz-version");
            var approval = new GraphvizToolApproval(toolPath, toolSha, toolVersion,
                TimeSpan.FromSeconds(30));
            var (result, metric) = await MeasureAsync("pinned_graphviz_adapter",
                () => new PinnedGraphvizLayoutProvider().RenderAsync(accepted.Graph, approval));
            Report("graphviz_result", new
            {
                outcome = result.Outcome.ToString(), result.Diagnostic,
                binarySha256 = toolSha, exactVersion = toolVersion,
                svgSha256 = result.CandidateSvgSha256,
                displaySvgUtf8Bytes = result.DisplaySvg is null ? 0 :
                    Encoding.UTF8.GetByteCount(result.DisplaySvg.Markup),
                candidateOnly = true, adapterMs = metric.ElapsedMs
            });
            Check(result.Outcome == GraphvizLayoutOutcome.CandidateReady &&
                  !result.SourceIsVerified, "pinned Graphviz unavailable or refused; NOT PASS");
        }
        else if (options.Keys.Any(k => k.StartsWith("--graphviz-", StringComparison.Ordinal)))
            throw new ArgumentException("Graphviz needs --approve-graphviz (trusted user CLI gesture)");
        else
            Report("graphviz_result", new { status = "NOT_RUN", reason = "no explicit user approval/pin" });

        await VerifyPinAsync(path, pin, StudioJson.MaxProjectBytes);
        Report("benchmark_summary", new
        {
            status = "PASS_FOR_MEASURED_STAGES_ONLY",
            snapshotReadMs = snapshotMetric.ElapsedMs,
            hashBytesPerSecond = Rate(snapshot.Telemetry.BytesHashed, snapshotMetric.ElapsedMs),
            graphBuildMs = navMetric.ElapsedMs,
            graphNodesPerSecond = Rate(nav.NodeCount, navMetric.ElapsedMs),
            corpusPinned = true,
            wellen = "BLOCKED_NOT_RUN",
            elkjs = "BLOCKED_NOT_RUN",
            evidence = "NotRun",
            note = "No external backend parity can be asserted without pinned installations"
        });
    }

    private static double Rate(long count, double elapsedMs) =>
        count / Math.Max(elapsedMs / 1_000d, 0.000001d);

    private static Dictionary<string, string> Parse(string[] args)
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "--project", "--project-sha256", "--vcd", "--vcd-sha256",
            "--graphviz-exe", "--graphviz-sha256", "--graphviz-version"
        };
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Length; i++)
        {
            var key = args[i];
            if (key == "--approve-graphviz")
            {
                if (!options.TryAdd(key, "true"))
                    throw new ArgumentException("duplicate option " + key);
                continue;
            }
            if (!allowed.Contains(key) || ++i == args.Length ||
                !options.TryAdd(key, args[i]))
                throw new ArgumentException("unsupported, incomplete or duplicate option " + key);
        }
        return options;
    }

    private static string Required(Dictionary<string, string> values, string name) =>
        values.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value
        : throw new ArgumentException("missing " + name);

    // Input pins, no implicit current-directory/path search. SnapshotIndexReader also
    // revalidates artifact bytes and the accepted manifest after its own read.
    private static async Task VerifyPinAsync(string path, string sha, long maximum)
    {
        Check(Path.IsPathFullyQualified(path) &&
              path == Path.GetFullPath(path), "input needs canonical absolute path");
        Check(sha.Length == 64 && sha.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'),
              "input requires lowercase SHA-256 pin");
        var file = new FileInfo(path);
        Check(file.Exists && file.Length <= maximum && file.Length > 0 &&
              (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
              file.LinkTarget is null, "missing, too-large or symlinked input");
        for (var directory = file.Directory; directory is not null; directory = directory.Parent)
            Check(directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) == 0 &&
                  directory.LinkTarget is null, "symlinked input ancestor");
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.Read, 65_536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream)).ToLowerInvariant();
        Check(actual == sha && stream.Length == file.Length,
              "pinned file bytes changed or digest mismatch");
    }

    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static async Task<(T Value, Measurement Metric)> MeasureAsync<T>(
        string stage, Func<Task<T>> action)
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var beforeResident = process.WorkingSet64;
        var sampledPeak = beforeResident;
        using var stopSampling = new CancellationTokenSource();
        // Only a best-effort, process-wide sampling estimate. It is not a
        // peak-rss oracle, and it cannot include external Graphviz child RSS.
        var sampler = Task.Run(async () =>
        {
            while (!stopSampling.IsCancellationRequested)
            {
                process.Refresh();
                sampledPeak = Math.Max(sampledPeak, process.WorkingSet64);
                try { await Task.Delay(20, stopSampling.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (stopSampling.IsCancellationRequested)
                {
                    break;
                }
            }
        });
        var before = GC.GetTotalAllocatedBytes(true);
        var watch = Stopwatch.StartNew();
        T value;
        try
        {
            value = await action().ConfigureAwait(false);
        }
        finally
        {
            watch.Stop();
            stopSampling.Cancel();
            await sampler.ConfigureAwait(false);
        }
        process.Refresh();
        sampledPeak = Math.Max(sampledPeak, process.WorkingSet64);
        var sample = new Measurement(watch.Elapsed.TotalMilliseconds,
            Math.Max(0, GC.GetTotalAllocatedBytes(true) - before),
            beforeResident, process.WorkingSet64, sampledPeak,
            process.PeakWorkingSet64);
        Report("measurement", new { stage, sample.ElapsedMs, sample.AllocatedBytes,
            sample.WorkingSetAtStartBytes, sample.WorkingSetBytes,
            sample.SampledStagePeakWorkingSetBytes, sample.ProcessPeakWorkingSetBytes,
            samplingIntervalMs = 20,
            caveat = "process-only sampled peak can miss short spikes and excludes child processes; lifetime peak is since startup; gross allocations include sampler overhead" });
        return (value, sample);
    }

    private sealed record Measurement(double ElapsedMs, long AllocatedBytes,
        long WorkingSetAtStartBytes, long WorkingSetBytes,
        long SampledStagePeakWorkingSetBytes, long ProcessPeakWorkingSetBytes);

    private static void Report(string kind, object payload) =>
        Console.WriteLine(JsonSerializer.Serialize(new { kind, payload }));

    private sealed class CountOnlyList<T>(int count) : IReadOnlyList<T>
    {
        public int Count => count;
        public T this[int index] => throw new InvalidOperationException("Capacity preflight failed");
        public IEnumerator<T> GetEnumerator() =>
            throw new InvalidOperationException("Capacity preflight failed");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    private sealed class CancelOnReadList<T> : IReadOnlyList<T>
    {
        private readonly IReadOnlyList<T> _source;
        private readonly CancellationTokenSource _cancel;
        private readonly int _cancelAt;
        internal CancelOnReadList(IReadOnlyList<T> source,
            CancellationTokenSource cancel, int cancelAt) =>
            (_source, _cancel, _cancelAt) = (source, cancel, cancelAt);
        public int Count => _source.Count;
        public T this[int index]
        {
            get
            {
                if (index == _cancelAt) _cancel.Cancel();
                return _source[index];
            }
        }
        public IEnumerator<T> GetEnumerator() => _source.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }
}
