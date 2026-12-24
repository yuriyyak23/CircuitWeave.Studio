#if PINNED_STUDIO_LOCAL_PROVIDER
using System.Runtime.Versioning;
using System.Text.Json;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;

[SupportedOSPlatform("windows")]
internal static class PackedCandidateReaderProgram
{
    public static async Task RunAsync()
    {
        string project = RequiredPath("CW_PACKED_PROJECT");
        string sdk = RequiredPath("CW_PACKED_SDK");
        string graph = RequiredPath("CW_PACKED_GRAPH_TOOL");
        string core = RequiredPath("CW_PACKED_CORE_TOOL");
        string output = RequiredPath("CW_PACKED_OUTPUT_PARENT");
        string context = RequiredPath("CW_PACKED_CONTEXT_PATH");
        string contextSha = RequiredSha("CW_PACKED_CONTEXT_SHA256");
        string companion = RequiredPath("CW_PACKED_COMPANION_PATH");
        string companionSha = RequiredSha("CW_PACKED_COMPANION_SHA256");
        StudioPackedTransitionCandidateV1? acceptedCandidate = null;
        using var lifetime = new CancellationTokenSource();
        int result;
        try
        {
            result = await LocalProjectHost.CompilePackedTransitionForReaderAsync(project, sdk, graph, core,
                output, lifetime.Token, context, contextSha, new LocalCompilerHost.ImagePin(companion, companionSha),
                (observation, revalidateHost, token) =>
            {
                token.ThrowIfCancellationRequested();
                var docs = new StudioPackedTransitionCandidateV1Documents(
                    Read(observation.HostIntent, StudioPackedTransitionCandidateV1Reader.MaximumHostIntentBytes),
                    Read(observation.CaptureManifest, StudioPackedTransitionCandidateV1Reader.MaximumCaptureEnvelopeBytes),
                    Read(observation.SnapshotRequest, StudioPackedTransitionCandidateV1Reader.MaximumSnapshotRequestBytes),
                    Read(observation.Context, StudioPackedTransitionCandidateV1Reader.MaximumContextBytes),
                    Optional(observation.Policy, StudioPackedTransitionCandidateV1Reader.MaximumPolicyBytes),
                    Optional(observation.ProducerProvenance, StudioPackedTransitionCandidateV1Reader.MaximumProducerProvenanceBytes),
                    Read(observation.PreparedReceipt, StudioPackedTransitionCandidateV1Reader.MaximumPreparedReceiptBytes),
                    Read(observation.PreparedBinding, StudioPackedTransitionCandidateV1Reader.MaximumBindingBytes),
                    Read(observation.StageReceipt, StudioPackedTransitionCandidateV1Reader.MaximumStageReceiptBytes),
                    Read(observation.Companion, StudioPackedTransitionCandidateV1Reader.MaximumCompanionBytes),
                    Read(observation.Hwir, StudioPackedTransitionCandidateV1Reader.MaximumHwirBytes),
                    Read(observation.Rtl, StudioPackedTransitionCandidateV1Reader.MaximumRtlBytes));
                var expected = new StudioPackedTransitionCandidateV1ExpectedContext(
                    InvocationId: observation.InvocationId,
                    AttemptId: observation.AttemptId,
                    RequestSha256: observation.RequestSha256,
                    HostIntentSha256: observation.HostIntent.Sha256,
                    HostIntentBytes: observation.HostIntent.Bytes,
                    AttemptRoot: observation.AttemptRoot,
                    SdkVersion: Path.GetFileName(sdk),
                    ProjectPath: observation.ProjectPath,
                    ProjectSha256: observation.ProjectSha256,
                    CoreImageSha256: observation.CoreImageSha256,
                    CaptureManifestSha256: observation.CaptureManifest.Sha256,
                    CaptureManifestBytes: observation.CaptureManifest.Bytes,
                    SnapshotRequestSha256: observation.SnapshotRequest.Sha256,
                    SnapshotRequestBytes: observation.SnapshotRequest.Bytes,
                    LocalSnapshotSha256: observation.LocalSnapshotSha256,
                    ContextSha256: observation.Context.Sha256,
                    ContextBytes: observation.Context.Bytes,
                    CompanionSha256: observation.Companion.Sha256,
                    CompanionBytes: observation.Companion.Bytes,
                    VerifiedPolicySha256: observation.VerifiedPolicySha256,
                    PolicyBytes: observation.Policy?.Bytes,
                    ProducerProvenanceSha256: observation.ProducerProvenance?.Sha256,
                    ProducerSourceSnapshotSha256: observation.ProducerSourceSnapshotSha256,
                    ProducerProvenanceBytes: observation.ProducerProvenance?.Bytes,
                    SemanticSnapshotSha256: observation.SemanticSnapshotSha256,
                    ProfileId: observation.ProfileId,
                    SelectedMethodDocumentationId: observation.SelectedMethodDocumentationId,
                    SourcePath: observation.SourcePath,
                    SourceSha256: observation.SourceSha256,
                    SourceBytes: observation.SourceBytes,
                    PreparedReceiptSha256: observation.PreparedReceipt.Sha256,
                    PreparedReceiptBytes: observation.PreparedReceipt.Bytes,
                    PreparedBindingSha256: observation.PreparedBinding.Sha256,
                    PreparedBindingBytes: observation.PreparedBinding.Bytes,
                    StageReceiptSha256: observation.StageReceipt.Sha256,
                    StageReceiptBytes: observation.StageReceipt.Bytes,
                    HwirSha256: observation.Hwir.Sha256,
                    HwirBytes: observation.Hwir.Bytes,
                    RtlSha256: observation.Rtl.Sha256,
                    RtlBytes: observation.Rtl.Bytes,
                    DeadlineUtc: observation.DeadlineUtc);
                bool accepted = CSharpHlsProducerHost.DeliverPackedCandidateForHost(docs, expected,
                    revalidateHost, candidate =>
                    {
                        acceptedCandidate = candidate;
                        return true;
                    }, token);
                return Task.FromResult(accepted);
                }).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.studio-packed-candidate-host-result/v1",
                status = "Refused",
                reasonCode = error switch
                {
                    CSharpHlsHostException host => host.Kind.ToString(),
                    OperationCanceledException => "Cancelled",
                    InvalidDataException { Message: "Unsupported file-bearing compiler option /sourcelink." } =>
                        "HostCompilerInputUnsupported",
                    _ => "CallerFailed"
                },
                failureType = error.GetType().Name,
                detail = (error.Message ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ')[..Math.Min(256, error.Message?.Length ?? 0)],
                admission = "NotRun",
                publication = "NotRun"
            }, JsonSerializerOptions.Web));
            Environment.ExitCode = 1;
            return;
        }
        if (result == 0 && acceptedCandidate is not null)
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "circuitweave.studio-packed-candidate-reader-result/v1",
                status = "CandidateOnlyVerified",
                acceptedCandidate.InvocationId,
                acceptedCandidate.AttemptId,
                acceptedCandidate.RequestSha256,
                acceptedCandidate.HostIntentSha256,
                acceptedCandidate.CaptureManifestSha256,
                acceptedCandidate.SnapshotRequestSha256,
                acceptedCandidate.ContextSha256,
                acceptedCandidate.CompanionSha256,
                acceptedCandidate.PreparedReceiptSha256,
                acceptedCandidate.PreparedBindingSha256,
                acceptedCandidate.StageReceiptSha256,
                acceptedCandidate.HwirSha256,
                acceptedCandidate.RtlSha256,
                admission = "NotRun",
                publication = "NotRun"
            }, JsonSerializerOptions.Web));
        bool readerAccepted = result == 0 && acceptedCandidate is not null;
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schema = "circuitweave.studio-packed-candidate-host-result/v1",
            exitCode = result,
            status = readerAccepted ? "CandidateOnlyVerified" : "Refused",
            admission = "NotRun",
            publication = "NotRun"
        }, JsonSerializerOptions.Web));
        if (!readerAccepted) Environment.ExitCode = result == 0 ? 1 : result;
    }

    private static string RequiredPath(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value && Path.IsPathFullyQualified(value)
            ? Path.GetFullPath(value)
            : throw new InvalidDataException($"Expected an absolute value in {name}.");

    private static string RequiredSha(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: 64 } value && value.All(char.IsAsciiHexDigitLower)
            ? value
            : throw new InvalidDataException($"Expected a lowercase SHA-256 pin in {name}.");

    // Preserve absence before the byte[] to ReadOnlyMemory conversion. A null
    // array would otherwise become a present, empty optional document.
    private static ReadOnlyMemory<byte>? Optional(
        LocalMsBuildCompiler.LocalPackedTransitionCandidateFile? file, int maximumBytes)
    {
        if (file is null) return null;
        return Read(file, maximumBytes);
    }

    private static byte[] Read(LocalMsBuildCompiler.LocalPackedTransitionCandidateFile file, int maximumBytes) =>
        file.ReadVerified(Math.Min(maximumBytes, checked((int)file.MaximumBytes)));
}
#endif
