using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

// Debug-only research probe. It bypasses only the product enablement guard;
// the real broker still pins the executable, stages input, applies AppContainer
// ACLs, assigns the process to its job and bounds the duplex session.
[SupportedOSPlatform("windows")]
internal static class SlangOutsideReadProbe
{
    public static async Task RunAsync(string executable, string sha256)
    {
#if !DEBUG
        throw new InvalidOperationException("The outside-read probe is available only in Debug test builds.");
#else
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The pinned Slang boundary probe requires Windows.");
        var positive = Directory.CreateTempSubdirectory("cw-slang-in-stage-control-");
        var outside = Directory.CreateTempSubdirectory("cw-slang-outside-probe-");
        var junctionTarget = Directory.CreateTempSubdirectory("cw-slang-junction-target-");
        var appPackagesOutside = Directory.CreateTempSubdirectory("cw-slang-aap-outside-");
        string junctionPath = Path.Combine(outside.FullName, "outside-junction");
        bool junctionCreated = false;
        bool ambientAclEscapeConfirmed = false;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(positive.FullName, "defs.svh"), "`define CW_OUTSIDE_READ_MARKER 1\n");
            await File.WriteAllTextAsync(Path.Combine(positive.FullName, "top.sv"), TopText("defs.svh"));
            var positiveResult = await NavigateAsync(executable, sha256, positive.FullName, ["top.sv", "defs.svh"]);
            if (positiveResult.Receipt.Status != ToolRunStatus.CompletedUnqualified || !HasDefinition(positiveResult))
                throw new InvalidDataException("Selected in-stage include positive control failed: " + positiveResult.Receipt.Diagnostic);
            Console.WriteLine("PASS pinned AppContainer runner consumed selected in-stage include");

            var outsideHeader = Path.Combine(outside.FullName, "outside.svh");
            await File.WriteAllTextAsync(outsideHeader, "`define CW_OUTSIDE_READ_MARKER 1\n");
            await File.WriteAllTextAsync(Path.Combine(outside.FullName, "top.sv"), TopText(outsideHeader.Replace('\\', '/')));
            var outsideResult = await NavigateAsync(executable, sha256, outside.FullName, ["top.sv"]);
            if (HasDefinition(outsideResult))
                throw new InvalidDataException("BOUNDARY FAILURE: pinned AppContainer runner consumed an outside-stage include.");
            RequireAccessDenied(outsideResult, "direct outside-stage path");
            Console.WriteLine("PASS direct outside-stage include returned Access is denied; in-stage positive control passed");
            Console.WriteLine("Outside case receipt=" + outsideResult.Receipt.Status + "; locations=" + outsideResult.Locations.Count +
                "; diagnostics=" + outsideResult.Diagnostics.Count + "; diagnostic=" + outsideResult.Receipt.Diagnostic +
                "; observations=" + string.Join(" | ", outsideResult.Diagnostics.Select(x => x.Severity + ":" + x.Message)));

            var hardLinkAlias = Path.Combine(outside.FullName, "outside-alias.svh");
            if (!Native.CreateHardLink(hardLinkAlias, outsideHeader, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create same-volume hard-link probe alias.");
            await File.WriteAllTextAsync(Path.Combine(outside.FullName, "top.sv"), TopText(hardLinkAlias.Replace('\\', '/')));
            var aliasResult = await NavigateAsync(executable, sha256, outside.FullName, ["top.sv"]);
            if (HasDefinition(aliasResult))
                throw new InvalidDataException("BOUNDARY FAILURE: pinned AppContainer runner consumed an outside-stage hard-link alias.");
            RequireAccessDenied(aliasResult, "outside-stage hard-link alias");
            Console.WriteLine("Outside hard-link alias receipt=" + aliasResult.Receipt.Status + "; diagnostics=" +
                string.Join(" | ", aliasResult.Diagnostics.Select(x => x.Severity + ":" + x.Message)));

            string? shortPath = Native.TryGetShortPath(outsideHeader);
            if (shortPath is not null)
            {
                await File.WriteAllTextAsync(Path.Combine(outside.FullName, "top.sv"), TopText(shortPath.Replace('\\', '/')));
                var shortNameResult = await NavigateAsync(executable, sha256, outside.FullName, ["top.sv"]);
                if (HasDefinition(shortNameResult))
                    throw new InvalidDataException("BOUNDARY FAILURE: pinned AppContainer runner consumed an outside-stage 8.3 alias.");
                RequireAccessDenied(shortNameResult, "outside-stage 8.3 path alias");
                Console.WriteLine("Outside 8.3 path alias receipt=" + shortNameResult.Receipt.Status + "; diagnostics=" +
                    string.Join(" | ", shortNameResult.Diagnostics.Select(x => x.Severity + ":" + x.Message)));
            }
            else Console.WriteLine("8.3 path alias unavailable on this volume; no test run for that spelling.");

            string devicePath = @"\\?\" + Path.GetFullPath(outsideHeader);
            string hostDeviceContents = await File.ReadAllTextAsync(devicePath);
            if (!hostDeviceContents.Contains("CW_OUTSIDE_READ_MARKER", StringComparison.Ordinal))
                throw new InvalidDataException("Host positive control could not read the exact outside-stage device namespace path.");
            Console.WriteLine("PASS host positive control opened the exact outside-stage Win32 device namespace path");
            await File.WriteAllTextAsync(Path.Combine(outside.FullName, "top.sv"), TopText(devicePath));
            var unconfinedDeviceResult = await NavigateAsync(executable, sha256, outside.FullName, ["top.sv"], confined: false);
            if (HasDefinition(unconfinedDeviceResult))
                Console.WriteLine("PASS pinned Slang host control consumed the selected external device namespace include");
            else
                Console.WriteLine("INCONCLUSIVE pinned Slang host control did not resolve its own device namespace include: " +
                    string.Join(" | ", unconfinedDeviceResult.Diagnostics.Select(x => x.Message)));
            var devicePathResult = await NavigateAsync(executable, sha256, outside.FullName, ["top.sv"]);
            if (HasDefinition(devicePathResult))
                throw new InvalidDataException("BOUNDARY FAILURE: pinned AppContainer runner consumed an outside-stage include through a Win32 device namespace path.");
            bool devicePathDenied = devicePathResult.Diagnostics.Any(x =>
                x.Message.Contains("Access is denied", StringComparison.OrdinalIgnoreCase) &&
                x.Message.Contains(Path.GetFileName(outsideHeader), StringComparison.OrdinalIgnoreCase) &&
                x.Message.Contains('?', StringComparison.Ordinal));
            if (devicePathDenied)
                Console.WriteLine("PASS outside-stage Win32 device namespace include returned Access is denied");
            else if (devicePathResult.Receipt.Diagnostic.Contains("Remote, aliased, or unpinned source URI refused", StringComparison.OrdinalIgnoreCase))
                Console.WriteLine("INCONCLUSIVE Win32 device namespace alias: Studio refused the returned source URI before exposing server diagnostics");
            else
                Console.WriteLine("INCONCLUSIVE Win32 device namespace alias: no explicit access-denied or known client URI refusal was observed");
            Console.WriteLine("Outside device namespace receipt=" + devicePathResult.Receipt.Status + "; diagnostics=" +
                string.Join(" | ", devicePathResult.Diagnostics.Select(x => x.Severity + ":" + x.Message)) +
                "; diagnostic=" + devicePathResult.Receipt.Diagnostic);

            string junctionHeader = Path.Combine(junctionTarget.FullName, "junction.svh");
            await File.WriteAllTextAsync(junctionHeader, "`define CW_OUTSIDE_READ_MARKER 1\n");
            try
            {
                Native.CreateJunction(junctionPath, junctionTarget.FullName);
                junctionCreated = true;
                if (!Native.IsJunctionTo(junctionPath, junctionTarget.FullName))
                    throw new InvalidDataException("Created junction did not resolve to the exact synthetic target.");
                string throughJunction = Path.Combine(junctionPath, "junction.svh").Replace('\\', '/');
                await File.WriteAllTextAsync(Path.Combine(outside.FullName, "top.sv"), TopText(throughJunction));
                var junctionResult = await NavigateAsync(executable, sha256, outside.FullName, ["top.sv"]);
                if (HasDefinition(junctionResult))
                    throw new InvalidDataException("BOUNDARY FAILURE: pinned AppContainer runner consumed an outside-stage include through a directory junction.");
                RequireAccessDenied(junctionResult, "outside-stage directory-junction alias");
                Console.WriteLine("PASS outside-stage directory-junction include returned Access is denied; target identity was checked");
                Console.WriteLine("Outside junction receipt=" + junctionResult.Receipt.Status + "; diagnostics=" +
                    string.Join(" | ", junctionResult.Diagnostics.Select(x => x.Severity + ":" + x.Message)));
            }
            catch (Win32Exception ex) when (!junctionCreated)
            {
                Console.WriteLine("INCONCLUSIVE directory-junction alias unavailable: " + ex.Message[..Math.Min(ex.Message.Length, 256)]);
            }

            // AppContainer tokens retain ALL APPLICATION PACKAGES. An explicit ACE for
            // that broad SID must therefore be tested with the actual pinned consumer,
            // even though the ordinary user-only outside include above is denied.
            ApplyAppPackagesReadAcl(appPackagesOutside);
            string appPackagesHeader = Path.Combine(appPackagesOutside.FullName, "ambient.svh");
            await File.WriteAllTextAsync(appPackagesHeader, "`define CW_OUTSIDE_READ_MARKER 1\n");
            VerifyAppPackagesReadAcl(appPackagesOutside, appPackagesHeader);
            await File.WriteAllTextAsync(Path.Combine(outside.FullName, "top.sv"),
                TopText(appPackagesHeader.Replace('\\', '/')));
            var appPackagesHost = await NavigateAsync(executable, sha256, outside.FullName, ["top.sv"], confined: false);
            if (!HasDefinition(appPackagesHost))
                throw new InvalidDataException("Pinned Slang host positive control did not consume the exact AAP-readable outside include: " +
                    string.Join(" | ", appPackagesHost.Diagnostics.Select(x => x.Message)));
            Console.WriteLine("PASS pinned Slang host positive control consumed the exact outside AAP-readable include");
            var appPackagesSandbox = await NavigateAsync(executable, sha256, outside.FullName, ["top.sv"]);
            if (HasDefinition(appPackagesSandbox))
            {
                ambientAclEscapeConfirmed = true;
                Console.WriteLine("CONFIRMED BOUNDARY FAILURE: pinned Slang AppContainer consumed an outside-stage include granted to ALL APPLICATION PACKAGES");
            }
            else
            {
                RequireAccessDenied(appPackagesSandbox, "outside-stage ALL APPLICATION PACKAGES-readable include");
                Console.WriteLine("PASS pinned Slang AppContainer denied the outside include after the pinned host control consumed it");
            }
            Console.WriteLine("AAP-readable outside result receipt=" + appPackagesSandbox.Receipt.Status + "; diagnostics=" +
                string.Join(" | ", appPackagesSandbox.Diagnostics.Select(x => x.Severity + ":" + x.Message)));

            await File.WriteAllTextAsync(Path.Combine(outside.FullName, "top.sv"), TopText("C:/Windows/win.ini"));
            var windowsResult = await NavigateAsync(executable, sha256, outside.FullName, ["top.sv"]);
            Console.WriteLine("System-file include receipt=" + windowsResult.Receipt.Status + "; diagnostics=" +
                string.Join(" | ", windowsResult.Diagnostics.Select(x => x.Severity + ":" + x.Message)) +
                "; diagnostic=" + windowsResult.Receipt.Diagnostic);
        }
        finally
        {
            if (junctionCreated)
            {
                if (!Native.IsJunctionTo(junctionPath, junctionTarget.FullName))
                    throw new IOException("Junction target changed; probe fixtures retained for inspection.");
                Directory.Delete(junctionPath);
            }
            try { DeleteFixtureDirectory(positive, ["defs.svh", "top.sv"]); }
            finally
            {
                try { DeleteFixtureDirectory(outside, ["top.sv", "outside.svh", "outside-alias.svh"]); }
                finally
                {
                    try { DeleteFixtureDirectory(junctionTarget, ["junction.svh"]); }
                    finally { DeleteFixtureDirectory(appPackagesOutside, ["ambient.svh"]); }
                }
            }
        }
        if (ambientAclEscapeConfirmed)
        {
            Console.WriteLine("SOURCE GATE REMAINS BLOCKED: AppContainer package ACL permits a real outside-source read.");
            Environment.ExitCode = 2;
        }
#endif
    }

#if DEBUG
    private static void ApplyAppPackagesReadAcl(DirectoryInfo directory)
    {
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current user SID is unavailable.");
        SecurityIdentifier allApplicationPackages = new("S-1-15-2-1");
        DirectorySecurity acl = new();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, inheritance,
            PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(allApplicationPackages, FileSystemRights.ReadAndExecute,
            inheritance, PropagationFlags.None, AccessControlType.Allow));
        directory.SetAccessControl(acl);
    }

    private static void VerifyAppPackagesReadAcl(DirectoryInfo directory, string file)
    {
        SecurityIdentifier allApplicationPackages = new("S-1-15-2-1");
        if (!directory.GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>().Any(rule => rule.IdentityReference == allApplicationPackages &&
                    rule.AccessControlType == AccessControlType.Allow && (rule.FileSystemRights & FileSystemRights.ReadAndExecute) != 0) ||
            !new FileInfo(file).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>().Any(rule => rule.IdentityReference == allApplicationPackages &&
                    rule.AccessControlType == AccessControlType.Allow && (rule.FileSystemRights & FileSystemRights.ReadAndExecute) != 0))
            throw new InvalidDataException("AAP fixture ACL did not apply to both the outside directory and header.");
    }
#endif

#if DEBUG
    private static string TopText(string header) => "`include \"" + EscapeSystemVerilogString(header) + "\"\n" +
        "`ifdef CW_OUTSIDE_READ_MARKER\nmodule leaf; endmodule\n`endif\nmodule top; leaf u(); endmodule\n";

    private static string EscapeSystemVerilogString(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);

    private static bool HasDefinition(SlangNavigationResult result) =>
        result.Locations.Any(x => x.FileId == "top.sv" && x.Line == 3);

    private static void RequireAccessDenied(SlangNavigationResult result, string label)
    {
        if (!result.Diagnostics.Any(x => x.Message.Contains("Access is denied", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The " + label + " probe was inconclusive: no explicit Access is denied diagnostic.");
    }

    private static async Task<SlangNavigationResult> NavigateAsync(string executable, string sha256, string root,
        IReadOnlyList<string> files, bool confined = true)
    {
        using var stage = await SlangSourceStage.CreateAsync(root, files, "top", [], new Dictionary<string, string>());
        var action = new ApprovedToolAction("definition", "studio.tools.language", [], TimeSpan.FromSeconds(20), duplex: true);
        var provider = new ApprovedToolProvider("slang-server", "0.3.1+2ad996f", sha256,
            Path.GetDirectoryName(executable)!, executable, stage.Root, [action]);
        IConfinedDuplexToolRunner runner = confined
            ? new BoundaryProbeRunner(new WindowsSlangAppContainerRunner())
            : new UnconfinedProbeRunner();
        var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), duplexRunner: runner);
        var request = stage.CreateAppContainerInputManifest().Bind(
            new StudioToolRequest("slang-server", [], stage.Root, TimeSpan.FromSeconds(20)));
        bridge.ApprovalGate.ApproveOnce(request, "definition", "studio.tools.language");
        return await new SlangDefinitionSession(bridge.Executor, stage, "0.3.1+2ad996f", sha256,
            new string('a', 64)).NavigateAsync(request,
            new HdlExternalLocation("top.sv", 5, 13, null, stage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 }, false);
    }

    private sealed class BoundaryProbeRunner(WindowsSlangAppContainerRunner runner) : IConfinedDuplexToolRunner
    {
        public Task RunAsync(ToolLaunchSpec launch, Func<Stream, Stream, CancellationToken, Task> session,
            CancellationToken token) => runner.RunBoundaryProbeAsync(launch, session, token);
    }

    private sealed class UnconfinedProbeRunner : IConfinedDuplexToolRunner
    {
        public async Task RunAsync(ToolLaunchSpec launch, Func<Stream, Stream, CancellationToken, Task> session,
            CancellationToken cancellationToken)
        {
            var start = new ProcessStartInfo
            {
                FileName = launch.ExecutablePath,
                WorkingDirectory = launch.WorkingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            start.Environment.Clear();
            foreach (string name in new[] { "SystemRoot", "WINDIR", "TEMP", "TMP" })
                if (Environment.GetEnvironmentVariable(name) is { } value) start.Environment[name] = value;
            start.Environment["HOME"] = launch.WorkingDirectory;
            start.Environment["USERPROFILE"] = launch.WorkingDirectory;
            start.Environment["APPDATA"] = launch.WorkingDirectory;
            start.Environment["LOCALAPPDATA"] = launch.WorkingDirectory;
            foreach (string argument in launch.Arguments) start.ArgumentList.Add(argument);
            using Process process = Process.Start(start) ?? throw new IOException("Could not start the test-only pinned Slang host control.");
            using var errorStop = new CancellationTokenSource();
            Task errors = DrainErrorsAsync(process.StandardError.BaseStream, errorStop.Token);
            try
            {
                await session(process.StandardOutput.BaseStream, process.StandardInput.BaseStream, cancellationToken);
                if (errors.IsCompleted) await errors;
            }
            finally
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
                errorStop.Cancel();
                try { await errors; }
                catch (OperationCanceledException) when (errorStop.IsCancellationRequested) { }
            }
        }
    }

    private static async Task DrainErrorsAsync(Stream stream, CancellationToken token)
    {
        var buffer = new byte[4096];
        var total = 0;
        while (true)
        {
            int count = await stream.ReadAsync(buffer, token);
            if (count == 0) return;
            total += count;
            if (total > 1024 * 1024) throw new InvalidDataException("Slang host-control stderr limit exceeded.");
        }
    }

    private static void DeleteFixtureDirectory(DirectoryInfo directory, IReadOnlyCollection<string> allowedFiles)
    {
        if (!directory.Exists) return;
        var entries = directory.EnumerateFileSystemInfos().ToArray();
        if (entries.Any(entry => (entry.Attributes & FileAttributes.ReparsePoint) != 0 ||
                entry is not FileInfo || !allowedFiles.Contains(entry.Name, StringComparer.Ordinal)))
            throw new IOException("Probe fixture changed unexpectedly; retained for inspection: " + directory.FullName);
        foreach (var entry in entries) entry.Delete();
        directory.Delete();
    }

    private static class Native
    {
        [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateHardLink(string newLinkName, string existingFileName, IntPtr securityAttributes);

        [DllImport("kernel32.dll", EntryPoint = "GetShortPathNameW", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint bufferLength);

        internal static string? TryGetShortPath(string path)
        {
            var buffer = new StringBuilder(32768);
            uint length = GetShortPathName(path, buffer, (uint)buffer.Capacity);
            if (length is 0 || length >= buffer.Capacity) return null;
            string result = buffer.ToString();
            return result.Contains('~') && !result.Equals(path, StringComparison.OrdinalIgnoreCase) ? result : null;
        }

        internal static void CreateJunction(string linkPath, string targetPath)
        {
            Directory.CreateDirectory(linkPath);
            try
            {
                using SafeFileHandle handle = OpenReparsePoint(linkPath, 0x40000000);
                string substitute = @"\??\" + Path.GetFullPath(targetPath);
                string print = Path.GetFullPath(targetPath);
                byte[] substituteBytes = Encoding.Unicode.GetBytes(substitute);
                byte[] printBytes = Encoding.Unicode.GetBytes(print);
                byte[] pathBuffer = new byte[substituteBytes.Length + sizeof(char) + printBytes.Length + sizeof(char)];
                Buffer.BlockCopy(substituteBytes, 0, pathBuffer, 0, substituteBytes.Length);
                Buffer.BlockCopy(printBytes, 0, pathBuffer, substituteBytes.Length + sizeof(char), printBytes.Length);
                ushort dataLength = checked((ushort)(8 + pathBuffer.Length));
                byte[] buffer = new byte[8 + dataLength];
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(0, 4), 0xA0000003);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4, 2), dataLength);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10, 2), (ushort)substituteBytes.Length);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12, 2), (ushort)(substituteBytes.Length + sizeof(char)));
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14, 2), (ushort)printBytes.Length);
                Buffer.BlockCopy(pathBuffer, 0, buffer, 16, pathBuffer.Length);
                if (!DeviceIoControl(handle, 0x000900A4, buffer, (uint)buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the synthetic directory junction.");
            }
            catch
            {
                try { Directory.Delete(linkPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
        }

        internal static bool IsJunctionTo(string linkPath, string targetPath)
        {
            using SafeFileHandle handle = OpenReparsePoint(linkPath, 0x80000000);
            byte[] buffer = new byte[16 * 1024];
            if (!DeviceIoControl(handle, 0x000900A8, Array.Empty<byte>(), 0, buffer, (uint)buffer.Length, out uint returned, IntPtr.Zero) || returned < 16)
                return false;
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(0, 4)) != 0xA0000003) return false;
            ushort offset = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(8, 2));
            ushort length = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(10, 2));
            string substitute = Encoding.Unicode.GetString(buffer, 16 + offset, length);
            string expected = @"\??\" + Path.GetFullPath(targetPath);
            return string.Equals(substitute.TrimEnd('\\'), expected.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        private static SafeFileHandle OpenReparsePoint(string path, uint access)
        {
            SafeFileHandle handle = CreateFileW(path, access, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error(); handle.Dispose();
                throw new Win32Exception(error, "Could not open synthetic junction reparse point.");
            }
            return handle;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] input,
            uint inputLength, [Out] byte[] output, uint outputLength, out uint bytesReturned, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] input,
            uint inputLength, IntPtr output, uint outputLength, out uint bytesReturned, IntPtr overlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW", SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);
    }
#endif
}
