using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Microsoft.Win32;

// Explicitly invoked experiment only; this is not the production broker.
internal static class RestrictedTokenProbe
{
    public static void Run(string? executable = null, string? expectedSha256 = null, bool includeRestrictedCode = false, bool control = false, bool keepPrivileges = false, bool interactive = false, bool users = false, bool systemControl = false)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        RunWindows(executable, expectedSha256, includeRestrictedCode, control, keepPrivileges, interactive, users, systemControl);
    }

    [SupportedOSPlatform("windows")]
    private static void RunWindows(string? executable, string? expectedSha256, bool includeRestrictedCode, bool control, bool keepPrivileges, bool interactive, bool users, bool systemControl)
    {
        var root = Directory.CreateTempSubdirectory("cw-restricted-probe-");
        var allowed = Path.Combine(root.FullName, "allowed.txt");
        var ordinary = Path.Combine(root.FullName, "ordinary.txt");
        var copiedExecutable = Path.Combine(root.FullName, systemControl ? "where.exe" : "slang-server.exe");
        var sid = new SecurityIdentifier($"S-1-5-21-{Random.Shared.Next(100000, int.MaxValue)}-{Random.Shared.Next(100000, int.MaxValue)}-{Random.Shared.Next(100000, int.MaxValue)}-1001");
        var bytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(bytes, 0);
        var sidMemory = Marshal.AllocHGlobal(bytes.Length);
        var codeBytes = new byte[new SecurityIdentifier("S-1-5-12").BinaryLength];
        new SecurityIdentifier("S-1-5-12").GetBinaryForm(codeBytes, 0);
        var codeMemory = Marshal.AllocHGlobal(codeBytes.Length);
        var interactiveSid = new SecurityIdentifier("S-1-5-4");
        var interactiveBytes = new byte[interactiveSid.BinaryLength];
        interactiveSid.GetBinaryForm(interactiveBytes, 0);
        var interactiveMemory = Marshal.AllocHGlobal(interactiveBytes.Length);
        var usersSid = new SecurityIdentifier("S-1-5-32-545");
        var usersBytes = new byte[usersSid.BinaryLength];
        usersSid.GetBinaryForm(usersBytes, 0);
        var usersMemory = Marshal.AllocHGlobal(usersBytes.Length);
        var entries = Marshal.AllocHGlobal(Marshal.SizeOf<SidAndAttributes>() * 4);
        try
        {
            File.WriteAllText(allowed, "probe");
            File.WriteAllText(ordinary, "probe");
            var rootAcl = root.GetAccessControl();
            rootAcl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            root.SetAccessControl(rootAcl);
            if (executable is not null)
            {
                if (!string.Equals(Path.GetFileName(executable), systemControl ? "where.exe" : "slang-server.exe", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Select the expected executable explicitly.");
                var data = File.ReadAllBytes(executable);
                if (!string.Equals(Convert.ToHexString(SHA256.HashData(data)), expectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Executable digest mismatch.");
                File.WriteAllBytes(copiedExecutable, data);
                var executableAcl = new FileInfo(copiedExecutable).GetAccessControl();
                executableAcl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
                new FileInfo(copiedExecutable).SetAccessControl(executableAcl);
            }
            var acl = new FileInfo(allowed).GetAccessControl();
            acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.Read, AccessControlType.Allow));
            new FileInfo(allowed).SetAccessControl(acl);
            Marshal.Copy(bytes, 0, sidMemory, bytes.Length);
            Marshal.Copy(codeBytes, 0, codeMemory, codeBytes.Length);
            Marshal.Copy(interactiveBytes, 0, interactiveMemory, interactiveBytes.Length);
            Marshal.Copy(usersBytes, 0, usersMemory, usersBytes.Length);
            Marshal.StructureToPtr(new SidAndAttributes { Sid = sidMemory }, entries, false);
            Marshal.StructureToPtr(new SidAndAttributes { Sid = codeMemory },
                IntPtr.Add(entries, Marshal.SizeOf<SidAndAttributes>()), false);
            Marshal.StructureToPtr(new SidAndAttributes { Sid = interactiveMemory },
                IntPtr.Add(entries, Marshal.SizeOf<SidAndAttributes>() * 2), false);
            Marshal.StructureToPtr(new SidAndAttributes { Sid = usersMemory },
                IntPtr.Add(entries, Marshal.SizeOf<SidAndAttributes>() * 3), false);
            if (!OpenProcessToken(GetCurrentProcess(), 0x0001 | 0x0002 | 0x0008 | 0x0080 | 0x0100, out var token))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            using (token)
            {
                if (!CreateRestrictedToken(token, keepPrivileges ? 0u : 1u, 0, IntPtr.Zero, 0, IntPtr.Zero,
                    users ? 4u : interactive ? 3u : includeRestrictedCode ? 2u : 1u, entries, out var restrictedToken))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                using (restrictedToken)
                {
                    var systemFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "win.ini");
                    var systemDll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "ntdll.dll");
                    var result = WindowsIdentity.RunImpersonated(restrictedToken, () =>
                        (Read(allowed), Read(ordinary), Read(systemFile), Read(systemDll)));
                    Console.WriteLine($"Restricted SID file read: explicitly granted={result.Item1}, ordinary={result.Item2}, Windows win.ini={result.Item3}, ntdll.dll={result.Item4}");
                    foreach (var directory in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                        Environment.GetFolderPath(Environment.SpecialFolder.System), root.FullName })
                    {
                        var permitted = WindowsIdentity.RunImpersonated(restrictedToken, () => CanList(directory));
                        Console.WriteLine($"Restricted directory list {directory}: {permitted}");
                    }
                    foreach (var key in new[] { @"SYSTEM\CurrentControlSet\Control\Session Manager",
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\KnownDLLs",
                        @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows" })
                    {
                        var normal = CanOpenRegistry(key);
                        var limited = WindowsIdentity.RunImpersonated(restrictedToken, () => CanOpenRegistry(key));
                        Console.WriteLine($"Registry HKLM\\{key}: normal={normal}, restricted={limited}");
                    }
                    var normalGui = OpenGuiObjects();
                    var restrictedGui = WindowsIdentity.RunImpersonated(restrictedToken, OpenGuiObjects);
                    Console.WriteLine($"WinSta0/Desktop default access (Win32 errors, 0=opened): normal={normalGui}, restricted={restrictedGui}");
                    var normalSection = OpenKnownDll();
                    var restrictedSection = WindowsIdentity.RunImpersonated(restrictedToken, OpenKnownDll);
                    Console.WriteLine($"KnownDll ntdll section open: normal=0x{normalSection:X8}, restricted=0x{restrictedSection:X8}");
                    foreach (var dll in new[] { "kernel32.dll", "kernelbase.dll", "user32.dll", "advapi32.dll", "ucrtbase.dll" })
                    {
                        var normal = OpenKnownDll(dll);
                        var limited = WindowsIdentity.RunImpersonated(restrictedToken, () => OpenKnownDll(dll));
                        Console.WriteLine($"KnownDll {dll}: normal=0x{normal:X8}, restricted=0x{limited:X8}");
                    }
                    PrintKnownDllAcl();
                    Console.WriteLine("Individual access checks only: AppContainer composition and server behavior are not tested.");
                    if (executable is not null) ProbeProcess(control ? token : restrictedToken, copiedExecutable, root.FullName,
                        systemControl ? "/?" : "--version");
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(sidMemory);
            Marshal.FreeHGlobal(codeMemory);
            Marshal.FreeHGlobal(interactiveMemory);
            Marshal.FreeHGlobal(usersMemory);
            Marshal.FreeHGlobal(entries);
            File.Delete(allowed);
            File.Delete(ordinary);
            File.Delete(copiedExecutable);
            root.Delete();
        }
    }

    [SupportedOSPlatform("windows")]
    private static void ProbeProcess(SafeAccessTokenHandle token, string executable, string workingDirectory, string argument)
    {
        var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Flags = 1, ShowWindow = 0 };
        if (!CreateProcessAsUser(token, executable, new StringBuilder("\"" + executable + "\" " + argument),
            IntPtr.Zero, IntPtr.Zero, false, 0x08000002, IntPtr.Zero, workingDirectory, ref startup, out var process))
        {
            Console.WriteLine($"Restricted process creation failed: Win32 error {Marshal.GetLastWin32Error()}");
            return;
        }
        try
        {
            var events = Marshal.AllocHGlobal(256);
            try
            {
                var deadline = Environment.TickCount64 + 10000;
                var exited = false;
                while (Environment.TickCount64 < deadline && !exited)
                {
                    if (!WaitForDebugEvent(events, 250)) continue;
                    var kind = Marshal.ReadInt32(events);
                    var processId = Marshal.ReadInt32(events, 4);
                    var threadId = Marshal.ReadInt32(events, 8);
                    var continueStatus = 0x00010002u;
                    if (kind == 1)
                    {
                        var exception = unchecked((uint)Marshal.ReadInt32(events, 16));
                        Console.WriteLine($"Debug exception: 0x{exception:X8}");
                        if (exception != 0x80000003) continueStatus = 0x80010001;
                    }
                    if (kind is 3 or 6)
                    {
                        var file = Marshal.ReadIntPtr(events, 16);
                        if (file != IntPtr.Zero && file != new IntPtr(-1))
                        {
                            var path = new StringBuilder(1024);
                            var length = GetFinalPathNameByHandle(file, path, path.Capacity, 0);
                            Console.WriteLine($"Debug image event {kind}: " + (length is > 0 and < 1024 ? path.ToString() : "<unavailable>"));
                            CloseHandle(file);
                        }
                    }
                    if (kind == 5)
                    {
                        Console.WriteLine($"Restricted process exit code: 0x{unchecked((uint)Marshal.ReadInt32(events, 16)):X8}");
                        exited = true;
                    }
                    if (!ContinueDebugEvent(processId, threadId, continueStatus))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                if (!exited)
                {
                    TerminateProcess(process.Process, 1);
                    Console.WriteLine("Restricted process timed out and was terminated.");
                }
                if (WaitForSingleObject(process.Process, 5000) != 0)
                    throw new IOException("Restricted process did not terminate within the cleanup deadline.");
            }
            finally { Marshal.FreeHGlobal(events); }
        }
        finally { CloseHandle(process.Thread); CloseHandle(process.Process); }
    }

    private static bool Read(string path)
    {
        try { using var file = File.OpenRead(path); return file.ReadByte() >= 0; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static bool CanList(string path)
    {
        try { using var entries = Directory.EnumerateFileSystemEntries(path).GetEnumerator(); _ = entries.MoveNext(); return true; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static string OpenGuiObjects()
    {
        var station = OpenWindowStation("WinSta0", false, 0x0001 | 0x0002);
        var stationError = station == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
        if (station != IntPtr.Zero) CloseWindowStation(station);
        var desktop = OpenDesktop("Default", 0, false, 0x0001 | 0x0002 | 0x0080);
        var desktopError = desktop == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
        if (desktop != IntPtr.Zero) CloseDesktop(desktop);
        return $"station:{stationError},desktop:{desktopError}";
    }

    [SupportedOSPlatform("windows")]
    private static bool CanOpenRegistry(string path)
    {
        try { using var key = Registry.LocalMachine.OpenSubKey(path); return key is not null; }
        catch (System.Security.SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static uint OpenKnownDll()
        => OpenKnownDll("ntdll.dll");

    private static uint OpenKnownDll(string name)
        => WithKnownDll(0x0004 | 0x0008, _ => { }, name);

    [SupportedOSPlatform("windows")]
    private static void PrintKnownDllAcl()
    {
        var status = WithKnownDll(0x00020000, handle =>
        {
            _ = NtQuerySecurityObject(handle, 4, IntPtr.Zero, 0, out var required);
            if (required is 0 or > 65536) throw new InvalidDataException("Invalid security descriptor size.");
            var buffer = Marshal.AllocHGlobal((int)required);
            try
            {
                var query = NtQuerySecurityObject(handle, 4, buffer, required, out _);
                if (query != 0) throw new InvalidOperationException($"NtQuerySecurityObject returned 0x{query:X8}.");
                var bytes = new byte[required];
                Marshal.Copy(buffer, bytes, 0, bytes.Length);
                var descriptor = new RawSecurityDescriptor(bytes, 0);
                Console.WriteLine("KnownDll ntdll DACL: " + (descriptor.DiscretionaryAcl is null ? "null" :
                    string.Join("; ", descriptor.DiscretionaryAcl.OfType<CommonAce>().Select(ace =>
                        $"{ace.AceQualifier} {ace.SecurityIdentifier.Value} 0x{ace.AccessMask:X8}"))));
            }
            finally { Marshal.FreeHGlobal(buffer); }
        });
        if (status != 0) Console.WriteLine($"KnownDll DACL open returned 0x{status:X8}");
    }

    private static uint WithKnownDll(uint access, Action<IntPtr> onSuccess, string dll = "ntdll.dll")
    {
        var name = @"\KnownDlls\" + dll;
        var nameBuffer = Marshal.StringToHGlobalUni(name);
        var namePointer = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
        try
        {
            Marshal.StructureToPtr(new UnicodeString { Length = (ushort)(name.Length * 2),
                MaximumLength = (ushort)((name.Length + 1) * 2), Buffer = nameBuffer }, namePointer, false);
            var attributes = new ObjectAttributes { Length = Marshal.SizeOf<ObjectAttributes>(),
                ObjectName = namePointer, Attributes = 0x40 };
            var status = NtOpenSection(out var handle, access, ref attributes);
            if (status == 0) { try { onSuccess(handle); } finally { CloseHandle(handle); } }
            return status;
        }
        finally { Marshal.FreeHGlobal(namePointer); Marshal.FreeHGlobal(nameBuffer); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SidAndAttributes { public IntPtr Sid; public uint Attributes; }
    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString { public ushort Length, MaximumLength; public IntPtr Buffer; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        public int Length; public IntPtr RootDirectory, ObjectName; public uint Attributes;
        public IntPtr SecurityDescriptor, SecurityQualityOfService;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size; public string? Reserved, Desktop, Title; public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public short ShowWindow, Reserved2; public IntPtr Reserved2Pointer, StdInput, StdOutput, StdError;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation { public IntPtr Process, Thread; public int ProcessId, ThreadId; }
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CreateRestrictedToken(SafeAccessTokenHandle token, uint flags,
        uint disableCount, IntPtr disable, uint deleteCount, IntPtr delete,
        uint restrictCount, IntPtr restrict, out SafeAccessTokenHandle result);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessAsUser(SafeAccessTokenHandle token, string application, StringBuilder command,
        IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment,
        string currentDirectory, ref StartupInfo startup, out ProcessInformation information);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr process, uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool WaitForDebugEvent(IntPtr debugEvent, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ContinueDebugEvent(int processId, int threadId, uint status);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(IntPtr file, StringBuilder path, int capacity, uint flags);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("ntdll.dll")] private static extern uint NtOpenSection(out IntPtr handle, uint access, ref ObjectAttributes attributes);
    [DllImport("ntdll.dll")] private static extern uint NtQuerySecurityObject(IntPtr handle, uint information,
        IntPtr descriptor, uint length, out uint required);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenWindowStation(string name, bool inherit, uint access);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseWindowStation(IntPtr station);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenDesktop(string name, uint flags, bool inherit, uint access);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseDesktop(IntPtr desktop);
}
