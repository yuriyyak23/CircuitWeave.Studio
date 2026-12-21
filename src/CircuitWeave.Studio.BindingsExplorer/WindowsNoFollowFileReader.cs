using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.BindingsExplorer;

/// <summary>
/// Opens each path component relative to a held directory handle. This closes the
/// pathname reparse-swap risk for local Windows data-only previews; concurrent
/// mutation and same-user attacks are not fully verified, and this is not an
/// isolation or execution boundary.
/// </summary>
internal static class WindowsNoFollowFileReader
{
    private const uint ReadData = 0x0001;
    private const uint ReadAttributes = 0x0080;
    private const uint Traverse = 0x0020;
    private const uint Synchronize = 0x00100000;
    private const uint ShareRead = 0x00000001;
    private const uint ShareWrite = 0x00000002;
    private const uint ShareDelete = 0x00000004;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint FileDirectoryFile = 0x00000001;
    private const uint FileSynchronousIoNonAlert = 0x00000020;
    private const uint FileOpen = 1;
    private const uint ObjCaseInsensitive = 0x00000040;
    private const uint ObjDontReparse = 0x00001000;
    private const uint FileAttributeDirectory = 0x10;
    private const uint FileAttributeReparsePoint = 0x400;
    private const int FileAttributeTagInfoClass = 9;
    private const int FileStandardInfoClass = 1;

    internal static byte[] Read(string fullPath, int limit, CancellationToken token)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        if (IntPtr.Size != 8) throw new PlatformNotSupportedException("Handle-relative preview requires 64-bit Windows.");

        string rootPath = Path.GetPathRoot(fullPath) ?? throw new IOException("A local volume root is required.");
        using SafeFileHandle root = CreateFile(rootPath, ReadAttributes | Traverse | Synchronize,
            ShareRead | ShareWrite, IntPtr.Zero, OpenExisting,
            BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        EnsureDirectoryWithoutReparse(root);

        string[] parts = fullPath[rootPath.Length..].Split(Path.DirectorySeparatorChar,
            StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) throw new IOException("A file path is required.");

        SafeFileHandle currentDirectory = root;
        List<SafeFileHandle> ownedDirectories = new List<SafeFileHandle>();
        try
        {
            for (int i = 0; i < parts.Length - 1; i++)
            {
                token.ThrowIfCancellationRequested();
                SafeFileHandle next = OpenRelative(currentDirectory, parts[i], directory: true);
                ownedDirectories.Add(next);
                EnsureDirectoryWithoutReparse(next);
                currentDirectory = next;
            }

            token.ThrowIfCancellationRequested();
            using SafeFileHandle fileHandle = OpenRelative(currentDirectory, parts[^1], directory: false);
            EnsureRegularFileWithoutReparse(fileHandle);
            using FileStream stream = new FileStream(fileHandle, FileAccess.Read, 65_536, isAsync: false);
            if (stream.Length is < 1 || stream.Length > limit)
                throw new InvalidDataException($"Selected file must be 1 byte to {limit} bytes.");
            byte[] bytes = new byte[(int)stream.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                token.ThrowIfCancellationRequested();
                int read = stream.Read(bytes, offset, bytes.Length - offset);
                if (read == 0) throw new EndOfStreamException("File changed while reading.");
                offset += read;
            }
            if (stream.ReadByte() != -1) throw new InvalidDataException("File changed while reading.");
            token.ThrowIfCancellationRequested();
            return bytes;
        }
        finally
        {
            foreach (SafeFileHandle handle in ownedDirectories) handle.Dispose();
        }
    }

    private static SafeFileHandle OpenRelative(SafeFileHandle parent, string component, bool directory)
    {
        if (component.Length == 0 || component.IndexOfAny(['\\', '/', ':']) >= 0)
            throw new IOException("Invalid path component.");
        nint nameBuffer = Marshal.StringToHGlobalUni(component);
        UnicodeString unicode = new UnicodeString
        {
            Length = checked((ushort)(component.Length * sizeof(char))),
            MaximumLength = checked((ushort)(component.Length * sizeof(char))),
            Buffer = nameBuffer
        };
        nint unicodeBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
        Marshal.StructureToPtr(unicode, unicodeBuffer, false);
        ObjectAttributes attributes = new ObjectAttributes
        {
            Length = Marshal.SizeOf<ObjectAttributes>(),
            RootDirectory = parent.DangerousGetHandle(),
            ObjectName = unicodeBuffer,
            Attributes = ObjCaseInsensitive | ObjDontReparse
        };
        nint attributesBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<ObjectAttributes>());
        Marshal.StructureToPtr(attributes, attributesBuffer, false);
        try
        {
            int status = NtCreateFile(out nint rawHandle,
                ReadAttributes | Synchronize | (directory ? Traverse : ReadData),
                attributesBuffer, out _, IntPtr.Zero,
                directory ? FileAttributeDirectory : 0,
                directory ? ShareRead | ShareWrite : ShareRead, FileOpen,
                OpenReparsePoint | FileSynchronousIoNonAlert | (directory ? FileDirectoryFile : 0),
                IntPtr.Zero, 0);
            if (status < 0)
            {
                int error = unchecked((int)RtlNtStatusToDosError(status));
                throw new IOException("Handle-relative no-follow open failed.", new Win32Exception(error));
            }
            return new SafeFileHandle(rawHandle, ownsHandle: true);
        }
        finally
        {
            Marshal.FreeHGlobal(attributesBuffer);
            Marshal.FreeHGlobal(unicodeBuffer);
            Marshal.FreeHGlobal(nameBuffer);
        }
    }

    private static void EnsureDirectoryWithoutReparse(SafeFileHandle handle)
    {
        FileAttributeTagInfo info = QueryTag(handle);
        if ((info.FileAttributes & FileAttributeReparsePoint) != 0 ||
            (info.FileAttributes & FileAttributeDirectory) == 0)
            throw new IOException("Links, junctions and non-directory path components are rejected.");
    }

    private static void EnsureRegularFileWithoutReparse(SafeFileHandle handle)
    {
        FileAttributeTagInfo info = QueryTag(handle);
        if ((info.FileAttributes & (FileAttributeReparsePoint | FileAttributeDirectory)) != 0)
            throw new IOException("Links, junctions and directories are rejected.");
        if (!GetFileStandardInformationByHandleEx(handle, FileStandardInfoClass, out FileStandardInfo standard,
                (uint)Marshal.SizeOf<FileStandardInfo>()))
            throw new IOException("Unable to inspect the selected file handle.", new Win32Exception(Marshal.GetLastWin32Error()));
        if (standard.NumberOfLinks != 1)
            throw new IOException("Hard-linked files are rejected for selected-file preview.");
    }

    private static FileAttributeTagInfo QueryTag(SafeFileHandle handle)
    {
        if (!GetFileAttributeTagInformationByHandleEx(handle, FileAttributeTagInfoClass, out FileAttributeTagInfo info,
                (uint)Marshal.SizeOf<FileAttributeTagInfo>()))
            throw new IOException("Unable to inspect the selected path handle.", new Win32Exception(Marshal.GetLastWin32Error()));
        return info;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString { public ushort Length; public ushort MaximumLength; public IntPtr Buffer; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        public int Length; public IntPtr RootDirectory; public IntPtr ObjectName;
        public uint Attributes; public IntPtr SecurityDescriptor; public IntPtr SecurityQualityOfService;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock { public IntPtr Status; public IntPtr Information; }
    [StructLayout(LayoutKind.Sequential)]
    private struct FileAttributeTagInfo { public uint FileAttributes; public uint ReparseTag; }
    [StructLayout(LayoutKind.Sequential)]
    private struct FileStandardInfo
    {
        public long AllocationSize; public long EndOfFile; public uint NumberOfLinks;
        [MarshalAs(UnmanagedType.U1)] public bool DeletePending;
        [MarshalAs(UnmanagedType.U1)] public bool Directory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
        uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetFileInformationByHandleEx")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileAttributeTagInformationByHandleEx(SafeFileHandle handle, int infoClass,
        out FileAttributeTagInfo info, uint size);
    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetFileInformationByHandleEx")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileStandardInformationByHandleEx(SafeFileHandle handle, int infoClass,
        out FileStandardInfo info, uint size);
    [DllImport("ntdll.dll")]
    private static extern int NtCreateFile(out IntPtr handle, uint access, IntPtr objectAttributes,
        out IoStatusBlock ioStatus, IntPtr allocationSize, uint fileAttributes, uint shareAccess,
        uint createDisposition, uint createOptions, IntPtr eaBuffer, uint eaLength);
    [DllImport("ntdll.dll")]
    private static extern uint RtlNtStatusToDosError(int status);
}
