using System.Text.Json;
using System.Globalization;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Untrusted downloader metadata. These records never create installations or launch pins.</summary>
public sealed record DownloadedExternalArtifact(string Id, string Group, string Platform, string Kind,
    string Status, string Version, string FileName, string LocalPath, string Sha256, long Bytes,
    bool UpstreamVerified, string Priority = "", string Mode = "", string IncludedIn = "",
    string Note = "", string Error = "", string Reason = "");

public static class ExternalDownloadReportReader
{
    public const int MaximumBytes = 1024 * 1024;
    public const int MaximumEntries = 128;
    public const string Schema = "circuitweave.external-download-report/v1";

    public static async Task<IReadOnlyList<DownloadedExternalArtifact>> ReadAsync(string reportPath,
        CancellationToken token = default)
    {
        string path = SafeToolPaths.RequireCanonicalAbsolute(reportPath);
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new IOException("Network drives are not supported.");
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Downloader report exceeds the allowed size.");
        long expectedLength = stream.Length;
        byte[] bytes = new byte[checked((int)expectedLength)];
        await stream.ReadExactlyAsync(bytes, token);
        if (stream.Length != expectedLength || stream.ReadByte() != -1)
            throw new InvalidDataException("Downloader report changed during reading.");

        using JsonDocument json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = json.RootElement;
        EnsureUniqueProperties(root);
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out JsonElement schema) ||
            schema.ValueKind != JsonValueKind.String || schema.GetString() != Schema ||
            !root.TryGetProperty("tools", out JsonElement tools) || tools.ValueKind != JsonValueKind.Array ||
            tools.GetArrayLength() > MaximumEntries)
            throw new InvalidDataException("Downloader report schema or entries are invalid.");

        List<DownloadedExternalArtifact> result = new List<DownloadedExternalArtifact>();
        HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement item in tools.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            EnsureUniqueProperties(item);
            if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid downloader entry.");
            string GetString(string name)
            {
                if (!item.TryGetProperty(name, out JsonElement value)) return "";
                if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                    throw new InvalidDataException("Invalid downloader metadata field: " + name);
                string text = value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
                if (text.Length > 4096 || ContainsUnsafeDisplayCharacters(text))
                    throw new InvalidDataException("Unsafe or oversized downloader metadata field: " + name);
                return text;
            }
            string id = GetString("id");
            string group = GetString("group");
            string platform = GetString("platform");
            string kind = GetString("kind");
            string status = GetString("status");
            string version = GetString("version");
            string fileName = GetString("filename");
            string localPath = GetString("local_path");
            string sha256 = GetString("sha256");
            string priority = GetString("priority");
            string mode = GetString("mode");
            string includedIn = GetString("included_in");
            string note = GetString("note");
            string error = GetString("error");
            string reason = GetString("reason");
            if (id.Length is < 1 or > 128 || status.Length is < 1 or > 64 ||
                !keys.Add(id + "\0" + platform + "\0" + fileName))
                throw new InvalidDataException("Downloader entry identity is missing or duplicated.");
            if (sha256.Length > 0 && (sha256.Length != 64 || !sha256.All(Uri.IsHexDigit)))
                throw new InvalidDataException("Downloader artifact digest is invalid.");
            long artifactBytes = 0;
            if (item.TryGetProperty("bytes", out JsonElement byteElement))
            {
                if (byteElement.ValueKind != JsonValueKind.Number || !byteElement.TryGetInt64(out artifactBytes) ||
                    artifactBytes < 0 || artifactBytes > 1L << 40)
                    throw new InvalidDataException("Downloader artifact size is invalid.");
            }
            bool upstreamVerified = false;
            if (item.TryGetProperty("upstream_verified", out JsonElement verifiedElement))
            {
                if (verifiedElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw new InvalidDataException("Downloader upstream-verification metadata is invalid.");
                upstreamVerified = verifiedElement.GetBoolean();
            }
            result.Add(new DownloadedExternalArtifact(id, group, platform, kind, status, version,
                fileName, localPath, sha256, artifactBytes, upstreamVerified, priority, mode,
                includedIn, note, error, reason));
        }
        return result.AsReadOnly();
    }

    private static void EnsureUniqueProperties(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return;
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate downloader report property.");
    }

    private static bool ContainsUnsafeDisplayCharacters(string value)
    {
        foreach (Rune rune in value.EnumerateRunes())
        {
            UnicodeCategory category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                return true;
        }
        return false;
    }
}
