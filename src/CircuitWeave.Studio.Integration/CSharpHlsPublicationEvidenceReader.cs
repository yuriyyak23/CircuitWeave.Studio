using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioCSharpHlsPublicationArtifactPin(string ArtifactId, string Sha256);

public sealed record StudioCSharpHlsPublicationEvidence(
    string RequestSha256,
    string? CaptureSha256,
    string ProducerImageSha256,
    string ProducerSourceSnapshotSha256,
    string SnapshotSha256,
    string CompanionSha256,
    StudioCSharpHlsPublicationArtifactPin SourceInventory,
    StudioCSharpHlsPublicationArtifactPin CapturedSources,
    StudioCSharpHlsPublicationArtifactPin SourceClassification,
    string RootId,
    string CanonicalHwirSha256,
    StudioCSharpHlsPublicationArtifactPin Hwir,
    StudioCSharpHlsPublicationArtifactPin DesignIndex,
    string RtlStatus,
    string RtlMapping,
    StudioCSharpHlsPublicationArtifactPin? Rtl,
    StudioCSharpHlsPublicationArtifactPin? RtlLocationMap = null,
    StudioCSharpHlsPublicationArtifactPin? SourceHwirRtlEvidence = null,
    string Schema = "");

/// <summary>Reads Core's bounded v1-v4 publication evidence against one admitted Studio session and host pins.</summary>
public static class CSharpHlsPublicationEvidenceReader
{
    public const string Schema = "circuitweave.csharp-hls-publication-evidence/v1";
    public const string SchemaV2 = "circuitweave.csharp-hls-publication-evidence/v2";
    public const string SchemaV3 = "circuitweave.csharp-hls-publication-evidence/v3";
    public const string SchemaV4 = "circuitweave.csharp-hls-publication-evidence/v4";
    public const string ArtifactId = "csharp-hls-publication-evidence";
    public const int MaximumBytes = 64 * 1024;
    private const int MaximumSourceArtifactsBytes = 32 * 1024 * 1024;
    private const int MaximumProofFilesBytes = 16 * 1024 * 1024;

    private static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
    {
        "schema", "status", "verificationStatus", "requestSha256", "captureSha256",
        "producerImageSha256", "producerSourceSnapshotSha256", "snapshotSha256", "companionSha256",
        "sourceInventory", "capturedSources", "sourceClassification", "rootId", "canonicalHwirSha256",
        "hwir", "designIndex", "rtlStatus", "rtlMapping", "rtl"
    };
    private static readonly HashSet<string> FieldsV3 = new(Fields, StringComparer.Ordinal)
    {
        "rtlLocationMap"
    };
    private static readonly HashSet<string> FieldsV4 = new(FieldsV3, StringComparer.Ordinal)
    {
        "sourceHwirRtlEvidence"
    };

    public static StudioCSharpHlsPublicationEvidence Read(StudioWorkspaceSession session,
        string expectedRequestSha256, string expectedProducerImageSha256,
        string expectedProducerSourceSnapshotSha256)
    {
        ArgumentNullException.ThrowIfNull(session);
        RequireDigest(expectedRequestSha256, "expected request SHA-256");
        RequireDigest(expectedProducerImageSha256, "expected producer image SHA-256");
        RequireDigest(expectedProducerSourceSnapshotSha256, "expected producer source snapshot SHA-256");

        StudioArtifactInspection[] candidates = session.Artifacts.Where(item =>
            item.Artifact.Id == ArtifactId && item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance).Take(2).ToArray();
        if (candidates.Length != 1)
            throw new InvalidDataException("Loaded publication must contain exactly one C# HLS publication-evidence artifact.");

        StudioArtifactInspection evidenceArtifact = candidates[0];
        if (!evidenceArtifact.HasDeclaredDigest || evidenceArtifact.ActualSize is < 1 or > MaximumBytes ||
            evidenceArtifact.Artifact.ByteLength != evidenceArtifact.ActualSize ||
            !DigestEquals(evidenceArtifact.Artifact.Sha256, evidenceArtifact.ActualSha256))
            throw new InvalidDataException("C# HLS publication-evidence artifact is not bounded and hash-pinned in the loaded session.");
        StudioArtifactReference[] manifestEvidence = session.Project.Artifacts.Where(item =>
            item.Id == ArtifactId && item.Kind == StudioArtifactKind.CandidateRunProvenance).Take(2).ToArray();
        if (manifestEvidence.Length != 1 || manifestEvidence[0] != evidenceArtifact.Artifact)
            throw new InvalidDataException("C# HLS publication-evidence artifact is not an exact member of the loaded manifest.");

        byte[] bytes;
        using (FileStream stream = new(evidenceArtifact.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length is < 1 or > MaximumBytes || stream.Length != evidenceArtifact.ActualSize)
                throw new InvalidDataException("C# HLS publication-evidence bytes changed or exceed their bound.");
            bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
        }
        string actualEvidenceSha = Convert.ToHexString(SHA256.HashData(bytes));
        if (!DigestEquals(actualEvidenceSha, evidenceArtifact.ActualSha256))
            throw new InvalidDataException("C# HLS publication-evidence bytes changed after the Studio loader admitted them.");

        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
        JsonElement root = document.RootElement;
        CheckUnique(root);
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("C# HLS publication-evidence root must be an object.");
        string schema = Text(root, "schema", 96);
        HashSet<string> expectedFields = schema == SchemaV4 ? FieldsV4 : schema == SchemaV3 ? FieldsV3 : Fields;
        if (root.EnumerateObject().Any(property => !expectedFields.Contains(property.Name)) ||
            expectedFields.Any(name => !root.TryGetProperty(name, out _)))
            throw new InvalidDataException("C# HLS publication-evidence fields are incomplete or unsupported.");
        if (schema is not (Schema or SchemaV2 or SchemaV3 or SchemaV4) || Text(root, "status", 64) != "CandidateOnly" ||
            Text(root, "verificationStatus", 64) != "NotRun")
            throw new InvalidDataException("C# HLS publication-evidence schema or status is unsupported or not candidate-only.");

        string requestSha = DigestField(root, "requestSha256");
        string? captureSha = root.GetProperty("captureSha256").ValueKind == JsonValueKind.Null
            ? null : DigestField(root, "captureSha256");
        string producerImageSha = DigestField(root, "producerImageSha256");
        string producerSourceSha = DigestField(root, "producerSourceSnapshotSha256");
        string snapshotSha = DigestField(root, "snapshotSha256");
        string companionSha = DigestField(root, "companionSha256");
        string canonicalHwirSha = DigestField(root, "canonicalHwirSha256");
        if (!DigestEquals(requestSha, expectedRequestSha256) ||
            !DigestEquals(producerImageSha, expectedProducerImageSha256) ||
            !DigestEquals(producerSourceSha, expectedProducerSourceSnapshotSha256))
            throw new InvalidDataException("C# HLS publication evidence differs from the host's expected request or producer identity.");

        StudioCSharpHlsPublicationArtifactPin sourceInventory = Pin(root, "sourceInventory");
        StudioCSharpHlsPublicationArtifactPin capturedSources = Pin(root, "capturedSources");
        StudioCSharpHlsPublicationArtifactPin sourceClassification = Pin(root, "sourceClassification");
        StudioCSharpHlsPublicationArtifactPin hwir = Pin(root, "hwir");
        StudioCSharpHlsPublicationArtifactPin designIndex = Pin(root, "designIndex");
        StudioCSharpHlsPublicationArtifactPin? rtl = root.GetProperty("rtl").ValueKind == JsonValueKind.Null
            ? null : Pin(root, "rtl");
        StudioCSharpHlsPublicationArtifactPin? rtlLocationMap = schema is SchemaV3 or SchemaV4 ? Pin(root, "rtlLocationMap") : null;
        StudioCSharpHlsPublicationArtifactPin? sourceHwirRtlEvidence = schema == SchemaV4 ? Pin(root, "sourceHwirRtlEvidence") : null;
        string rootId = Text(root, "rootId", 128);
        string rtlStatus = Text(root, "rtlStatus", 64);
        string rtlMapping = Text(root, "rtlMapping", 64);
        if (rtlStatus is not ("CandidateOnly" or "NotRun" or "Refused") ||
            (rtlMapping != "Unmapped" && !(schema == SchemaV4 && rtlMapping == "ExactLocationCandidate" && sourceHwirRtlEvidence is not null)) ||
            (rtlStatus == "CandidateOnly") != (rtl is not null))
            throw new InvalidDataException("C# HLS publication evidence mapping/version or verification status is invalid.");

        StudioCSharpHlsDesignIndex index = session.CSharpHlsDesignIndex ??
            throw new InvalidDataException("Loaded publication has no admitted C# HLS design index.");
        if (!DigestEquals(index.SnapshotSha256, snapshotSha) || !DigestEquals(index.CompanionSha256, companionSha))
            throw new InvalidDataException("C# HLS publication evidence snapshot or companion digest differs from the admitted design index.");
        StudioCSharpHlsRoot[] roots = index.Roots.Where(item => item.RootId == rootId).Take(2).ToArray();
        if (roots.Length != 1) throw new InvalidDataException("C# HLS publication evidence root is absent or ambiguous in the admitted design index.");
        StudioCSharpHlsRoot selected = roots[0];
        if (selected.Status != "CandidateHwirPublished" || selected.HwirArtifactId != hwir.ArtifactId ||
            !DigestEquals(selected.HwirSha256, hwir.Sha256) || !DigestEquals(selected.CanonicalHwirSha256, canonicalHwirSha) ||
            selected.RtlStatus != rtlStatus || selected.RtlMapping != rtlMapping ||
            selected.RtlArtifactId != rtl?.ArtifactId || !OptionalDigestEquals(selected.RtlSha256, rtl?.Sha256))
            throw new InvalidDataException("C# HLS publication evidence root and design-index artifact pins disagree.");

        if (sourceInventory.ArtifactId != "csharp-hls-source-inventory" ||
            capturedSources.ArtifactId != "csharp-hls-captured-sources" ||
            sourceClassification.ArtifactId != "csharp-hls-source-classification" ||
            designIndex.ArtifactId != CSharpHlsDesignIndexReader.ArtifactId)
            throw new InvalidDataException("C# HLS publication evidence uses an unsupported artifact identity.");

        string? snapshotDirectory = SnapshotDirectory(evidenceArtifact.Artifact.RelativePath);
        CheckArtifact(session, sourceInventory, StudioArtifactKind.SourceInventory, ref snapshotDirectory);
        CheckArtifact(session, capturedSources, StudioArtifactKind.CapturedSources, ref snapshotDirectory);
        ValidateSourceArtifactBindings(ReadArtifactBytes(session, sourceInventory, StudioArtifactKind.SourceInventory),
            ReadArtifactBytes(session, capturedSources, StudioArtifactKind.CapturedSources),
            sourceInventory.Sha256, captureSha);
        CheckArtifact(session, sourceClassification, StudioArtifactKind.CandidateRunProvenance, ref snapshotDirectory);
        CheckArtifact(session, hwir, StudioArtifactKind.HardwareIr, ref snapshotDirectory);
        CheckArtifact(session, designIndex, StudioArtifactKind.CandidateRunProvenance, ref snapshotDirectory);
        if (rtl is not null) CheckArtifact(session, rtl, StudioArtifactKind.SystemVerilog, ref snapshotDirectory);
        if (rtlLocationMap is not null)
        {
            CheckArtifact(session, rtlLocationMap, StudioArtifactKind.CandidateRunProvenance, ref snapshotDirectory);
            ValidateRtlLocationMap(session, rtlLocationMap, snapshotSha, companionSha, rootId,
                rtlStatus, rtlMapping, index, designIndex);
        }
        if (schema == SchemaV4)
        {
            if (sourceHwirRtlEvidence is null || rtlMapping != "ExactLocationCandidate" || rtlStatus != "CandidateOnly" || rtl is null)
                throw new InvalidDataException("Publication evidence v4 requires source/HWIR/RTL proof for ExactLocationCandidate.");
            ValidateSourceHwirRtlEvidence(session, sourceHwirRtlEvidence, requestSha, captureSha,
                producerImageSha, producerSourceSha, snapshotSha, companionSha, rootId,
                sourceInventory, capturedSources, hwir, designIndex, rtlLocationMap!, selected, snapshotDirectory!);
        }
        return new(requestSha, captureSha, producerImageSha, producerSourceSha, snapshotSha, companionSha,
            sourceInventory, capturedSources, sourceClassification, rootId, canonicalHwirSha,
            hwir, designIndex, rtlStatus, rtlMapping, rtl, rtlLocationMap, sourceHwirRtlEvidence, schema);
    }

    private static void ValidateRtlLocationMap(StudioWorkspaceSession session,
        StudioCSharpHlsPublicationArtifactPin pin, string snapshotSha, string companionSha, string rootId,
        string rtlStatus, string rtlMapping, StudioCSharpHlsDesignIndex admittedIndex,
        StudioCSharpHlsPublicationArtifactPin designIndexPin)
    {
        if (pin.ArtifactId != CSharpHlsDesignIndexReader.LocationMapArtifactId)
            throw new InvalidDataException("C# HLS publication evidence uses an unsupported RTL location-map artifact identity.");
        byte[] mapBytes = ReadArtifactBytes(session, pin, StudioArtifactKind.CandidateRunProvenance);
        if (mapBytes.Length > 2 * 1024 * 1024)
            throw new InvalidDataException("C# HLS RTL location map exceeds its 2 MiB bound.");
        using JsonDocument document = JsonDocument.Parse(mapBytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 12 });
        JsonElement map = document.RootElement;
        CheckUnique(map);
        HashSet<string> fields = new(["schema", "snapshotSha256", "companionSha256", "roots"], StringComparer.Ordinal);
        if (map.ValueKind != JsonValueKind.Object || map.EnumerateObject().Any(property => !fields.Contains(property.Name)) ||
            fields.Any(name => !map.TryGetProperty(name, out _)) ||
            Text(map, "schema", 96) != CSharpHlsDesignIndexReader.LocationMapSchema ||
            !DigestEquals(DigestField(map, "snapshotSha256"), snapshotSha) ||
            !DigestEquals(DigestField(map, "companionSha256"), companionSha) ||
            !DigestEquals(snapshotSha, admittedIndex.SnapshotSha256) ||
            !DigestEquals(companionSha, admittedIndex.CompanionSha256))
            throw new InvalidDataException("C# HLS RTL location-map identity differs from publication evidence or the admitted design index.");
        JsonElement roots = map.GetProperty("roots");
        if (roots.ValueKind != JsonValueKind.Array || roots.GetArrayLength() is < 1 or > 60 ||
            roots.GetArrayLength() != admittedIndex.Roots.Count)
            throw new InvalidDataException("C# HLS RTL location-map root inventory differs from the admitted design index.");
        JsonElement[] selectedRows = roots.EnumerateArray().Where(row =>
            row.ValueKind == JsonValueKind.Object && row.TryGetProperty("rootId", out JsonElement id) &&
            id.ValueKind == JsonValueKind.String && id.GetString() == rootId).Take(2).ToArray();
        if (selectedRows.Length != 1 || Text(selectedRows[0], "status", 64) != rtlMapping)
            throw new InvalidDataException("C# HLS RTL location map selected root is absent, ambiguous, or has a different mapping.");
        StudioCSharpHlsRoot[] selectedRoots = admittedIndex.Roots.Where(item => item.RootId == rootId).Take(2).ToArray();
        if (selectedRoots.Length != 1 || selectedRoots[0].RtlStatus != rtlStatus ||
            selectedRoots[0].RtlMapping != rtlMapping ||
            (rtlMapping == "ExactLocationCandidate" &&
                (rtlStatus != "CandidateOnly" || selectedRoots[0].RtlArtifactId is null ||
                 selectedRoots[0].RtlSha256 is null || selectedRoots[0].ExactRtlLocation is null)))
            throw new InvalidDataException("C# HLS RTL location map selected root differs from its design-index row or lacks candidate RTL.");

        StudioArtifactInspection[] indexArtifacts = session.Artifacts.Where(item =>
            item.Artifact.Id == designIndexPin.ArtifactId && item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance).Take(2).ToArray();
        if (indexArtifacts.Length != 1)
            throw new InvalidDataException("C# HLS publication evidence cannot revalidate its design-index artifact.");
        byte[] indexBytes = ReadArtifactBytes(session, designIndexPin, StudioArtifactKind.CandidateRunProvenance);
        StudioCSharpHlsDesignIndex revalidated = CSharpHlsDesignIndexReader.Read(indexBytes,
            session.Artifacts, mapBytes, session.CapturedSourceTexts, session.RtlPreviews, session.SourceInventory);
        if (revalidated.Schema != admittedIndex.Schema || !DigestEquals(revalidated.SnapshotSha256, admittedIndex.SnapshotSha256) ||
            !DigestEquals(revalidated.CompanionSha256, admittedIndex.CompanionSha256) ||
            revalidated.DefaultRootId != admittedIndex.DefaultRootId ||
            revalidated.Roots.Count != admittedIndex.Roots.Count ||
            revalidated.Roots.Zip(admittedIndex.Roots).Any(pair => pair.First.RootId != pair.Second.RootId ||
                pair.First.RtlStatus != pair.Second.RtlStatus || pair.First.RtlMapping != pair.Second.RtlMapping ||
                pair.First.RtlArtifactId != pair.Second.RtlArtifactId ||
                !OptionalDigestEquals(pair.First.RtlSha256, pair.Second.RtlSha256)))
            throw new InvalidDataException("C# HLS RTL location map does not match the fully validated design-index rows.");
    }

    private static void ValidateSourceHwirRtlEvidence(StudioWorkspaceSession session,
        StudioCSharpHlsPublicationArtifactPin pin, string requestSha, string? captureSha,
        string producerImageSha, string producerSourceSha, string snapshotSha, string companionSha,
        string rootId, StudioCSharpHlsPublicationArtifactPin sourceInventory,
        StudioCSharpHlsPublicationArtifactPin capturedSources, StudioCSharpHlsPublicationArtifactPin hwir,
        StudioCSharpHlsPublicationArtifactPin designIndex, StudioCSharpHlsPublicationArtifactPin rtlLocationMap,
        StudioCSharpHlsRoot selected, string expectedSnapshotDirectory)
    {
        const string evidenceIdV1 = "csharp-hls-source-hwir-rtl-evidence";
        const string evidenceIdV2 = "csharp-hls-source-hwir-rtl-evidence-v2";
        const string evidenceIdV3 = "csharp-hls-source-hwir-rtl-evidence-v3";
        bool isV2 = pin.ArtifactId == evidenceIdV2;
        bool isV3 = pin.ArtifactId == evidenceIdV3;
        if ((!isV2 && !isV3 && pin.ArtifactId != evidenceIdV1) || pin.Sha256 != pin.Sha256.ToLowerInvariant())
            throw new InvalidDataException("Publication evidence v4 source/HWIR/RTL proof pin has an unsupported identity.");
        StudioArtifactInspection proofArtifact = FindUniqueArtifact(session.Artifacts, pin.ArtifactId, StudioArtifactKind.CandidateRunProvenance);
        if (!string.Equals(SnapshotDirectory(proofArtifact.Artifact.RelativePath), expectedSnapshotDirectory, StringComparison.Ordinal))
            throw new InvalidDataException("Source/HWIR/RTL proof artifact belongs to a different publication snapshot.");
        string? proofDirectory = SnapshotDirectory(proofArtifact.Artifact.RelativePath);
        CheckArtifact(session, pin, StudioArtifactKind.CandidateRunProvenance, ref proofDirectory);
        byte[] bytes = ReadArtifactBytes(session, pin, StudioArtifactKind.CandidateRunProvenance);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 16 });
        JsonElement proof = document.RootElement;
        CheckUnique(proof);
        if (isV2 || isV3)
        {
            ValidateFiniteUInt16SourceHwirRtlEvidenceV2(session, proof, requestSha, captureSha,
                producerImageSha, producerSourceSha, snapshotSha, companionSha, rootId, isV3,
                sourceInventory, capturedSources, hwir, designIndex, rtlLocationMap, selected, proofDirectory!);
            return;
        }
        CheckExactObject(proof, "schema", "status", "qualification", "requestSha256", "captureSha256",
            "producerImageSha256", "producerSourceSnapshotSha256", "snapshotSha256", "companionSha256",
            "rootId", "source", "hwir", "rtl", "verifier", "equivalence", "artifactPins");
        if (proof.ValueKind != JsonValueKind.Object || Text(proof, "schema", 96) != "circuitweave.csharp-hls-source-hwir-rtl-evidence/v1" ||
            Text(proof, "status", 64) != "Verified" || Text(proof, "qualification", 64) != "CandidateOnly" ||
            !DigestEquals(DigestField(proof, "requestSha256"), requestSha) ||
            !OptionalDigestEquals(proof.GetProperty("captureSha256").ValueKind == JsonValueKind.Null ? null : DigestField(proof, "captureSha256"), captureSha) ||
            !DigestEquals(DigestField(proof, "producerImageSha256"), producerImageSha) ||
            !DigestEquals(DigestField(proof, "producerSourceSnapshotSha256"), producerSourceSha) ||
            !DigestEquals(DigestField(proof, "snapshotSha256"), snapshotSha) ||
            !DigestEquals(DigestField(proof, "companionSha256"), companionSha) || Text(proof, "rootId", 128) != rootId)
            throw new InvalidDataException("Source/HWIR/RTL proof is stale or differs from publication pins.");

        JsonElement source = proof.GetProperty("source"), proofHwir = proof.GetProperty("hwir"), proofRtl = proof.GetProperty("rtl");
        CheckExactObject(source, "artifactId", "artifactSha256", "path", "sha256", "declarationStart", "declarationLength",
            "declarationSha256", "symbolIdentitySha256", "symbol", "parameters", "returnType", "hwirOutputPort", "rtlOutputPort");
        CheckExactObject(proofHwir, "artifactId", "artifactSha256", "validatorDigest", "module", "outputDriverId",
            "outputValueNodeId", "sourceMappingArtifactId", "sourceMappingSha256", "inputPorts", "outputPort");
        CheckExactObject(proofRtl, "artifactId", "artifactSha256", "module", "inputs", "output");
        if (Text(source, "artifactId", 128) != capturedSources.ArtifactId ||
            !DigestEquals(DigestField(source, "artifactSha256"), capturedSources.Sha256) ||
            Text(proofHwir, "artifactId", 128) != hwir.ArtifactId ||
            !DigestEquals(DigestField(proofHwir, "artifactSha256"), hwir.Sha256) ||
            !Digest(DigestField(proofHwir, "validatorDigest")) ||
            Text(proofHwir, "sourceMappingArtifactId", 128) != designIndex.ArtifactId ||
            Text(proofRtl, "artifactId", 128) != selected.RtlArtifactId ||
            selected.RtlSha256 is null || !DigestEquals(DigestField(proofRtl, "artifactSha256"), selected.RtlSha256) ||
            Text(proofHwir, "module", 128) != selected.ModuleName || Text(proofRtl, "module", 128) != selected.ModuleName)
            throw new InvalidDataException("Source/HWIR/RTL proof artifact identities differ from the loaded publication.");

        StudioArtifactInspection sourceMapIndex = FindUniqueArtifact(session.Artifacts,
            "csharp-hls-source-hwir-design-index", StudioArtifactKind.CandidateRunProvenance);
        if (!string.Equals(SnapshotDirectory(sourceMapIndex.Artifact.RelativePath), expectedSnapshotDirectory, StringComparison.Ordinal))
            throw new InvalidDataException("Preserved source design index belongs to a different publication snapshot.");
        string? preservedIndexDirectory = expectedSnapshotDirectory;
        CheckArtifact(session, new("csharp-hls-source-hwir-design-index", sourceMapIndex.ActualSha256),
            StudioArtifactKind.CandidateRunProvenance, ref preservedIndexDirectory);
        string sourceIndexSha = DigestField(proofHwir, "sourceMappingSha256");
        if (!DigestEquals(sourceIndexSha, sourceMapIndex.ActualSha256))
            throw new InvalidDataException("Source/HWIR/RTL proof does not bind the preserved pre-attach design-index bytes.");
        byte[] oldIndexBytes = ReadInspectionBytes(sourceMapIndex, 2 * 1024 * 1024, "preserved source design index");
        using JsonDocument oldIndexDoc = JsonDocument.Parse(oldIndexBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement oldIndex = oldIndexDoc.RootElement;
        JsonElement oldRoots = oldIndex.GetProperty("roots");
        JsonElement oldRoot = oldRoots.EnumerateArray().SingleOrDefault(item => Text(item, "rootId", 128) == rootId);
        if (oldRoot.ValueKind != JsonValueKind.Object || Text(oldRoot, "sourceHwirMappingStatus", 32) != "Partial" ||
            !oldRoot.TryGetProperty("sourceHwirMappings", out JsonElement oldRows) || oldRows.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Preserved source design index has no selected source-to-HWIR mapping rows.");
        string[] oldRowTexts = oldRows.EnumerateArray().Select(x => x.GetRawText()).Order(StringComparer.Ordinal).ToArray();
        string[] finalRowTexts = FindRootMappingRows(session, designIndex, rootId);
        if (!oldRowTexts.SequenceEqual(finalRowTexts, StringComparer.Ordinal))
            throw new InvalidDataException("Final design index source-to-HWIR rows differ from the preserved source mapping rows.");

        string sourcePath = Text(source, "path", 512);
        string sourceSha = DigestField(source, "sha256");
        IReadOnlyDictionary<string, string> capturedSourceTexts = session.CapturedSourceTexts ??
            throw new InvalidDataException("Loaded publication has no captured source text for proof validation.");
        StudioCapturedSourceFile[] sourceFiles = (session.SourceInventory?.CapturedSourceFiles ?? [])
            .Where(item => string.Equals(item.RelativePath, sourcePath, StringComparison.Ordinal) &&
                DigestEquals(item.Sha256, sourceSha)).Take(2).ToArray();
        if (sourceFiles.Length != 1 || !capturedSourceTexts.TryGetValue(sourceFiles[0].Path, out string? text) || text is null)
            throw new InvalidDataException("Source/HWIR/RTL proof source path or bytes are stale.");
        int start = Integer(source, "declarationStart"), length = Integer(source, "declarationLength");
        if (start < 0 || length < 1 || start + length > text.Length ||
            !DigestEquals(Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.Substring(start, length)))),
                DigestField(source, "declarationSha256")) ||
            !Digest(DigestField(source, "symbolIdentitySha256")) ||
            Text(source, "symbol", 1024).Length == 0)
            throw new InvalidDataException("Source/HWIR/RTL proof declaration span or symbol identity is invalid.");
        string sourceIdentity = DigestField(source, "symbolIdentitySha256");
        bool mappedSource = finalRowTexts.Any(rowText =>
        {
            using JsonDocument rowDoc = JsonDocument.Parse(rowText);
            JsonElement row = rowDoc.RootElement;
            return Text(row, "sourcePath", 512) == sourcePath &&
                DigestEquals(DigestField(row, "sourceSha256"), sourceSha) &&
                DigestEquals(DigestField(row, "sourceIdentitySha256"), sourceIdentity) &&
                Text(row, "sourceRole", 32) == "Primary";
        });
        if (!mappedSource)
            throw new InvalidDataException("Source/HWIR/RTL proof source identity does not match the selected source-to-HWIR mapping row.");
        ValidateProofArtifactPins(proof, requestSha, captureSha, producerImageSha, producerSourceSha,
            snapshotSha, companionSha, sourceSha, DigestField(proofHwir, "artifactSha256"),
            DigestField(proofRtl, "artifactSha256"), sourceIndexSha);
        ValidateCanonicalHwirOutputTrace(session, hwir, proofHwir, source, selected.CanonicalHwirSha256);
        StudioCSharpHlsRtlLocation? location = selected.ExactRtlLocation;
        if (location is null || location.SourcePath != sourcePath || location.HwirOutputNodeId != Text(proofHwir, "outputDriverId", 512) ||
            location.RtlModule != Text(proofRtl, "module", 128) || location.RtlSignal != Text(proofRtl.GetProperty("output"), "port", 128) ||
            location.RtlLine != Integer(proofRtl.GetProperty("output"), "line") ||
            location.RtlColumn != Integer(proofRtl.GetProperty("output"), "column") ||
            Text(source, "hwirOutputPort", 128) != Text(proofHwir.GetProperty("outputPort"), "name", 128) ||
            Text(source, "rtlOutputPort", 128) != location.RtlSignal)
            throw new InvalidDataException("Source/HWIR/RTL proof endpoints differ from the validated location map and design index.");

        ValidateProofDetails(proof, session, ref proofDirectory, selected, hwir, sourcePath);
        _ = sourceInventory;
        _ = rtlLocationMap;
    }

    private static void ValidateProofDetails(JsonElement proof, StudioWorkspaceSession session, ref string? proofDirectory,
        StudioCSharpHlsRoot selected, StudioCSharpHlsPublicationArtifactPin hwirPin, string sourcePath)
    {
        JsonElement source = proof.GetProperty("source"), hwir = proof.GetProperty("hwir"), rtl = proof.GetProperty("rtl");
        JsonElement equivalence = proof.GetProperty("equivalence");
        JsonElement[] parameters = source.GetProperty("parameters").EnumerateArray().ToArray();
        if (parameters.Length is > 64 || parameters.Any(item =>
            { CheckExactObject(item, "name", "type", "hwirPort", "rtlPort"); return Text(item, "name", 128).Length == 0 ||
                Text(item, "type", 256).Length == 0 || Text(item, "hwirPort", 128).Length == 0 || Text(item, "rtlPort", 128).Length == 0; }))
            throw new InvalidDataException("Source/HWIR/RTL proof parameter bindings are malformed.");
        ValidatePortArray(hwir.GetProperty("inputPorts"), false);
        ValidatePortObject(hwir.GetProperty("outputPort"), false);
        ValidatePortArray(rtl.GetProperty("inputs"), true);
        ValidatePortObject(rtl.GetProperty("output"), true);
        JsonElement[] hwirInputs = hwir.GetProperty("inputPorts").EnumerateArray().ToArray();
        JsonElement[] rtlInputs = rtl.GetProperty("inputs").EnumerateArray().ToArray();
        if (parameters.Length != hwirInputs.Length || parameters.Length != rtlInputs.Length)
            throw new InvalidDataException("Source/HWIR/RTL proof parameter and port inventories do not have a one-to-one shape.");
        bool getLowI32BitPatternDomain = Text(source, "symbol", 1024) == "emu8080.Core.Utils.GetLow" &&
            selected.RootId == "8080-get-low" &&
            Text(source, "returnType", 256) == "System.Byte" && parameters.Length == 1 &&
            Text(parameters[0], "name", 128) == "value" && Text(parameters[0], "type", 256) == "System.Int32" &&
            Text(equivalence, "inputDomain", 256) == "All 2^32 Int32 bit patterns";
        foreach (JsonElement parameter in parameters)
        {
            string name = Text(parameter, "name", 128), hwirPort = Text(parameter, "hwirPort", 128), rtlPort = Text(parameter, "rtlPort", 128);
            JsonElement[] hp = hwirInputs.Where(item => Text(item, "name", 128) == hwirPort).Take(2).ToArray();
            JsonElement[] rp = rtlInputs.Where(item => Text(item, "port", 128) == rtlPort && Text(item, "sourceName", 128) == name).Take(2).ToArray();
            if (hp.Length != 1 || rp.Length != 1)
                throw new InvalidDataException("Source parameter does not bind to one HWIR and RTL input.");
            bool signedI32Reinterpret = getLowI32BitPatternDomain && name == "value" &&
                Integer(hp[0], "width") == 32 && Text(hp[0], "signedness", 16) == "signed" &&
                Integer(rp[0], "width") == 32 && Text(rp[0], "signedness", 16) == "unsigned";
            if (Integer(hp[0], "width") != Integer(rp[0], "width") ||
                (Text(hp[0], "signedness", 16) != Text(rp[0], "signedness", 16) && !signedI32Reinterpret))
                throw new InvalidDataException("Source parameter does not bind to one width/signedness-matched HWIR and RTL input.");
        }
        JsonElement hwirOut = hwir.GetProperty("outputPort"), rtlOut = rtl.GetProperty("output");
        if (Text(source, "hwirOutputPort", 128) != Text(hwirOut, "name", 128) ||
            Text(source, "rtlOutputPort", 128) != Text(rtlOut, "port", 128) ||
            Integer(hwirOut, "width") != Integer(rtlOut, "width") ||
            Text(hwirOut, "signedness", 16) != Text(rtlOut, "signedness", 16))
            throw new InvalidDataException("Source return value does not bind to width/signedness-matched HWIR and RTL outputs.");
        JsonElement verifier = proof.GetProperty("verifier");
        CheckExactObject(verifier, "name", "version", "scriptSha256", "pythonVersion");
        if (Text(verifier, "name", 128).Length == 0 || Text(verifier, "version", 128).Length == 0 ||
            Text(verifier, "pythonVersion", 64).Length == 0 || !Digest(DigestField(verifier, "scriptSha256")))
            throw new InvalidDataException("Source/HWIR/RTL proof verifier identity is malformed.");
        CheckExactObject(equivalence, "relation", "status", "inputDomain", "tool", "referenceSha256", "harnessSha256",
            "proofLogSha256", "positiveLogSha256", "mutant", "files");
        JsonElement tool = equivalence.GetProperty("tool"), mutant = equivalence.GetProperty("mutant");
        CheckExactObject(tool, "name", "version", "binarySha256");
        CheckExactObject(mutant, "status", "description", "counterexample", "verifyExitCode", "positiveLogSha256", "negativeLogSha256");
        if (Text(equivalence, "relation", 128) != "canonical-HWIR-output-to-selected-RTL-output" ||
            Text(equivalence, "status", 16) != "PASS" || Text(equivalence, "inputDomain", 256).Length == 0 ||
            Text(tool, "name", 128).Length == 0 || Text(tool, "version", 128).Length == 0 ||
            !Digest(DigestField(tool, "binarySha256")) || !Digest(DigestField(equivalence, "referenceSha256")) ||
            !Digest(DigestField(equivalence, "harnessSha256")) || !Digest(DigestField(equivalence, "proofLogSha256")) ||
            !Digest(DigestField(equivalence, "positiveLogSha256")) || Text(mutant, "status", 32) != "DETECTED" ||
            Text(mutant, "description", 1024).Length == 0 || Text(mutant, "counterexample", 256).Length == 0 ||
            !mutant.TryGetProperty("verifyExitCode", out JsonElement exitCode) || exitCode.ValueKind != JsonValueKind.Number ||
            !exitCode.TryGetInt32(out int code) || code == 0 || !Digest(DigestField(mutant, "positiveLogSha256")) ||
            !Digest(DigestField(mutant, "negativeLogSha256")))
            throw new InvalidDataException("Source/HWIR/RTL proof does not contain a bounded passing equivalence and detected-mutant result.");
        JsonElement files = equivalence.GetProperty("files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() is < 1 or > 64)
            throw new InvalidDataException("Source/HWIR/RTL proof supporting-file inventory is malformed.");
        Dictionary<string, string> support = new(StringComparer.Ordinal);
        Dictionary<string, byte[]> supportBytes = new(StringComparer.Ordinal);
        long aggregateBytes = 0;
        int proofFileIndex = 0;
        foreach (JsonElement file in files.EnumerateArray())
        {
            CheckExactObject(file, "path", "sha256");
            string path = Text(file, "path", 512);
            if (path.Length == 0 || path.Contains("..", StringComparison.Ordinal) || path.Contains(':') || path.StartsWith('/', StringComparison.Ordinal))
                throw new InvalidDataException("Source/HWIR/RTL proof supporting-file path is unsafe.");
            string sha = DigestField(file, "sha256");
            string artifactId = "csharp-hls-source-hwir-rtl-proof-" + proofFileIndex.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
            StudioCSharpHlsPublicationArtifactPin filePin = new(artifactId, sha);
            CheckArtifact(session, filePin, StudioArtifactKind.CandidateRunProvenance, ref proofDirectory);
            byte[] proofBytes = ReadArtifactBytes(session, filePin, StudioArtifactKind.CandidateRunProvenance);
            aggregateBytes = checked(aggregateBytes + proofBytes.Length);
            if (aggregateBytes > MaximumProofFilesBytes || !support.TryAdd(path, sha))
                throw new InvalidDataException("Source/HWIR/RTL proof support inventory is duplicate or exceeds its aggregate bound.");
            supportBytes.Add(path, proofBytes);
            if (!DigestEquals(Convert.ToHexString(SHA256.HashData(proofBytes)), sha))
                throw new InvalidDataException("Source/HWIR/RTL proof supporting artifact digest mismatch.");
            proofFileIndex++;
        }
        ValidateProofSupportRoles(support, supportBytes, proof, selected, hwirPin);
    }

    private static void ValidateFiniteUInt16SourceHwirRtlEvidenceV2(StudioWorkspaceSession session,
        JsonElement proof, string requestSha, string? captureSha, string producerImageSha, string producerSourceSha,
        string snapshotSha, string companionSha, string rootId, bool isV3,
        StudioCSharpHlsPublicationArtifactPin sourceInventory, StudioCSharpHlsPublicationArtifactPin capturedSources,
        StudioCSharpHlsPublicationArtifactPin hwirPin, StudioCSharpHlsPublicationArtifactPin designIndexPin,
        StudioCSharpHlsPublicationArtifactPin rtlLocationMapPin, StudioCSharpHlsRoot selected, string proofDirectory)
    {
        string[] proofFields = ["schema", "status", "qualification", "requestSha256", "captureSha256",
            "producerImageSha256", "producerSourceSnapshotSha256", "snapshotSha256", "companionSha256",
            "rootId", "source", "hwir", "rtl", "verifier", "equivalence", "artifactPins"];
        if (isV3) proofFields = [.. proofFields, "verifierAttestationBase64"];
        CheckExactObject(proof, proofFields);
        if (Text(proof, "schema", 96) != (isV3 ? "circuitweave.csharp-hls-source-hwir-rtl-evidence/v3" : "circuitweave.csharp-hls-source-hwir-rtl-evidence/v2") ||
            Text(proof, "status", 32) != "Verified" || Text(proof, "qualification", 32) != "CandidateOnly" ||
            !DigestEquals(DigestField(proof, "requestSha256"), requestSha) ||
            !DigestEquals(DigestField(proof, "captureSha256"), captureSha) ||
            !DigestEquals(DigestField(proof, "producerImageSha256"), producerImageSha) ||
            !DigestEquals(DigestField(proof, "producerSourceSnapshotSha256"), producerSourceSha) ||
            !DigestEquals(DigestField(proof, "snapshotSha256"), snapshotSha) ||
            !DigestEquals(DigestField(proof, "companionSha256"), companionSha) || Text(proof, "rootId", 160) != rootId ||
            selected.RtlStatus != "CandidateOnly" || selected.RtlMapping != "ExactLocationCandidate" || selected.RtlSha256 is null)
            throw new InvalidDataException("Finite UInt16 source/HWIR/RTL evidence is stale, unqualified, or differs from publication pins.");

        JsonElement source = proof.GetProperty("source"), proofHwir = proof.GetProperty("hwir"),
            proofRtl = proof.GetProperty("rtl"), verifier = proof.GetProperty("verifier"),
            equivalence = proof.GetProperty("equivalence");
        CheckExactObject(source, "artifactId", "artifactSha256", "path", "sha256", "declarationStart", "declarationLength",
            "declarationSha256", "symbolIdentitySha256", "symbol", "parameters", "returnType", "hwirOutputPort", "rtlOutputPort");
        CheckExactObject(proofHwir, "artifactId", "artifactSha256", "validatorDigest", "module", "outputDriverId",
            "outputValueNodeId", "sourceMappingArtifactId", "sourceMappingSha256", "inputPorts", "outputPort");
        CheckExactObject(proofRtl, "artifactId", "artifactSha256", "module", "inputs", "output");
        CheckExactObject(verifier, "name", "version", "scriptSha256", "powershellVersion", "dotnetSdk", "iverilog", "vvpSha256");
        CheckExactObject(equivalence, "relation", "status", "inputDomain", "vectors", "sourceToHwir", "hwirToRtl", "mutant", "files");
        if (isV3)
            ValidateVerifierAttestationEnvelope(proof, source, proofHwir, proofRtl, verifier, equivalence,
                requestSha, captureSha, producerImageSha, producerSourceSha);
        if (Text(source, "artifactId", 128) != capturedSources.ArtifactId ||
            !DigestEquals(DigestField(source, "artifactSha256"), capturedSources.Sha256) ||
            Text(proofHwir, "artifactId", 128) != hwirPin.ArtifactId ||
            !DigestEquals(DigestField(proofHwir, "artifactSha256"), hwirPin.Sha256) ||
            !Digest(DigestField(proofHwir, "validatorDigest")) ||
            Text(proofHwir, "sourceMappingArtifactId", 128) != designIndexPin.ArtifactId ||
            Text(proofRtl, "artifactId", 128) != selected.RtlArtifactId ||
            !DigestEquals(DigestField(proofRtl, "artifactSha256"), selected.RtlSha256) ||
            Text(proofHwir, "module", 128) != selected.ModuleName || Text(proofRtl, "module", 128) != selected.ModuleName)
            throw new InvalidDataException("Finite UInt16 source/HWIR/RTL evidence artifact identities differ from the loaded publication.");
        if (sourceInventory.ArtifactId != "csharp-hls-source-inventory" ||
            rtlLocationMapPin.ArtifactId != CSharpHlsDesignIndexReader.LocationMapArtifactId)
            throw new InvalidDataException("Finite UInt16 evidence source-inventory or RTL-location-map pin is unsupported.");

        // v2/v3 deliberately admit only the pinned UInt16 -> UInt8 GetLow shape.
        JsonElement parameters = source.GetProperty("parameters"), inputPorts = proofHwir.GetProperty("inputPorts"),
            outputPort = proofHwir.GetProperty("outputPort"), rtlInputs = proofRtl.GetProperty("inputs"),
            rtlOutput = proofRtl.GetProperty("output");
        if (!Text(source, "symbol", 1024).EndsWith(".GetLow", StringComparison.Ordinal) ||
            Text(source, "returnType", 64) != "System.Byte" || Text(source, "hwirOutputPort", 32) != "result" ||
            Text(source, "rtlOutputPort", 32) != "result" || parameters.ValueKind != JsonValueKind.Array || parameters.GetArrayLength() != 1 ||
            inputPorts.ValueKind != JsonValueKind.Array || inputPorts.GetArrayLength() != 1 ||
            rtlInputs.ValueKind != JsonValueKind.Array || rtlInputs.GetArrayLength() != 1)
            throw new InvalidDataException("Finite UInt16 evidence does not describe the admitted one-input GetLow shape.");
        JsonElement parameter = parameters[0], hwirInput = inputPorts[0], rtlInput = rtlInputs[0];
        CheckExactObject(parameter, "name", "type", "hwirPort", "rtlPort");
        CheckExactObject(hwirInput, "name", "width", "signedness");
        CheckExactObject(rtlInput, "sourceName", "port", "width", "signedness", "line", "column");
        CheckExactObject(outputPort, "name", "width", "signedness");
        CheckExactObject(rtlOutput, "sourceName", "port", "width", "signedness", "line", "column");
        if (Text(parameter, "name", 32) != "value" || Text(parameter, "type", 64) != "System.UInt16" ||
            Text(parameter, "hwirPort", 32) != "value" || Text(parameter, "rtlPort", 32) != "value" ||
            Text(hwirInput, "name", 32) != "value" || Integer(hwirInput, "width") != 16 || Text(hwirInput, "signedness", 16) != "unsigned" ||
            Text(rtlInput, "sourceName", 32) != "value" || Text(rtlInput, "port", 32) != "value" ||
            Integer(rtlInput, "width") != 16 || Text(rtlInput, "signedness", 16) != "unsigned" ||
            Text(outputPort, "name", 32) != "result" || Integer(outputPort, "width") != 8 || Text(outputPort, "signedness", 16) != "unsigned" ||
            Text(rtlOutput, "sourceName", 32) != "return" || Text(rtlOutput, "port", 32) != "result" ||
            Integer(rtlOutput, "width") != 8 || Text(rtlOutput, "signedness", 16) != "unsigned")
            throw new InvalidDataException("Finite UInt16 evidence input/output type does not match the admitted unsigned 16-to-8 relation.");

        StudioArtifactInspection sourceMapIndex = FindUniqueArtifact(session.Artifacts,
            "csharp-hls-source-hwir-design-index", StudioArtifactKind.CandidateRunProvenance);
        if (!string.Equals(SnapshotDirectory(sourceMapIndex.Artifact.RelativePath), proofDirectory, StringComparison.Ordinal) ||
            !DigestEquals(DigestField(proofHwir, "sourceMappingSha256"), sourceMapIndex.ActualSha256))
            throw new InvalidDataException("Finite UInt16 evidence does not bind the preserved pre-attach source design index.");
        string? preservedIndexDirectory = proofDirectory;
        CheckArtifact(session, new("csharp-hls-source-hwir-design-index", sourceMapIndex.ActualSha256),
            StudioArtifactKind.CandidateRunProvenance, ref preservedIndexDirectory);
        byte[] oldIndexBytes = ReadInspectionBytes(sourceMapIndex, 2 * 1024 * 1024, "preserved source design index");
        using JsonDocument oldIndexDoc = JsonDocument.Parse(oldIndexBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement oldRoot = oldIndexDoc.RootElement.GetProperty("roots").EnumerateArray()
            .SingleOrDefault(item => Text(item, "rootId", 128) == rootId);
        if (oldRoot.ValueKind != JsonValueKind.Object || Text(oldRoot, "sourceHwirMappingStatus", 32) != "Partial" ||
            !oldRoot.TryGetProperty("sourceHwirMappings", out JsonElement oldRows) || oldRows.ValueKind != JsonValueKind.Array ||
            !oldRows.EnumerateArray().Any(row => Text(row, "sourcePath", 512) == Text(source, "path", 512) &&
                DigestEquals(DigestField(row, "sourceSha256"), DigestField(source, "sha256")) &&
                DigestEquals(DigestField(row, "sourceIdentitySha256"), DigestField(source, "symbolIdentitySha256")) &&
                Text(row, "sourceRole", 32) == "Primary" && Text(row, "hwirElementId", 512) == Text(proofHwir, "outputDriverId", 512)))
            throw new InvalidDataException("Finite UInt16 evidence source identity is not present in the preserved source-to-HWIR mapping.");
        string[] oldRowTexts = oldRows.EnumerateArray().Select(row => row.GetRawText()).Order(StringComparer.Ordinal).ToArray();
        if (!oldRowTexts.SequenceEqual(FindRootMappingRows(session, designIndexPin, rootId), StringComparer.Ordinal))
            throw new InvalidDataException("Finite UInt16 attachment changed the preserved source-to-HWIR mapping rows.");

        string sourcePath = Text(source, "path", 512), sourceSha = DigestField(source, "sha256");
        IReadOnlyDictionary<string, string> capturedTexts = session.CapturedSourceTexts ??
            throw new InvalidDataException("Loaded publication has no captured source text for finite UInt16 proof validation.");
        StudioCapturedSourceFile[] sourceFiles = (session.SourceInventory?.CapturedSourceFiles ?? [])
            .Where(item => item.RelativePath == sourcePath && DigestEquals(item.Sha256, sourceSha)).Take(2).ToArray();
        StudioArtifactInspection sourceInventoryArtifact = session.Artifacts.Single(item =>
            item.Artifact.Id == sourceInventory.ArtifactId && item.Artifact.Kind == StudioArtifactKind.SourceInventory);
        if (!DigestEquals(sourceInventoryArtifact.ActualSha256, sourceInventory.Sha256) ||
            sourceFiles.Length != 1 || !capturedTexts.TryGetValue(sourceFiles[0].Path, out string? sourceText) || sourceText is null)
            throw new InvalidDataException("Finite UInt16 proof source path or captured bytes are stale.");
        int declarationStart = Integer(source, "declarationStart"), declarationLength = Integer(source, "declarationLength");
        if (declarationStart < 0 || declarationLength < 1 || declarationStart + declarationLength > sourceText.Length ||
            !DigestEquals(Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sourceText.Substring(declarationStart, declarationLength)))),
                DigestField(source, "declarationSha256")) || !Digest(DigestField(source, "symbolIdentitySha256")))
            throw new InvalidDataException("Finite UInt16 proof declaration span or source identity is invalid.");

        ValidateCanonicalHwirOutputTrace(session, hwirPin, proofHwir, source, selected.CanonicalHwirSha256);
        StudioCSharpHlsRtlLocation? location = selected.ExactRtlLocation;
        if (location is null || location.SourcePath != sourcePath || location.HwirOutputNodeId != Text(proofHwir, "outputDriverId", 512) ||
            location.RtlModule != Text(proofRtl, "module", 128) || location.RtlSignal != Text(rtlOutput, "port", 32) ||
            location.RtlLine != Integer(rtlOutput, "line") || location.RtlColumn != Integer(rtlOutput, "column"))
            throw new InvalidDataException("Finite UInt16 proof endpoints differ from the validated RTL location map.");

        if (Text(verifier, "name", 64) != "verify-exhaustive.ps1" || Text(verifier, "version", 64) != "finite-u16-hwir-rtl-v1" ||
            Text(verifier, "dotnetSdk", 32) != "11.0.100" || Text(verifier, "iverilog", 32) != "12.0" ||
            !Digest(DigestField(verifier, "scriptSha256")) || !Digest(DigestField(verifier, "vvpSha256")) ||
            Text(equivalence, "relation", 128) != "captured-source-to-canonical-HWIR-to-selected-RTL-output" ||
            Text(equivalence, "status", 16) != "PASS" || Text(equivalence, "inputDomain", 64) != "All UInt16 input values 0x0000–0xffff" ||
            Integer(equivalence, "vectors") != 65536)
            throw new InvalidDataException("Finite UInt16 proof verifier identity or exhaustive relation is unsupported.");
        JsonElement sourceToHwir = equivalence.GetProperty("sourceToHwir"), hwirToRtl = equivalence.GetProperty("hwirToRtl"),
            mutant = equivalence.GetProperty("mutant");
        CheckExactObject(sourceToHwir, "status", "logSha256"); CheckExactObject(hwirToRtl, "status", "logSha256");
        CheckExactObject(mutant, "status", "detectedAt", "negativeLogSha256");
        if (Text(sourceToHwir, "status", 16) != "PASS" || Text(hwirToRtl, "status", 16) != "PASS" ||
            Text(mutant, "status", 16) != "DETECTED" || Text(mutant, "detectedAt", 32) != "0x0080" ||
            !Digest(DigestField(sourceToHwir, "logSha256")) || !Digest(DigestField(hwirToRtl, "logSha256")) ||
            !Digest(DigestField(mutant, "negativeLogSha256")))
            throw new InvalidDataException("Finite UInt16 proof positive or width-mutant evidence is incomplete.");

        string[] requiredFiles = ["candidate-rtl.sv", "canonical-hwir.json", "source-expected.mem", "hwir-expected.mem",
            "tb.sv", "source-hwir.log", "hwir-rtl.log", "rtl-mutant.sv", "rtl-mutant.log", "verify-exhaustive.ps1"];
        JsonElement files = equivalence.GetProperty("files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() != requiredFiles.Length)
            throw new InvalidDataException("Finite UInt16 proof file inventory is incomplete or oversized.");
        Dictionary<string, byte[]> payloads = new(StringComparer.Ordinal);
        string? attachedProofDirectory = proofDirectory;
        for (int i = 0; i < requiredFiles.Length; i++)
        {
            JsonElement file = files[i]; CheckExactObject(file, "path", "sha256");
            string path = Text(file, "path", 128);
            if (path != requiredFiles[i]) throw new InvalidDataException("Finite UInt16 proof support-file order or name is unsupported.");
            StudioCSharpHlsPublicationArtifactPin filePin = new("csharp-hls-source-hwir-rtl-proof-" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture),
                DigestField(file, "sha256"));
            CheckArtifact(session, filePin, StudioArtifactKind.CandidateRunProvenance, ref attachedProofDirectory);
            byte[] content = ReadArtifactBytes(session, filePin, StudioArtifactKind.CandidateRunProvenance);
            if (content.Length > 16 * 1024 * 1024 || !DigestEquals(Convert.ToHexString(SHA256.HashData(content)), filePin.Sha256))
                throw new InvalidDataException("Finite UInt16 support file is corrupt or exceeds its bound: " + path);
            payloads.Add(path, content);
        }
        if (payloads["source-expected.mem"].Length != 262144 || payloads["hwir-expected.mem"].Length != 262144 ||
            !payloads["source-expected.mem"].AsSpan().SequenceEqual(payloads["hwir-expected.mem"]) ||
            !DigestEquals(DigestField(files[0], "sha256"), selected.RtlSha256) ||
            !DigestEquals(DigestField(files[1], "sha256"), hwirPin.Sha256) ||
            !DigestEquals(DigestField(files[5], "sha256"), DigestField(sourceToHwir, "logSha256")) ||
            !DigestEquals(DigestField(files[6], "sha256"), DigestField(hwirToRtl, "logSha256")) ||
            !DigestEquals(DigestField(files[8], "sha256"), DigestField(mutant, "negativeLogSha256")) ||
            !DigestEquals(DigestField(files[9], "sha256"), DigestField(verifier, "scriptSha256")))
            throw new InvalidDataException("Finite UInt16 vectors or semantic support-file pins do not match the evidence roles.");
        string sourceLog = new System.Text.UTF8Encoding(false, true).GetString(payloads["source-hwir.log"]);
        string rtlLog = new System.Text.UTF8Encoding(false, true).GetString(payloads["hwir-rtl.log"]);
        string mutantLog = new System.Text.UTF8Encoding(false, true).GetString(payloads["rtl-mutant.log"]);
        if (!sourceLog.Contains("PASS 65536/65536 values", StringComparison.Ordinal) ||
            !rtlLog.Contains("PASS 65536/65536 values", StringComparison.Ordinal) ||
            !mutantLog.Contains("DETECTED at 0x0080", StringComparison.Ordinal))
            throw new InvalidDataException("Finite UInt16 proof logs do not establish exhaustive comparisons and the declared width-mutant detection.");
        string candidateRtl = new System.Text.UTF8Encoding(false, true).GetString(payloads["candidate-rtl.sv"]);
        string mutantRtl = new System.Text.UTF8Encoding(false, true).GetString(payloads["rtl-mutant.sv"]);
        const string expectedSlice = "value[7:0]";
        if (System.Text.RegularExpressions.Regex.Matches(candidateRtl, System.Text.RegularExpressions.Regex.Escape(expectedSlice)).Count != 1 ||
            mutantRtl != candidateRtl.Replace(expectedSlice, "value[6:0]", StringComparison.Ordinal))
            throw new InvalidDataException("Finite UInt16 negative proof is not the declared low-byte width mutant.");

        JsonElement pins = proof.GetProperty("artifactPins");
        string[] names = ["request", "capture", "producer-image", "producer-source-snapshot", "snapshot", "companion",
            "source", "canonical-hwir", "rtl", "source-mapping-index", "verifier-script"];
        string?[] digests = [requestSha, captureSha, producerImageSha, producerSourceSha, snapshotSha, companionSha,
            DigestField(source, "sha256"), hwirPin.Sha256, selected.RtlSha256, DigestField(proofHwir, "sourceMappingSha256"), DigestField(verifier, "scriptSha256")];
        if (pins.ValueKind != JsonValueKind.Array || pins.GetArrayLength() != names.Length)
            throw new InvalidDataException("Finite UInt16 evidence artifact pin inventory has an unsupported size.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonElement pin in pins.EnumerateArray())
        {
            CheckExactObject(pin, "name", "sha256");
            string name = Text(pin, "name", 64);
            int index = Array.IndexOf(names, name);
            if (index < 0 || !seen.Add(name) || digests[index] is null || !DigestEquals(DigestField(pin, "sha256"), digests[index]))
                throw new InvalidDataException("Finite UInt16 evidence artifact pin is absent, duplicated, or stale: " + name);
        }
    }

    private static void ValidatePortArray(JsonElement ports, bool rtl)
    {
        if (ports.ValueKind != JsonValueKind.Array || ports.GetArrayLength() > 64)
            throw new InvalidDataException("Source/HWIR/RTL proof port array is malformed.");
        foreach (JsonElement port in ports.EnumerateArray()) ValidatePortObject(port, rtl);
    }

    // Studio validates the bounded envelope and its claim bindings here. Cryptographic
    // authentication is performed by Core at attach time against its explicitly pinned key.
    private static void ValidateVerifierAttestationEnvelope(JsonElement proof, JsonElement source,
        JsonElement hwir, JsonElement rtl, JsonElement verifier, JsonElement equivalence,
        string requestSha, string? captureSha, string producerImageSha, string producerSourceSha)
    {
        string encoded = Text(proof, "verifierAttestationBase64", 24 * 1024);
        byte[] bytes;
        try { bytes = Convert.FromBase64String(encoded); }
        catch (FormatException ex) { throw new InvalidDataException("Verifier attestation envelope is not valid base64.", ex); }
        if (bytes.Length is < 128 or > 16 * 1024)
            throw new InvalidDataException("Verifier attestation envelope exceeds its byte bound.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 4 });
        JsonElement attestation = document.RootElement;
        CheckUnique(attestation);
        CheckExactObject(attestation, "schema", "keyId", "requestSha256", "captureSha256", "producerImageSha256",
            "producerSourceSnapshotSha256", "sourceSha256", "canonicalHwirSha256", "validatorDigest", "rtlSha256",
            "verifierScriptSha256", "toolIdentitySha256", "positiveSourceToHwirLogSha256", "positiveHwirToRtlLogSha256",
            "negativeMutantLogSha256", "vectorCount", "result", "issuedUtc", "signatureBase64");
        JsonElement sourceToHwir = equivalence.GetProperty("sourceToHwir");
        JsonElement hwirToRtl = equivalence.GetProperty("hwirToRtl");
        if (Text(attestation, "schema", 96) != "circuitweave.csharp-hls-independent-verifier-attestation/v1" ||
            Text(attestation, "keyId", 128).Length == 0 || Text(attestation, "result", 16) != "PASS" ||
            !DigestEquals(DigestField(attestation, "requestSha256"), requestSha) ||
            !DigestEquals(DigestField(attestation, "captureSha256"), captureSha) ||
            !DigestEquals(DigestField(attestation, "producerImageSha256"), producerImageSha) ||
            !DigestEquals(DigestField(attestation, "producerSourceSnapshotSha256"), producerSourceSha) ||
            !DigestEquals(DigestField(attestation, "sourceSha256"), DigestField(source, "sha256")) ||
            !DigestEquals(DigestField(attestation, "canonicalHwirSha256"), DigestField(hwir, "artifactSha256")) ||
            !DigestEquals(DigestField(attestation, "validatorDigest"), DigestField(hwir, "validatorDigest")) ||
            !DigestEquals(DigestField(attestation, "rtlSha256"), DigestField(rtl, "artifactSha256")) ||
            !DigestEquals(DigestField(attestation, "verifierScriptSha256"), DigestField(verifier, "scriptSha256")) ||
            !Digest(DigestField(attestation, "toolIdentitySha256")) ||
            !DigestEquals(DigestField(attestation, "positiveSourceToHwirLogSha256"), DigestField(sourceToHwir, "logSha256")) ||
            !DigestEquals(DigestField(attestation, "positiveHwirToRtlLogSha256"), DigestField(hwirToRtl, "logSha256")) ||
            !DigestEquals(DigestField(attestation, "negativeMutantLogSha256"), DigestField(equivalence.GetProperty("mutant"), "negativeLogSha256")) ||
            !attestation.GetProperty("vectorCount").TryGetInt32(out int vectors) || vectors != 65536 ||
            !DateTimeOffset.TryParse(Text(attestation, "issuedUtc", 64), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out _) ||
            !ValidSignatureEnvelope(Text(attestation, "signatureBase64", 512)))
            throw new InvalidDataException("Verifier attestation envelope claims do not match the bounded proof evidence.");
    }

    private static bool ValidSignatureEnvelope(string value)
    {
        try { byte[] signature = Convert.FromBase64String(value); return signature.Length is >= 64 and <= 80; }
        catch (FormatException) { return false; }
    }

    private static void ValidatePortObject(JsonElement port, bool rtl)
    {
        if (rtl) CheckExactObject(port, "sourceName", "port", "width", "signedness", "line", "column");
        else CheckExactObject(port, "name", "width", "signedness");
        string name = Text(port, rtl ? "port" : "name", 128);
        string signedness = Text(port, "signedness", 16);
        if (name.Length == 0 || Integer(port, "width") is < 1 or > 4096 || signedness is not ("signed" or "unsigned") ||
            rtl && Text(port, "sourceName", 128).Length == 0)
            throw new InvalidDataException("Source/HWIR/RTL proof port width or signedness is invalid.");
    }

    private static void ValidateProofArtifactPins(JsonElement proof, string requestSha, string? captureSha,
        string producerImageSha, string producerSourceSha, string snapshotSha, string companionSha,
        string sourceSha, string hwirSha, string rtlSha, string sourceMapSha)
    {
        JsonElement pins = proof.GetProperty("artifactPins");
        string?[] values = [requestSha, captureSha, producerImageSha, producerSourceSha, snapshotSha,
            companionSha, sourceSha, hwirSha, rtlSha, sourceMapSha,
            DigestField(proof.GetProperty("verifier"), "scriptSha256")];
        string[] names = ["request", "capture", "producer-image", "producer-source-snapshot", "snapshot",
            "companion", "source", "canonical-hwir", "rtl", "source-mapping-index", "verifier-script"];
        if (pins.ValueKind != JsonValueKind.Array || pins.GetArrayLength() != names.Length)
            throw new InvalidDataException("Source/HWIR/RTL proof artifact pin inventory is not the exact v1 inventory.");
        Dictionary<string, string?> expected = names.Zip(values).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal);
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonElement pin in pins.EnumerateArray())
        {
            CheckExactObject(pin, "name", "sha256");
            string name = Text(pin, "name", 64), sha = DigestField(pin, "sha256");
            if (!expected.TryGetValue(name, out string? expectedSha) || !seen.Add(name) || expectedSha is null ||
                !DigestEquals(sha, expectedSha))
                throw new InvalidDataException("Source/HWIR/RTL proof artifact pin is absent, duplicated, or stale: " + name);
        }
    }

    private static void ValidateCanonicalHwirOutputTrace(StudioWorkspaceSession session,
        StudioCSharpHlsPublicationArtifactPin hwirPin, JsonElement proofHwir, JsonElement source,
        string? canonicalHwirSha)
    {
        if (!DigestEquals(canonicalHwirSha, hwirPin.Sha256))
            throw new InvalidDataException("Canonical HWIR digest differs from the selected root artifact bytes.");
        byte[] bytes = ReadArtifactBytes(session, hwirPin, StudioArtifactKind.HardwareIr);
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement raw = doc.RootElement;
        if (Text(raw, "domain", 128) != "CircuitWeave/HWIR/canonical/v1" || Text(raw, "topModule", 128) != Text(proofHwir, "module", 128))
            throw new InvalidDataException("Pinned canonical HWIR has an unsupported domain or top module.");
        JsonElement[] modules = raw.GetProperty("modules").EnumerateArray().Where(item => Text(item, "id", 128) == Text(proofHwir, "module", 128)).Take(2).ToArray();
        if (modules.Length != 1) throw new InvalidDataException("Pinned canonical HWIR module is absent or ambiguous.");
        JsonElement module = modules[0];
        string driverId = Text(proofHwir, "outputDriverId", 512);
        string outputNode = Text(proofHwir, "outputValueNodeId", 128);
        string outputPort = Text(proofHwir.GetProperty("outputPort"), "name", 128);
        string moduleId = Text(module, "id", 128);
        if (driverId != moduleId + ":out_driver")
            throw new InvalidDataException("Proof output driver does not identify the canonical HWIR output driver.");
        JsonElement[] drivers = module.GetProperty("nodes").EnumerateArray().Where(item =>
            Text(item, "kind", 32) == "drive" && Text(item, "id", 128) == "out_driver" &&
            Text(item, "outputPort", 128) == outputPort).Take(2).ToArray();
        if (drivers.Length != 1 || Text(drivers[0], "value", 128) != outputNode)
            throw new InvalidDataException("Pinned canonical HWIR output driver does not drive the proof's output value node.");
        JsonElement[] values = module.GetProperty("nodes").EnumerateArray().Where(item => Text(item, "id", 128) == outputNode).Take(2).ToArray();
        if (values.Length != 1 || Text(values[0], "kind", 32) != "op" || Text(values[0], "opcode", 32) != "bitcast" ||
            Integer(values[0].GetProperty("resultType"), "width") != Integer(proofHwir.GetProperty("outputPort"), "width") ||
            Text(values[0].GetProperty("resultType"), "signedness", 16).ToLowerInvariant() != Text(proofHwir.GetProperty("outputPort"), "signedness", 16))
            throw new InvalidDataException("Pinned canonical HWIR output value node is absent or differs from the proved output type.");
        JsonElement origin = values[0].GetProperty("origin");
        if (Text(origin, "path", 512) != Text(source, "path", 512) || Text(origin, "member", 256) != "GetLow" ||
            !DigestEquals(Text(origin, "identityDigest", 64), DigestField(source, "symbolIdentitySha256")))
            throw new InvalidDataException("Pinned canonical HWIR output value node is not attributed to the selected source symbol.");
    }

    private static void ValidateProofSupportRoles(Dictionary<string, string> files, Dictionary<string, byte[]> fileBytes, JsonElement proof,
        StudioCSharpHlsRoot selected, StudioCSharpHlsPublicationArtifactPin hwirPin)
    {
        string[] expected = ["candidate-rtl.sv", "getlow-miter.sv", "hwir-reference.sv", "low-7-mutant.sv",
            "mutant-model.log", "mutant-model.ys", "mutant-verify.log", "mutant-verify.ys", "positive.log",
            "positive.ys", "verify-csharp-hls-add-rtl.py"];
        if (files.Count != expected.Length || expected.Any(path => !files.ContainsKey(path)))
            throw new InvalidDataException("Source/HWIR/RTL proof support file list is not the exact v1 set.");
        JsonElement eq = proof.GetProperty("equivalence"), verifier = proof.GetProperty("verifier");
        JsonElement hwir = proof.GetProperty("hwir"), rtl = proof.GetProperty("rtl");
        if (!DigestEquals(files["candidate-rtl.sv"], selected.RtlSha256) ||
            !DigestEquals(files["hwir-reference.sv"], DigestField(eq, "referenceSha256")) ||
            !DigestEquals(files["getlow-miter.sv"], DigestField(eq, "harnessSha256")) ||
            !DigestEquals(files["positive.log"], DigestField(eq, "positiveLogSha256")) ||
            !DigestEquals(files["positive.log"], DigestField(eq, "proofLogSha256")) ||
            !DigestEquals(files["positive.log"], DigestField(eq.GetProperty("mutant"), "positiveLogSha256")) ||
            !DigestEquals(files["mutant-verify.log"], DigestField(eq.GetProperty("mutant"), "negativeLogSha256")) ||
            !DigestEquals(files["verify-csharp-hls-add-rtl.py"], DigestField(verifier, "scriptSha256")) ||
            !DigestEquals(DigestField(hwir, "artifactSha256"), hwirPin.Sha256) ||
            !DigestEquals(DigestField(rtl, "artifactSha256"), selected.RtlSha256))
            throw new InvalidDataException("Source/HWIR/RTL proof semantic role hashes do not match their pinned files and artifacts.");
        string positiveLog = new System.Text.UTF8Encoding(false, true).GetString(fileBytes["positive.log"]);
        string mutantVerifyLog = new System.Text.UTF8Encoding(false, true).GetString(fileBytes["mutant-verify.log"]);
        string mutantModelLog = new System.Text.UTF8Encoding(false, true).GetString(fileBytes["mutant-model.log"]);
        string counterexample = Text(eq.GetProperty("mutant"), "counterexample", 256);
        if (counterexample.Length != 16 || !counterexample.StartsWith("value=0x", StringComparison.Ordinal) ||
            !counterexample.AsSpan(8).ToString().All(Uri.IsHexDigit) ||
            !uint.TryParse(counterexample.AsSpan(8), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out uint witness))
            throw new InvalidDataException("Source/HWIR/RTL proof mutant counterexample is not a bounded value witness.");
        if (!positiveLog.Contains("SAT proof finished - no model found: SUCCESS!", StringComparison.Ordinal) ||
            !mutantVerifyLog.Contains("proof did fail", StringComparison.OrdinalIgnoreCase) ||
            !mutantModelLog.Contains("SAT proof finished - model found: FAIL!", StringComparison.Ordinal) ||
            !System.Text.RegularExpressions.Regex.IsMatch(mutantModelLog,
                "(?m)^\\s*\\\\value\\s+" + witness.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                "\\s+" + witness.ToString("x", System.Globalization.CultureInfo.InvariantCulture) + "\\s+",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            throw new InvalidDataException("Source/HWIR/RTL proof logs do not contain the claimed positive proof and detected mutant witness.");
    }

    private static string[] FindRootMappingRows(StudioWorkspaceSession session,
        StudioCSharpHlsPublicationArtifactPin designIndex, string rootId)
    {
        byte[] bytes = ReadArtifactBytes(session, designIndex, StudioArtifactKind.CandidateRunProvenance);
        using JsonDocument doc = JsonDocument.Parse(bytes);
        JsonElement root = doc.RootElement.GetProperty("roots").EnumerateArray()
            .Single(item => Text(item, "rootId", 128) == rootId);
        return root.GetProperty("sourceHwirMappings").EnumerateArray().Select(x => x.GetRawText())
            .Order(StringComparer.Ordinal).ToArray();
    }

    private static StudioArtifactInspection FindUniqueArtifact(IReadOnlyList<StudioArtifactInspection> artifacts,
        string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] matches = artifacts.Where(item => item.Artifact.Id == id && item.Artifact.Kind == kind).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidDataException("Expected exactly one artifact: " + id);
    }

    private static byte[] ReadInspectionBytes(StudioArtifactInspection artifact, int maxBytes, string description)
    {
        using FileStream stream = new(artifact.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 || stream.Length > maxBytes || stream.Length != artifact.ActualSize)
            throw new InvalidDataException(description + " changed or exceeds its byte bound.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (!DigestEquals(Convert.ToHexString(SHA256.HashData(bytes)), artifact.ActualSha256))
            throw new InvalidDataException(description + " differs from the admitted artifact SHA.");
        return bytes;
    }

    private static void CheckExactObject(JsonElement value, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal);
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Any(item => !expected.Contains(item.Name)) ||
            expected.Any(name => !value.TryGetProperty(name, out _)))
            throw new InvalidDataException("Source/HWIR/RTL proof contains unknown or missing fields.");
    }

    private static int Integer(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item) &&
        item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int result) ? result :
        throw new InvalidDataException("Source/HWIR/RTL proof integer is invalid: " + name);

    private static void CheckArtifact(StudioWorkspaceSession session, StudioCSharpHlsPublicationArtifactPin pin,
        StudioArtifactKind kind, ref string? snapshotDirectory)
    {
        StudioArtifactInspection[] inspected = session.Artifacts.Where(item =>
            item.Artifact.Id == pin.ArtifactId && item.Artifact.Kind == kind).Take(2).ToArray();
        StudioArtifactReference[] manifest = session.Project.Artifacts.Where(item =>
            item.Id == pin.ArtifactId && item.Kind == kind).Take(2).ToArray();
        if (inspected.Length != 1 || manifest.Length != 1 || !inspected[0].HasDeclaredDigest ||
            !DigestEquals(inspected[0].ActualSha256, pin.Sha256) ||
            !DigestEquals(inspected[0].Artifact.Sha256, pin.Sha256) ||
            inspected[0].Artifact.ByteLength != inspected[0].ActualSize ||
            manifest[0] != inspected[0].Artifact)
            throw new InvalidDataException("C# HLS publication evidence does not identify one exact loaded artifact: " + pin.ArtifactId);
        string relative = inspected[0].Artifact.RelativePath;
        string directory = SnapshotDirectory(relative);
        if (!string.Equals(snapshotDirectory, directory, StringComparison.Ordinal))
            throw new InvalidDataException("C# HLS evidence artifact links cross immutable Studio snapshots.");
    }

    private static byte[] ReadArtifactBytes(StudioWorkspaceSession session,
        StudioCSharpHlsPublicationArtifactPin pin, StudioArtifactKind kind)
    {
        StudioArtifactInspection inspected = session.Artifacts.Single(item =>
            item.Artifact.Id == pin.ArtifactId && item.Artifact.Kind == kind);
        using FileStream stream = new(inspected.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 or > MaximumSourceArtifactsBytes || stream.Length != inspected.ActualSize)
            throw new InvalidDataException("C# HLS source evidence artifact changed or exceeds its bound: " + pin.ArtifactId);
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (!DigestEquals(Convert.ToHexString(SHA256.HashData(bytes)), pin.Sha256))
            throw new InvalidDataException("C# HLS source evidence artifact changed after the Studio loader admitted it: " + pin.ArtifactId);
        return bytes;
    }

    /// <summary>Verifies the manifest-pinned inventory/captured-bytes relationship before either artifact is used as producer evidence.</summary>
    public static void ValidateSourceArtifactBindings(ReadOnlyMemory<byte> inventoryBytes, ReadOnlyMemory<byte> capturedBytes,
        string inventorySha256, string? expectedCaptureSha256)
    {
        if (expectedCaptureSha256 is not null && !Digest(expectedCaptureSha256))
            throw new InvalidDataException("C# HLS publication capture SHA-256 is invalid.");
        if (!Digest(inventorySha256) || !DigestEquals(Convert.ToHexString(SHA256.HashData(inventoryBytes.Span)), inventorySha256))
            throw new InvalidDataException("C# HLS source-inventory bytes differ from their publication pin.");
        using JsonDocument inventoryDocument = JsonDocument.Parse(inventoryBytes,
            new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32 });
        using JsonDocument capturedDocument = JsonDocument.Parse(capturedBytes,
            new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
        JsonElement inventory = inventoryDocument.RootElement;
        JsonElement captured = capturedDocument.RootElement;
        CheckUnique(inventory);
        CheckUnique(captured);
        if (inventory.ValueKind != JsonValueKind.Object ||
            Text(inventory, "schema", 128) != "circuitweave.source-coverage-index/v1" ||
            captured.ValueKind != JsonValueKind.Object ||
            Text(captured, "schema", 96) != "circuitweave.captured-sources/v1" ||
            !DigestEquals(Text(captured, "inventorySha256", 64), inventorySha256))
            throw new InvalidDataException("C# HLS captured-source inventory identity differs from its manifest-pinned inventory artifact.");

        if (!inventory.TryGetProperty("captureVerification", out JsonElement verification) ||
            verification.ValueKind != JsonValueKind.Object ||
            !verification.TryGetProperty("rootProject", out JsonElement rootProjectValue) ||
            rootProjectValue.ValueKind != JsonValueKind.String || rootProjectValue.GetString() is not string rootProjectStatus ||
            rootProjectStatus is not ("matched" or "not-captured"))
            throw new InvalidDataException("C# HLS source inventory has no supported root-project capture status.");
        string? observedCaptureSha256 = null;
        if (verification.TryGetProperty("sourceCaptureSha256", out JsonElement captureValue) &&
            captureValue.ValueKind != JsonValueKind.Null)
        {
            if (captureValue.ValueKind != JsonValueKind.String || captureValue.GetString() is not string captureText || !Digest(captureText))
                throw new InvalidDataException("C# HLS source inventory capture SHA-256 is invalid.");
            observedCaptureSha256 = captureText;
        }
        if (expectedCaptureSha256 is null
                ? observedCaptureSha256 is not null || rootProjectStatus != "not-captured"
                : observedCaptureSha256 is null || rootProjectStatus != "matched" ||
                    !DigestEquals(expectedCaptureSha256, observedCaptureSha256))
            throw new InvalidDataException("C# HLS source inventory capture identity differs from publication evidence.");

        Dictionary<string, SourceIdentity> sourceIdentities = ReadIdentities(inventory,
            "capturedSourceFiles", 20_000, requireGeneratorFields: false);
        Dictionary<string, SourceIdentity> generatedIdentities = ReadIdentities(inventory,
            "generatedSourceFiles", 5_000, requireGeneratorFields: true, allowMissing: true);
        MatchByteRows(captured, "files", sourceIdentities);
        MatchByteRows(captured, "generatedFiles", generatedIdentities, allowMissing: true);
    }

    private sealed record SourceIdentity(string Sha256, long Length);

    private static Dictionary<string, SourceIdentity> ReadIdentities(JsonElement inventory,
        string name, int maximumCount, bool requireGeneratorFields, bool allowMissing = false)
    {
        if (!inventory.TryGetProperty(name, out JsonElement rows))
        {
            if (allowMissing) return new(StringComparer.OrdinalIgnoreCase);
            throw new InvalidDataException("C# HLS source inventory is missing " + name + ".");
        }
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > maximumCount)
            throw new InvalidDataException("C# HLS source inventory has an invalid " + name + " count.");
        Dictionary<string, SourceIdentity> result = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object ||
                !row.TryGetProperty("path", out JsonElement pathValue) || pathValue.ValueKind != JsonValueKind.String ||
                pathValue.GetString() is not string path || path.Length is < 1 or > 4096 ||
                !row.TryGetProperty("sha256", out JsonElement digestValue) || digestValue.ValueKind != JsonValueKind.String ||
                digestValue.GetString() is not string digest || !Digest(digest) ||
                !row.TryGetProperty("length", out JsonElement lengthValue) || !lengthValue.TryGetInt64(out long length) ||
                length is < 0 or > 128L * 1024 * 1024 ||
                requireGeneratorFields && (!row.TryGetProperty("generator", out JsonElement generator) || generator.ValueKind != JsonValueKind.String ||
                    !row.TryGetProperty("hintName", out JsonElement hint) || hint.ValueKind != JsonValueKind.String) ||
                !result.TryAdd(path, new(digest, length)))
                throw new InvalidDataException("C# HLS source inventory has an invalid or duplicate " + name + " row.");
        }
        return result;
    }

    private static void MatchByteRows(JsonElement captured, string name,
        Dictionary<string, SourceIdentity> identities, bool allowMissing = false)
    {
        if (!captured.TryGetProperty(name, out JsonElement rows))
        {
            if (allowMissing && identities.Count == 0) return;
            throw new InvalidDataException("C# HLS captured-source artifact is missing " + name + ".");
        }
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != identities.Count)
            throw new InvalidDataException("C# HLS captured-source " + name + " count differs from the inventory.");
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object ||
                !row.TryGetProperty("path", out JsonElement pathValue) || pathValue.ValueKind != JsonValueKind.String ||
                pathValue.GetString() is not string path || path.Length is < 1 or > 4096 || !seen.Add(path) ||
                !identities.TryGetValue(path, out SourceIdentity? identity) ||
                !row.TryGetProperty("bytes", out JsonElement bytesValue) || bytesValue.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("C# HLS captured-source " + name + " contains an unknown or malformed row.");
            byte[] data;
            try { data = bytesValue.GetBytesFromBase64(); }
            catch (FormatException ex) { throw new InvalidDataException("C# HLS captured-source " + name + " bytes are malformed.", ex); }
            if (data.LongLength != identity.Length || !DigestEquals(Convert.ToHexString(SHA256.HashData(data)), identity.Sha256))
                throw new InvalidDataException("C# HLS captured-source bytes differ from inventory: " + path);
        }
    }

    private static string SnapshotDirectory(string relative)
    {
        const string prefix = "snapshots/";
        int separator = relative.IndexOf('/', prefix.Length);
        if (!relative.StartsWith(prefix, StringComparison.Ordinal) || separator <= prefix.Length)
            throw new InvalidDataException("C# HLS evidence artifact is outside the loaded immutable snapshot directory.");
        return relative[..separator];
    }

    private static StudioCSharpHlsPublicationArtifactPin Pin(JsonElement parent, string name)
    {
        JsonElement value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 2 ||
            !value.TryGetProperty("artifactId", out JsonElement id) || id.ValueKind != JsonValueKind.String ||
            !value.TryGetProperty("sha256", out JsonElement sha) || sha.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("C# HLS publication evidence artifact pin is malformed: " + name);
        string artifactId = id.GetString()!;
        string digest = sha.GetString()!;
        if (artifactId.Length is < 1 or > 160 || artifactId.Any(ch =>
                !char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.')) || !Digest(digest))
            throw new InvalidDataException("C# HLS publication evidence artifact pin is invalid: " + name);
        return new(artifactId, digest);
    }

    private static string DigestField(JsonElement parent, string name)
    {
        string value = Text(parent, name, 64);
        RequireDigest(value, name);
        return value;
    }

    private static string Text(JsonElement parent, string name, int max) =>
        parent.GetProperty(name).ValueKind == JsonValueKind.String && parent.GetProperty(name).GetString() is { } value &&
        value.Length is > 0 && value.Length <= max
            ? value : throw new InvalidDataException("C# HLS publication evidence string is invalid: " + name);

    private static void RequireDigest(string? value, string name)
    {
        if (!Digest(value)) throw new InvalidDataException("C# HLS publication evidence digest is invalid: " + name);
    }

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool DigestEquals(string? left, string? right) => Digest(left) && Digest(right) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left!), Convert.FromHexString(right!));
    private static bool OptionalDigestEquals(string? left, string? right) => left is null || right is null
        ? left is null && right is null : DigestEquals(left, right);

    private static void CheckUnique(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (!seen.Add(property.Name)) throw new InvalidDataException("C# HLS publication evidence contains duplicate properties.");
                CheckUnique(property.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in value.EnumerateArray()) CheckUnique(item);
    }
}
