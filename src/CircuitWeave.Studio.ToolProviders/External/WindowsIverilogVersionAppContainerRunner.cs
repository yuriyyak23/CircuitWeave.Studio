// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Runs only pinned Icarus version and compile-only actions from a private package/input snapshot.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsIverilogVersionAppContainerRunner(
    string executablePath, IverilogRuntimeProfile runtime) : IToolProcessRunner
{
    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Icarus version inspection requires Windows x64.");
        ArgumentNullException.ThrowIfNull(runtime);
        bool versionAction = launch.Arguments.SequenceEqual(["-V"], StringComparer.Ordinal);
        bool compileAction = launch.Arguments.SequenceEqual(IverilogSyntaxCheck.CompileAction.ExactArguments,
            StringComparer.Ordinal);
        AppContainerInputTreeManifest inputTree = launch.AppContainerInputTree ??
            new AppContainerInputTreeManifest(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]);
        bool validInput = versionAction
            ? inputTree.FileSha256.Count == 0 && inputTree.Directories.Count == 1 && inputTree.Directories.Contains("")
            : compileAction && inputTree.FileSha256.Count == 1 &&
              inputTree.FileSha256.ContainsKey(IverilogSyntaxCheck.StagedName) &&
              inputTree.Directories.Count == 1 && inputTree.Directories.Contains("");
        if (!SafeToolPaths.Equal(launch.ExecutablePath, executablePath) ||
            !(versionAction || compileAction) || !validInput ||
            !runtime.FileSha256.TryGetValue("bin/iverilog.exe", out string? exePin) ||
            !string.Equals(launch.ExecutableSha256, exePin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only pinned Icarus -V and compile-only actions over the exact staged input are registered.");
        string tempRoot = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        SafeToolPaths.CheckComponentsNoLinks(launch.WorkingDirectory, directory: true);
        if (!SafeToolPaths.Equal(Path.GetDirectoryName(launch.WorkingDirectory)!, tempRoot) ||
            !Path.GetFileName(launch.WorkingDirectory).StartsWith("cw-iverilog-", StringComparison.Ordinal))
            throw new InvalidDataException("Icarus action requires its private temporary input stage.");

        IverilogRuntimeSnapshot current = await IverilogRuntimeSnapshot.CaptureAsync(executablePath, cancellationToken);
        if (!Matches(current)) throw new InvalidDataException("STALE: Icarus runtime changed before launch.");

        using WindowsAppContainerRunJournal journal = WindowsAppContainerRunJournal.Begin();
        string installPath = Path.Combine(journal.RunDirectory, "install");
        Dictionary<string, string> installPins = new(runtime.FileSha256, StringComparer.OrdinalIgnoreCase);
        string[] installDirectories = ["", "bin", "lib", "lib/ivl", "lib/ivl/include"];
        journal.PlanDirectory("install", installPath, installPins, installDirectories);
        foreach (string relative in installDirectories.Where(x => x.Length > 0))
            Directory.CreateDirectory(Path.Combine(installPath, relative.Replace('/', Path.DirectorySeparatorChar)));
        string stagePath = Path.Combine(journal.RunDirectory, "stage");
        journal.PlanDirectory("private-stage", stagePath, inputTree.FileSha256, inputTree.Directories);

        string profileName = "CircuitWeave.Iverilog." + journal.RunId;
        journal.PlanProfile(profileName);
        IntPtr sid = IntPtr.Zero;
        try
        {
            foreach ((string key, string hash) in runtime.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string source = Path.Combine(runtime.SuiteRoot, key.Replace('/', Path.DirectorySeparatorChar));
                SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
                string target = Path.Combine(installPath, key.Replace('/', Path.DirectorySeparatorChar));
                await using (FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await using (FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                    await input.CopyToAsync(output, cancellationToken);
                await using FileStream copied = new(target, FileMode.Open, FileAccess.Read, FileShare.Read,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                byte[] digest = await SHA256.HashDataAsync(copied, cancellationToken);
                if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(hash)))
                    throw new InvalidDataException("STALE: Icarus runtime copy differs from its profile pin.");
            }

            int hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profileName,
                profileName, "CircuitWeave temporary Icarus action", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            SecurityIdentifier container = new(sid);
            string privateTemp = journal.CreatePrivateTempDirectory(container, profileName);
            DirectoryInfo privateStage = await WindowsPinnedToolAppContainer.CopyInputTreeAsync(
                launch.WorkingDirectory, inputTree, "cw-iverilog-private-", cancellationToken, stagePath);
            await using WindowsAppContainerReadOnlyTreeLease installLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(installPath, installPins,
                    installDirectories, container, cancellationToken, IverilogRuntimeSnapshot.MaximumTotalBytes);
            await using WindowsAppContainerReadOnlyTreeLease stageLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(privateStage.FullName,
                    inputTree.FileSha256, inputTree.Directories, container, cancellationToken);

            string stagedExe = Path.Combine(installPath, "bin", "iverilog.exe");
            Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
            {
                ["PATH"] = Path.Combine(installPath, "bin") + ";" + Path.Combine(installPath, "lib"),
                ["IVERILOG_ROOT"] = installPath,
                ["YOSYSHQ_ROOT"] = installPath
            };
            string[] stagedArguments = launch.Arguments.ToArray();
            ToolLaunchSpec stagedLaunch = new(stagedExe, privateStage.FullName, stagedArguments, environment,
                launch.MaximumOutputBytesPerStream, exePin, launch.MaximumInputBytes,
                inputTree);
            string exactArguments = string.Join(" ", stagedArguments);
            return await WindowsSlangAppContainerRunner.RunOneShotAsync(stagedExe, exactArguments, stagedLaunch,
                sid, cancellationToken, privateTemp, childCreated: journal.RecordChild, additionalEnvironment: environment);
        }
        finally
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            try { journal.CleanupAndComplete(); }
            catch (Exception ex) { throw new ToolCleanupUnconfirmedException("AppContainer journal cleanup unconfirmed.", ex); }
        }
    }

    private bool Matches(IverilogRuntimeSnapshot snapshot) =>
        SafeToolPaths.Equal(snapshot.SuiteRoot, runtime.SuiteRoot) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(snapshot.IdentitySha256),
            Convert.FromHexString(runtime.IdentitySha256)) &&
        snapshot.FileSha256.Count == runtime.FileSha256.Count && snapshot.FileSha256.All(x =>
            runtime.FileSha256.TryGetValue(x.Key, out string? pin) &&
            string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase));
}
