using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;

internal static class LoaderAcceptanceReceiptSmoke
{
    public static async Task WriteAsync(
        string outputPath,
        string publicationManifestPath,
        byte[] producerReceiptBytes,
        string requestSha256,
        StudioWorkspaceSession loaded,
        string producerImageSha256,
        string producerSourceSnapshotSha256,
        string? atomicReceiptSha256,
        IReadOnlyList<CSharpHlsHostOutputFile> hostOutputs)
    {
        StudioCSharpHlsProducerReceipt receipt = CSharpHlsProducerReceiptReader.Read(
            producerReceiptBytes, requestSha256, loaded, producerImageSha256,
            producerSourceSnapshotSha256, atomicReceiptSha256);
        byte[] manifestBytes = await File.ReadAllBytesAsync(publicationManifestPath);
        string manifestSha256 = Convert.ToHexString(SHA256.HashData(manifestBytes)).ToLowerInvariant();
        if (!receipt.ManifestSha256.Equals(manifestSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(receipt.AtomicReceiptSha256, atomicReceiptSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Copied publication manifest does not match the retained producer receipt.");

        Dictionary<string, CSharpHlsHostOutputFile> retainedOutputByPath = hostOutputs
            .ToDictionary(item => item.RelativePath, StringComparer.Ordinal);
        string publicationRoot = Path.GetDirectoryName(Path.GetFullPath(publicationManifestPath))!;
        foreach (StudioArtifactInspection loadedArtifact in loaded.Artifacts)
        {
            string relativePath = Path.GetRelativePath(publicationRoot, loadedArtifact.AbsolutePath)
                .Replace(Path.DirectorySeparatorChar, '/');
            if (!retainedOutputByPath.TryGetValue(relativePath, out CSharpHlsHostOutputFile? pinnedOutput) ||
                !loadedArtifact.ActualSha256.Equals(pinnedOutput.Sha256, StringComparison.OrdinalIgnoreCase) ||
                loadedArtifact.ActualSize != pinnedOutput.Bytes ||
                !string.Equals(loadedArtifact.Artifact.Sha256, pinnedOutput.Sha256, StringComparison.OrdinalIgnoreCase) ||
                loadedArtifact.Artifact.ByteLength != pinnedOutput.Bytes)
                throw new InvalidDataException("A Studio-loaded artifact differs from the exact retained host output and manifest pins.");
        }

        bool wrongReceiptPinRejected = false;
        try
        {
            _ = CSharpHlsProducerReceiptReader.Read(producerReceiptBytes, requestSha256, loaded,
                producerImageSha256, producerSourceSnapshotSha256, new string('0', 64));
        }
        catch (InvalidDataException) { wrongReceiptPinRejected = true; }
        if (!wrongReceiptPinRejected)
            throw new InvalidDataException("Copied publication accepted a producer receipt with a mismatched atomic receipt pin.");

        byte[] acceptanceBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.studio.loader-acceptance/v1",
            status = "Accepted",
            publication = new
            {
                path = "publication/studio.project.json",
                manifestByteLength = manifestBytes.LongLength,
                manifestSha256
            },
            producer = new
            {
                requestSha256 = receipt.RequestSha256,
                captureSha256 = receipt.CaptureSha256,
                producerImageSha256 = receipt.ProducerImageSha256,
                producerSourceSnapshotSha256 = receipt.ProducerSourceSnapshotSha256,
                atomicReceiptSha256 = receipt.AtomicReceiptSha256,
                receiptSha256 = Convert.ToHexString(SHA256.HashData(producerReceiptBytes)).ToLowerInvariant()
            },
            loader = new
            {
                projectId = loaded.Project.ProjectId,
                sourceInventoryPresent = loaded.SourceInventory is not null,
                capturedSourceCount = loaded.CapturedSourceTexts?.Count ?? 0,
                hardwareIrPresent = loaded.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr),
                systemVerilogPresent = loaded.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog),
                artifacts = loaded.Artifacts.Select(item => new
                {
                    id = item.Artifact.Id,
                    kind = item.Artifact.Kind.ToString(),
                    sha256 = item.ActualSha256,
                    byteLength = item.ActualSize
                }).ToArray()
            },
            trust = "Smoke observation from StudioWorkspaceLoader; not an independent trust or provenance attestation."
        }, new JsonSerializerOptions { WriteIndented = true });

        await using (FileStream output = new(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            65536, FileOptions.WriteThrough))
        {
            await output.WriteAsync(acceptanceBytes);
            await output.FlushAsync();
            output.Flush(flushToDisk: true);
        }
        byte[] writtenBytes = await File.ReadAllBytesAsync(outputPath);
        if (!writtenBytes.AsSpan().SequenceEqual(acceptanceBytes))
            throw new InvalidDataException("Standalone Studio loader acceptance receipt bytes changed while being written.");
    }
}
