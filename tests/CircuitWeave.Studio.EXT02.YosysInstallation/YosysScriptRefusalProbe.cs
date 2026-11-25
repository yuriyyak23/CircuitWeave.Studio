using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Test-only sentinel control for Yosys script-hook refusal. The positive
/// control uses a fixed synthetic HDL file and a fixed script in a fresh Temp
/// directory; the registered runner must reject the identical -s argv before
/// it can create or overwrite the script's output.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class YosysScriptRefusalProbe
{
    private const string ExpectedVersion = "0.70+368";
    private const string ScriptName = "hook.ys";
    private const string MarkerName = "hook-marker.json";
    private const int MaximumCapturedCharacters = 64 * 1024;

    public static async Task RunAsync(YosysWindowsInstallation installation)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("This probe requires Windows.");
        ArgumentNullException.ThrowIfNull(installation);

        // Recheck the complete captured identity and the executable bytes
        // before running even the bounded version/positive-control actions.
        await installation.RequireCurrentAsync();
        DirectoryInfo root = Directory.CreateTempSubdirectory("cw-yosys-script-refusal-");
        try
        {
            foreach ((string name, string expectedHash) in installation.FileSha256)
            {
                string originalPath = name == "yosys.exe" ? installation.ExecutablePath :
                    Path.Combine(installation.LibraryDirectory, name);
                SafeToolPaths.CheckComponentsNoLinks(originalPath, directory: false);
                string privatePath = Path.Combine(root.FullName, name);
                await using (FileStream source = new FileStream(originalPath, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await using (FileStream destination = new FileStream(privatePath, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
                    await source.CopyToAsync(destination);
                await using FileStream copied = new FileStream(privatePath, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                string actualHash = Convert.ToHexString(await SHA256.HashDataAsync(copied));
                if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Temp Yosys runtime differs from its profile pin: " + name);
            }

            string executable = Path.Combine(root.FullName, "yosys.exe");
            string sourcePath = Path.Combine(root.FullName, "input.sv");
            string scriptPath = Path.Combine(root.FullName, ScriptName);
            string markerPath = Path.Combine(root.FullName, MarkerName);
            await WriteNewFileAsync(sourcePath,
                "module top(input a, output y); assign y = ~a; endmodule\n");
            await WriteNewFileAsync(scriptPath,
                "read_verilog -sv input.sv\n" +
                "hierarchy -top top\n" +
                "proc\n" +
                "write_json " + MarkerName + "\n");

            string version = await RunHostAsync(executable, root.FullName, ["-V"], TimeSpan.FromSeconds(10));
            if (!version.StartsWith("Yosys " + ExpectedVersion, StringComparison.Ordinal))
                throw new InvalidDataException("Profile-pinned Yosys returned an unexpected version: " + version.Trim());

            // Positive control: exact pinned Yosys executes only the fixed
            // harness-owned script against the synthetic input and creates
            // the bounded marker inside this newly created Temp directory.
            _ = await RunHostAsync(executable, root.FullName, ["-Q", "-T", "-q", "-s", ScriptName],
                TimeSpan.FromSeconds(20));
            FileInfo marker = new(markerPath);
            if (!marker.Exists || marker.Length is <= 0 or > 1024 * 1024)
                throw new InvalidDataException("Pinned Yosys host positive control did not create the bounded JSON marker.");
            byte[] positiveBytes = await File.ReadAllBytesAsync(markerPath);
            if (!System.Text.Encoding.UTF8.GetString(positiveBytes).Contains("\"top\"", StringComparison.Ordinal))
                throw new InvalidDataException("Pinned Yosys marker does not contain the synthetic top module.");
            Console.WriteLine("PASS exact pinned Yosys " + ExpectedVersion + " executed the fixed Temp .ys control and created hook-marker.json");

            var manifest = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["input.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(sourcePath))),
                    [ScriptName] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(scriptPath)))
                }, [""]);
            string[] arguments = [WindowsYosysAppContainerRunner.IdentityArgument(installation), "-Q", "-T", "-q", "-s", ScriptName];
            var action = new ApprovedToolAction("script-hook", "yosys-structural", arguments,
                TimeSpan.FromSeconds(20), 1024 * 1024);
            var provider = new ApprovedToolProvider("yosys", ExpectedVersion,
                installation.FileSha256["yosys.exe"], Path.GetDirectoryName(executable)!, executable,
                root.FullName, [action]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]),
                new WindowsYosysAppContainerRunner(installation));
            var request = new StudioToolRequest("yosys", arguments, root.FullName, TimeSpan.FromSeconds(20));

            // Creation negative: delete the positive marker; the identical
            // registered -s request must be blocked before child launch.
            File.Delete(markerPath);
            request = manifest.Bind(request);
            bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt createAttempt = await bridge.Executor.RunDetailedWithInputTreeAsync(request, manifest);
            if (createAttempt.Status != ToolRunStatus.Blocked || createAttempt.StartedAndRunning ||
                createAttempt.CapturedStdout.Length != 0 || createAttempt.CapturedStderr.Length != 0 || File.Exists(markerPath))
                throw new InvalidDataException("Blocked -s action started, emitted process output, or created its marker.");

            // Overwrite negative: an existing sentinel must remain byte-for-
            // byte unchanged when the exact same script argv is refused.
            byte[] sentinel = System.Text.Encoding.UTF8.GetBytes("CW_TEST_SENTINEL_MUST_REMAIN_UNCHANGED\n");
            await WriteNewFileAsync(markerPath, sentinel);
            string sentinelHash = Convert.ToHexString(SHA256.HashData(sentinel));
            request = manifest.Bind(request);
            bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt overwriteAttempt = await bridge.Executor.RunDetailedWithInputTreeAsync(request, manifest);
            byte[] after = await File.ReadAllBytesAsync(markerPath);
            if (overwriteAttempt.Status != ToolRunStatus.Blocked || overwriteAttempt.StartedAndRunning ||
                overwriteAttempt.CapturedStdout.Length != 0 || overwriteAttempt.CapturedStderr.Length != 0 ||
                !Convert.ToHexString(SHA256.HashData(after)).Equals(sentinelHash, StringComparison.Ordinal))
                throw new InvalidDataException("Blocked -s action altered the pre-existing marker sentinel.");

            Console.WriteLine("PASS identical approved -s argv refused prelaunch: marker creation and sentinel overwrite both absent");
        }
        finally
        {
            DeleteOwnedTemp(root, installation.FileSha256.Keys.Concat(["input.sv", ScriptName, MarkerName]).ToArray());
        }
    }

    private static async Task WriteNewFileAsync(string path, string contents)
    {
        await using FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(contents);
        if (bytes.Length > 4096) throw new InvalidDataException("Fixed script fixture exceeds its size limit.");
        await stream.WriteAsync(bytes);
    }

    private static async Task WriteNewFileAsync(string path, byte[] contents)
    {
        if (contents.Length > 4096) throw new InvalidDataException("Fixed marker fixture exceeds its size limit.");
        await using FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await stream.WriteAsync(contents);
    }

    private static async Task<string> RunHostAsync(string executable, string workingDirectory,
        IReadOnlyList<string> arguments, TimeSpan timeout)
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
        start.Environment["PATH"] = workingDirectory + ";" + Path.Combine(systemRoot, "System32");
        start.Environment["USERPROFILE"] = workingDirectory;
        start.Environment["LOCALAPPDATA"] = workingDirectory;
        start.Environment["APPDATA"] = workingDirectory;
        start.Environment["TEMP"] = workingDirectory;
        start.Environment["TMP"] = workingDirectory;
        foreach (string argument in arguments) start.ArgumentList.Add(argument);

        using Process process = Process.Start(start) ?? throw new IOException("Could not start exact pinned Yosys host control.");
        using CancellationTokenSource deadline = new CancellationTokenSource(timeout);
        try
        {
            Task<string> stdout = ReadBoundedAsync(process.StandardOutput, deadline.Token);
            Task<string> stderr = ReadBoundedAsync(process.StandardError, deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            string output = await stdout;
            string errors = await stderr;
            if (process.ExitCode != 0)
                throw new InvalidDataException("Pinned Yosys host control exited " + process.ExitCode + ": " + errors.Trim());
            return output;
        }
        catch
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3));
            throw;
        }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        char[] buffer = new char[4096];
        System.Text.StringBuilder result = new System.Text.StringBuilder();
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0) return result.ToString();
            if (result.Length + read > MaximumCapturedCharacters)
                throw new InvalidDataException("Pinned Yosys host control output exceeded the 64 KiB test cap.");
            result.Append(buffer, 0, read);
        }
    }

    private static void DeleteOwnedTemp(DirectoryInfo root, IReadOnlyCollection<string> allowedFiles)
    {
        if (!root.Exists) return;
        FileSystemInfo[] entries = root.EnumerateFileSystemInfos().ToArray();
        foreach (FileSystemInfo entry in entries)
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 || entry is not FileInfo ||
                !allowedFiles.Contains(entry.Name, StringComparer.Ordinal))
                throw new IOException("Yosys hook fixture changed unexpectedly; retained for inspection: " + entry.FullName);
        }
        foreach (FileInfo file in entries.Cast<FileInfo>()) File.Delete(file.FullName);
        root.Delete(recursive: false);
    }
}
