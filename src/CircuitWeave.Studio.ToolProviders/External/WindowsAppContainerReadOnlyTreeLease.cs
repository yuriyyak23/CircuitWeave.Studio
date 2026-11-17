using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Keeps a bounded AppContainer input tree stable for one child lifetime.
/// This is a host-side lease, not a general sandbox or proof authority.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsAppContainerReadOnlyTreeLease : IAsyncDisposable
{
    private const int MaximumEntries = 1024;
    internal const long MaximumBytes = 16 * 1024 * 1024;
    internal const long MaximumInstallationBytes = 512L * 1024 * 1024;
    private readonly List<FileStream> _files;
    private readonly List<SafeFileHandle> _directories;
    private bool _disposed;
    private static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private WindowsAppContainerReadOnlyTreeLease(List<FileStream> files, List<SafeFileHandle> directories)
    {
        _files = files;
        _directories = directories;
    }

    public static async Task<WindowsAppContainerReadOnlyTreeLease> AcquireAsync(string root,
        IReadOnlyDictionary<string, string> expectedFileSha256,
        IReadOnlyCollection<string> expectedDirectories,
        SecurityIdentifier containerSid, CancellationToken token, long maximumBytes = MaximumBytes) =>
        await AcquireCoreAsync(root, expectedFileSha256, expectedDirectories, containerSid,
            null, null, null, null, null, token, maximumBytes);

    internal static Task<WindowsAppContainerReadOnlyTreeLease> AcquireWithTestBarrierAsync(string root,
        IReadOnlyDictionary<string, string> expectedFileSha256,
        IReadOnlyCollection<string> expectedDirectories,
        SecurityIdentifier containerSid, Action? afterTreeValidated, Action? afterFilePinsAcquired,
        CancellationToken token, long maximumBytes = MaximumBytes,
        Action<string, int>? afterDirectoryPinAcquired = null, Action? beforeAclApplication = null,
        Action<string>? afterFileAclApplied = null)
    {
        return AcquireCoreAsync(root, expectedFileSha256, expectedDirectories, containerSid,
            afterTreeValidated, afterFilePinsAcquired, afterDirectoryPinAcquired, beforeAclApplication,
            afterFileAclApplied, token, maximumBytes);
    }

    private static async Task<WindowsAppContainerReadOnlyTreeLease> AcquireCoreAsync(string root,
        IReadOnlyDictionary<string, string> expectedFileSha256,
        IReadOnlyCollection<string> expectedDirectories,
        SecurityIdentifier containerSid, Action? afterTreeValidated, Action? afterFilePinsAcquired,
        Action<string, int>? afterDirectoryPinAcquired, Action? beforeAclApplication,
        Action<string>? afterFileAclApplied,
        CancellationToken token, long maximumBytes)
    {
        ArgumentNullException.ThrowIfNull(expectedFileSha256);
        ArgumentNullException.ThrowIfNull(expectedDirectories);
        ArgumentNullException.ThrowIfNull(containerSid);
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Read-only AppContainer tree lease requires Windows x64.");
        if (maximumBytes is < 1 or > MaximumInstallationBytes)
            throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        root = SafeToolPaths.RequireCanonicalAbsolute(root);
        SafeToolPaths.CheckComponentsNoLinks(root, directory: true);
        if (expectedFileSha256.Count > MaximumEntries || expectedDirectories.Count > MaximumEntries)
            throw new InvalidDataException("Sealed tree entry count is outside the supported bounds.");

        Dictionary<string, byte[]> expectedHashes = new Dictionary<string, byte[]>(PathComparer);
        foreach ((string relative, string digest) in expectedFileSha256)
        {
            string normalized = NormalizeRelative(relative);
            if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit) ||
                !expectedHashes.TryAdd(normalized, Convert.FromHexString(digest)))
                throw new InvalidDataException("Invalid or duplicate expected file pin in sealed tree.");
        }
        HashSet<string> expectedDirs = new HashSet<string>(PathComparer) { "" };
        foreach (string relative in expectedDirectories)
        {
            string normalized = NormalizeRelative(relative);
            if (normalized.Length == 0) continue;
            if (!expectedDirs.Add(normalized)) throw new InvalidDataException("Duplicate expected directory in sealed tree.");
        }

        List<FileStream> fileHandles = [];
        List<SafeFileHandle> directoryHandles = [];
        try
        {
            (HashSet<string> beforeFiles, HashSet<string> beforeDirs, long totalBytes) = Enumerate(root);
            if (!expectedHashes.Keys.ToHashSet(PathComparer).SetEquals(beforeFiles) ||
                !expectedDirs.SetEquals(beforeDirs))
                throw new InvalidDataException("Input tree differs from its expected file and directory set.");
            if (totalBytes > maximumBytes) throw new InvalidDataException("Input tree exceeds the sealing size limit.");
            afterTreeValidated?.Invoke();

            // Pin directories from the root down before touching any ACL. The first
            // handle closes the rename/add-entry window for the tree; each handle is
            // later used directly for its DACL update, never by re-resolving a path.
            Dictionary<string, SafeFileHandle> directoryByPath = new Dictionary<string, SafeFileHandle>(PathComparer);
            foreach (string relative in expectedDirs.OrderBy(path => path.Count(c => c == '/'))
                         .ThenBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                token.ThrowIfCancellationRequested();
                SafeFileHandle handle = OpenDirectoryReadShare(FullPath(root, relative));
                directoryHandles.Add(handle);
                RequireHandleType(handle, "directory", expectDirectory: true);
                directoryByPath.Add(relative, handle);
                afterDirectoryPinAcquired?.Invoke(relative, directoryHandles.Count);
            }

            Dictionary<string, FileStream> fileByPath = new Dictionary<string, FileStream>(PathComparer);
            long pinnedBytes = 0;
            foreach (string relative in expectedHashes.Keys.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                token.ThrowIfCancellationRequested();
                string path = FullPath(root, relative);
                FileStream stream = OpenPinnedFile(path);
                fileHandles.Add(stream);
                RequireHandleType(stream.SafeFileHandle, "file", expectDirectory: false);
                fileByPath.Add(relative, stream);
                if (stream.Length > maximumBytes)
                    throw new InvalidDataException("Sealed file exceeds the sealing size limit.");
                pinnedBytes = checked(pinnedBytes + stream.Length);
                if (pinnedBytes > maximumBytes)
                    throw new InvalidDataException("Sealed input tree exceeds the aggregate size limit.");
                byte[] actual = await SHA256.HashDataAsync(stream, token);
                stream.Position = 0;
                if (!CryptographicOperations.FixedTimeEquals(actual, expectedHashes[relative]))
                    throw new InvalidDataException("Input changed while the AppContainer tree was being sealed.");
                if (GetHardLinkCount(stream.SafeFileHandle) != 1)
                    throw new InvalidDataException("Hard-linked files are not allowed in an AppContainer input tree.");
            }

            afterFilePinsAcquired?.Invoke();
            foreach (FileStream file in fileHandles)
                if (GetHardLinkCount(file.SafeFileHandle) != 1)
                    throw new InvalidDataException("Input file became hard-linked while the AppContainer tree was being sealed.");

            beforeAclApplication?.Invoke();

            SecurityIdentifier userSid = WindowsIdentity.GetCurrent().User ??
                throw new InvalidOperationException("Current Windows user SID is unavailable.");
            ApplyFileAcls(fileByPath, userSid, containerSid, token, afterFileAclApplied);
            ApplyDirectoryAcls(directoryByPath, userSid, containerSid, token);

            foreach (string relative in expectedHashes.Keys)
            {
                token.ThrowIfCancellationRequested();
                string path = FullPath(root, relative);
                await using FileStream currentPath = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                byte[] actual = await SHA256.HashDataAsync(currentPath, token);
                if (!CryptographicOperations.FixedTimeEquals(actual, expectedHashes[relative]))
                    throw new InvalidDataException("Input path no longer resolves to its pinned bytes after directory locking.");
            }

            (HashSet<string> afterFiles, HashSet<string> afterDirs, _) = Enumerate(root);
            if (!expectedHashes.Keys.ToHashSet(PathComparer).SetEquals(afterFiles) ||
                !expectedDirs.SetEquals(afterDirs))
                throw new InvalidDataException("Input tree entries changed while the AppContainer tree was being sealed.");

            return new WindowsAppContainerReadOnlyTreeLease(fileHandles, directoryHandles);
        }
        catch
        {
            foreach (FileStream handle in fileHandles) await handle.DisposeAsync();
            foreach (SafeFileHandle handle in directoryHandles) handle.Dispose();
            throw;
        }
    }

    private static void ApplyFileAcls(IReadOnlyDictionary<string, FileStream> files, SecurityIdentifier user,
        SecurityIdentifier container, CancellationToken token, Action<string>? afterFileAclApplied = null)
    {
        SecurityIdentifier ownerRights = new SecurityIdentifier("S-1-3-4");
        foreach ((string relative, FileStream stream) in files)
        {
            token.ThrowIfCancellationRequested();
            FileSecurity acl = new FileSecurity();
            acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            acl.AddAccessRule(new FileSystemAccessRule(container, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            acl.AddAccessRule(new FileSystemAccessRule(ownerRights, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            SetDaclByHandle(stream.SafeFileHandle, acl);
            afterFileAclApplied?.Invoke(relative);
        }
    }

    private static void ApplyDirectoryAcls(IReadOnlyDictionary<string, SafeFileHandle> directories, SecurityIdentifier user,
        SecurityIdentifier container, CancellationToken token)
    {
        SecurityIdentifier ownerRights = new SecurityIdentifier("S-1-3-4");
        InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        foreach ((string relative, SafeFileHandle handle) in directories.OrderByDescending(entry => entry.Key.Length)
                     .ThenBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            DirectorySecurity acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            acl.AddAccessRule(new FileSystemAccessRule(user,
                FileSystemRights.ReadAndExecute | FileSystemRights.DeleteSubdirectoriesAndFiles,
                inherit, PropagationFlags.None, AccessControlType.Allow));
            acl.AddAccessRule(new FileSystemAccessRule(container, FileSystemRights.ReadAndExecute,
                inherit, PropagationFlags.None, AccessControlType.Allow));
            acl.AddAccessRule(new FileSystemAccessRule(ownerRights, FileSystemRights.ReadAndExecute,
                inherit, PropagationFlags.None, AccessControlType.Allow));
            SetDaclByHandle(handle, acl);
        }
    }

    private static void SetDaclByHandle(SafeFileHandle handle, FileSystemSecurity security)
    {
        byte[] descriptorBytes = security.GetSecurityDescriptorBinaryForm();
        RawSecurityDescriptor descriptor = new RawSecurityDescriptor(descriptorBytes, 0);
        RawAcl dacl = descriptor.DiscretionaryAcl ??
            throw new InvalidDataException("Refusing to apply a null DACL to a pinned tool input.");
        byte[] aclBytes = new byte[dacl.BinaryLength];
        dacl.GetBinaryForm(aclBytes, 0);
        IntPtr aclPointer = Marshal.AllocHGlobal(aclBytes.Length);
        try
        {
            Marshal.Copy(aclBytes, 0, aclPointer, aclBytes.Length);
            uint error = Native.SetSecurityInfo(handle, 1, 0x80000004, IntPtr.Zero, IntPtr.Zero,
                aclPointer, IntPtr.Zero);
            if (error != 0) throw new Win32Exception((int)error, "Could not apply DACL to the pinned input handle.");
        }
        finally { Marshal.FreeHGlobal(aclPointer); }
    }

    private static FileStream OpenPinnedFile(string path)
    {
        SafeFileHandle handle = Native.CreateFile(path, 0x80000000 | 0x00020000 | 0x00040000, 0x00000001,
            IntPtr.Zero, 3, 0x08000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, "Could not pin a sealed input file with DACL access.");
        }
        try { return new FileStream(handle, FileAccess.Read, 65536, isAsync: false); }
        catch { handle.Dispose(); throw; }
    }

    private static (HashSet<string> Files, HashSet<string> Directories, long TotalBytes) Enumerate(string root)
    {
        HashSet<string> files = new HashSet<string>(PathComparer);
        HashSet<string> directories = new HashSet<string>(PathComparer) { "" };
        Stack<string> pending = new Stack<string>();
        pending.Push(root);
        long total = 0;
        int count = 0;
        while (pending.TryPop(out string? directory))
        {
            SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++count > MaximumEntries) throw new InvalidDataException("Sealed tree entry limit exceeded.");
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Links are not allowed in a sealed tree.");
                string relative = NormalizeRelative(Path.GetRelativePath(root, entry));
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    directories.Add(relative);
                    pending.Push(entry);
                }
                else
                {
                    total = checked(total + new FileInfo(entry).Length);
                    files.Add(relative);
                }
            }
        }
        return (files, directories, total);
    }

    private static string NormalizeRelative(string path)
    {
        string value = path.Replace('\\', '/');
        if (value.Length == 0) return "";
        if (value.StartsWith('/') || value.Contains(':') ||
            value.Split('/').Any(part => part.Length == 0 || part is "." or ".." ||
                part.EndsWith(' ') || part.EndsWith('.') || part.Contains('\0')))
            throw new InvalidDataException("Unsafe relative path in sealed tree.");
        return value;
    }

    private static string FullPath(string root, string relative) =>
        relative.Length == 0 ? root : Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static SafeFileHandle OpenDirectoryReadShare(string path)
    {
        SafeFileHandle handle = Native.CreateFile(path, 0x00000001 | 0x00000080 | 0x00020000 | 0x00040000, 0x00000001,
            IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, "Could not lock a sealed input directory.");
        }
        return handle;
    }

    private static void RequireHandleType(SafeFileHandle handle, string description, bool expectDirectory)
    {
        if (!Native.GetFileInformationByHandle(handle, out Native.ByHandleFileInformation info))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not inspect the pinned input " + description + " attributes.");
        FileAttributes attributes = (FileAttributes)info.FileAttributes;
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Reparse-point " + description + " is not allowed in a sealed tree.");
        bool isDirectory = (attributes & FileAttributes.Directory) != 0;
        if (isDirectory != expectDirectory)
            throw new InvalidDataException("Pinned input " + description + " handle has the wrong filesystem object type.");
    }

    private static uint GetHardLinkCount(SafeFileHandle handle)
    {
        if (!Native.GetFileInformationByHandle(handle, out Native.ByHandleFileInformation info))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not inspect the pinned input file identity.");
        return info.NumberOfLinks;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (FileStream file in _files) await file.DisposeAsync();
        foreach (SafeFileHandle directory in _directories) directory.Dispose();
    }

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct ByHandleFileInformation
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
        internal static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetFileInformationByHandle(SafeFileHandle handle,
            out ByHandleFileInformation information);

        [DllImport("advapi32.dll", SetLastError = false)]
        internal static extern uint SetSecurityInfo(SafeFileHandle handle, int objectType, uint securityInfo,
            IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);
    }
}
