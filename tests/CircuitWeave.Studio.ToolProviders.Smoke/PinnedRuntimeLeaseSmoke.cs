using System.Security.Cryptography;
using System.Diagnostics;
using CircuitWeave.Studio.ToolProviders.External;

internal static class PinnedRuntimeLeaseSmoke
{
    public static async Task<int> RunAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-runtime-lease-" + Guid.NewGuid().ToString("N"));
        string runtimeRoot = Path.Combine(root, "runtime");
        Directory.CreateDirectory(Path.Combine(runtimeRoot, "usr", "bin"));
        string relative = "usr/bin/pinned-tool";
        string path = Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        string movedPath = path + ".replacement";
        byte[] expected = "pinned runtime bytes"u8.ToArray();
        await File.WriteAllBytesAsync(path, expected);
        string digest = Convert.ToHexString(SHA256.HashData(expected));
        try
        {
            await using (await PinnedRuntimeLease.OpenAsync(root, runtimeRoot,
                new Dictionary<string, string> { [relative] = digest }, CancellationToken.None))
            {
                bool writeDenied = false;
                try { await File.WriteAllBytesAsync(path, "replacement"u8.ToArray()); }
                catch (IOException) { writeDenied = true; }
                bool renameDenied = false;
                try { File.Move(path, movedPath); }
                catch (IOException) { renameDenied = true; }
                bool directoryRenameDenied = false;
                try { Directory.Move(runtimeRoot, runtimeRoot + ".replacement"); }
                catch (IOException) { directoryRenameDenied = true; }
                if (!writeDenied || !renameDenied || !directoryRenameDenied || File.Exists(movedPath))
                    throw new Exception("Runtime lease allowed a staged file write or path rename.");
            }

            await File.WriteAllBytesAsync(path, expected);
            File.Delete(path);
            await VerifyLongPathAsync();
            await VerifyOpenRaceAsync();
            await VerifyAncestorAliasAsync();
            await VerifyAboveStageBaseAliasAsync();
            bool substAliasRefused = await VerifySubstDriveAliasAsync();
            Console.WriteLine("PASS staged runtime leases reject mutation; runtime, stage-ancestor, and above-stage-base junction swaps are refused" +
                (substAliasRefused ? "; SUBST drive alias is refused" : "; SUBST alias probe NotRun"));
            return 4 + (substAliasRefused ? 1 : 0);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task VerifyLongPathAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-runtime-long-path-" + Guid.NewGuid().ToString("N"));
        string runtime = Path.Combine(root, "runtime");
        string relative = string.Join('/', Enumerable.Repeat("deep-segment-0123456789abcdef", 8)) + "/tool.bin";
        string file = Path.Combine(runtime, relative.Replace('/', Path.DirectorySeparatorChar));
        if (file.Length <= 260) throw new Exception("Long-path runtime fixture did not exceed MAX_PATH.");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        byte[] content = "long path pinned runtime"u8.ToArray();
        await File.WriteAllBytesAsync(file, content);
        try
        {
            await using PinnedRuntimeLease lease = await PinnedRuntimeLease.OpenAsync(root, runtime,
                new Dictionary<string, string>
                {
                    [relative] = Convert.ToHexString(SHA256.HashData(content))
                }, CancellationToken.None);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task VerifyOpenRaceAsync()
    {
        string baseRoot = Path.Combine(Path.GetTempPath(), "cw-runtime-open-race-" + Guid.NewGuid().ToString("N"));
        string stageRoot = Path.Combine(baseRoot, "stage");
        string runtimeRoot = Path.Combine(stageRoot, "runtime");
        string outsideRoot = Path.Combine(baseRoot, "outside");
        string junction = Path.Combine(stageRoot, "runtime-alias");
        string displaced = Path.Combine(stageRoot, "runtime-original");
        string relative = "usr/bin/pinned-tool";
        string stagedFile = Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(stagedFile)!);
        Directory.CreateDirectory(Path.Combine(outsideRoot, "usr", "bin"));
        byte[] pinned = "expected staged tool"u8.ToArray();
        byte[] outside = "outside replacement"u8.ToArray();
        await File.WriteAllBytesAsync(stagedFile, pinned);
        await File.WriteAllBytesAsync(Path.Combine(outsideRoot, relative.Replace('/', Path.DirectorySeparatorChar)), outside);
        bool substituted = false;
        try
        {
            ProcessStartInfo createJunction = new(Path.Combine(Environment.GetEnvironmentVariable("SystemRoot")!,
                "System32", "cmd.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                Arguments = "/d /c mklink /J \"" + junction + "\" \"" + outsideRoot + "\""
            };
            using (Process process = Process.Start(createJunction) ?? throw new InvalidOperationException("Could not start junction fixture."))
            {
                using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
                await process.WaitForExitAsync(timeout.Token);
                if (process.ExitCode != 0) throw new InvalidOperationException("Could not create junction fixture: " +
                    await process.StandardError.ReadToEndAsync());
            }

            string digest = Convert.ToHexString(SHA256.HashData(pinned));
            bool rejected = false;
            try
            {
                await using PinnedRuntimeLease lease = await PinnedRuntimeLease.OpenAsync(stageRoot, runtimeRoot,
                    new Dictionary<string, string> { [relative] = digest }, CancellationToken.None, checkedPath =>
                    {
                        if (!string.Equals(checkedPath, runtimeRoot, StringComparison.OrdinalIgnoreCase) || substituted)
                            return;
                        Directory.Move(runtimeRoot, displaced);
                        Directory.Move(junction, runtimeRoot);
                        substituted = true;
                    });
            }
            catch (IOException) { rejected = true; }
            if (!substituted || !rejected)
                throw new Exception("No-follow runtime open accepted a forced junction substitution.");
            Directory.Delete(runtimeRoot);
            Directory.Move(displaced, runtimeRoot);
        }
        finally
        {
            if (Directory.Exists(runtimeRoot) && (File.GetAttributes(runtimeRoot) & FileAttributes.ReparsePoint) != 0)
                Directory.Delete(runtimeRoot);
            if (Directory.Exists(displaced) && !Directory.Exists(runtimeRoot)) Directory.Move(displaced, runtimeRoot);
            try { Directory.Delete(baseRoot, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task VerifyAncestorAliasAsync()
    {
        string baseRoot = Path.Combine(Path.GetTempPath(), "cw-stage-ancestor-race-" + Guid.NewGuid().ToString("N"));
        string stageParent = Path.Combine(baseRoot, "parent");
        string stageRoot = Path.Combine(stageParent, "stage");
        string outsideParent = Path.Combine(baseRoot, "outside");
        string outsideStage = Path.Combine(outsideParent, "stage");
        string junction = Path.Combine(baseRoot, "parent-alias");
        string displaced = Path.Combine(baseRoot, "parent-original");
        string runtimeRoot = Path.Combine(stageRoot, "runtime");
        string outsideRuntime = Path.Combine(outsideStage, "runtime");
        string relative = "usr/bin/pinned-tool";
        byte[] pinned = "expected staged tool"u8.ToArray();
        Directory.CreateDirectory(Path.Combine(runtimeRoot, "usr", "bin"));
        Directory.CreateDirectory(Path.Combine(outsideRuntime, "usr", "bin"));
        await File.WriteAllBytesAsync(Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar)), pinned);
        await File.WriteAllBytesAsync(Path.Combine(outsideRuntime, relative.Replace('/', Path.DirectorySeparatorChar)),
            "outside tool bytes"u8.ToArray());
        bool swapped = false;
        try
        {
            ProcessStartInfo createJunction = new(Path.Combine(Environment.GetEnvironmentVariable("SystemRoot")!,
                "System32", "cmd.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                Arguments = "/d /c mklink /J \"" + junction + "\" \"" + outsideParent + "\""
            };
            using (Process process = Process.Start(createJunction) ?? throw new InvalidOperationException("Could not start ancestor junction fixture."))
            {
                using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
                await process.WaitForExitAsync(timeout.Token);
                if (process.ExitCode != 0) throw new InvalidOperationException("Could not create ancestor junction fixture: " +
                    await process.StandardError.ReadToEndAsync());
            }

            string digest = Convert.ToHexString(SHA256.HashData(pinned));
            bool rejected = false;
            try
            {
                await using PinnedRuntimeLease lease = await PinnedRuntimeLease.OpenAsync(stageRoot, runtimeRoot,
                    new Dictionary<string, string> { [relative] = digest }, CancellationToken.None, checkedPath =>
                    {
                        if (!string.Equals(checkedPath, stageRoot, StringComparison.OrdinalIgnoreCase) || swapped)
                            return;
                        Directory.Move(stageParent, displaced);
                        Directory.Move(junction, stageParent);
                        swapped = true;
                    });
            }
            catch (IOException) { rejected = true; }
            if (!swapped || !rejected)
                throw new Exception("Runtime handle accepted a stage-ancestor junction substitution.");
            Directory.Delete(stageParent);
            Directory.Move(displaced, stageParent);
        }
        finally
        {
            if (Directory.Exists(stageParent) && (File.GetAttributes(stageParent) & FileAttributes.ReparsePoint) != 0)
                Directory.Delete(stageParent);
            if (Directory.Exists(displaced) && !Directory.Exists(stageParent)) Directory.Move(displaced, stageParent);
            try { Directory.Delete(baseRoot, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task VerifyAboveStageBaseAliasAsync()
    {
        string probeRoot = Path.Combine(Path.GetTempPath(), "cw-above-stage-base-race-" + Guid.NewGuid().ToString("N"));
        string ancestor = Path.Combine(probeRoot, "ancestor");
        string baseRoot = Path.Combine(ancestor, "workspace");
        string stageRoot = Path.Combine(baseRoot, "stage");
        string outsideAncestor = Path.Combine(probeRoot, "outside");
        string outsideStage = Path.Combine(outsideAncestor, "workspace", "stage");
        string junction = Path.Combine(probeRoot, "ancestor-alias");
        string displaced = Path.Combine(probeRoot, "ancestor-original");
        string runtimeRoot = Path.Combine(stageRoot, "runtime");
        string outsideRuntime = Path.Combine(outsideStage, "runtime");
        string relative = "usr/bin/pinned-tool";
        byte[] pinned = "expected staged tool"u8.ToArray();
        Directory.CreateDirectory(Path.Combine(runtimeRoot, "usr", "bin"));
        Directory.CreateDirectory(Path.Combine(outsideRuntime, "usr", "bin"));
        await File.WriteAllBytesAsync(Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar)), pinned);
        await File.WriteAllBytesAsync(Path.Combine(outsideRuntime, relative.Replace('/', Path.DirectorySeparatorChar)),
            "outside tool bytes"u8.ToArray());
        bool swapped = false;
        try
        {
            ProcessStartInfo createJunction = new(Path.Combine(Environment.GetEnvironmentVariable("SystemRoot")!,
                "System32", "cmd.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                Arguments = "/d /c mklink /J \"" + junction + "\" \"" + outsideAncestor + "\""
            };
            using (Process process = Process.Start(createJunction) ?? throw new InvalidOperationException("Could not start above-base junction fixture."))
            {
                using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
                await process.WaitForExitAsync(timeout.Token);
                if (process.ExitCode != 0) throw new InvalidOperationException("Could not create above-base junction fixture: " +
                    await process.StandardError.ReadToEndAsync());
            }

            string digest = Convert.ToHexString(SHA256.HashData(pinned));
            bool rejected = false;
            try
            {
                await using PinnedRuntimeLease lease = await PinnedRuntimeLease.OpenAsync(stageRoot, runtimeRoot,
                    new Dictionary<string, string> { [relative] = digest }, CancellationToken.None, checkedPath =>
                    {
                        if (!string.Equals(checkedPath, stageRoot, StringComparison.OrdinalIgnoreCase) || swapped)
                            return;
                        Directory.Move(ancestor, displaced);
                        Directory.Move(junction, ancestor);
                        swapped = true;
                    });
            }
            catch (IOException) { rejected = true; }
            if (!swapped || !rejected)
                throw new Exception("Runtime handle accepted a junction substitution above the stage test base.");
            Directory.Delete(ancestor);
            Directory.Move(displaced, ancestor);
        }
        finally
        {
            if (Directory.Exists(ancestor) && (File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) != 0)
                Directory.Delete(ancestor);
            if (Directory.Exists(displaced) && !Directory.Exists(ancestor)) Directory.Move(displaced, ancestor);
            try { Directory.Delete(probeRoot, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task<bool> VerifySubstDriveAliasAsync()
    {
        HashSet<string> usedDrives = DriveInfo.GetDrives().Select(drive => drive.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        char driveLetter = "ZYXWVUT".FirstOrDefault(letter => !usedDrives.Contains(letter + @":\"));
        if (driveLetter == default)
        {
            Console.WriteLine("SKIP SUBST drive alias probe: no free DOS drive letter.");
            return false;
        }
        string substPath = Path.Combine(Environment.GetEnvironmentVariable("SystemRoot")!, "System32", "subst.exe");
        if (!File.Exists(substPath))
        {
            Console.WriteLine("SKIP SUBST drive alias probe: system subst.exe is unavailable.");
            return false;
        }
        string baseRoot = Path.Combine(Path.GetTempPath(), "cw-subst-drive-" + Guid.NewGuid().ToString("N"));
        string stageRoot = Path.Combine(baseRoot, "stage");
        string runtimeRoot = Path.Combine(stageRoot, "runtime");
        string relative = "usr/bin/pinned-tool";
        string file = Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        byte[] bytes = "pinned bytes"u8.ToArray();
        await File.WriteAllBytesAsync(file, bytes);
        bool mapped = false;
        try
        {
            try
            {
                await RunSubstAsync(substPath, [driveLetter + ":", baseRoot]);
                mapped = true;
            }
            catch
            {
                mapped = Directory.Exists(driveLetter + @":\");
                throw;
            }
            string aliasedStage = driveLetter + @":\stage";
            string aliasedRuntime = driveLetter + @":\stage\runtime";
            bool refused = false;
            try
            {
                await using PinnedRuntimeLease lease = await PinnedRuntimeLease.OpenAsync(aliasedStage,
                    aliasedRuntime, new Dictionary<string, string>
                    {
                        [relative] = Convert.ToHexString(SHA256.HashData(bytes))
                    }, CancellationToken.None);
            }
            catch (IOException ex) { refused = ex.Message.Contains("DOS drive substitution", StringComparison.Ordinal); }
            if (!refused) throw new Exception("Pinned runtime lease did not explicitly reject a SUBST drive alias.");
            return true;
        }
        finally
        {
            if (mapped) await RunSubstAsync(substPath, [driveLetter + ":", "/D"]);
            string tempRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
            string fullRoot = Path.GetFullPath(baseRoot);
            if (!fullRoot.StartsWith(tempRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("SUBST probe cleanup target escaped the current user's temp root.");
            if (Directory.Exists(fullRoot)) Directory.Delete(fullRoot, recursive: true);
        }
    }

    private static async Task RunSubstAsync(string executable, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo start = new(executable) { UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start SUBST probe.");
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        await process.WaitForExitAsync(timeout.Token);
        if (process.ExitCode != 0) throw new InvalidOperationException("SUBST probe command failed: " + process.ExitCode);
    }
}
