using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Contracts;

/// <summary>Typed identity for the one admitted NETStandard.Library framework-reference closure.</summary>
public sealed record CSharpHlsFrameworkReferenceProfileV1(
    string Schema,
    string FrameworkIdentifier,
    string PackageId,
    string PackageVersion,
    string PackageArchiveSha256,
    string PackageArchiveSha512,
    string PackageContentHash,
    string AssetsSha256,
    string TargetsSha256,
    string ReferenceClosureSha256,
    int ReferenceCount,
    long ReferenceBytes);

/// <summary>Strict reader for Core capture v10 / request v16 framework-reference provenance.</summary>
public static class CSharpHlsFrameworkReferenceProfileReaderV1
{
    public const string Schema = "circuitweave.csharp-hls-framework-reference-profile/v1";
    public const string PackageArchiveSha256 = "3eb87644f79bcffb3c0331dbdac3c7837265f2cdf58a7bfd93e431776f77c9ba";
    public const string PackageArchiveSha512 = "e78f0cea69c14895b1b089644077dbce8631a626055d96522f4d29e061d8bfc3e48aa1419e74faf265b998612c03f721f5f0cef4690f824150a5689764dee601";
    public const string PackageContentHash = "st47PosZSHrjECdjeIzZQbzivYBJFv6P2nv4cj2ypdI204DO+vZ7l5raGMiX4eXMJ53RfOIg+/s4DHVZ54Nu2A==";
    public const string TargetsSha256 = "7a23f0ce3bed999c432e9f786855795dfba6533b4fb33bdaf387f32215f2060d";
    public const int ReferenceCount = 113;
    public const long ReferenceBytes = 3_803_656;
    private const string ReferencePrefix = "refs/netstandard2.0/";
    private const int MaximumRows = 1_000_000;
    private static readonly string[] ProfileProperties =
    [
        "schema", "frameworkIdentifier", "packageId", "packageVersion", "packageArchiveSha256",
        "packageArchiveSha512", "packageContentHash", "assetsSha256", "targetsSha256",
        "referenceClosureSha256", "referenceCount", "referenceBytes"
    ];

    public static bool HasProfile(JsonElement node)
    {
        ValidateNodeShape(node);
        if (node.TryGetProperty("frameworkReferenceProfile", out JsonElement profile))
        {
            if (profile.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("frameworkReferenceProfile must be an object when present.");
            return true;
        }
        return false;
    }

    public static bool HasProfileTree(JsonElement node, int depth = 0)
    {
        if (depth > 32 || node.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Core project graph exceeds its depth bound or is malformed.");
        ValidateNodeShape(node);
        bool found = HasProfile(node);
        foreach (JsonElement child in ProjectReferences(node))
            found |= HasProfileTree(child, depth + 1);
        return found;
    }

    /// <summary>Validates profile presence, TFM association and selected reference bytes for one node.</summary>
    public static CSharpHlsFrameworkReferenceProfileV1? ValidateNode(JsonElement node, string targetFramework)
    {
        ValidateNodeShape(node);
        bool present = node.TryGetProperty("frameworkReferenceProfile", out JsonElement profileElement);
        if (targetFramework != "netstandard2.0")
        {
            if (present) throw new InvalidDataException("frameworkReferenceProfile is allowed only on a netstandard2.0 project node.");
            return null;
        }
        if (!present || profileElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("A netstandard2.0 project node requires frameworkReferenceProfile.");
        RequireUniqueProperties(profileElement, "frameworkReferenceProfile");
        string[] actualNames = profileElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray();
        if (!actualNames.SequenceEqual(ProfileProperties.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("frameworkReferenceProfile has missing or unknown properties.");

        CSharpHlsFrameworkReferenceProfileV1 profile = new(
            RequiredString(profileElement, "schema"),
            RequiredString(profileElement, "frameworkIdentifier"),
            RequiredString(profileElement, "packageId"),
            RequiredString(profileElement, "packageVersion"),
            RequiredString(profileElement, "packageArchiveSha256"),
            RequiredString(profileElement, "packageArchiveSha512"),
            RequiredString(profileElement, "packageContentHash"),
            RequiredString(profileElement, "assetsSha256"),
            RequiredString(profileElement, "targetsSha256"),
            RequiredString(profileElement, "referenceClosureSha256"),
            RequiredInt32(profileElement, "referenceCount"),
            RequiredInt64(profileElement, "referenceBytes"));
        if (profile.Schema != Schema || profile.FrameworkIdentifier != ".NETStandard" ||
            profile.PackageId != "NETStandard.Library" || profile.PackageVersion != "2.0.3" ||
            profile.PackageArchiveSha256 != PackageArchiveSha256 || profile.PackageArchiveSha512 != PackageArchiveSha512 ||
            profile.PackageContentHash != PackageContentHash || profile.TargetsSha256 != TargetsSha256 ||
            !LowerDigest(profile.AssetsSha256) || !LowerDigest(profile.ReferenceClosureSha256) ||
            profile.ReferenceCount != ReferenceCount || profile.ReferenceBytes != ReferenceBytes)
            throw new InvalidDataException("frameworkReferenceProfile differs from the pinned NETStandard.Library 2.0.3 closure.");

        JsonElement references = RequiredArray(node, "metadataReferences");
        List<(string Path, string Sha256, byte[] Bytes)> rows = new List<(string Path, string Sha256, byte[] Bytes)>();
        long totalBytes = 0;
        foreach (JsonElement reference in references.EnumerateArray())
        {
            if (reference.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Project metadata reference must be an object.");
            RequireUniqueProperties(reference, "Project metadata reference");
            if (!reference.TryGetProperty("path", out JsonElement pathElement) || pathElement.ValueKind != JsonValueKind.String ||
                !reference.TryGetProperty("sha256", out JsonElement shaElement) || shaElement.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Project metadata reference requires path and sha256 strings.");
            string path = pathElement.GetString()!;
            if (!path.StartsWith(ReferencePrefix, StringComparison.Ordinal)) continue;
            string relative = path[ReferencePrefix.Length..];
            if (relative.Length is < 1 or > 256 || relative.Contains('/') || relative.Contains('\\') ||
                !relative.EndsWith(".dll", StringComparison.Ordinal) || !LowerDigest(shaElement.GetString()))
                throw new InvalidDataException("Framework-reference path or SHA-256 is malformed.");
            if (!reference.TryGetProperty("base64", out JsonElement bytesElement) || bytesElement.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Framework-reference bytes are required to validate the pinned closure.");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(bytesElement.GetString()!); }
            catch (FormatException error) { throw new InvalidDataException("Framework-reference bytes are not canonical Base64.", error); }
            if (bytes.Length < 1 || Convert.ToBase64String(bytes) != bytesElement.GetString() ||
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != shaElement.GetString())
                throw new InvalidDataException("Framework-reference bytes do not match their canonical Base64 and SHA-256.");
            totalBytes = checked(totalBytes + bytes.Length);
            rows.Add((path, shaElement.GetString()!, bytes));
        }
        if (rows.Count != ReferenceCount || totalBytes != ReferenceBytes ||
            rows.Select(row => row.Path).Distinct(StringComparer.Ordinal).Count() != rows.Count ||
            ComputeReferenceClosureSha256(rows.Select(row => (row.Path, row.Sha256))) != profile.ReferenceClosureSha256)
            throw new InvalidDataException("Selected netstandard2.0 metadata references differ from the pinned framework closure.");
        return profile;
    }

    public static void ValidateTree(JsonElement node, bool requireAtLeastOne)
    {
        bool found = ValidateTreeCore(node, depth: 0);
        if (requireAtLeastOne && !found)
            throw new InvalidDataException("Core schema v10/request v16 requires at least one framework-reference profile.");
    }

    public static string ComputeReferenceClosureSha256(IEnumerable<(string Path, string Sha256)> references)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes("CircuitWeave/csharp-hls-framework-reference-closure/v1\n"));
        string? previous = null;
        int count = 0;
        foreach ((string path, string sha256) in references.OrderBy(row => row.Path, StringComparer.Ordinal))
        {
            if (!path.StartsWith(ReferencePrefix, StringComparison.Ordinal) || !LowerDigest(sha256) ||
                (previous is not null && StringComparer.Ordinal.Compare(previous, path) >= 0) || ++count > ReferenceCount)
                throw new InvalidDataException("Framework-reference closure rows must be unique, sorted-safe and SHA-pinned.");
            hash.AppendData(Encoding.UTF8.GetBytes(path + "\n" + sha256 + "\n"));
            previous = path;
        }
        if (count != ReferenceCount)
            throw new InvalidDataException("Framework-reference closure must contain exactly 113 rows.");
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static bool ValidateTreeCore(JsonElement node, int depth)
    {
        if (depth > 32 || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core project graph is malformed or too deep.");
        ValidateNodeShape(node);
        bool found = false;
        if (node.TryGetProperty("targetFramework", out JsonElement targetFramework) && targetFramework.ValueKind == JsonValueKind.String)
        {
            string tfm = targetFramework.GetString()!;
            found |= ValidateNode(node, tfm) is not null;
        }
        else
        {
            // Root request snapshots also contain targetFramework; only old shapes may omit it.
            if (HasProfile(node)) throw new InvalidDataException("frameworkReferenceProfile cannot appear on a node without a targetFramework.");
        }
        foreach (JsonElement child in ProjectReferences(node))
            found |= ValidateTreeCore(child, depth + 1);
        return found;
    }

    private static JsonElement[] ProjectReferences(JsonElement node)
    {
        if (!node.TryGetProperty("projectReferences", out JsonElement references)) return [];
        if (references.ValueKind != JsonValueKind.Array || references.GetArrayLength() > 64)
            throw new InvalidDataException("Core projectReferences is outside its bound.");
        JsonElement[] children = references.EnumerateArray().ToArray();
        foreach (JsonElement child in children) ValidateNodeShape(child);
        return children;
    }

    private static void ValidateNodeShape(JsonElement node)
    {
        if (node.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Core project node must be an object.");
        RequireUniqueProperties(node, "Core project node");
    }

    private static string RequiredString(JsonElement owner, string property)
    {
        if (!owner.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException("frameworkReferenceProfile is missing " + property + ".");
        return value.GetString()!;
    }

    private static int RequiredInt32(JsonElement owner, string property)
    {
        if (!owner.TryGetProperty(property, out JsonElement value) || !value.TryGetInt32(out int result))
            throw new InvalidDataException("frameworkReferenceProfile is missing integer " + property + ".");
        return result;
    }

    private static long RequiredInt64(JsonElement owner, string property)
    {
        if (!owner.TryGetProperty(property, out JsonElement value) || !value.TryGetInt64(out long result))
            throw new InvalidDataException("frameworkReferenceProfile is missing integer " + property + ".");
        return result;
    }

    private static JsonElement RequiredArray(JsonElement owner, string property)
    {
        if (!owner.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.Array ||
            value.GetArrayLength() > MaximumRows)
            throw new InvalidDataException("Core project node is missing bounded array " + property + ".");
        return value;
    }

    private static bool LowerDigest(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static void RequireUniqueProperties(JsonElement value, string context)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException(context + " must be an object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!seen.Add(property.Name)) throw new InvalidDataException(context + " contains a duplicate property.");
    }
}
