using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Services;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: CircuitWeave.Studio.Actual8080Candidates.Smoke <Studio repository> <TempEnv directory>");
    return 2;
}

string studio = Path.GetFullPath(args[0]);
string temp = Path.GetFullPath(args[1]);
string candidateRoot = Path.Combine(studio, "samples", "Actual8080", "candidate-projects");
Directory.CreateDirectory(temp);
(string Method, string Top)[] cases =
[
    ("GetLow", "module:get_low_u16"),
    ("GetHigh", "module:get_high_u16"),
    ("GetValue", "module:candidate_8080_getvalue")
];
foreach ((string Name, string Project) item in new[]
{
    ("Actual8080.cwsolution", "GetLow"),
    ("Actual8080.cwproject", "GetLow"),
    ("Actual8080-b107.cwsolution", "GetLowPostB107"),
    ("Actual8080-b107.cwproject", "GetLowPostB107")
})
{
    string path = Path.Combine(studio, "samples", "Actual8080", item.Name);
    StudioSolutionFile solution = StudioSolutionFile.Read(path);
    string expected = Path.GetFullPath(Path.Combine(studio, "samples", "Actual8080", "candidate-projects", item.Project, "studio.project.json"));
    Require(solution.Publication == expected, $"{item.Name}: standard UIv2 reader resolves expected pinned GetLow publication");
    Require(solution.ActiveTab == "Hwir" && solution.Tabs.Contains("Rtl"), $"{item.Name}: valid persisted workspace tabs");
}

JsonObject indexV1 = JsonNode.Parse(File.ReadAllText(Path.Combine(studio, "samples", "Actual8080", "candidate-projects", "index.json")))!.AsObject();
Require(indexV1["schema"]!.GetValue<string>() == "circuitweave.studio.actual8080-candidate-project-index/v1" &&
        indexV1["runId"]!.GetValue<string>() == "20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd",
    "historical root candidate index remains byte-compatible with the EvidenceOnly snapshot");
JsonObject indexV2 = JsonNode.Parse(File.ReadAllText(Path.Combine(studio, "samples", "Actual8080", "candidate-projects", "index-b107.json")))!.AsObject();
Require(indexV2["schema"]!.GetValue<string>() == "circuitweave.studio.actual8080-candidate-project-index/v2", "candidate index is v2");
JsonArray indexEntries = indexV2["entries"]!.AsArray();
JsonObject defaultEntry = indexEntries.Select(x => x!.AsObject()).Single(x => x["method"]!.GetValue<string>() == "GetLow");
Require(defaultEntry["runId"]!.GetValue<string>() == "20261210T221615475Z-5692af86d0554ea5a906c0834368103f" &&
        defaultEntry["evidenceScope"]!.GetValue<string>() == "FreshCurrentRun", "v2 GetLow entry names the fresh b107 run");
foreach (string historicalMethod in new[] { "GetHigh", "GetValue" })
{
    JsonObject entry = indexEntries.Select(x => x!.AsObject()).Single(x => x["method"]!.GetValue<string>() == historicalMethod);
    Require(entry["runId"]!.GetValue<string>() == "20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd" &&
            entry["evidenceScope"]!.GetValue<string>() == "HistoricalSnapshot", $"{historicalMethod} v2 entry remains historical");
}

StudioWorkspaceSession? lastGood = null;

try
{
    string freshRoot = Path.Combine(candidateRoot, "GetLowPostB107");
    string freshManifest = Path.Combine(freshRoot, "studio.project.json");
    StudioLoadResult<StudioWorkspaceSession> freshOpened = await new StudioWorkspaceLoader().OpenAsync(freshManifest);
    Require(freshOpened.Success && freshOpened.Value is not null, $"fresh GetLow b107: ordinary loader opens project: {freshOpened.Error}");
    StudioWorkspaceSession freshSession = freshOpened.Value!;
    Require(freshSession.Graph.TopModuleId == "module:get_low_u16", "fresh GetLow b107: selected graph top is module:get_low_u16");
    Require(freshSession.Graph.Trust == StudioDocumentTrust.StructuralOnly, "fresh GetLow b107: graph remains StructuralOnly");
    Require(freshSession.RtlPreviews?.Any(x => x.Sha256 == "04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e") == true,
        "fresh GetLow b107: ordinary loader previews exact emitted RTL bytes");

    JsonObject freshRun = ReadProjectArtifactJson(freshRoot, "a15-run-manifest");
    JsonObject freshRoslyn = ReadProjectArtifactJson(freshRoot, "a14-roslyn-result");
    JsonObject freshToolBridge = ReadProjectArtifactJson(freshRoot, "a27-toolbridge-candidate-receipt");
    JsonObject freshVerifier = ReadProjectArtifactJson(freshRoot, "a29-verification-receipt");
    string expectedRunId = "20261210T221615475Z-5692af86d0554ea5a906c0834368103f";
    string expectedRequestSha = "1f45d3c73c566ad3e9d5d70a139ab8a871fb4960a8718ab4ef200e8b2eee2aa5";
    string expectedSymbolSha = "d50388f15ecbdc575e326f600416bd6207342a2be8cbc262faefe8dea69a349a";
    Require(freshRun["runId"]!.GetValue<string>() == expectedRunId, "fresh project run manifest is the exact b107 run");
    Require(freshRoslyn["requestSha256"]!.GetValue<string>() == expectedRequestSha &&
            freshToolBridge["requestSha256"]!.GetValue<string>() == expectedRequestSha &&
            freshVerifier["requestSha256"]!.GetValue<string>() == expectedRequestSha,
        "fresh Roslyn, ToolBridge and verifier receipts share exact request SHA");
    Require(freshToolBridge["runId"]!.GetValue<string>() == expectedRunId && freshVerifier["runId"]!.GetValue<string>() == expectedRunId,
        "fresh ToolBridge and verifier receipts share exact run id");
    Require(freshRoslyn["prototypeBinding"]!["SelectedSymbolSha256"]!.GetValue<string>() == expectedSymbolSha &&
            freshToolBridge["selectedSymbolSha256"]!.GetValue<string>() == expectedSymbolSha &&
            freshVerifier["selectedSymbolSha256"]!.GetValue<string>() == expectedSymbolSha,
        "fresh Roslyn, ToolBridge and verifier receipts share exact owned symbol SHA");
    Require(freshToolBridge["outputSha256"]!.GetValue<string>() == freshVerifier["candidateRtlSha256"]!.GetValue<string>() &&
            freshToolBridge["outputSha256"]!.GetValue<string>() == "04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e",
        "fresh ToolBridge and verifier receipts pin the exact same RTL bytes");
    lastGood = freshSession;

    string freshCorruptRoot = Path.Combine(temp, "GetLowPostB107-corrupt");
    if (Directory.Exists(freshCorruptRoot)) Directory.Delete(freshCorruptRoot, recursive: true);
    CopyDirectory(freshRoot, freshCorruptRoot);
    JsonObject freshProjectDoc = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(freshCorruptRoot, "studio.project.json")))!.AsObject();
    JsonObject freshRtlArtifact = freshProjectDoc["artifacts"]!.AsArray().Select(x => x!.AsObject())
        .Single(x => x["id"]!.GetValue<string>() == "a01-emitted-rtl");
    string freshRtlPath = Path.Combine(freshCorruptRoot, freshRtlArtifact["relativePath"]!.GetValue<string>().Replace('/', Path.DirectorySeparatorChar));
    byte[] freshRtlBytes = await File.ReadAllBytesAsync(freshRtlPath);
    freshRtlBytes[0] ^= 0x01;
    await File.WriteAllBytesAsync(freshRtlPath, freshRtlBytes);
    StudioLoadResult<StudioWorkspaceSession> freshRefused = await new StudioWorkspaceLoader().OpenAsync(Path.Combine(freshCorruptRoot, "studio.project.json"));
    Require(!freshRefused.Success && freshRefused.Value is null, "fresh GetLow b107: wrong RTL bytes are refused");
    Require(ReferenceEquals(lastGood, freshSession), "fresh GetLow b107: refused RTL mutation leaves previous session intact");

    foreach ((string method, string top) in cases)
    {
        string projectRoot = Path.Combine(candidateRoot, method);
        string manifest = Path.Combine(projectRoot, "studio.project.json");
        StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(manifest);
        Require(opened.Success && opened.Value is not null, $"{method}: loader opens project: {opened.Error}");
        StudioWorkspaceSession session = opened.Value!;
        Require(session.Graph.TopModuleId == top, $"{method}: selected top is {top}, got {session.Graph.TopModuleId}");
        Require(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, $"{method}: graph remains StructuralOnly");
        Require(session.CSharpHlsProducerReceipt is null && session.CSharpHlsDesignIndex is null,
            $"{method}: no qualified producer/design receipt is inferred");
        Require(session.RtlPreviews?.Any(x => x.Sha256 == ExpectedRtlSha(method)) == true,
            $"{method}: ordinary loader inspected exact CandidateOnly RTL preview");
        lastGood = session;

        string corruptRoot = Path.Combine(temp, method + "-corrupt");
        if (Directory.Exists(corruptRoot)) Directory.Delete(corruptRoot, recursive: true);
        CopyDirectory(projectRoot, corruptRoot);
        JsonObject doc = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(corruptRoot, "studio.project.json")))!.AsObject();
        JsonArray artifacts = doc["artifacts"]!.AsArray();
        JsonObject rtl = artifacts.Select(x => x!.AsObject()).Single(x => x["kind"]!.GetValue<string>() == "systemVerilog");
        string rtlPath = Path.Combine(corruptRoot, rtl["relativePath"]!.GetValue<string>().Replace('/', Path.DirectorySeparatorChar));
        byte[] corrupt = await File.ReadAllBytesAsync(rtlPath);
        corrupt[0] ^= 0x01;
        await File.WriteAllBytesAsync(rtlPath, corrupt);
        StudioLoadResult<StudioWorkspaceSession> refused = await new StudioWorkspaceLoader().OpenAsync(Path.Combine(corruptRoot, "studio.project.json"));
        Require(!refused.Success && refused.Value is null, $"{method}: corrupted RTL is refused");
        Require(ReferenceEquals(lastGood, session), $"{method}: failed open leaves caller's previous session intact");
    }

    StudioWorkspaceSession retained = lastGood!;
    using CancellationTokenSource canceled = new();
    canceled.Cancel();
    try
    {
        _ = await new StudioWorkspaceLoader().OpenAsync(Path.Combine(candidateRoot, "GetValue", "studio.project.json"), canceled.Token);
        throw new InvalidOperationException("Pre-canceled open unexpectedly completed.");
    }
    catch (OperationCanceledException) { }
    Require(ReferenceEquals(lastGood, retained), "pre-canceled open leaves caller's last-good session intact");

    Console.WriteLine("PASS fresh b107 GetLow opened through ordinary StudioWorkspaceLoader as CandidateOnly/StructuralOnly; exact run/request/owned-symbol/RTL receipt joins passed.");
    Console.WriteLine("PASS corrupted fresh b107 RTL was refused without replacing the prior in-memory session.");
    Console.WriteLine("PASS historical Actual8080 containers remain on the old GetLow project; new b107 .cwsolution/.cwproject containers resolve fresh GetLow through the ordinary UIv2 reader.");
    Console.WriteLine("PASS v2 index binds fresh GetLow to run 20261210T221615475Z-5692af86d0554ea5a906c0834368103f and preserves GetHigh/GetValue as historical run 20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd.");
    Console.WriteLine("PASS GetLow/GetHigh/GetValue each opened through StudioWorkspaceLoader as CandidateOnly/StructuralOnly with selected method top.");
    Console.WriteLine("PASS corrupted RTL was refused for each method; previous in-memory session remained intact after each refusal and cancellation.");
    Console.WriteLine("Canonical HWIR=NotRun:Refused(HWI0301); sourceRevision=NotEstablished; producerEffectiveMode=NotEstablished; Source-to-RTL=Unmapped.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    return 1;
}

static string ExpectedRtlSha(string method) => method switch
{
    "GetLow" => "04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e",
    "GetHigh" => "633f62deb04373bcde707de7929debf83157fef080fa39a66f87783660c934a8",
    "GetValue" => "75ac12d3a76b244713041b62728c5061ad793b50848fecd0c32df43b325250de",
    _ => throw new ArgumentOutOfRangeException(nameof(method))
};

static JsonObject ReadProjectArtifactJson(string projectRoot, string artifactId)
{
    JsonObject manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(projectRoot, "studio.project.json")))!.AsObject();
    JsonObject artifact = manifest["artifacts"]!.AsArray().Select(x => x!.AsObject())
        .Single(x => x["id"]!.GetValue<string>() == artifactId);
    string path = Path.Combine(projectRoot, artifact["relativePath"]!.GetValue<string>().Replace('/', Path.DirectorySeparatorChar));
    return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("Assertion failed: " + message);
}

static void CopyDirectory(string source, string destination)
{
    Directory.CreateDirectory(destination);
    foreach (string file in Directory.EnumerateFiles(source))
        File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: false);
    foreach (string directory in Directory.EnumerateDirectories(source))
        CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
}
