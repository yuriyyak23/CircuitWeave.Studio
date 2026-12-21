// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Immutable identities for the local synthetic Core AddWord activity experiment.</summary>
public static class CorePowerActivityExperimentPins
{
    public const string ArtifactId = "rtl-000";
    public const string Top = "scalar_addw";
    public const string SourceSha256 = "7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C";
    public const string ActivityVcdSha256 = "2F7C090851D791677B66C948F9850F1682ACF66C2B72E0F15F64AC9D341CDD5E";
    public const string ActivityReceiptSha256 = "01D76A28E38A3EE6E0863F04E044293985FE93B0D79E953D2EFE6BBDED9969E8";
    public const string IcarusTestbenchSha256 = "F4CE3C181846E0A20C3E9D86ECB3E041B8742BCBE7F7C9D896CA2DE7F0C65C3C";
}

/// <summary>Reads the pinned activity trace as data; this is not launch consent.</summary>
public static class OpenRoadPowerActivityReader
{
    private const int MaximumVcdBytes = 128 * 1024;
    private const int MaximumReceiptBytes = 32 * 1024;

    public static async Task<OpenRoadPowerActivitySnapshot> ReadVerifiedAsync(
        OpenRoadPowerActivityProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();
        if (profile.ArtifactId != CorePowerActivityExperimentPins.ArtifactId ||
            profile.Top != CorePowerActivityExperimentPins.Top ||
            profile.SourceSha256 != CorePowerActivityExperimentPins.SourceSha256 ||
            profile.ActivityVcdSha256 != CorePowerActivityExperimentPins.ActivityVcdSha256 ||
            profile.ActivityReceiptSha256 != CorePowerActivityExperimentPins.ActivityReceiptSha256 ||
            profile.IcarusTestbenchSha256 != CorePowerActivityExperimentPins.IcarusTestbenchSha256)
            throw new InvalidDataException("Power activity settings do not match the fixed Core candidate experiment.");

        byte[] vcdBytes = await ReadBoundedAsync(profile.ActivityVcdPath, MaximumVcdBytes, cancellationToken)
            .ConfigureAwait(false);
        byte[] receiptBytes = await ReadBoundedAsync(profile.ActivityReceiptPath, MaximumReceiptBytes, cancellationToken)
            .ConfigureAwait(false);
        string vcdSha = Convert.ToHexString(SHA256.HashData(vcdBytes));
        string receiptSha = Convert.ToHexString(SHA256.HashData(receiptBytes));
        if (vcdSha != CorePowerActivityExperimentPins.ActivityVcdSha256 ||
            receiptSha != CorePowerActivityExperimentPins.ActivityReceiptSha256)
            throw new InvalidDataException("Activity VCD or sidecar receipt changed from the exact sample pins.");

        using JsonDocument receipt = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        JsonElement root = receipt.RootElement;
        if (root.GetProperty("schema").GetString() != "circuitweave.studio.icarus-core-candidate-activity/v1" ||
            root.GetProperty("status").GetString() != "CompletedUnqualified" ||
            root.GetProperty("qualification").GetString() != "synthetic input activity only; power estimate not run" ||
            root.GetProperty("artifactId").GetString() != CorePowerActivityExperimentPins.ArtifactId ||
            root.GetProperty("top").GetString() != CorePowerActivityExperimentPins.Top ||
            root.GetProperty("sourceSha256").GetString() != CorePowerActivityExperimentPins.SourceSha256 ||
            root.GetProperty("activityVcdSha256").GetString() != vcdSha ||
            root.GetProperty("activityVcdBytes").GetInt32() != vcdBytes.Length ||
            root.GetProperty("testbenchSha256").GetString() != CorePowerActivityExperimentPins.IcarusTestbenchSha256 ||
            root.GetProperty("activityVectors").GetInt32() != 263 || root.GetProperty("checks").GetInt32() != 263)
            throw new InvalidDataException("Icarus activity receipt is not bound to the exact Core source and VCD experiment.");

        cancellationToken.ThrowIfCancellationRequested();
        return new OpenRoadPowerActivitySnapshot(vcdBytes, vcdSha, receiptSha,
            CorePowerActivityExperimentPins.IcarusTestbenchSha256) { VerifiedReceipt = receiptBytes };
    }

    private static async Task<byte[]> ReadBoundedAsync(string path, int maximumBytes,
        CancellationToken cancellationToken)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = OperatingSystem.IsWindows()
            ? PinnedRuntimeLease.OpenPinnedInput(path)
            : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                32 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long length = stream.Length;
        if (length < 1 || length > maximumBytes)
            throw new InvalidDataException("Power activity input exceeds its fixed byte bound.");
        byte[] bytes = new byte[(int)length];
        await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        if (stream.ReadByte() != -1 || stream.Length != bytes.Length)
            throw new InvalidDataException("Power activity input changed while read.");
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        return bytes;
    }
}
