using System.Security.Cryptography;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text;

namespace CircuitWeave.Studio.EvidenceExplorer.External;

/// <summary>Explicit local report files, copied and checked without granting evidence authority.</summary>
public sealed class NativeFormalFileCapture
{
    private readonly string root;
    private readonly IReadOnlyDictionary<string, string> hashes;
    public NativeFormalSnapshot Snapshot { get; }
    public IReadOnlyDictionary<string, string> FileSha256 => hashes;
    public string ReportDirectoryName => Path.GetFileName(root);

#if DEBUG
    // Deterministic race injection for the EXT06 security probe; absent from Release builds.
    internal static Action<string>? BeforeOpenProbe { get; set; }
    internal static Action<SafeFileHandle>? AfterOpenProbe { get; set; }
#endif

    private NativeFormalFileCapture(string root, NativeFormalSnapshot snapshot, Dictionary<string, string> hashes)
    {
        this.root = root;
        Snapshot = snapshot;
        this.hashes = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(hashes);
    }

    public static string ValidateRoot(string rootPath)
    {
        string root = Canonical(rootPath);
        CheckNoLinks(root, true);
        return root;
    }

    public static IReadOnlyList<string> MapSelectedFiles(string rootPath, IReadOnlyList<string> selected)
    {
        string root = ValidateRoot(rootPath);
        if (selected is null || selected.Count is < 1 or > NativeFormalSnapshot.MaxFiles)
            throw new ArgumentException("Select 1–128 report files.");
        List<string> paths = new List<string>(selected.Count);
        foreach (string item in selected)
        {
            string path = Canonical(item);
            string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (!NativeFormalSnapshot.SafePath(relative))
                throw new InvalidDataException("A selected report file is outside the root or has an unsafe path.");
            CheckNoLinks(path, false);
            paths.Add(relative);
        }
        if (paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Count)
            throw new InvalidDataException("Duplicate report paths are not allowed.");
        return paths.AsReadOnly();
    }

    public static async Task<NativeFormalFileCapture> LoadAsync(string rootPath, IReadOnlyList<string> relativePaths,
        CancellationToken token = default)
    {
        string root = ValidateRoot(rootPath);
        if (relativePaths is null || relativePaths.Count is < 1 or > NativeFormalSnapshot.MaxFiles)
            throw new ArgumentException("Select 1–128 distinct safe relative report paths.");
        // IReadOnlyList can be backed by a mutable list; capture before the first await.
        relativePaths = Array.AsReadOnly(relativePaths.ToArray());
        if (relativePaths.Count is < 1 or > NativeFormalSnapshot.MaxFiles ||
            relativePaths.Any(p => !NativeFormalSnapshot.SafePath(p)) ||
            relativePaths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != relativePaths.Count)
            throw new ArgumentException("Select 1–128 distinct safe relative report paths.");
        Dictionary<string, byte[]> bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        long total = 0;
        foreach (string relative in relativePaths)
        {
            byte[] data = await ReadAsync(root, relative, token);
            total += data.Length;
            if (total > NativeFormalSnapshot.MaxTotalBytes) throw new InvalidDataException("Formal report exceeds 2 MiB.");
            bytes.Add(relative, data);
            hashes.Add(relative, Convert.ToHexString(SHA256.HashData(data)));
        }
        NativeFormalFileCapture capture = new NativeFormalFileCapture(root, new NativeFormalSnapshot(bytes), hashes);
        await capture.RequireCurrentAsync(token);
        return capture;
    }

    public async Task RequireCurrentAsync(CancellationToken token = default)
    {
        CheckNoLinks(root, true);
        foreach ((string? relative, string? expected) in hashes)
        {
            byte[] current = await ReadAsync(root, relative, token);
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(current), Convert.FromHexString(expected)))
                throw new InvalidDataException("STALE: selected formal report changed.");
        }
    }

    /// <summary>Read only captured text after checking every selected source before and after projection.</summary>
    public async Task<string> PreviewCurrentTextAsync(string path, CancellationToken token = default)
    {
        await RequireCurrentAsync(token);
        token.ThrowIfCancellationRequested();
        string text = Snapshot.PreviewText(path);
        await RequireCurrentAsync(token);
        return text;
    }

    public async Task<FormalTextPage> PreviewCurrentTextPageAsync(string path, int offset, CancellationToken token = default)
    {
        await RequireCurrentAsync(token);
        token.ThrowIfCancellationRequested();
        FormalTextPage page = Snapshot.PreviewTextPage(path, offset);
        await RequireCurrentAsync(token);
        return page;
    }

    /// <summary>With absent independent anchors, the result remains Blocked even for PASS.</summary>
    public FormalReportInspection InspectWithoutScope(string tool, CancellationToken token = default)
    {
        FormalReportScope scope = new FormalReportScope("", "", "", "", "", "", "", []);
        ExternalFormalReportRequest request = new ExternalFormalReportRequest(Snapshot.Digest, tool, NativeFormalReportReader.Format, "", "")
        { SbyRunDirectoryName = ReportDirectoryName };
        return NativeFormalReportReader.Inspect(request, Snapshot, scope, token);
    }

    private static async Task<byte[]> ReadAsync(string root, string relative, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string path = Canonical(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        string rel = Path.GetRelativePath(root, path);
        if (Path.IsPathRooted(rel) || rel == ".." || rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Report path escapes the selected root.");
        CheckNoLinks(path, false);
#if DEBUG
        BeforeOpenProbe?.Invoke(path);
#endif
        await using FileStream file = OpenPinnedFile(path);
#if DEBUG
        AfterOpenProbe?.Invoke(file.SafeFileHandle);
#endif
        if (file.Length > NativeFormalSnapshot.MaxFileBytes) throw new InvalidDataException("Report file exceeds 256 KiB.");
        byte[] data = new byte[(int)file.Length];
        await file.ReadExactlyAsync(data, token);
        if (file.ReadByte() != -1) throw new InvalidDataException("Report file changed while reading.");
        RequireSameHandlePath(file.SafeFileHandle, path);
        return data;
    }

    private static FileStream OpenPinnedFile(string path)
    {
        if (!OperatingSystem.IsWindows())
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

        SafeFileHandle? handle = Native.CreateFileW(path, 0x80000000, 0x00000001, IntPtr.Zero,
            3, 0x00200000 | 0x08000000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, "Could not open the selected formal report file without following its final reparse point.");
        }

        FileStream? file = null;
        try
        {
            if (!Native.GetFileInformationByHandle(handle, out Native.ByHandleFileInformation info))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not inspect the selected formal report handle.");
            FileAttributes attributes = (FileAttributes)info.FileAttributes;
            if ((attributes & FileAttributes.ReparsePoint) != 0 || (attributes & FileAttributes.Directory) != 0)
                throw new IOException("Selected formal report is a reparse point or directory.");
            if (info.NumberOfLinks != 1)
                throw new IOException("Selected formal report has multiple hard links.");

            file = new FileStream(handle, FileAccess.Read, 65536, isAsync: false);
            handle = null;
            RequireSameHandlePath(file.SafeFileHandle, path);
            return file;
        }
        catch
        {
            file?.Dispose();
            handle?.Dispose();
            throw;
        }
    }

    private static void RequireSameHandlePath(SafeFileHandle handle, string expectedPath)
    {
        if (!OperatingSystem.IsWindows()) return;
        string openedPath = NormalizeHandlePath(GetFinalPath(handle));
        string canonicalExpectedPath = NormalizeHandlePath(expectedPath);
        if (!string.Equals(openedPath, canonicalExpectedPath, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Selected formal report resolved to a different path while opening or reading.");
    }

    private static string GetFinalPath(SafeFileHandle handle)
    {
        uint capacity = 512;
        while (true)
        {
            StringBuilder buffer = new System.Text.StringBuilder(checked((int)capacity));
            uint length = Native.GetFinalPathNameByHandleW(handle, buffer, capacity, 0);
            if (length == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not resolve the selected formal report handle path.");
            if (length < capacity) return buffer.ToString();
            if (length > 32767) throw new IOException("Selected formal report handle path exceeds the Windows path limit.");
            capacity = checked(length + 1);
        }
    }

    private static string NormalizeHandlePath(string path)
    {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path[4..];
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static string Canonical(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            (OperatingSystem.IsWindows() && path.StartsWith(@"\\", StringComparison.Ordinal)))
            throw new ArgumentException("Choose an absolute local path.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(Path.TrimEndingDirectorySeparator(path), full, comparison))
            throw new ArgumentException("Report path must be canonical.");
        return full;
    }

    private static void CheckNoLinks(string path, bool directory)
    {
        string root = Path.GetPathRoot(path) ?? throw new IOException("Missing volume root.");
        if (OperatingSystem.IsWindows() && new DriveInfo(root).DriveType == DriveType.Network)
            throw new IOException("Network drives are not supported.");
        string current = root;
        foreach (string part in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Report paths containing links or junctions are rejected.");
        }
        if (((File.GetAttributes(path) & FileAttributes.Directory) != 0) != directory)
            throw new IOException("Unexpected report path type.");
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

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW", SetLastError = true)]
        internal static extern SafeFileHandle CreateFileW(string path, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleFileInformation information);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
        internal static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle,
            System.Text.StringBuilder path, uint pathLength, uint flags);
    }
}
