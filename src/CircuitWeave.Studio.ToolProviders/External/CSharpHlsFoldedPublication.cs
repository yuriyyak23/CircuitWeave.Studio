using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Model.SecureArtifacts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.Integration;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed class CSharpHlsFoldedPublicationReceipt
{
    internal CSharpHlsFoldedPublicationReceipt(Guid invocation, string manifestSha256, string lineageSha256,
        string hwirSha256, string rtlSha256, string certificateSha256, string memoryMappingSha256,
        string reportSha256, StudioRamFoldedReviewIdentity reviewIdentity, byte[] reportBytes)
    {
        CompilerInvocation = invocation;
        ManifestSha256 = manifestSha256;
        LineageSha256 = lineageSha256;
        HwirSha256 = hwirSha256;
        RtlSha256 = rtlSha256;
        CertificateSha256 = certificateSha256;
        MemoryMappingSha256 = memoryMappingSha256;
        ReportSha256 = reportSha256;
        ReviewIdentity = reviewIdentity;
        ReportBytes = reportBytes;
    }

    public Guid CompilerInvocation { get; }
    public string ManifestSha256 { get; }
    public string LineageSha256 { get; }
    public string HwirSha256 { get; }
    public string RtlSha256 { get; }
    public string CertificateSha256 { get; }
    public string MemoryMappingSha256 { get; }
    public string ReportSha256 { get; }
    public string CandidateSha256 => ReviewIdentity.CandidateSha256;
    internal StudioRamFoldedReviewIdentity ReviewIdentity { get; }
    internal ReadOnlyMemory<byte> ReportBytes { get; }
}

public static partial class CSharpHlsProducerHost
{
    internal const string FoldedPublicationFormat = "ram-folded-publication-v1";
    private const string FoldedPublicationSchema = "circuitweave.ram-folded-publication/v1";

    /// <summary>Export a verified, unpublished-to-catalog folded result as a standalone bundle.</summary>
    public static async Task<string> ExportFoldedPublicationAsync(string destinationDirectory, CSharpHlsProducerRun run,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(run);
        token.ThrowIfCancellationRequested();
        if (run.FoldedPublication is not { } folded || !EqualDigest(run.HostReceipt.ManifestSha256, folded.ManifestSha256))
            throw new InvalidDataException("Export requires a verified folded publication.");
        byte[] response = run.CopyProducerResponse();
        if (response.Length is < 1 or > MaximumOutputBytesPerStream ||
            !run.HostReceipt.MatchesResponse(response))
            throw new InvalidDataException("Folded publication response changed before export.");

        string destination = SafeToolPaths.RequireCanonicalAbsolute(destinationDirectory);
        string parent = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("Choose a bundle directory.");
        PrivateWindowsToolStage.VerifyCatalogDirectory(parent);
        using SafeFileHandle parentLease = PinnedRuntimeLease.HoldStageRoot(parent);
        if (Path.Exists(destination)) throw new IOException("Choose a new folded publication destination.");
        string staging = Path.Combine(parent, ".folded-" + Guid.NewGuid().ToString("N"));
        byte[] exportRecord = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.studio.ram-folded-export/v1", status = "CandidateOnly", verification = "NotRun",
            folded.CompilerInvocation, folded.ManifestSha256, folded.LineageSha256, folded.ReportSha256,
            producerResponseSha256 = run.HostReceipt.ResponseSha256.ToLowerInvariant()
        }, JsonSerializerOptions.Web);
        string exportSha = Convert.ToHexStringLower(SHA256.HashData(exportRecord));
        using SafeFileHandle stageLease = PrivateWindowsToolStage.CreateCatalogStage(parentLease, staging);
        SafeFileHandle witness;
        try
        {
            string publicationDirectory = Path.Combine(staging, "publication");
            Directory.CreateDirectory(publicationDirectory);
            using StudioSecureFileTree source = StudioSecureFileTree.Open(Path.GetDirectoryName(run.PublicationPath)!);
            byte[] buffer = new byte[64 * 1024];
            foreach (CSharpHlsHostOutputFile file in run.HostReceipt.OutputFiles)
            {
                token.ThrowIfCancellationRequested();
                if (file.RelativePath == ".studio-publish.lock") continue;
                if (!SafeRelative(file.RelativePath)) throw new InvalidDataException("Invalid folded publication path.");
                string target = Path.Combine(publicationDirectory, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using FileStream input = source.OpenRegularRead(file.RelativePath);
                if (input.Length != file.Bytes) throw new InvalidDataException("Folded publication file changed size.");
                await using FileStream output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    65536, FileOptions.Asynchronous);
                using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long remaining = file.Bytes;
                while (remaining > 0)
                {
                    int count = (int)Math.Min(remaining, buffer.Length);
                    await input.ReadExactlyAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    hash.AppendData(buffer.AsSpan(0, count));
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    remaining -= count;
                }
                if (input.ReadByte() != -1 || !EqualDigest(Convert.ToHexStringLower(hash.GetHashAndReset()), file.Sha256))
                    throw new InvalidDataException("Folded publication file changed during export.");
            }
            async Task WriteNewAsync(string name, ReadOnlyMemory<byte> bytes)
            {
                await using FileStream file = new FileStream(Path.Combine(staging, name), FileMode.CreateNew,
                    FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
                await file.WriteAsync(bytes, token).ConfigureAwait(false);
            }
            await WriteNewAsync("producer-response.json", response).ConfigureAwait(false);
            await WriteNewAsync("folded-search-report.json", folded.ReportBytes).ConfigureAwait(false);
            await WriteNewAsync("folded-export.json", exportRecord).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            PrivateWindowsToolStage.VerifyCatalogDirectory(staging);
            witness = PinnedRuntimeLease.ObserveCatalogMove(staging);
            try
            {
                PinnedRuntimeLease.RequireCatalogDestination(witness, stageLease);
                token.ThrowIfCancellationRequested();
            }
            catch { witness.Dispose(); throw; }
        }
        catch (Exception failure)
        {
            PrivateWindowsToolStage.RemoveFailedCatalogStage(staging, stageLease, failure);
            throw;
        }
        using (witness)
        {
            stageLease.Dispose();
            Exception? moveFailure = null;
            try { Directory.Move(staging, destination); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                moveFailure = error;
            }
            try
            {
                using CancellationTokenSource recovery = new(TimeSpan.FromSeconds(15));
                using SafeFileHandle installed = PinnedRuntimeLease.HoldStageRoot(destination);
                PinnedRuntimeLease.RequireCatalogDestination(witness, installed);
                PrivateWindowsToolStage.VerifyCatalogDirectory(destination);
                async Task CheckFileAsync(string name, int maximum, string expected)
                {
                    byte[] bytes = await ReadRamCatalogFileAsync(Path.Combine(destination, name), maximum,
                        recovery.Token).ConfigureAwait(false);
                    if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), expected))
                        throw new InvalidDataException("Folded export file changed during delivery.");
                }
                await CheckFileAsync("producer-response.json", MaximumOutputBytesPerStream,
                    run.HostReceipt.ResponseSha256).ConfigureAwait(false);
                await CheckFileAsync("folded-search-report.json", 8 * 1024 * 1024, folded.ReportSha256).ConfigureAwait(false);
                OutputFile[] files = await InspectPublicationAsync(Path.Combine(destination, "publication"),
                    recovery.Token).ConfigureAwait(false);
                if (!files.Select(file => new CSharpHlsHostOutputFile(file.RelativePath, file.Bytes, file.Sha256))
                    .SequenceEqual(run.HostReceipt.OutputFiles.Where(file => file.RelativePath != ".studio-publish.lock")))
                    throw new InvalidDataException("Folded export inventory differs from the admitted publication.");
                await CheckFileAsync("folded-export.json", exportRecord.Length, exportSha).ConfigureAwait(false);
                recovery.Token.ThrowIfCancellationRequested();
                PinnedRuntimeLease.RequireCatalogDestination(witness, installed);
                return exportSha;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                    $"Folded export move unconfirmed. Record SHA-256 {exportSha}. Inspect {staging} and {destination}.",
                    moveFailure is null ? error : new AggregateException(moveFailure, error));
            }
        }
    }

    private sealed record FoldedPublicationPins(string Request, string SnapshotSha256, string Image, string Source,
        string? Capture, string Companion, StudioRamPhysicalPins Parent, string Certificate, string Mapping,
        string LoweredHwir, string ReportSha256, string SearchConstraintsSha256, ReadOnlyMemory<byte> ReportBytes);

    private sealed record FoldedExportRecord(string Schema, string Status, string Verification, Guid CompilerInvocation,
        string ManifestSha256, string LineageSha256, string ReportSha256, string ProducerResponseSha256);

    /// <summary>Recheck a pinned export against an independently pinned saved parent for diagnostic review.</summary>
    public static async Task<CSharpHlsFoldedPublicationReceipt> ReopenFoldedPublicationAsync(string directory,
        string expectedExportSha256, string parentRecordPath, string expectedParentRecordSha256, CancellationToken token)
    {
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        token.ThrowIfCancellationRequested();
        if (!Pin(expectedExportSha256) || !Pin(expectedParentRecordSha256))
            throw new InvalidDataException("Independent export and parent record pins are required.");
        directory = SafeToolPaths.RequireCanonicalAbsolute(directory);
        byte[] record = await ReadRamCatalogFileAsync(Path.Combine(directory, "folded-export.json"), 4096, token).ConfigureAwait(false);
        if (Hash(record) != expectedExportSha256)
            throw new InvalidDataException("Folded export record differs from its independent pin.");
        using JsonDocument wire = JsonDocument.Parse(record, PartialStageJson);
        if (wire.RootElement.EnumerateObject().Count() != 8 ||
            wire.RootElement.Deserialize<FoldedExportRecord>(JsonSerializerOptions.Web) is not
                { Schema: "circuitweave.studio.ram-folded-export/v1", Status: "CandidateOnly", Verification: "NotRun" } export ||
            export.CompilerInvocation == Guid.Empty || !Pin(export.ManifestSha256) || !Pin(export.LineageSha256) ||
            !Pin(export.ReportSha256) || !Pin(export.ProducerResponseSha256))
            throw new InvalidDataException("Invalid folded export record.");

        CSharpHlsSavedRamVariant saved = await OpenRamVariantAsync(parentRecordPath, token, expectedParentRecordSha256).ConfigureAwait(false);
        if (saved.FoldedParentReportSha256 != export.ReportSha256 || saved.PhysicalPins is not { } physical ||
            saved.RetainedComparisonConstraintsSha256 is not { } searchConstraints || !Pin(searchConstraints) ||
            TryReadSavedFoldedAlternative(saved) is not { CertificateSha256: { } certificate,
                MappingSha256: { } mapping, LoweredHwirSha256: { } hwir })
            throw new InvalidDataException("Folded export differs from the accepted parent selection.");
        byte[] request = await ReadRamCatalogFileAsync(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(parentRecordPath))!,
            "request.json"), MaximumRequestBytes, token).ConfigureAwait(false);
        if (!EqualDigest(Hash(request), saved.Receipt.RequestSha256))
            throw new InvalidDataException("Saved parent request changed before folded validation.");
        byte[] report = await ReadRamCatalogFileAsync(Path.Combine(directory, "folded-search-report.json"),
            8 * 1024 * 1024, token).ConfigureAwait(false);
        byte[] response = await ReadRamCatalogFileAsync(Path.Combine(directory, "producer-response.json"),
            MaximumOutputBytesPerStream, token).ConfigureAwait(false);
        if (Hash(report) != export.ReportSha256 || Hash(response) != export.ProducerResponseSha256)
            throw new InvalidDataException("Folded export report or response differs from its pinned inventory.");
        string publicationRoot = Path.Combine(directory, "publication");
        OutputFile[] files = await InspectPublicationAsync(publicationRoot, token).ConfigureAwait(false);
        OutputFile manifest = files.Single(file => file.RelativePath == "studio.project.json");
        using JsonDocument publication = ParseInspectedManifest(files);
        FoldedPublicationPins expected = new FoldedPublicationPins(saved.Receipt.RequestSha256.ToLowerInvariant(),
            saved.Architecture.SnapshotSha256, saved.Receipt.ProducerImageSha256.ToLowerInvariant(),
            saved.Receipt.ProducerSourceSnapshotSha256.ToLowerInvariant(), saved.CaptureSha256,
            ReadMemoryBirCompanionSha256(request).ToLowerInvariant(), physical, certificate, mapping, hwir,
            export.ReportSha256, searchConstraints, report);
        CSharpHlsFoldedPublicationReceipt observed = await ReadFoldedPublicationAsync(response, expected, Path.Combine(publicationRoot, "studio.project.json"),
            manifest, files, publication.RootElement, token).ConfigureAwait(false);
        if (observed.CompilerInvocation != export.CompilerInvocation || observed.ManifestSha256 != export.ManifestSha256 ||
            observed.LineageSha256 != export.LineageSha256)
            throw new InvalidDataException("Folded export receipt differs from the pinned export record.");
        token.ThrowIfCancellationRequested();
        return observed;
    }

    /// <summary>Inspect independently pinned target observations for a folded publication already rechecked by the host.</summary>
    public static Task<RamTargetReviewV1> ReadFoldedTargetReviewAsync(CSharpHlsFoldedPublicationReceipt receipt,
        string reviewPath, string reviewSha256, string constraintsSha256, string contextSha256,
        string bindingPath, string manifestPath, IReadOnlyList<string> artifactPaths, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        return ReadContextTargetReviewAsync(reviewPath, contextSha256, bindingPath, manifestPath, artifactPaths,
            bytes => RamTargetReviewV1.ReadForFoldedDiagnostic(bytes, reviewSha256, constraintsSha256, receipt.ReviewIdentity, token), token);
    }

    /// <summary>Inspect a catalog-admitted ordinary candidate using the same measurement context as a folded review.</summary>
    public static Task<RamTargetReviewV1> ReadRamTargetReviewAsync(StudioRamTargetSubject subject, StudioRamCandidateReviewPin candidate,
        string reviewPath, string reviewSha256, string constraintsSha256, string contextSha256,
        string bindingPath, string manifestPath, IReadOnlyList<string> artifactPaths, CancellationToken token) =>
        ReadContextTargetReviewAsync(reviewPath, contextSha256, bindingPath, manifestPath, artifactPaths,
            bytes => RamTargetReviewV1.ReadForAdmittedCandidate(bytes, reviewSha256, subject, constraintsSha256, candidate), token);

    private static async Task<RamTargetReviewV1> ReadContextTargetReviewAsync(string reviewPath, string contextSha256,
        string bindingPath, string manifestPath, IReadOnlyList<string> artifactPaths,
        Func<ReadOnlyMemory<byte>, RamTargetReviewV1> read, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(artifactPaths);
        token.ThrowIfCancellationRequested();
        if (contextSha256 is not { Length: 64 } || !contextSha256.All(char.IsAsciiHexDigitLower) ||
            artifactPaths.Count is < 1 or > 64)
            throw new InvalidDataException("A pinned measurement context and complete target artifact inventory are required.");
        byte[] reviewBytes = await ReadRamCatalogFileAsync(SafeToolPaths.RequireCanonicalAbsolute(reviewPath),
            RamTargetReviewV1.MaximumBytes, token).ConfigureAwait(false);
        RamTargetReviewV1 review = read(reviewBytes);
        if (review.MeasurementContextSha256 != contextSha256)
            throw new InvalidDataException("Target review differs from the independent measurement context pin.");
        byte[] binding = await ReadRamCatalogFileAsync(SafeToolPaths.RequireCanonicalAbsolute(bindingPath),
            RamTargetReviewV1.MaximumMeasurementBindingBytes, token).ConfigureAwait(false);
        review.VerifyMeasurementBinding(binding);
        byte[] manifest = await ReadRamCatalogFileAsync(SafeToolPaths.RequireCanonicalAbsolute(manifestPath),
            RamTargetReviewV1.MaximumBytes, token).ConfigureAwait(false);
        review.VerifyMeasurementManifest(manifest);
        string[] paths = artifactPaths.Select(SafeToolPaths.RequireCanonicalAbsolute).ToArray();
        await review.VerifyMeasurementArtifactsAsync(paths, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return review;
    }

    private static void ValidateFoldedPublicationCapability(byte[] bytes)
    {
        using JsonDocument document = JsonDocument.Parse(bytes, PartialStageJson);
        JsonElement root = document.RootElement;
        if (root.GetProperty("schema").GetString() != "circuitweave.ram-folded-publication-capabilities/v1" ||
            root.GetProperty("resultSchema").GetString() != FoldedPublicationSchema ||
            !root.GetProperty("exactHwirParent").GetBoolean() || root.GetProperty("status").GetString() != "CandidateOnly" ||
            root.GetProperty("verification").GetString() != "NotRun" ||
            !root.GetProperty("replayPins").EnumerateArray().Select(p => p.GetString()).SequenceEqual(
                ["--writeback-certificate-sha256", "--writeback-hwir-sha256", "--writeback-memory-mapping-sha256"]) ||
            !root.GetProperty("pointerPreconditions").EnumerateArray().Select(p => p.GetString()).SequenceEqual(
                ["--expected-manifest-sha256", "--require-missing-manifest"]))
            throw new CSharpHlsHostException(CSharpHlsHostFailure.UnsupportedCapability,
                "Pinned Core returned incompatible folded publication capabilities.");
    }

    private static Task<CSharpHlsFoldedPublicationReceipt> ReadFoldedPublicationAsync(byte[] response,
        CSharpHlsProducerRunPreview preview, CSharpHlsRamWritebackInput replay, PhysicalRamSelection parent,
        JsonElement approved, string manifestPath, OutputFile manifest, OutputFile[] files, JsonElement publication,
        CancellationToken token)
    {
        RetainedRamComparison? comparison = preview.MemoryBir?.CatalogComparison;
        if (comparison?.Report is not { } report || report.Sha256 != replay.FoldedReportSha256)
            throw new InvalidDataException("Folded publication requires its approved search report bytes.");
        StudioRamPhysicalPins physical = new StudioRamPhysicalPins(parent.Selection ?? "dedicated", parent.Metrics.BirSha256,
            parent.BirCheckpointSha256, parent.ArchitectureCheckpointSha256, parent.HwirCheckpointSha256, parent.HwirSha256);
        FoldedPublicationPins pins = new FoldedPublicationPins(preview.RequestSha256.ToLowerInvariant(), parent.SnapshotSha256,
            preview.ProducerImageSha256.ToLowerInvariant(), preview.ProducerSourceSnapshotSha256.ToLowerInvariant(),
            approved.TryGetProperty("captureSha256", out JsonElement capture) ? capture.GetString() : null,
            approved.GetProperty("companion").GetProperty("sha256").GetString()!, physical, replay.CertificateSha256!,
            replay.ApprovedMemoryMappingSha256!, replay.HwirSha256!, report.Sha256,
            comparison.ApprovedConstraintsSha256, comparison.ReportBytes);
        return ReadFoldedPublicationAsync(response, pins, manifestPath, manifest, files, publication, token);
    }

    private static async Task<CSharpHlsFoldedPublicationReceipt> ReadFoldedPublicationAsync(byte[] response,
        FoldedPublicationPins pins, string manifestPath, OutputFile manifest, OutputFile[] files, JsonElement publication,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (response.Length is < 1 or > MaximumOutputBytesPerStream)
            throw new InvalidDataException("Invalid folded publication receipt size.");
        using JsonDocument responseDocument = JsonDocument.Parse(response, PartialStageJson);
        JsonElement result = responseDocument.RootElement;
        string Value(JsonElement node, string key) => node.GetProperty(key).GetString() ??
            throw new InvalidDataException("Missing folded publication field " + key);
        string Digest(JsonElement node, string key)
        {
            string value = Value(node, key);
            return value.Length == 64 && value.All(char.IsAsciiHexDigitLower) ? value :
                throw new InvalidDataException("Invalid folded publication pin " + key);
        }
        string request = pins.Request;
        StudioRamPhysicalPins parent = pins.Parent;
        string project = "ram-folded-" + request[..24];
        if (Value(result, "schema") != FoldedPublicationSchema || Value(result, "status") != "CandidateOnly" ||
            Value(result, "publication") != "/output/workspace/studio.project.json" ||
            Value(result, "policy") != "NotEstablished" || Value(result, "verification") != "NotRun" ||
            result.GetProperty("independentlyVerified").GetBoolean() || Value(result, "projectId") != project ||
            Value(publication, "projectId") != project ||
            !Guid.TryParseExact(Value(result, "compilerInvocation"), "D", out Guid invocation) || invocation == Guid.Empty ||
            result.GetProperty("captureSha256").GetString() != pins.Capture ||
            Digest(result, "companionSha256") != pins.Companion)
            throw new InvalidDataException("Folded publication differs from its approved route.");

        (string Key, string? Pin)[] expected =
        [
            ("requestSha256", request), ("snapshotSha256", pins.SnapshotSha256),
            ("producerImageSha256", pins.Image), ("producerSourceSnapshotSha256", pins.Source),
            ("selection", parent.Selection), ("birSha256", parent.BirSha256),
            ("parentArchitectureSha256", parent.ArchitectureCheckpointSha256),
            ("parentCheckpointSha256", parent.HwirCheckpointSha256), ("parentHwirSha256", parent.HwirSha256),
            ("certificateSha256", pins.Certificate), ("mappingSha256", pins.Mapping)
        ];
        foreach ((string? key, string? pin) in expected)
            if (Value(result, key) != pin)
                throw new InvalidDataException("Folded publication differs from the approved pin " + key);
        string hwir = Digest(result, "hwirSha256");
        string rtl = Digest(result, "rtlSha256");
        string lineageSha = Digest(result, "lineageSha256");
        string manifestSha = Digest(result, "manifestSha256");
        string snapshot = Digest(result, "snapshotDigest");
        if (hwir != pins.LoweredHwir || hwir == parent.HwirSha256)
            throw new InvalidDataException("Folded publication HWIR differs from the selected lowering.");

        Dictionary<string, string> manifestPins = ValidateCompilationInventory(manifest, files, publication, result, "snapshotDigest");
        string prefix = "snapshots/" + snapshot + "/";
        StringBuilder snapshotDescriptor = new StringBuilder("CircuitWeave/StudioSnapshot/v2\n");
        OutputFile[] snapshotFiles = files.Where(file => file.RelativePath.StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(file => file.RelativePath, StringComparer.Ordinal).ToArray();
        if (snapshotFiles.Length != files.Count(file => file.RelativePath.StartsWith("snapshots/", StringComparison.Ordinal)) ||
            !snapshotFiles.Any(file => file.RelativePath == prefix + "studio.project.json"))
            throw new InvalidDataException("Folded publication contains an unexpected snapshot inventory.");
        foreach (OutputFile? file in snapshotFiles)
            snapshotDescriptor.Append(file.RelativePath.AsSpan(prefix.Length)).Append(':')
                .Append(file.Bytes.ToString(CultureInfo.InvariantCulture)).Append(':')
                .Append(file.Sha256.ToLowerInvariant()).Append('\n');
        if (Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(snapshotDescriptor.ToString()))) != snapshot)
            throw new InvalidDataException("Folded snapshot content address differs from its files.");

        JsonElement RequireArtifact(string id, string kind, string pin)
        {
            if (!manifestPins.TryGetValue(id, out string? actual) || actual != pin)
                throw new InvalidDataException("Missing folded artifact or inconsistent pin " + id);
            JsonElement row = result.GetProperty("artifacts").EnumerateArray().Single(a => Value(a, "id") == id);
            if (Value(row, "kind") != kind)
                throw new InvalidDataException("Unexpected folded artifact kind " + id);
            return row;
        }
        RequireArtifact("transition-design", "HardwareIr", hwir);
        RequireArtifact("transition-rtl", "SystemVerilog", rtl);
        RequireArtifact("ram-folded-memory-mapping", "CandidateRunProvenance", pins.Mapping);
        JsonElement lineageRow = RequireArtifact("ram-folded-lineage", "CandidateRunProvenance", lineageSha);
        long length = lineageRow.GetProperty("byteLength").GetInt64();
        if (length is < 1 or > 2 * 1024 * 1024)
            throw new InvalidDataException("Folded lineage exceeds its size bound.");
        using StudioSecureFileTree tree = StudioSecureFileTree.Open(Path.GetDirectoryName(manifestPath)!);
        await using FileStream input = tree.OpenRegularRead(Value(lineageRow, "relativePath"));
        if (input.Length != length)
            throw new InvalidDataException("Folded lineage size changed after inventory validation.");
        byte[] bytes = new byte[(int)length];
        await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (input.ReadByte() != -1 || Convert.ToHexStringLower(SHA256.HashData(bytes)) != lineageSha)
            throw new InvalidDataException("Folded lineage changed after inventory validation.");
        using JsonDocument lineageDocument = JsonDocument.Parse(bytes, PartialStageJson);
        JsonElement lineage = lineageDocument.RootElement;
        if (Value(lineage, "schema") != "circuitweave.ram-folded-lineage/v1" ||
            lineage.GetProperty("compilerInvocation").GetGuid() != invocation ||
            Value(lineage, "publication") != "CandidateOnly" || Value(lineage, "verification") != "NotRun" ||
            Digest(lineage, "loweredHwirSha256") != hwir || Digest(lineage, "rtlSha256") != rtl)
            throw new InvalidDataException("Folded lineage differs from the published invocation or artifacts.");
        foreach ((string? key, string? pin) in expected)
            if (Value(lineage, key) != pin)
                throw new InvalidDataException("Folded lineage differs from the approved pin " + key);
        JsonElement plan = lineage.GetProperty("plan");
        JsonElement certificate = lineage.GetProperty("certificate");
        string planPin = Digest(result, "planSha256");
        if (Digest(lineage, "planSha256") != planPin || Digest(certificate, "PlanSha256") != planPin ||
            Digest(plan, "BirSha256") != parent.BirSha256 ||
            Digest(plan, "ParentArchitectureSha256") != parent.ArchitectureCheckpointSha256 ||
            Digest(plan, "ParentCheckpointSha256") != parent.HwirCheckpointSha256 ||
            Digest(plan, "ParentHwirSha256") != parent.HwirSha256 ||
            FoldedContractDigest("circuitweave.ram-writeback/v1", plan) != planPin ||
            FoldedContractDigest(parent.Selection == "dedicated" ? "circuitweave.ram-writeback-certificate/v6" :
                "circuitweave.ram-writeback-certificate/v8", new { RequestSha256 = request,
                    pins.SnapshotSha256, parent.Selection, Certificate = certificate }) != pins.Certificate)
            throw new InvalidDataException("Folded lineage plan or certificate bytes differ from their pins.");
        string candidateSha = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.ram-folded-evidence-candidate/v1", compilerInvocation = invocation.ToString("D"),
            requestSha256 = request, pins.SnapshotSha256, parent.Selection, parent.BirSha256,
            parentArchitectureSha256 = parent.ArchitectureCheckpointSha256, parentCheckpointSha256 = parent.HwirCheckpointSha256,
            parentHwirSha256 = parent.HwirSha256, planSha256 = planPin, certificateSha256 = pins.Certificate,
            mappingSha256 = pins.Mapping, loweredHwirSha256 = hwir, rtlSha256 = rtl
        }, JsonSerializerOptions.Web)));
        bool resultHasCandidate = result.TryGetProperty("candidateSha256", out JsonElement resultCandidate);
        bool lineageHasCandidate = lineage.TryGetProperty("candidateSha256", out JsonElement lineageCandidate);
        if (resultHasCandidate != lineageHasCandidate || resultHasCandidate &&
            (resultCandidate.GetString() != candidateSha || lineageCandidate.GetString() != candidateSha))
            throw new InvalidDataException("Folded evidence identity differs from the verified publication lineage.");
        if (pins.ReportBytes.Length is < 1 or > 8 * 1024 * 1024)
            throw new InvalidDataException("Folded publication requires its approved search report bytes.");
        byte[] reportBytes = pins.ReportBytes.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(reportBytes)) != pins.ReportSha256)
            throw new InvalidDataException("Folded search report differs from the approved pin.");
        token.ThrowIfCancellationRequested();
        StudioRamFoldedReviewIdentity reviewIdentity = new StudioRamFoldedReviewIdentity(invocation, candidateSha, request,
            pins.SnapshotSha256, parent.BirSha256, parent.Selection, hwir, rtl, pins.SearchConstraintsSha256);
        return new(invocation, manifestSha, lineageSha, hwir, rtl, pins.Certificate,
            pins.Mapping, pins.ReportSha256, reviewIdentity, reportBytes);
    }

    private static string FoldedContractDigest(string domain, object value) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Contract = "cw/compiler-stage/v1", Domain = domain, Value = value })));
}
