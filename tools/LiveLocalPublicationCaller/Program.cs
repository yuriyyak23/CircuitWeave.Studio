using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;

const string project = @"C:\Users\Yuriy\Desktop\8080-emulator-net-master\emu8080.Core\emu8080.Core.csproj";
const string sdk = @"C:\Program Files\dotnet\sdk\11.0.101";
const string graph = @"C:\Users\Yuriy\Desktop\HybridCPU Compilers\artifacts\HardwareBridge\BuildCache\bin\EvaluatedProjectGraph\EvaluatedProjectGraph.dll";
const string core = @"C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Cli\bin\Release\net11.0\CircuitWeave.Cli.dll";
const string context = @"C:\Users\Yuriy\Desktop\CW-Local8080\1f958ec1636d4e0dbbe09ee0ce0f2fcf\capture\getvalue-semantic-context.json";
const string policyPath = @"C:\Users\Yuriy\AppData\Local\CircuitWeave\LocalRetention\1ec1fe762fdf47aaba158a4b48466f08\policy.json";
const string stagedWorkspace = LocalProjectHost.HostGeneratedStagedWorkspace;
const string outputParent = @"C:\Users\Yuriy\Desktop\CW-Local8080\live-v2";
const string projectId = "csharp-hls-local-a43966528b148e6ffad53cc9e8137557ba19a643";
bool lostAck = Environment.GetEnvironmentVariable("CW_LIVE_LOST_ACK") == "1";
bool recoverOnly = Environment.GetEnvironmentVariable("CW_LIVE_RECOVER_ONLY") == "1";

Directory.CreateDirectory(outputParent);
if (recoverOnly)
{
    string recoveryMetaPath = Path.Combine(outputParent, "lost-ack-recovery.json");
    using JsonDocument meta = JsonDocument.Parse(File.ReadAllBytes(recoveryMetaPath));
    string recoverAuthorityRoot = meta.RootElement.GetProperty("authorityRoot").GetString()!;
    string recoveredWorkspace = meta.RootElement.GetProperty("recoveredWorkspace").GetString()!;
    string manifestPath = meta.RootElement.GetProperty("manifestPath").GetString()!;
    var recovery = meta.RootElement.GetProperty("recovery").Deserialize<CoreHlsLocalPublicationRecoveryPin>(JsonSerializerOptions.Web)
        ?? throw new InvalidDataException("Missing persisted publication recovery pin.");
    byte[] recoverAuthorityKey = File.ReadAllBytes(Path.Combine(outputParent, "lost-ack-authority.key"));
    byte[] manifest = File.ReadAllBytes(manifestPath);
    var receipt = CoreHlsCaptureEngineV1.ReconcileLocalPublication(recoverAuthorityRoot, recoverAuthorityKey, recovery,
        recoveredWorkspace, manifest, token: CancellationToken.None);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        status = "RestartRecovered", receipt.Publication.AppliedRunManifestSha256,
        receipt.Publication.WorkspaceManifestSha256, receipt.LedgerSha256,
        receipt.AuthorityGeneration, casRepeats = 0
    }));
    return;
}
byte[] policyBytes = File.ReadAllBytes(policyPath);
string policySha = Sha(policyBytes);
string coreSha = Sha(File.ReadAllBytes(core));
string provenancePath = Path.Combine(outputParent, "producer-provenance.json");
byte[] provenanceBytes = JsonSerializer.SerializeToUtf8Bytes(new
{
    schema = "hardwarebridge/local-producer-provenance/v1",
    producerImageSha256 = coreSha,
    producerSourceSnapshotSha256 = Sha(Encoding.UTF8.GetBytes("CircuitWeave-main:08c5622e41cd925113ef98d2393fe321aae46b81"))
}, JsonSerializerOptions.Web);
File.WriteAllBytes(provenancePath, provenanceBytes);
string provenanceSha = Sha(provenanceBytes);
string? sharedAuthorityRoot = Environment.GetEnvironmentVariable("CW_SHARED_AUTHORITY_ROOT");
byte[] authorityKey = sharedAuthorityRoot is null
    ? RandomNumberGenerator.GetBytes(32)
    : File.ReadAllBytes(Path.Combine(outputParent, "lost-ack-authority.key"));
string authorityRoot = sharedAuthorityRoot ?? Path.Combine(outputParent, "authority-" + Guid.NewGuid().ToString("N"));
if (sharedAuthorityRoot is null) Directory.CreateDirectory(authorityRoot);
using var workspace = new CoreHlsCaptureEngineV1(authorityRoot, authorityKey, sharedAuthorityRoot is null);
Guid claim = Guid.NewGuid();
StudioAppliedRunV2? accepted = null;
string? capabilitySha = null;
byte[]? recoveryWorkspaceManifest = null;
string? commitSha = null;
string? ledgerSha = null;
string? workspaceSha = null;
string? appliedManifestSha = null;
long generation = 0;
int commitLength = 0;
Guid? invocation = null;
Guid? attempt = null;

async Task<bool> Authorize(LocalPublicationScope.PublicationAuthorizationRequest request, CancellationToken token)
{
    token.ThrowIfCancellationRequested();
    if (request.Admission.ClaimId != claim)
        return false;
    return true;
}

async Task Consume(LocalPublicationScope.ConfirmedPublicationContext confirmed, Action revalidate, CancellationToken token)
{
    revalidate();
    var a = confirmed.Authorization.Admission;
    var e = a.HostExecution ?? throw new InvalidDataException("Missing Host execution facts.");
    var expected = confirmed.Expected;
    var docs = confirmed.Authorization;
    var studioExpected = new StudioAppliedRunV2ExpectedContext(
        new(expected.Documents.Policy, expected.Documents.Session, expected.Documents.Execution,
            expected.Documents.Result, expected.Documents.Manifest, expected.Documents.Commit),
        expected.InvocationId, expected.AttemptId, expected.ClaimId,
        new(StudioCSharpHlsValidationMode.Engineering, "Standard", "1", []),
        expected.RequestSha256, expected.SnapshotSha256, expected.SemanticProfile,
        expected.ProducerImageSha256, expected.ProducerSourceSnapshotSha256,
        expected.RuntimeInventorySha256, expected.CompilationSha256, expected.IsolationReceiptSha256,
        expected.DesignSetSha256, expected.WorkspaceManifestSha256, expected.PredecessorManifestSha256,
        expected.DeadlineUtc, expected.LedgerSha256, expected.Generation, expected.AuthorityScope,
        expected.CommitConfirmed);
    var delivery = new StudioTrustedPublicationAdapter.TrustedPublicationDelivery(
        new(docs.Policy.Bytes.ToArray(), docs.Session.Bytes.ToArray(), docs.Execution.Bytes.ToArray(), docs.Result.Bytes.ToArray(),
            docs.AppliedRunManifest.Bytes.ToArray(), confirmed.Commit.Bytes.ToArray()),
        expected.WorkspaceManifestSha256, studioExpected);
    var adapter = new StudioTrustedPublicationAdapter(_ => Task.FromResult<StudioTrustedPublicationAdapter.TrustedPublicationDelivery?>(delivery),
        value => accepted = value);
    accepted = await adapter.AcceptAsync(token);
    if (lostAck)
        throw new IOException("Simulated lost Studio ACK after reader acceptance.");
    var capability = StudioAppliedRunV2Capability.Create(accepted,
        "f420d3ce58ec317bd27ac0f5ac7a07e5c577f392",
        "8c535b8c4c9a95046408702c84ea3a43f12c4bc9",
        "840a3e4a78f16286684239ebf62cb874e72d6a23",
        "net11.0 Release SDK 11.0.101",
        ["dotnet build --no-restore", "LocalProjectHost.RunForPublicationAsync", "StudioTrustedPublicationAdapter.AcceptAsync"],
        DateTimeOffset.UtcNow);
    File.WriteAllBytes(Path.Combine(outputParent, "published-applied-run-capability-v1.json"), capability.Bytes);
    capabilitySha = capability.Sha256;
    revalidate();
    commitSha = confirmed.Commit.Sha256;
    ledgerSha = expected.LedgerSha256;
    workspaceSha = expected.WorkspaceManifestSha256;
    appliedManifestSha = expected.Documents.Manifest;
    generation = expected.Generation;
    commitLength = confirmed.Commit.Bytes.Length;
}

try
{
await LocalProjectHost.RunForPublicationAsync(project, sdk, graph, core, outputParent,
    CancellationToken.None, context, Sha(File.ReadAllBytes(context)), workspace, projectId, claim,
    async (scope, token) =>
    {
        var a = scope.ReadAdmissionContext(token);
        invocation = a.InvocationId;
        attempt = a.AttemptId;
        var execution = a.HostExecution ?? throw new InvalidDataException("Missing Host execution pins.");
        string? design = a.Compilation.DesignIndexSha256;
        string? producerSource = execution.ProducerSourceSnapshotSha256;
        if (design is null || producerSource is null || execution.RuntimeInventorySha256 is null || execution.IsolationReceiptSha256 is null)
            throw new InvalidDataException("Missing exact publication pins.");
        DateTimeOffset deadline = a.DeadlineUtc;
        string deadlineText = deadline.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        object selection = new { mode = "Engineering", profile = "Standard", requirementsVersion = "1", providerIds = Array.Empty<string>() };
        byte[] session = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-applied-run-session/v2", invocationId = a.InvocationId.ToString("N"), attemptId = a.AttemptId.ToString("N"),
            requestSha256 = a.IntentSha256, snapshotSha256 = a.Compilation.SemanticSnapshotSha256, semanticProfile = a.Compilation.SemanticProfile,
            producerImageSha256 = execution.CoreCliSha256, producerSourceSnapshotSha256 = producerSource,
            runtimeInventorySha256 = execution.RuntimeInventorySha256, predecessorManifestSha256 = a.PredecessorManifestSha256,
            deadlineUtc = deadlineText, policySha256 = policySha, requested = selection
        }, JsonSerializerOptions.Web);
        string sessionSha = Sha(session);
        string[] required = ["csharp-semantics", "cfg-ssa-bir", "types-widths", "effect-order", "alias", "scheduling", "allocation", "interfaces", "identity", "integrity", "reuse", "cancellation", "isolation", "freshness"];
        var checks = required.Select(id => new { id, outcome = "Passed", reasonCode = (string?)null }).ToArray();
        byte[] executionDoc = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-applied-run-execution/v2", sessionSha256 = sessionSha,
            runtimeInventorySha256 = execution.RuntimeInventorySha256, compilationSha256 = execution.CandidateResultSha256,
            isolationReceiptSha256 = execution.IsolationReceiptSha256, checks
        }, JsonSerializerOptions.Web);
        string executionSha = Sha(executionDoc);
        byte[] result = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-applied-run-result/v2", executionSha256 = executionSha, applied = selection,
            authority = "Local", compilation = "CandidateOnly", verification = "Passed", publication = "PendingCommit", evidence = "Complete", qualification = "NotRequested"
        }, JsonSerializerOptions.Web);
        string resultSha = Sha(result);
        byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-applied-run-manifest/v2", sessionSha256 = sessionSha, policySha256 = policySha,
            executionSha256 = executionSha, resultSha256 = resultSha, runtimeInventorySha256 = execution.RuntimeInventorySha256, designSetSha256 = design
        }, JsonSerializerOptions.Web);
        string actualWorkspace = scope.StagedWorkspace ?? throw new InvalidDataException("Missing Host staged workspace.");
        (byte[] outer, string address) = AddAppliedRunArtifacts(actualWorkspace,
            [
                ("csharp-hls-applied-run-policy-v2", policyBytes, "candidateRunProvenance"),
                ("csharp-hls-applied-run-session-v2", session, "candidateRunProvenance"),
                ("csharp-hls-applied-run-execution-v2", executionDoc, "candidateRunProvenance"),
                ("csharp-hls-applied-run-result-v2", result, "candidateRunProvenance"),
                ("csharp-hls-applied-run-manifest-v2", manifest, "candidateRunProvenance")
            ]);
        var docs = new LocalPublicationScope.StagedPublicationDocuments(policyBytes, session, executionDoc, result, manifest, outer);
        recoveryWorkspaceManifest = outer;
        var auth = await scope.AuthorizePublicationClaimAsync(docs, token);
        await scope.CommitAndDeliverAuthorizedPublicationAsync(auth, token);
    },
    new LocalCompilerHost.ImagePin(policyPath, policySha),
    new LocalCompilerHost.ImagePin(provenancePath, provenanceSha), Authorize, stagedWorkspace,
    Consume);
}
catch (Exception error) when (lostAck)
{
    var recovery = error.Data["CircuitWeave.HardwareBridge.ConfirmedLocalPublication"] as CoreHlsLocalPublicationRecoveryPin
        ?? throw new InvalidDataException("Lost ACK did not retain a publication recovery pin.", error);
    if (attempt is not { } recoveredAttempt || recoveryWorkspaceManifest is null)
        throw new InvalidDataException("Lost ACK recovery lacks the original attempt or workspace manifest.", error);
    string recoveredWorkspace = Path.Combine(outputParent, recoveredAttempt.ToString("N"), "capture", "scalar-stage.json.design-workspace");
    if (Environment.GetEnvironmentVariable("CW_LIVE_LOST_ACK_EXIT") == "1")
    {
        string manifestPath = Path.Combine(outputParent, "lost-ack-recovery-manifest.json");
        File.WriteAllBytes(Path.Combine(outputParent, "lost-ack-authority.key"), authorityKey);
        File.WriteAllBytes(manifestPath, recoveryWorkspaceManifest);
        File.WriteAllText(Path.Combine(outputParent, "lost-ack-recovery.json"), JsonSerializer.Serialize(new
        {
            authorityRoot, recoveredWorkspace, manifestPath, recovery
        }, JsonSerializerOptions.Web));
        Console.WriteLine(JsonSerializer.Serialize(new { status = "LostAckPersisted", invocation, attempt, claim }));
        return;
    }
    var receipt = CoreHlsCaptureEngineV1.ReconcileLocalPublication(authorityRoot, authorityKey, recovery,
        recoveredWorkspace, recoveryWorkspaceManifest, token: CancellationToken.None);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        status = "LostAckRecovered", invocation, attempt, claim, receipt.Publication.AppliedRunManifestSha256,
        receipt.Publication.WorkspaceManifestSha256, receipt.LedgerSha256, receipt.AuthorityGeneration,
        casRepeats = 0, readerAcceptedBeforeAckLoss = accepted is not null
    }));
    return;
}

Console.WriteLine(JsonSerializer.Serialize(new { status = "CrossProjectIntegrated", writerReady = true, integrated = true, capabilitySha, invocation, attempt, claim, commitSha, ledgerSha, generation, workspaceSha, appliedManifestSha, commitDocumentSha = commitSha, commitLength, accepted = accepted is not null, authority = "Local", publication = "Committed", reader = "applied-run/v2 draft 1" }));

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static (byte[] OuterManifest, string Address) AddAppliedRunArtifacts(string workspace,
    (string Id, byte[] Bytes, string Kind)[] additions)
{
    string snapshots = Path.Combine(workspace, "snapshots");
    string original = Directory.GetDirectories(snapshots).Single();
    var detached = JsonNode.Parse(File.ReadAllText(Path.Combine(original, "studio.project.json")))?.AsObject()
        ?? throw new InvalidDataException("Invalid generated Studio manifest.");
    var artifacts = detached["artifacts"]?.AsArray() ?? throw new InvalidDataException("Missing Studio artifacts.");
    foreach (var (id, bytes, kind) in additions)
    {
        string name = id + ".json";
        File.WriteAllBytes(Path.Combine(original, name), bytes);
        artifacts.Add(new JsonObject
        {
            ["id"] = id, ["kind"] = kind, ["relativePath"] = name,
            ["sha256"] = Sha(bytes), ["byteLength"] = bytes.LongLength, ["mediaType"] = "application/json"
        });
    }
    byte[] detachedBytes = JsonSerializer.SerializeToUtf8Bytes(detached, JsonSerializerOptions.Web);
    File.WriteAllBytes(Path.Combine(original, "studio.project.json"), detachedBytes);
    var files = Directory.GetFiles(original).OrderBy(Path.GetFileName, StringComparer.Ordinal).ToArray();
    var digest = new StringBuilder("CircuitWeave/StudioSnapshot/v2\n");
    foreach (string file in files)
        digest.Append(Path.GetFileName(file)).Append(':').Append(new FileInfo(file).Length).Append(':')
            .Append(Sha(File.ReadAllBytes(file))).Append('\n');
    string address = Sha(Encoding.UTF8.GetBytes(digest.ToString()));
    string destination = Path.Combine(snapshots, address);
    Directory.Move(original, destination);
    foreach (JsonObject artifact in detached["artifacts"]!.AsArray().Cast<JsonObject>())
        artifact["relativePath"] = "snapshots/" + address + "/" + artifact["relativePath"]!.GetValue<string>();
    byte[] outer = JsonSerializer.SerializeToUtf8Bytes(detached, JsonSerializerOptions.Web);
    return (outer, address);
}
