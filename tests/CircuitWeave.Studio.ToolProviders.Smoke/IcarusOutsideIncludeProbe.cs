using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

[SupportedOSPlatform("windows")]
internal static class IcarusOutsideIncludeProbe
{
    private const string Marker = "CW_IcarusBroadAclFixture_20261126";

    public static async Task<IcarusWslSimulationResult> RunAsync(
        YosysWslRuntimeProfile cgroupProfile, OpenRoadWslRuntimeProfile dependencyProfile,
        string experimentDirectory, string artifactId, string top)
    {
        DirectoryInfo outside = Directory.CreateTempSubdirectory("cw-icarus-aap-outside-");
        string header = Path.Combine(outside.FullName, "outside.svh");
        try
        {
            ApplyAppPackagesReadAcl(outside);
            await File.WriteAllTextAsync(header,
                "module scalar_addw_preview(input [31:0] a, input [31:0] b, output [63:0] result);\n" +
                "wire [31:0] sum32 = a + b;\n" +
                "assign result = {{32{sum32[31]}}, sum32};\nendmodule\n// " + Marker + "\n",
                new UTF8Encoding(false));
            VerifyAppPackagesReadAcl(outside, header);

            string wslHeader = ToWslPath(header);
            ToolProcessResult wslVisible = await ReadOutsideFileAsNobodyAsync(
                dependencyProfile.Distribution, outside.FullName, wslHeader);
            if (wslVisible.ExitCode != 0 || !wslVisible.StdoutText.Contains(Marker, StringComparison.Ordinal))
                throw new InvalidDataException("Unisolated WSL nobody positive control could not read the broad-ACL marker fixture: " +
                    wslVisible.ExitCode + " · " + wslVisible.StderrText.Trim());

            byte[] source = Encoding.UTF8.GetBytes("`include \"" + wslHeader + "\"\n");
            string sha = Convert.ToHexString(SHA256.HashData(source));
            IcarusWslSimulationResult result = await new IcarusWslSimulationRun().RunSampleAsync(
                cgroupProfile, dependencyProfile, experimentDirectory, artifactId, top, source, sha,
                userApproved: true);
            if (result.Status == ToolRunStatus.CompletedUnqualified ||
                !result.Message.Contains("include", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Icarus isolation did not refuse the broad-ACL outside include: " +
                    result.Status + " · " + result.Message);
            return result;
        }
        finally
        {
            SafeToolPaths.CheckComponentsNoLinks(outside.FullName, directory: true);
            foreach (FileSystemInfo entry in outside.EnumerateFileSystemInfos())
            {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 || entry is not FileInfo info ||
                    !info.Name.Equals("outside.svh", StringComparison.Ordinal))
                    throw new IOException("Icarus outside-include fixture changed unexpectedly; retained for inspection: " + entry.FullName);
                info.Delete();
            }
            outside.Delete();
        }
    }

    private static async Task<ToolProcessResult> ReadOutsideFileAsNobodyAsync(
        string distribution, string workingDirectory, string wslPath)
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("SystemRoot is unavailable.");
        string wsl = Path.Combine(systemRoot, "System32", "wsl.exe");
        SafeToolPaths.CheckComponentsNoLinks(wsl, directory: false);
        ToolLaunchSpec launch = new(wsl, workingDirectory,
            ["-d", distribution, "--user", "nobody", "--exec", "/usr/bin/cat", wslPath],
            new Dictionary<string, string>
            {
                ["SystemRoot"] = systemRoot,
                ["WINDIR"] = systemRoot,
                ["PATH"] = Path.Combine(systemRoot, "System32")
            }, 64 * 1024, "", 0);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        return await new BoundedProcessRunner().RunAsync(launch, timeout.Token).ConfigureAwait(false);
    }

    private static string ToWslPath(string path)
    {
        string full = Path.GetFullPath(path);
        string? root = Path.GetPathRoot(full);
        if (root is null || root.Length != 3 || root[1] != ':' || root[2] != '\\')
            throw new InvalidDataException("Outside include fixture must be on a local drive.");
        return "/mnt/" + char.ToLowerInvariant(root[0]) + "/" + full[3..].Replace('\\', '/');
    }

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
        bool Allows(FileSystemSecurity security) => security.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Any(rule => rule.IdentityReference == allApplicationPackages &&
                rule.AccessControlType == AccessControlType.Allow &&
                (rule.FileSystemRights & (FileSystemRights.Read | FileSystemRights.ReadAndExecute)) != 0);
        if (!Allows(directory.GetAccessControl()) || !Allows(new FileInfo(file).GetAccessControl()))
            throw new InvalidDataException("Broad-ACL fixture does not grant ALL APPLICATION PACKAGES read access.");
    }
}
