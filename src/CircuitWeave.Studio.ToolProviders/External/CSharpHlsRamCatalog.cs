using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record CSharpHlsSavedRamVariant(string RootId, StudioCSharpHlsTransitionResultV1 Result,
    StudioRamArchitecture Architecture, StudioRamLoopWitness Loop, CSharpHlsHostReceipt Receipt)
{
    public string? BirCheckpointSha256 { get; init; }
    public string? CaptureSha256 { get; internal init; }
    public CSharpHlsVariantPin? BridgePin { get; internal init; }
}

public static partial class CSharpHlsProducerHost
{
    private const string RamCatalogSchema = "circuitweave.studio.ram-catalog/v1";
    private sealed record RamCatalogRecord(string Schema, CSharpHlsHostReceipt Receipt,
        string? Opcode, string? Checkpoint, byte[] Response)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public CSharpHlsVariantPin? BridgePin { get; init; }
    }

    public static async Task SaveRamVariantAsync(string destination, CSharpHlsProducerRun run,
        ReadOnlyMemory<byte> request, string? checkpoint, CancellationToken token,
        CSharpHlsStageCheckpoint? retainBir = null, bool retainInBridge = false)
    {
        if (run.RamArchitecture is not { } architecture || run.RamLoop is null)
            throw new InvalidDataException("A saved RAM variant requires allocation and loop evidence.");
        retainBir ??= run.RetainedRamBir;
        checkpoint ??= retainBir?.Sha256;
        destination = SafeToolPaths.RequireCanonicalAbsolute(destination);
        string parent = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("Choose a catalog directory.");
        SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
        string staging = Path.Combine(parent, ".ram-" + Guid.NewGuid().ToString("N"));
        bool preserveRecovery = false;
        Directory.CreateDirectory(staging);
        try
        {
            string publication = Path.Combine(staging, "publication");
            Directory.CreateDirectory(publication);
            foreach (var file in run.HostReceipt.OutputFiles)
            {
                token.ThrowIfCancellationRequested();
                if (!SafeRelative(file.RelativePath)) throw new InvalidDataException("Invalid RAM publication path.");
                string source = Path.Combine(Path.GetDirectoryName(run.PublicationPath)!, file.RelativePath);
                SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
                string target = Path.Combine(publication, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using var input = File.OpenRead(source);
                if (input.Length != file.Bytes) throw new InvalidDataException("RAM publication size changed.");
                await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                byte[] buffer = new byte[64 * 1024];
                long remaining = file.Bytes;
                while (remaining > 0)
                {
                    int count = (int)Math.Min(remaining, buffer.Length);
                    await input.ReadExactlyAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    remaining -= count;
                }
                if (input.ReadByte() != -1) throw new InvalidDataException("RAM publication grew during save.");
            }
            await File.WriteAllBytesAsync(Path.Combine(staging, "request.json"), request.ToArray(), token).ConfigureAwait(false);
            var record = new RamCatalogRecord(RamCatalogSchema, run.HostReceipt, architecture.SharedOpcode,
                checkpoint, run.ProducerResponse.ToArray());
            string recordPath = Path.Combine(staging, "variant.cw-ram");
            await File.WriteAllBytesAsync(recordPath, JsonSerializer.SerializeToUtf8Bytes(record), token)
                .ConfigureAwait(false);
            var saved = await OpenRamVariantAsync(recordPath, token).ConfigureAwait(false);
            if (retainBir is not null)
            {
                if (saved.BirCheckpointSha256 is not { } pin || !EqualDigest(pin, retainBir.Sha256) ||
                    retainBir.Bytes.Length is < 1 or > 64 * 1024 * 1024)
                    throw new InvalidDataException("The retained BIR checkpoint differs from the saved variant provenance.");
                byte[] frozen = retainBir.Bytes.ToArray();
                if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(frozen)), pin) ||
                    !EqualDigest(InspectRamBir(frozen)!.BoundarySha256, saved.Architecture.RamBirSha256))
                    throw new InvalidDataException("The retained BIR checkpoint bytes differ from the saved pin.");
                await File.WriteAllBytesAsync(RetainedBirPath(recordPath, pin), frozen, token).ConfigureAwait(false);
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
                    await File.WriteAllBytesAsync(RetainedBirPath(recordPath, arch),
                        selected?.ArchitectureManifest ?? lineage!.ArchitectureManifest, token).ConfigureAwait(false);
                    await File.WriteAllBytesAsync(RetainedBirPath(recordPath, hwir),
                        selected?.HwirManifest ?? lineage!.HwirManifest, token).ConfigureAwait(false);
                }
            }
            if (retainInBridge)
            {
                var pin = await WithBridgeAsync(session => session.Retain(saved, token), token).ConfigureAwait(false);
                try
                {
                    await File.WriteAllBytesAsync(recordPath,
                        JsonSerializer.SerializeToUtf8Bytes(record with { BridgePin = pin }), token).ConfigureAwait(false);
                    var staged = await OpenRamVariantAsync(recordPath, token).ConfigureAwait(false);
                    _ = await ReacquireRamVariantAsync(staged, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    Directory.Move(staging, destination);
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
                return;
            }
            token.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
        }
        finally
        {
            if (!preserveRecovery && Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static string RetainedBirPath(string recordPath, string pin)
    {
        if (pin.Length != 64 || !pin.All(Uri.IsHexDigit))
            throw new InvalidDataException("Malformed retained RAM BIR checkpoint digest.");
        return Path.Combine(Path.GetDirectoryName(recordPath)!, pin.ToLowerInvariant() + ".cw-stage");
    }

    private static async Task<CSharpHlsStageCheckpoint> ReadMemoryBirCheckpointAsync(string path, string digest,
        CancellationToken token)
    {
        byte[] bytes = await ReadRamCatalogFileAsync(path, 64 * 1024 * 1024, token).ConfigureAwait(false);
        if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), digest))
            throw new InvalidDataException("Retained RAM BIR bytes differ from their checkpoint pin.");
        _ = InspectRamBir(bytes);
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
        var design = saved.Architecture;
        if (saved.BirCheckpointSha256 is not { } pin || !EqualDigest(pin, bir.Sha256) ||
            design.ArchitectureCheckpointSha256 is not { } arch || design.HwirCheckpointSha256 is not { } hwir ||
            EqualDigest(pin, arch) || EqualDigest(pin, hwir) || EqualDigest(arch, hwir))
            throw new InvalidDataException("Exact RAM lineage unavailable. Explicitly select a new BIR allocation or search.");
        string directory = Path.GetDirectoryName(SafeToolPaths.RequireCanonicalAbsolute(recordPath))!;
        Func<string, byte[]>? retained = null;
        if (saved.BridgePin is not null)
        {
            var pair = await WithBridgeAsync(session => session.OpenPhysical(saved, token), token).ConfigureAwait(false);
            retained = key => key == pin ? bir.Bytes.ToArray() : key == arch ? pair.Architecture : pair.Hwir;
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
        var receipt = saved.Receipt;
        return new(false, bir)
        {
            SharedOpcode = design.SharedOpcode,
            SavedPlan = new(design.RequestSha256, design.SnapshotSha256, pin, arch, hwir,
                design.Metrics, saved.Loop.LogicalMaximumEnabledEdges, saved.Loop.MaximumEnabledEdges,
                receipt.ProducerIdentitySha256, receipt.ProducerImageSha256, receipt.ProducerSourceSnapshotSha256,
                receipt.SystemRuntimeIdentitySha256, receipt.FirtoolRuntimeIdentitySha256,
                receipt.ManifestSha256, lineage.ArchitectureManifest, lineage.HwirManifest)
        };
    }

    private static async Task<byte[]> ReadRamCatalogFileAsync(string path, int limit, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using var stream = File.OpenRead(path);
        if (stream.Length < 1 || stream.Length > limit) throw new InvalidDataException("Invalid RAM catalog file size.");
        byte[] bytes = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new InvalidDataException("RAM catalog file changed during read.");
        return bytes;
    }

    public static async Task<CSharpHlsSavedRamVariant> OpenRamVariantAsync(string path, CancellationToken token)
    {
        path = SafeToolPaths.RequireCanonicalAbsolute(path);
        string directory = Path.GetDirectoryName(path)!;
        byte[] metadata = await ReadRamCatalogFileAsync(path, 4 * 1024 * 1024, token).ConfigureAwait(false);
        var record = JsonSerializer.Deserialize<RamCatalogRecord>(metadata, new JsonSerializerOptions
        {
            MaxDepth = 32, AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true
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
        using var requestDoc = JsonDocument.Parse(request, new JsonDocumentOptions { MaxDepth = 64, AllowDuplicateProperties = false });
        var root = requestDoc.RootElement;
        if (root.GetProperty("profileId").GetString() != ram ||
            !EqualDigest(Convert.ToHexString(SHA256.HashData(request)), receipt.RequestSha256))
            throw new InvalidDataException("RAM catalog request differs from its pinned input.");
        using var response = ReadManagedCompilationResultResponse(record.Response, request, receipt.RequestSha256,
            receipt.ProducerImageSha256, receipt.ProducerSourceSnapshotSha256, null, ram);
        string publication = Path.Combine(directory, "publication");
        var inventory = await InspectPublicationAsync(publication, token).ConfigureAwait(false);
        if (!inventory.Select(f => new CSharpHlsHostOutputFile(f.RelativePath, f.Bytes, f.Sha256))
            .OrderBy(f => f.RelativePath, StringComparer.Ordinal).SequenceEqual(receipt.OutputFiles.OrderBy(f => f.RelativePath, StringComparer.Ordinal)))
            throw new InvalidDataException("RAM catalog publication inventory changed.");
        var manifest = inventory.Single(f => f.RelativePath == "studio.project.json");
        if (!EqualDigest(manifest.Sha256, receipt.ManifestSha256))
            throw new InvalidDataException("RAM catalog manifest pin differs.");
        var result = response.RootElement;
        var checkedEvidence = await ValidateManagedCompilationInventoryAsync(Path.Combine(publication, manifest.RelativePath),
            manifest, inventory, result, request, ram, token, approvedOpcode: record.Opcode).ConfigureAwait(false);
        using var evidence = JsonDocument.Parse(checkedEvidence.Provenance);
        string? checkpoint = evidence.RootElement.TryGetProperty("memoryBirCheckpointSha256", out var resumed) ? resumed.GetString() : null;
        if (!string.Equals(checkpoint, record.Checkpoint, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("RAM catalog checkpoint provenance differs.");
        var observation = CSharpHlsTransitionResultReader.Read(0, record.Response, checkedEvidence.Provenance,
            new(StudioCSharpHlsTransitionProfile.TransactionFsm, receipt.RequestSha256,
                result.GetProperty("snapshotSha256").GetString()!, root.GetProperty("companion").GetProperty("sha256").GetString()!,
                receipt.ProducerImageSha256, receipt.ProducerSourceSnapshotSha256, root.GetProperty("captureSha256").GetString(),
                null, null, true) { MemoryBirCheckpointSha256 = checkpoint });
        record.BridgePin?.Validate(root.GetProperty("captureSha256").GetString(), checkpoint,
            checkedEvidence.Architecture ?? throw new InvalidDataException("Missing RAM allocation."));
        return new(result.GetProperty("defaultRootId").GetString()!, observation,
            checkedEvidence.Architecture ?? throw new InvalidDataException("Missing RAM allocation."),
            checkedEvidence.Loop ?? throw new InvalidDataException("Missing RAM loop witness."), receipt)
            { BirCheckpointSha256 = checkpoint, BridgePin = record.BridgePin,
                CaptureSha256 = root.GetProperty("captureSha256").GetString() };
    }

    public static async Task<(ReadOnlyMemory<byte> Request, CSharpHlsStageCheckpoint Checkpoint)> ReadRamResumeInputsAsync(
        string recordPath, CSharpHlsSavedRamVariant variant, string checkpointPath, CancellationToken token)
    {
        byte[] request = await ReadRamCatalogFileAsync(Path.Combine(Path.GetDirectoryName(recordPath)!, "request.json"),
            MaximumRequestBytes, token).ConfigureAwait(false);
        if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(request)), variant.Result.RequestSha256))
            throw new InvalidDataException("The saved RAM request changed.");
        checkpointPath = SafeToolPaths.RequireCanonicalAbsolute(checkpointPath);
        byte[] bytes = await ReadRamCatalogFileAsync(checkpointPath, 64 * 1024 * 1024, token).ConfigureAwait(false);
        string digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (!Path.GetExtension(checkpointPath).Equals(".cw-stage", StringComparison.OrdinalIgnoreCase) ||
            !EqualDigest(digest, Path.GetFileNameWithoutExtension(checkpointPath)) ||
            variant.BirCheckpointSha256 is { } prior && !EqualDigest(digest, prior))
            throw new InvalidDataException("The checkpoint differs from its filename or saved BIR provenance.");
        if (!EqualDigest(InspectRamBir(bytes)!.BoundarySha256, variant.Architecture.RamBirSha256))
            throw new InvalidDataException("Checkpoint belongs to a different RAM BIR.");
        token.ThrowIfCancellationRequested();
        return (request, new(digest, bytes));
    }
}
