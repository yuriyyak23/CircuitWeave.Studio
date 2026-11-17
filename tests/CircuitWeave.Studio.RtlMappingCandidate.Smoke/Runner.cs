using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;
using CircuitWeave.Visualization.Publishing;
using StudioIntegration = CircuitWeave.Studio.Integration;
using StudioContracts = CircuitWeave.Studio.Contracts;

internal static class Runner
{
    private static string Sha(ReadOnlySpan<byte> value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
    private static string Hash(char c) => new(c, 64);
    private static void Check(bool result, string name)
    {
        if (!result) throw new InvalidDataException("RTL mapping candidate smoke failed: " + name);
        Console.WriteLine("PASS " + name);
    }

    public static async Task<int> Main()
    {
        string rtlText = "module synthetic_scalar_add(input logic [31:0] a, b, output logic [31:0] result); assign result = a + b; endmodule\n";
        HwDesign design = StudioDemoDesign.Create();
        byte[] hwirBytes = new StudioHwirPreviewSerializer().Serialize(design);
        HwValidatedDesign validated = new(design, Sha(hwirBytes), []);
        HwTargetDescription target = new("portable", "generic", "circt-cli", ToolchainDigest: Hash('e'));
        string targetDigest = Sha(Encoding.UTF8.GetBytes("CircuitWeave/StudioTargetIdentity/v2\nportable\ngeneric\ncirct-cli\n\n" + Hash('e') + "\n"));
        RtlSourceFile rtl = new("emitted/top.sv", rtlText, Sha(Encoding.UTF8.GetBytes(rtlText)));
        var graph = new StudioArtifactBundleExporter().Export(design,
            new StudioExportOptions("rtl-map-smoke", "RTL mapping producer fixture"));
        string nodeId = graph.Graph.Nodes.First().Id;
        StudioRtlMappingCandidate map = new(nodeId, "/top/scalar", "synthetic_scalar_add", "result",
            Hash('3'), validated.CanonicalDigest, rtl.Sha256, targetDigest, Hash('e'), 0, 31, rtl.Path);
        StudioRtlMappingCandidateSet mapSet = StudioMappingCandidates.Create("build_001", [map]);
        var request = new StudioCompilerPublicationRequest("rtl-map-smoke", "RTL mapping producer fixture",
            "build_001", validated, target,
            [new CompilationStageRecord(CompilationStage.HardwareIrValidation,
                CompilationStageStatus.Completed, "synthetic producer fixture")],
            new HardwareBackendResult(true, [rtl], [], "candidate RTL"),
            SourceDigest: Hash('a'), BindingsLockDigest: Hash('b'), MappingCandidates: mapSet);
        string root = Path.Combine(Path.GetTempPath(), "cwstudio-rtlmap-producer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            StudioPublicationReceipt receipt = await new StudioSnapshotPublisher().PublishAsync(request, root);
            string manifest = Path.Combine(root, "studio.project.json");
            string sidecar = Path.Combine(receipt.SnapshotDirectory, StudioIntegration.StudioRtlMappingCandidateReader.FileName);
            Check(File.Exists(sidecar), "actual producer publisher emitted unindexed v1 mapping sidecar");
            var opened = await new StudioIntegration.StudioWorkspaceLoader().OpenAsync(manifest);
            Check(opened.Success && opened.Value is { } session &&
                session.RtlMappingCandidates?.Mappings is { Count: 1 } rows && rows[0].GraphNodeId == nodeId &&
                session.RtlMappingCandidates.ProjectId == "rtl-map-smoke" &&
                session.RtlMappingCandidates.BuildId == "build_001" &&
                session.RtlMappingCandidates.Mappings[0].RtlDigest == rtl.Sha256,
                "actual producer sidecar captured and parsed against loaded project/HWIR/RTL");
            Check(opened.Value!.Graph.Trust == StudioContracts.StudioDocumentTrust.StructuralOnly &&
                opened.Value.BuildState?.Status == "candidateOnly" &&
                opened.Value.RtlMappingCandidates!.Notice.Contains("not manifest-SHA-pinned", StringComparison.Ordinal),
                "mapping remains unindexed and UNQUALIFIED with StructuralOnly / candidateOnly state");

            await Negative("wrong-project", copy =>
            {
                string statePath = SnapshotSidecar(copy, "studio-build-state.json");
                JsonObject state = JsonNode.Parse(File.ReadAllText(statePath))!.AsObject();
                state["projectId"] = "different-project";
                File.WriteAllText(statePath, state.ToJsonString());
            }, expectBuildState: false);
            await Negative("wrong-HWIR-hash", copy => MutateCandidate(copy, json => json["hwirDigest"] = Hash('9')));
            await Negative("wrong-source-hash", copy => MutateCandidate(copy, json => json["sourceDigest"] = Hash('9')));
            await Negative("wrong-bindings-lock-hash", copy => MutateCandidate(copy, json => json["bindingsLockDigest"] = Hash('9')));
            await Negative("wrong-RTL-hash", copy => MutateCandidate(copy, json => json["mappings"]![0]!["rtlDigest"] = Hash('9')));
            await Negative("wrong-toolchain-hash", copy => MutateCandidate(copy, json => json["toolchainDigest"] = Hash('8')));
            await Negative("unknown-schema-version", copy => MutateCandidate(copy,
                json => json["schemaVersion"] = "cwstudio.rtl-mapping-candidate/v2"));
            await Negative("row-toolchain-mismatch", copy => MutateCandidate(copy,
                json => json["mappings"]![0]!["toolchainDigest"] = Hash('8')));
            await Negative("trust-raising-row-scope", copy => MutateCandidate(copy,
                json => json["mappings"]![0]!["evidenceScope"] = "verified"));
            await Negative("duplicate-json-property", copy =>
            {
                string path = SnapshotSidecar(copy, StudioIntegration.StudioRtlMappingCandidateReader.FileName);
                string json = File.ReadAllText(path);
                File.WriteAllText(path, json.Insert(1, "\"schemaVersion\":\"" +
                    StudioIntegration.StudioRtlMappingCandidateReader.SchemaVersion + "\","));
            });
            await Negative("invalid-utf8", copy => File.WriteAllBytes(SnapshotSidecar(copy,
                StudioIntegration.StudioRtlMappingCandidateReader.FileName), [0xC3, 0x28]));
            await Negative("unknown-field", copy => MutateCandidate(copy, json => json["isVerified"] = true));
            await Negative("duplicate-row-and-destination", copy => MutateCandidate(copy,
                json => json["mappings"]!.AsArray().Add(json["mappings"]![0]!.DeepClone())));
            string secondNode = opened.Value!.Graph.Nodes.First(node => node.Id != nodeId).Id;
            await Negative("duplicate-rtl-destination", copy => MutateCandidate(copy, json =>
            {
                JsonObject second = json["mappings"]![0]!.DeepClone().AsObject();
                second["graphNodeId"] = secondNode;
                json["mappings"]!.AsArray().Add(second);
            }));
            await Negative("noncanonical-producer-order", copy => MutateCandidate(copy, json =>
            {
                JsonObject second = json["mappings"]![0]!.DeepClone().AsObject();
                second["graphNodeId"] = secondNode;
                second["instancePath"] = "/top/zzzz";
                JsonArray mappings = json["mappings"]!.AsArray();
                mappings.Add(second);
                JsonNode[] reversed = mappings.Select(row => row!.DeepClone()).Reverse().ToArray();
                mappings.Clear();
                foreach (JsonNode row in reversed) mappings.Add(row);
            }));
            await Negative("oversized-sidecar", copy => File.AppendAllText(SnapshotSidecar(copy,
                StudioIntegration.StudioRtlMappingCandidateReader.FileName),
                new string(' ', StudioIntegration.StudioRtlMappingCandidateReader.MaxBytes + 1)));
            await Negative("malformed-json", copy => File.WriteAllText(SnapshotSidecar(copy,
                StudioIntegration.StudioRtlMappingCandidateReader.FileName), "{"));
            await Negative("forged-verified-disposition", copy => MutateCandidate(copy, json => json["disposition"] = "verified"));
            await Negative("absent-sidecar-fallback", copy => File.Delete(SnapshotSidecar(copy,
                StudioIntegration.StudioRtlMappingCandidateReader.FileName)));
            Console.WriteLine("RTL mapping candidate smoke PASS: actual producer output + nineteen fail-closed/non-fatal controls.");
            return 0;

            async Task Negative(string name, Action<string> mutate, bool expectBuildState = true)
            {
                string copy = Clone(root);
                try
                {
                    mutate(copy);
                    var result = await new StudioIntegration.StudioWorkspaceLoader().OpenAsync(Path.Combine(copy, "studio.project.json"));
                    Check(result.Success && result.Value is { } value && value.RtlMappingCandidates is null &&
                        value.Graph.Trust == StudioContracts.StudioDocumentTrust.StructuralOnly &&
                        (expectBuildState ? value.BuildState?.Status == "candidateOnly" : value.BuildState is null),
                        name + " refuses mapping projection without rejecting the structural workspace");
                }
                finally { Directory.Delete(copy, recursive: true); }
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static string Clone(string root)
    {
        string copy = Path.Combine(Path.GetTempPath(), "cwstudio-rtlmap-negative-" + Guid.NewGuid().ToString("N"));
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            string destination = Path.Combine(copy, Path.GetRelativePath(root, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
        return copy;
    }

    private static string SnapshotSidecar(string root, string fileName)
    {
        JsonObject manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "studio.project.json")))!.AsObject();
        string hwir = manifest["artifacts"]!.AsArray()
            .Single(item => item!["id"]!.GetValue<string>() == manifest["defaultGraphArtifactId"]!.GetValue<string>())!["relativePath"]!.GetValue<string>();
        string snapshot = Path.GetDirectoryName(Path.Combine(root, hwir.Replace('/', Path.DirectorySeparatorChar)))!;
        return Path.Combine(snapshot, fileName);
    }

    private static void MutateCandidate(string root, Action<JsonObject> edit) =>
        MutateCandidate(root, edit, StudioIntegration.StudioRtlMappingCandidateReader.FileName);

    private static void MutateCandidate(string root, Action<JsonObject> edit, string fileName)
    {
        string path = SnapshotSidecar(root, fileName);
        JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        edit(json);
        File.WriteAllText(path, json.ToJsonString());
    }
}
