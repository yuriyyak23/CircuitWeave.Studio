using System.Collections.Immutable;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.Integration;

/// <summary>
/// Holds the staged files and directory handles until the Host releases the stage.
/// This materialization establishes raw bytes and relative paths only.
/// </summary>
public sealed class StudioExternalEditorConfigStageV1 : IDisposable
{
    private readonly List<IDisposable> _handles;
    public StudioExternalEditorConfigScopePlanV1 Plan { get; }
    public string WorkingDirectory { get; }
    internal StudioExternalEditorConfigStageV1(StudioExternalEditorConfigScopePlanV1 plan,
        string workingDirectory, List<IDisposable> handles) => (Plan, WorkingDirectory, _handles) = (plan, workingDirectory, handles);

    public void Dispose()
    {
        for (int i = _handles.Count - 1; i >= 0; i--) _handles[i].Dispose();
        _handles.Clear();
    }
}

public static class ExternalEditorConfigScopeMaterializerV1
{
    /// <summary>
    /// Creates a fresh private directory under an existing Host-selected trusted parent.
    /// The caller must own the parent and keep this lease alive throughout compiler use.
    /// No command-line rewriting or semantic authorization is performed here.
    /// </summary>
    public static StudioExternalEditorConfigStageV1 Stage(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        IReadOnlyList<StudioExternalEditorConfigScopeSourceBytesV1> orderedSourceBytes,
        CancellationToken token = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var material = ExternalEditorConfigCaptureV1Reader.PrepareScopeMaterial(capture, expected, orderedSourceBytes);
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

            string originalWorkingDirectory = capture.WorkingDirectory;
            string stagedWorkingDirectory = Path.Combine(root, char.ToUpperInvariant(originalWorkingDirectory[0]).ToString(),
                originalWorkingDirectory[3..]);
            EnsureDirectory(stagedWorkingDirectory.TrimEnd(Path.DirectorySeparatorChar));
            foreach (var row in material.Sources.Concat(material.AnalyzerConfigs))
            {
                token.ThrowIfCancellationRequested();
                string path = row.Path.StagedPath;
                string dir = Path.GetDirectoryName(path) ?? throw new InvalidDataException("Stage file has no parent.");
                EnsureDirectory(dir);
                using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(row.Bytes.AsSpan());
                    output.Flush(flushToDisk: true);
                }
                SafeFileHandle fileHandle = CreateFileW(path, 0x80000000, 1, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
                if (fileHandle.IsInvalid) { fileHandle.Dispose(); throw Error("Open staged input"); }
                if (!GetFileInformationByHandle(fileHandle, out FileInformation fileInfo) ||
                    (fileInfo.Attributes & (0x10 | 0x400)) != 0 || fileInfo.Links != 1)
                {
                    fileHandle.Dispose();
                    throw new InvalidDataException("Staged input is not a private regular file.");
                }
                var input = new FileStream(fileHandle, FileAccess.Read);
                handles.Add(input);
                if (input.Length != row.Path.ByteLength ||
                    !Convert.ToHexStringLower(SHA256.HashData(input)).Equals(row.Path.Sha256, StringComparison.Ordinal))
                    throw new InvalidDataException("Staged input raw length or SHA-256 differs.");
                input.Position = 0;
            }
            return new(material.Plan, stagedWorkingDirectory.TrimEnd(Path.DirectorySeparatorChar), handles);
        }
        catch
        {
            for (int i = handles.Count - 1; i >= 0; i--) handles[i].Dispose();
            // The fresh private stage is left for Host quarantine/cleanup after a failure.
            throw;
        }
    }

    private static SafeFileHandle LockDirectory(string path)
    {
        SafeFileHandle handle = CreateFileW(path, 0x80, 3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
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
