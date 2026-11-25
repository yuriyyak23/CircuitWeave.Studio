using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Durable ownership record for runner-created one-shot AppContainer resources.
/// The journal never owns a caller-provided source stage.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsAppContainerRunJournal : IDisposable
{
    internal const long MaximumPrivateTempBytes = 64L * 1024 * 1024;
    private const int MaximumPrivateTempEntries = 4096;
    private const int MaximumJournalBytes = 1024 * 1024;
    private const string RootName = "appcontainer-runs";
    private readonly string _root;
    private readonly string _runDirectory;
    private readonly string _recordPath;
    private readonly FileStream _lock;
    private readonly RunRecord _record;
    private bool _disposed;

    private WindowsAppContainerRunJournal(string root, string runDirectory, FileStream runLock, RunRecord record)
    {
        _root = root;
        _runDirectory = runDirectory;
        _recordPath = Path.Combine(runDirectory, "run.json");
        _lock = runLock;
        _record = record;
        Persist();
    }

    public string RunId => _record.RunId;
    public string RunDirectory => _runDirectory;

    public static WindowsAppContainerRunJournal Begin()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("AppContainer recovery is Windows-only.");
        SecurityIdentifier sid = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current Windows user SID is unavailable.");
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio", RootName);
        EnsureProtectedRoot(root, sid);
        RecoverStale(root, sid);

        string id = Guid.NewGuid().ToString("N");
        string runDirectory = Path.Combine(root, id);
        Directory.CreateDirectory(runDirectory);
        ProtectDirectory(runDirectory, sid);
        FileStream? runLock = null;
        try
        {
            runLock = new FileStream(Path.Combine(runDirectory, "active.lock"), FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.WriteThrough);
            RunRecord record = new(1, id, sid.Value, Environment.ProcessId, CurrentProcessCreationFileTime(),
                null, null, new List<ResourceRecord>(), null);
            return new WindowsAppContainerRunJournal(root, runDirectory, runLock, record);
        }
        catch
        {
            runLock?.Dispose();
            try
            {
                foreach (string name in new[] { "run.json.tmp", "run.json", "active.lock" })
                {
                    string path = Path.Combine(runDirectory, name);
                    if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                        File.Delete(path);
                }
                Directory.Delete(runDirectory, recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    public void PlanDirectory(string kind, string path, IReadOnlyDictionary<string, string> files,
        IReadOnlyCollection<string> directories)
    {
        ThrowIfDisposed();
        if (kind is not ("install" or "private-stage" or "private-temp")) throw new ArgumentOutOfRangeException(nameof(kind));
        string canonical = Path.GetFullPath(path);
        ValidateOwnedTempPath(canonical, kind, _record.RunId);
        Dictionary<string, string> pins = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string relative, string digest) in files)
        {
            string normalized = NormalizeRelative(relative);
            if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit) || !pins.TryAdd(normalized, digest.ToUpperInvariant()))
                throw new InvalidDataException("Invalid or duplicate journal file pin.");
        }
        string[] dirs = directories.Select(NormalizeRelative).Append("").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (pins.Count > 1024 || dirs.Length > 1024) throw new InvalidDataException("Journal tree exceeds entry limits.");
        if (_record.Resources.Any(resource => resource.Kind == kind)) throw new InvalidOperationException("Resource kind already recorded.");
        _record.Resources.Add(new ResourceRecord(kind, canonical, pins, dirs));
        Persist();
    }

    public string CreatePrivateTempDirectory(SecurityIdentifier containerSid, string profileName)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(containerSid);
        if (!RegexProfileName(profileName, _record.RunId))
            throw new InvalidDataException("Private temp requires the exact journal-owned AppContainer profile.");
        string path = Path.Combine(_runDirectory, "temp");
        PlanDirectory("private-temp", path,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]);
        Directory.CreateDirectory(path);
        SafeToolPaths.CheckComponentsNoLinks(path, directory: true);

        SecurityIdentifier userSid = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current Windows user SID is unavailable.");
        DirectorySecurity parentAcl = new();
        parentAcl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        parentAcl.SetOwner(userSid);
        parentAcl.AddAccessRule(new FileSystemAccessRule(userSid, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        parentAcl.AddAccessRule(new FileSystemAccessRule(containerSid, FileSystemRights.Traverse,
            AccessControlType.Allow));
        new DirectoryInfo(_runDirectory).SetAccessControl(parentAcl);

        DirectorySecurity acl = new();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        acl.SetOwner(userSid);
        InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        acl.AddAccessRule(new FileSystemAccessRule(userSid, FileSystemRights.FullControl,
            inheritance, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(containerSid, FileSystemRights.Modify,
            inheritance, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(acl);
        string packageTemp = Path.Combine(path, "Packages", profileName.ToLowerInvariant(), "AC", "Temp");
        Directory.CreateDirectory(packageTemp);
        SafeToolPaths.CheckComponentsNoLinks(path, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(packageTemp, directory: true);
        return path;
    }

    public void PlanProfile(string profileName)
    {
        ThrowIfDisposed();
        if (!RegexProfileName(profileName, _record.RunId)) throw new InvalidDataException("Invalid journal profile identity.");
        _record.ProfileName = profileName;
        Persist();
    }

    public void RecordChild(uint pid)
    {
        ThrowIfDisposed();
        if (pid == 0) throw new ArgumentOutOfRangeException(nameof(pid));
        using Process process = Process.GetProcessById(checked((int)pid));
        _record.ChildPid = pid;
        _record.ChildCreationFileTime = process.StartTime.ToUniversalTime().ToFileTimeUtc();
        Persist();
    }

    /// <summary>Replays exact, validated cleanup and removes the journal only when all cleanup succeeds.</summary>
    public void CleanupAndComplete()
    {
        ThrowIfDisposed();
        CleanupRecord(_record, _root, expectedSid: _record.UserSid);
        _lock.Dispose();
        _disposed = true;
        DeleteJournalDirectoryContents(_runDirectory, _record);
    }

    public static int RecoverStaleForCurrentUser()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("AppContainer recovery is Windows-only.");
        SecurityIdentifier sid = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current Windows user SID is unavailable.");
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio", RootName);
        EnsureProtectedRoot(root, sid);
        return RecoverStale(root, sid);
    }

    private static int RecoverStale(string root, SecurityIdentifier currentSid)
    {
        int recovered = 0;
        foreach (string directory in Directory.EnumerateDirectories(root))
        {
            string id = Path.GetFileName(directory);
            if (!Guid.TryParseExact(id, "N", out _)) continue;
            try { SafeToolPaths.CheckComponentsNoLinks(directory, directory: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { continue; }
            string lockPath = Path.Combine(directory, "active.lock");
            FileStream runLock;
            try { runLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { continue; }
            using (runLock)
            {
                string recordPath = Path.Combine(directory, "run.json");
                if (!File.Exists(recordPath))
                {
                    try
                    {
                        ValidateUninitializedRunDirectory(directory);
                        runLock.Dispose();
                        File.Delete(lockPath);
                        string partialRecord = Path.Combine(directory, "run.json.tmp");
                        if (File.Exists(partialRecord)) File.Delete(partialRecord);
                        Directory.Delete(directory, recursive: false);
                        recovered++;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                    { }
                    continue;
                }
                RunRecord record;
                try { record = ReadRecord(recordPath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
                { continue; }
                try
                {
                    ValidateRecord(record, root, currentSid.Value);
                    if (record.RunId != id) continue;
                    ValidateJournalDirectoryContents(directory, record);
                    CleanupRecord(record, root, currentSid.Value);
                    runLock.Dispose();
                    DeleteJournalDirectoryContents(directory, record);
                    recovered++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception or
                    ArgumentException or OverflowException or JsonException or NullReferenceException)
                {
                    // Leave uncertain resources and the journal for explicit inspection/retry.
                }
            }
        }
        return recovered;
    }

    private static void CleanupRecord(RunRecord record, string root, string expectedSid)
    {
        ValidateRecord(record, root, expectedSid);
        ValidateJournalDirectoryContents(Path.Combine(root, record.RunId), record);
        if (record.ChildPid is uint childPid && ProcessIsAlive(childPid,
                record.ChildCreationFileTime ?? throw new InvalidDataException("Child creation time is absent.")))
            throw new IOException("Recorded AppContainer child is still alive.");
        if (record.ProfileName is not null)
        {
            int hr = WindowsSlangAppContainerRunner.Native.DeleteAppContainerProfile(record.ProfileName);
            if (hr != 0 && hr is not unchecked((int)0x80070002) and not unchecked((int)0x80070490))
                Marshal.ThrowExceptionForHR(hr);
        }
        foreach (ResourceRecord resource in record.Resources)
            DeleteValidatedTree(resource);
    }

    private static void DeleteValidatedTree(ResourceRecord resource)
    {
        string path = resource.Path;
        if (!Directory.Exists(path)) return;
        SafeToolPaths.CheckComponentsNoLinks(path, directory: true);
        HashSet<string> actualFiles = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> actualDirectories = new(StringComparer.OrdinalIgnoreCase) { "" };
        List<string> actualFilePaths = [];
        Stack<string> pending = new();
        int entries = 0;
        pending.Push(path);
        while (pending.TryPop(out string? directory))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++entries > MaximumPrivateTempEntries)
                    throw new InvalidDataException("Recovery refused an AppContainer tree with too many entries.");
                FileAttributes attrs = File.GetAttributes(entry);
                if ((attrs & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Recovery refused a linked tree.");
                string relative = Path.GetRelativePath(path, entry).Replace('\\', '/');
                if (relative.Count(character => character == '/') >= 16)
                    throw new InvalidDataException("Recovery refused an AppContainer tree with excessive depth.");
                if ((attrs & FileAttributes.Directory) != 0)
                {
                    if (!actualDirectories.Add(relative))
                        throw new InvalidDataException("Recovery refused case-colliding private directories.");
                    pending.Push(entry);
                }
                else
                {
                    if (!actualFiles.Add(relative))
                        throw new InvalidDataException("Recovery refused case-colliding private files.");
                    actualFilePaths.Add(entry);
                }
            }
        }
        HashSet<string> expectedFiles = new(resource.Files.Keys, StringComparer.OrdinalIgnoreCase);
        HashSet<string> expectedDirectories = new(resource.Directories, StringComparer.OrdinalIgnoreCase);
        if (resource.Kind == "private-temp"
                ? actualFiles.Count > MaximumPrivateTempEntries || actualDirectories.Count > MaximumPrivateTempEntries
                : !actualFiles.IsSubsetOf(expectedFiles) || !actualDirectories.IsSubsetOf(expectedDirectories))
            throw new InvalidDataException("Recovery refused unexpected private tree contents.");
        long totalBytes = 0;
        long maximumBytes = resource.Kind == "install"
            ? WindowsAppContainerReadOnlyTreeLease.MaximumInstallationBytes
            : resource.Kind == "private-temp" ? MaximumPrivateTempBytes : WindowsAppContainerReadOnlyTreeLease.MaximumBytes;
        foreach (string full in actualFilePaths)
        {
            SafeToolPaths.CheckComponentsNoLinks(full, directory: false);
            totalBytes = checked(totalBytes + new FileInfo(full).Length);
            if (totalBytes > maximumBytes)
                throw new InvalidDataException("Recovery refused a run tree over its declared byte limit.");
        }
        foreach (string full in actualFilePaths)
        {
            SafeToolPaths.CheckComponentsNoLinks(full, directory: false);
            File.Delete(full);
        }
        foreach (string relative in actualDirectories.Where(relative => relative.Length != 0)
                     .OrderByDescending(relative => relative.Count(character => character == '/')))
        {
            string full = Path.Combine(path, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(full, directory: true);
            Directory.Delete(full, recursive: false);
        }
        SafeToolPaths.CheckComponentsNoLinks(path, directory: true);
        Directory.Delete(path, recursive: false);
    }

    private static void ValidateRecord(RunRecord record, string root, string expectedSid)
    {
        if (record.Schema != 1 || record.RunId is not { Length: 32 } || !Guid.TryParseExact(record.RunId, "N", out _) ||
            record.UserSid != expectedSid || record.OwnerPid <= 0 || record.OwnerCreationFileTime <= 0 ||
            record.Resources is null || record.Resources.Count > 3 || record.UserSid.Length > 184 ||
            record.ChildPid is not null && (record.ChildPid == 0 || record.ChildCreationFileTime is null or <= 0))
            throw new InvalidDataException("Invalid or foreign AppContainer run journal.");
        foreach (ResourceRecord resource in record.Resources)
        {
            if (resource is null || resource.Path is null || resource.Files is null || resource.Directories is null ||
                resource.Kind is not ("install" or "private-stage" or "private-temp") ||
                resource.Files.Count > 1024 || resource.Directories.Length > 1024)
                throw new InvalidDataException("Invalid journal resource bounds.");
            if (record.Resources.Count(item => item.Kind == resource.Kind) != 1)
                throw new InvalidDataException("Duplicate journal resource kind.");
            foreach ((string relative, string digest) in resource.Files)
                if (NormalizeRelative(relative) != relative || digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit))
                    throw new InvalidDataException("Invalid journal file manifest.");
            foreach (string relative in resource.Directories)
                if (NormalizeRelative(relative) != relative)
                    throw new InvalidDataException("Invalid journal directory manifest.");
            ValidateOwnedTempPath(resource.Path, resource.Kind, record.RunId);
        }
        if (record.ProfileName is not null && !RegexProfileName(record.ProfileName, record.RunId))
            throw new InvalidDataException("Invalid journal profile name.");
        string runDir = Path.Combine(root, record.RunId);
        SafeToolPaths.CheckComponentsNoLinks(runDir, directory: true);
    }

    private static void ValidateJournalDirectoryContents(string directory, RunRecord record)
    {
        HashSet<string> controlFiles = new(StringComparer.Ordinal) { "active.lock", "run.json", "run.json.tmp" };
        HashSet<string> resourceDirectories = new(StringComparer.Ordinal);
        foreach (ResourceRecord resource in record.Resources)
            resourceDirectories.Add(Path.GetFileName(resource.Path));
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
        {
            FileAttributes attributes = File.GetAttributes(entry);
            string name = Path.GetFileName(entry);
            bool isDirectory = (attributes & FileAttributes.Directory) != 0;
            bool reparse = (attributes & FileAttributes.ReparsePoint) != 0;
            if (reparse || resourceDirectories.Contains(name) != isDirectory ||
                !resourceDirectories.Contains(name) && (isDirectory || !controlFiles.Contains(name)))
                throw new InvalidDataException("Recovery refused an unexpected journal-directory entry.");
        }
    }

    private static void ValidateUninitializedRunDirectory(string directory)
    {
        HashSet<string> allowed = new(StringComparer.Ordinal) { "active.lock", "run.json.tmp" };
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(entry) & FileAttributes.Directory) != 0 || !allowed.Contains(Path.GetFileName(entry)))
                throw new InvalidDataException("Unexpected entry in uninitialized run journal.");
    }

    private static void DeleteJournalDirectoryContents(string directory, RunRecord record)
    {
        ValidateJournalDirectoryContents(directory, record);
        string lockPath = Path.Combine(directory, "active.lock");
        string temporaryPath = Path.Combine(directory, "run.json.tmp");
        string recordPath = Path.Combine(directory, "run.json");
        if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        if (File.Exists(lockPath)) File.Delete(lockPath);
        if (File.Exists(recordPath)) File.Delete(recordPath);
        Directory.Delete(directory, recursive: false);
    }

    private static void ValidateOwnedTempPath(string path, string kind, string id)
    {
        string full = Path.GetFullPath(path);
        string expectedParent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio", RootName, id);
        string expectedLeaf = kind switch
        {
            "install" => "install",
            "private-stage" => "stage",
            "private-temp" => "temp",
            _ => throw new InvalidDataException("Unknown AppContainer run resource kind.")
        };
        if (!SafeToolPaths.Equal(Path.GetDirectoryName(full)!, expectedParent) || Path.GetFileName(full) != expectedLeaf)
            throw new InvalidDataException("Journal resource path is not the exact run-owned private path.");
        SafeToolPaths.CheckComponentsNoLinks(expectedParent, directory: true);
    }

    private static bool RegexProfileName(string name, string id) => name == "CircuitWeave.Tool." + id ||
        name == "CircuitWeave.Yosys." + id || name == "CircuitWeave.Vvp." + id ||
        name == "CircuitWeave.Verilator." + id || name == "CircuitWeave.Iverilog." + id;

    private static bool ProcessIsAlive(uint pid, long creationFileTime)
    {
        try
        {
            using Process process = Process.GetProcessById(checked((int)pid));
            if (process.HasExited) return false;
            return process.StartTime.ToUniversalTime().ToFileTimeUtc() == creationFileTime;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private static long CurrentProcessCreationFileTime()
    {
        using Process process = Process.GetCurrentProcess();
        return process.StartTime.ToUniversalTime().ToFileTimeUtc();
    }

    private static RunRecord ReadRecord(string path)
    {
        using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length is < 2 or > MaximumJournalBytes) throw new InvalidDataException("Journal size is invalid.");
        using JsonDocument document = JsonDocument.Parse(file, new JsonDocumentOptions { MaxDepth = 12 });
        ValidateNoDuplicateProperties(document.RootElement);
        RunRecord record = document.RootElement.Deserialize<RunRecord>() ?? throw new InvalidDataException("Journal is empty.");
        return record;
    }

    private static void ValidateNoDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate field in AppContainer run journal.");
                ValidateNoDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray()) ValidateNoDuplicateProperties(item);
    }

    private void Persist()
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(_record);
        if (bytes.Length > MaximumJournalBytes) throw new InvalidDataException("Journal exceeds its size limit.");
        string temporary = _recordPath + ".tmp";
        SafeToolPaths.CheckComponentsNoLinks(_runDirectory, directory: true);
        if (File.Exists(temporary) || Directory.Exists(temporary))
            throw new InvalidDataException("Journal temporary path already exists.");
        using (FileStream file = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        { file.Write(bytes); file.Flush(flushToDisk: true); }
        if (File.Exists(_recordPath)) File.Replace(temporary, _recordPath, null, ignoreMetadataErrors: true);
        else File.Move(temporary, _recordPath);
    }

    private static string NormalizeRelative(string path)
    {
        string value = path.Replace('\\', '/');
        if (value.Length == 0) return "";
        if (value.StartsWith('/') || value.Contains(':') || value.Split('/').Any(part => part.Length == 0 || part is "." or ".."))
            throw new InvalidDataException("Unsafe relative path in run journal.");
        return value;
    }

    private static void EnsureProtectedRoot(string root, SecurityIdentifier sid)
    {
        string? volume = Path.GetPathRoot(root);
        if (volume is null || (OperatingSystem.IsWindows() && new DriveInfo(volume).DriveType == DriveType.Network))
            throw new IOException("AppContainer run journal does not support network storage.");
        string parent = Path.GetDirectoryName(root)!;
        if (!Directory.Exists(parent)) Directory.CreateDirectory(parent);
        SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
        if (!Directory.Exists(root)) Directory.CreateDirectory(root);
        SafeToolPaths.CheckComponentsNoLinks(root, directory: true);
        ProtectDirectory(root, sid);
    }

    private static void ProtectDirectory(string path, SecurityIdentifier sid)
    {
        DirectorySecurity acl = new();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        acl.SetOwner(sid);
        acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(acl);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WindowsAppContainerRunJournal));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lock.Dispose();
    }

    private sealed class RunRecord
    {
        public RunRecord() { }
        public RunRecord(int schema, string runId, string userSid, int ownerPid, long ownerCreationFileTime,
            uint? childPid, long? childCreationFileTime, List<ResourceRecord> resources, string? profileName)
        {
            Schema = schema; RunId = runId; UserSid = userSid; OwnerPid = ownerPid;
            OwnerCreationFileTime = ownerCreationFileTime; ChildPid = childPid;
            ChildCreationFileTime = childCreationFileTime; Resources = resources; ProfileName = profileName;
        }
        public int Schema { get; set; }
        public string RunId { get; set; } = "";
        public string UserSid { get; set; } = "";
        public int OwnerPid { get; set; }
        public long OwnerCreationFileTime { get; set; }
        public uint? ChildPid { get; set; }
        public long? ChildCreationFileTime { get; set; }
        public List<ResourceRecord> Resources { get; set; } = [];
        public string? ProfileName { get; set; }
    }
    private sealed record ResourceRecord(string Kind, string Path, Dictionary<string, string> Files,
        string[] Directories);
}

[SupportedOSPlatform("windows")]
public static class WindowsAppContainerRunRecovery
{
    /// <summary>Recovers only abandoned, exact-path AppContainer resources owned by this Windows user.</summary>
    public static int RecoverStaleRunsForCurrentUser() => WindowsAppContainerRunJournal.RecoverStaleForCurrentUser();
}
