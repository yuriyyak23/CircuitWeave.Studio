using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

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
StudioWorkspaceSession? lastGood = null;

try
{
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

    Console.WriteLine("PASS GetLow/GetHigh/GetValue each opened through StudioWorkspaceLoader as CandidateOnly/StructuralOnly with selected method top.");
    Console.WriteLine("PASS corrupted RTL was refused for each method; previous in-memory session remained intact after each refusal and cancellation.");
    Console.WriteLine("Canonical HWIR=NotRun; sourceRevision=NotEstablished; producerEffectiveMode=NotEstablished; Source-to-RTL=Unmapped.");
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

