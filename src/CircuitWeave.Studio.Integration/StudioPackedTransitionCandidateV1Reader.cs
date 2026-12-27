using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Raw Host-retained inputs for a CandidateOnly packed transition compile.</summary>
public sealed record StudioPackedTransitionCandidateV1Documents(
    ReadOnlyMemory<byte> HostIntent,
    ReadOnlyMemory<byte> CaptureEnvelope,
    ReadOnlyMemory<byte> SnapshotRequest,
    ReadOnlyMemory<byte> SemanticContext,
    ReadOnlyMemory<byte>? Policy,
    ReadOnlyMemory<byte>? ProducerProvenance,
    ReadOnlyMemory<byte> PreparedReceipt,
    ReadOnlyMemory<byte> PreparedBinding,
    ReadOnlyMemory<byte> StageReceipt,
    ReadOnlyMemory<byte> Companion,
    ReadOnlyMemory<byte> Hwir,
    ReadOnlyMemory<byte> Rtl);

/// <summary>
/// Independent values held by the Local Host for one captured attempt. This context does not
/// contain a claim, lease, admission, CAS, or publication grant.
/// </summary>
public sealed record StudioPackedTransitionCandidateV1ExpectedContext(
    Guid InvocationId,
    Guid AttemptId,
    string RequestSha256,
    string HostIntentSha256,
    long HostIntentBytes,
    string AttemptRoot,
    string SdkVersion,
    string ProjectPath,
    string ProjectSha256,
    string CoreImageSha256,
    string CaptureManifestSha256,
    long CaptureManifestBytes,
    string SnapshotRequestSha256,
    long SnapshotRequestBytes,
    string LocalSnapshotSha256,
    string ContextSha256,
    long ContextBytes,
    string CompanionSha256,
    long CompanionBytes,
    string? VerifiedPolicySha256,
    long? PolicyBytes,
    string? ProducerProvenanceSha256,
    string? ProducerSourceSnapshotSha256,
    long? ProducerProvenanceBytes,
    string SemanticSnapshotSha256,
    string ProfileId,
    string SelectedMethodDocumentationId,
    string SourcePath,
    string SourceSha256,
    long SourceBytes,
    string PreparedReceiptSha256,
    long PreparedReceiptBytes,
    string PreparedBindingSha256,
    long PreparedBindingBytes,
    string StageReceiptSha256,
    long StageReceiptBytes,
    string HwirSha256,
    long HwirBytes,
    string RtlSha256,
    long RtlBytes,
    DateTimeOffset DeadlineUtc);

/// <summary>Verified candidate-stage identity. It grants no Local admission or publication authority.</summary>
public sealed record StudioPackedTransitionCandidateV1(
    Guid InvocationId,
    Guid AttemptId,
    string RequestSha256,
    string HostIntentSha256,
    string ProjectSha256,
    string SdkVersion,
    string CoreImageSha256,
    string CaptureManifestSha256,
    string SnapshotRequestSha256,
    string LocalSnapshotSha256,
    string ContextSha256,
    string CompanionSha256,
    long CompanionBytes,
    string? VerifiedPolicySha256,
    string? ProducerProvenanceSha256,
    string? ProducerSourceSnapshotSha256,
    string SemanticSnapshotSha256,
    string ProfileId,
    string SelectedMethodDocumentationId,
    string SourcePath,
    string SourceSha256,
    long SourceBytes,
    string PreparedReceiptSha256,
    string PreparedBindingSha256,
    string StageReceiptSha256,
    string HwirSha256,
    long HwirBytes,
    string RtlSha256,
    long RtlBytes)
{
    public string Status => "CandidateOnly";
    public string Admission => "NotRun";
    public string Publication => "NotRun";
}

/// <summary>
/// Strict reader for the existing Core/HB packed preparation and stage receipts. A successful read
/// verifies only candidate bytes and their Host-held pins; it does not accept an applied-run/v2
/// publication and cannot be used as evidence of Local store admission or CAS.
/// </summary>
public static class StudioPackedTransitionCandidateV1Reader
{
    public const int MaximumPreparedReceiptBytes = 65_536;
    public const int MaximumBindingBytes = 256 * 1024;
    public const int MaximumStageReceiptBytes = 65_536;
    public const int MaximumCompanionBytes = 65_536;
    public const int MaximumHostIntentBytes = 4 * 1024 * 1024;
    public const int MaximumCaptureEnvelopeBytes = 256 * 1024;
    public const int MaximumSnapshotRequestBytes = 384 * 1024 * 1024;
    public const int MaximumContextBytes = 12 * 1024 * 1024;
    public const int MaximumPolicyBytes = 65_536;
    public const int MaximumProducerProvenanceBytes = 65_536;
    public const int MaximumHwirBytes = 8 * 1024 * 1024;
    public const int MaximumRtlBytes = 16 * 1024 * 1024;
    private const int MaximumDepth = 16;
    private const int MaximumPorts = 16;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool TryRead(StudioPackedTransitionCandidateV1Documents documents,
        StudioPackedTransitionCandidateV1ExpectedContext expected,
        CancellationToken token, out StudioPackedTransitionCandidateV1? candidate) =>
        TryRead(documents, expected, token, out candidate, out _);

    public static bool TryRead(StudioPackedTransitionCandidateV1Documents documents,
        StudioPackedTransitionCandidateV1ExpectedContext expected, CancellationToken token,
        out StudioPackedTransitionCandidateV1? candidate, out string? refusalCode) => new Validator().TryRead(documents, expected, token, out candidate, out refusalCode);

    private sealed class Validator
    {
    public bool TryRead(StudioPackedTransitionCandidateV1Documents documents,
        StudioPackedTransitionCandidateV1ExpectedContext expected, CancellationToken token,
        out StudioPackedTransitionCandidateV1? candidate, out string? refusalCode)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(expected);
        candidate = null;
        refusalCode = null;
        token.ThrowIfCancellationRequested();
        if (expected.InvocationId == System.Guid.Empty || expected.AttemptId == System.Guid.Empty ||
            expected.DeadlineUtc.Offset != TimeSpan.Zero || expected.DeadlineUtc <= DateTimeOffset.UtcNow ||
            !ValidExpected(expected))
        {
            refusalCode = "expected_context_invalid_or_expired";
            return false;
        }

        bool hasProducer = expected.ProducerProvenanceSha256 is not null;
        if (hasProducer != documents.ProducerProvenance.HasValue ||
            (expected.VerifiedPolicySha256 is null) != !documents.Policy.HasValue ||
            !hasProducer && (expected.ProducerSourceSnapshotSha256 is not null || expected.ProducerProvenanceBytes is not null) ||
            hasProducer && (expected.ProducerSourceSnapshotSha256 is null || expected.ProducerProvenanceBytes is null))
        {
            refusalCode = "optional_pin_presence_mismatch";
            return false;
        }

        List<(ReadOnlyMemory<byte> Bytes, int Maximum, long Expected)> supplied =
        [
            (documents.HostIntent, MaximumHostIntentBytes, expected.HostIntentBytes),
            (documents.CaptureEnvelope, MaximumCaptureEnvelopeBytes, expected.CaptureManifestBytes),
            (documents.SnapshotRequest, MaximumSnapshotRequestBytes, expected.SnapshotRequestBytes),
            (documents.SemanticContext, MaximumContextBytes, expected.ContextBytes),
            (documents.PreparedReceipt, MaximumPreparedReceiptBytes, expected.PreparedReceiptBytes),
            (documents.PreparedBinding, MaximumBindingBytes, expected.PreparedBindingBytes),
            (documents.StageReceipt, MaximumStageReceiptBytes, expected.StageReceiptBytes),
            (documents.Companion, MaximumCompanionBytes, expected.CompanionBytes),
            (documents.Hwir, MaximumHwirBytes, expected.HwirBytes),
            (documents.Rtl, MaximumRtlBytes, expected.RtlBytes)
        ];
        if (documents.Policy is { } policy) supplied.Add((policy, MaximumPolicyBytes, expected.PolicyBytes!.Value));
        if (documents.ProducerProvenance is { } provenance)
            supplied.Add((provenance, MaximumProducerProvenanceBytes, expected.ProducerProvenanceBytes!.Value));
        foreach (var row in supplied)
            if (row.Bytes.Length is < 2 || row.Bytes.Length > row.Maximum || row.Bytes.Length != row.Expected)
            {
                refusalCode = "raw_document_length_out_of_bounds";
                return false;
            }
        byte[][] owned = new byte[supplied.Count][];
        try
        {
            for (int i = 0; i < supplied.Count; i++)
                owned[i] = CopyOwned(supplied[i].Bytes, token, expected.DeadlineUtc);
        }
        catch (PackedCandidateRefusalException error)
        {
            refusalCode = error.Code;
            return false;
        }
        catch (ObjectDisposedException)
        {
            refusalCode = "raw_document_unavailable";
            return false;
        }
        string validationStage = "json_parse";
        try
        {
            string hostIntentSha = Hash(owned[0], token, expected.DeadlineUtc);
            string captureSha = Hash(owned[1], token, expected.DeadlineUtc);
            int offset = 4;
            string preparedReceiptSha = Hash(owned[offset++], token, expected.DeadlineUtc);
            string preparedBindingSha = Hash(owned[offset++], token, expected.DeadlineUtc);
            string stageReceiptSha = Hash(owned[offset++], token, expected.DeadlineUtc);
            string companionSha = Hash(owned[offset++], token, expected.DeadlineUtc);
            string hwirSha = Hash(owned[offset++], token, expected.DeadlineUtc);
            string rtlSha = Hash(owned[offset++], token, expected.DeadlineUtc);
            string? policySha = documents.Policy.HasValue ? Hash(owned[offset++], token, expected.DeadlineUtc) : null;
            string? producerSha = documents.ProducerProvenance.HasValue ? Hash(owned[offset], token, expected.DeadlineUtc) : null;
            if (hostIntentSha != expected.HostIntentSha256 || hostIntentSha != expected.RequestSha256 ||
                captureSha != expected.CaptureManifestSha256 ||
                preparedReceiptSha != expected.PreparedReceiptSha256 || preparedBindingSha != expected.PreparedBindingSha256 ||
                stageReceiptSha != expected.StageReceiptSha256 || companionSha != expected.CompanionSha256 ||
                hwirSha != expected.HwirSha256 || rtlSha != expected.RtlSha256 ||
                policySha != expected.VerifiedPolicySha256 || producerSha != expected.ProducerProvenanceSha256)
            {
                refusalCode = "raw_document_sha_mismatch";
                return false;
            }
            using OwnedDocument intentDocument = Parse(owned[0], token, expected.DeadlineUtc);
            using OwnedDocument captureDocument = Parse(owned[1], token, expected.DeadlineUtc);
            using OwnedDocument preparedDocument = Parse(owned[4], token, expected.DeadlineUtc);
            using OwnedDocument bindingDocument = Parse(owned[5], token, expected.DeadlineUtc);
            using OwnedDocument stageDocument = Parse(owned[6], token, expected.DeadlineUtc);
            using OwnedDocument companionDocument = Parse(owned[7], token, expected.DeadlineUtc);
            BoundElement prepared = preparedDocument.RootElement;
            BoundElement binding = bindingDocument.RootElement;
            BoundElement stage = stageDocument.RootElement;
            BoundElement companion = companionDocument.RootElement;

            using OwnedDocument? policyDocument = documents.Policy.HasValue ? Parse(owned[10], token, expected.DeadlineUtc) : null;
            OwnedDocument? producerDocument = documents.ProducerProvenance.HasValue
                ? Parse(owned[documents.Policy.HasValue ? 11 : 10], token, expected.DeadlineUtc) : null;
            using (producerDocument)
            {
                validationStage = "host_intent";
                CheckHostIntent(intentDocument.RootElement, expected);
                validationStage = "capture_envelope";
                CheckCaptureEnvelope(captureDocument.RootElement, expected, companion, intentDocument.RootElement,
                    owned[1], token);
                validationStage = "snapshot_request";
                CheckSnapshotRequest(owned[2], expected, companion, captureDocument.RootElement,
                    intentDocument.RootElement, token);
                validationStage = "semantic_context";
                CheckSemanticContext(owned[3], expected, companion, token);
                validationStage = "optional_documents";
                CheckOptionalDocuments(policyDocument?.RootElement, producerDocument?.RootElement, expected);
                validationStage = "prepared_receipt";
                CheckPrepared(prepared, expected, owned[5].LongLength);
                validationStage = "prepared_binding";
                CheckBinding(binding, companion, expected, token);
                validationStage = "stage_receipt";
                CheckStage(stage, expected, owned[8].LongLength, owned[9].LongLength);
            }

            validationStage = "deadline_or_cancellation";
            token.ThrowIfCancellationRequested();
            if (expected.DeadlineUtc <= DateTimeOffset.UtcNow)
            {
                refusalCode = "expected_context_invalid_or_expired";
                return false;
            }
            validationStage = "candidate_constructed";
            candidate = new(expected.InvocationId, expected.AttemptId, expected.RequestSha256, expected.HostIntentSha256,
                expected.ProjectSha256, expected.SdkVersion, expected.CoreImageSha256, expected.CaptureManifestSha256,
                expected.SnapshotRequestSha256, expected.LocalSnapshotSha256, expected.ContextSha256,
                expected.CompanionSha256, expected.CompanionBytes, expected.VerifiedPolicySha256,
                expected.ProducerProvenanceSha256, expected.ProducerSourceSnapshotSha256, expected.SemanticSnapshotSha256,
                expected.ProfileId, expected.SelectedMethodDocumentationId, expected.SourcePath,
                expected.SourceSha256, expected.SourceBytes,
                expected.PreparedReceiptSha256, expected.PreparedBindingSha256, expected.StageReceiptSha256,
                expected.HwirSha256, expected.HwirBytes, expected.RtlSha256, expected.RtlBytes);
            return true;
        }
        catch (Exception error) when (error is JsonException or DecoderFallbackException or
            InvalidDataException or IOException or InvalidOperationException or FormatException or OverflowException or ArgumentException or KeyNotFoundException)
        {
            candidate = null;
            refusalCode = validationStage;
            return false;
        }
        catch (PackedCandidateRefusalException error)
        {
            candidate = null;
            refusalCode = error.Code;
            return false;
        }
    }

    private void CheckHostIntent(BoundElement intent,
        StudioPackedTransitionCandidateV1ExpectedContext expected)
    {
        Fields(intent, "id", "invocationId", "projectPin", "restorePin", "assetsPin", "selection", "build",
            "tools", "semanticContext", "policyPin", "producerProvenancePin", "appContainerSid",
            "packedTransitionCompanionPin", "root", "generation", "timeoutTicks", "stagedWorkspace", "retention");
        BoundElement project = intent.GetProperty("projectPin");
        Fields(project, "path", "sha256");
        BoundElement build = intent.GetProperty("build");
        Fields(build, "project", "msBuild", "probeFiles", "responseRoot", "generatedRoot", "captureDirectory",
            "targetFramework", "configuration", "runtimeIdentifier", "capturePrivateImportLog", "assetsFile", "lockFile");
        BoundElement buildProject = build.GetProperty("project");
        Fields(buildProject, "path", "sha256");
        Require(Text(buildProject, "path") == Text(project, "path") &&
            Pin(buildProject, "sha256") == Pin(project, "sha256"));
        BoundElement semantic = intent.GetProperty("semanticContext");
        Fields(semantic, "path", "sha256");
        BoundElement companion = intent.GetProperty("packedTransitionCompanionPin");
        Fields(companion, "path", "sha256");
        BoundElement tools = intent.GetProperty("tools");
        Fields(tools, "graphTool", "coreCli", "dependencies");
        BoundElement core = tools.GetProperty("coreCli");
        Fields(core, "path", "sha256");
        CheckOptionalHostPin(intent.GetProperty("restorePin"));
        CheckOptionalHostPin(intent.GetProperty("assetsPin"));
        CheckHostPin(tools.GetProperty("graphTool"));
        BoundElement dependencies = tools.GetProperty("dependencies");
        Require(dependencies.ValueKind == JsonValueKind.Array && dependencies.GetArrayLength() <= 4096);
        foreach (BoundElement dependency in dependencies.EnumerateArray()) CheckHostPin(dependency);

        BoundElement selection = intent.GetProperty("selection");
        Fields(selection, "dotnet", "compiler", "workingDirectory", "tempDirectory", "runtimeFiles", "arguments");
        CheckHostPin(selection.GetProperty("dotnet"));
        CheckHostPin(selection.GetProperty("compiler"));
        Require(selection.GetProperty("runtimeFiles").ValueKind == JsonValueKind.Array &&
            selection.GetProperty("runtimeFiles").GetArrayLength() <= 4096 &&
            selection.GetProperty("arguments").ValueKind == JsonValueKind.Array &&
            selection.GetProperty("arguments").GetArrayLength() <= 4096);
        foreach (BoundElement runtimeFile in selection.GetProperty("runtimeFiles").EnumerateArray()) CheckHostPin(runtimeFile);
        foreach (BoundElement argument in selection.GetProperty("arguments").EnumerateArray()) _ = Text(argument);

        CheckHostPin(build.GetProperty("project"));
        CheckHostPin(build.GetProperty("msBuild"));
        if (build.GetProperty("assetsFile").ValueKind != JsonValueKind.Null) CheckHostPin(build.GetProperty("assetsFile"));
        if (build.GetProperty("lockFile").ValueKind != JsonValueKind.Null) CheckHostPin(build.GetProperty("lockFile"));
        _ = Text(build, "targetFramework");
        _ = Text(build, "configuration");
        _ = build.GetProperty("capturePrivateImportLog").GetBoolean();
        Require(build.GetProperty("probeFiles").ValueKind == JsonValueKind.Array &&
            build.GetProperty("probeFiles").GetArrayLength() <= 4096);
        foreach (BoundElement probe in build.GetProperty("probeFiles").EnumerateArray()) CheckHostPin(probe);
        if (build.GetProperty("runtimeIdentifier").ValueKind != JsonValueKind.Null) _ = Text(build, "runtimeIdentifier");

        string intentRoot = Text(intent, "root");
        Require(Path.IsPathFullyQualified(expected.AttemptRoot) &&
            string.Equals(Path.GetFullPath(intentRoot), Path.GetFullPath(expected.AttemptRoot), PathComparison) &&
            Guid(intent, "id") == expected.AttemptId && Guid(intent, "invocationId") == expected.InvocationId &&
            Pin(intent.GetProperty("projectPin"), "sha256") == expected.ProjectSha256 &&
            Text(intent.GetProperty("projectPin"), "path") == expected.ProjectPath &&
            Text(intent.GetProperty("semanticContext"), "sha256") == expected.ContextSha256 &&
            Pin(intent.GetProperty("packedTransitionCompanionPin"), "sha256") == expected.CompanionSha256 &&
            Pin(intent.GetProperty("tools").GetProperty("coreCli"), "sha256") == expected.CoreImageSha256 &&
            intent.GetProperty("stagedWorkspace").ValueKind == JsonValueKind.Null &&
            intent.GetProperty("retention").ValueKind == JsonValueKind.Null &&
            Int64(intent, "generation") > 0 && Int64(intent, "timeoutTicks") > 0);
        _ = Text(intent, "appContainerSid");
        _ = Text(selection, "workingDirectory");
        _ = Text(selection, "tempDirectory");
        NullableHostPin(intent.GetProperty("policyPin"), expected.VerifiedPolicySha256);
        NullableHostPin(intent.GetProperty("producerProvenancePin"), expected.ProducerProvenanceSha256);
    }

    private void CheckHostPin(BoundElement pin)
    {
        Fields(pin, "path", "sha256");
        _ = Text(pin, "path");
        _ = Pin(pin, "sha256");
    }

    private void CheckOptionalHostPin(BoundElement pin)
    {
        if (pin.ValueKind == JsonValueKind.Null) return;
        CheckHostPin(pin);
    }

    private void NullableHostPin(BoundElement pin, string? expectedSha)
    {
        if (expectedSha is null)
        {
            Require(pin.ValueKind == JsonValueKind.Null);
            return;
        }
        Fields(pin, "path", "sha256");
        Require(Pin(pin, "sha256") == expectedSha && Text(pin, "path").Length <= 4096);
    }

    private void CheckCaptureEnvelope(BoundElement envelope,
        StudioPackedTransitionCandidateV1ExpectedContext expected, BoundElement companion, BoundElement intent,
        byte[] raw, CancellationToken token)
    {
        Fields(envelope, "schema", "generatorEvidence", "intentSha256", "projectPath", "projectSha256",
            "sdkVersion", "targetFramework", "configuration", "invocationId", "attemptId", "responseSha256",
            "responseBase64", "projectionSha256", "executionSha256", "binlogSha256", "inputs", "outputs");
        Require(Text(envelope, "schema") is "hardwarebridge/local-snapshot-input/v2" or "hardwarebridge/local-snapshot-input/v3" &&
            Pin(envelope, "intentSha256") == expected.HostIntentSha256 &&
            Guid(envelope, "invocationId") == expected.InvocationId && Guid(envelope, "attemptId") == expected.AttemptId &&
            Text(envelope, "projectPath") == expected.ProjectPath &&
            Pin(envelope, "projectSha256") == expected.ProjectSha256);
        foreach (string field in new[] { "responseSha256", "projectionSha256", "executionSha256", "binlogSha256" })
            _ = Pin(envelope, field);

        BoundElement generator = envelope.GetProperty("generatorEvidence");
        Fields(generator, "status", "analyzerCount", "receiptPath", "receiptSha256");
        Require(Text(generator, "status") is "NoAnalyzerInputs" or "ObservedEmpty" or "ObservedOutputs" &&
            Int64(generator, "analyzerCount") is >= 0 and <= 512);
        _ = Text(generator, "receiptPath");
        _ = Pin(generator, "receiptSha256");

        byte[] response = DecodeRootBase64(raw, "responseBase64", MaximumCaptureEnvelopeBytes,
            token, expected.DeadlineUtc);
        Require(response.Length is > 0 and <= MaximumCaptureEnvelopeBytes &&
            Hash(response) == Pin(envelope, "responseSha256"));

        BoundElement transition = companion.GetProperty("selection");
        string sourcePath = Text(transition, "sourcePath");
        Require(sourcePath == expected.SourcePath);
        BoundElement inputs = envelope.GetProperty("inputs");
        Require(inputs.ValueKind == JsonValueKind.Array && inputs.GetArrayLength() is > 0 and <= 512);
        int selectedSourceRows = 0;
        int analyzerRows = 0;
        HashSet<string> rows = new(StringComparer.Ordinal);
        foreach (BoundElement row in inputs.EnumerateArray())
        {
            Fields(row, "kind", "path", "physicalPath", "sha256", "bytes");
            string kind = Text(row, "kind");
            string path = Text(row, "path");
            string physicalPath = Text(row, "physicalPath");
            string sha = Pin(row, "sha256");
            long bytes = Int64(row, "bytes");
            Require(bytes > 0 && rows.Add(kind + "\0" + path));
            if (kind == "analyzer") analyzerRows++;
            if (kind == "source" && path == sourcePath)
            {
                selectedSourceRows++;
                string expectedPhysicalPath = Path.GetFullPath(Path.Combine(expected.AttemptRoot, "src", sourcePath));
                Require(sha == expected.SourceSha256 && bytes == expected.SourceBytes &&
                    string.Equals(Path.GetFullPath(physicalPath), expectedPhysicalPath, PathComparison));
            }
        }
        Require(selectedSourceRows == 1);

        BoundElement outputs = envelope.GetProperty("outputs");
        Require(outputs.ValueKind == JsonValueKind.Array && outputs.GetArrayLength() <= 4096);
        string receiptPath = Text(generator, "receiptPath");
        string captureDirectory = Text(intent.GetProperty("build"), "captureDirectory");
        Require(Path.IsPathFullyQualified(receiptPath) &&
            receiptPath.EndsWith(".receipt.json", StringComparison.Ordinal) &&
            Path.IsPathFullyQualified(captureDirectory) &&
            string.Equals(Path.GetDirectoryName(Path.GetFullPath(receiptPath)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(captureDirectory)), PathComparison));
        foreach (BoundElement row in outputs.EnumerateArray())
        {
            Fields(row, "path", "physicalPath", "sha256", "bytes");
            string path = Text(row, "path");
            string physical = Text(row, "physicalPath");
            string directory = receiptPath[..^".receipt.json".Length];
            Require(!Path.IsPathRooted(path) && !path.Split('/', '\\').Contains("..") &&
                Path.IsPathFullyQualified(physical) &&
                string.Equals(Path.Combine(directory, path), physical, PathComparison));
            _ = Pin(row, "sha256");
            Require(Int64(row, "bytes") is >= 0 and <= 16 * 1024 * 1024);
        }
        string generatorStatus = Text(generator, "status");
        int declaredAnalyzers = checked((int)Int64(generator, "analyzerCount"));
        Require(analyzerRows == declaredAnalyzers &&
            (generatorStatus switch
            {
                "NoAnalyzerInputs" => analyzerRows == 0 && outputs.GetArrayLength() == 0,
                "ObservedEmpty" => analyzerRows > 0 && outputs.GetArrayLength() == 0,
                "ObservedOutputs" => analyzerRows > 0 && outputs.GetArrayLength() > 0,
                _ => false
            }));
    }

    private void CheckOptionalDocuments(BoundElement? policy, BoundElement? producer,
        StudioPackedTransitionCandidateV1ExpectedContext expected)
    {
        Require((policy is null) == (expected.VerifiedPolicySha256 is null));
        if (policy is { } policyDocument)
            Require(policyDocument.ValueKind == JsonValueKind.Object);

        Require((producer is null) == (expected.ProducerProvenanceSha256 is null));
        if (producer is { } producerDocument)
        {
            Fields(producerDocument, "schema", "producerImageSha256", "producerSourceSnapshotSha256");
            Require(Text(producerDocument, "schema") == "hardwarebridge/local-producer-provenance/v1" &&
                Pin(producerDocument, "producerImageSha256") == expected.CoreImageSha256 &&
                Pin(producerDocument, "producerSourceSnapshotSha256") == expected.ProducerSourceSnapshotSha256);
        }
    }

    private void CheckSnapshotRequest(byte[] raw,
        StudioPackedTransitionCandidateV1ExpectedContext expected, BoundElement companion, BoundElement capture,
        BoundElement hostIntent, CancellationToken token)
    {
        CheckLive(token, expected.DeadlineUtc);
        var base64Slices = IndexBase64(raw, token, expected.DeadlineUtc);
        byte[] DecodeContent(string field, int rowIndex, long length)
        {
            CheckLive(token, expected.DeadlineUtc);
            // The producer emits unformatted Base64. Preserve the reader's acceptance
            // of the ASCII whitespace supported by Convert while bounding decoded output.
            Require(base64Slices.TryGetValue((field, rowIndex), out var slice));
            long expectedChars = ((length + 2) / 3) * 4;
            long significant = 0;
            int nextCheck = slice.Start;
            for (int position = slice.Start; position < slice.Start + slice.Length;)
            {
                if (position >= nextCheck) { CheckLive(token, expected.DeadlineUtc); nextCheck = position + 4096; }
                if (ReadBase64Char(raw, ref position) is not (' ' or '\t' or '\r' or '\n'))
                    Require(++significant <= expectedChars);
            }
            Require(significant == expectedChars);
            byte[] content = new byte[checked((int)length)];
            char[] chunk = new char[4096];
            int buffered = 0;
            int written = 0;
            bool padded = false;
            nextCheck = slice.Start;
            for (int position = slice.Start; position < slice.Start + slice.Length;)
            {
                if (position >= nextCheck) { CheckLive(token, expected.DeadlineUtc); nextCheck = position + 4096; }
                char ch = ReadBase64Char(raw, ref position);
                if (ch is ' ' or '\t' or '\r' or '\n') continue;
                Require(!padded);
                chunk[buffered++] = ch;
                if (buffered != chunk.Length) continue;
                padded = chunk.AsSpan().Contains('=');
                Require(Convert.TryFromBase64Chars(chunk, content.AsSpan(written), out int decoded));
                written += decoded;
                buffered = 0;
            }
            if (buffered != 0)
            {
                Require(Convert.TryFromBase64Chars(chunk.AsSpan(0, buffered), content.AsSpan(written), out int decoded));
                written += decoded;
            }
            CheckLive(token, expected.DeadlineUtc);
            Require(written == length);
            return content;
        }
        Require(Hash(raw, token, expected.DeadlineUtc) == expected.SnapshotRequestSha256);
        using OwnedDocument document = Parse(raw, token, expected.DeadlineUtc);
        BoundElement request = document.RootElement;
        bool v3 = Text(request, "schema") == "circuitweave.local-snapshot-request/v3";
        string[] fields = ["schema", "invocationId", "attemptId", "projectPath", "projectSha256", "sdkVersion",
            "targetFramework", "configuration", "responseSha256", "intentSha256", "projectionSha256",
            "binlogSha256", "executionSha256", "snapshotSha256", "symbolSha256", "symbol", "sources",
            "metadataReferences", "analyzers", "additionalFiles", "analyzerConfigs", "embeddedFiles",
            "generatedFiles", "generatorEvidence"];
        if (v3) fields = [.. fields, "sourceLink"];
        Fields(request, fields);
        Require(Guid(request, "invocationId") == expected.InvocationId &&
            Guid(request, "attemptId") == expected.AttemptId &&
            Text(request, "projectPath") == expected.ProjectPath &&
            Pin(request, "projectSha256") == expected.ProjectSha256 &&
            Pin(request, "intentSha256") == expected.HostIntentSha256 &&
            Pin(request, "snapshotSha256") == expected.LocalSnapshotSha256 &&
            Pin(request, "responseSha256") == Pin(capture, "responseSha256") &&
            Pin(request, "projectionSha256") == Pin(capture, "projectionSha256") &&
            Pin(request, "binlogSha256") == Pin(capture, "binlogSha256") &&
            Pin(request, "executionSha256") == Pin(capture, "executionSha256") &&
            Text(request, "sdkVersion") == Text(capture, "sdkVersion") &&
            Text(request, "sdkVersion") == expected.SdkVersion &&
            Text(request, "targetFramework") == Text(capture, "targetFramework") &&
            Text(request, "configuration") == Text(capture, "configuration") &&
            Text(request, "targetFramework") == Text(hostIntent.GetProperty("build"), "targetFramework") &&
            Text(request, "configuration") == Text(hostIntent.GetProperty("build"), "configuration") &&
            (v3 ? Text(capture, "schema") == "hardwarebridge/local-snapshot-input/v3" :
                Text(request, "schema") == "circuitweave.local-snapshot-request/v2" &&
                Text(capture, "schema") == "hardwarebridge/local-snapshot-input/v2"));
        BoundElement symbol = request.GetProperty("symbol");
        Fields(symbol, "repository", "commit", "assembly", "type", "member", "parameterTypes", "returnType",
            "sourcePath", "sourceSha256");
        Require(Text(symbol, "sourcePath") == Text(companion.GetProperty("selection"), "sourcePath") &&
            Pin(symbol, "sourceSha256") == expected.SourceSha256);
        _ = Text(symbol, "repository"); _ = Text(symbol, "commit"); _ = Text(symbol, "assembly");
        _ = Text(symbol, "type"); _ = Text(symbol, "member"); _ = Text(symbol, "returnType");
        BoundElement parameters = symbol.GetProperty("parameterTypes");
        Require(parameters.ValueKind == JsonValueKind.Array && parameters.GetArrayLength() <= 256);
        foreach (BoundElement parameter in parameters.EnumerateArray()) _ = Text(parameter);
        Require(Pin(request, "symbolSha256") == HashSymbol(raw, token, expected.DeadlineUtc));
        Dictionary<string, (long Bytes, string Sha)> capturedInputs = new(StringComparer.Ordinal);
        BoundElement captureInputs = capture.GetProperty("inputs");
        foreach (BoundElement input in captureInputs.EnumerateArray())
        {
            CheckLive(token, expected.DeadlineUtc);
            Require(capturedInputs.TryAdd(Text(input, "kind") + "\0" + Text(input, "path"),
                (Int64(input, "bytes"), Pin(input, "sha256"))));
        }
        if (v3)
        {
            var sourcesByPhysical = new Dictionary<string, (long Bytes, string Sha)>(StringComparer.OrdinalIgnoreCase);
            var embeddedByPhysical = new Dictionary<string, (long Bytes, string Sha)>(StringComparer.OrdinalIgnoreCase);
            int links = 0;
            string root = Path.GetDirectoryName(expected.ProjectPath) ?? throw new InvalidDataException("Project has no parent.");
            foreach (BoundElement input in captureInputs.EnumerateArray())
            {
                CheckLive(token, expected.DeadlineUtc);
                string kind = Text(input, "kind"), path = Text(input, "path"), physical = Text(input, "physicalPath");
                if (kind is not ("source" or "embeddedFile" or "sourceLink")) continue;
                Require(Path.IsPathFullyQualified(physical) && Path.GetFullPath(physical) == physical);
                string relative = Path.GetRelativePath(root, physical);
                Require(!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
                string logical = kind == "source" ? relative.Replace('\\', '/') : kind + "/" + Path.GetFileName(physical);
                Require(path == logical);
                var pin = (Int64(input, "bytes"), Pin(input, "sha256"));
                if (kind == "source") Require(sourcesByPhysical.TryAdd(physical, pin));
                if (kind == "embeddedFile") Require(embeddedByPhysical.TryAdd(physical, pin));
                if (kind == "sourceLink") links++;
            }
            foreach (BoundElement input in captureInputs.EnumerateArray())
            {
                CheckLive(token, expected.DeadlineUtc);
                string kind = Text(input, "kind"), physical = Text(input, "physicalPath");
                if (kind == "sourceLink") Require(!captureInputs.EnumerateArray().Any(other =>
                    Text(other, "kind") != "sourceLink" && string.Equals(Text(other, "physicalPath"), physical, StringComparison.OrdinalIgnoreCase)));
            }
            Require(links == 1);
            foreach (var embedded in embeddedByPhysical)
                Require(sourcesByPhysical.TryGetValue(embedded.Key, out var source) && source == embedded.Value);
            BoundElement link = request.GetProperty("sourceLink");
            Fields(link, "path", "bytes", "sha256", "base64");
            long length = Int64(link, "bytes");
            Require(length is > 0 and <= 64 * 1024 * 1024);
            byte[] content = DecodeContent("sourceLink", 0, length);
            string digest = Pin(link, "sha256");
            Require(content.LongLength == length && Hash(content, token, expected.DeadlineUtc) == digest &&
                capturedInputs.TryGetValue("sourceLink\0" + Text(link, "path"), out var captured) &&
                captured.Bytes == length && captured.Sha == digest);
        }
        BoundElement captureOutputs = capture.GetProperty("outputs");
        Dictionary<string, (long Bytes, string Sha)> capturedOutputs = new(StringComparer.Ordinal);
        foreach (BoundElement output in captureOutputs.EnumerateArray())
        {
            CheckLive(token, expected.DeadlineUtc);
            Require(capturedOutputs.TryAdd("generated/" + Text(output, "path").Replace('\\', '/'),
                (Int64(output, "bytes"), Pin(output, "sha256"))));
        }

        int selected = 0;
        var mappings = new (string Field, string Kind)[]
        {
            ("sources", "source"), ("metadataReferences", "metadataReference"), ("analyzers", "analyzer"),
            ("additionalFiles", "additionalFile"), ("analyzerConfigs", "analyzerConfig"),
            ("embeddedFiles", "embeddedFile"), ("generatedFiles", "generatedFile")
        };
        foreach ((string field, string kind) in mappings)
        {
            BoundElement rows = request.GetProperty(field);
            Require(rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength() <= 4096);
            HashSet<string> unique = new(StringComparer.Ordinal);
            int rowIndex = 0;
            foreach (BoundElement row in rows.EnumerateArray())
            {
                CheckLive(token, expected.DeadlineUtc);
                Fields(row, "path", "bytes", "sha256", "base64");
                string path = Text(row, "path");
                long bytes = Int64(row, "bytes");
                string sha = Pin(row, "sha256");
                Require(unique.Add(path) && bytes is >= 0 and <= 128 * 1024 * 1024);
                byte[] content = DecodeContent(field, rowIndex++, bytes);
                Require(content.LongLength == bytes && Hash(content, token, expected.DeadlineUtc) == sha);
                if (field == "sources" && path == Text(symbol, "sourcePath"))
                {
                    selected++;
                    Require(sha == expected.SourceSha256 && bytes == expected.SourceBytes);
                }
                if (kind == "generatedFile" || kind == "source" && capturedOutputs.ContainsKey(path))
                {
                    if (kind == "source") Require(!capturedInputs.ContainsKey("source\0" + path));
                    Require(capturedOutputs.TryGetValue(path, out var outputPin) && outputPin.Bytes == bytes && outputPin.Sha == sha);
                }
                else
                    Require(capturedInputs.TryGetValue(kind + "\0" + path, out var inputPin) && inputPin.Bytes == bytes && inputPin.Sha == sha);
            }
            int capturedCount = kind == "generatedFile"
                ? capturedOutputs.Count
                : capturedInputs.Keys.Count(key => key.StartsWith(kind + "\0", StringComparison.Ordinal)) +
                    (kind == "source" ? capturedOutputs.Count : 0);
            Require(rows.GetArrayLength() == capturedCount);
        }
        var expectedSourcePaths = captureInputs.EnumerateArray()
            .Where(input => Text(input, "kind") == "source")
            .Select(input => Text(input, "path"))
            .Concat(captureOutputs.EnumerateArray()
                .Select(output => "generated/" + Text(output, "path").Replace('\\', '/')));
        var expectedGeneratedPaths = captureOutputs.EnumerateArray()
            .Select(output => "generated/" + Text(output, "path").Replace('\\', '/'));
        Require(request.GetProperty("sources").EnumerateArray().Select(row => Text(row, "path"))
            .SequenceEqual(expectedSourcePaths, StringComparer.Ordinal) &&
            request.GetProperty("generatedFiles").EnumerateArray().Select(row => Text(row, "path"))
            .SequenceEqual(expectedGeneratedPaths, StringComparer.Ordinal));
        Require(selected == 1);
        BoundElement requestGenerator = request.GetProperty("generatorEvidence");
        BoundElement captureGenerator = capture.GetProperty("generatorEvidence");
        Fields(requestGenerator, "status", "analyzerCount", "receiptPath", "receiptSha256");
        Require(Text(requestGenerator, "status") == Text(captureGenerator, "status") &&
            Int64(requestGenerator, "analyzerCount") == Int64(captureGenerator, "analyzerCount") &&
            Text(requestGenerator, "receiptPath") == Text(captureGenerator, "receiptPath") &&
            Pin(requestGenerator, "receiptSha256") == Pin(captureGenerator, "receiptSha256"));
    }

    private Dictionary<(string Field, int Row), (int Start, int Length)> IndexBase64(
        byte[] raw, CancellationToken token, DateTimeOffset deadlineUtc)
    {
        var result = new Dictionary<(string, int), (int, int)>();
        Utf8JsonReader reader = new(raw, new JsonReaderOptions { MaxDepth = MaximumDepth });
        string? field = null;
        int row = -1;
        string[] fields = ["sources", "metadataReferences", "analyzers", "additionalFiles",
            "analyzerConfigs", "embeddedFiles", "generatedFiles", "sourceLink"];
        while (reader.Read())
        {
            CheckLive(token, deadlineUtc);
            if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1)
            {
                field = null;
                foreach (string name in fields)
                    if (reader.ValueTextEquals(name)) { field = name; break; }
                row = -1;
            }
            else if (field is not null && reader.TokenType == JsonTokenType.StartObject &&
                (reader.CurrentDepth == 2 && field != "sourceLink" || reader.CurrentDepth == 1 && field == "sourceLink"))
            {
                row++;
                Require(row < (field == "sourceLink" ? 1 : 4096));
            }
            else if (field is not null && row >= 0 && reader.TokenType == JsonTokenType.PropertyName &&
                reader.CurrentDepth == (field == "sourceLink" ? 2 : 3) && reader.ValueTextEquals("base64"))
            {
                Require(reader.Read() && reader.TokenType == JsonTokenType.String);
                int start = checked((int)reader.TokenStartIndex);
                int end = checked((int)reader.BytesConsumed);
                Require(result.TryAdd((field, row), (start + 1, end - start - 2)));
            }
        }
        return result;
    }

    private byte[] DecodeRootBase64(byte[] raw, string property, int maximumBytes,
        CancellationToken token, DateTimeOffset deadlineUtc, bool requireTrimmed = false)
    {
        Utf8JsonReader reader = new(raw, new JsonReaderOptions { MaxDepth = MaximumDepth });
        Require(reader.Read() && reader.TokenType == JsonTokenType.StartObject);
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            CheckLive(token, deadlineUtc);
            bool matches = reader.ValueTextEquals(property);
            Require(reader.Read());
            if (!matches) { reader.Skip(); continue; }
            Require(reader.TokenType == JsonTokenType.String);
            int start = checked((int)reader.TokenStartIndex) + 1;
            int end = checked((int)reader.BytesConsumed) - 1;
            long significant = 0;
            long characters = 0;
            bool lastWhitespace = false;
            int nextCheck = start;
            for (int position = start; position < end;)
            {
                if (position >= nextCheck) { CheckLive(token, deadlineUtc); nextCheck = position + 4096; }
                char ch = ReadBase64Char(raw, ref position);
                bool whitespace = ch is ' ' or '\t' or '\r' or '\n';
                if (requireTrimmed)
                {
                    Require(!whitespace || characters != 0);
                    Require(++characters <= (MaximumCompanionBytes * 4 / 3 + 8));
                }
                lastWhitespace = whitespace;
                if (!whitespace) Require(++significant <= ((long)maximumBytes + 2) / 3 * 4);
            }
            Require(!requireTrimmed || !lastWhitespace);
            Require(significant % 4 == 0);
            byte[] output = new byte[maximumBytes];
            char[] chunk = new char[4096];
            int buffered = 0, written = 0;
            bool padded = false;
            nextCheck = start;
            for (int position = start; position < end;)
            {
                if (position >= nextCheck) { CheckLive(token, deadlineUtc); nextCheck = position + 4096; }
                char ch = ReadBase64Char(raw, ref position);
                if (ch is ' ' or '\t' or '\r' or '\n') continue;
                Require(!padded);
                chunk[buffered++] = ch;
                if (buffered != chunk.Length) continue;
                padded = chunk.AsSpan().Contains('=');
                Require(Convert.TryFromBase64Chars(chunk, output.AsSpan(written), out int decoded));
                written += decoded;
                buffered = 0;
            }
            if (buffered != 0)
            {
                Require(Convert.TryFromBase64Chars(chunk.AsSpan(0, buffered), output.AsSpan(written), out int decoded));
                written += decoded;
            }
            CheckLive(token, deadlineUtc);
            return output.AsSpan(0, written).ToArray();
        }
        throw new InvalidDataException("Missing Base64 property.");
    }

    private char ReadBase64Char(byte[] raw, ref int position)
    {
        byte ch = raw[position++];
        if (ch != '\\')
        {
            Require(ch < 128);
            return (char)ch;
        }
        byte escape = raw[position++];
        if (escape == 'u')
        {
            int value = 0;
            for (int i = 0; i < 4; i++)
            {
                int digit = raw[position++];
                value = (value << 4) | (digit <= '9' ? digit - '0' : (digit | 32) - 'a' + 10);
            }
            Require(value < 128);
            return (char)value;
        }
        return escape switch
        {
            (byte)'/' => '/',
            (byte)'t' => '\t',
            (byte)'r' => '\r',
            (byte)'n' => '\n',
            _ => throw new InvalidDataException("Invalid snapshot input encoding.")
        };
    }

    private void CheckSemanticContext(byte[] raw,
        StudioPackedTransitionCandidateV1ExpectedContext expected, BoundElement companion, CancellationToken token)
    {
        Require(Hash(raw, token, expected.DeadlineUtc) == expected.ContextSha256);
        using OwnedDocument document = Parse(raw, token, expected.DeadlineUtc);
        BoundElement context = document.RootElement;
        Fields(context, "schemaVersion", "profileId", "configuration", "root", "intent", "target",
            "toolchain", "sourceIdentity", "companionSha256", "companionBytes");
        Require(Text(context, "schemaVersion") == "circuitweave.csharp-hls-semantic-context/v1" &&
            Text(context, "profileId") == expected.ProfileId &&
            Pin(context, "companionSha256") == expected.CompanionSha256 &&
            context.GetProperty("companionBytes").ValueKind == JsonValueKind.String);
        byte[] companionBytes = DecodeRootBase64(raw, "companionBytes", MaximumCompanionBytes,
            token, expected.DeadlineUtc, requireTrimmed: true);
        CheckLive(token, expected.DeadlineUtc);
        using OwnedDocument companionCopy = Parse(companionBytes, token, expected.DeadlineUtc);
        Require(companionBytes.LongLength == expected.CompanionBytes && Hash(companionBytes) == expected.CompanionSha256 &&
            BoundElement.DeepEquals(companionCopy.RootElement, companion));
        BoundElement root = context.GetProperty("root");
        Fields(root, "returnType", "genericArity", "parameterTypes", "metadataType", "member");
        _ = Text(root, "returnType"); _ = Int64(root, "genericArity"); _ = Text(root, "metadataType"); _ = Text(root, "member");
        BoundElement parameters = root.GetProperty("parameterTypes");
        Require(parameters.ValueKind == JsonValueKind.Array && parameters.GetArrayLength() <= 256);
        foreach (BoundElement parameter in parameters.EnumerateArray()) _ = Text(parameter);
        BoundElement intent = context.GetProperty("intent");
        Fields(intent, "resultWidth", "overflow", "latencyCycles", "signedness", "semanticId", "moduleName", "initiationInterval");
        Require(Text(intent, "semanticId") == Text(companion, "semanticId") &&
            Text(intent, "moduleName") == Text(companion, "moduleName") &&
            Int64(intent, "resultWidth") == Int64(companion.GetProperty("selection"), "packedWidth") &&
            Text(intent, "signedness") == "unsigned" && Text(intent, "overflow") == "wrap" &&
            Int64(intent, "latencyCycles") > 0 && Int64(intent, "initiationInterval") > 0);
        Require(context.GetProperty("target").ValueKind == JsonValueKind.Object &&
            context.GetProperty("toolchain").ValueKind == JsonValueKind.Object &&
            context.GetProperty("sourceIdentity").ValueKind == JsonValueKind.Object);
    }

    private void CheckPrepared(BoundElement receipt,
        StudioPackedTransitionCandidateV1ExpectedContext expected, long bindingBytes)
    {
        Fields(receipt, "schema", "status", "invocationId", "attemptId", "captureSha256", "contextSha256",
            "companionSha256", "verifiedPolicySha256", "requestSha256", "semanticSnapshotSha256", "profileId",
            "selectedMethodDocumentationId", "requestFile", "requestBytes", "compilation", "publication");
        Require(Text(receipt, "schema") == "circuitweave.local-packed-transition-prepared/v1" &&
            Text(receipt, "status") == "Prepared" &&
            Guid(receipt, "invocationId") == expected.InvocationId && Guid(receipt, "attemptId") == expected.AttemptId &&
            Pin(receipt, "captureSha256") == expected.CaptureManifestSha256 &&
            Pin(receipt, "contextSha256") == expected.ContextSha256 &&
            Pin(receipt, "companionSha256") == expected.CompanionSha256 &&
            NullablePin(receipt, "verifiedPolicySha256") == expected.VerifiedPolicySha256 &&
            Pin(receipt, "requestSha256") == expected.PreparedBindingSha256 &&
            Pin(receipt, "semanticSnapshotSha256") == expected.SemanticSnapshotSha256 &&
            Text(receipt, "profileId") == expected.ProfileId &&
            Text(receipt, "selectedMethodDocumentationId") == expected.SelectedMethodDocumentationId &&
            Text(receipt, "requestFile") == "packed-transition-prepared.json.request.json" &&
            Int64(receipt, "requestBytes") == bindingBytes &&
            Text(receipt, "compilation") == "NotRun" && Text(receipt, "publication") == "NotRun");
    }

    private void CheckBinding(BoundElement binding, BoundElement companion,
        StudioPackedTransitionCandidateV1ExpectedContext expected, CancellationToken token)
    {
        if (Text(companion, "schema") == "circuitweave.packed-transition/v2" &&
            companion.TryGetProperty("selection", out BoundElement selectionProbe) &&
            selectionProbe.ValueKind == JsonValueKind.Object &&
            selectionProbe.TryGetProperty("stateRefKind", out BoundElement refKind) &&
            refKind.ValueKind == JsonValueKind.String && refKind.ValueEquals("Ref"))
            throw new PackedCandidateRefusalException("packed_binding_state_ref_kind");
        if (Text(companion, "schema") == "circuitweave.packed-transition/v2" &&
            companion.TryGetProperty("registerControls", out BoundElement controlsProbe) &&
            controlsProbe.ValueKind == JsonValueKind.Object && controlsProbe.EnumerateObject().Any(property =>
                property.Value.ValueKind == JsonValueKind.Object && !property.Value.TryGetProperty("enablePort", out _)))
            throw new PackedCandidateRefusalException("packed_binding_register_enable_port_missing");

        Fields(binding, "schema", "status", "invocationId", "attemptId", "manifestSha256",
            "snapshotRequestSha256", "localSnapshotSha256", "contextSha256", "companionSha256",
            "verifiedPolicySha256", "semanticSnapshotSha256", "profileId", "selectedMethodDocumentationId", "transition");
        Require(Text(binding, "schema") == "circuitweave.local-packed-transition-binding/v1" &&
            Text(binding, "status") == "Bound" &&
            Guid(binding, "invocationId") == expected.InvocationId && Guid(binding, "attemptId") == expected.AttemptId &&
            Pin(binding, "manifestSha256") == expected.CaptureManifestSha256 &&
            Pin(binding, "snapshotRequestSha256") == expected.SnapshotRequestSha256 &&
            Pin(binding, "localSnapshotSha256") == expected.LocalSnapshotSha256 &&
            Pin(binding, "contextSha256") == expected.ContextSha256 &&
            Pin(binding, "companionSha256") == expected.CompanionSha256 &&
            NullablePin(binding, "verifiedPolicySha256") == expected.VerifiedPolicySha256 &&
            Pin(binding, "semanticSnapshotSha256") == expected.SemanticSnapshotSha256 &&
            Text(binding, "profileId") == expected.ProfileId &&
            Text(binding, "selectedMethodDocumentationId") == expected.SelectedMethodDocumentationId &&
            BoundElement.DeepEquals(binding.GetProperty("transition"), companion));

        string companionSchema = Text(companion, "schema");
        bool controlsSchema = companionSchema is "circuitweave.packed-transition/v2" or "circuitweave.packed-transition/v3";
        bool objectState = companionSchema == "circuitweave.packed-transition/v3";
        bool legacySchema = companionSchema == "circuitweave.packed-transition/v1";
        Require(controlsSchema || legacySchema);
        if (legacySchema)
            Fields(companion, "schema", "moduleName", "semanticId", "clockPort", "resetPort", "resetBits",
                "enablePort", "selection", "outputPorts");
        else if (objectState && companion.TryGetProperty("returnPort", out _))
            Fields(companion, "schema", "moduleName", "semanticId", "clockPort", "resetPort", "resetBits",
                "enablePort", "selection", "outputPorts", "registerControls", "returnPort");
        else
            Fields(companion, "schema", "moduleName", "semanticId", "clockPort", "resetPort", "resetBits",
                "enablePort", "selection", "outputPorts", "registerControls");
        foreach (string field in new[] { "moduleName", "clockPort", "resetPort", "enablePort" })
            Require(Identifier(Text(companion, field)));
        string semanticId = Text(companion, "semanticId");
        Require(semanticId.Length <= 128 && semanticId.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.'));
        if (legacySchema)
        {
            string resetBits = Text(companion, "resetBits");
            Require(resetBits.Length is > 0 and <= 64 && resetBits.All(bit => bit is '0' or '1'));
        }
        else Require(companion.GetProperty("resetBits").ValueKind == JsonValueKind.Null);
        BoundElement selection = companion.GetProperty("selection");
        if (objectState)
            Fields(selection, "assemblyName", "sourcePath", "sourceSha256", "methodDocumentationId",
                "stateOrdinal", "stateRefKind", "packedWidth", "fields", "receiverDomain");
        else
            Fields(selection, "assemblyName", "sourcePath", "sourceSha256", "methodDocumentationId",
                "stateOrdinal", "stateRefKind", "packedWidth", "fields");
        string sourcePath = Text(selection, "sourcePath");
        Require(!Path.IsPathRooted(sourcePath) &&
            sourcePath.Split('/', '\\').All(part => part.Length > 0 && part != "." && part != "..") &&
            Pin(selection, "sourceSha256") == expected.SourceSha256 &&
            Text(selection, "methodDocumentationId") == expected.SelectedMethodDocumentationId &&
            Int64(selection, "stateOrdinal") >= 0 && Int64(selection, "stateRefKind") == (objectState ? 0 : 1) &&
            Int64(selection, "packedWidth") is > 0 and <= 4096);
        if (objectState)
            Require(Text(selection, "receiverDomain") == "NonNullSelectedPaths");
        BoundElement fields = selection.GetProperty("fields");
        Require(fields.ValueKind == JsonValueKind.Array && fields.GetArrayLength() is > 0 and <= MaximumPorts);
        HashSet<string> fieldNames = new(StringComparer.Ordinal);
        long previousEnd = 0;
        foreach (BoundElement row in fields.EnumerateArray())
        {
            Fields(row, "fieldName", "leastSignificantBit", "width");
            string name = Text(row, "fieldName");
            long lsb = Int64(row, "leastSignificantBit"), width = Int64(row, "width");
            Require(fieldNames.Add(name) && lsb >= previousEnd && width is > 0 and <= 64 &&
                lsb <= Int64(selection, "packedWidth") - width);
            previousEnd = lsb + width;
        }
        BoundElement outputPorts = companion.GetProperty("outputPorts");
        CheckStringMap(outputPorts, token, expected.DeadlineUtc);
        HashSet<string> outputNames = new(StringComparer.Ordinal);
        foreach (BoundElement row in fields.EnumerateArray())
        {
            string fieldName = Text(row, "fieldName");
            Require(outputPorts.TryGetProperty(fieldName, out BoundElement port) &&
                Identifier(Text(port)) && outputNames.Add(Text(port)));
        }
        if (legacySchema)
        {
            string resetBits = Text(companion, "resetBits");
            Require(fields.EnumerateArray().All(row => Int64(row, "width") == resetBits.Length));
        }
        else
        {
            BoundElement controls = companion.GetProperty("registerControls");
            Require(controls.ValueKind == JsonValueKind.Object &&
                CountPropertiesAtMost(controls, fieldNames.Count, token, expected.DeadlineUtc) == fieldNames.Count);
            HashSet<string> enables = new(StringComparer.Ordinal) { Text(companion, "enablePort") };
            foreach (BoundProperty property in controls.EnumerateObject())
            {
                Require(fieldNames.Contains(property.Name));
                Fields(property.Value, "resetBits", "enablePort");
                string bits = Text(property.Value, "resetBits");
                Require(bits.Length is > 0 and <= 64 && bits.All(bit => bit is '0' or '1') &&
                    fields.EnumerateArray().Any(row => Text(row, "fieldName") == property.Name &&
                        Int64(row, "width") == bits.Length));
                if (property.Value.GetProperty("enablePort").ValueKind != JsonValueKind.Null)
                    Require(Identifier(Text(property.Value, "enablePort")) && enables.Add(Text(property.Value, "enablePort")));
            }
        }
        if (objectState && companion.TryGetProperty("returnPort", out BoundElement returnPort))
            Require(Identifier(Text(returnPort)));
    }

    private void CheckStage(BoundElement stage, StudioPackedTransitionCandidateV1ExpectedContext expected,
        long hwirBytes, long rtlBytes)
    {
        Fields(stage, "schema", "status", "invocationId", "attemptId", "manifestSha256",
            "snapshotRequestSha256", "localSnapshotSha256", "contextSha256", "companionSha256",
            "preparedReceiptSha256", "preparedBindingSha256", "verifiedPolicySha256", "semanticSnapshotSha256",
            "profileId", "selectedMethodDocumentationId", "compilerInvocationId", "outcome", "hwirSha256",
            "rtlSha256", "artifacts", "compilation", "admission", "publication");
        Require(Text(stage, "schema") == "circuitweave.local-packed-transition-stage/v1" &&
            Text(stage, "status") == "CandidateOnly" &&
            Guid(stage, "invocationId") == expected.InvocationId && Guid(stage, "attemptId") == expected.AttemptId &&
            Pin(stage, "manifestSha256") == expected.CaptureManifestSha256 &&
            Pin(stage, "snapshotRequestSha256") == expected.SnapshotRequestSha256 &&
            Pin(stage, "localSnapshotSha256") == expected.LocalSnapshotSha256 &&
            Pin(stage, "contextSha256") == expected.ContextSha256 &&
            Pin(stage, "companionSha256") == expected.CompanionSha256 &&
            Pin(stage, "preparedReceiptSha256") == expected.PreparedReceiptSha256 &&
            Pin(stage, "preparedBindingSha256") == expected.PreparedBindingSha256 &&
            NullablePin(stage, "verifiedPolicySha256") == expected.VerifiedPolicySha256 &&
            Pin(stage, "semanticSnapshotSha256") == expected.SemanticSnapshotSha256 &&
            Text(stage, "profileId") == expected.ProfileId &&
            Text(stage, "selectedMethodDocumentationId") == expected.SelectedMethodDocumentationId &&
            Guid(stage, "compilerInvocationId") != System.Guid.Empty &&
            Text(stage, "outcome") == "CandidateOnly" && Text(stage, "compilation") == "CandidateOnly" &&
            Text(stage, "admission") == "NotRun" && Text(stage, "publication") == "NotRun" &&
            Pin(stage, "hwirSha256") == expected.HwirSha256 && Pin(stage, "rtlSha256") == expected.RtlSha256);
        BoundElement artifacts = stage.GetProperty("artifacts");
        Fields(artifacts, "hwir", "rtl");
        Artifact(artifacts.GetProperty("hwir"), "packed-transition-stage.json.hwir.json",
            expected.HwirSha256, hwirBytes, expected.HwirBytes);
        Artifact(artifacts.GetProperty("rtl"), "packed-transition-stage.json.sv",
            expected.RtlSha256, rtlBytes, expected.RtlBytes);
    }

    private void Artifact(BoundElement artifact, string expectedName, string expectedSha,
        long actualBytes, long expectedBytes)
    {
        Fields(artifact, "path", "bytes", "sha256");
        Require(Text(artifact, "path") == expectedName && Int64(artifact, "bytes") == actualBytes &&
            actualBytes == expectedBytes && Pin(artifact, "sha256") == expectedSha);
    }

    private void CheckStringMap(BoundElement value, CancellationToken token, DateTimeOffset deadlineUtc)
    {
        Require(value.ValueKind == JsonValueKind.Object &&
            CountPropertiesAtMost(value, MaximumPorts, token, deadlineUtc) is > 0);
        foreach (BoundProperty property in value.EnumerateObject())
        {
            CheckLive(token, deadlineUtc);
            TextName(property.Name);
            _ = Text(value, property.Name);
        }
    }

    private int CountPropertiesAtMost(BoundElement value, int maximum,
        CancellationToken token, DateTimeOffset deadlineUtc)
    {
        int count = 0;
        foreach (BoundProperty _ in value.EnumerateObject())
        {
            CheckLive(token, deadlineUtc);
            Require(++count <= maximum);
        }
        return count;
    }

    private bool Identifier(string value) => value is { Length: > 0 and <= 128 } &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character == '_');

    private StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private bool ValidExpected(StudioPackedTransitionCandidateV1ExpectedContext value) =>
        Pin(value.RequestSha256) && Pin(value.HostIntentSha256) && value.RequestSha256 == value.HostIntentSha256 &&
        value.HostIntentBytes is > 1 and <= MaximumHostIntentBytes &&
        TextBound(value.AttemptRoot, 4096) && Path.IsPathFullyQualified(value.AttemptRoot) &&
        TextBound(value.SdkVersion, 64) &&
        TextBound(value.ProjectPath, 4096) && Path.IsPathFullyQualified(value.ProjectPath) &&
        Pin(value.ProjectSha256) && Pin(value.CoreImageSha256) &&
        Pin(value.CaptureManifestSha256) && value.CaptureManifestBytes is > 1 and <= MaximumCaptureEnvelopeBytes &&
        Pin(value.SnapshotRequestSha256) && value.SnapshotRequestBytes is > 1 and <= MaximumSnapshotRequestBytes &&
        Pin(value.LocalSnapshotSha256) && Pin(value.ContextSha256) && value.ContextBytes is > 1 and <= MaximumContextBytes &&
        Pin(value.CompanionSha256) &&
        value.CompanionBytes is > 1 and <= MaximumCompanionBytes &&
        ((value.VerifiedPolicySha256 is null && value.PolicyBytes is null) ||
            (Pin(value.VerifiedPolicySha256) && value.PolicyBytes is > 1 and <= MaximumPolicyBytes)) &&
        ((value.ProducerProvenanceSha256 is null && value.ProducerSourceSnapshotSha256 is null && value.ProducerProvenanceBytes is null) ||
            (Pin(value.ProducerProvenanceSha256) && Pin(value.ProducerSourceSnapshotSha256) &&
                value.ProducerProvenanceBytes is > 1 and <= MaximumProducerProvenanceBytes)) &&
        Pin(value.SemanticSnapshotSha256) && TextBound(value.SourcePath, 2048) && !Path.IsPathRooted(value.SourcePath) &&
        value.SourcePath.Split('/', '\\').All(part => part.Length > 0 && part != "." && part != "..") &&
        Pin(value.SourceSha256) && Pin(value.PreparedReceiptSha256) &&
        value.SourceBytes is > 0 and <= 128 * 1024 * 1024 &&
        value.PreparedReceiptBytes is > 0 and <= MaximumPreparedReceiptBytes &&
        Pin(value.PreparedBindingSha256) && value.PreparedBindingBytes is > 0 and <= MaximumBindingBytes &&
        Pin(value.StageReceiptSha256) && value.StageReceiptBytes is > 0 and <= MaximumStageReceiptBytes &&
        Pin(value.HwirSha256) &&
        Pin(value.RtlSha256) && value.HwirBytes is > 0 and <= MaximumHwirBytes &&
        value.RtlBytes is > 0 and <= MaximumRtlBytes && TextBound(value.ProfileId, 128) &&
        TextBound(value.SelectedMethodDocumentationId, 2048);

    private void CheckLive(CancellationToken token, DateTimeOffset deadlineUtc)
    {
        token.ThrowIfCancellationRequested();
        if (deadlineUtc <= DateTimeOffset.UtcNow)
            throw new PackedCandidateRefusalException("expected_context_invalid_or_expired");
    }

    // Navigation preserves the document owner. Only oversized string tokens need index entries.
    // A default or foreign element cannot be passed to Text without its registered owner.
    private sealed class OwnedDocument(JsonDocument document) : IDisposable
    {
        private readonly HashSet<JsonElement> oversized = new();
        private bool disposed;

        public BoundElement RootElement => new(this, document.RootElement);
        public void MarkOversized(JsonElement value) => oversized.Add(value);
        public bool AllowsText(JsonElement value)
        {
            if (disposed) throw new ObjectDisposedException(nameof(OwnedDocument));
            return !oversized.Contains(value);
        }
        public void Dispose()
        {
            disposed = true;
            oversized.Clear();
            document.Dispose();
        }
    }

    private readonly struct BoundElement
    {
        private readonly OwnedDocument? owner;
        private readonly JsonElement value;
        public BoundElement(OwnedDocument owner, JsonElement value)
        {
            this.owner = owner;
            this.value = value;
        }
        private OwnedDocument Owner => owner ?? throw new InvalidDataException("Unbound JSON element.");
        public JsonValueKind ValueKind => value.ValueKind;
        public BoundElement GetProperty(string name) => new(Owner, value.GetProperty(name));
        public bool TryGetProperty(string name, out BoundElement result)
        {
            if (value.TryGetProperty(name, out JsonElement child))
            {
                result = new(Owner, child);
                return true;
            }
            result = default;
            return false;
        }
        public bool GetBoolean() => value.GetBoolean();
        public bool ValueEquals(string text) => value.ValueEquals(text);
        public int GetArrayLength() => value.GetArrayLength();
        public bool TryGetInt64(out long result) => value.TryGetInt64(out result);
        public string? GetCheckedString()
        {
            if (!Owner.AllowsText(value)) throw new InvalidDataException("Oversized JSON string.");
            return value.GetString();
        }
        public IEnumerable<BoundElement> EnumerateArray()
        {
            foreach (JsonElement child in value.EnumerateArray()) yield return new(Owner, child);
        }
        public IEnumerable<BoundProperty> EnumerateObject()
        {
            foreach (JsonProperty property in value.EnumerateObject()) yield return new(Owner, property);
        }
        public static bool DeepEquals(BoundElement left, BoundElement right) =>
            JsonElement.DeepEquals(left.value, right.value);
    }

    private readonly struct BoundProperty(OwnedDocument owner, JsonProperty property)
    {
        public string Name => property.Name;
        public bool NameEquals(string name) => property.NameEquals(name);
        public BoundElement Value => new(owner, property.Value);
    }

    private OwnedDocument Parse(byte[] bytes, CancellationToken token, DateTimeOffset deadlineUtc)
    {
        Require(bytes.Length >= 2 && bytes[0] == (byte)'{' && bytes[^1] == (byte)'}');
        CheckLive(token, deadlineUtc);
        Decoder decoder = StrictUtf8.GetDecoder();
        Span<char> scratch = stackalloc char[4096];
        for (int offset = 0; offset < bytes.Length;)
        {
            CheckLive(token, deadlineUtc);
            int count = Math.Min(16384, bytes.Length - offset);
            decoder.Convert(bytes.AsSpan(offset, count), scratch, offset + count == bytes.Length,
                out int consumed, out _, out _);
            offset += consumed;
        }
        CheckLive(token, deadlineUtc);
        JsonDocument document = JsonDocument.Parse(bytes,
            new JsonDocumentOptions { MaxDepth = MaximumDepth, AllowDuplicateProperties = false });
        OwnedDocument owned = new(document);
        try
        {
            CheckLive(token, deadlineUtc);
            Utf8JsonReader reader = new(bytes, new JsonReaderOptions { MaxDepth = MaximumDepth });
            Require(reader.Read());
            IndexValue(document.RootElement, owned, ref reader, token, deadlineUtc);
            return owned;
        }
        catch
        {
            owned.Dispose();
            throw;
        }
    }

    private void IndexValue(JsonElement value, OwnedDocument owner, ref Utf8JsonReader reader,
        CancellationToken token, DateTimeOffset deadlineUtc)
    {
        CheckLive(token, deadlineUtc);
        if (reader.TokenType == JsonTokenType.String)
        {
            if (reader.ValueSpan.Length > 24576) owner.MarkOversized(value);
            return;
        }
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            foreach (JsonProperty property in value.EnumerateObject())
            {
                Require(reader.Read() && reader.TokenType == JsonTokenType.PropertyName);
                // BoundProperty.Name materializes the decoded name. Reject oversized
                // raw property tokens before that allocation. The schema's 256 UTF-16
                // name bound permits up to 1536 bytes including JSON escapes.
                Require(reader.ValueSpan.Length <= 1536);
                Require(reader.Read());
                IndexValue(property.Value, owner, ref reader, token, deadlineUtc);
            }
            Require(reader.Read() && reader.TokenType == JsonTokenType.EndObject);
        }
        else if (reader.TokenType == JsonTokenType.StartArray)
        {
            foreach (JsonElement item in value.EnumerateArray())
            {
                Require(reader.Read());
                IndexValue(item, owner, ref reader, token, deadlineUtc);
            }
            Require(reader.Read() && reader.TokenType == JsonTokenType.EndArray);
        }
    }

    private byte[] CopyOwned(ReadOnlyMemory<byte> source, CancellationToken token, DateTimeOffset deadlineUtc)
    {
        CheckLive(token, deadlineUtc);
        byte[] copy = new byte[source.Length];
        const int chunkSize = 64 * 1024;
        for (int offset = 0; offset < source.Length;)
        {
            CheckLive(token, deadlineUtc);
            int count = Math.Min(chunkSize, source.Length - offset);
            source.Span.Slice(offset, count).CopyTo(copy.AsSpan(offset, count));
            offset += count;
        }
        return copy;
    }

    private string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private string Hash(byte[] bytes, CancellationToken token, DateTimeOffset deadlineUtc)
        => HashRange(bytes, 0, bytes.Length, token, deadlineUtc);

    private string HashRange(byte[] bytes, int start, int length, CancellationToken token, DateTimeOffset deadlineUtc)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        const int chunkSize = 64 * 1024;
        for (int offset = 0; offset < length;)
        {
            CheckLive(token, deadlineUtc);
            int count = Math.Min(chunkSize, length - offset);
            hash.AppendData(bytes, start + offset, count);
            offset += count;
        }
        CheckLive(token, deadlineUtc);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private string HashSymbol(byte[] raw, CancellationToken token, DateTimeOffset deadlineUtc)
    {
        Utf8JsonReader reader = new(raw, new JsonReaderOptions { MaxDepth = MaximumDepth });
        Require(reader.Read() && reader.TokenType == JsonTokenType.StartObject);
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            CheckLive(token, deadlineUtc);
            bool symbol = reader.ValueTextEquals("symbol"u8);
            Require(reader.Read());
            int start = checked((int)reader.TokenStartIndex);
            if (symbol) Require(reader.TokenType == JsonTokenType.StartObject);
            reader.Skip();
            if (symbol)
                return HashRange(raw, start, checked((int)reader.BytesConsumed) - start, token, deadlineUtc);
        }
        throw new InvalidDataException("Missing snapshot symbol.");
    }
    private bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private string Pin(BoundElement value, string key)
    {
        string pin = Text(value, key);
        Require(Pin(pin));
        return pin;
    }

    private string? NullablePin(BoundElement value, string key) =>
        value.GetProperty(key).ValueKind == JsonValueKind.Null ? null : Pin(value, key);

    private Guid Guid(BoundElement value, string key)
    {
        string text = Text(value, key);
        Require(System.Guid.TryParseExact(text, "D", out System.Guid parsed) && parsed != System.Guid.Empty);
        return parsed;
    }

    private long Int64(BoundElement value, string key)
    {
        Require(value.GetProperty(key).TryGetInt64(out long result));
        return result;
    }

    private string Text(BoundElement value, string key) => Text(value.GetProperty(key));
    private string Text(BoundElement value)
    {
        Require(value.ValueKind == JsonValueKind.String);
        string? text = value.GetCheckedString();
        Require(TextBound(text, 4096));
        return text!;
    }

    private void TextName(string name) => Require(TextBound(name, 256));
    private bool TextBound(string? value, int maximum) => value is { Length: > 0 } && value.Length <= maximum &&
        value.Trim() == value && !value.Any(char.IsControl);

    private void Fields(BoundElement element, params string[] names)
    {
        Require(element.ValueKind == JsonValueKind.Object);
        bool[] seen = new bool[names.Length];
        int count = 0;
        foreach (BoundProperty property in element.EnumerateObject())
        {
            int index = 0;
            while (index < names.Length && !property.NameEquals(names[index])) index++;
            Require(index < names.Length && !seen[index]);
            seen[index] = true;
            count++;
        }
        Require(count == names.Length);
    }

    private void Require(bool condition)
    {
        if (!condition) throw new InvalidDataException("Packed CandidateOnly receipt or Host pins do not match.");
    }

    }

    private sealed class PackedCandidateRefusalException(string code) : Exception
    {
        public string Code { get; } = code;
    }
}
