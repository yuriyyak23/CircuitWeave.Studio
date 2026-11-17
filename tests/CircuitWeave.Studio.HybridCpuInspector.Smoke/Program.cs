using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.HybridCpuInspector;

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException("S15 CPU Inspector smoke: " + description);
}

var fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
var expectedDemo = JsonNode.Parse(await File.ReadAllTextAsync(
    Path.Combine(fixtures, "conceptual.expected.json")))!.AsObject();
var demo = CpuInspectorConceptualExample.Create();
Check(demo.Mode == CpuInspectionMode.ConceptualExample && demo.SourceArtifact is null,
    "demo mode cannot impersonate imported CPU probes");
Check(demo.Contexts.Length == (int)expectedDemo["contexts"]! &&
    demo.Lanes.Length == (int)expectedDemo["lanes"]! &&
    demo.Observations.Length == (int)expectedDemo["observations"]!,
    "concept fixture: exactly 4 SMT, 8 lanes, zero cycle events");
Check(!demo.Lanes[6].HardPinned && demo.Lanes.All(l => l.SourceTag is null) &&
    demo.Contexts.All(c => c.SourceTag is null), "demo must not invent lane source tags");
Check(demo.EvidenceLabel == (string)expectedDemo["evidenceLabel"]! &&
    demo.EvidenceStatus == StudioEvidenceStatus.NotRun &&
    demo.Trust == StudioDocumentTrust.Untrusted &&
    CpuInspectorQueries.Heatmap(demo).IsEmpty, "concept fixture has no evidence or heatmap");
Check(Enumerable.Range(0, 8).All(i =>
    demo.Lanes[i].DeclaredType == CpuInspectorTopology.ExpectedLaneType(i)),
    "concept lane types are labels, not runtime facts");

var root = Path.Combine(Path.GetTempPath(), "cwstudio-s15-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var original = await File.ReadAllTextAsync(
        Path.Combine(fixtures, "source-tagged.cpu-probes.json"));
    var reader = new CpuProbeReader();
    var path = Path.Combine(root, "probes.json");
    CpuProbeArtifact Expected(string text, string snapshot = "fixture-snapshot")
    {
        var data = System.Text.Encoding.UTF8.GetBytes(text);
        return new CpuProbeArtifact("cpu-probes", snapshot, "fixture-probes-v1",
            Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), data.LongLength);
    }
    async Task<StudioLoadResult<CpuInspectionSnapshot>> Load(string text,
        CpuProbeArtifact? expected = null)
    {
        await File.WriteAllTextAsync(path, text);
        return await reader.ReadAsync(path, expected ?? Expected(text));
    }
    async Task Refused(string text, string scenario, string? expectedReason = null)
    {
        var result = await Load(text);
        Check(!result.Success && result.Value is null && result.Error is not null &&
            result.Error.Contains("blocked", StringComparison.OrdinalIgnoreCase), scenario);
        if (expectedReason is not null)
            Check(result.Error!.Contains(expectedReason, StringComparison.OrdinalIgnoreCase),
                $"{scenario}: wrong refusal reason: {result.Error}");
    }
    string Change(Action<JsonObject> mutation)
    {
        var obj = JsonNode.Parse(original)!.AsObject();
        mutation(obj);
        return obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    var loaded = await Load(original);
    Check(loaded.Success, "source-tagged real-like fixture parsed");
    var snapshot = loaded.Value!;
    Check(snapshot.Mode == CpuInspectionMode.ImportedTrace && snapshot.Contexts.Length == 4 &&
        snapshot.Lanes.Length == 8 && snapshot.Observations.Length == 39,
        "imported fixture has four SMT contexts, eight lane definitions, 39 source-tagged observations");
    Check(snapshot.Lanes[6].HardPinned && snapshot.Lanes[6].SourceTag == "lane:6" &&
        snapshot.Lanes[6].DeclaredType == CpuLaneType.DmaMatrixTile,
        "sourced lane6 HardPinned and typed DMA/MatrixTile retained");
    Check(snapshot.EvidenceStatus == StudioEvidenceStatus.NotRun &&
        snapshot.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.EvidenceLabel.Contains("UNQUALIFIED", StringComparison.Ordinal),
        "byte-integrity-confirmed probes are still NOT RUN/UNQUALIFIED");
    Check(snapshot.Observations.All(p => p.Provenance.Artifact.Sha256 == snapshot.SourceArtifact!.Sha256 &&
        !string.IsNullOrWhiteSpace(p.Provenance.SignalId) &&
        !string.IsNullOrWhiteSpace(p.Provenance.SourceTag)),
        "every hardware activity item carries exact artifact and probe identity");
    Check(Enumerable.Range(0, 4).All(c =>
        CpuInspectorQueries.Select(snapshot, new CpuProbeSelection(ContextId: c)).Length >= 8),
        "drill down each of the four actual contexts");
    Check(Enumerable.Range(0, 8).All(l =>
        CpuInspectorQueries.Select(snapshot, new CpuProbeSelection(LaneId: l))
            .Any(p => p.Kind == CpuProbeKind.Issue)),
        "drill down all eight typed lanes from explicit issue probes");
    Check(CpuInspectorQueries.Select(snapshot, new CpuProbeSelection(2, 6, 118, 122))
        .Any(p => p.Cycle == 122 && p.DeclaredLaneType == CpuLaneType.DmaMatrixTile),
        "cycle/context/lane selection preserves source timestamps");
    Check(CpuInspectorQueries.Select(snapshot, new CpuProbeSelection(2, 6, 0, 10)).IsEmpty,
        "empty time window has no fabricated scheduler occupancy");
    var heatmap = CpuInspectorQueries.Heatmap(snapshot);
    Check(heatmap.Length == 39 && heatmap.Sum(x => x.ProbeCount) == 39 &&
        heatmap.Sum(x => x.IssueProbes) == 32 && heatmap.Sum(x => x.RetireProbes) == 1,
        "heatmap only counts supplied probe observations");
    Check(snapshot.Observations.Any(p => p.Kind == CpuProbeKind.Scheduler && p.State == "selected") &&
        snapshot.Observations.Any(p => p.Kind == CpuProbeKind.Srf && p.RegisterValue == "0x12") &&
        snapshot.Observations.Any(p => p.Kind == CpuProbeKind.Lsu) &&
        snapshot.Observations.Any(p => p.Kind == CpuProbeKind.DmaMatrixTile) &&
        snapshot.Observations.Any(p => p.Kind == CpuProbeKind.BranchSystem) &&
        snapshot.Observations.Any(p => p.Kind == CpuProbeKind.Trap) &&
        snapshot.Observations.Any(p => p.Kind == CpuProbeKind.Retire && p.RetireSequence == 0),
        "source-tagged scheduler/SRF/LSU/DMA/branch/trap/retire types preserved");

    // Distinct source signals can legitimately be observed at the same instant.
    var parallel = await Load(Change(doc =>
    {
        var extra = doc["probes"]![0]!.DeepClone().AsObject();
        extra["sourceTag"] = "evt:parallel";
        extra["signalId"] = "hybridcpu/smt0/lane0/issueSecondProbe";
        doc["probes"]!.AsArray().Insert(1, extra);
    }));
    Check(parallel.Success && parallel.Value!.Observations.Length == 40 &&
        CpuInspectorQueries.Heatmap(parallel.Value).Any(c =>
            c.ContextId == 0 && c.LaneId == 0 && c.Cycle == 100 &&
            c.ProbeCount == 2 && c.IssueProbes == 2),
        "different signal identities at the same time are distinct observed probes");

    var futureSample = await Load(Change(doc =>
    {
        var extra = doc["probes"]![0]!.DeepClone().AsObject();
        extra["sourceTag"] = "evt:future-sample";
        extra["cycle"] = 140;
        extra["timestamp"] = 1400;
        doc["probes"]!.AsArray().Add(extra);
    }));
    Check(futureSample.Success && futureSample.Value!.Observations.Length == 40,
        "same physical probe may report at a later timestamp");

    await Refused(Change(doc =>
    {
        var extra = doc["probes"]![0]!.DeepClone().AsObject();
        extra["sourceTag"] = "evt:duplicate-sample";
        doc["probes"]!.AsArray().Insert(1, extra);
    }), "duplicate signal sample with distinct event tag", "Duplicate/ambiguous signal sample");
    await Refused(Change(doc =>
    {
        var extra = doc["probes"]![0]!.DeepClone().AsObject();
        extra["sourceTag"] = "evt:contradictory-sample";
        extra["contextId"] = 1;
        extra["laneId"] = 1;
        extra["operation"] = "different-op";
        doc["probes"]!.AsArray().Insert(1, extra);
    }), "same signal observed in conflicting context/lane at same instant",
        "Duplicate/ambiguous signal sample");

    await Refused(Change(doc => doc["lanes"]!.AsArray().RemoveAt(7)),
        "missing lane probe declaration", "Missing lane probe declaration");
    await Refused(Change(doc => doc["contexts"]!.AsArray().RemoveAt(3)),
        "missing SMT context declaration", "Expected exactly 4");
    await Refused(Change(doc => doc["contexts"]![1]!["contextId"] = 0),
        "duplicate SMT context index", "Duplicate SMT context ID");
    await Refused(Change(doc => doc["lanes"]![1]!["laneId"] = 0),
        "duplicate declared lane index", "Duplicate lane ID");
    await Refused(Change(doc => doc["probes"]![0]!["contextId"] = 4),
        "SMT context > 3", "Out-of-range contextId");
    await Refused(Change(doc => doc["probes"]![1]!["cycle"] = 0),
        "backwards cycle", "Inconsistent/non-monotonic");
    await Refused(Change(doc => doc["probes"]![1]!["timestamp"] = 1),
        "backwards timestamp", "Inconsistent/non-monotonic");
    await Refused(Change(doc => doc["probes"]!.AsArray().Add(new JsonObject
    {
        ["origin"] = "probe", ["sourceTag"] = "extra-retire", ["signalId"] = "cpu/retire",
        ["contextId"] = 0, ["laneId"] = 0, ["laneType"] = "ALU",
        ["cycle"] = 140, ["timestamp"] = 1400, ["kind"] = "retire", ["retireSequence"] = 0
    })), "duplicate retire sequence", "non-monotonic retire sequence");
    await Refused(Change(doc => doc["probes"]![0]!["sourceTag"] = "ctx:0"),
        "duplicate source tags", "Duplicate CPU probe source tag");
    await Refused(Change(doc => doc["probes"]![0]!["origin"] = "inferred"),
        "artificial scheduler event", "Inferred/artificial");
    await Refused(Change(doc => doc["probes"]![0]!["isSynthetic"] = true),
        "unknown synthetic scheduler property", "Unknown/unsupported CPU probe property");
    await Refused(Change(doc => doc["probes"]![0]!.AsObject().Remove("sourceTag")),
        "missing probe identity", "Missing required CPU probe property");
    await Refused(Change(doc => doc["disposition"] = "Passed"),
        "forged Passed evidence", "Forged qualified/Passed");
    await Refused(Change(doc => doc["trust"] = "VerifiedEvidence"),
        "forged VerifiedEvidence field", "Unknown/unsupported CPU probe property");
    await Refused(Change(doc => doc["verificationDigest"] = "forge"),
        "forged VerificationDigest field", "Unknown/unsupported CPU probe property");
    await Refused(Change(doc => doc["lanes"]![0]!["hardPinned"] = true),
        "forged HardPinned lane0", "HardPinned is only legal");
    await Refused(Change(doc => doc["probes"]![0]!["laneType"] = "LSU"),
        "incorrect declared event lane type", "Event lane type contradicts");
    await Refused(Change(doc => doc["probes"]![0]!["registerValue"] = "0xFF"),
        "register value without typed SRF/retire probe", "Probe payload does not match");
    await Refused(Change(doc => doc["probes"]![0]!["kind"] = "scheduler"),
        "scheduler cannot inherit an issue operation", "Probe payload does not match");
    await Refused(original.Replace("\"schemaVersion\":", "\"schemaVersion\":\"fake\",\"schemaVersion\":"),
        "duplicate JSON property", "Duplicate JSON property");

    var wrongIdentity = await Load(original, Expected(original, "other-snapshot"));
    Check(!wrongIdentity.Success && wrongIdentity.Error!.Contains("identity mismatch"),
        "source snapshot identity mismatch");
    Check(!(await Load(original, Expected(original) with { ArtifactId = "other-artifact" })).Success,
        "caller-supplied artifact identity mismatch is blocked");
    Check(!(await Load(original, Expected(original) with { ProbeSetId = "other-probes" })).Success,
        "caller-supplied probe-set identity mismatch is blocked");
    var wrongDigest = (Expected(original) with { Sha256 = new string('0', 64) });
    Check(!(await Load(original, wrongDigest)).Success,
        "SHA-256 mismatch fails closed even with valid CPU JSON");
    Check(!(await Load(original, Expected(original) with { ByteLength = 1 })).Success,
        "declared size mismatch fails closed");
    Check(!(await Load(new string('x', CpuProbeReader.MaximumBytes + 1))).Success,
        "over-budget input fails closed");
    // A symlinked *parent* previously bypassed the leaf-only reparse check.
    var actualDirectory = Path.Combine(root, "source-directory");
    Directory.CreateDirectory(actualDirectory);
    await File.WriteAllTextAsync(Path.Combine(actualDirectory, "nested-probes.json"), original);
    var linkDirectory = Path.Combine(root, "directory-alias");
    bool linkCreated = false;
    try
    {
        Directory.CreateSymbolicLink(linkDirectory, actualDirectory);
        linkCreated = true;
    }
    catch (UnauthorizedAccessException)
    {
        Console.WriteLine("S15 parent symlink negative: NOT RUN (link privilege unavailable).");
    }
    catch (PlatformNotSupportedException)
    {
        Console.WriteLine("S15 parent symlink negative: NOT RUN (platform limitation).");
    }
    if (linkCreated)
    {
        var aliasResult = await reader.ReadAsync(
            Path.Combine(linkDirectory, "nested-probes.json"), Expected(original));
        Check(!aliasResult.Success && aliasResult.Error?.Contains("Reparse point",
            StringComparison.OrdinalIgnoreCase) == true,
            "parent directory symlink cannot bypass probe path reparse refusal");
        Directory.Delete(linkDirectory);
    }

    using var canceled = new CancellationTokenSource();
    canceled.Cancel();
    bool cancelled = false;
    try { await reader.ReadAsync(path, Expected(original), canceled.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "cancellation propagated and never interpreted as success");

    bool rejectedFilter = false;
    try { CpuInspectorQueries.Select(snapshot, new CpuProbeSelection(ContextId: 4)); }
    catch (ArgumentOutOfRangeException) { rejectedFilter = true; }
    Check(rejectedFilter, "invalid SMT selector refused");
}
finally
{
    Directory.Delete(root, recursive: true);
}

Console.WriteLine("S15 HybridCPU Inspector smoke PASS (software fixtures only; independent hardware evidence NOT RUN).");
