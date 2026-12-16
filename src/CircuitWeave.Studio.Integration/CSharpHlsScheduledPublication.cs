using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

// Only an approved run supplies these pins. The result reader alone cannot
// establish membership of an artifact in the workspace about to be committed.
public sealed class CSharpHlsScheduledPublication
{
    private readonly StudioCSharpHlsTransitionExpectedV1 expected;
    private readonly string rootId;
    private readonly byte[] stdout;
    private readonly string manifest;
    private readonly string requestToolchain;
    private readonly Dictionary<string,int> additionalPorts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int[] Inputs, int Output)> rootInterfaces = new(StringComparer.Ordinal);
    private readonly int primaryWidth;

    public CSharpHlsScheduledPublication(ReadOnlyMemory<byte> request, string requestSha256,
        string captureSha256, string imageSha256, string sourceSha256, ReadOnlyMemory<byte> schedule,
        string scheduleSha256, bool emitRtl, int exitCode, ReadOnlyMemory<byte> response,
        string stdoutSha256, string manifestSha256)
    {
        if (exitCode != 0 || response.Length is < 1 or > CSharpHlsTransitionResultReader.MaximumStdoutBytes ||
            schedule.Length is < 1 or > 1024 * 1024 ||
            request.Length is < 1 or > StudioCSharpHlsRequestCaptureScope.MaximumRequestBytes)
            throw new InvalidDataException("Invalid scheduled run or byte bounds.");
        stdout = response.ToArray();
        if (!Same(Convert.ToHexString(SHA256.HashData(stdout)), stdoutSha256))
            throw new InvalidDataException("Scheduled stdout differs from the host capture.");
        manifest = manifestSha256;
        using var document = JsonDocument.Parse(request, new JsonDocumentOptions { MaxDepth = 32 });
        var input = document.RootElement;
        requestToolchain = input.GetProperty("toolchain").GetRawText();
        if (!Same(input.GetProperty("captureSha256").GetString(), captureSha256))
            throw new InvalidDataException("Scheduled request is not bound to the selected capture.");
        var companion = input.GetProperty("companion");
        string companionPin = companion.GetProperty("sha256").GetString()!;
        if (companion.GetProperty("base64").GetString() is not { Length: > 0 and <= 1_400_000 } encoded)
            throw new InvalidDataException("Invalid scheduled companion size.");
        using var payload = JsonDocument.Parse(Convert.FromBase64String(encoded), new JsonDocumentOptions { MaxDepth = 16 });
        string snapshot = payload.RootElement.GetProperty("snapshotSha256").GetString()!;
        string pin = requestSha256.ToLowerInvariant();
        var envelope = CSharpHlsRequestEnvelopeReader.Read(request,
            new(StudioCSharpHlsCaptureRequestForm.Scalar, pin, companionPin, snapshot));
        rootId = envelope.SelectedRootId ?? throw new InvalidDataException("Scheduled root is not uniquely bound.");
        var roots = payload.RootElement.GetProperty("roots").EnumerateArray()
            .ToDictionary(r => r.GetProperty("rootId").GetString()!, StringComparer.Ordinal);
        var primary = roots[rootId];
        rootInterfaces.Add(rootId, RootInterface(primary));
        primaryWidth = primary.GetProperty("resultWidth").GetInt32();
        byte[] frozen = schedule.ToArray();
        using var retained = JsonDocument.Parse(frozen, new JsonDocumentOptions { MaxDepth = 12, AllowDuplicateProperties = false });
        if (retained.RootElement.TryGetProperty("additionalResults", out var results))
        {
            var selected = new HashSet<string>(StringComparer.Ordinal) { rootId };
            if (results.GetArrayLength() is < 1 or > 15) throw new InvalidDataException("Invalid result count.");
            foreach (var row in results.EnumerateArray())
            {
                string id = row.GetProperty("rootId").GetString() ?? throw new InvalidDataException("Missing root.");
                if (!selected.Add(id) || !roots.TryGetValue(id, out var companionRoot) ||
                    row.GetProperty("resetBits").GetString()?.Length != companionRoot.GetProperty("resultWidth").GetInt32() ||
                    row.GetProperty("outputPort").GetString() is not { Length: > 0 } port ||
                    !additionalPorts.TryAdd(port, companionRoot.GetProperty("resultWidth").GetInt32()))
                    throw new InvalidDataException("Additional scheduled result contradicts the captured companion set.");
                rootInterfaces.Add(id, RootInterface(companionRoot));
            }
        }
        expected = new(StudioCSharpHlsTransitionProfile.Scheduled, pin, snapshot, companionPin,
            imageSha256.ToLowerInvariant(), sourceSha256.ToLowerInvariant(), captureSha256.ToLowerInvariant(),
            null, null, emitRtl)
        {
            RetainedSchedule = frozen, ScheduleSha256 = scheduleSha256.ToLowerInvariant()
        };
    }

    public StudioWorkspaceSession Bind(StudioWorkspaceSession session)
    {
        var catalog = session.DesignCatalog ?? CompiledDesignCatalog.Project(session);
        if (session.SourceInventory is null || session.CapturedSourceTexts is not { Count: > 0 } ||
            catalog is null || !Same(session.ProjectManifestSha256, manifest) ||
            !Same(catalog.ManifestSha256, manifest) || catalog.DesignIndexArtifact is not { } index ||
            catalog.Designs is not [var design] || design.RootId != rootId || design.Key != catalog.DefaultDesign ||
            !Same(catalog.CoreSnapshotSha256, expected.CoreSnapshotSha256) ||
            !Same(catalog.CompanionSha256, expected.CompanionSha256))
            throw new InvalidDataException("Scheduled manifest, index or root differs from the approved run.");

        StudioArtifactInspection Find(string id, StudioArtifactKind kind)
        {
            var matches = session.Artifacts.Where(a => a.Artifact.Id == id && a.Artifact.Kind == kind).Take(2).ToArray();
            return matches is [var match] ? match : throw new InvalidDataException("Missing or ambiguous artifact " + id);
        }
        var provenance = Find("transition-provenance", StudioArtifactKind.CandidateRunProvenance);
        var bytes = CSharpHlsVerifiedPublicationArtifact.Read(session, provenance,
            CSharpHlsTransitionResultReader.MaximumProvenanceBytes, provenance.ActualSha256!);
        byte[] transitionStdout = IsCompilationResultV1(stdout)
            ? ValidateCompilationResultV1(session, catalog, stdout, provenance)
            : stdout;
        var result = CSharpHlsTransitionResultReader.Read(0, transitionStdout, bytes, expected);
        if (result.PublicationStatus != StudioCSharpHlsTransitionPublicationStatus.CandidateOnly ||
            result.EvidenceStatus != StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched ||
            design.Hwir?.ArtifactId != "transition-design" || !Same(design.Hwir.RawSha256, result.HwirSha256) ||
            design.Rtl?.ArtifactId != (expected.ManagedRtlRequested ? "transition-rtl" : null) ||
            !string.Equals(design.Rtl?.RawSha256, result.RtlSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Scheduled publication is blocked or contradicts the indexed artifacts.");
        string prefix = "snapshots/" + result.StudioSnapshotSha256 + "/";
        if (!provenance.Artifact.RelativePath.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidDataException("Scheduled provenance belongs to another snapshot.");
        byte[] Read(string id, StudioArtifactKind kind, string sha, int limit)
        {
            var row = Find(id, kind);
            if (!row.Artifact.RelativePath.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException("Scheduled artifact belongs to another snapshot.");
            return CSharpHlsVerifiedPublicationArtifact.Read(session, row, limit, sha);
        }
        Read("retained-schedule", StudioArtifactKind.CandidateRunProvenance, expected.ScheduleSha256!, 1024 * 1024);
        var hardware = Read("transition-design", StudioArtifactKind.HardwareIr, result.HwirSha256, 32 * 1024 * 1024);
        if (IsCompilationResultV1(stdout))
            ValidateScheduledArchitecture(stdout, hardware);
        if (additionalPorts.Count != 0)
        {
            using var hwir = JsonDocument.Parse(hardware, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var modules = hwir.RootElement.GetProperty("modules");
            if (modules.GetArrayLength() != 1) throw new InvalidDataException("Expected one scheduled module.");
            var outputs = modules[0].GetProperty("ports").EnumerateArray()
                .Where(p => p.GetProperty("direction").GetString() == "Output")
                .ToDictionary(p => p.GetProperty("name").GetString()!,
                    p => p.GetProperty("type").GetProperty("width").GetInt32(), StringComparer.Ordinal);
            if (!outputs.Remove("out_valid", out int validWidth) || validWidth != 1 ||
                additionalPorts.Any(p => !outputs.Remove(p.Key, out int width) || width != p.Value) ||
                outputs.Count != 1 || outputs.Values.Single() != primaryWidth)
                throw new InvalidDataException("Scheduled HWIR output ports differ from the approved result bindings.");
        }
        if (result.RtlSha256 is { } rtl)
            Read("transition-rtl", StudioArtifactKind.SystemVerilog, rtl, 32 * 1024 * 1024);
        using var indexBytes = JsonDocument.Parse(Read(index.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
            index.RawSha256!, 1024 * 1024));
        if (!Same(indexBytes.RootElement.GetProperty("roots")[0].GetProperty("validatorDigest").GetString(),
                result.ValidatorDigest))
            throw new InvalidDataException("Schedule validator digest differs from the design index.");
        var bound = session with { ScheduledCandidate = result, DesignCatalog = null };
        return bound with { DesignCatalog = CompiledDesignCatalog.Project(bound) };
    }

    private static bool Same(string? left, string? right) => left is { Length: 64 } &&
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static int ParameterWidth(string type) => type switch
    {
        "bool" or "System.Boolean" => 1,
        "byte" or "sbyte" or "System.Byte" or "System.SByte" => 8,
        "short" or "ushort" or "System.Int16" or "System.UInt16" => 16,
        "int" or "uint" or "System.Int32" or "System.UInt32" => 32,
        "long" or "ulong" or "System.Int64" or "System.UInt64" => 64,
        _ => 0
    };

    private static (int[] Inputs, int Output) RootInterface(JsonElement root)
    {
        int[] inputs = root.GetProperty("parameterTypes").EnumerateArray()
            .Select(parameter => ParameterWidth(parameter.GetString() ?? "")).ToArray();
        if (inputs.Any(width => width == 0))
            throw new InvalidDataException("Scheduled root has an unsupported scalar formal type.");
        return (inputs, root.GetProperty("resultWidth").GetInt32());
    }

    private void ValidateScheduledArchitecture(byte[] response, byte[] hardware)
    {
        using JsonDocument result = JsonDocument.Parse(response, new JsonDocumentOptions { MaxDepth = 32 });
        using JsonDocument hwir = JsonDocument.Parse(hardware, new JsonDocumentOptions { MaxDepth = 32 });
        if (!result.RootElement.TryGetProperty("scheduledArchitecture", out JsonElement architecture) ||
            architecture.ValueKind != JsonValueKind.Object || !architecture.TryGetProperty("roots", out JsonElement rootRows) ||
            rootRows.ValueKind != JsonValueKind.Array || rootRows.GetArrayLength() != rootInterfaces.Count ||
            hwir.RootElement.GetProperty("modules").GetArrayLength() != 1)
            throw new InvalidDataException("Scheduled architecture root bindings are missing or incomplete.");
        JsonElement module = hwir.RootElement.GetProperty("modules")[0];
        var inputPorts = module.GetProperty("ports").EnumerateArray()
            .Where(port => port.GetProperty("direction").GetString() == "Input")
            .ToDictionary(port => port.GetProperty("name").GetString()!,
                port => port.GetProperty("type").GetProperty("width").GetInt32(), StringComparer.Ordinal);
        var outputPorts = module.GetProperty("ports").EnumerateArray()
            .Where(port => port.GetProperty("direction").GetString() == "Output")
            .ToDictionary(port => port.GetProperty("name").GetString()!,
                port => port.GetProperty("type").GetProperty("width").GetInt32(), StringComparer.Ordinal);
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonElement row in rootRows.EnumerateArray())
        {
            string id = row.GetProperty("rootId").GetString() ?? "";
            if (!rootInterfaces.TryGetValue(id, out var expectedRoot) || !seen.Add(id) ||
                !row.TryGetProperty("inputs", out JsonElement inputs) || inputs.ValueKind != JsonValueKind.Array ||
                inputs.GetArrayLength() != expectedRoot.Inputs.Length ||
                !row.TryGetProperty("output", out JsonElement output) || output.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Scheduled architecture root interface differs from the approved companion.");
            foreach (var (input, ordinal) in inputs.EnumerateArray().Select((value, index) => (value, index)))
            {
                string name = input.GetProperty("name").GetString() ?? "";
                int width = input.GetProperty("type").GetProperty("width").GetInt32();
                if (width != expectedRoot.Inputs[ordinal] || !inputPorts.TryGetValue(name, out int actualWidth) || actualWidth != width)
                    throw new InvalidDataException("Scheduled root input binding differs from its ordered formal type or HWIR port.");
            }
            string outputName = output.GetProperty("name").GetString() ?? "";
            int outputWidth = output.GetProperty("type").GetProperty("width").GetInt32();
            if (outputWidth != expectedRoot.Output || !outputPorts.TryGetValue(outputName, out int actualOutputWidth) ||
                actualOutputWidth != outputWidth || additionalPorts.TryGetValue(outputName, out int expectedWidth) && expectedWidth != outputWidth)
                throw new InvalidDataException("Scheduled root output binding differs from its companion or HWIR port.");
        }
        if (!seen.SetEquals(rootInterfaces.Keys))
            throw new InvalidDataException("Scheduled architecture omits a root from the approved schedule.");
    }

    private static bool IsCompilationResultV1(byte[] response)
    {
        using JsonDocument document = JsonDocument.Parse(response, new JsonDocumentOptions { MaxDepth = 32 });
        return document.RootElement.ValueKind == JsonValueKind.Object &&
            document.RootElement.TryGetProperty("schema", out JsonElement schema) &&
            schema.ValueKind == JsonValueKind.String &&
            schema.GetString() == "circuitweave.csharp-hls-compilation-result/v1";
    }

    private byte[] ValidateCompilationResultV1(StudioWorkspaceSession session,
        CompiledDesignCatalog catalog, byte[] response, StudioArtifactInspection provenance)
    {
        using JsonDocument document = JsonDocument.Parse(response, new JsonDocumentOptions
        {
            MaxDepth = 32, AllowDuplicateProperties = false
        });
        JsonElement root = document.RootElement;
        static string? Text(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement field) &&
            field.ValueKind == JsonValueKind.String ? field.GetString() : null;
        if (root.ValueKind != JsonValueKind.Object || Text(root, "status") != "CandidateOnly" ||
            Text(root, "code") != "CWHLS0000" || Text(root, "profileId") != "hwp-clocked-fixed-pipeline-v1" ||
            Text(root, "policy") != "NotEstablished" || Text(root, "verification") != "NotRun" ||
            !root.TryGetProperty("independentlyVerified", out JsonElement verified) || verified.ValueKind != JsonValueKind.False ||
            !Same(Text(root, "requestSha256"), expected.RequestSha256) ||
            !Same(Text(root, "snapshotSha256"), expected.CoreSnapshotSha256) ||
            !Digest(Text(root, "studioSnapshot")) ||
            !Same(Text(root, "manifestSha256"), manifest) ||
            !Same(Text(root, "producerImageSha256"), expected.ProducerImageSha256) ||
            !Same(Text(root, "producerSourceSnapshotSha256"), expected.ProducerSourceSnapshotSha256) ||
            !Same(Text(root, "scheduleSha256"), expected.ScheduleSha256) ||
            Text(root, "publicationStatus") != "CandidateOnly" ||
            !root.TryGetProperty("toolchain", out JsonElement toolchain) || toolchain.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("producerReceipt", out JsonElement receipt) || receipt.ValueKind != JsonValueKind.Null ||
            !root.TryGetProperty("publicationEvidence", out JsonElement evidence) || evidence.ValueKind != JsonValueKind.Null ||
            !root.TryGetProperty("atomicReceipt", out JsonElement atomic) || atomic.ValueKind != JsonValueKind.Null ||
            !root.TryGetProperty("artifacts", out JsonElement artifacts) || artifacts.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Managed scheduled CompilationResult/v1 does not match the approved run.");
        using (JsonDocument approvedToolchain = JsonDocument.Parse(requestToolchain))
            if (!JsonElement.DeepEquals(toolchain, approvedToolchain.RootElement))
                throw new InvalidDataException("Managed scheduled CompilationResult/v1 toolchain differs from the approved request.");
        HashSet<string> ids = new(StringComparer.Ordinal);
        HashSet<string> paths = new(StringComparer.Ordinal);
        string? provenanceSha = null;
        string? rtlSha = null;
        string? constraintsSha = Text(root, "constraintsSha256");
        foreach (JsonElement artifact in artifacts.EnumerateArray())
        {
            string id = artifact.GetProperty("id").GetString() ?? "";
            string path = artifact.GetProperty("relativePath").GetString() ?? "";
            string sha = artifact.GetProperty("sha256").GetString() ?? "";
            if (id.Length is < 1 or > 128 || !ids.Add(id) || path.Length is < 1 or > 1024 ||
                path.StartsWith('/') || !path.StartsWith("snapshots/", StringComparison.Ordinal) ||
                path.Contains("..", StringComparison.Ordinal) || !paths.Add(path) ||
                sha.Length != 64 || !sha.All(Uri.IsHexDigit) ||
                !artifact.GetProperty("byteLength").TryGetInt64(out long size) || size < 1)
                throw new InvalidDataException("Managed scheduled result artifact inventory is malformed.");
            var matches = session.Artifacts.Where(row => row.Artifact.Id == id &&
                row.Artifact.RelativePath == path && Same(row.Artifact.Sha256, sha) &&
                row.Artifact.ByteLength == size && row.Artifact.Kind.ToString() == artifact.GetProperty("kind").GetString()).Take(2).ToArray();
            if (matches.Length != 1 || !Same(matches[0].ActualSha256, sha))
                throw new InvalidDataException("Managed scheduled result artifact is not present byte-for-byte in the loaded publication.");
            if (id == "transition-provenance") provenanceSha = sha;
            if (id == "transition-rtl") rtlSha = sha;
        }
        if (provenanceSha is null || !Same(provenanceSha, provenance.ActualSha256) ||
            !ids.Contains("transition-design") || !ids.Contains("retained-schedule") ||
            ids.Count != catalog.PublicationArtifacts.Count ||
            constraintsSha is not null && (!ids.Contains("schedule-constraints") ||
                artifacts.EnumerateArray().Single(row => row.GetProperty("id").GetString() == "schedule-constraints")
                    .GetProperty("sha256").GetString() != constraintsSha) ||
            expected.ManagedRtlRequested != (rtlSha is not null))
            throw new InvalidDataException("Managed scheduled result inventory omits or contradicts required artifacts.");
        JsonElement[] selectedRoots = root.GetProperty("roots").EnumerateArray()
            .Where(row => row.GetProperty("rootId").GetString() == rootId).Take(2).ToArray();
        string? designSha = ArtifactSha(artifacts, "transition-design");
        if (selectedRoots.Length != 1 ||
            selectedRoots[0].GetProperty("designArtifactId").GetString() != "transition-design" ||
            !Same(selectedRoots[0].GetProperty("designArtifactSha256").GetString(), designSha) ||
            expected.ManagedRtlRequested &&
                (selectedRoots[0].GetProperty("rtlArtifactId").GetString() != "transition-rtl" ||
                 !Same(selectedRoots[0].GetProperty("rtlArtifactSha256").GetString(), rtlSha)))
            throw new InvalidDataException("Managed scheduled result root bindings differ from its pinned artifacts.");
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            status = Text(root, "status"), code = Text(root, "code"),
            publication = Text(root, "publication"), studioSnapshot = Text(root, "studioSnapshot"),
            snapshotDigest = Text(root, "snapshotSha256"), hwirSha256 = Text(root, "hwirSha256"),
            requestSha256 = Text(root, "requestSha256"), publicationStatus = Text(root, "publicationStatus"),
            provenanceSha256 = provenanceSha, rtlEmitted = rtlSha is not null, rtlSha256 = rtlSha,
            independentlyVerified = false, scheduleSha256 = Text(root, "scheduleSha256")
        });
    }
}
