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
/// Opt-in hardened artifact read. Only Linux x64 with openat2 is supported.
/// Hard-linked and unlinked files are refused; returned bytes are defensively copied.
/// Windows, macOS, unsupported architectures and kernels fail closed; callers must
/// not silently fall back to ResolveExistingPath + File.Open for untrusted workspaces.
/// </summary>
public sealed class StudioSecureArtifactReader
{
    public const long HardMaximumBytes = 32L * 1024 * 1024;

    public async Task<StudioVerifiedArtifact> ReadVerifiedAsync(
        string projectDirectory,
        StudioArtifactReference artifact,
        long maxBytes = HardMaximumBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        cancellationToken.ThrowIfCancellationRequested();

        if (maxBytes is <= 0 or > HardMaximumBytes)
            throw new ArgumentOutOfRangeException(nameof(maxBytes));
        string[] segments = ArtifactPathPolicy.ParseRelativePath(artifact.RelativePath);
        if (string.IsNullOrEmpty(artifact.Sha256) || artifact.Sha256.Length != 64 ||
            !artifact.Sha256.All(Uri.IsHexDigit) ||
            artifact.ByteLength is < 0 ||
            (segments[0] == "snapshots" && artifact.ByteLength is null))
            throw new InvalidDataException(
                "Secure read requires a SHA-256; snapshots additionally require declared byte length.");

        if (!OperatingSystem.IsLinux() ||
            RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException(
                "Secure handle-open requires Linux x64 openat2; legacy path resolution is not race-safe.");

        string root = ArtifactPathPolicy.GetWorkspaceRoot(projectDirectory);
        using SafeFileHandle rootHandle = LinuxOpenAt2.OpenWorkspaceDirectory(root);
        using SafeFileHandle fileHandle = LinuxOpenAt2.OpenRegularFile(rootHandle, string.Join('/', segments));
        int fd = fileHandle.DangerousGetHandle().ToInt32();
        long initial = LinuxOpenAt2.GetFileSize(fd);
        if (initial > maxBytes || initial > int.MaxValue)
            throw new InvalidDataException("Artifact exceeds configured byte budget.");
        if (artifact.ByteLength.HasValue && artifact.ByteLength.Value != initial)
            throw new InvalidDataException("Artifact byte length differs from manifest.");

        await using FileStream stream = new FileStream(fileHandle, FileAccess.Read, 81920, isAsync: true);
        byte[] bytes = new byte[(int)initial];
        await stream.ReadExactlyAsync(bytes.AsMemory(), cancellationToken).ConfigureAwait(false);

        // Do not accept growth, truncation, or a changed file size after opening.
        byte[] extra = new byte[1];
        if (await stream.ReadAsync(extra.AsMemory(), cancellationToken).ConfigureAwait(false) != 0 ||
            LinuxOpenAt2.GetFileSize(fd) != initial)
            throw new InvalidDataException("Artifact changed size during handle-based read.");

        byte[] digest = SHA256.HashData(bytes);
        if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(artifact.Sha256)))
            throw new InvalidDataException("Artifact SHA-256 mismatch.");
        return new StudioVerifiedArtifact(bytes, Convert.ToHexString(digest).ToLowerInvariant());
    }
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
