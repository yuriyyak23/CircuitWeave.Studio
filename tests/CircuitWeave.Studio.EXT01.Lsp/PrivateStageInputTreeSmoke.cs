using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Studio.ToolProviders.External;

internal static class PrivateStageInputTreeSmoke
{
    public static async Task RunAsync()
    {
        await RejectRawEntryOverflowAsync();
        await RejectCaseInsensitiveAliasesAsync();
    }

    private static async Task RejectRawEntryOverflowAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP: private AppContainer input staging uses the Windows provider.");
            return;
        }

        using TemporaryDirectory root = TemporaryDirectory.Create("cw-ext01-stage-entry-cap-");
        for (int i = 0; i < 1025; i++)
            await File.WriteAllTextAsync(Path.Combine(root.Path, $"entry-{i:D4}.sv"), "module x; endmodule\n");

        try
        {
            await WindowsPinnedToolAppContainer.CopyInputTreeAsync(root.Path,
                new AppContainerInputTreeManifest(new Dictionary<string, string>(), [""]),
                "cw-ext01-stage-entry-cap-out-", CancellationToken.None);
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("entry limit", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new InvalidDataException("The private input-tree copy accepted more than 1024 raw entries.");
    }

    private static async Task RejectCaseInsensitiveAliasesAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP: NTFS case-sensitive directory regression requires Windows.");
            return;
        }

        using TemporaryDirectory root = TemporaryDirectory.Create("cw-ext01-stage-case-");
        if (!TryEnableCaseSensitivity(root.Path, out int error))
        {
            Console.WriteLine($"SKIP: filesystem cannot enable case-sensitive directory semantics (Win32 {error}).");
            return;
        }

        string upper = Path.Combine(root.Path, "CaseOnly.sv");
        string lower = Path.Combine(root.Path, "caseonly.sv");
        await File.WriteAllTextAsync(upper, "upper\n");
        await File.WriteAllTextAsync(lower, "lower\n");
        if (File.ReadAllText(upper) == File.ReadAllText(lower))
            throw new InvalidDataException("Case-sensitive positive control could not distinguish both files.");
        Console.WriteLine("PASS: case-sensitive directory positive control distinguishes case-only file names.");

        byte[] pinnedBytes = await File.ReadAllBytesAsync(upper);
        Dictionary<string, string> pins = new(StringComparer.OrdinalIgnoreCase)
        {
            ["CaseOnly.sv"] = Convert.ToHexString(SHA256.HashData(pinnedBytes))
        };
        try
        {
            await WindowsPinnedToolAppContainer.CopyInputTreeAsync(root.Path,
                new AppContainerInputTreeManifest(pins, [""]),
                "cw-ext01-stage-case-out-", CancellationToken.None);
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("Duplicate path", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new InvalidDataException("The private input-tree copy accepted case-only path aliases.");
    }

    private static bool TryEnableCaseSensitivity(string directory, out int error)
    {
        using SafeFileHandle handle = CreateFile(directory, 0x0100 | 0x0080,
            0x00000001 | 0x00000002 | 0x00000004, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            error = Marshal.GetLastWin32Error();
            return false;
        }

        CaseSensitiveInformation information = new() { Flags = 1 };
        if (SetFileInformationByHandle(handle, 23, ref information, (uint)Marshal.SizeOf<CaseSensitiveInformation>()))
        {
            error = 0;
            return true;
        }

        error = Marshal.GetLastWin32Error();
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CaseSensitiveInformation
    {
        public uint Flags;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int fileInformationClass,
        ref CaseSensitiveInformation fileInformation, uint bufferSize);

    private sealed class TemporaryDirectory : IDisposable
    {
        private TemporaryDirectory(string path) => Path = path;
        public string Path { get; }
        public static TemporaryDirectory Create(string prefix)
        {
            DirectoryInfo directory = Directory.CreateTempSubdirectory(prefix);
            return new TemporaryDirectory(directory.FullName);
        }
        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
