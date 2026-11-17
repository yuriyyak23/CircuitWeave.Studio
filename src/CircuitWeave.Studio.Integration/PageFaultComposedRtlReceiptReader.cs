using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded manifest-linked summary of one composed page-fault winner receipt.</summary>
public sealed record StudioPageFaultComposedRtlReceipt(string ReceiptSha256, string CandidateRtlSha256,
    string ComposedRtlArtifactSha256, string HwirSha256, string MlirSha256, string VectorsSha256,
    bool CandidateRtlDigestMatchesArtifact, int VectorCount, int RuntimeDerivedVectors,
    int ActiveGoldenRuntimeMetadataMatches, string CandidateClaim, string Qualification)
{
    public string ReceiptSchema { get; init; } = "legacy-v1 (schema field absent)";
    public bool VectorsDigestMatchesArtifact { get; init; }
}

/// <summary>Reads only the v18 receipt for its exact artifact ID set and fixed snapshot path; siblings are ignored.</summary>
public sealed class PageFaultComposedRtlReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-pagefault-delivery-composed";
    public const string ReceiptArtifactId = "composed-rtl-receipt";
    public const string CurrentReceiptSchema = "circuitweave.processor-composed-pagefault-delivery-rtl-check/v2";
    private const string Snapshot = "31f1f3012b87e86fa2d35fb103e588ec793d7773b88f02dbe19dc4a789768e05";

    public StudioPageFaultComposedRtlReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        if (receiptBytes.Length is > 0 and <= 4096)
        {
            using JsonDocument probe = JsonDocument.Parse(receiptBytes,
                new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            if (probe.RootElement.ValueKind == JsonValueKind.Object &&
                probe.RootElement.TryGetProperty("schema", out JsonElement schema) &&
                schema.ValueKind == JsonValueKind.String && schema.GetString() == CurrentReceiptSchema)
                return ReadV2(project, inspections, receiptBytes, cancellationToken);
        }
        return ReadV18(project, inspections, receiptBytes, cancellationToken);
    }

    private static StudioPageFaultComposedRtlReceipt ReadV18(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        string[] profileIds = ["active-runtime-trace", "active-scalar-memory-translation-faults",
            "active-second-stage-scalar-memory-faults", "active-second-stage-translation-fault",
            "active-translation-fault", "captured-sources", "composed-rtl-mutant", ReceiptArtifactId,
            "composed-systemverilog", "failing-address-rtl-mutant", "fault-winner-payload-mux.hwir",
            "fault-winner-payload-mux", "golden-runtime-trace", "golden-scalar-memory-translation-faults",
            "golden-second-stage-scalar-memory-faults", "golden-second-stage-translation-fault",
            "golden-translation-fault", "dot", "metadata-rtl-mutant", "hwir", "composed-mlir",
            "rtl-receipt", "runtime-comparison", "scalar-memory-translation-fault-comparison",
            "second-stage-scalar-memory-fault-comparison", "second-stage-translation-fault-comparison",
            "source-inventory-disposition", "source-inventory", "source-map", "stage-aware-fault-winner.hwir",
            "stage-aware-fault-winner", "translation-fault-rtl-mutant", "translation-fault-runtime-comparison",
            "validity-rtl-mutant", "vectors", "winner-rtl-mutant", "winner-systemverilog"];
        // v18 currently publishes 37 artifacts; keep the exact set so another profile cannot inherit this projection.
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || profileIds.Length != 37 || project.Artifacts.Count != profileIds.Length ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(profileIds))
            throw new InvalidDataException("Unsupported composed page-fault project or artifact ID profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
        {
            string[] parts = artifact.RelativePath.Replace('\\', '/').Split('/');
            if (parts.Length != 3 || parts[0] != "snapshots" || parts[1] != Snapshot ||
                parts[2].Length == 0 || parts[2] is "." or ".." || parts[2].Contains(':'))
                throw new InvalidDataException("Composed page-fault profile references an unsafe or different snapshot path.");
        }
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Composed page-fault artifacts are not a unique manifest projection.");
        if (receiptBytes.Length != 2596) throw new InvalidDataException("Composed page-fault receipt has an unexpected byte length.");

        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance,
            "composed-rtl-receipt.json", 2596);
        string receiptHash = Hash(receiptBytes.Span);
        if (receiptHash != "6a387f2629361cd35c0adaf28de08a8bf78ec4c9eb497ba288001060686ee8ae")
            throw new InvalidDataException("Composed page-fault receipt bytes differ from the surveyed receipt.");
        Link(receipt, receiptHash, receiptBytes.Length);
        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Composed page-fault receipt root must be an object.");
        Exact(root, "candidate", "candidateRtlSha256", "composedHwirSha256", "composedMlirSha256", "vectorCount",
            "runtimeDerivedVectors", "activeGoldenRuntimeMetadataMatches", "selectedScalarFieldsChecked",
            "translationFaultFieldsChecked", "translationFaultPayloadFieldFacts", "payloadFacts", "candidateOutput",
            "mutant", "mutantFailure", "metadataMutant", "metadataMutantFailure", "translationFaultMutant",
            "translationFaultMutantFailure", "derivedSemanticOutputsChecked", "derivedSemanticMutants");
        if (Text(root, "candidate", 32) != "PASS" || Text(root, "candidateOutput", 64) != "PASS vectors=298" ||
            Integer(root, "vectorCount", 298, 298) != 298 || Integer(root, "runtimeDerivedVectors", 9, 9) != 9 ||
            Integer(root, "activeGoldenRuntimeMetadataMatches", 3, 3) != 3)
            throw new InvalidDataException("Composed page-fault receipt claims are outside the surveyed profile.");
        string rtlClaim = Digest(root, "candidateRtlSha256"), hwirHash = Digest(root, "composedHwirSha256"),
            mlirHash = Digest(root, "composedMlirSha256");
        StudioArtifactInspection rtl = One(inspections, "composed-systemverilog", StudioArtifactKind.SystemVerilog,
            "composed-systemverilog", 623834);
        StudioArtifactInspection hwir = One(inspections, "hwir", StudioArtifactKind.HardwareIr,
            "processor-pagefault-delivery.hwir.json", 1618203);
        StudioArtifactInspection mlir = One(inspections, "composed-mlir", StudioArtifactKind.Mlir,
            "processor-pagefault-delivery.mlir", 274946);
        StudioArtifactInspection vectors = One(inspections, "vectors", StudioArtifactKind.CandidateRunProvenance,
            "vectors.jsonl", 7571032);
        // The receipt's candidate RTL digest is surveyed but conflicts with the v18 published output pin.
        // Retain it as an explicitly unbound producer claim; never link it to the composed RTL artifact.
        bool rtlDigestMatches = Same(rtl.Artifact.Sha256, rtlClaim) && Same(rtl.ActualSha256, rtlClaim);
        Link(rtl, "8e7cf40bfc1ba419c9db37ceec8d09e6be51dc2b4f547037d436ec79e7b8349c", 623834);
        Link(hwir, hwirHash, 1618203); Link(mlir, mlirHash, 274946);
        Link(vectors, "d137951c08f4fe7b30a35dd7a72d047fec085cfa14fe0f74f43daa80fea50834", 7571032);
        if (rtlClaim != "5eb304cf4f29d036a5bf09c5b5553ba52d3e4f9a69a413fb6a5538bb90b002e8" ||
            rtlDigestMatches || hwirHash != hwir.Artifact.Sha256 || mlirHash != mlir.Artifact.Sha256)
            throw new InvalidDataException("Composed page-fault surveyed digest relationship changed.");
        cancellationToken.ThrowIfCancellationRequested();
        return new(receiptHash, rtlClaim, rtl.ActualSha256, hwirHash, mlirHash, vectors.ActualSha256,
            rtlDigestMatches, 298, 9, 3,
            "PASS (producer-reported)",
            "INCONSISTENT producer receipt: candidateRtlSha256 does not match the published composed-systemverilog artifact; RTL association is blocked. Receipt SHA, selected artifact manifest pins, HWIR and MLIR can still be inspected. UNQUALIFIED; StructuralOnly; Formal NotRun; no C#↔HWIR↔RTL equivalence or proof. Source inventory/map, captured sources, runtime comparisons, mutants, graph and stage-aware siblings are excluded.")
        { ReceiptSchema = "legacy-v1 (schema field absent)", VectorsDigestMatchesArtifact = false };
    }

    private static StudioPageFaultComposedRtlReceipt ReadV2(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        string[] profileIds = ["active-runtime-trace", "active-scalar-memory-translation-faults",
            "active-second-stage-rebind-race", "active-second-stage-scalar-memory-faults",
            "active-second-stage-translation-fault", "active-translation-fault", "captured-sources",
            "composed-rtl-mutant", ReceiptArtifactId,
            "composed-systemverilog", "failing-address-rtl-mutant", "fault-winner-payload-mux.hwir",
            "fault-winner-payload-mux", "golden-runtime-trace", "golden-scalar-memory-translation-faults",
            "golden-second-stage-rebind-race", "golden-second-stage-scalar-memory-faults",
            "golden-second-stage-translation-fault",
            "golden-translation-fault", "dot", "metadata-rtl-mutant", "hwir", "composed-mlir",
            "rtl-receipt", "runtime-comparison", "scalar-memory-translation-fault-comparison",
            "second-stage-rebind-race-comparison", "second-stage-scalar-memory-fault-comparison",
            "second-stage-translation-fault-comparison",
            "source-inventory-disposition", "source-inventory", "source-map", "stage-aware-fault-winner.hwir",
            "stage-aware-fault-winner", "translation-fault-rtl-mutant", "translation-fault-runtime-comparison",
            "validity-rtl-mutant", "vectors", "winner-rtl-mutant", "winner-systemverilog"];
        // The known v18 publication has the same fixed snapshot and the original exact
        // 37-ID profile. Keep it accepted for its isolated v2 compatibility smoke while
        // the actual v7 publication adds these three manifest-bound rebind-race artifacts.
        string[] legacyV2ProfileIds = profileIds.Where(id => id is not (
            "active-second-stage-rebind-race" or "golden-second-stage-rebind-race" or
            "second-stage-rebind-race-comparison")).ToArray();
        bool knownProfile = project.Artifacts.Count == profileIds.Length &&
            project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(profileIds) ||
            project.Artifacts.Count == legacyV2ProfileIds.Length &&
            project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(legacyV2ProfileIds);
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || profileIds.Length != 40 || legacyV2ProfileIds.Length != 37 ||
            !knownProfile)
            throw new InvalidDataException("Unsupported composed page-fault v2 project or artifact ID profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
        {
            string[] parts = artifact.RelativePath.Replace('\\', '/').Split('/');
            if (parts.Length != 3 || parts[0] != "snapshots" || parts[1] != Snapshot ||
                parts[2].Length == 0 || parts[2] is "." or ".." || parts[2].Contains(':'))
                throw new InvalidDataException("Composed page-fault v2 profile references an unsafe or different snapshot path.");
        }
        if (inspections.Count != project.Artifacts.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Composed page-fault v2 artifacts are not a unique manifest projection.");
        if (receiptBytes.Length is < 1 or > 4096)
            throw new InvalidDataException("Composed page-fault v2 receipt exceeds its byte limit.");

        string receiptHash = Hash(receiptBytes.Span);
        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance,
            "composed-rtl-receipt.json", receiptBytes.Length);
        Link(receipt, receiptHash, receiptBytes.Length);
        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Composed page-fault v2 receipt root must be an object.");
        Exact(root, "schema", "candidate", "candidateRtlSha256", "vectorsSha256", "composedHwirSha256",
            "composedMlirSha256", "vectorCount", "runtimeDerivedVectors", "activeGoldenRuntimeMetadataMatches",
            "selectedScalarFieldsChecked", "translationFaultFieldsChecked", "translationFaultPayloadFieldFacts",
            "payloadFacts", "candidateOutput", "mutant", "mutantFailure", "metadataMutant",
            "metadataMutantFailure", "translationFaultMutant", "translationFaultMutantFailure",
            "derivedSemanticOutputsChecked", "derivedSemanticMutants");
        if (Text(root, "schema", 96) != CurrentReceiptSchema || Text(root, "candidate", 32) != "PASS" ||
            Text(root, "candidateOutput", 64) != "PASS vectors=298" || Integer(root, "vectorCount", 298, 298) != 298 ||
            Integer(root, "runtimeDerivedVectors", 9, 9) != 9 || Integer(root, "activeGoldenRuntimeMetadataMatches", 3, 3) != 3)
            throw new InvalidDataException("Composed page-fault v2 receipt claims are outside the surveyed profile.");

        string rtlClaim = Digest(root, "candidateRtlSha256"), vectorsClaim = Digest(root, "vectorsSha256"),
            hwirHash = Digest(root, "composedHwirSha256"), mlirHash = Digest(root, "composedMlirSha256");
        StudioArtifactInspection rtl = OneBounded(inspections, "composed-systemverilog", StudioArtifactKind.SystemVerilog,
            "composed-systemverilog", 4 * 1024 * 1024);
        StudioArtifactInspection vectors = OneBounded(inspections, "vectors", StudioArtifactKind.CandidateRunProvenance,
            "vectors.jsonl", 16 * 1024 * 1024);
        StudioArtifactInspection hwir = OneBounded(inspections, "hwir", StudioArtifactKind.HardwareIr,
            "processor-pagefault-delivery.hwir.json", 4 * 1024 * 1024);
        StudioArtifactInspection mlir = OneBounded(inspections, "composed-mlir", StudioArtifactKind.Mlir,
            "processor-pagefault-delivery.mlir", 2 * 1024 * 1024);
        Link(rtl, rtlClaim); Link(vectors, vectorsClaim); Link(hwir, hwirHash); Link(mlir, mlirHash);
        cancellationToken.ThrowIfCancellationRequested();
        return new(receiptHash, rtlClaim, rtl.ActualSha256, hwirHash, mlirHash, vectors.ActualSha256,
            true, 298, 9, 3, "PASS (producer-reported)",
            "V2 receipt candidate RTL and vectors SHA-256 fields match their manifest-pinned bytes. This binds bytes only; it does not authenticate the producer or establish execution, simulation fidelity, C#↔HWIR↔RTL equivalence or proof. UNQUALIFIED; StructuralOnly; Formal NotRun. Source inventory/map, captured sources, runtime comparisons, mutants, graph and stage-aware siblings are excluded.")
        { ReceiptSchema = CurrentReceiptSchema, VectorsDigestMatchesArtifact = true };
    }

    private static StudioArtifactInspection OneBounded(IReadOnlyList<StudioArtifactInspection> rows, string id,
        StudioArtifactKind kind, string name, long maxSize)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        return found.Length == 1 && found[0].Artifact.Kind == kind && Path.GetFileName(found[0].Artifact.RelativePath) == name &&
            found[0].Artifact.ByteLength is > 0 && found[0].Artifact.ByteLength <= maxSize && found[0].ActualSize <= maxSize
            ? found[0] : throw new InvalidDataException("Missing, oversized or incorrectly typed composed page-fault v2 artifact: " + id);
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id,
        StudioArtifactKind kind, string name, long size)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        return found.Length == 1 && found[0].Artifact.Kind == kind && Path.GetFileName(found[0].Artifact.RelativePath) == name &&
            found[0].Artifact.ByteLength == size ? found[0] : throw new InvalidDataException("Missing or incorrectly typed composed page-fault artifact: " + id);
    }
    private static void Link(StudioArtifactInspection row, string expected, long? size = null)
    {
        if (!row.HasDeclaredDigest || row.Artifact.ByteLength != row.ActualSize || size is not null && row.ActualSize != size ||
            !Same(row.Artifact.Sha256, expected) || !Same(row.ActualSha256, expected))
            throw new InvalidDataException("Composed page-fault output is not manifest-bound: " + row.Artifact.Id);
    }
    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal), seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!expected.Contains(property.Name) || !seen.Add(property.Name)) throw new InvalidDataException("Unknown or duplicate composed page-fault property.");
        if (seen.Count != expected.Count) throw new InvalidDataException("Incomplete composed page-fault property set.");
    }
    private static string Text(JsonElement obj, string name, int max) => obj.TryGetProperty(name, out JsonElement e) &&
        e.ValueKind == JsonValueKind.String && e.GetString() is { Length: > 0 } value && value.Length <= max && !value.Any(char.IsControl)
        ? value : throw new InvalidDataException("Invalid composed page-fault field: " + name);
    private static int Integer(JsonElement obj, string name, int min, int max) => obj.TryGetProperty(name, out JsonElement e) &&
        e.TryGetInt32(out int value) && value >= min && value <= max ? value : throw new InvalidDataException("Composed page-fault value outside bounds: " + name);
    private static string Digest(JsonElement obj, string name)
    {
        string value = Text(obj, name, 64);
        return value.Length == 64 && value.All(char.IsAsciiHexDigit) ? value.ToLowerInvariant() : throw new InvalidDataException("Invalid composed page-fault digest: " + name);
    }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
