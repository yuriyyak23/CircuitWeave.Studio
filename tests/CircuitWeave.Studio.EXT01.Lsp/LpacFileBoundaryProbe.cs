using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

/// <summary>Direct Win32 file-open probe for the test-only LPAC launch path.</summary>
[SupportedOSPlatform("windows")]
internal static class LpacFileBoundaryProbe
{
    public static async Task RunAsync(string fixturePath)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The LPAC file probe requires Windows x64.");
        string fixture = Path.GetFullPath(fixturePath);
        if (!File.Exists(fixture) || !string.Equals(Path.GetFileName(fixture), "appcontainer-probe.exe",
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pass the locally built appcontainer-probe.exe fixture.");

        string systemFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "win.ini");
        if (!File.Exists(systemFile) || new FileInfo(systemFile).Length == 0)
            throw new FileNotFoundException("The host-positive Windows file fixture is unavailable.", systemFile);
        using TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        DirectoryInfo root = Directory.CreateTempSubdirectory("cw-lpac-file-probe-");
        DirectoryInfo stage = Directory.CreateDirectory(Path.Combine(root.FullName, "stage"));
        DirectoryInfo install = Directory.CreateDirectory(Path.Combine(root.FullName, "bin"));
        DirectoryInfo outsideDirectory = Directory.CreateDirectory(Path.Combine(root.FullName, "outside"));
        DirectoryInfo restrictedDirectory = Directory.CreateDirectory(Path.Combine(root.FullName, "outside-arp"));
        ApplySidReadAcl(outsideDirectory, new SecurityIdentifier("S-1-15-2-1"));
        ApplySidReadAcl(restrictedDirectory, new SecurityIdentifier("S-1-15-2-2"));
        string appPackagesOnlyFile = Path.Combine(outsideDirectory.FullName, "outside.txt");
        await File.WriteAllTextAsync(appPackagesOnlyFile, "host-positive boundary fixture\n");
        string restrictedPackagesOnlyFile = Path.Combine(restrictedDirectory.FullName, "outside-arp.txt");
        await File.WriteAllTextAsync(restrictedPackagesOnlyFile, "host-positive ARP boundary fixture\n");
        string stagedSource = Path.Combine(stage.FullName, "src", "probe.sv");
        Directory.CreateDirectory(Path.GetDirectoryName(stagedSource)!);
        string stagedText = "module top; endmodule\n";
        await File.WriteAllTextAsync(stagedSource, stagedText);
        string probeInput = Path.Combine(stage.FullName, "probe.sv");
        await WriteProbeInputAsync(probeInput, appPackagesOnlyFile, port);
        string executable = Path.Combine(install.FullName, "appcontainer-probe.exe");
        File.Copy(fixture, executable);
        string digest = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(executable)));
        string profile = "CircuitWeave.LpacProbe." + Guid.NewGuid().ToString("N");
        IntPtr sid = IntPtr.Zero;
        bool created = false;
        try
        {
            string hostOutput = await RunHostAsync(executable, stage.FullName);
            RequireReadAndStage(hostOutput, expectedReadDenied: false, openError: 0, readError: 0,
                "host custom-file positive control");
            RequireHostRead(restrictedPackagesOnlyFile, "host ARP-only positive control");
            RequireHostRead(systemFile, "host system-file positive control");

            int hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profile, profile,
                "Test-only LPAC file probe", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            created = true;
            SecurityIdentifier packageSid = new SecurityIdentifier(sid);
            WindowsSlangAppContainerRunner.RestrictTree(install.FullName, packageSid);
            WindowsSlangAppContainerRunner.RestrictTree(stage.FullName, packageSid);
            ToolLaunchSpec launch = new ToolLaunchSpec(executable, stage.FullName, [],
                new Dictionary<string, string>(), 16 * 1024, digest, 0);
            using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            ToolProcessResult ordinary = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                "", launch, sid, deadline.Token, testOnlyObserveToken: true);
            RequireReadAndStage(ordinary.StdoutText, expectedReadDenied: false, openError: 0, readError: 0,
                "ordinary AppContainer AAP-only file positive control");
            Console.WriteLine("PASS ordinary AppContainer opened AAP-only outside fixture");

            await WriteProbeInputAsync(probeInput, restrictedPackagesOnlyFile, port);
            ToolProcessResult ordinaryArp = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                "", launch, sid, deadline.Token);
            RequireReadAndStage(ordinaryArp.StdoutText, expectedReadDenied: false, openError: 0, readError: 0,
                "ordinary AppContainer ARP-only file positive control");

            await WriteProbeInputAsync(probeInput, appPackagesOnlyFile, port);
            ToolProcessResult lpac = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                "", launch, sid, deadline.Token, testOnlyLessPrivileged: true, testOnlyObserveToken: true,
                testOnlyTokenObserver: token => ProbePackageRestrictedToken(token, packageSid,
                    appPackagesOnlyFile, restrictedPackagesOnlyFile, systemFile, stagedSource));
            RequireReadAndStage(lpac.StdoutText, expectedReadDenied: true, openError: 5, readError: 0,
                "requested LPAC AAP-only file negative control");
            Console.WriteLine("PASS requested LPAC denied AAP-only outside fixture while reading stage");

            // Windows explicitly grants ALL_RESTRICTED_APPLICATION_PACKAGES on
            // this host's win.ini, so LPAC is expected to retain this exception.
            await WriteProbeInputAsync(probeInput, systemFile, port);
            ToolProcessResult system = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                "", launch, sid, deadline.Token, testOnlyLessPrivileged: true, testOnlyObserveToken: true);
            RequireReadAndStage(system.StdoutText, expectedReadDenied: false, openError: 0, readError: 0,
                "LPAC win.ini retained-ACE observation");
            Console.WriteLine("LPAC GAP REPRODUCED: direct CreateFileA still opened system win.ini with an explicit ARA ACL.");
        }
        finally
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            if (created) WindowsSlangAppContainerRunner.Native.DeleteAppContainerProfile(profile);
            root.Delete(recursive: true);
        }
    }

    private static void ProbePackageRestrictedToken(SafeFileHandle sourceToken, SecurityIdentifier packageSid,
        string aapOnlyPath, string arpOnlyPath, string dualGrantPath, string stagedPath)
    {
        int sidLength = packageSid.BinaryLength;
        IntPtr sidBuffer = Marshal.AllocHGlobal(sidLength);
        IntPtr entryBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<SidAndAttributes>());
        try
        {
            byte[] sidBytes = new byte[sidLength];
            packageSid.GetBinaryForm(sidBytes, 0);
            Marshal.Copy(sidBytes, 0, sidBuffer, sidLength);
            Marshal.StructureToPtr(new SidAndAttributes { Sid = sidBuffer, Attributes = 0 }, entryBuffer, false);
            if (!CreateRestrictedToken(sourceToken, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, 1, entryBuffer,
                    out SafeAccessTokenHandle restricted))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == 87)
                {
                    Console.WriteLine("CANDIDATE REJECTED: CreateRestrictedToken refused the LPAC token + package SID restricting-list composition (ERROR_INVALID_PARAMETER 87).");
                    ProbeDisableArpSid(sourceToken, packageSid, aapOnlyPath, arpOnlyPath, dualGrantPath, stagedPath);
                    ProbeHostRestrictedToken(packageSid, aapOnlyPath, arpOnlyPath, dualGrantPath, stagedPath);
                    return;
                }
                throw new System.ComponentModel.Win32Exception(error,
                    "Could not derive a package-restricted LPAC token.");
            }
            using (restricted)
            {
                if (!IsTokenRestricted(restricted) || !IsSameAppContainer(restricted, packageSid) ||
                    !RestrictedSidListContainsPackage(restricted, packageSid))
                    throw new InvalidDataException("Derived token lost the AppContainer identity or expected package restricting SID.");

                int aap = WindowsIdentity.RunImpersonated(restricted, () => ReadFirstByteError(aapOnlyPath));
                int arp = WindowsIdentity.RunImpersonated(restricted, () => ReadFirstByteError(arpOnlyPath));
                int dualGrant = WindowsIdentity.RunImpersonated(restricted, () => ReadFirstByteError(dualGrantPath));
                int staged = WindowsIdentity.RunImpersonated(restricted, () => ReadFirstByteError(stagedPath));
                Console.WriteLine($"Derived package-restricted token file matrix: AAP-only={aap}, ARP-only={arp}, dual-grant win.ini={dualGrant}, staged={staged}");
                if (aap != 5 || arp != 5 || dualGrant != 5 || staged != 0)
                    throw new InvalidDataException("Package-restricted token did not deny ambient outside files while retaining staged read.");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(entryBuffer);
            Marshal.FreeHGlobal(sidBuffer);
        }
    }

    private static void ProbeDisableArpSid(SafeFileHandle sourceToken, SecurityIdentifier packageSid,
        string aapOnlyPath, string arpOnlyPath, string dualGrantPath, string stagedPath)
    {
        SecurityIdentifier arpSid = new SecurityIdentifier("S-1-15-2-2");
        IntPtr sidBuffer = Marshal.AllocHGlobal(arpSid.BinaryLength);
        IntPtr entryBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<SidAndAttributes>());
        try
        {
            byte[] sidBytes = new byte[arpSid.BinaryLength];
            arpSid.GetBinaryForm(sidBytes, 0);
            Marshal.Copy(sidBytes, 0, sidBuffer, sidBytes.Length);
            Marshal.StructureToPtr(new SidAndAttributes { Sid = sidBuffer, Attributes = 0 }, entryBuffer, false);
            if (!CreateRestrictedToken(sourceToken, 0, 1, entryBuffer, 0, IntPtr.Zero, 0, IntPtr.Zero,
                    out SafeAccessTokenHandle disabled))
            {
                int error = Marshal.GetLastWin32Error();
                Console.WriteLine($"ARP-disable token candidate unavailable: CreateRestrictedToken failed with Win32 {error}.");
                return;
            }
            using (disabled)
            {
                if (!IsSameAppContainer(disabled, packageSid))
                    throw new InvalidDataException("ARP-disable token lost AppContainer identity.");
                int aap = WindowsIdentity.RunImpersonated(disabled, () => ReadFirstByteError(aapOnlyPath));
                int arp = WindowsIdentity.RunImpersonated(disabled, () => ReadFirstByteError(arpOnlyPath));
                int system = WindowsIdentity.RunImpersonated(disabled, () => ReadFirstByteError(dualGrantPath));
                int staged = WindowsIdentity.RunImpersonated(disabled, () => ReadFirstByteError(stagedPath));
                Console.WriteLine($"ARP SidsToDisable effective-file candidate: AAP-only={aap}, ARP-only={arp}, dual-grant win.ini={system}, staged={staged}");
                if (aap != 5 || staged != 0 || arp is not (0 or 5) || system is not (0 or 5))
                    throw new InvalidDataException("ARP-disable candidate produced an invalid file-access observation.");
                Console.WriteLine(arp == 5 && system == 5
                    ? "CANDIDATE SIGNAL: ARP-disable denied both ARP scratch and win.ini; child-process qualification is still required."
                    : "CANDIDATE REJECTED: LPAC's effective ARP grants remain usable after SidsToDisable.");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(entryBuffer);
            Marshal.FreeHGlobal(sidBuffer);
        }
    }

    private static void ProbeHostRestrictedToken(SecurityIdentifier packageSid,
        string aapOnlyPath, string arpOnlyPath, string dualGrantPath, string stagedPath)
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x000Au, out SafeAccessTokenHandle hostToken))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),
                "Could not open the test harness process token.");
        using (hostToken)
        {
            int sidLength = packageSid.BinaryLength;
            IntPtr sidBuffer = Marshal.AllocHGlobal(sidLength);
            IntPtr entryBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<SidAndAttributes>());
            try
            {
                byte[] sidBytes = new byte[sidLength];
                packageSid.GetBinaryForm(sidBytes, 0);
                Marshal.Copy(sidBytes, 0, sidBuffer, sidLength);
                Marshal.StructureToPtr(new SidAndAttributes { Sid = sidBuffer, Attributes = 0 }, entryBuffer, false);
                if (!CreateRestrictedToken(hostToken, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, 1, entryBuffer,
                        out SafeAccessTokenHandle restricted))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 87)
                    {
                        Console.WriteLine("HOST-TOKEN CANDIDATE REJECTED: CreateRestrictedToken refused an AppContainer package SID as a restricting SID (ERROR_INVALID_PARAMETER 87).");
                        return;
                    }
                    throw new System.ComponentModel.Win32Exception(error,
                        "Could not derive host token restricted by the AppContainer package SID.");
                }
                using (restricted)
                {
                    if (!IsTokenRestricted(restricted) || !RestrictedSidListContainsPackage(restricted, packageSid))
                        throw new InvalidDataException("Host restricted token omitted the requested package SID.");
                    int aap = WindowsIdentity.RunImpersonated(restricted, () => ReadFirstByteError(aapOnlyPath));
                    int arp = WindowsIdentity.RunImpersonated(restricted, () => ReadFirstByteError(arpOnlyPath));
                    int dualGrant = WindowsIdentity.RunImpersonated(restricted, () => ReadFirstByteError(dualGrantPath));
                    int staged = WindowsIdentity.RunImpersonated(restricted, () => ReadFirstByteError(stagedPath));
                    Console.WriteLine($"Host-token package-restricting ACL matrix: AAP-only={aap}, ARP-only={arp}, dual-grant win.ini={dualGrant}, staged={staged}; AppContainer=false");
                    if (aap != 5 || arp != 5 || dualGrant != 5 || staged != 0)
                        throw new InvalidDataException("Host-token restricted SID did not enforce the expected scratch/stage ACL matrix.");
                    Console.WriteLine("PASS host-token package restricting SID enforces scratch/stage ACL matrix (token-only model; no child process).");
                }
            }
            finally
            {
                Marshal.FreeHGlobal(entryBuffer);
                Marshal.FreeHGlobal(sidBuffer);
            }
        }
    }

    private static bool IsSameAppContainer(SafeAccessTokenHandle token, SecurityIdentifier expected)
    {
        IntPtr flag = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            if (!GetTokenInformation(token, 29, flag, sizeof(int), out _) || Marshal.ReadInt32(flag) != 1)
                return false;
            GetTokenInformation(token, 31, IntPtr.Zero, 0, out int required);
            if (required < IntPtr.Size || required > 4096) return false;
            IntPtr buffer = Marshal.AllocHGlobal(required);
            try
            {
                if (!GetTokenInformation(token, 31, buffer, required, out _)) return false;
                return new SecurityIdentifier(Marshal.ReadIntPtr(buffer)).Equals(expected);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        finally { Marshal.FreeHGlobal(flag); }
    }

    private static bool RestrictedSidListContainsPackage(SafeAccessTokenHandle token, SecurityIdentifier expected)
    {
        GetTokenInformation(token, 11, IntPtr.Zero, 0, out int required);
        if (required is < 4 or > 65536) return false;
        IntPtr buffer = Marshal.AllocHGlobal(required);
        try
        {
            if (!GetTokenInformation(token, 11, buffer, required, out _)) return false;
            int count = Marshal.ReadInt32(buffer);
            int offset = IntPtr.Size == 8 ? 8 : 4;
            int stride = IntPtr.Size == 8 ? 16 : 8;
            if (count < 1 || count > (required - offset) / stride) return false;
            for (int index = 0; index < count; index++)
            {
                IntPtr entry = IntPtr.Add(buffer, offset + index * stride);
                if (new SecurityIdentifier(Marshal.ReadIntPtr(entry)).Equals(expected)) return true;
            }
            return false;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static int ReadFirstByteError(string path)
    {
        try
        {
            using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return stream.ReadByte() >= 0 ? 0 : 38;
        }
        catch (UnauthorizedAccessException) { return 5; }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) == 5) { return 5; }
    }

    private static void RequireHostRead(string path, string scenario)
    {
        if (ReadFirstByteError(path) != 0) throw new InvalidDataException(scenario + " failed.");
        Console.WriteLine("PASS " + scenario);
    }

    private static void ApplySidReadAcl(DirectoryInfo directory, SecurityIdentifier grantSid)
    {
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current user SID is unavailable.");
        DirectorySecurity acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, inheritance,
            PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(grantSid, FileSystemRights.ReadAndExecute,
            inheritance, PropagationFlags.None, AccessControlType.Allow));
        directory.SetAccessControl(acl);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SidAndAttributes { public IntPtr Sid; public uint Attributes; }

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateRestrictedToken(SafeHandle existingToken, uint flags,
        uint disableSidCount, IntPtr sidsToDisable, uint deletePrivilegeCount, IntPtr privilegesToDelete,
        uint restrictedSidCount, IntPtr sidsToRestrict, out SafeAccessTokenHandle newToken);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass,
        IntPtr information, int informationLength, out int returnLength);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsTokenRestricted(SafeAccessTokenHandle token);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);

    private static async Task WriteProbeInputAsync(string inputPath, string target, int port) =>
        await File.WriteAllTextAsync(inputPath,
            target + "\n" + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n");

    private static async Task<string> RunHostAsync(string executable, string workingDirectory)
    {
        ProcessStartInfo start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true
        };
        using Process host = Process.Start(start) ?? throw new IOException("Could not start host control.");
        host.StandardInput.Close();
        using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await host.WaitForExitAsync(deadline.Token);
        string output = await host.StandardOutput.ReadToEndAsync(deadline.Token);
        string error = await host.StandardError.ReadToEndAsync(deadline.Token);
        if (host.ExitCode != 0) throw new InvalidDataException("Native host control failed: " + output + error);
        return output;
    }

    private static void RequireReadAndStage(string output, bool expectedReadDenied,
        int openError, int readError, string scenario)
    {
        string expected = expectedReadDenied ? "read=1 " : "read=0 ";
        if (!output.Contains($"outside_open_error={openError} outside_read_error={readError}",
                StringComparison.Ordinal))
            throw new InvalidDataException(scenario + " did not observe the exact file result: " + output.Trim());
        bool stagedReadable = output.Contains("staged_read_error=0 ", StringComparison.Ordinal) &&
            output.Split("bytes=", StringSplitOptions.None).LastOrDefault() is string byteText &&
            int.TryParse(byteText.Trim(), out int count) && count > 0;
        if (!output.Contains(expected, StringComparison.Ordinal) || !stagedReadable)
            throw new InvalidDataException(scenario + " failed: " + output.Trim());
        Console.WriteLine(scenario + ": outsideReadDenied=" + expectedReadDenied +
            "; outsideOpenError=" + openError + "; outsideReadError=" + readError + "; stageReadable=true");
    }
}
