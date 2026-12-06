using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.EXT15;

public sealed record ReleaseFile(string Path, string Sha256, long Size, string Kind);
public sealed record ReleaseManifest(string Schema, string Version, string SdkVersion,
    string RuntimeIdentifier, string AppHost, string OptionalTools, bool NetworkUpdatesEnabled,
    bool RequiresUserLaunch, IReadOnlyList<ReleaseFile> Files);

public static class ReleasePackage
{
    private const string Schema = "cwstudio.release/v1";
    private const string LegacyHost = "CircuitWeave.Studio.WinUI.exe";
    private const string UiV2Host = "CircuitWeave.Studio.UIv2.exe";
    private const string ManifestName = "release-manifest.json";
    private const string InstalledPin = "release-manifest.sha256";
    private const string LicenseName = "LICENSE";
    private const string NoticeName = "NOTICE.txt";
    private const string SbomName = "sbom.spdx.json";
    private const string Sdk = "11.0.100";
    private const long EntryLimit = 1024L * 1024 * 1024;
    private const long TotalLimit = 4L * EntryLimit;
    private const int ManifestLimit = 16 * 1024 * 1024;
    private const int SidecarLimit = 4096;
    private const int EntryCountLimit = 32768;
    private static readonly DateTimeOffset ZipTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, MaxDepth = 16
    };

    public static string Pack(string publishDirectory, string repository, string archive, string version,
        string sdkVersion, string target = "WinUI")
    {
        ValidateVersion(version);
        Require(sdkVersion == Sdk, "Unpinned SDK");
        string host = target switch
        {
            "WinUI" => LegacyHost, "UIv2" => UiV2Host,
            _ => throw new InvalidDataException("Unknown explicit release target")
        };
        string source = Path.GetFullPath(publishDirectory);
        string repo = Path.GetFullPath(repository);
        archive = Path.GetFullPath(archive);
        Require(archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase), "Expected ZIP output");
        CheckDirectory(source);
        CheckDirectory(repo);
        Require(!string.Equals(source, archive, StringComparison.OrdinalIgnoreCase) && !IsWithin(source, archive),
            "Output cannot be inside publish directory");
        string parent = Path.GetDirectoryName(archive)!;
        EnsureDirectory(parent);
        RequireAbsent(archive);
        RequireAbsent(archive + ".sha256");
        string stage = Path.Combine(parent, ".ext15-pack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        string stagedZip = Path.Combine(stage, Path.GetFileName(archive));
        bool published = false;
        try
        {
            var files = new List<(string Relative, string Full)>();
            Walk(source, "", files, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            Require(files.Count <= EntryCountLimit - 4, "Too many publish files");
            var pins = new List<ReleaseFile>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            using (var output = new FileStream(stagedZip, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
            {
                foreach (var file in files.OrderBy(f => f.Relative, StringComparer.Ordinal))
                {
                    string name = "app/" + file.Relative;
                    AddPath(paths, name);
                    CheckRegularFile(file.Full);
                    using var input = File.OpenRead(file.Full);
                    CheckAppImage(name, input, host, packing: true);
                    input.Position = 0;
                    pins.Add(WriteEntry(zip, name, input, "app-payload", ref total));
                }
                CheckRegularFile(Path.Combine(repo, LicenseName));
                using (var license = File.OpenRead(Path.Combine(repo, LicenseName)))
                    pins.Add(WriteEntry(zip, LicenseName, license, "license", ref total));
                pins.Add(WriteBytes(zip, NoticeName, Encoding.UTF8.GetBytes(
                    "CircuitWeave Studio offline release candidate.\nGPL-3.0 license: LICENSE.\n" +
                    "Third-party component provenance, license obligations and dependency closure require review.\n" +
                    "Optional external tools are not bundled. No network updater or automatic launch.\n"),
                    "notice", ref total));
                byte[] sbom = CreateSbom(pins, version, host);
                Require(sbom.Length <= ManifestLimit, "SPDX inventory exceeds limit");
                pins.Add(WriteBytes(zip, SbomName, sbom, "spdx", ref total));
                var manifest = new ReleaseManifest(Schema, version, Sdk, "win-x64", host,
                    "UnavailableNotBundled", false, true, pins.OrderBy(p => p.Path, StringComparer.Ordinal).ToArray());
                ValidateManifest(manifest);
                byte[] json = JsonSerializer.SerializeToUtf8Bytes(manifest, Json);
                Require(json.Length <= ManifestLimit, "Release manifest exceeds limit");
                WriteBytes(zip, ManifestName, json, "manifest", ref total);
            }
            File.WriteAllText(stagedZip + ".sha256", HashFile(stagedZip) + "  " + Path.GetFileName(archive) + "\n");
            _ = Verify(stagedZip);
            File.Move(stagedZip, archive);
            published = true;
            File.Move(stagedZip + ".sha256", archive + ".sha256");
            return archive;
        }
        catch
        {
            if (published) File.Delete(archive);
            throw;
        }
        finally { Directory.Delete(stage, recursive: true); }
    }

    public static ReleaseManifest Verify(string archive)
    {
        using var stream = OpenPinnedArchive(archive);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        return VerifyArchive(zip).Manifest;
    }

    public static string Installation(string version)
    {
        ValidateVersion(version);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Require(!string.IsNullOrWhiteSpace(local) && Path.IsPathFullyQualified(local), "LocalAppData unavailable");
        return Path.Combine(local, "CircuitWeaveStudio", "Versions", version);
    }

    public static string Install(string archive)
    {
        Require(OperatingSystem.IsWindows(), "Windows-only installation");
        using var stream = OpenPinnedArchive(archive);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var verified = VerifyArchive(zip);
        string destination = Installation(verified.Manifest.Version);
        string parent = Path.GetDirectoryName(destination)!;
        EnsureDirectory(parent);
        RequireAbsent(destination);
        string stage = Path.Combine(parent, ".ext15-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        bool committed = false;
        try
        {
            foreach (var pin in verified.Manifest.Files)
            {
                string file = SafeChild(stage, pin.Path);
                EnsureDirectory(Path.GetDirectoryName(file)!);
                using var input = verified.Entries[pin.Path].Open();
                using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                var actual = CopyHash(input, output, pin.Size);
                Require(actual.Size == pin.Size && DigestEquals(actual.Hash, pin.Sha256), "Extraction pin mismatch");
            }
            File.WriteAllBytes(Path.Combine(stage, ManifestName), verified.ManifestBytes);
            File.WriteAllText(Path.Combine(stage, InstalledPin), HashBytes(verified.ManifestBytes) + "\n");
            _ = ValidateInstalled(stage, verified.Manifest.Version);
            Directory.Move(stage, destination); // never overwrite, same volume
            committed = true;
            return destination;
        }
        finally
        {
            if (!committed) Directory.Delete(stage, recursive: true);
        }
    }

    public static ReleaseManifest VerifyInstallation(string version) =>
        ValidateInstalled(Installation(version), version);

    public static void Uninstall(string version)
    {
        Require(OperatingSystem.IsWindows(), "Windows-only uninstallation");
        string root = Installation(version);
        _ = ValidateInstalled(root, version);
        string quarantine = Path.Combine(Path.GetDirectoryName(root)!, ".ext15-remove-" + Guid.NewGuid().ToString("N"));
        Directory.Move(root, quarantine);
        try
        {
            var manifest = ValidateInstalled(quarantine, version);
            // Do not recursively delete unknown data. Delete only the validated paths.
            foreach (var pin in manifest.Files)
            {
                string file = SafeChild(quarantine, pin.Path);
                CheckRegularFile(file);
                File.Delete(file);
            }
            File.Delete(Path.Combine(quarantine, ManifestName));
            File.Delete(Path.Combine(quarantine, InstalledPin));
            foreach (string dir in ExpectedDirectories(manifest.Files.Select(p => p.Path))
                .OrderByDescending(p => p.Count(c => c == '/')).ThenByDescending(p => p.Length))
                Directory.Delete(SafeChild(quarantine, dir), recursive: false);
            Directory.Delete(quarantine, recursive: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Preserve any remaining material rather than claiming successful cleanup.
            if (Directory.Exists(quarantine) && !Directory.Exists(root))
                Directory.Move(quarantine, root);
            throw new IOException("Uninstall incomplete; remaining files retained", ex);
        }
    }

    public static byte[] ReadBounded(Stream input, int limit, string message)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        using var output = new MemoryStream();
        byte[] buffer = new byte[8192];
        while (true)
        {
            int read = input.Read(buffer, 0, buffer.Length);
            if (read == 0) return output.ToArray();
            Require(output.Length + read <= limit, message);
            output.Write(buffer, 0, read);
        }
    }

    private sealed record VerifiedArchive(ReleaseManifest Manifest, byte[] ManifestBytes,
        Dictionary<string, ZipArchiveEntry> Entries);

    private static VerifiedArchive VerifyArchive(ZipArchive zip)
    {
        Require(zip.Entries.Count <= EntryCountLimit, "Too many ZIP entries");
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            string path = entry.FullName;
            AddPath(paths, path);
            int unixType = (entry.ExternalAttributes >> 16) & 0xF000;
            Require((unixType == 0 || unixType == 0x8000) &&
                (entry.ExternalAttributes & (int)(FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0,
                "ZIP link or non-regular entry");
            Require(entry.Length >= 0 && entry.Length <= EntryLimit, "ZIP entry exceeds size limit");
            total = checked(total + entry.Length);
            Require(total <= TotalLimit, "Expanded ZIP exceeds limit");
            entries.Add(path, entry);
        }
        ValidateTreePaths(paths);
        Require(entries.TryGetValue(ManifestName, out var manifestEntry) &&
            manifestEntry.FullName == ManifestName, "Missing release manifest");
        using var manifestStream = manifestEntry!.Open();
        byte[] bytes = ReadBounded(manifestStream, ManifestLimit, "Release manifest exceeds limit");
        Require(bytes.LongLength == manifestEntry.Length, "Manifest length mismatch");
        var manifest = ParseManifest(bytes);
        Require(entries.Count == manifest.Files.Count + 1, "Unexpected or missing ZIP entry");
        foreach (var pin in manifest.Files)
        {
            Require(entries.TryGetValue(pin.Path, out var entry) && entry.FullName == pin.Path &&
                entry.Length == pin.Size, "Missing or wrong-length entry: " + pin.Path);
            using (var input = entry!.Open())
            {
                var actual = CopyHash(input, null, pin.Size);
                Require(actual.Size == pin.Size && DigestEquals(actual.Hash, pin.Sha256), "Asset hash mismatch: " + pin.Path);
            }
            if (pin.Path.StartsWith("app/", StringComparison.Ordinal))
            {
                using var input = entry.Open();
                CheckAppImage(pin.Path, input, manifest.AppHost, packing: false);
            }
        }
        using (var sbom = entries[SbomName].Open())
            ValidateSbom(ReadBounded(sbom, ManifestLimit, "SPDX inventory exceeds limit"), manifest);
        return new VerifiedArchive(manifest, bytes, entries);
    }

    private static ReleaseManifest ValidateInstalled(string root, string version)
    {
        CheckDirectory(root);
        string manifestPath = SafeChild(root, ManifestName);
        string pinPath = SafeChild(root, InstalledPin);
        CheckRegularFile(manifestPath);
        CheckRegularFile(pinPath);
        byte[] bytes;
        using (var input = File.OpenRead(manifestPath))
            bytes = ReadBounded(input, ManifestLimit, "Installed manifest exceeds limit");
        string expected;
        using (var input = File.OpenRead(pinPath))
            expected = Encoding.UTF8.GetString(ReadBounded(input, SidecarLimit, "Installed pin exceeds limit")).Trim();
        Require(DigestEquals(HashBytes(bytes), expected), "Installed manifest pin mismatch");
        var manifest = ParseManifest(bytes);
        Require(manifest.Version == version, "Installed version mismatch");
        var files = new List<(string Relative, string Full)>();
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Walk(root, "", files, directories);
        var expectedFiles = manifest.Files.Select(p => p.Path).Append(ManifestName).Append(InstalledPin)
            .ToHashSet(StringComparer.Ordinal);
        Require(files.Count == expectedFiles.Count && files.All(f => expectedFiles.Contains(f.Relative)),
            "Unknown or missing installed file");
        Require(directories.SetEquals(ExpectedDirectories(expectedFiles)), "Unknown or missing installed directory");
        foreach (var pin in manifest.Files)
        {
            string file = SafeChild(root, pin.Path);
            CheckRegularFile(file);
            using var input = File.OpenRead(file);
            var actual = CopyHash(input, null, pin.Size);
            Require(actual.Size == pin.Size && DigestEquals(actual.Hash, pin.Sha256), "Installed asset changed: " + pin.Path);
            if (pin.Path.StartsWith("app/", StringComparison.Ordinal))
            {
                input.Position = 0;
                CheckAppImage(pin.Path, input, manifest.AppHost, packing: false);
            }
        }
        using (var input = File.OpenRead(SafeChild(root, SbomName)))
            ValidateSbom(ReadBounded(input, ManifestLimit, "SPDX inventory exceeds limit"), manifest);
        return manifest;
    }

    private static ReleaseManifest ParseManifest(byte[] bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
            RejectDuplicateProperties(document.RootElement);
            var manifest = JsonSerializer.Deserialize<ReleaseManifest>(bytes, Json)
                ?? throw new InvalidDataException("Missing manifest object");
            ValidateManifest(manifest);
            return manifest;
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid release manifest", ex); }
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                Require(names.Add(property.Name), "Duplicate JSON property");
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicateProperties(item);
    }

    private static void ValidateManifest(ReleaseManifest manifest)
    {
        Require(manifest.Schema == Schema && manifest.SdkVersion == Sdk &&
            manifest.RuntimeIdentifier == "win-x64" && (manifest.AppHost == LegacyHost || manifest.AppHost == UiV2Host) &&
            manifest.OptionalTools == "UnavailableNotBundled" && !manifest.NetworkUpdatesEnabled &&
            manifest.RequiresUserLaunch, "Invalid release policy");
        ValidateVersion(manifest.Version);
        Require(manifest.Files is not null && manifest.Files.Count > 0 &&
            manifest.Files.Count < EntryCountLimit, "Invalid release file count");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var pin in manifest.Files!)
        {
            Require(pin is not null, "Null file pin");
            AddPath(paths, pin!.Path);
            Require(IsDigest(pin.Sha256) && pin.Size >= 0 && pin.Size <= EntryLimit &&
                !string.IsNullOrWhiteSpace(pin.Kind), "Invalid file pin");
            total = checked(total + pin.Size);
            Require(total <= TotalLimit, "Release exceeds size limit");
            Require(pin.Path.StartsWith("app/", StringComparison.Ordinal) ||
                pin.Path is LicenseName or NoticeName or SbomName, "Unexpected manifest path");
        }
        ValidateTreePaths(paths);
        string stem = Path.GetFileNameWithoutExtension(manifest.AppHost);
        foreach (string required in new[] { "app/" + manifest.AppHost, "app/" + stem + ".deps.json",
            "app/" + stem + ".runtimeconfig.json", LicenseName, NoticeName, SbomName })
            Require(manifest.Files!.Any(p => p.Path == required && p.Size > 0), "Required asset missing: " + required);
    }

    private static byte[] CreateSbom(IEnumerable<ReleaseFile> pins, string version, string host)
    {
        var ordered = pins.OrderBy(p => p.Path, StringComparer.Ordinal).ToArray();
        string identity = HashBytes(Encoding.UTF8.GetBytes(string.Join("\n", ordered.Select(p => p.Path + ":" + p.Sha256))));
        var document = new
        {
            spdxVersion = "SPDX-2.3", dataLicense = "CC0-1.0", SPDXID = "SPDXRef-DOCUMENT",
            name = host + "-" + version, documentNamespace = "https://github.com/yuriyyak23/CircuitWeave.Studio/spdx/" + identity,
            creationInfo = new { created = "1980-01-01T00:00:00Z", creators = new[] { "Tool: CircuitWeave-EXT15" },
                comment = "Deterministic file inventory timestamp; not a build receipt or license audit." },
            files = ordered.Select((p, i) => new
            {
                fileName = "./" + p.Path, SPDXID = "SPDXRef-File-" + (i + 1),
                checksums = new[] { new { algorithm = "SHA256", checksumValue = p.Sha256.ToLowerInvariant() } },
                licenseConcluded = "NOASSERTION", licenseInfoInFiles = new[] { "NOASSERTION" },
                copyrightText = "NOASSERTION"
            }).ToArray(),
            relationships = ordered.Select((_, i) => new { spdxElementId = "SPDXRef-DOCUMENT",
                relationshipType = "DESCRIBES", relatedSpdxElement = "SPDXRef-File-" + (i + 1) }).ToArray()
        };
        return JsonSerializer.SerializeToUtf8Bytes(document, new JsonSerializerOptions { WriteIndented = true });
    }

    private static void ValidateSbom(byte[] bytes, ReleaseManifest manifest)
    {
        // This deterministic inventory is generated from every other payload pin.
        byte[] expected = CreateSbom(manifest.Files.Where(p => p.Path != SbomName), manifest.Version, manifest.AppHost);
        Require(bytes.AsSpan().SequenceEqual(expected), "SPDX inventory does not match release file pins");
    }

    private static FileStream OpenPinnedArchive(string archive)
    {
        archive = Path.GetFullPath(archive);
        CheckRegularFile(archive);
        CheckRegularFile(archive + ".sha256");
        string sidecar;
        using (var pin = File.OpenRead(archive + ".sha256"))
            sidecar = Encoding.UTF8.GetString(ReadBounded(pin, SidecarLimit, "SHA256 sidecar exceeds limit"));
        Require(sidecar.Length >= 67 && IsDigest(sidecar[..64]) &&
            sidecar[64..].TrimEnd('\r', '\n') == "  " + Path.GetFileName(archive), "Invalid SHA256 sidecar");
        var stream = File.OpenRead(archive);
        try
        {
            Require(stream.Length <= TotalLimit + ManifestLimit, "Archive exceeds size limit");
            Require(DigestEquals(Convert.ToHexString(SHA256.HashData(stream)), sidecar[..64]), "Archive SHA256 mismatch");
            stream.Position = 0;
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    private static ReleaseFile WriteBytes(ZipArchive zip, string path, byte[] bytes, string kind, ref long total)
    {
        using var input = new MemoryStream(bytes, writable: false);
        return WriteEntry(zip, path, input, kind, ref total);
    }

    private static ReleaseFile WriteEntry(ZipArchive zip, string path, Stream input, string kind, ref long total)
    {
        ValidatePath(path);
        Require(input.Length <= EntryLimit, "Input exceeds entry size limit");
        long length = input.Length;
        Require(total + length <= TotalLimit, "Release exceeds aggregate size limit");
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        entry.LastWriteTime = ZipTime;
        entry.ExternalAttributes = 0;
        using var output = entry.Open();
        var result = CopyHash(input, output, length);
        Require(result.Size == length, "Input changed during pack");
        total += result.Size;
        return new ReleaseFile(path, result.Hash, result.Size, kind);
    }

    private static (long Size, string Hash) CopyHash(Stream input, Stream? output, long limit)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        long size = 0;
        while (true)
        {
            int read = input.Read(buffer, 0, buffer.Length);
            if (read == 0) return (size, Convert.ToHexString(hash.GetHashAndReset()));
            size += read;
            Require(size <= limit, "Stream exceeds declared size");
            hash.AppendData(buffer, 0, read);
            output?.Write(buffer, 0, read);
        }
    }

    private static void CheckAppImage(string path, Stream stream, string host, bool packing)
    {
        bool required = path == "app/" + host;
        string forbidden = packing ? "External EDA executable must not be bundled" : "EDA executable bundled";
        Require(required || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), forbidden + ": " + path);
        Span<byte> dos = stackalloc byte[64];
        int length = stream.ReadAtLeast(dos, dos.Length, throwOnEndOfStream: false);
        if (length < 2 || dos[0] != (byte)'M' || dos[1] != (byte)'Z')
        {
            Require(!required, "Required apphost is not PE");
            return;
        }
        Require(length == 64, "Truncated PE header");
        int offset = BinaryPrimitives.ReadInt32LittleEndian(dos[60..]);
        Require(offset >= 64 && offset <= 1024 * 1024, "Invalid PE header offset");
        Span<byte> skip = stackalloc byte[4096];
        for (int remaining = offset - 64; remaining > 0;)
        {
            int count = Math.Min(remaining, skip.Length);
            Require(stream.ReadAtLeast(skip[..count], count, false) == count, "Truncated PE header");
            remaining -= count;
        }
        Span<byte> coff = stackalloc byte[26];
        Require(stream.ReadAtLeast(coff, coff.Length, false) == coff.Length &&
            BinaryPrimitives.ReadUInt32LittleEndian(coff) == 0x00004550, "Invalid PE signature");
        ushort machine = BinaryPrimitives.ReadUInt16LittleEndian(coff[4..]);
        ushort optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(coff[20..]);
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(coff[22..]);
        ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(coff[24..]);
        Require(optionalSize >= 2 && (magic == 0x10b || magic == 0x20b) && (flags & 0x0002) != 0,
            "Invalid PE image header");
        bool dll = (flags & 0x2000) != 0;
        Require(required ? !dll && machine == 0x8664 && magic == 0x20b : dll,
            required ? "Required apphost must be x64 PE executable" : forbidden + ": " + path);
    }

    private static void Walk(string root, string relative, List<(string Relative, string Full)> files,
        HashSet<string> directories)
    {
        string path = relative.Length == 0 ? root : SafeChild(root, relative);
        CheckDirectory(path);
        foreach (string item in Directory.EnumerateFileSystemEntries(path))
        {
            string name = relative.Length == 0 ? Path.GetFileName(item) : relative + "/" + Path.GetFileName(item);
            ValidatePath(name);
            var attributes = File.GetAttributes(item);
            Require((attributes & FileAttributes.ReparsePoint) == 0, "Reparse point refused: " + name);
            if ((attributes & FileAttributes.Directory) != 0)
            {
                Require(directories.Add(name) && directories.Count <= EntryCountLimit, "Duplicate or excessive directories");
                Walk(root, name, files, directories);
            }
            else
            {
                CheckRegularFile(item);
                files.Add((name, item));
                Require(files.Count <= EntryCountLimit, "Too many files");
            }
        }
    }

    private static HashSet<string> ExpectedDirectories(IEnumerable<string> files)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
            for (int i = file.LastIndexOf('/'); i >= 0; i = file.LastIndexOf('/', i - 1))
            {
                result.Add(file[..i]);
                if (i == 0) break;
            }
        return result;
    }

    private static void AddPath(HashSet<string> paths, string path)
    {
        ValidatePath(path);
        Require(paths.Add(path), "Duplicate package path: " + path);
        for (int i = path.IndexOf('/'); i >= 0; i = path.IndexOf('/', i + 1))
            Require(!paths.Contains(path[..i]), "File/directory collision");
    }

    private static void ValidateTreePaths(HashSet<string> paths)
    {
        foreach (string path in paths)
            for (int i = path.IndexOf('/'); i >= 0; i = path.IndexOf('/', i + 1))
                Require(!paths.Contains(path[..i]), "File/directory collision");
    }

    private static void ValidatePath(string path)
    {
        Require(!string.IsNullOrEmpty(path) && path.Length <= 1024 && !path.StartsWith('/') &&
            !path.Contains('\\') && !path.Contains(':'), "Unsafe package path");
        string[] parts = path.Split('/');
        Require(parts.Length <= 32, "Package path too deep");
        foreach (string part in parts)
        {
            Require(part.Length is > 0 and <= 255 && part is not "." and not ".." &&
                !part.EndsWith('.') && !part.EndsWith(' ') &&
                !part.Any(c => char.IsControl(c) || "<>\"|?*".Contains(c)), "Unsafe package path: " + path);
            string stem = part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            Require(stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
                !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                    stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".Contains(stem[3])),
                "Reserved Windows path: " + path);
        }
    }

    private static string SafeChild(string root, string relative)
    {
        ValidatePath(relative);
        string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        Require(IsWithin(root, full), "Path escapes release root");
        return full;
    }

    private static bool IsWithin(string root, string path) =>
        path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static void CheckDirectory(string path)
    {
        for (DirectoryInfo? info = new(Path.GetFullPath(path)); info is not null; info = info.Parent)
        {
            var attributes = File.GetAttributes(info.FullName);
            Require((attributes & FileAttributes.Directory) != 0 &&
                (attributes & FileAttributes.ReparsePoint) == 0, "Unsafe directory: " + info.FullName);
        }
    }

    private static void CheckRegularFile(string path)
    {
        CheckDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var attributes = File.GetAttributes(path);
        Require((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) == 0,
            "Unsafe file: " + path);
    }

    private static void EnsureDirectory(string path)
    {
        if (!Directory.Exists(path))
        {
            string? parent = Path.GetDirectoryName(path);
            if (parent is not null) EnsureDirectory(parent);
            Directory.CreateDirectory(path);
        }
        CheckDirectory(path);
    }

    private static void RequireAbsent(string path)
    {
        try { _ = File.GetAttributes(path); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        throw new IOException("Output already exists: " + path);
    }

    private static void ValidateVersion(string version) =>
        Require(version is not null && version.Length <= 64 &&
            Regex.IsMatch(version, @"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9]+(?:[.-][A-Za-z0-9]+)*)?\z",
                RegexOptions.CultureInvariant), "Invalid release version");

    private static bool IsDigest(string? hash) =>
        hash is not null && hash.Length == 64 && hash.All(Uri.IsHexDigit);

    private static bool DigestEquals(string actual, string? expected) =>
        IsDigest(expected) && string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

    private static string HashBytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static string HashFile(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
