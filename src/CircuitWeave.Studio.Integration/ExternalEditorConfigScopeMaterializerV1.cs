using System.Collections.Immutable;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.Integration;

/// <summary>
/// Holds the staged files and directory handles until the Host releases the stage.
/// Dispose releases handles only. The Host owns cleanup or quarantine of the private
/// root after success and after partial failure, and must not remove it while in use.
/// This materialization establishes raw bytes and relative paths only.
/// </summary>
public sealed class StudioExternalEditorConfigStageV1 : IDisposable
{
    private readonly List<IDisposable> _handles;
    public StudioExternalEditorConfigScopePlanV1 Plan { get; }
    public string WorkingDirectory { get; }
    public int RequiredDirectoryHandles { get; }
    internal StudioExternalEditorConfigStageV1(StudioExternalEditorConfigScopePlanV1 plan,
        string workingDirectory, int directoryHandles, List<IDisposable> handles) =>
        (Plan, WorkingDirectory, RequiredDirectoryHandles, _handles) = (plan, workingDirectory, directoryHandles, handles);

    public void Dispose()
    {
        for (int i = _handles.Count - 1; i >= 0; i--) _handles[i].Dispose();
        _handles.Clear();
    }
}

public static class ExternalEditorConfigScopeMaterializerV1
{
    // Stage-only resource budget. It does not change the wire/input limits.
    /// <summary>
    /// Creates a fresh private directory under an existing Host-selected trusted parent.
    /// The caller must own the parent and keep this lease alive throughout stage use.
    /// The Host owns cleanup or quarantine of the root after success or partial failure.
    /// No command-line rewriting or semantic authorization is performed here.
    /// </summary>
    public static StudioExternalEditorConfigStageV1 Stage(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        IReadOnlyList<StudioExternalEditorConfigScopeSourceBytesV1> orderedSourceBytes,
        CancellationToken token = default) => StageCore(capture, expected, orderedSourceBytes, default, token);

    internal static StudioExternalEditorConfigStageV1 StageCore(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        IReadOnlyList<StudioExternalEditorConfigScopeSourceBytesV1> orderedSourceBytes,
        ImmutableArray<StudioExternalEditorConfigRawInputV1> fullClosure, CancellationToken token)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        _ = ExternalEditorConfigCaptureV1Reader.AbsolutePath(capture.WorkingDirectory, "working directory");
        var material = ExternalEditorConfigCaptureV1Reader.PrepareScopeMaterial(capture, expected, orderedSourceBytes);
        var extra = new List<StudioExternalEditorConfigScopeMaterialRowV1>();
        var files = material.Sources.Concat(material.AnalyzerConfigs).Select(row => row.Path.StagedPath).ToList();
        if (!fullClosure.IsDefault)
        {
            var paths = PlanClosurePaths(material.Plan, fullClosure, token);
            files.AddRange(paths.Values);
            var seen = new HashSet<string>(material.Sources.Concat(material.AnalyzerConfigs)
                .Select(row => row.Path.OriginalPath), StringComparer.OrdinalIgnoreCase);
            foreach (var row in fullClosure)
            {
                if (!seen.Add(row.Path)) continue;
                extra.Add(new(new(row.InputOrdinal, row.Path, paths[row.Path], row.ByteLength, row.Sha256), row.Bytes));
            }
        }
        string stagedWorkingDirectory = ExternalEditorConfigCaptureV1Reader.MapDriveRelative(
            material.Plan.StagingRoot, capture.WorkingDirectory).TrimEnd(Path.DirectorySeparatorChar);
        int directoryHandles = CountRequiredDirectoryHandles(material.Plan.StagingRoot, stagedWorkingDirectory, files);
        var handles = new List<IDisposable>();
        try
        {
            token.ThrowIfCancellationRequested();
            string root = material.Plan.StagingRoot;
            string parent = Path.GetDirectoryName(root) ?? throw new InvalidDataException("Stage root has no parent.");
            var chain = new Stack<string>();
            for (DirectoryInfo? d = new DirectoryInfo(parent); d is not null; d = d.Parent) chain.Push(d.FullName);
            while (chain.TryPop(out string? directory)) handles.Add(LockDirectory(directory));

            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            string sid = identity.User?.Value ?? throw new InvalidOperationException("Current user SID is unavailable.");
            string sddl = "D:P(A;OICI;FA;;;" + sid + ")(A;OICI;FA;;;SY)";
            if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out IntPtr descriptor, out _))
                throw Error("Create private stage security descriptor");
            try
            {
                var attributes = new SecurityAttributes
                {
                    Length = Marshal.SizeOf<SecurityAttributes>(), Descriptor = descriptor, InheritHandle = false
                };
                if (!CreateDirectorySecure(root, ref attributes)) throw Error("Create fresh private stage root");
            }
            finally { LocalFree(descriptor); }
            handles.Add(LockDirectory(root));
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
            void EnsureDirectory(string dir)
            {
                var missing = new Stack<string>();
                for (string? current = dir; current is not null && !directories.Contains(current);
                     current = Path.GetDirectoryName(current))
                {
                    if (!current.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Stage directory escaped its root.");
                    missing.Push(current);
                }
                while (missing.TryPop(out string? child))
                {
                    if (!CreateDirectoryW(child, IntPtr.Zero)) throw Error("Create stage directory");
                    handles.Add(LockDirectory(child));
                    directories.Add(child);
                }
            }

            EnsureDirectory(stagedWorkingDirectory);
            foreach (var row in material.Sources.Concat(material.AnalyzerConfigs).Concat(extra))
            {
                token.ThrowIfCancellationRequested();
                string path = row.Path.StagedPath;
                string dir = Path.GetDirectoryName(path) ?? throw new InvalidDataException("Stage file has no parent.");
                EnsureDirectory(dir);
                using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ReadOnlySpan<byte> source = row.Bytes.AsSpan();
                    for (int offset = 0; offset < source.Length; offset += 64 * 1024)
                    {
                        token.ThrowIfCancellationRequested();
                        output.Write(source.Slice(offset, Math.Min(64 * 1024, source.Length - offset)));
                    }
                    output.Flush(flushToDisk: true);
                }
                var input = OpenRegularFile(path);
                handles.Add(input);
                long expectedLength = row.Path.ByteLength;
                (long stagedLength, string stagedSha256) =
                    ExternalEditorConfigCscInputProjectionV1Reader.HashStreamWithCancellation(input, token);
                if (input.Length != expectedLength || stagedLength != expectedLength ||
                    !stagedSha256.Equals(row.Path.Sha256, StringComparison.Ordinal))
                    throw new InvalidDataException("Staged input raw length or SHA-256 differs.");
                input.Position = 0;
            }
            return new(material.Plan, stagedWorkingDirectory, directoryHandles, handles);
        }
        catch
        {
            for (int i = handles.Count - 1; i >= 0; i--) handles[i].Dispose();
            // The fresh private stage is left for Host quarantine/cleanup after a failure.
            throw;
        }
    }

    private static int CountRequiredDirectoryHandles(string root, string workingDirectory, IEnumerable<string> files)
    {
        var destinations = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
        var directories = new List<string> { root, workingDirectory };
        foreach (string file in destinations)
            directories.Add(Path.GetDirectoryName(file) ?? throw new InvalidDataException("Stage file has no parent."));
        foreach (string file in destinations)
            if (directories.Any(dir => dir.Equals(file, StringComparison.OrdinalIgnoreCase) ||
                dir.StartsWith(file + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("A staged file is also a directory or an ancestor of the working directory.");

        // Sort by components to count distinct ancestors without storing each ancestor path.
        var components = directories.Select(dir => dir.Split('\\', StringSplitOptions.RemoveEmptyEntries)).ToArray();
        Array.Sort(components, (left, right) =>
        {
            for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
            {
                int comparison = StringComparer.OrdinalIgnoreCase.Compare(left[i], right[i]);
                if (comparison != 0) return comparison;
            }
            return left.Length.CompareTo(right.Length);
        });
        int count = 0;
        string[] previous = [];
        foreach (string[] current in components)
        {
            int shared = 0;
            while (shared < Math.Min(previous.Length, current.Length) &&
                StringComparer.OrdinalIgnoreCase.Equals(previous[shared], current[shared])) shared++;
            count = checked(count + current.Length - shared);
            previous = current;
        }
        return count;
    }

    /// <summary>Plans all raw file roles before any filesystem operation.</summary>
    internal static ImmutableDictionary<string, string> PlanClosurePaths(StudioExternalEditorConfigScopePlanV1 plan,
        ImmutableArray<StudioExternalEditorConfigRawInputV1> closure, CancellationToken token = default)
    {
        var paths = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in closure)
        {
            token.ThrowIfCancellationRequested();
            _ = ExternalEditorConfigCaptureV1Reader.AbsolutePath(row.Path, "closure path");
            ExternalEditorConfigCaptureV1Reader.RejectStageOverlap(plan.StagingRoot, row.Path);
            if (row.Bytes.IsDefault || row.Bytes.Length != row.ByteLength ||
                !ExternalEditorConfigCscInputProjectionV1Reader.Sha256WithCancellation(
                    row.Bytes.AsSpan(), token).Equals(row.Sha256, StringComparison.Ordinal))
                throw new InvalidDataException("Closure bytes differ from the raw pin.");
            paths.TryAdd(row.Path, ExternalEditorConfigCaptureV1Reader.MapDriveRelative(plan.StagingRoot, row.Path));
        }
        var destinations = new HashSet<string>(paths.Values, StringComparer.OrdinalIgnoreCase);
        if (destinations.Count != paths.Count) throw new InvalidDataException("Closure stage paths collide.");
        foreach (string destination in destinations)
            for (string? parent = Path.GetDirectoryName(destination); parent is not null &&
                 !parent.Equals(plan.StagingRoot, StringComparison.OrdinalIgnoreCase); parent = Path.GetDirectoryName(parent))
                if (destinations.Contains(parent)) throw new InvalidDataException("Closure file is also a directory.");
        return paths.ToImmutable();
    }

    internal static FileStream OpenRegularFile(string path)
    {
        SafeFileHandle fileHandle = CreateFileW(path, 0x80000000, 1, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
        if (fileHandle.IsInvalid) { fileHandle.Dispose(); throw Error("Open pinned input"); }
        if (!GetFileInformationByHandle(fileHandle, out FileInformation fileInfo) ||
            (fileInfo.Attributes & (0x10 | 0x400)) != 0 || fileInfo.Links != 1)
        {
            fileHandle.Dispose();
            throw new InvalidDataException("Pinned input is not a single-link regular file.");
        }
        return new FileStream(fileHandle, FileAccess.Read);
    }

    internal static SafeFileHandle LockDirectory(string path)
    {
        // FILE_LIST_DIRECTORY | FILE_READ_ATTRIBUTES, with no FILE_SHARE_DELETE.
        SafeFileHandle handle = CreateFileW(path, 0x81, 3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if (handle.IsInvalid) { handle.Dispose(); throw Error("Open stage directory"); }
        if (!GetFileInformationByHandle(handle, out FileInformation info) ||
            (info.Attributes & 0x10) == 0 || (info.Attributes & 0x400) != 0)
        {
            handle.Dispose();
            throw new InvalidDataException("Stage ancestor is unavailable or is a reparse point.");
        }
        return handle;
    }

    private static Win32Exception Error(string operation) => new(Marshal.GetLastWin32Error(), operation);

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr Descriptor;
        [MarshalAs(UnmanagedType.Bool)] public bool InheritHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string text, uint revision, out IntPtr descriptor, out uint size);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("kernel32.dll", EntryPoint = "CreateDirectoryW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateDirectorySecure(string path, ref SecurityAttributes attributes);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateDirectoryW(string path, IntPtr attributes);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
        IntPtr attributes, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
}
