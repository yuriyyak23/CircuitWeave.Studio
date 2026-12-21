using System.Security.Cryptography;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Holds every staged runtime file read-only from final pin verification through guest exit.</summary>
internal sealed class PinnedRuntimeLease : IAsyncDisposable
{
    private readonly List<FileStream> _streams;
    private readonly List<SafeFileHandle> _directories;

    private PinnedRuntimeLease(List<FileStream> streams, List<SafeFileHandle> directories)
    { _streams = streams; _directories = directories; }

    public static async Task<PinnedRuntimeLease> OpenAsync(string stagingRoot, string runtimeRoot,
        IReadOnlyDictionary<string, string> pins, CancellationToken cancellationToken,
        Action<string>? afterPathCheckForTest = null)
    {
        List<FileStream> streams = new(pins.Count);
        List<SafeFileHandle> directories = new();
        try
        {
            OpenDirectoryLease(stagingRoot, allowChildMutation: true, directories, afterPathCheckForTest);
            string canonicalRuntimeRoot = SafeToolPaths.RequireCanonicalAbsolute(runtimeRoot);
            string canonicalStageRoot = SafeToolPaths.RequireCanonicalAbsolute(stagingRoot);
            if (!SafeToolPaths.IsWithin(canonicalStageRoot, canonicalRuntimeRoot))
                throw new IOException("Pinned runtime must be inside its private staging root.");
            string relativeRuntime = Path.GetRelativePath(canonicalStageRoot, canonicalRuntimeRoot);
            string current = canonicalStageRoot;
            foreach (string segment in relativeRuntime.Split(Path.DirectorySeparatorChar,
                         StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, segment);
                OpenDirectoryLease(current, allowChildMutation: false, directories, afterPathCheckForTest);
            }

            HashSet<string> openedDirectories = new(StringComparer.OrdinalIgnoreCase)
            { canonicalRuntimeRoot };
            foreach ((string relative, string expectedDigest) in pins.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string path = Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                string parent = Path.GetDirectoryName(path) ?? throw new IOException("Runtime file has no parent.");
                Stack<string> missingParents = new();
                for (string directory = parent; !openedDirectories.Contains(directory);
                     directory = Path.GetDirectoryName(directory) ?? throw new IOException("Invalid runtime parent."))
                    missingParents.Push(directory);
                while (missingParents.TryPop(out string? directory))
                {
                    OpenDirectoryLease(directory, allowChildMutation: false, directories, afterPathCheckForTest);
                    openedDirectories.Add(directory);
                }
                SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
                afterPathCheckForTest?.Invoke(path);
                SafeFileHandle handle = OpenNoFollow(path, directory: false, allowChildMutation: false);
                FileStream stream = new(handle, FileAccess.Read, 64 * 1024, isAsync: true);
                streams.Add(stream);
                string digest = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)
                    .ConfigureAwait(false));
                if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(digest),
                        Convert.FromHexString(expectedDigest)))
                    throw new InvalidDataException("STALE: staged runtime changed before its read-only execution lease.");
            }
            return new PinnedRuntimeLease(streams, directories);
        }
        catch
        {
            foreach (FileStream stream in streams) await stream.DisposeAsync().ConfigureAwait(false);
            foreach (SafeFileHandle directory in directories) directory.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Exception? failure = null;
        foreach (FileStream stream in _streams)
        {
            try { await stream.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { failure ??= ex; }
        }
        _streams.Clear();
        foreach (SafeFileHandle directory in _directories) directory.Dispose();
        _directories.Clear();
        if (failure is not null)
            throw new ToolCleanupUnconfirmedException("Pinned runtime handles could not be released.", failure);
    }

    private static void OpenDirectoryLease(string path, bool allowChildMutation, List<SafeFileHandle> leases,
        Action<string>? afterPathCheckForTest)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: true);
        afterPathCheckForTest?.Invoke(path);
        SafeFileHandle handle = OpenNoFollow(path, directory: true, allowChildMutation);
        leases.Add(handle);
    }

    internal static SafeFileHandle HoldStageRoot(string path) =>
        OpenNoFollow(path, directory: true, allowChildMutation: true);

    // Keep the original directory object alive across a same-volume rename.
    // This handle is only a witness. It never grants cleanup ownership.
    internal static SafeFileHandle ObserveCatalogMove(string staging) =>
        OpenNoFollow(staging, directory: true, allowChildMutation: true, shareDelete: true);

    internal static void RequireCatalogDestination(SafeFileHandle witness, SafeFileHandle installed)
    {
        // A path may be reused after a rename. Compare both live handles while
        // the destination is protected against another rename or deletion.
        static FileIdInfo Identity(SafeFileHandle directory)
        {
            const int fileIdInfoClass = 18;
            if (!GetFileInformationByHandleEx(directory, fileIdInfoClass, out FileIdInfo id,
                    (uint)Marshal.SizeOf<FileIdInfo>()))
                throw new IOException("Cannot verify RAM package directory identity.",
                    new Win32Exception(Marshal.GetLastWin32Error()));
            if (id.Low == 0 && id.High == 0)
                throw new InvalidDataException("RAM package directory identity unavailable.");
            return id;
        }

        FileIdInfo source = Identity(witness);
        FileIdInfo target = Identity(installed);
        if (source.Volume != target.Volume || source.Low != target.Low || source.High != target.High ||
            !SafeToolPaths.Equal(GetResolvedPath(witness), GetResolvedPath(installed)))
            throw new InvalidDataException("The original RAM package directory is not at the destination.");
    }

    private static SafeFileHandle OpenNoFollow(string path, bool directory, bool allowChildMutation,
        bool shareDelete = false)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Pinned runtime no-follow handles require Windows.");
        uint share = allowChildMutation ? FileShareRead | FileShareWrite : FileShareRead;
        if (shareDelete) share |= (uint)FileShare.Delete;
        uint flags = OpenReparsePoint | (directory ? BackupSemantics : SequentialScan | Overlapped);
        SafeFileHandle handle = CreateFileW(ToExtendedPath(path), directory ? FileReadAttributes : GenericRead, share,
            IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new IOException("Could not acquire a no-follow runtime lease for '" + path + "'.",
                new Win32Exception(error));
        }
        if (!GetFileInformationByHandleEx(handle, FileAttributeTagInfoClass,
                out FileAttributeTagInfo info, (uint)Marshal.SizeOf<FileAttributeTagInfo>()))
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new IOException("Could not verify the opened runtime handle.", new Win32Exception(error));
        }
        bool isDirectory = (info.FileAttributes & AttributeDirectory) != 0;
        bool isReparse = (info.FileAttributes & AttributeReparsePoint) != 0;
        if (isReparse || isDirectory != directory)
        {
            handle.Dispose();
            throw new IOException("Runtime reparse point or unexpected file type rejected.");
        }
        try
        {
            string resolvedPath = GetResolvedPath(handle);
            string expectedPath = SafeToolPaths.RequireCanonicalAbsolute(path);
            if (SafeToolPaths.Equal(expectedPath, resolvedPath)) return handle;
            throw new IOException("Runtime handle resolved through a filesystem alias.");
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static string ToExtendedPath(string path)
    {
        string canonical = SafeToolPaths.RequireCanonicalAbsolute(path);
        if (canonical.StartsWith("\\\\?\\", StringComparison.Ordinal)) return canonical;
        if (canonical.StartsWith("\\\\", StringComparison.Ordinal))
            return "\\\\?\\UNC\\" + canonical[2..];
        return "\\\\?\\" + canonical;
    }

    private static string GetResolvedPath(SafeFileHandle handle)
    {
        StringBuilder buffer = new(32768);
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        if (length == 0 || length >= buffer.Capacity)
        {
            int error = Marshal.GetLastWin32Error();
            throw new IOException("Could not resolve the opened runtime handle path.", new Win32Exception(error));
        }
        string path = buffer.ToString();
        if (!path.StartsWith("\\\\?\\", StringComparison.Ordinal))
            throw new IOException("Runtime handle returned a noncanonical device path.");
        path = path[4..];
        return SafeToolPaths.RequireCanonicalAbsolute(path);
    }

    private const uint GenericRead = 0x80000000;
    private const uint FileReadAttributes = 0x00000080;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;
    private const uint SequentialScan = 0x08000000;
    private const uint Overlapped = 0x40000000;
    private const uint AttributeDirectory = 0x00000010;
    private const uint AttributeReparsePoint = 0x00000400;
    private const int FileAttributeTagInfoClass = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileAttributeTagInfo { public uint FileAttributes; public uint ReparseTag; }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInfo { public ulong Volume; public ulong Low; public ulong High; }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int informationClass,
        out FileIdInfo information, uint bufferSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int informationClass,
        out FileAttributeTagInfo information, uint bufferSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true,
        EntryPoint = "GetFinalPathNameByHandleW")]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path,
        uint pathLength, uint flags);
}
