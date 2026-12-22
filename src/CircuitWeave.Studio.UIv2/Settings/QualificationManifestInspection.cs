using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.UIv2.Settings;

internal static class QualificationManifestInspection
{
    internal const int MaximumBytes = 1024 * 1024;

    internal static async Task<string> ReadDigestAsync(string path, CancellationToken token)
    {
        byte[] bytes = await ReadBytesAsync(path, MaximumBytes, token).ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Deployment manifest must be a JSON object.");
        RequireUniqueProperties(document.RootElement, token);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    internal sealed record CertificateMetadata(string Sha256, DateTime NotBeforeUtc, DateTime NotAfterUtc,
        bool IsCa, bool ClientAuth, bool ServerAuth);

    internal static async Task<CertificateMetadata> ReadCertificateAsync(string path, CancellationToken token)
    {
        byte[] bytes = await ReadBytesAsync(path, 64 * 1024, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        using X509Certificate2 certificate = X509CertificateLoader.LoadCertificate(bytes);
        if (!bytes.AsSpan().SequenceEqual(certificate.RawData) || certificate.HasPrivateKey)
            throw new InvalidDataException("Choose one public DER certificate.");
        var ca = certificate.Extensions.OfType<X509BasicConstraintsExtension>().SingleOrDefault();
        var eku = certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().SingleOrDefault();
        bool HasUsage(string oid) => eku?.EnhancedKeyUsages.Cast<Oid>().Any(item => item.Value == oid) == true;
        return new(Convert.ToHexStringLower(SHA256.HashData(bytes)), certificate.NotBefore.ToUniversalTime(),
            certificate.NotAfter.ToUniversalTime(), ca?.CertificateAuthority == true,
            HasUsage("1.3.6.1.5.5.7.3.2"), HasUsage("1.3.6.1.5.5.7.3.1"));
    }

    private static async Task<byte[]> ReadBytesAsync(string path, int maximumBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using StudioSecureFileTree tree = StudioSecureFileTree.Open(Path.GetDirectoryName(path)!);
        await using FileStream file = tree.OpenRegularRead(Path.GetFileName(path));
        long length = file.Length;
        if (length < 2 || length > maximumBytes)
            throw new InvalidDataException("Inspection file size is outside its bound.");
        byte[] bytes = new byte[(int)length];
        await file.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        byte[] extra = new byte[1];
        if (await file.ReadAsync(extra, token).ConfigureAwait(false) != 0 || file.Length != length)
            throw new InvalidDataException("File changed during inspection.");
        return bytes;
    }

    private static void RequireUniqueProperties(JsonElement element, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate deployment manifest JSON property.");
                RequireUniqueProperties(property.Value, token);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray())
                RequireUniqueProperties(item, token);
    }
}
