using System.Collections.ObjectModel;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.ToolProviders;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Machine-local pins for the separate Linux SDK/MSBuild/reference-pack capture runtime.</summary>
public sealed record CSharpHlsCaptureRuntimeProfile(string RuntimeDirectory,
    string LockFilePath, string LockFileSha256);

/// <summary>One hash-locked regular file in the Linux capture runtime.</summary>
public sealed record CSharpHlsCaptureRuntimeFile(string RelativePath, long Bytes,
    string Sha256, bool Executable);

/// <summary>Validates every member of a separately pinned Core capture SDK bundle.</summary>
public sealed class CSharpHlsCaptureRuntimeSnapshot
{
    public const string LockSchema = "circuitweave.csharp-hls-capture-runtime-lock/v2";
    public const string LockSchemaWithAcquisition = "circuitweave.csharp-hls-capture-runtime-lock/v3";
    public const int MaximumLockBytes = 16 * 1024 * 1024;
    public const int MaximumFileCount = 20_000;
    public const long MaximumFileBytes = 512L * 1024 * 1024;
    public const long MaximumTotalBytes = 4L * 1024 * 1024 * 1024;
    public const int MaximumDirectoryCount = 20_000;
    public const int MaximumDirectoryDepth = 64;
    private const int MaximumDirectoryEntryCount = MaximumFileCount + MaximumDirectoryCount;
    public const string PinnedSdkVersion = "11.0.100";

    private static readonly (string TargetFramework, string Version, string Path)[] ExpectedReferencePacks =
    [
        ("net10.0", "10.0.15", "packs/Microsoft.NETCore.App.Ref/10.0.15/ref/net10.0"),
        ("net11.0", "11.0.0", "packs/Microsoft.NETCore.App.Ref/11.0.0/ref/net11.0")
    ];

    public string RuntimeDirectory { get; }
    public string LockFilePath { get; }
    public string LockSha256 { get; }
    public string IdentitySha256 => LockSha256;
    public string SdkVersion { get; }
    public string? AcquisitionReceiptSha256 { get; }
    public int FileCount => Entries.Count;
    public long TotalBytes { get; }
    public IReadOnlyList<CSharpHlsCaptureRuntimeFile> Entries { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }

    private CSharpHlsCaptureRuntimeSnapshot(string runtimeDirectory, string lockFilePath,
        string lockSha256, string sdkVersion, long totalBytes,
        IReadOnlyList<CSharpHlsCaptureRuntimeFile> entries, string? acquisitionReceiptSha256 = null)
    {
        RuntimeDirectory = runtimeDirectory;
        LockFilePath = lockFilePath;
        LockSha256 = lockSha256;
        SdkVersion = sdkVersion;
        AcquisitionReceiptSha256 = acquisitionReceiptSha256;
        TotalBytes = totalBytes;
        Entries = entries;
        FileSha256 = new ReadOnlyDictionary<string, string>(entries.ToDictionary(
            entry => entry.RelativePath, entry => entry.Sha256, StringComparer.Ordinal));
    }

    public static async Task<CSharpHlsCaptureRuntimeSnapshot> CaptureAsync(
        CSharpHlsCaptureRuntimeProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!IsSha256(profile.LockFileSha256))
            throw new InvalidDataException("Capture runtime lock needs an external SHA-256 pin.");

        string runtimeRoot = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeDirectory);
        string lockPath = SafeToolPaths.RequireCanonicalAbsolute(profile.LockFilePath);
        SafeToolPaths.CheckComponentsNoLinks(runtimeRoot, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(lockPath, directory: false);
        byte[] lockBytes = await File.ReadAllBytesAsync(lockPath, cancellationToken).ConfigureAwait(false);
        if (lockBytes.Length is < 1 or > MaximumLockBytes ||
            !EqualDigest(Convert.ToHexString(SHA256.HashData(lockBytes)), profile.LockFileSha256))
            throw new InvalidDataException("Capture runtime lock changed or exceeds its 16 MiB bound.");

        using JsonDocument document = JsonDocument.Parse(lockBytes,
            new JsonDocumentOptions { MaxDepth = 12, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        RequireNoDuplicateProperties(root, "Capture runtime lock");
        string lockSchema = Text(root, "schema");
        bool hasAcquisition = lockSchema == LockSchemaWithAcquisition;
        RequireProperties(root, hasAcquisition
            ? ["schema", "runtime", "rid", "sdkVersion", "referencePacks", "acquisition", "fileCount", "totalBytes", "files"]
            : ["schema", "runtime", "rid", "sdkVersion", "referencePacks", "fileCount", "totalBytes", "files"]);
        if (lockSchema is not (LockSchema or LockSchemaWithAcquisition) ||
            Text(root, "runtime") != "dotnet-sdk-msbuild-reference-packs" ||
            Text(root, "rid") != "linux-x64" || Text(root, "sdkVersion") != PinnedSdkVersion)
            throw new InvalidDataException("Capture runtime lock schema, RID or SDK version is unsupported.");

        ValidateReferencePacks(Required(root, "referencePacks", JsonValueKind.Array));
        string? acquisitionReceiptSha = null;
        string? acquisitionTreeSha = null;
        int acquisitionFileCount = 0;
        long acquisitionTotalBytes = 0;
        if (hasAcquisition)
        {
            JsonElement acquisition = Required(root, "acquisition", JsonValueKind.Object);
            RequireProperties(acquisition, "schema", "receiptFile", "receiptSha256", "manifestSha256", "treeSha256", "fileCount", "totalBytes");
            if (Text(acquisition, "schema") != "circuitweave.csharp-hls-capture-runtime-acquisition/v2" ||
                Text(acquisition, "receiptFile") != "csharp-hls-capture-runtime-acquisition-receipt.json" ||
                !Regex.IsMatch(Text(acquisition, "receiptSha256"), @"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
                !Regex.IsMatch(Text(acquisition, "manifestSha256"), @"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
                !Regex.IsMatch(Text(acquisition, "treeSha256"), @"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Capture runtime acquisition identity is malformed.");
            acquisitionReceiptSha = Text(acquisition, "receiptSha256");
            acquisitionTreeSha = Text(acquisition, "treeSha256");
            acquisitionFileCount = Integer(acquisition, "fileCount", 1, MaximumFileCount);
            acquisitionTotalBytes = LongInteger(acquisition, "totalBytes", 1, MaximumTotalBytes);
            string receiptPath = Path.Combine(Path.GetDirectoryName(lockPath)!, Text(acquisition, "receiptFile"));
            SafeToolPaths.CheckComponentsNoLinks(receiptPath, directory: false);
            byte[] receiptBytes = await File.ReadAllBytesAsync(receiptPath, cancellationToken).ConfigureAwait(false);
            if (receiptBytes.Length is < 1 or > 1024 * 1024 ||
                !EqualDigest(Convert.ToHexString(SHA256.HashData(receiptBytes)), Text(acquisition, "receiptSha256")))
                throw new InvalidDataException("Capture runtime acquisition receipt is missing or differs from its locked SHA-256.");
            using JsonDocument receiptDocument = JsonDocument.Parse(receiptBytes,
                new JsonDocumentOptions { MaxDepth = 12, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            JsonElement receiptRoot = receiptDocument.RootElement;
            RequireNoDuplicateProperties(receiptRoot, "Capture runtime acquisition receipt");
            RequireProperties(receiptRoot, "schema", "manifestSha256", "treeSha256", "fileCount", "totalBytes", "archives");
            if (Text(receiptRoot, "schema") != "circuitweave.csharp-hls-capture-runtime-acquisition/v2" ||
                Text(receiptRoot, "manifestSha256") != Text(acquisition, "manifestSha256") ||
                Text(receiptRoot, "treeSha256") != acquisitionTreeSha ||
                Integer(receiptRoot, "fileCount", 1, MaximumFileCount) != acquisitionFileCount ||
                LongInteger(receiptRoot, "totalBytes", 1, MaximumTotalBytes) != acquisitionTotalBytes ||
                Required(receiptRoot, "archives", JsonValueKind.Array).GetArrayLength() != 2)
                throw new InvalidDataException("Capture runtime acquisition receipt fields differ from the lock's provenance identity.");
        }
        JsonElement fileArray = Required(root, "files", JsonValueKind.Array);
        int declaredCount = Integer(root, "fileCount", 1, MaximumFileCount);
        if (fileArray.GetArrayLength() is < 1 or > MaximumFileCount || fileArray.GetArrayLength() != declaredCount)
            throw new InvalidDataException("Capture runtime file count is missing, inconsistent or exceeds its bound.");

        long declaredTotal = LongInteger(root, "totalBytes", 1, MaximumTotalBytes);
        long total = 0;
        List<CSharpHlsCaptureRuntimeFile> entries = new(declaredCount);
        HashSet<string> paths = new(StringComparer.Ordinal);
        HashSet<string> windowsPaths = new(StringComparer.OrdinalIgnoreCase);
        string previousPath = "";
        foreach (JsonElement element in fileArray.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireNoDuplicateProperties(element, "Capture runtime file entry");
            RequireProperties(element, "path", "bytes", "sha256", "executable");
            string relative = Text(element, "path");
            ValidateRelativePath(relative);
            if (!paths.Add(relative) || !windowsPaths.Add(relative))
                throw new InvalidDataException("Capture runtime lock contains a duplicate or host-colliding path.");
            if (previousPath.Length != 0 && string.CompareOrdinal(previousPath, relative) >= 0)
                throw new InvalidDataException("Capture runtime paths must be unique and sorted ordinally.");
            previousPath = relative;

            long bytes = LongInteger(element, "bytes", 0, MaximumFileBytes);
            string sha = Text(element, "sha256");
            if (!Regex.IsMatch(sha, @"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Capture runtime file has a malformed lowercase SHA-256 pin.");
            JsonElement executableElement = Required(element, "executable", JsonValueKind.True, JsonValueKind.False);
            bool executable = executableElement.GetBoolean();
            total = checked(total + bytes);
            if (total > MaximumTotalBytes)
                throw new InvalidDataException("Capture runtime exceeds its 4 GiB aggregate file bound.");

            string source = Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
            FileInfo info = new(source);
            if (info.Length != bytes || !await FileMatchesAsync(source, bytes, sha, cancellationToken).ConfigureAwait(false))
                throw new InvalidDataException("STALE: capture runtime file differs from its lock: " + relative);
            entries.Add(new(relative, bytes, sha, executable));
        }
        if (total != declaredTotal)
            throw new InvalidDataException("Capture runtime aggregate byte count does not match the lock.");
        if (hasAcquisition)
        {
            byte[] tree = JsonSerializer.SerializeToUtf8Bytes(entries.Select(entry => new
            {
                path = entry.RelativePath, bytes = entry.Bytes, sha256 = entry.Sha256,
                executable = entry.Executable
            }));
            string treeSha = Convert.ToHexString(SHA256.HashData(tree)).ToLowerInvariant();
            if (acquisitionFileCount != entries.Count || acquisitionTotalBytes != total ||
                !EqualDigest(acquisitionTreeSha!, treeSha))
                throw new InvalidDataException("Capture runtime acquisition tree identity differs from its locked file closure.");
        }

        ValidateRequiredClosure(runtimeRoot, entries);
        ValidateDirectoryClosure(runtimeRoot, paths);

        return new(runtimeRoot, lockPath, profile.LockFileSha256.ToUpperInvariant(),
            PinnedSdkVersion, total, Array.AsReadOnly(entries.ToArray()), acquisitionReceiptSha);
    }

    /// <summary>Copies this validated runtime into a previously absent private staging directory and rehashes it.</summary>
    public async Task CopyToAsync(string destinationDirectory, CancellationToken cancellationToken = default)
    {
        string destination = SafeToolPaths.RequireCanonicalAbsolute(destinationDirectory);
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("Capture runtime staging destination must be new.");
        string parent = Path.GetDirectoryName(destination) ?? throw new IOException("Capture runtime destination has no parent.");
        SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
        try
        {
            Directory.CreateDirectory(destination);
            await CopyEntriesAsync(parent, destination, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            try
            {
                if (!Directory.Exists(destination)) throw new IOException("Partial capture runtime stage is absent.");
                SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
                SafeToolPaths.CheckComponentsNoLinks(destination, directory: true);
                ValidateNoReparseTree(destination);
                Directory.Delete(destination, recursive: true);
            }
            catch { /* The owning private stage reports cleanup failure when it is disposed. */ }
            throw;
        }
    }

    // Only the owning host cleans up this tree. In particular a partial copy
    // must not recursively remove whatever happens to occupy its old path.
    internal async Task CopyToOwnedStageAsync(string destinationDirectory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string destination = SafeToolPaths.RequireCanonicalAbsolute(destinationDirectory);
        string parent = Path.GetDirectoryName(destination) ?? throw new IOException("Missing SDK stage parent.");
        SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
        using var owner = PinnedRuntimeLease.HoldStageRoot(parent);
        using var lease = PrivateWindowsToolStage.CreateCatalogStage(owner, destination);
        await CopyEntriesAsync(parent, destination, token).ConfigureAwait(false);
    }

    private async Task CopyEntriesAsync(string parent, string destination, CancellationToken cancellationToken)
    {
        SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(destination, directory: true);
        long total = 0;
        foreach (CSharpHlsCaptureRuntimeFile entry in Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            total = checked(total + entry.Bytes);
            if (total > MaximumTotalBytes)
                throw new InvalidDataException("Capture runtime staging exceeded its aggregate byte bound.");
            string source = Path.Combine(RuntimeDirectory, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            string target = Path.Combine(destination, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
            string targetDirectory = Path.GetDirectoryName(target)!;
            Directory.CreateDirectory(targetDirectory);
            SafeToolPaths.CheckComponentsNoLinks(destination, directory: true);
            SafeToolPaths.CheckComponentsNoLinks(targetDirectory, directory: true);
            await CopyAndVerifyFileAsync(source, target, entry, cancellationToken).ConfigureAwait(false);
        }
        SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(destination, directory: true);
        ValidateNoReparseTree(destination);
    }

    private static async Task CopyAndVerifyFileAsync(string source, string destination,
        CSharpHlsCaptureRuntimeFile entry, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(Path.GetDirectoryName(destination)!, directory: true);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (input.Length != entry.Bytes || input.Length > MaximumFileBytes)
            throw new InvalidDataException("STALE: capture runtime file changed before staging: " + entry.RelativePath);
        await using FileStream output = new(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] buffer = new byte[65536];
        long copied = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            copied = checked(copied + read);
            if (copied > entry.Bytes || copied > MaximumFileBytes)
                throw new InvalidDataException("Capture runtime file grew beyond its locked size during staging.");
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        await output.FlushAsync(token).ConfigureAwait(false);
        if (copied != entry.Bytes || input.Length != entry.Bytes ||
            !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(entry.Sha256)))
            throw new InvalidDataException("STALE: capture runtime file changed while it was staged: " + entry.RelativePath);
    }

    private static async Task<bool> FileMatchesAsync(string path, long expectedBytes, string expectedSha,
        CancellationToken token)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length != expectedBytes) return false;
        byte[] digest = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
        return stream.Length == expectedBytes &&
            CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(expectedSha));
    }

    private static void ValidateReferencePacks(JsonElement packs)
    {
        if (packs.GetArrayLength() != ExpectedReferencePacks.Length)
            throw new InvalidDataException("Capture runtime lock must bind both supported reference packs.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonElement pack in packs.EnumerateArray())
        {
            RequireNoDuplicateProperties(pack, "Capture runtime reference pack");
            RequireProperties(pack, "targetFramework", "version", "path");
            string tfm = Text(pack, "targetFramework");
            string version = Text(pack, "version");
            string path = Text(pack, "path");
            if (!seen.Add(tfm)) throw new InvalidDataException("Capture runtime lock duplicates a reference pack.");
            if (!ExpectedReferencePacks.Any(expected => expected.TargetFramework == tfm &&
                    expected.Version == version && expected.Path == path))
                throw new InvalidDataException("Capture runtime reference pack does not match the supported SDK contract.");
        }
        if (ExpectedReferencePacks.Any(expected => !seen.Contains(expected.TargetFramework)))
            throw new InvalidDataException("Capture runtime lock omits a required reference pack.");
    }

    private static void ValidateRequiredClosure(string runtimeRoot, IReadOnlyList<CSharpHlsCaptureRuntimeFile> entries)
    {
        Dictionary<string, CSharpHlsCaptureRuntimeFile> files = entries.ToDictionary(
            entry => entry.RelativePath, StringComparer.Ordinal);
        if (!files.TryGetValue("dotnet", out CSharpHlsCaptureRuntimeFile? muxer) || !muxer.Executable ||
            !files.ContainsKey($"sdk/{PinnedSdkVersion}/MSBuild.dll") ||
            !files.Keys.Any(path => path.StartsWith($"sdk/{PinnedSdkVersion}/Sdks/", StringComparison.Ordinal)) ||
            ExpectedReferencePacks.Any(pack => !files.Keys.Any(path =>
                path.StartsWith(pack.Path + "/", StringComparison.Ordinal) && path.EndsWith(".dll", StringComparison.Ordinal))))
            throw new InvalidDataException("Capture runtime lock omits its executable dotnet muxer, pinned MSBuild SDK closure or a reference-pack DLL.");
        byte[] header = new byte[20];
        using (FileStream muxerStream = new(Path.Combine(runtimeRoot, "dotnet"), FileMode.Open,
                   FileAccess.Read, FileShare.Read))
            if (muxerStream.Read(header) != header.Length || header[0] != 0x7f || header[1] != (byte)'E' ||
                header[2] != (byte)'L' || header[3] != (byte)'F' ||
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(18, 2)) != 62)
                throw new InvalidDataException("Capture runtime dotnet muxer is not a Linux x86_64 ELF executable.");
    }

    private static void ValidateDirectoryClosure(string runtimeRoot, HashSet<string> lockedPaths)
    {
        HashSet<string> actual = new(StringComparer.Ordinal);
        Stack<(string Path, int Depth)> pending = new();
        pending.Push((runtimeRoot, 0));
        int directories = 1;
        int visitedEntries = 0;
        int files = 0;
        while (pending.TryPop(out (string Path, int Depth) current))
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(current.Path))
            {
                if (++visitedEntries > MaximumDirectoryEntryCount)
                    throw new InvalidDataException("Capture runtime directory closure exceeds its bounded entry count.");
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Capture runtime contains a reparse point or symbolic link: " + path);
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (current.Depth >= MaximumDirectoryDepth)
                        throw new InvalidDataException("Capture runtime directory closure exceeds its maximum depth.");
                    if (++directories > MaximumDirectoryCount)
                        throw new InvalidDataException("Capture runtime directory closure exceeds its bounded directory count.");
                    pending.Push((path, current.Depth + 1));
                    continue;
                }
                if (++files > MaximumFileCount)
                    throw new InvalidDataException("Capture runtime directory closure exceeds its bounded file count.");
                string relative = Path.GetRelativePath(runtimeRoot, path).Replace('\\', '/');
                ValidateRelativePath(relative);
                if (!actual.Add(relative))
                    throw new InvalidDataException("Capture runtime directory contains a duplicate normalized file path.");
            }
        }
        if (!actual.SetEquals(lockedPaths))
            throw new InvalidDataException("Capture runtime lock does not describe the complete directory file closure.");
    }

    private static void ValidateNoReparseTree(string root)
    {
        Stack<(string Path, int Depth)> pending = new();
        pending.Push((root, 0));
        int directories = 1;
        int visitedEntries = 0;
        while (pending.TryPop(out (string Path, int Depth) current))
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(current.Path))
            {
                if (++visitedEntries > MaximumDirectoryEntryCount)
                    throw new IOException("Partial capture runtime staging exceeds the bounded cleanup entry count.");
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Partial capture runtime staging contains a reparse point; cleanup refused.");
                if ((attributes & FileAttributes.Directory) == 0) continue;
                if (current.Depth >= MaximumDirectoryDepth || ++directories > MaximumDirectoryCount)
                    throw new IOException("Partial capture runtime staging exceeds bounded cleanup depth or directory count.");
                pending.Push((path, current.Depth + 1));
            }
        }
    }

    private static void ValidateRelativePath(string path)
    {
        if (path.Length is < 1 or > 1024 || path[0] == '/' || path.Contains('\\') ||
            !Regex.IsMatch(path, @"\A[A-Za-z0-9._+/-]+\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Capture runtime path is not a safe normalized relative path.");
        string[] segments = path.Split('/');
        if (segments.Any(segment => segment.Length == 0 || segment is "." or ".." || segment.Contains(':')))
            throw new InvalidDataException("Capture runtime path contains an unsafe or empty component.");
    }

    private static JsonElement Required(JsonElement owner, string name, params JsonValueKind[] kinds)
    {
        if (owner.ValueKind != JsonValueKind.Object || !owner.TryGetProperty(name, out JsonElement value) ||
            !kinds.Contains(value.ValueKind))
            throw new InvalidDataException("Capture runtime lock has a missing or invalid " + name + " field.");
        return value;
    }

    private static string Text(JsonElement owner, string name)
    {
        JsonElement value = Required(owner, name, JsonValueKind.String);
        return value.GetString() ?? throw new InvalidDataException("Capture runtime lock has a null " + name + " field.");
    }

    private static int Integer(JsonElement owner, string name, int minimum, int maximum)
    {
        JsonElement value = Required(owner, name, JsonValueKind.Number);
        if (!value.TryGetInt32(out int result) || result < minimum || result > maximum)
            throw new InvalidDataException("Capture runtime lock has an out-of-range " + name + " field.");
        return result;
    }

    private static long LongInteger(JsonElement owner, string name, long minimum, long maximum)
    {
        JsonElement value = Required(owner, name, JsonValueKind.Number);
        if (!value.TryGetInt64(out long result) || result < minimum || result > maximum)
            throw new InvalidDataException("Capture runtime lock has an out-of-range " + name + " field.");
        return result;
    }

    private static void RequireProperties(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object || element.EnumerateObject().Count() != names.Length ||
            names.Any(name => !element.TryGetProperty(name, out _)))
            throw new InvalidDataException("Capture runtime lock object has missing or unknown fields.");
    }

    private static void RequireNoDuplicateProperties(JsonElement element, string context)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new InvalidDataException(context + " contains a duplicate property.");
                RequireNoDuplicateProperties(property.Value, context);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in element.EnumerateArray()) RequireNoDuplicateProperties(child, context);
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool EqualDigest(string left, string right) => CryptographicOperations.FixedTimeEquals(
        Convert.FromHexString(left), Convert.FromHexString(right));
}
