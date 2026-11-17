// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Runs only pinned iverilog -V from a private copy of its package support tree.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsIverilogVersionAppContainerRunner(
    string executablePath, IverilogRuntimeProfile runtime) : IToolProcessRunner
{
    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Icarus version inspection requires Windows x64.");
        ArgumentNullException.ThrowIfNull(runtime);
        if (!SafeToolPaths.Equal(launch.ExecutablePath, executablePath) ||
            !launch.Arguments.SequenceEqual(["-V"], StringComparer.Ordinal) ||
            !runtime.FileSha256.TryGetValue("bin/iverilog.exe", out string? exePin) ||
            !string.Equals(launch.ExecutableSha256, exePin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only the exact pinned Icarus -V invocation is registered.");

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
        journal.PlanDirectory("private-stage", stagePath,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]);
        Directory.CreateDirectory(stagePath);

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
                profileName, "CircuitWeave temporary Icarus version query", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            SecurityIdentifier container = new(sid);
            await using WindowsAppContainerReadOnlyTreeLease installLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(installPath, installPins,
                    installDirectories, container, cancellationToken, IverilogRuntimeSnapshot.MaximumTotalBytes);
            await using WindowsAppContainerReadOnlyTreeLease stageLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(stagePath,
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""], container, cancellationToken);

            string stagedExe = Path.Combine(installPath, "bin", "iverilog.exe");
            Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
            {
                ["PATH"] = Path.Combine(installPath, "bin") + ";" + Path.Combine(installPath, "lib"),
                ["IVERILOG_ROOT"] = installPath,
                ["YOSYSHQ_ROOT"] = installPath
            };
            ToolLaunchSpec stagedLaunch = new(stagedExe, stagePath, ["-V"], environment,
                launch.MaximumOutputBytesPerStream, exePin, launch.MaximumInputBytes,
                new AppContainerInputTreeManifest(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]));
            return await WindowsSlangAppContainerRunner.RunOneShotAsync(stagedExe, "-V", stagedLaunch,
                sid, cancellationToken, childCreated: journal.RecordChild, additionalEnvironment: environment);
        }
        finally
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            journal.CleanupAndComplete();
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
