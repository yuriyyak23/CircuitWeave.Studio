using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class AppContainerFileAclDifferentialSmoke
{
    public static async Task RunAsync(string fixtureExecutable)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string outside = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "win.ini"));
        await using (FileStream hostControl = new FileStream(outside, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous))
        {
            byte[] positive = new byte[1];
            if (await hostControl.ReadAsync(positive) != 1)
                throw new InvalidDataException("Host positive control could not read the outside file.");
        }

        string fixtureDirectory = Path.GetDirectoryName(Path.GetFullPath(fixtureExecutable))!;
        string fixtureHash = await SafeToolPaths.HashNativeExecutableAsync(fixtureExecutable, CancellationToken.None);
        var stage = Directory.CreateTempSubdirectory("cw-slang-");
        string source = Path.Combine(stage.FullName, "probe.sv");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            await File.WriteAllTextAsync(source, outside.Replace('\\', '/') + "\n" +
                ((IPEndPoint)listener.LocalEndpoint).Port + "\n");
            var version = new ApprovedToolAction("version", "studio.tools.language", ["--version"],
                TimeSpan.FromSeconds(10), 4096);
            var provider = new ApprovedToolProvider("slang-server", "fixture", fixtureHash,
                fixtureDirectory, fixtureExecutable, stage.FullName, [version]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]),
                new WindowsSlangVersionAppContainerRunner());
            var manifest = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { ["probe.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(source))) }, [""]);
            var request = manifest.Bind(new StudioToolRequest(provider.Id, version.ExactArguments, stage.FullName,
                TimeSpan.FromSeconds(10)));
            bridge.ApprovalGate.ApproveOnce(request, version.Id, version.Permission);
            var result = await bridge.Executor.RunDetailedWithInputTreeAsync(request, manifest);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                throw new InvalidDataException("AppContainer ACL differential fixture did not run: " +
                    result.Status + " " + result.Diagnostic);
            string output = result.CapturedStdout.Trim();
            if (!output.StartsWith("read=0 write=1 child=1 network=1 outside_open_error=0 outside_read_error=0",
                    StringComparison.Ordinal))
                throw new InvalidDataException("Unexpected outside-file ACL differential observation: " + output);
            Console.WriteLine("NEGATIVE OBSERVED: host and AppContainer both read win.ini under its All Application Packages ACL; stage write, child and loopback denied (error codes only)");
        }
        finally { listener.Stop(); File.Delete(source); stage.Delete(); }
    }
}
