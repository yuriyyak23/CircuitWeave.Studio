using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

internal static class FormalRunCandidateSmoke
{
    public static void Run()
    {
        byte[] rtl = Encoding.UTF8.GetBytes("module top; endmodule\n");
        byte[] report = Encoding.UTF8.GetBytes("{\"toolId\":\"sby\",\"proofScopeId\":\"scope_1\",\"status\":\"PASS\"}");
        byte[] receipt = Receipt(Hash(rtl), Hash(report));
        var project = new StudioProjectManifest(StudioContractVersions.Project, "project-1", "fixture",
            [Ref("rtl-000", StudioArtifactKind.SystemVerilog, rtl),
             Ref("rtl-ref", StudioArtifactKind.SystemVerilog, rtl),
             Ref("formal-report", StudioArtifactKind.VerificationReport, report),
             Ref("ext14-formal-sby-scope_1", StudioArtifactKind.CandidateRunProvenance, receipt) with
             { RelativePath = "ext14-formal-run-sby-scope_1.json" }]);
        StudioArtifactInspection[] inspections = project.Artifacts.Select(item =>
            new StudioArtifactInspection(item, Path.GetFullPath(Path.Combine(Path.GetTempPath(), item.RelativePath)),
                item.Sha256!, true, item.ByteLength!.Value)).ToArray();
        var reader = new FormalRunCandidateReader();
        var buildState = new StudioPublishedBuildState("cwstudio.build-state/v1", "project-1", "build-1",
            "candidateOnly", Hash("hwir"u8), Hash("source"u8), Hash("lock"u8), "portable", "generic",
            "circt-cli", Hash("chain"u8), Array.Empty<StudioPublishedStage>(), "candidate only");
        var parsed = reader.Read(project, inspections, inspections[^1], receipt, report, buildState);
        Check(parsed.ToolId == "sby" && parsed.ProofScopeId == "scope_1" &&
              parsed.Qualification.Contains("Formal NotRun", StringComparison.Ordinal) &&
              parsed.Qualification.Contains("cross-checked only against unindexed producer build-state", StringComparison.Ordinal),
            "valid candidate remains unqualified and Formal NotRun");
        Reject(() => reader.Read(project, inspections, inspections[^1], receipt, report),
            "formal candidate without its current-producer build-state is not projected");
        Reject(() => reader.Read(project, inspections, inspections[^1], receipt, report,
                buildState with { BuildId = "different-build" }),
            "formal candidate build ID mismatch with producer build-state rejected");
        Reject(() => reader.Read(project, inspections, inspections[^1], receipt, report,
                buildState with { HwirDigest = Hash("different-hwir"u8) }),
            "formal candidate HWIR digest mismatch with producer build-state rejected");
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture", "top", "fixture",
            Array.Empty<StudioGraphNode>(), Array.Empty<StudioGraphEdge>(), Trust: StudioDocumentTrust.StructuralOnly);
        var workspace = new StudioWorkspaceSession(Path.Combine(Path.GetTempPath(), "studio.project.json"),
            project, graph, inspections, null, null, null, null, Array.Empty<string>(),
            FormalRunCandidates: [parsed]);
        StudioFormalReportArtifactSelection handoff = StudioFormalReportArtifactSelection.Capture(
            workspace, parsed, 7, null);
        Check(handoff.IsCurrent(workspace, 7, null) && !handoff.IsCurrent(workspace, 8, null) &&
              !handoff.IsCurrent(workspace, 7, "stale"),
            "formal report handoff binds current project revision and refuses stale workspace state");
        var duplicateReport = workspace with { Artifacts = workspace.Artifacts.Append(inspections[2]).ToArray() };
        Reject(() => StudioFormalReportArtifactSelection.Capture(duplicateReport, parsed, 7, null),
            "ambiguous duplicate report manifest ID rejected");

        byte[] wrongReport = Encoding.UTF8.GetBytes("{\"toolId\":\"sby\",\"proofScopeId\":\"scope_other\"}");
        Reject(() => reader.Read(project, inspections, inspections[^1], receipt, wrongReport, buildState),
            "wrong pinned report bytes rejected");
        byte[] modified = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(receipt).Replace("scope_1", "scope_2", StringComparison.Ordinal));
        Reject(() => reader.Read(project, inspections, inspections[^1], modified, report, buildState),
            "stale receipt bytes rejected");
        byte[] extra = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(receipt).Replace("\"disposition\":", "\"authority\":\"verified\",\"disposition\":", StringComparison.Ordinal));
        Reject(() => reader.Read(project, inspections, inspections[^1], extra, report, buildState),
            "unknown trust-raising property rejected");
        Console.WriteLine("EXT08 formal candidate reader PASS: valid manifest/build-state consistency, missing/mismatched compile identity, stale bytes, report mismatch and unknown authority field.");
    }

    private static byte[] Receipt(string rtlHash, string reportHash) => Encoding.UTF8.GetBytes("""
        {"schemaVersion":"cwstudio.formal-run-candidate/v1","projectId":"project-1","buildId":"build-1","toolId":"sby","toolVersion":"1.0","toolExecutableSha256":"__tool__","proofScopeId":"scope_1","mode":"bmc","engine":"smtbmc","topModule":"top","propertySetSha256":"__props__","propertyIds":["p1"],"assumptionIds":[],"claimedStatus":"PASS","exitCode":0,"sourceDigest":"__source__","bindingsLockDigest":"__lock__","hwirDigest":"__hwir__","targetDigest":"__target__","toolchainDigest":"__chain__","referenceRtlArtifacts":[{"artifactId":"rtl-ref","sha256":"__rtl__"}],"implementationRtlArtifacts":[{"artifactId":"rtl-000","sha256":"__rtl__"}],"reportArtifactId":"formal-report","reportSha256":"__report__","reportByteLength":__length__,"witnesses":[],"disposition":"candidateUnqualified"}
        """.Replace("__tool__", Hash("tool"u8), StringComparison.Ordinal)
        .Replace("__props__", Hash("props"u8), StringComparison.Ordinal)
        .Replace("__source__", Hash("source"u8), StringComparison.Ordinal)
        .Replace("__lock__", Hash("lock"u8), StringComparison.Ordinal)
        .Replace("__hwir__", Hash("hwir"u8), StringComparison.Ordinal)
        .Replace("__target__", Hash("target"u8), StringComparison.Ordinal)
        .Replace("__chain__", Hash("chain"u8), StringComparison.Ordinal)
        .Replace("__rtl__", rtlHash, StringComparison.Ordinal)
        .Replace("__report__", reportHash, StringComparison.Ordinal)
        .Replace("__length__", Encoding.UTF8.GetByteCount("{\"toolId\":\"sby\",\"proofScopeId\":\"scope_1\",\"status\":\"PASS\"}").ToString(), StringComparison.Ordinal));

    private static StudioArtifactReference Ref(string id, StudioArtifactKind kind, byte[] bytes) =>
        new(id, kind, id + (kind is StudioArtifactKind.CandidateRunProvenance or StudioArtifactKind.VerificationReport
            ? ".json" : ".dat"), Hash(bytes), bytes.LongLength);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Check(bool value, string name)
    { if (!value) throw new InvalidOperationException("Formal candidate smoke failed: " + name); }
    private static void Reject(Action action, string name)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Formal candidate smoke did not reject " + name);
    }
}
