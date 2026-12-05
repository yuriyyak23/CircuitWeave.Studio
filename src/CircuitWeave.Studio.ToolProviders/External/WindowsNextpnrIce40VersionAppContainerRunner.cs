// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Runs only nextpnr-ice40 --version from its copied, digest-pinned native runtime.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsNextpnrIce40VersionAppContainerRunner(
    string executablePath, NextpnrIce40RuntimeProfile runtime) : IToolProcessRunner
{
    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("nextpnr-ice40 version inspection requires Windows x64.");
        ArgumentNullException.ThrowIfNull(runtime);
        bool launchHasEmptyInput = launch.AppContainerInputTree is null ||
            launch.AppContainerInputTree.FileSha256.Count == 0 &&
            launch.AppContainerInputTree.Directories.Count == 1 &&
            launch.AppContainerInputTree.Directories.Contains("");
        if (!SafeToolPaths.Equal(launch.ExecutablePath, executablePath) ||
            !launch.Arguments.SequenceEqual(["--version"], StringComparer.Ordinal) ||
            !runtime.FileSha256.TryGetValue("bin/nextpnr-ice40.exe", out string? executablePin) ||
            !string.Equals(launch.ExecutableSha256, executablePin, StringComparison.OrdinalIgnoreCase) ||
            !launchHasEmptyInput)
            throw new InvalidDataException("Only the exact pinned, empty-input nextpnr-ice40 --version action is registered.");

        NextpnrIce40RuntimeSnapshot current = await NextpnrIce40RuntimeSnapshot.CaptureAsync(
            executablePath, cancellationToken);
        if (!current.Matches(runtime))
            throw new InvalidDataException("STALE: nextpnr-ice40 runtime differs from the trusted profile before launch.");

        using WindowsAppContainerRunJournal journal = WindowsAppContainerRunJournal.Begin();
        string installPath = Path.Combine(journal.RunDirectory, "install");
        Dictionary<string, string> installPins = new(runtime.FileSha256, StringComparer.Ordinal);
        string[] installDirectories = RequiredDirectories(installPins.Keys);
        journal.PlanDirectory("install", installPath, installPins, installDirectories);
        Directory.CreateDirectory(installPath);

        string stagePath = Path.Combine(journal.RunDirectory, "stage");
        Dictionary<string, string> emptyFiles = new(StringComparer.OrdinalIgnoreCase);
        journal.PlanDirectory("private-stage", stagePath, emptyFiles, [""]);
        Directory.CreateDirectory(stagePath);

        string profileName = "CircuitWeave.NextpnrIce40." + journal.RunId;
        journal.PlanProfile(profileName);
        IntPtr sid = IntPtr.Zero;
        try
        {
            foreach ((string relative, string expectedSha) in installPins.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string source = Path.Combine(runtime.SuiteRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
                string target = Path.Combine(installPath, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using (FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await using (FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                    await input.CopyToAsync(output, cancellationToken);
                await using FileStream copied = new(target, FileMode.Open, FileAccess.Read, FileShare.Read,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                byte[] digest = await SHA256.HashDataAsync(copied, cancellationToken);
                if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(expectedSha)))
                    throw new InvalidDataException("STALE: copied nextpnr-ice40 runtime differs from the trusted pin.");
            }

            int hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profileName,
                profileName, "CircuitWeave temporary nextpnr version query", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            SecurityIdentifier container = new(sid);
            string privateTemp = journal.CreatePrivateTempDirectory(container, profileName);
            await using WindowsAppContainerReadOnlyTreeLease installLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(installPath, installPins,
                    installDirectories, container, cancellationToken,
                    NextpnrIce40RuntimeSnapshot.MaximumTotalBytes);
            await using WindowsAppContainerReadOnlyTreeLease stageLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(stagePath, emptyFiles,
                    [""], container, cancellationToken);

            string stagedExe = Path.Combine(installPath, "bin", "nextpnr-ice40.exe");
            string stagedLib = Path.Combine(installPath, "lib");
            string stagedPlugins = Path.Combine(stagedLib, "qt6", "plugins");
            Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
            {
                ["PATH"] = Path.Combine(installPath, "bin") + ";" + stagedLib,
                ["QT_PLUGIN_PATH"] = stagedPlugins,
                ["QT_QPA_PLATFORM"] = "offscreen"
            };
            AppContainerInputTreeManifest emptyInput = new(emptyFiles, [""]);
            ToolLaunchSpec stagedLaunch = new(stagedExe, stagePath, ["--version"], environment,
                launch.MaximumOutputBytesPerStream, executablePin, launch.MaximumInputBytes, emptyInput);
            return await WindowsSlangAppContainerRunner.RunOneShotAsync(stagedExe, "--version",
                stagedLaunch, sid, cancellationToken, privateTemp,
                childCreated: journal.RecordChild, additionalEnvironment: environment);
        }
        finally
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            try { journal.CleanupAndComplete(); }
            catch (Exception ex) { throw new ToolCleanupUnconfirmedException("AppContainer journal cleanup unconfirmed.", ex); }
        }
    }

    private static string[] RequiredDirectories(IEnumerable<string> files)
    {
        HashSet<string> directories = new(StringComparer.Ordinal) { "" };
        foreach (string file in files)
        {
            string? parent = Path.GetDirectoryName(file.Replace('/', Path.DirectorySeparatorChar));
            while (!string.IsNullOrEmpty(parent))
            {
                string relative = parent.Replace('\\', '/');
                directories.Add(relative);
                parent = Path.GetDirectoryName(parent);
            }
        }
        return directories.OrderBy(x => x.Count(c => c == '/')).ThenBy(x => x, StringComparer.Ordinal).ToArray();
    }
}
