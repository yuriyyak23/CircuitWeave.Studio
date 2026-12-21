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
        Action<string>? afterPathCheckForTest = null,
        Func<string, long?>? expectedLength = null)
    {
        // The largest supported closure is the generator route (8 GiB).
        const int maximumFiles = 32_768;
        const long maximumFileBytes = 512L * 1024 * 1024;
        const long maximumTotalBytes = 8L * 1024 * 1024 * 1024;
        cancellationToken.ThrowIfCancellationRequested();
        if (pins.Count is < 1 or > maximumFiles)
            throw new InvalidDataException("Staged runtime file inventory exceeds its limit.");
        List<FileStream> streams = new(pins.Count);
        List<SafeFileHandle> directories = new();
        var lease = new PinnedRuntimeLease(streams, directories);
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
            long totalBytes = 0;
            HashSet<string> observedPaths = new(StringComparer.OrdinalIgnoreCase);
            foreach ((string relative, string expectedDigest) in pins.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(relative) || relative.Contains('\\') || relative.Contains(':') ||
                    relative.Split('/').Any(part => part is "" or "." or "..") ||
                    !observedPaths.Add(relative))
                    throw new InvalidDataException("Invalid or colliding staged runtime path.");
                string path = SafeToolPaths.RequireCanonicalAbsolute(
                    Path.Combine(canonicalRuntimeRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
                if (!SafeToolPaths.IsWithin(canonicalRuntimeRoot, path))
                    throw new InvalidDataException("Staged runtime path escapes its approved root.");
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
                FileStream stream = OpenPinnedInput(path);
                streams.Add(stream);
                long length = stream.Length;
                if (length < 0 || length > maximumFileBytes || length > maximumTotalBytes - totalBytes ||
                    expectedLength?.Invoke(relative) is long bytes && length != bytes)
                    throw new InvalidDataException("STALE: staged file size differs from the approved inventory or byte limit.");
                totalBytes += length;
                string digest = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)
                    .ConfigureAwait(false));
                if (stream.Length != length || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(digest),
                        Convert.FromHexString(expectedDigest)))
                    throw new InvalidDataException("STALE: staged runtime changed before its read-only execution lease.");
            }
            return lease;
        }
        catch (Exception opening)
        {
            try { await lease.DisposeAsync().ConfigureAwait(false); }
            catch (ToolCleanupUnconfirmedException cleanup)
            {
                throw new ToolCleanupUnconfirmedException("Partial runtime lease cleanup could not be confirmed.",
                    new AggregateException(opening, cleanup));
            }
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
        for (int i = _directories.Count - 1; i >= 0; i--)
        {
            try { _directories[i].Dispose(); }
            catch (Exception ex) { failure ??= ex; }
        }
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

    // The guest sees entire read-only directories, including unlisted files.
    // The caller holds leases on every pinned file and its parents across both checks.
    internal static void RequireExactTree(string root, IEnumerable<string> pins, int maximumEntries,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        HashSet<string> files = new(StringComparer.Ordinal);
        HashSet<string> directories = new(StringComparer.Ordinal);
        foreach (string pin in pins)
        {
            token.ThrowIfCancellationRequested();
            if (!files.Add(pin) || files.Count + directories.Count > maximumEntries)
                throw new InvalidDataException("Invalid staged inventory or entry limit exceeded.");
            string current = pin;
            int index;
            while ((index = current.LastIndexOf('/')) >= 0)
            {
                current = current[..index];
                if (!directories.Add(current)) break;
                if (files.Count + directories.Count > maximumEntries)
                    throw new InvalidDataException("Staged directory inventory exceeds its limit.");
            }
        }
        Stack<string> pending = new();
        pending.Push(root);
        while (pending.TryPop(out string? directory))
        {
            token.ThrowIfCancellationRequested();
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                FileAttributes attributes = File.GetAttributes(entry);
                string relative = Path.GetRelativePath(root, entry).Replace(Path.DirectorySeparatorChar, '/');
                bool child = (attributes & FileAttributes.Directory) != 0;
                if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                    !(child ? directories : files).Remove(relative))
                    throw new InvalidDataException("STALE: unexpected entry in the staged input tree.");
                if (child) pending.Push(entry);
            }
        }
        if (files.Count != 0 || directories.Count != 0)
            throw new InvalidDataException("STALE: staged input tree is incomplete.");
    }

    internal static IEnumerable<string> EnumerateRegularFiles(string root, int maximumFiles, CancellationToken token)
    {
        Stack<string> pending = new();
        pending.Push(root);
        int entries = 0;
        while (pending.Count != 0)
        {
            token.ThrowIfCancellationRequested();
            string directory = pending.Pop();
            SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                if (++entries > maximumFiles * 8)
                    throw new InvalidDataException("Pinned runtime directory inventory exceeds its limit.");
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Pinned runtime may not contain reparse points.");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
                else yield return entry;
            }
        }
    }

    internal static async Task CopyYosysRuntimeAsync(YosysWslRuntimeSnapshot snapshot, string destinationRoot, CancellationToken token)
    {
        long remaining = snapshot.TotalBytes;
        if (remaining is < 0 or > YosysWslRuntimeSnapshot.MaximumTotalBytes)
            throw new InvalidDataException("Invalid Yosys runtime staging budget.");
        foreach ((string relative, string expected) in snapshot.FileSha256.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            string source = Path.Combine(snapshot.RuntimeDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
            string destination = Path.Combine(destinationRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, directory: false); Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            remaining -= await CopyPinnedFileAsync(source, destination, expected,
                Math.Min(remaining, YosysWslRuntimeSnapshot.MaximumFileBytes), token).ConfigureAwait(false);
        }
        if (remaining != 0) throw new InvalidDataException("Staged Yosys runtime size differs from the snapshot.");
    }

    internal static async Task CopyLockedRuntimeAsync(string sourceRoot,
        IReadOnlyDictionary<string, (long Length, string Sha256)> files, string destinationRoot, CancellationToken token)
    {
        foreach ((string relative, (long length, string expected)) in files.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            string source = Path.Combine(sourceRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            string destination = Path.Combine(destinationRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, directory: false); Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (await CopyPinnedFileAsync(source, destination, expected, length, token, exact: true).ConfigureAwait(false) != length)
                throw new InvalidDataException("Staged runtime size differs from the lock.");
        }
    }

    private static async Task<long> CopyPinnedFileAsync(string source, string destination, string expected,
        long maximum, CancellationToken token, bool exact = false)
    {
        await using FileStream input = OpenPinnedInput(source);
        long length = input.Length;
        if (length > maximum || (exact && length != maximum))
            throw new InvalidDataException("Runtime file length violates its staging budget or lock.");
        await using FileStream output = new(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[64 * 1024]; long copied = 0;
        while (true)
        {
            int read = await input.ReadAsync(buffer, token).ConfigureAwait(false); if (read == 0) break;
            copied = checked(copied + read);
            if (copied > length) throw new InvalidDataException("Runtime file grew during staging.");
            hash.AppendData(buffer, 0, read); await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        await output.FlushAsync(token).ConfigureAwait(false);
        if (length != copied || input.Length != length ||
            !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(expected)))
            throw new InvalidDataException("STALE: staged runtime differs from locked bytes.");
        return copied;
    }

    internal static FileStream OpenPinnedInput(string path)
    {
        SafeFileHandle handle = OpenNoFollow(path, directory: false, allowChildMutation: false);
        try { return new FileStream(handle, FileAccess.Read, 64 * 1024, isAsync: true); }
        catch { handle.Dispose(); throw; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeName
    {
        internal ushort Length, MaximumLength;
        internal IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        internal uint Length;
        internal IntPtr RootDirectory, ObjectName;
        internal uint Attributes;
        internal IntPtr SecurityDescriptor, SecurityQualityOfService;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock
    {
        internal IntPtr Status;
        internal nuint Information;
    }

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes,
        out IoStatusBlock result, IntPtr allocationSize, uint fileAttributes, uint shareAccess,
        uint disposition, uint options, IntPtr extendedAttributes, uint extendedAttributesLength);

    // FILE_CREATE on one relative component returns the original non-delete-sharing
    // handle. Never reopen the staging name to acquire ownership after creation.
    internal static SafeFileHandle CreateStageRoot(SafeFileHandle parent, string path)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Windows staging required.");
        string canonical = SafeToolPaths.RequireCanonicalAbsolute(path);
        string name = Path.GetFileName(canonical);
        if (name.Length is < 1 or > 128 || name is "." or ".." ||
            name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-')) ||
            !SafeToolPaths.Equal(GetResolvedPath(parent), Path.GetDirectoryName(canonical)!))
            throw new InvalidDataException("Invalid private staging parent or name.");

        const uint caseInsensitive = 0x40, create = 2, directoryFile = 1, synchronousNonAlert = 0x20;
        const uint synchronize = 0x100000, created = 2;
        bool referenced = false;
        IntPtr text = IntPtr.Zero, descriptor = IntPtr.Zero;
        try
        {
            parent.DangerousAddRef(ref referenced);
            text = Marshal.StringToHGlobalUni(name);
            descriptor = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeName>());
            Marshal.StructureToPtr(new UnicodeName
            {
                Length = checked((ushort)(name.Length * 2)),
                MaximumLength = checked((ushort)((name.Length + 1) * 2)),
                Buffer = text
            }, descriptor, false);
            ObjectAttributes attributes = new()
            {
                Length = (uint)Marshal.SizeOf<ObjectAttributes>(),
                RootDirectory = parent.DangerousGetHandle(), ObjectName = descriptor, Attributes = caseInsensitive
            };
            int status = NtCreateFile(out SafeFileHandle owner, FileReadAttributes | FileListDirectory | synchronize,
                ref attributes, out IoStatusBlock result, IntPtr.Zero, 0, FileShareRead | FileShareWrite,
                create, directoryFile | synchronousNonAlert, IntPtr.Zero, 0);
            try
            {
                if (status != 0 || owner.IsInvalid || result.Information != created)
                    throw new IOException($"Exclusive staging creation failed (NTSTATUS 0x{status:X8}).");
                if (!SafeToolPaths.Equal(GetResolvedPath(owner), canonical))
                    throw new IOException("Created staging directory resolved outside its expected path.");
                return owner;
            }
            catch { owner.Dispose(); throw; }
        }
        finally
        {
            Marshal.FreeHGlobal(descriptor);
            Marshal.FreeHGlobal(text);
            if (referenced) parent.DangerousRelease();
        }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool DuplicateHandle(IntPtr sourceProcess, SafeFileHandle source,
        IntPtr targetProcess, out SafeFileHandle duplicate, uint access, bool inherit, uint options);

    internal static SafeFileHandle DuplicateStageLease(SafeFileHandle source)
    {
        const uint sameAccess = 2;
        IntPtr process = GetCurrentProcess();
        if (!DuplicateHandle(process, source, process, out SafeFileHandle duplicate, 0, false, sameAccess))
            throw new IOException("Cannot retain the original stage lease.", new Win32Exception(Marshal.GetLastPInvokeError()));
        return duplicate;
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

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref byte value, uint size);

    // The witness keeps the original object alive while its no-delete lease is
    // exchanged for DELETE access. Never fall back to removing a path by name.
    internal static void DeleteEmptyStageRoot(string path, SafeFileHandle witness)
    {
        using SafeFileHandle target = OpenNoFollow(path, directory: true, allowChildMutation: true,
            deleteAccess: true);
        RequireCatalogDestination(witness, target);
        MarkStageEntryForDeletion(target);
    }

    internal static SafeFileHandle HoldStageEntryForDeletion(string path, bool directory) =>
        OpenNoFollow(path, directory, allowChildMutation: true, deleteAccess: true);

    internal static void MarkStageEntryForDeletion(SafeFileHandle target)
    {
        const int fileDispositionInfo = 4;
        byte delete = 1;
        if (!SetFileInformationByHandle(target, fileDispositionInfo, ref delete, sizeof(byte)))
            throw new IOException("Cannot remove a verified staging entry.",
                new Win32Exception(Marshal.GetLastPInvokeError()));
    }

    private static SafeFileHandle OpenNoFollow(string path, bool directory, bool allowChildMutation,
        bool shareDelete = false, bool deleteAccess = false)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Pinned runtime no-follow handles require Windows.");
        uint share = allowChildMutation ? FileShareRead | FileShareWrite : FileShareRead;
        if (shareDelete) share |= (uint)FileShare.Delete;
        uint flags = OpenReparsePoint | (directory ? BackupSemantics : SequentialScan | Overlapped);
        const uint delete = 0x00010000;
        uint access = directory ? FileReadAttributes | FileListDirectory : GenericRead;
        if (deleteAccess) access |= delete;
        SafeFileHandle handle = CreateFileW(ToExtendedPath(path), access, share,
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
    private const uint FileListDirectory = 1;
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
