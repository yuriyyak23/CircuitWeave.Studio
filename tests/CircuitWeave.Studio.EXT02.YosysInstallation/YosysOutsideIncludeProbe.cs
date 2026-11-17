using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Runtime.Versioning;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

/// <summary>Opt-in fixed-script negative probe for outside includes with broad AppContainer ACLs.</summary>
[SupportedOSPlatform("windows")]
internal static class YosysOutsideIncludeProbe
{
    public static async Task<bool> RunAsync(YosysWindowsInstallation installation)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("This probe requires Windows.");
        var root = Directory.CreateTempSubdirectory("cw-yosys-boundary-probe-");
        var bin = Directory.CreateDirectory(Path.Combine(root.FullName, "bin"));
        var stage = Directory.CreateDirectory(Path.Combine(root.FullName, "stage"));
        var outside = Directory.CreateTempSubdirectory("cw-yosys-aap-outside-");
        string profile = "CircuitWeave.YosysBoundary." + Guid.NewGuid().ToString("N");
        IntPtr sid = IntPtr.Zero;
        bool profileCreated = false;
        bool ambientAclEscapeConfirmed = false;
        try
        {
            foreach ((string name, string digest) in installation.FileSha256)
            {
                string source = name == "yosys.exe" ? installation.ExecutablePath : Path.Combine(installation.LibraryDirectory, name);
                SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
                string target = Path.Combine(bin.FullName, name);
                File.Copy(source, target);
                await using FileStream copied = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read,
                    65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                string observed = Convert.ToHexString(await SHA256.HashDataAsync(copied));
                if (!string.Equals(observed, digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Copied Yosys runtime differs from the captured installation pin.");
            }

            ApplyAppPackagesReadAcl(outside);
            string header = Path.Combine(outside.FullName, "ambient.svh");
            await File.WriteAllTextAsync(header, "`define CW_OUTSIDE_READ_MARKER ~a\n");
            VerifyAppPackagesReadAcl(outside, header);

            string stageSource = Path.Combine(stage.FullName, "top.sv");
            string stageHeader = Path.Combine(stage.FullName, "selected.svh");
            await File.WriteAllTextAsync(stageHeader, "`define CW_OUTSIDE_READ_MARKER ~a\n");
            await File.WriteAllTextAsync(stageSource, "`include \"selected.svh\"\nmodule top(input a, output y); assign y = `CW_OUTSIDE_READ_MARKER; endmodule\n");
            var hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profile, profile,
                "CircuitWeave Yosys outside-include test", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            profileCreated = true;
            SecurityIdentifier containerSid = new SecurityIdentifier(sid);
            WindowsSlangAppContainerRunner.RestrictTree(root.FullName, containerSid);

            string executable = Path.Combine(bin.FullName, "yosys.exe");
            string toolHash = installation.FileSha256["yosys.exe"];
            string script = "read_verilog -sv top.sv; hierarchy -top top; proc; opt; write_json";
            string arguments = "-Q -T -q -p \"" + script + "\"";
            var launch = new ToolLaunchSpec(executable, stage.FullName, [], new Dictionary<string, string>(),
                1024 * 1024, toolHash, 1024 * 1024);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));

            ToolProcessResult staged = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                arguments, launch, sid, deadline.Token);
            if (staged.ExitCode != 0 || !staged.StdoutText.Contains("$not", StringComparison.Ordinal))
                throw new InvalidDataException("Pinned Yosys AppContainer positive control did not consume the selected staged header: " +
                    staged.StderrText.Trim());
            Console.WriteLine("PASS pinned Yosys AppContainer consumed the selected in-stage include and emitted the marker cell");

            string outsideSource = "`include \"" + header.Replace("\\", "/", StringComparison.Ordinal) +
                "\"\nmodule top(input a, output y); assign y = `CW_OUTSIDE_READ_MARKER; endmodule\n";
            await File.WriteAllTextAsync(stageSource, outsideSource);
            string hostOutput = await RunHostYosysAsync(executable, stage.FullName, TimeSpan.FromSeconds(20));
            if (!hostOutput.Contains("$not", StringComparison.Ordinal))
                throw new InvalidDataException("Pinned Yosys host positive control did not consume the exact outside AAP-readable include.");
            Console.WriteLine("PASS pinned Yosys host positive control consumed the exact outside AAP-readable include");

            ToolProcessResult outsideRead = await WindowsSlangAppContainerRunner.RunOneShotAsync(executable,
                arguments, launch, sid, deadline.Token);
            if (outsideRead.ExitCode == 0 && outsideRead.StdoutText.Contains("$not", StringComparison.Ordinal))
            {
                ambientAclEscapeConfirmed = true;
                Console.WriteLine("CONFIRMED BOUNDARY FAILURE: pinned Yosys AppContainer consumed the outside-stage include granted to ALL APPLICATION PACKAGES");
                Console.WriteLine("Yosys outside include receipt: exit=" + outsideRead.ExitCode + "; marker cell present");
                Console.WriteLine("SOURCE GATE REMAINS BLOCKED: AppContainer package ACL permits a real outside-source read.");
            }
            else if (outsideRead.StderrText.Contains("Access is denied", StringComparison.OrdinalIgnoreCase) &&
                     outsideRead.StderrText.Contains(Path.GetFileName(header), StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("PASS pinned Yosys AppContainer denied the outside include after the pinned host control consumed it");
            }
            else
            {
                throw new InvalidDataException("Yosys outside include result was inconclusive; no explicit denial or marker: exit=" +
                    outsideRead.ExitCode + "; stdout=" + outsideRead.StdoutText.Trim() + "; stderr=" + outsideRead.StderrText.Trim());
            }
        }
        finally
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            if (profileCreated) WindowsSlangAppContainerRunner.Native.DeleteAppContainerProfile(profile);
            try { Directory.Delete(root.FullName, recursive: true); }
            finally { DeleteOwnedFixture(outside, ["ambient.svh"]); }
        }
        return ambientAclEscapeConfirmed;
    }

    private static async Task<string> RunHostYosysAsync(string executable, string workingDirectory, TimeSpan timeout)
    {
        var start = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment.Clear();
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("SystemRoot is unavailable.");
        start.Environment["SystemRoot"] = systemRoot;
        start.Environment["PATH"] = Path.GetDirectoryName(executable) + ";" + Path.Combine(systemRoot, "System32");
        foreach (string argument in new[] { "-Q", "-T", "-q", "-p",
                     "read_verilog -sv top.sv; hierarchy -top top; proc; opt; write_json" })
            start.ArgumentList.Add(argument);
        using Process process = Process.Start(start) ?? throw new IOException("Could not start pinned Yosys host positive control.");
        using var cancellation = new CancellationTokenSource(timeout);
        try
        {
            Task<string> stdout = ReadBoundedAsync(process.StandardOutput, cancellation.Token);
            Task<string> stderr = ReadBoundedAsync(process.StandardError, cancellation.Token);
            await process.WaitForExitAsync(cancellation.Token);
            string result = await stdout;
            string errors = await stderr;
            if (process.ExitCode != 0)
                throw new InvalidDataException("Pinned Yosys host positive control exited " + process.ExitCode + ": " + errors);
            return result;
        }
        catch
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3));
            throw;
        }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken token)
    {
        char[] buffer = new char[4096];
        var result = new System.Text.StringBuilder();
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(), token);
            if (read == 0) return result.ToString();
            if (result.Length + read > 1024 * 1024) throw new InvalidDataException("Yosys host control output exceeded 1 MiB.");
            result.Append(buffer, 0, read);
        }
    }

    private static void ApplyAppPackagesReadAcl(DirectoryInfo directory)
    {
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ??
            throw new InvalidOperationException("Current user SID is unavailable.");
        SecurityIdentifier allApplicationPackages = new("S-1-15-2-1");
        DirectorySecurity acl = new DirectorySecurity();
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
        bool Allows(FileSystemSecurity security) => security.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Any(rule => rule.IdentityReference == allApplicationPackages &&
                rule.AccessControlType == AccessControlType.Allow && (rule.FileSystemRights & FileSystemRights.ReadAndExecute) != 0);
        if (!Allows(directory.GetAccessControl()) || !Allows(new FileInfo(file).GetAccessControl()))
            throw new InvalidDataException("AAP fixture ACL did not apply to both the outside directory and header.");
    }

    private static void DeleteOwnedFixture(DirectoryInfo directory, IReadOnlyCollection<string> allowedFiles)
    {
        if (!directory.Exists) return;
        foreach (FileSystemInfo entry in directory.EnumerateFileSystemInfos())
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 || entry is not FileInfo ||
                !allowedFiles.Contains(entry.Name, StringComparer.Ordinal))
                throw new IOException("Outside fixture changed unexpectedly; retained for inspection: " + entry.FullName);
            entry.Delete();
        }
        directory.Delete();
    }
}
