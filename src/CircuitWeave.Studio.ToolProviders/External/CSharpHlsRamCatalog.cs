using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record CSharpHlsSavedRamVariant(string RootId, StudioCSharpHlsTransitionResultV1 Result,
    StudioRamArchitecture Architecture, StudioRamLoopWitness Loop, CSharpHlsHostReceipt Receipt)
{
    public string? RecordSha256 { get; internal init; }
    public string? BirCheckpointSha256 { get; init; }
    public string? CaptureSha256 { get; internal init; }
    public CSharpHlsVariantPin? BridgePin { get; internal init; }
    public string PublicationFormat { get; internal init; } = "compilation-v1";
    public StudioRamPhysicalPins? PhysicalPins { get; internal init; }
    public string? RankedReportSha256 { get; internal init; }
    public string? RankedSummary { get; internal init; }
    internal byte[]? PublishedAllocation { get; init; }
}

public static partial class CSharpHlsProducerHost
{
    private const string RamCatalogSchema = "circuitweave.studio.ram-catalog/v1";
    private sealed record RamCatalogRecord(string Schema, CSharpHlsHostReceipt Receipt,
        string? Opcode, string? Checkpoint, byte[] Response)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public CSharpHlsVariantPin? BridgePin { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PublicationFormat { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public StudioRamPhysicalPins? PhysicalPins { get; init; }
    }

    public static Task SaveRamVariantAsync(string destination, CSharpHlsProducerRun run,
        ReadOnlyMemory<byte> request, string? checkpoint, CancellationToken token,
        CSharpHlsStageCheckpoint? retainBir = null, bool retainInBridge = false) =>
        SavePinnedRamVariantAsync(destination, run, request, checkpoint, token, retainBir, retainInBridge);

    // Pin the exact catalog bytes across the save -> workspace admission boundary.
    public static async Task<string> SavePinnedRamVariantAsync(string destination, CSharpHlsProducerRun run,
        ReadOnlyMemory<byte> request, string? checkpoint, CancellationToken token,
        CSharpHlsStageCheckpoint? retainBir = null, bool retainInBridge = false)
    {
        token.ThrowIfCancellationRequested();
        if (request.Length is < 1 or > MaximumRequestBytes ||
            run.ProducerResponse.Length is < 1 or > MaximumOutputBytesPerStream)
            throw new InvalidDataException("RAM package inputs exceed the approved transport bounds.");
        if (run.RamArchitecture is not { } architecture || run.RamLoop is null)
            throw new InvalidDataException("A saved RAM variant requires allocation and loop evidence.");
        retainBir ??= run.RetainedRamBir;
        checkpoint ??= retainBir?.Sha256;
        destination = SafeToolPaths.RequireCanonicalAbsolute(destination);
        string parent = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("Choose a catalog directory.");
        PrivateWindowsToolStage.VerifyCatalogDirectory(parent);
        using var parentLease = PinnedRuntimeLease.HoldStageRoot(parent);
        string staging = Path.Combine(parent, ".ram-" + Guid.NewGuid().ToString("N"));
        bool preserveRecovery = false;
        bool published = false;
        if (Directory.Exists(destination) || File.Exists(destination) || Directory.Exists(staging))
            throw new IOException("Choose a new RAM package destination.");
        Directory.CreateDirectory(staging);
        PrivateWindowsToolStage.VerifyCatalogDirectory(staging);
        using var stageLease = PinnedRuntimeLease.HoldStageRoot(staging);
        void Publish()
        {
            token.ThrowIfCancellationRequested();
            PrivateWindowsToolStage.VerifyCatalogDirectory(staging);
            stageLease.Dispose();
            try { Directory.Move(staging, destination); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                preserveRecovery = true;
                throw new IOException($"RAM package move failed. Inspect retained staging at {staging}.", ex);
            }
            published = true;
        }

        static async Task WriteNewAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellation)
        {
            await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                64 * 1024, FileOptions.Asynchronous);
            await stream.WriteAsync(bytes, cancellation).ConfigureAwait(false);
            await stream.FlushAsync(cancellation).ConfigureAwait(false);
        }
        try
        {
            string publication = Path.Combine(staging, "publication");
            Directory.CreateDirectory(publication);
            using var sourceTree = CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureFileTree.Open(
                Path.GetDirectoryName(run.PublicationPath)!);
            foreach (var file in run.HostReceipt.OutputFiles)
            {
                token.ThrowIfCancellationRequested();
                if (!SafeRelative(file.RelativePath)) throw new InvalidDataException("Invalid RAM publication path.");
                string source = Path.Combine(Path.GetDirectoryName(run.PublicationPath)!, file.RelativePath);
                SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
                string target = Path.Combine(publication, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using var input = sourceTree.OpenRegularRead(file.RelativePath);
                if (input.Length != file.Bytes) throw new InvalidDataException("RAM publication size changed.");
                await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                byte[] buffer = new byte[64 * 1024];
                long remaining = file.Bytes;
                while (remaining > 0)
                {
                    int count = (int)Math.Min(remaining, buffer.Length);
                    await input.ReadExactlyAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    remaining -= count;
                }
                if (input.ReadByte() != -1) throw new InvalidDataException("RAM publication grew during save.");
                if (!EqualDigest(Convert.ToHexStringLower(hash.GetHashAndReset()), file.Sha256))
                    throw new InvalidDataException("RAM publication bytes changed during save.");
            }
            await WriteNewAsync(Path.Combine(staging, "request.json"), request, token).ConfigureAwait(false);
            if (run.RankedReport is { } report)
                await WriteNewAsync(Path.Combine(staging, "ranked-report.json"), report, token).ConfigureAwait(false);
            byte[] response = run.ProducerResponse.ToArray();
            using var responseDoc = JsonDocument.Parse(response, PartialStageJson);
            string publicationFormat = responseDoc.RootElement.GetProperty("schema").GetString() switch
            {
                StudioRankedPublication.Schema => "ram-compilation-v2",
                "circuitweave.ram-compilation-result/v2" => "ram-compilation-v2",
                "circuitweave.csharp-hls-compilation-result/v1" => "compilation-v1",
                _ => throw new InvalidDataException("Unsupported RAM publication result.")
            };
            if (run.RetainedPhysicalPlan is { } selectedPlan && selectedPlan.PublicationFormat != publicationFormat)
                throw new InvalidDataException("Publication differs from the selected physical plan format.");
            StudioRamPhysicalPins? physical = publicationFormat == "ram-compilation-v2" &&
                run.RetainedPhysicalPlan is { Selection: { } selection } plan
                ? new(selection, plan.Metrics.BirSha256.ToLowerInvariant(), plan.BirCheckpointSha256.ToLowerInvariant(),
                    plan.ArchitectureCheckpointSha256.ToLowerInvariant(), plan.HwirCheckpointSha256.ToLowerInvariant(),
                    plan.Metrics.HwirSha256.ToLowerInvariant()) : null;
            if (publicationFormat == "ram-compilation-v2" && physical is null)
                throw new InvalidDataException("Staged publication requires the selected physical plan.");
            var record = new RamCatalogRecord(RamCatalogSchema, run.HostReceipt, architecture.SharedOpcode,
                checkpoint, response) { PublicationFormat = publicationFormat, PhysicalPins = physical };
            string recordPath = Path.Combine(staging, "variant.cw-ram");
            byte[] metadata = JsonSerializer.SerializeToUtf8Bytes(record);
            string recordSha = Convert.ToHexStringLower(SHA256.HashData(metadata));
            await WriteNewAsync(recordPath, metadata, token).ConfigureAwait(false);
            var saved = await ReadRamRecordAsync(recordPath, token, recordSha).ConfigureAwait(false);
            if (retainBir is not null)
            {
                if (saved.BirCheckpointSha256 is not { } pin || !EqualDigest(pin, retainBir.Sha256) ||
                    retainBir.Bytes.Length is < 1 or > 64 * 1024 * 1024)
                    throw new InvalidDataException("The retained BIR checkpoint differs from the saved variant provenance.");
                byte[] frozen = retainBir.Bytes.ToArray();
                if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(frozen)), pin) ||
                    !EqualDigest(InspectRamBir(frozen)!.BoundarySha256, saved.Architecture.RamBirSha256))
                    throw new InvalidDataException("The retained BIR checkpoint bytes differ from the saved pin.");
                await WriteNewAsync(RetainedBirPath(recordPath, pin), frozen, token).ConfigureAwait(false);
                if (!retainInBridge && saved.Architecture is
                    { ArchitectureCheckpointSha256: { } arch, HwirCheckpointSha256: { } hwir })
                {
                    // Local cache only. Reuse the approved manifests, or validate the direct build's stage store.
                    var selected = run.RetainedPhysicalPlan;
                    var lineage = selected is null
                        ? await ReadRamLineageAsync(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(run.PublicationPath)!)!, "stages"),
                            pin, arch, hwir, saved.Architecture.HwirSha256, saved.Architecture.SharedOpcode,
                            64 * 1024 * 1024, token, expectedBir: saved.Architecture.RamBirSha256).ConfigureAwait(false)
                        : null;
                    await WriteNewAsync(RetainedBirPath(recordPath, arch),
                        selected?.ArchitectureManifest ?? lineage!.ArchitectureManifest, token).ConfigureAwait(false);
                    await WriteNewAsync(RetainedBirPath(recordPath, hwir),
                        selected?.HwirManifest ?? lineage!.HwirManifest, token).ConfigureAwait(false);
                }
            }
            if (retainInBridge)
            {
                var pin = await WithBridgeAsync(session => session.Retain(saved, token), token).ConfigureAwait(false);
                try
                {
                    metadata = JsonSerializer.SerializeToUtf8Bytes(record with { BridgePin = pin });
                    recordSha = Convert.ToHexStringLower(SHA256.HashData(metadata));
                    string replacement = recordPath + ".pending";
                    await WriteNewAsync(replacement, metadata, token).ConfigureAwait(false);
                    File.Move(replacement, recordPath, overwrite: true);
                    _ = await OpenRamVariantAsync(recordPath, token, recordSha).ConfigureAwait(false);

                    token.ThrowIfCancellationRequested();
                    Publish();
                }
                catch (Exception error)
                {
                    // Roll back only the unique project created by this save, never a discovered pin.
                    try { await ReleaseRamVariantAsync(saved with { BridgePin = pin }, CancellationToken.None).ConfigureAwait(false); }
                    catch (Exception cleanup)
                    {
                        preserveRecovery = true;
                        throw new IOException($"HB rollback unconfirmed for {pin.VariantProjectId} / {pin.RetentionId}. " +
                            $"Preserve the authority state and inspect the incomplete save at {staging}.", new AggregateException(error, cleanup));
                    }
                    throw;
                }
                return recordSha;
            }
            token.ThrowIfCancellationRequested();
            // Revalidate the actual files after staging, including compilation-v1
            // packages whose checkpoint addresses live in architecture lineage.
            if (physical is not null || retainBir is not null && saved.Architecture.ArchitectureCheckpointSha256 is not null)
                await ValidateRetainedPlanAsync(recordPath, saved, token).ConfigureAwait(false);
            else if (retainBir is not null)
                _ = await ReadMemoryBirCheckpointAsync(RetainedBirPath(recordPath, retainBir.Sha256),
                    retainBir.Sha256, token, saved.Architecture.RamBirSha256).ConfigureAwait(false);
            await CheckRamRecordAsync(recordPath, recordSha, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Publish();
            return recordSha;
        }
        finally
        {
            if (!published && !preserveRecovery && Directory.Exists(staging))
                PrivateWindowsToolStage.RemoveLeasedDirectory(staging, stageLease);
        }
    }

    private static string RetainedBirPath(string recordPath, string pin)
    {
        if (pin.Length != 64 || !pin.All(Uri.IsHexDigit))
            throw new InvalidDataException("Malformed retained RAM BIR checkpoint digest.");
        return Path.Combine(Path.GetDirectoryName(recordPath)!, pin.ToLowerInvariant() + ".cw-stage");
    }

    private static async Task<CSharpHlsStageCheckpoint> ReadMemoryBirCheckpointAsync(string path, string digest,
        CancellationToken token, string? expectedBir = null)
    {
        byte[] bytes = await ReadRamCatalogFileAsync(path, 64 * 1024 * 1024, token).ConfigureAwait(false);
        if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), digest))
            throw new InvalidDataException("Retained RAM BIR bytes differ from their checkpoint pin.");
        var inspected = InspectRamBir(bytes)!;
        if (expectedBir is not null && !EqualDigest(inspected.BoundarySha256, expectedBir))
            throw new InvalidDataException("Checkpoint belongs to another RAM BIR.");
        token.ThrowIfCancellationRequested();
        return new(digest.ToLowerInvariant(), bytes);
    }

    public static async Task<(ReadOnlyMemory<byte> Request, CSharpHlsStageCheckpoint Checkpoint)?>
        TryReadRetainedRamResumeInputsAsync(string recordPath, CSharpHlsSavedRamVariant variant, CancellationToken token)
    {
        if (variant.BridgePin is not null)
        {
            var authoritative = await ReacquireRamVariantAsync(variant, token).ConfigureAwait(false);
            byte[] request = await ReadRamCatalogFileAsync(Path.Combine(Path.GetDirectoryName(recordPath)!, "request.json"),
                MaximumRequestBytes, token).ConfigureAwait(false);
            if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(request)), variant.Result.RequestSha256))
                throw new InvalidDataException("Saved request changed during reacquisition.");
            await CheckRamRecordAsync(recordPath, variant.RecordSha256, token).ConfigureAwait(false);
            return (request, authoritative);
        }
        if (variant.BirCheckpointSha256 is not { } digest) return null;
        string path = RetainedBirPath(recordPath, digest);
        try { _ = File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        return await ReadRamResumeInputsAsync(recordPath, variant, path, token).ConfigureAwait(false);
    }

    public static async Task<CSharpHlsMemoryBirInput> ResumeSavedPhysicalAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStageCheckpoint bir, CancellationToken token)
    {
        var input = await ReadSavedPhysicalAsync(recordPath, saved, bir, token).ConfigureAwait(false);
        if (saved.RankedReportSha256 is not { } pin)
        {
            await CheckRamRecordAsync(recordPath, saved.RecordSha256, token).ConfigureAwait(false);
            return input;
        }
        var report = await ReadRankedReportAsync(Path.GetDirectoryName(recordPath)!, token).ConfigureAwait(false);
        if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(report)), pin))
            throw new InvalidDataException("Saved ranking changed before exact replay.");
        await CheckRamRecordAsync(recordPath, saved.RecordSha256, token).ConfigureAwait(false);
        return input with { PublishRanking = true, SavedPlan = input.SavedPlan! with
            { RankedReport = report, RankedReportSha256 = pin } };
    }

    private static Task<byte[]> ReadRankedReportAsync(string directory, CancellationToken token) =>
        ReadRamCatalogFileAsync(Path.Combine(directory, "ranked-report.json"), 8 * 1024 * 1024, token);

    private static async Task<CSharpHlsMemoryBirInput> ReadSavedPhysicalAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStageCheckpoint? bir, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var design = saved.Architecture;
        if (saved.BirCheckpointSha256 is not { } pin || bir is not null && !EqualDigest(pin, bir.Sha256) ||
            design.ArchitectureCheckpointSha256 is not { } arch || design.HwirCheckpointSha256 is not { } hwir ||
            EqualDigest(pin, arch) || EqualDigest(pin, hwir) || EqualDigest(arch, hwir))
            throw new InvalidDataException("Exact RAM lineage unavailable. Explicitly select a new BIR allocation or search.");
        string directory = Path.GetDirectoryName(SafeToolPaths.RequireCanonicalAbsolute(recordPath))!;
        Func<string, byte[]>? retained = null;
        if (saved.BridgePin is not null)
        {
            // All three checkpoint reads share the same reacquired HB receipt and run lease.
            var group = await WithBridgeAsync(session => session.OpenPhysical(saved, token), token).ConfigureAwait(false);
            bir = group.Bir;
            retained = key => key == pin ? group.Bir.Bytes.ToArray() : key == arch ? group.Architecture : group.Hwir;
        }
        RamLineage lineage;
        try
        {
            lineage = await ReadRamLineageAsync(directory, pin, arch, hwir, design.HwirSha256,
                design.SharedOpcode, 64 * 1024 * 1024, token, retained, design.RamBirSha256).ConfigureAwait(false);
        }
        catch (FileNotFoundException ex) when (saved.BridgePin is null)
        {
            throw new InvalidDataException("Local cache lacks the exact physical checkpoints. Choose a fresh allocation or search explicitly.", ex);
        }
        token.ThrowIfCancellationRequested();
        // Use the same digest-verified BIR bytes that established both graph
        // prefixes. A supplied checkpoint must agree even if its label matches.
        if (bir is not null && !bir.Bytes.Span.SequenceEqual(lineage.BirManifest) ||
            !EqualDigest(InspectRamBir(lineage.BirManifest)!.BoundarySha256, design.RamBirSha256))
            throw new InvalidDataException("RAM BIR checkpoint bytes differ from the saved lineage.");
        token.ThrowIfCancellationRequested();
        var receipt = saved.Receipt;
        return new(false, new(pin, lineage.BirManifest))
        {
            SharedOpcode = design.SharedOpcode,
            SavedPlan = new(design.RequestSha256, design.SnapshotSha256, pin, arch, hwir,
                design.Metrics, saved.Loop.LogicalMaximumEnabledEdges, saved.Loop.MaximumEnabledEdges,
                receipt.ProducerIdentitySha256, receipt.ProducerImageSha256, receipt.ProducerSourceSnapshotSha256,
                receipt.SystemRuntimeIdentitySha256, receipt.FirtoolRuntimeIdentitySha256,
                receipt.ManifestSha256, lineage.ArchitectureManifest, lineage.HwirManifest)
                { PublicationFormat = saved.PublicationFormat, Selection = saved.PhysicalPins?.Selection,
                    SavedRtlSha256 = design.RtlSha256 }
        };
    }

    private static async Task<byte[]> ReadRamCatalogFileAsync(string path, int limit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var tree = CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureFileTree.Open(Path.GetDirectoryName(path)!);
        await using var stream = tree.OpenRegularRead(Path.GetFileName(path));
        long length = stream.Length;
        if (length < 1 || length > limit) throw new InvalidDataException("Invalid RAM catalog file size.");
        byte[] bytes = new byte[checked((int)length)];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new InvalidDataException("RAM catalog file changed during read.");
        return bytes;
    }

    private static async Task ValidateRetainedPlanAsync(string path, CSharpHlsSavedRamVariant saved, CancellationToken token)
    {
        var exact = await ReadSavedPhysicalAsync(path, saved, null, token).ConfigureAwait(false);
        ValidateCheckpointAllocation(exact.PhysicalPlan!.ArchitectureManifest, saved.PublishedAllocation);
    }

    private static async Task CheckRamRecordAsync(string path, string? expected, CancellationToken token)
    {
        var bytes = await ReadRamCatalogFileAsync(path, 4 * 1024 * 1024, token).ConfigureAwait(false);
        if (expected is null || !EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), expected))
            throw new InvalidDataException("RAM package was replaced during admission. Reopen it explicitly.");
        token.ThrowIfCancellationRequested();
    }

    public static Task<CSharpHlsSavedRamVariant> OpenRamVariantAsync(string path, CancellationToken token) =>
        OpenRamVariantAsync(path, token, null);

    public static async Task<CSharpHlsSavedRamVariant> OpenRamVariantAsync(string path, CancellationToken token,
        string? expectedRecordSha256)
    {
        var saved = await ReadRamRecordAsync(path, token, expectedRecordSha256).ConfigureAwait(false);
        // Earlier packages may have an external BIR only. A present physical
        // cache must be complete, and never substitutes for HB ownership.
        bool LocalEntry(string? pin)
        {
            if (pin is null) return false;
            try { _ = File.GetAttributes(RetainedBirPath(path, pin)); return true; }
            catch (FileNotFoundException) { return false; }
        }
        if (saved.BridgePin is not null || saved.PhysicalPins is not null ||
            LocalEntry(saved.Architecture.ArchitectureCheckpointSha256) ||
            LocalEntry(saved.Architecture.HwirCheckpointSha256))
        {
            await ValidateRetainedPlanAsync(path, saved, token).ConfigureAwait(false);
        }
        else if (saved.BirCheckpointSha256 is { } bir && LocalEntry(bir))
            _ = await ReadMemoryBirCheckpointAsync(RetainedBirPath(path, bir), bir, token,
                saved.Architecture.RamBirSha256).ConfigureAwait(false);
        await CheckRamRecordAsync(path, saved.RecordSha256, token).ConfigureAwait(false);
        return saved with { PublishedAllocation = null };
    }

    private static async Task<CSharpHlsSavedRamVariant> ReadRamRecordAsync(string path, CancellationToken token, string? expectedRecordSha256 = null)
    {
        path = SafeToolPaths.RequireCanonicalAbsolute(path);
        string directory = Path.GetDirectoryName(path)!;
        byte[] metadata = await ReadRamCatalogFileAsync(path, 4 * 1024 * 1024, token).ConfigureAwait(false);
        string recordSha = Convert.ToHexStringLower(SHA256.HashData(metadata));
        if (expectedRecordSha256 is not null && !EqualDigest(recordSha, expectedRecordSha256))
            throw new InvalidDataException("RAM package changed since publication. Reopen it explicitly.");
        var record = JsonSerializer.Deserialize<RamCatalogRecord>(metadata, new JsonSerializerOptions
        {
            MaxDepth = 32, AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        }) ?? throw new InvalidDataException("Missing RAM catalog record.");
        var receipt = record.Receipt;
        if (record.Schema != RamCatalogSchema || receipt.Schema != HostReceiptSchema || receipt.ExitCode != 0 ||
            receipt.OutputFiles.Count is < 2 or > MaximumOutputFiles || receipt.OutputFiles.Any(file => file is null) ||
            new[] { receipt.RequestSha256, receipt.ProducerIdentitySha256, receipt.ProducerImageSha256,
                receipt.ProducerSourceSnapshotSha256, receipt.SystemRuntimeIdentitySha256,
                receipt.FirtoolRuntimeIdentitySha256, receipt.FirtoolSha256, receipt.ManifestSha256,
                receipt.StandardErrorSha256, receipt.StandardOutputSha256 }
                .Any(pin => pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit)) ||
            !EqualDigest(Convert.ToHexString(SHA256.HashData(record.Response)), receipt.StandardOutputSha256))
            throw new InvalidDataException("RAM catalog response pins differ.");
        byte[] request = await ReadRamCatalogFileAsync(Path.Combine(directory, "request.json"), MaximumRequestBytes, token)
            .ConfigureAwait(false);
        const string ram = "hwp-bounded-ram-1r1w-v1";
        using var requestDoc = JsonDocument.Parse(request, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        var root = requestDoc.RootElement;
        ValidateLegacyRequestVersion(root);
        if (root.GetProperty("profileId").GetString() != ram ||
            !EqualDigest(Convert.ToHexString(SHA256.HashData(request)), receipt.RequestSha256))
            throw new InvalidDataException("RAM catalog request differs from its pinned input.");
        // The managed reader checks the exact schema against the physical pins below.
        if (record.PublicationFormat is not (null or "compilation-v1" or "ram-compilation-v2"))
            throw new InvalidDataException("Unsupported saved RAM publication format.");
        if ((record.PublicationFormat == "ram-compilation-v2") != (record.PhysicalPins is not null))
            throw new InvalidDataException("Saved physical plan pins are missing or unexpected.");
        byte[] companion = root.GetProperty("companion").GetProperty("base64").GetBytesFromBase64();
        using var descriptor = JsonDocument.Parse(companion, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        if (record.Response.Length is < 1 or > MaximumOutputBytesPerStream)
            throw new InvalidDataException("RAM response exceeds the host bound.");
        using var outer = JsonDocument.Parse(record.Response, PartialStageJson);
        byte[]? rankedBytes = outer.RootElement.GetProperty("schema").ValueEquals(StudioRankedPublication.Schema)
            ? await ReadRankedReportAsync(directory, token).ConfigureAwait(false) : null;
        var ranking = rankedBytes is not null
            ? new StudioRankedPublication(outer.RootElement, rankedBytes) : null;
        var compilation = ranking?.Compilation ?? record.Response;
        using var response = ReadManagedCompilationResultResponse(compilation, root, companion, descriptor.RootElement, receipt.RequestSha256,
            receipt.ProducerImageSha256, receipt.ProducerSourceSnapshotSha256, null, ram, record.PhysicalPins);
        string publication = Path.Combine(directory, "publication");
        var inventory = await InspectPublicationAsync(publication, token).ConfigureAwait(false);
        if (!inventory.Select(f => new CSharpHlsHostOutputFile(f.RelativePath, f.Bytes, f.Sha256))
            .OrderBy(f => f.RelativePath, StringComparer.Ordinal).SequenceEqual(receipt.OutputFiles.OrderBy(f => f.RelativePath, StringComparer.Ordinal)))
            throw new InvalidDataException("RAM catalog publication inventory changed.");
        var manifest = inventory.Single(f => f.RelativePath == "studio.project.json");
        if (!EqualDigest(manifest.Sha256, receipt.ManifestSha256))
            throw new InvalidDataException("RAM catalog manifest pin differs.");
        var result = response.RootElement;
        using var publicationDocument = ParseInspectedManifest(inventory);
        var checkedEvidence = await ValidateManagedCompilationInventoryAsync(Path.Combine(publication, manifest.RelativePath),
            manifest, inventory, publicationDocument.RootElement, result, root, descriptor.RootElement, ram, token,
            approvedOpcode: record.Opcode, ranking: ranking).ConfigureAwait(false);
        if (record.PhysicalPins is { } physical &&
            (checkedEvidence.Architecture is not { } arch ||
             physical.Selection != (arch.SharedOpcode ?? "dedicated") ||
             !EqualDigest(physical.BirSha256, arch.RamBirSha256) ||
             !EqualDigest(physical.BirCheckpointSha256, record.Checkpoint ?? "") ||
             !EqualDigest(physical.ArchitectureCheckpointSha256, arch.ArchitectureCheckpointSha256 ?? "") ||
             !EqualDigest(physical.HwirCheckpointSha256, arch.HwirCheckpointSha256 ?? "") ||
             !EqualDigest(physical.HwirSha256, arch.HwirSha256)))
            throw new InvalidDataException("Saved staged plan differs from publication checkpoint lineage.");
        using var evidence = JsonDocument.Parse(checkedEvidence.Provenance);
        string? checkpoint = evidence.RootElement.TryGetProperty("memoryBirCheckpointSha256", out var resumed) ? resumed.GetString() : null;
        if (!string.Equals(checkpoint, record.Checkpoint, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("RAM catalog checkpoint provenance differs.");
        var observation = CSharpHlsTransitionResultReader.Read(0, compilation, checkedEvidence.Provenance,
            new(StudioCSharpHlsTransitionProfile.TransactionFsm, receipt.RequestSha256.ToLowerInvariant(),
                result.GetProperty("snapshotSha256").GetString()!.ToLowerInvariant(),
                root.GetProperty("companion").GetProperty("sha256").GetString()!.ToLowerInvariant(),
                receipt.ProducerImageSha256.ToLowerInvariant(), receipt.ProducerSourceSnapshotSha256.ToLowerInvariant(),
                root.GetProperty("captureSha256").GetString()?.ToLowerInvariant(),
                null, null, true)
            { MemoryBirCheckpointSha256 = checkpoint?.ToLowerInvariant(), Physical = record.PhysicalPins });
        record.BridgePin?.Validate(root.GetProperty("captureSha256").GetString(), checkpoint,
            checkedEvidence.Architecture ?? throw new InvalidDataException("Missing RAM allocation."));
        return new(result.GetProperty("defaultRootId").GetString()!, observation,
            checkedEvidence.Architecture ?? throw new InvalidDataException("Missing RAM allocation."),
            checkedEvidence.Loop ?? throw new InvalidDataException("Missing RAM loop witness."), receipt)
            { RecordSha256 = recordSha, BirCheckpointSha256 = checkpoint, BridgePin = record.BridgePin,
                PublicationFormat = record.PublicationFormat ?? "compilation-v1",
                RankedReportSha256 = ranking is null ? null : outer.RootElement.GetProperty("reportSha256").GetString(),
                RankedSummary = ranking?.DescribeRanking(),
                PhysicalPins = record.PhysicalPins, PublishedAllocation = checkedEvidence.Allocation,
                CaptureSha256 = root.GetProperty("captureSha256").GetString() };
    }

    public static async Task<(ReadOnlyMemory<byte> Request, CSharpHlsStageCheckpoint Checkpoint)> ReadRamResumeInputsAsync(
        string recordPath, CSharpHlsSavedRamVariant variant, string checkpointPath, CancellationToken token)
    {
        byte[] request = await ReadRamCatalogFileAsync(Path.Combine(Path.GetDirectoryName(recordPath)!, "request.json"),
            MaximumRequestBytes, token).ConfigureAwait(false);
        if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(request)), variant.Result.RequestSha256))
            throw new InvalidDataException("The saved RAM request changed.");
        if (variant.BridgePin is not null)
            throw new InvalidDataException("An authoritative HardwareBridge variant cannot resume from a local file.");
        checkpointPath = SafeToolPaths.RequireCanonicalAbsolute(checkpointPath);
        byte[] bytes = await ReadRamCatalogFileAsync(checkpointPath, 64 * 1024 * 1024, token).ConfigureAwait(false);
        string digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (!Path.GetExtension(checkpointPath).Equals(".cw-stage", StringComparison.OrdinalIgnoreCase) ||
            !EqualDigest(digest, Path.GetFileNameWithoutExtension(checkpointPath)) ||
            variant.BirCheckpointSha256 is { } prior && !EqualDigest(digest, prior))
            throw new InvalidDataException("The checkpoint differs from its filename or saved BIR provenance.");
        if (!EqualDigest(InspectRamBir(bytes)!.BoundarySha256, variant.Architecture.RamBirSha256))
            throw new InvalidDataException("Checkpoint belongs to a different RAM BIR.");
        await CheckRamRecordAsync(recordPath, variant.RecordSha256, token).ConfigureAwait(false);
        return (request, new(digest, bytes));
    }
}
