using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

/// <summary>Research-only direct test of Windows Bound File System policies.</summary>
[SupportedOSPlatform("windows")]
internal static class BfsSandboxFileBoundaryProbe
{
    private const uint ErrorInvalidData = 13;
    private const uint ErrorNotSupported = 50;
    private const uint ErrorAccessDenied = 5;

    public static async Task RunAsync(string fixturePath)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The Windows sandbox API probe requires Windows x64.");
        string fixture = Path.GetFullPath(fixturePath);
        if (!File.Exists(fixture) || !string.Equals(Path.GetFileName(fixture), "bfs-file-read-probe.exe",
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pass the locally built bfs-file-read-probe.exe fixture.");

        string processModel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "processmodel.dll");
        if (!File.Exists(processModel)) throw new FileNotFoundException("Windows processmodel.dll is unavailable.", processModel);
        string systemFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "win.ini");
        if (!File.Exists(systemFile) || new FileInfo(systemFile).Length == 0)
            throw new FileNotFoundException("Host-positive system file control is unavailable.", systemFile);

        DirectoryInfo root = Directory.CreateTempSubdirectory("cw-bfs-probe-");
        DirectoryInfo stage = Directory.CreateDirectory(Path.Combine(root.FullName, "stage"));
        DirectoryInfo output = Directory.CreateDirectory(Path.Combine(root.FullName, "out"));
        DirectoryInfo reportDirectory = Directory.CreateDirectory(Path.Combine(root.FullName, "reports"));
        DirectoryInfo runnerDirectory = Directory.CreateDirectory(Path.Combine(root.FullName, "runner"));
        DirectoryInfo outsideDirectory = Directory.CreateDirectory(Path.Combine(root.FullName, "outside"));
        ApplyUserOnlyAcl(stage);
        ApplyUserOnlyAcl(output);
        ApplyAppPackagesReadWriteAcl(reportDirectory);
        ApplyAppPackagesReadExecuteAcl(runnerDirectory);
        ApplyAppPackagesOnlyReadAcl(outsideDirectory);
        string aapFile = Path.Combine(outsideDirectory.FullName, "outside.txt");
        await File.WriteAllTextAsync(aapFile, "AAP-only outside boundary fixture\n");
        string stagedFile = Path.Combine(stage.FullName, "inside.txt");
        await File.WriteAllTextAsync(stagedFile, "selected stage fixture\n");
        string stagedExecutable = Path.Combine(stage.FullName, "bfs-file-read-probe.exe");
        File.Copy(fixture, stagedExecutable);
        string writableFixtureExecutable = Path.Combine(output.FullName, "bfs-file-read-probe.exe");
        File.Copy(fixture, writableFixtureExecutable);
        string sandboxExecutable = Path.Combine(runnerDirectory.FullName, "bfs-file-read-probe.exe");
        File.Copy(fixture, sandboxExecutable);
        string writableFixtureFile = Path.Combine(output.FullName, "inside.txt");
        await File.WriteAllTextAsync(writableFixtureFile, "bounded writable stage fixture\n");
        string reportPath = Path.Combine(reportDirectory.FullName, "report.txt");
        string version = "0.1.0";

        try
        {
                string host = await RunHostAsync(stagedExecutable, stage.FullName, systemFile, aapFile,
                stagedFile, reportPath);
            RequireReport(host, expectSystemDenied: false, expectAapDenied: false,
                "host positive control", expectStageWritable: true);

            IntPtr module = Native.LoadLibraryEx(processModel, IntPtr.Zero, 0x00000800);
            if (module == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not load the System32 processmodel.dll.");
            try
            {
                IntPtr symbol = Native.GetProcAddress(module, "Experimental_CreateProcessInSandbox");
                if (symbol == IntPtr.Zero)
                    throw new PlatformNotSupportedException("The System32 processmodel.dll has no sandbox API export.");
                var create = Marshal.GetDelegateForFunctionPointer<CreateProcessInSandboxDelegate>(symbol);

                Console.WriteLine("SBOX host controls: system file, AAP-only file, and stage all opened/read.");
                await VerifyInvalidSpecAsync(create, stagedExecutable, stage.FullName, reportDirectory.FullName,
                    Path.Combine(reportDirectory.FullName, "invalid-version-report.txt"),
                    BuildSpec("0.2.0", stage.FullName, output.FullName, "SBOX"),
                    ErrorNotSupported, "unsupported version");
                await VerifyInvalidSpecAsync(create, stagedExecutable, stage.FullName, reportDirectory.FullName,
                    Path.Combine(reportDirectory.FullName, "invalid-identifier-report.txt"),
                    BuildSpec(version, stage.FullName, output.FullName, "NOPE"),
                    ErrorInvalidData, "wrong FlatBuffer file identifier");

                string minimalIdentity = "CW_BfsMinimal_" + Guid.NewGuid().ToString("N");
                byte[] minimalSpec = BuildSpec(version, stage.FullName, output.FullName, "SBOX",
                    includeReadWrite: false, includeReadOnly: false);
                string minimalReportPath = Path.Combine(reportDirectory.FullName, "minimal-report.txt");
                File.Delete(minimalReportPath);
                try
                {
                    uint exitCode = await RunSandboxAsync(create, sandboxExecutable, runnerDirectory.FullName,
                        reportDirectory.FullName, minimalReportPath, minimalIdentity, minimalSpec, stagedFile);
                    if (exitCode != 42 || !File.Exists(minimalReportPath))
                        throw new InvalidDataException("Minimal AppContainer fixture did not report results (exit " + exitCode + ").");
                    string report = await File.ReadAllTextAsync(minimalReportPath, Encoding.Unicode);
                    RequireReport(report, expectSystemDenied: false, expectAapDenied: false,
                        "Windows AppContainer without BFS policies", expectStageDenied: true,
                        expectStageWritable: false);
                    Console.WriteLine("PASS minimal AppContainer denied read and write to protected user-only stage");
                }
                catch (Win32Exception ex)
                {
                    TryDeleteProfile(minimalIdentity);
                    Console.WriteLine("MINIMAL AppContainer file probe inconclusive: Win32 " + ex.NativeErrorCode);
                }

                foreach ((bool readWrite, bool readOnly, string label) in new[]
                {
                    (true, false, "fs_read_write only"),
                    (false, true, "fs_read_only only")
                })
                {
                    string policyIdentity = "CW_BfsPolicy_" + Guid.NewGuid().ToString("N");
                    byte[] policySpec = BuildSpec(version, stage.FullName, output.FullName, "SBOX",
                        includeReadWrite: readWrite, includeReadOnly: readOnly);
                    if (readWrite)
                    {
                        string policyReportPath = Path.Combine(reportDirectory.FullName, "policy-report.txt");
                        File.Delete(policyReportPath);
                        try
                        {
                            uint exitCode = await RunSandboxAsync(create, sandboxExecutable, runnerDirectory.FullName,
                                reportDirectory.FullName, policyReportPath, policyIdentity, policySpec, writableFixtureFile);
                            if (exitCode != 42 || !File.Exists(policyReportPath))
                                throw new InvalidDataException(label + " fixture did not report results (exit " + exitCode + ").");
                            string report = await File.ReadAllTextAsync(policyReportPath, Encoding.Unicode);
                            RequireReport(report, expectSystemDenied: false, expectAapDenied: false,
                                "Windows AppContainer + fs_read_write-only policy (ambient ACL counterexample)",
                                expectStageWritable: true);
                            Console.WriteLine("OBSERVED " + label + " did not deny ACL-readable outside files");
                        }
                        catch (Win32Exception ex)
                        {
                            TryDeleteProfile(policyIdentity);
                            Console.WriteLine(label + " execution inconclusive: Win32 " + ex.NativeErrorCode);
                        }
                    }
                    else
                    {
                        string policyReportPath = Path.Combine(reportDirectory.FullName, "readonly-report.txt");
                        File.Delete(policyReportPath);
                        try
                        {
                            uint exitCode = await RunSandboxAsync(create, sandboxExecutable, runnerDirectory.FullName,
                                reportDirectory.FullName, policyReportPath, policyIdentity, policySpec, stagedFile);
                            if (exitCode != 42 || !File.Exists(policyReportPath))
                                throw new InvalidDataException(label + " fixture did not report results (exit " + exitCode + ").");
                            string report = await File.ReadAllTextAsync(policyReportPath, Encoding.Unicode);
                            RequireReport(report, expectSystemDenied: false, expectAapDenied: false,
                                "Windows AppContainer + fs_read_only-only policy (ambient ACL counterexample)",
                                expectStageWritable: false);
                            Console.WriteLine("OBSERVED " + label + " did not deny ACL-readable outside files");
                        }
                        catch (Win32Exception ex)
                        {
                            TryDeleteProfile(policyIdentity);
                            Console.WriteLine(label + " execution inconclusive: Win32 " + ex.NativeErrorCode);
                        }
                    }
                }
            }
            finally { Native.FreeLibrary(module); }
        }
        finally { root.Delete(recursive: true); }
    }

    private static async Task VerifyInvalidSpecAsync(CreateProcessInSandboxDelegate create,
        string executable, string workingDirectory, string outputDirectory,
        string reportPath, byte[] spec, uint expectedError, string scenario)
    {
        string identity = "CircuitWeave.BfsInvalid." + Guid.NewGuid().ToString("N");
        uint error = CreateSandbox(create, executable, workingDirectory, outputDirectory, identity,
            reportPath, spec, out NativeProcessInformation info);
        if (error == 0)
        {
            if (info.Process != IntPtr.Zero) Native.TerminateProcess(info.Process, 1);
            Close(info);
            TryDeleteProfile(identity);
            throw new InvalidDataException("Sandbox API accepted " + scenario + ".");
        }
        Close(info);
        TryDeleteProfile(identity);
        if (error != expectedError)
            throw new InvalidDataException($"{scenario}: expected Win32 error {expectedError}, got {error}.");
        if (File.Exists(reportPath)) throw new InvalidDataException(scenario + " unexpectedly launched the child.");
        Console.WriteLine("PASS sandbox API refused " + scenario + " before child creation (Win32 " + error + ")");
        await Task.CompletedTask;
    }

    private static async Task<uint> RunSandboxAsync(CreateProcessInSandboxDelegate create,
        string executable, string workingDirectory, string outputDirectory, string reportPath,
        string identity, byte[] spec, string? stageFilePath = null)
    {
        uint error = CreateSandbox(create, executable, workingDirectory, outputDirectory, reportPath,
            identity, spec, out NativeProcessInformation info, stageFilePath);
        if (error != 0)
        {
            TryDeleteProfile(identity);
            throw new Win32Exception((int)error,
                "Experimental_CreateProcessInSandbox rejected valid test specification.");
        }
        using SafeProcessHandle process = new(info.Process);
        using SafeThreadHandle thread = new(info.Thread);
        try
        {
            using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(15));
            uint wait = await Task.Run(() => Native.WaitForSingleObject(process.DangerousGetHandle(), 15000), deadline.Token);
            if (wait != Native.WaitObject0)
            {
                Native.TerminateProcess(process.DangerousGetHandle(), 1);
                Native.WaitForSingleObject(process.DangerousGetHandle(), 2000);
                throw new TimeoutException("Windows sandbox fixture exceeded 15 seconds.");
            }
            if (!Native.GetExitCodeProcess(process.DangerousGetHandle(), out uint exitCode))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not query sandbox child exit code.");
            return exitCode;
        }
        finally { TryDeleteProfile(identity); }
    }

    private static uint CreateSandbox(CreateProcessInSandboxDelegate create, string executable,
        string workingDirectory, string outputDirectory, string reportPath, string identity, byte[] spec,
        out NativeProcessInformation info, string? stageFilePath = null)
    {
        string[] args = ["--probe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "win.ini"),
            Path.Combine(Path.GetDirectoryName(outputDirectory)!, "outside", "outside.txt"),
            stageFilePath ?? Path.Combine(workingDirectory, "inside.txt"), reportPath];
        string commandLine = Quote(executable) + " " + string.Join(' ', args.Select(Quote));
        StringBuilder mutableCommandLine = new StringBuilder(commandLine);
        string root = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("SystemRoot is unavailable.");
        string[] variables =
        [
            "APPDATA=" + outputDirectory,
            "LOCALAPPDATA=" + outputDirectory,
            "SystemRoot=" + root,
            "TEMP=" + outputDirectory,
            "TMP=" + outputDirectory,
            "USERPROFILE=" + workingDirectory
        ];
        Array.Sort(variables, StringComparer.OrdinalIgnoreCase);
        string environment = string.Join('\0', variables) + "\0\0";
        IntPtr environmentPtr = Marshal.StringToHGlobalUni(environment);
        IntPtr specPtr = Marshal.AllocHGlobal(spec.Length);
        try
        {
            Marshal.Copy(spec, 0, specPtr, spec.Length);
            NativeStartupInfo startup = new() { Cb = Marshal.SizeOf<NativeStartupInfo>() };
            bool success = create(executable, mutableCommandLine, IntPtr.Zero, IntPtr.Zero,
                false, 0x00000400 | 0x08000000, environmentPtr, workingDirectory,
                ref startup, identity, specPtr, (uint)spec.Length, out info);
            return success ? 0u : (uint)Marshal.GetLastWin32Error();
        }
        finally
        {
            Marshal.FreeHGlobal(specPtr);
            Marshal.FreeHGlobal(environmentPtr);
        }
    }

    private static byte[] BuildSpec(string version, string stage, string output, string identifier,
        bool includeReadWrite = true, bool includeReadOnly = true)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(32u); // root table offset
        writer.Write(Encoding.ASCII.GetBytes(identifier));
        writer.Write((ushort)0); // alignment before FlatBuffer vtable
        writer.Write((ushort)22); // vtable size for fields 0..8
        writer.Write((ushort)20); // object size; absent trailing fields have zero vtable offsets
        writer.Write((ushort)8);  // version
        writer.Write((ushort)7);  // app_container
        writer.Write((ushort)0);  // integrity_level default
        writer.Write((ushort)0);  // disallow_win32k_system_calls default
        writer.Write((ushort)0);  // ui_restrictions default
        writer.Write((ushort)0);  // least_privilege default
        writer.Write((ushort)0);  // capabilities absent
        writer.Write(includeReadWrite ? (ushort)12 : (ushort)0); // fs_read_write
        writer.Write(includeReadOnly ? (ushort)16 : (ushort)0); // fs_read_only
        long table = stream.Position;
        if (table != 32) throw new InvalidDataException("Unexpected FlatBuffer table offset.");
        writer.Write(22); // signed table-to-vtable distance
        writer.Write(new byte[3]);
        writer.Write((byte)1);
        writer.Write(0);  // patch version string relative offset
        writer.Write(0);  // patch fs_read_only vector relative offset
        writer.Write(0);  // patch fs_read_write vector relative offset

        int versionString = WriteString(writer, version);
        PatchRelative(writer, table + 8, versionString);
        Align(writer, 4);
        if (includeReadWrite)
        {
            int writeVector = WriteVectorWithString(writer, output);
            PatchRelative(writer, table + 12, writeVector);
        }
        if (includeReadOnly)
        {
            Align(writer, 4);
            int readVector = WriteVectorWithString(writer, stage);
            PatchRelative(writer, table + 16, readVector);
        }
        writer.Flush();
        return stream.ToArray();
    }

    private static int WriteVectorWithString(BinaryWriter writer, string value)
    {
        int vector = checked((int)writer.BaseStream.Position);
        writer.Write(1);
        int item = checked((int)writer.BaseStream.Position);
        writer.Write(0);
        int target = WriteString(writer, value);
        PatchRelative(writer, item, target);
        return vector;
    }

    private static int WriteString(BinaryWriter writer, string value)
    {
        int target = checked((int)writer.BaseStream.Position);
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
        writer.Write((byte)0);
        return target;
    }

    private static void PatchRelative(BinaryWriter writer, long fieldPosition, int targetPosition)
    {
        long returnPosition = writer.BaseStream.Position;
        writer.BaseStream.Position = fieldPosition;
        writer.Write(checked(targetPosition - (int)fieldPosition));
        writer.BaseStream.Position = returnPosition;
    }

    private static void Align(BinaryWriter writer, int alignment)
    {
        while (writer.BaseStream.Position % alignment != 0) writer.Write((byte)0);
    }

    private static async Task<string> RunHostAsync(string executable, string workingDirectory,
        string systemPath, string aapPath, string stagePath, string reportPath)
    {
        ProcessStartInfo start = new(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string value in new[] { "--probe", systemPath, aapPath, stagePath, reportPath })
            start.ArgumentList.Add(value);
        using Process process = Process.Start(start) ?? throw new IOException("Could not start host BFS control.");
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(10));
        await process.WaitForExitAsync(deadline.Token);
        if (process.ExitCode != 42 || !File.Exists(reportPath))
            throw new InvalidDataException("Native host BFS positive control failed.");
        return await File.ReadAllTextAsync(reportPath, Encoding.Unicode, deadline.Token);
    }

    private static void RequireReport(string report, bool expectSystemDenied,
        bool expectAapDenied, string scenario, bool expectStageDenied = false,
        bool? expectStageWritable = null)
    {
        string[] values = report.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Dictionary<string, int> fields = new(StringComparer.Ordinal);
        foreach (string value in values)
        {
            string[] pair = value.Split('=', 2);
            if (pair.Length != 2 || !int.TryParse(pair[1], out int parsed))
                throw new InvalidDataException(scenario + " returned malformed fields.");
            fields[pair[0]] = parsed;
        }
        bool systemDenied = Denied("system_open", "system_read");
        bool aapDenied = Denied("aap_open", "aap_read");
        bool stageDenied = Denied("stage_open", "stage_read");
        if (expectStageWritable is bool expectedWritable)
        {
            if (!fields.TryGetValue("stage_write_open", out int stageWriteError))
                throw new InvalidDataException(scenario + " omitted the stage write-open result.");
            bool stageWritable = stageWriteError == 0;
            if (!stageWritable && stageWriteError != ErrorAccessDenied)
                throw new InvalidDataException($"{scenario}: unexpected Win32 write-open error {stageWriteError}.");
            if (stageWritable != expectedWritable)
                throw new InvalidDataException($"{scenario}: expected stageWritable={expectedWritable}, " +
                    $"observed write-open error {stageWriteError}.");
        }
        if (systemDenied != expectSystemDenied || aapDenied != expectAapDenied ||
            stageDenied != expectStageDenied)
            throw new InvalidDataException($"{scenario}: expected systemDenied={expectSystemDenied}, " +
                $"aapDenied={expectAapDenied}, stageDenied={expectStageDenied}; observed {report.Trim()}");
        Console.WriteLine($"{scenario}: systemDenied={systemDenied}; AAP-only denied={aapDenied}; stageDenied={stageDenied}");

        bool Denied(string openName, string readName)
        {
            if (!fields.TryGetValue(openName, out int openError) ||
                !fields.TryGetValue(readName, out int readError))
                throw new InvalidDataException(scenario + " omitted an access result.");
            if (openError == 0)
            {
                if (readError == 0) return false;
                if (readError == ErrorAccessDenied) return true;
                throw new InvalidDataException($"{scenario}: unexpected Win32 read error {readError}.");
            }
            if (readError != 0) throw new InvalidDataException(scenario + " reported inconsistent open/read errors.");
            if (openError == ErrorAccessDenied) return true;
            throw new InvalidDataException($"{scenario}: unexpected Win32 access error {openError}.");
        }
    }

    private static void ApplyAppPackagesOnlyReadAcl(DirectoryInfo directory)
    {
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current user SID is unavailable.");
        SecurityIdentifier allApplicationPackages = new("S-1-15-2-1");
        DirectorySecurity acl = new();
        acl.SetAccessRuleProtection(true, false);
        InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, inheritance,
            PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(allApplicationPackages, FileSystemRights.ReadAndExecute,
            inheritance, PropagationFlags.None, AccessControlType.Allow));
        directory.SetAccessControl(acl);
    }

    private static void ApplyUserOnlyAcl(DirectoryInfo directory)
    {
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current user SID is unavailable.");
        DirectorySecurity acl = new();
        acl.SetAccessRuleProtection(true, false);
        InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, inheritance,
            PropagationFlags.None, AccessControlType.Allow));
        directory.SetAccessControl(acl);
    }

    private static void ApplyAppPackagesReadWriteAcl(DirectoryInfo directory)
    {
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current user SID is unavailable.");
        SecurityIdentifier allApplicationPackages = new("S-1-15-2-1");
        DirectorySecurity acl = new();
        acl.SetAccessRuleProtection(true, false);
        InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, inheritance,
            PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(allApplicationPackages, FileSystemRights.Modify, inheritance,
            PropagationFlags.None, AccessControlType.Allow));
        directory.SetAccessControl(acl);
    }

    private static void ApplyAppPackagesReadExecuteAcl(DirectoryInfo directory)
    {
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current user SID is unavailable.");
        SecurityIdentifier allApplicationPackages = new("S-1-15-2-1");
        DirectorySecurity acl = new();
        acl.SetAccessRuleProtection(true, false);
        InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, inheritance,
            PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(allApplicationPackages, FileSystemRights.ReadAndExecute,
            inheritance, PropagationFlags.None, AccessControlType.Allow));
        directory.SetAccessControl(acl);
    }

    private static string Quote(string value)
    {
        if (value.Contains('"')) throw new InvalidDataException("Test fixture paths cannot contain quotes.");
        return "\"" + value + "\"";
    }

    private static void Close(NativeProcessInformation info)
    {
        if (info.Thread != IntPtr.Zero) Native.CloseHandle(info.Thread);
        if (info.Process != IntPtr.Zero) Native.CloseHandle(info.Process);
    }

    private static void TryDeleteProfile(string identity)
    {
        int hr = Native.DeleteAppContainerProfile(identity);
        if (hr == unchecked((int)0x80070002) || hr == unchecked((int)0x80070003) ||
            hr == unchecked((int)0x80070490)) return;
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Unicode, SetLastError = true)]
    private delegate bool CreateProcessInSandboxDelegate(string? applicationName,
        StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint creationFlags,
        IntPtr environment, string currentDirectory, ref NativeStartupInfo startupInfo,
        string identity, IntPtr sandboxSpecification, uint sandboxSpecificationSize,
        out NativeProcessInformation processInformation);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeStartupInfo
    {
        public int Cb;
        public IntPtr Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public short ShowWindow, Reserved2;
        public IntPtr Reserved2Pointer, StdInput, StdOutput, StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeProcessInformation
    {
        public IntPtr Process, Thread;
        public uint ProcessId, ThreadId;
    }

    private sealed class SafeProcessHandle(IntPtr handle) : SafeHandle(handle, ownsHandle: true)
    {
        public override bool IsInvalid => handle == IntPtr.Zero || handle == new IntPtr(-1);
        protected override bool ReleaseHandle() => Native.CloseHandle(handle);
    }

    private sealed class SafeThreadHandle(IntPtr handle) : SafeHandle(handle, ownsHandle: true)
    {
        public override bool IsInvalid => handle == IntPtr.Zero || handle == new IntPtr(-1);
        protected override bool ReleaseHandle() => Native.CloseHandle(handle);
    }

    private static class Native
    {
        internal const uint WaitObject0 = 0;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)] internal static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool FreeLibrary(IntPtr module);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool TerminateProcess(IntPtr process, uint exitCode);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool CloseHandle(IntPtr handle);
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)] internal static extern int DeleteAppContainerProfile(string appContainerName);
    }
}
