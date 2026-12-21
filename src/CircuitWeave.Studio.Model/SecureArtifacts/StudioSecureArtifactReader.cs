using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Model.SecureArtifacts;

/// <summary>
/// A bounded copy of bytes read from one verified OS handle. SHA-256 proves byte
/// integrity against the supplied manifest, NOT RTL equivalence or provenance.
/// No project metadata, scripts, assemblies or providers are ever executed.
/// </summary>
public sealed class StudioVerifiedArtifact
{
    private readonly byte[] _verifiedBytes;

    internal StudioVerifiedArtifact(byte[] bytes, string sha256)
    {
        _verifiedBytes = bytes;
        Sha256 = sha256;
    }

    /// <summary>
    /// Returns a fresh, bounded defensive copy on each access. A ReadOnlyMemory
    /// backed by a shared byte[] is NOT immutable: MemoryMarshal.TryGetArray can
    /// expose the array. A caller may modify its own copy but cannot corrupt this
    /// object's separately retained, SHA-checked bytes.
    /// </summary>
    public ReadOnlyMemory<byte> Content => new((byte[])_verifiedBytes.Clone());
    public long ByteLength => _verifiedBytes.LongLength;
    public string Sha256 { get; }
}

/// <summary>
/// Opt-in hardened artifact read. Linux x64 uses openat2; Windows x64 uses
/// handle-relative NtCreateFile with no-reparse opens. Other platforms fail closed.
/// Hard-linked and unlinked files are refused; returned bytes are defensively copied.
/// </summary>
public sealed class StudioSecureArtifactReader
{
    public const long HardMaximumBytes = 32L * 1024 * 1024;
    private readonly Action<string>? _afterWindowsDirectoryOpen;
    private readonly Action<string>? _afterArtifactHandleOpen;

    public StudioSecureArtifactReader() { }

    // Deterministic filesystem-race seam for the owned security smoke only.
    // Production callers use the parameterless constructor and cannot inject callbacks.
    internal StudioSecureArtifactReader(Action<string> afterWindowsDirectoryOpen) =>
        _afterWindowsDirectoryOpen = afterWindowsDirectoryOpen ?? throw new ArgumentNullException(nameof(afterWindowsDirectoryOpen));

    // Test-only mutation seam, called after the OS handle is opened and sized but
    // before any bytes are read. It cannot substitute the opened file identity.
    internal StudioSecureArtifactReader(Action<string> afterWindowsDirectoryOpen,
        Action<string> afterArtifactHandleOpen)
    {
        _afterWindowsDirectoryOpen = afterWindowsDirectoryOpen ?? throw new ArgumentNullException(nameof(afterWindowsDirectoryOpen));
        _afterArtifactHandleOpen = afterArtifactHandleOpen ?? throw new ArgumentNullException(nameof(afterArtifactHandleOpen));
    }

    public async Task<StudioVerifiedArtifact> ReadVerifiedAsync(
        string projectDirectory,
        StudioArtifactReference artifact,
        long maxBytes = HardMaximumBytes,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using StudioSecureFileTree tree = StudioSecureFileTree.Open(projectDirectory);
        return await ReadFromTreeAsync(tree, artifact, maxBytes, cancellationToken).ConfigureAwait(false);
    }

    public async Task<StudioVerifiedArtifact> ReadFromTreeAsync(
        StudioSecureFileTree tree, StudioArtifactReference artifact, long maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(artifact);
        cancellationToken.ThrowIfCancellationRequested();

        if (maxBytes is < 0 or > HardMaximumBytes)
            throw new ArgumentOutOfRangeException(nameof(maxBytes));
        string[] segments = ArtifactPathPolicy.ParseRelativePath(artifact.RelativePath);
        if (string.IsNullOrEmpty(artifact.Sha256) || artifact.Sha256.Length != 64 ||
            !artifact.Sha256.All(Uri.IsHexDigit) ||
            artifact.ByteLength is < 0 ||
            (segments[0] == "snapshots" && artifact.ByteLength is null))
            throw new InvalidDataException(
                "Secure read requires a SHA-256; snapshots additionally require declared byte length.");

        SafeFileHandle fileHandle = tree.OpenHandle(artifact.RelativePath, _afterWindowsDirectoryOpen);
        using (fileHandle)
        {
        int fd = OperatingSystem.IsLinux() ? fileHandle.DangerousGetHandle().ToInt32() : -1;
        long initial = OperatingSystem.IsLinux()
            ? LinuxOpenAt2.GetFileSize(fd)
            : WindowsNoFollowArtifactReader.GetFileSize(fileHandle);
        if (initial > maxBytes || initial > int.MaxValue)
            throw new InvalidDataException("Artifact exceeds configured byte budget.");
        if (artifact.ByteLength.HasValue && artifact.ByteLength.Value != initial)
            throw new InvalidDataException("Artifact byte length differs from manifest.");

        await using FileStream stream = new FileStream(fileHandle, FileAccess.Read, 81920,
            isAsync: OperatingSystem.IsLinux());
        _afterArtifactHandleOpen?.Invoke(artifact.RelativePath);
        byte[] bytes = new byte[(int)initial];
        try
        {
            await stream.ReadExactlyAsync(bytes.AsMemory(), cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("Artifact changed size during handle-based read.", ex);
        }

        // Do not accept growth, truncation, or a changed file size after opening.
        byte[] extra = new byte[1];
        if (await stream.ReadAsync(extra.AsMemory(), cancellationToken).ConfigureAwait(false) != 0 ||
            (OperatingSystem.IsLinux()
                ? LinuxOpenAt2.GetFileSize(fd)
                : WindowsNoFollowArtifactReader.GetFileSize(fileHandle)) != initial)
            throw new InvalidDataException("Artifact changed size during handle-based read.");

        byte[] digest = SHA256.HashData(bytes);
        if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(artifact.Sha256)))
            throw new InvalidDataException("Artifact SHA-256 mismatch.");
        return new StudioVerifiedArtifact(bytes, Convert.ToHexString(digest).ToLowerInvariant());
        }
    }
}

/// <summary>Digest of one regular file opened relative to a pinned directory handle.</summary>
public sealed record StudioSecureFileHash(string RelativePath, long ByteLength, string Sha256);

/// <summary>
/// Opens a directory tree once and hashes bounded regular files relative to that
/// pinned directory handle. No path-based file open or reparse traversal is used.
/// </summary>
public sealed class StudioSecureFileTree : IDisposable
{
    public const long HardMaximumFileBytes = 64L * 1024 * 1024;
    private readonly SafeFileHandle _directory;
    private readonly Action<string>? _afterWindowsDirectoryOpen;

    private StudioSecureFileTree(SafeFileHandle directory,
        Action<string>? afterWindowsDirectoryOpen = null)
    {
        _directory = directory;
        _afterWindowsDirectoryOpen = afterWindowsDirectoryOpen;
    }

    public static StudioSecureFileTree Open(string directoryPath)
    {
        string root = ArtifactPathPolicy.GetWorkspaceRoot(directoryPath);
        SafeFileHandle directory;
        if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64)
            directory = LinuxOpenAt2.OpenWorkspaceDirectory(root);
        else if (OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64)
            directory = WindowsNoFollowArtifactReader.OpenDirectory(root);
        else
            throw new PlatformNotSupportedException(
                "Secure directory snapshots require Linux x64 openat2 or Windows x64 handle-relative no-follow opens.");
        return new StudioSecureFileTree(directory);
    }

    // Deterministic race seam for WorkspaceSecurity.Smoke only.
    internal static StudioSecureFileTree OpenForRaceTest(string directoryPath,
        Action<string> afterWindowsDirectoryOpen)
    {
        string root = ArtifactPathPolicy.GetWorkspaceRoot(directoryPath);
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The injected race seam is Windows x64 only.");
        return new StudioSecureFileTree(
            WindowsNoFollowArtifactReader.OpenDirectory(root),
            afterWindowsDirectoryOpen ?? throw new ArgumentNullException(nameof(afterWindowsDirectoryOpen)));
    }

    internal SafeFileHandle OpenHandle(string relativePath, Action<string>? afterDirectoryOpen = null)
    {
        string[] segments = ArtifactPathPolicy.ParseRelativePath(relativePath);
        bool addedReference = false;
        SafeFileHandle fileHandle;
        try
        {
            _directory.DangerousAddRef(ref addedReference);
            if (_directory.IsInvalid || _directory.IsClosed)
                throw new ObjectDisposedException(nameof(StudioSecureFileTree));
            fileHandle = OperatingSystem.IsWindows()
                ? WindowsNoFollowArtifactReader.OpenRegularFile(_directory, segments,
                    afterDirectoryOpen ?? _afterWindowsDirectoryOpen)
                : LinuxOpenAt2.OpenRegularFile(_directory, string.Join('/', segments));
        }
        finally
        {
            if (addedReference) _directory.DangerousRelease();
        }

        return fileHandle;
    }

    /// <summary>Only the file location and type are checked. The caller must bound and validate the content.</summary>
    public FileStream OpenRegularRead(string relativePath)
    {
        SafeFileHandle handle = OpenHandle(relativePath);
        try { return new FileStream(handle, FileAccess.Read, 64 * 1024, isAsync: OperatingSystem.IsLinux()); }
        catch { handle.Dispose(); throw; }
    }

    public StudioSecureFileHash HashRegularFile(string relativePath, long maximumBytes,
        CancellationToken cancellationToken = default)
    {
        if (maximumBytes is < 0 or > HardMaximumFileBytes)
            throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        cancellationToken.ThrowIfCancellationRequested();
        SafeFileHandle fileHandle = OpenHandle(relativePath);
        using (fileHandle)
        {
            long initialSize = OperatingSystem.IsWindows()
                ? WindowsNoFollowArtifactReader.GetFileSize(fileHandle)
                : LinuxOpenAt2.GetFileSize(fileHandle.DangerousGetHandle().ToInt32());
            if (initialSize > maximumBytes)
                throw new InvalidDataException("Secure tree file exceeds its byte limit.");

            using FileStream stream = new(fileHandle, FileAccess.Read, 64 * 1024, isAsync: false);
            using IncrementalHash digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[64 * 1024];
            long total = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int read = stream.Read(buffer, 0, buffer.Length);
                if (read == 0) break;
                total = checked(total + read);
                if (total > maximumBytes)
                    throw new InvalidDataException("Secure tree file grew beyond its byte limit.");
                digest.AppendData(buffer, 0, read);
            }

            long finalSize = OperatingSystem.IsWindows()
                ? WindowsNoFollowArtifactReader.GetFileSize(fileHandle)
                : LinuxOpenAt2.GetFileSize(fileHandle.DangerousGetHandle().ToInt32());
            if (total != initialSize || finalSize != initialSize)
                throw new InvalidDataException("Secure tree file size changed during hashing.");
            return new(relativePath, total,
                Convert.ToHexString(digest.GetHashAndReset()).ToLowerInvariant());
        }
    }

    public void Dispose() => _directory.Dispose();
}

/// <summary>
/// Windows x64 local-volume reader. Pins each ancestor directory handle and opens
/// each next component relative to it with OBJ_DONT_REPARSE and FILE_OPEN_REPARSE_POINT.
/// Files are opened with read sharing only, and hard links are refused. This is a
/// data admission primitive, not an isolation boundary against hostile filesystem
/// owners, kernel drivers, or pre-existing writable handles.
/// </summary>
internal static class WindowsNoFollowArtifactReader
{
    private const uint ReadData = 0x0001, ReadAttributes = 0x0080, Traverse = 0x0020;
    private const uint Synchronize = 0x00100000, ShareRead = 1, ShareWrite = 2, ShareDelete = 4;
    private const uint OpenExisting = 3, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const uint FileDirectoryFile = 1, FileSynchronousIoNonAlert = 0x20;
    private const uint FileOpen = 1, ObjCaseInsensitive = 0x40, ObjDontReparse = 0x1000;
    private const uint FileAttributeDirectory = 0x10, FileAttributeReparsePoint = 0x400;
    private const int FileAttributeTagInfoClass = 9, FileStandardInfoClass = 1;

    internal static SafeFileHandle OpenRegularFile(string rootPath, string[] segments,
        Action<string>? afterDirectoryOpen = null)
    {
        using SafeFileHandle root = OpenDirectory(rootPath);
        return OpenRegularFile(root, segments, afterDirectoryOpen);
    }

    internal static SafeFileHandle OpenDirectory(string rootPath)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Windows secure reader requires x64 Windows.");
        string volume = Path.GetPathRoot(rootPath) ?? throw new IOException("Local volume root required.");
        if (volume.StartsWith("\\\\", StringComparison.Ordinal) || GetDriveType(volume) is not (2 or 3))
            throw new IOException("Network workspaces are not supported by secure artifact reads.");
        using SafeFileHandle volumeHandle = CreateFile(volume, ReadAttributes | Traverse | Synchronize,
            ShareRead | ShareWrite, IntPtr.Zero, OpenExisting,
            BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        EnsureDirectory(volumeHandle);
        SafeFileHandle? current = null;
        try
        {
            foreach (string component in rootPath[volume.Length..]
                         .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                SafeFileHandle child = OpenRelative(current ?? volumeHandle, component, directory: true);
                EnsureDirectory(child);
                current?.Dispose();
                current = child;
            }
            if (current is null)
                throw new IOException("A non-volume root directory is required.");
            SafeFileHandle result = current;
            current = null;
            return result;
        }
        finally { current?.Dispose(); }
    }

    internal static SafeFileHandle OpenRegularFile(SafeFileHandle rootDirectory,
        string[] segments, Action<string>? afterDirectoryOpen = null)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Windows secure reader requires x64 Windows.");
        if (segments.Length == 0)
            throw new IOException("A relative file path is required.");
        List<SafeFileHandle> ownedDirectories = new List<SafeFileHandle>();
        try
        {
            SafeFileHandle parent = rootDirectory;
            foreach (string component in segments[..^1])
            {
                SafeFileHandle child = OpenRelative(parent, component, directory: true);
                ownedDirectories.Add(child);
                EnsureDirectory(child);
                parent = child;
                afterDirectoryOpen?.Invoke(component);
            }
            SafeFileHandle file = OpenRelative(parent, segments[^1], directory: false);
            try { EnsureRegularFile(file); return file; }
            catch { file.Dispose(); throw; }
        }
        finally { foreach (SafeFileHandle handle in ownedDirectories) handle.Dispose(); }
    }

    internal static long GetFileSize(SafeFileHandle handle)
    {
        if (!GetFileStandardInformationByHandleEx(handle, FileStandardInfoClass, out FileStandardInfo info,
                (uint)Marshal.SizeOf<FileStandardInfo>()))
            throw new IOException("Unable to inspect artifact handle.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
        if (info.Directory || info.DeletePending || info.EndOfFile < 0 || info.NumberOfLinks != 1)
            throw new InvalidDataException("Artifact must be a linked, single-link regular file.");
        return info.EndOfFile;
    }

    private static SafeFileHandle OpenRelative(SafeFileHandle parent, string name, bool directory)
    {
        if (name.Length == 0 || name.IndexOfAny(['\\', '/', ':']) >= 0)
            throw new IOException("Invalid path component.");
        IntPtr nameBuffer = Marshal.StringToHGlobalUni(name);
        IntPtr unicodeBuffer = IntPtr.Zero, attributesBuffer = IntPtr.Zero;
        try
        {
            UnicodeString unicode = new UnicodeString { Length = checked((ushort)(name.Length * 2)),
                MaximumLength = checked((ushort)(name.Length * 2)), Buffer = nameBuffer };
            unicodeBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
            Marshal.StructureToPtr(unicode, unicodeBuffer, false);
            ObjectAttributes attributes = new ObjectAttributes { Length = Marshal.SizeOf<ObjectAttributes>(),
                RootDirectory = parent.DangerousGetHandle(), ObjectName = unicodeBuffer,
                Attributes = ObjCaseInsensitive | ObjDontReparse };
            attributesBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<ObjectAttributes>());
            Marshal.StructureToPtr(attributes, attributesBuffer, false);
            int status = NtCreateFile(out IntPtr raw, ReadAttributes | Synchronize | (directory ? Traverse : ReadData),
                attributesBuffer, out _, IntPtr.Zero, directory ? FileAttributeDirectory : 0,
                directory ? ShareRead | ShareWrite : ShareRead, FileOpen,
                OpenReparsePoint | FileSynchronousIoNonAlert | (directory ? FileDirectoryFile : 0), IntPtr.Zero, 0);
            if (status < 0)
                throw new IOException("Handle-relative no-follow artifact open failed.",
                    new System.ComponentModel.Win32Exception(unchecked((int)RtlNtStatusToDosError(status))));
            return new SafeFileHandle(raw, ownsHandle: true);
        }
        finally
        {
            if (attributesBuffer != IntPtr.Zero) Marshal.FreeHGlobal(attributesBuffer);
            if (unicodeBuffer != IntPtr.Zero) Marshal.FreeHGlobal(unicodeBuffer);
            Marshal.FreeHGlobal(nameBuffer);
        }
    }

    private static void EnsureDirectory(SafeFileHandle handle)
    {
        FileAttributeTagInfo tag = QueryTag(handle);
        if ((tag.FileAttributes & FileAttributeReparsePoint) != 0 ||
            (tag.FileAttributes & FileAttributeDirectory) == 0)
            throw new IOException("Reparse points and non-directory workspace components are rejected.");
    }
    private static void EnsureRegularFile(SafeFileHandle handle)
    {
        FileAttributeTagInfo tag = QueryTag(handle);
        if ((tag.FileAttributes & (FileAttributeReparsePoint | FileAttributeDirectory)) != 0)
            throw new InvalidDataException("Reparse points and directories are not artifacts.");
        _ = GetFileSize(handle);
    }
    private static FileAttributeTagInfo QueryTag(SafeFileHandle handle)
    {
        if (!GetFileAttributeTagInformationByHandleEx(handle, FileAttributeTagInfoClass, out FileAttributeTagInfo info,
                (uint)Marshal.SizeOf<FileAttributeTagInfo>()))
            throw new IOException("Unable to inspect opened artifact path.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
        return info;
    }

    [StructLayout(LayoutKind.Sequential)] private struct UnicodeString { public ushort Length, MaximumLength; public IntPtr Buffer; }
    [StructLayout(LayoutKind.Sequential)] private struct ObjectAttributes { public int Length; public IntPtr RootDirectory, ObjectName; public uint Attributes; public IntPtr SecurityDescriptor, SecurityQualityOfService; }
    [StructLayout(LayoutKind.Sequential)] private struct IoStatusBlock { public IntPtr Status, Information; }
    [StructLayout(LayoutKind.Sequential)] private struct FileAttributeTagInfo { public uint FileAttributes, ReparseTag; }
    [StructLayout(LayoutKind.Sequential)] private struct FileStandardInfo { public long AllocationSize, EndOfFile; public uint NumberOfLinks; [MarshalAs(UnmanagedType.U1)] public bool DeletePending, Directory; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetDriveTypeW")]
    private static extern uint GetDriveType(string rootPath);
    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetFileInformationByHandleEx")]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetFileAttributeTagInformationByHandleEx(SafeFileHandle handle, int infoClass, out FileAttributeTagInfo info, uint size);
    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetFileInformationByHandleEx")]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetFileStandardInformationByHandleEx(SafeFileHandle handle, int infoClass, out FileStandardInfo info, uint size);
    [DllImport("ntdll.dll")] private static extern int NtCreateFile(out IntPtr handle, uint access, IntPtr objectAttributes, out IoStatusBlock ioStatus, IntPtr allocationSize, uint fileAttributes, uint shareAccess, uint createDisposition, uint createOptions, IntPtr eaBuffer, uint eaLength);
    [DllImport("ntdll.dll")] private static extern uint RtlNtStatusToDosError(int status);
}

/// <summary>
/// Linux x86_64 only: open each workspace ancestor with O_NOFOLLOW and open the
/// descendant relative to the pinned directory fd with openat2 RESOLVE_BENEATH,
/// NO_SYMLINKS, NO_MAGICLINKS and NO_XDEV. Bind mounts below root are forbidden.
/// ENOSYS/unsupported kernels are errors, never a path-based fallback.
/// </summary>
internal static class LinuxOpenAt2
{
    private const int O_RDONLY = 0;
    private const int O_NONBLOCK = 0x800;
    private const int O_DIRECTORY = 0x10000;
    private const int O_NOFOLLOW = 0x20000;
    private const int O_CLOEXEC = 0x80000;
    private const long SYS_OPENAT2_X64 = 437;
    private const ulong RESOLVE_NO_XDEV = 0x01;
    private const ulong RESOLVE_NO_MAGICLINKS = 0x02;
    private const ulong RESOLVE_NO_SYMLINKS = 0x04;
    private const ulong RESOLVE_BENEATH = 0x08;
    private const uint S_IFMT = 0xF000;
    private const uint S_IFREG = 0x8000;

    [StructLayout(LayoutKind.Sequential)]
    private struct OpenHow
    {
        public ulong Flags;
        public ulong Mode;
        public ulong Resolve;
    }

    // glibc Linux x86_64 stat ABI. Never call this layout on other architectures.
    [StructLayout(LayoutKind.Sequential)]
    private struct LinuxStat
    {
        public ulong Device, Inode, Links;
        public uint Mode, UserId, GroupId;
        public int Pad;
        public ulong Rdev;
        public long Size, BlockSize, Blocks;
        public long AccessSeconds, AccessNanoseconds;
        public long ModifySeconds, ModifyNanoseconds;
        public long ChangeSeconds, ChangeNanoseconds;
        public long Reserved1, Reserved2, Reserved3;
    }

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "openat", SetLastError = true)]
    private static extern int OpenAt(int dirfd,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "syscall", SetLastError = true)]
    private static extern long OpenAt2Syscall(long syscallNumber, int dirfd,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path, ref OpenHow how, nuint size);

    [DllImport("libc", EntryPoint = "fstat", SetLastError = true)]
    private static extern int FStat(int fd, out LinuxStat stat);

    internal static SafeFileHandle OpenWorkspaceDirectory(string root)
    {
        int flags = O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC;
        int fd = Open("/", flags);
        if (fd < 0) throw Refused("open workspace filesystem root");

        SafeFileHandle current = new SafeFileHandle((IntPtr)fd, ownsHandle: true);
        try
        {
            foreach (string segment in root.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                int nextFd = OpenAt(current.DangerousGetHandle().ToInt32(), segment, flags);
                if (nextFd < 0) throw Refused("open workspace ancestor");
                SafeFileHandle next = new SafeFileHandle((IntPtr)nextFd, ownsHandle: true);
                current.Dispose();
                current = next;
            }
            return current;
        }
        catch
        {
            current.Dispose();
            throw;
        }
    }

    internal static SafeFileHandle OpenRegularFile(SafeFileHandle directory, string relativePath)
    {
        OpenHow how = new OpenHow
        {
            Flags = O_RDONLY | O_NONBLOCK | O_NOFOLLOW | O_CLOEXEC,
            Resolve = RESOLVE_BENEATH | RESOLVE_NO_SYMLINKS |
                      RESOLVE_NO_MAGICLINKS | RESOLVE_NO_XDEV
        };
        long fd = OpenAt2Syscall(SYS_OPENAT2_X64,
            directory.DangerousGetHandle().ToInt32(), relativePath, ref how,
            (nuint)Marshal.SizeOf<OpenHow>());
        if (fd < 0) throw Refused("open artifact without links/mount traversal");

        SafeFileHandle result = new SafeFileHandle((IntPtr)fd, ownsHandle: true);
        try
        {
            _ = GetFileSize(fd);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    internal static long GetFileSize(long fd)
    {
        if (FStat(checked((int)fd), out LinuxStat stat) != 0)
            throw Refused("inspect opened artifact");
        if ((stat.Mode & S_IFMT) != S_IFREG || stat.Size < 0)
            throw new InvalidDataException("Only regular artifact files are supported.");
        // openat2 prevents symlink and mount redirects, but not hard links:
        // the same inode could have a second directory entry outside the
        // selected workspace. Refuse both hard-linked and already-unlinked
        // inodes; require a single currently linked regular file.
        // This is a conservative link policy, not an inode-lifetime guarantee
        // against concurrent rename/unlink by a hostile filesystem writer.
        if (stat.Links != 1)
            throw new InvalidDataException(
                "Hard-linked or unlinked artifacts are forbidden in secure workspace reads.");
        return stat.Size;
    }

    private static IOException Refused(string operation) =>
        new(operation + " refused (errno " + Marshal.GetLastPInvokeError() +
            "). No unsafe path-based fallback is permitted.");
}
