// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Runs only pinned Verilator --version from a private copy of its bounded DLL inventory.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsVerilatorVersionAppContainerRunner(
    string executablePath, VerilatorRuntimeProfile runtime) : IToolProcessRunner
{
    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Verilator version inspection requires Windows x64.");
        ArgumentNullException.ThrowIfNull(runtime);
        if (!SafeToolPaths.Equal(launch.ExecutablePath, executablePath) ||
            !launch.Arguments.SequenceEqual(["--version"], StringComparer.Ordinal) ||
            !runtime.FileSha256.TryGetValue("bin/verilator_bin.exe", out string? exePin) ||
            !string.Equals(launch.ExecutableSha256, exePin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only the exact pinned Verilator --version invocation is registered.");

        VerilatorRuntimeSnapshot current = await VerilatorRuntimeSnapshot.CaptureAsync(executablePath, cancellationToken);
        if (!Matches(current)) throw new InvalidDataException("STALE: Verilator runtime changed before launch.");

        using WindowsAppContainerRunJournal journal = WindowsAppContainerRunJournal.Begin();
        string installPath = Path.Combine(journal.RunDirectory, "install");
        Dictionary<string, string> installPins = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string hash) in runtime.FileSha256)
            installPins.Add(Path.GetFileName(key), hash);
        journal.PlanDirectory("install", installPath, installPins, [""]);
        Directory.CreateDirectory(installPath);
        string stagePath = Path.Combine(journal.RunDirectory, "stage");
        journal.PlanDirectory("private-stage", stagePath,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]);
        Directory.CreateDirectory(stagePath);

        string profileName = "CircuitWeave.Verilator." + journal.RunId;
        journal.PlanProfile(profileName);
        IntPtr sid = IntPtr.Zero;
        try
        {
            foreach ((string key, string hash) in runtime.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string source = key.StartsWith("bin/", StringComparison.Ordinal)
                    ? Path.Combine(runtime.BinDirectory, key[4..])
                    : Path.Combine(runtime.LibraryDirectory, key[4..]);
                SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
                string target = Path.Combine(installPath, Path.GetFileName(key));
                await using (FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await using (FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                    await input.CopyToAsync(output, cancellationToken);
                await using FileStream copied = new(target, FileMode.Open, FileAccess.Read, FileShare.Read,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                byte[] digest = await SHA256.HashDataAsync(copied, cancellationToken);
                if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(hash)))
                    throw new InvalidDataException("STALE: Verilator runtime copy differs from its profile pin.");
            }

            int hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profileName,
                profileName, "CircuitWeave temporary Verilator version query", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            SecurityIdentifier container = new(sid);
            string privateTemp = journal.CreatePrivateTempDirectory(container, profileName);
            await using WindowsAppContainerReadOnlyTreeLease installLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(installPath, installPins, [""],
                    container, cancellationToken, VerilatorRuntimeSnapshot.MaximumTotalBytes);
            await using WindowsAppContainerReadOnlyTreeLease stageLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(stagePath,
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""], container, cancellationToken);
            string stagedExe = Path.Combine(installPath, "verilator_bin.exe");
            ToolLaunchSpec stagedLaunch = new(stagedExe, stagePath, ["--version"],
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                launch.MaximumOutputBytesPerStream, exePin, launch.MaximumInputBytes,
                new AppContainerInputTreeManifest(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]));
            return await WindowsSlangAppContainerRunner.RunOneShotAsync(stagedExe, "--version", stagedLaunch,
                sid, cancellationToken, privateTemp, childCreated: journal.RecordChild);
        }
        finally
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            journal.CleanupAndComplete();
        }
    }

    private bool Matches(VerilatorRuntimeSnapshot snapshot) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(snapshot.IdentitySha256),
            Convert.FromHexString(runtime.IdentitySha256)) &&
        snapshot.FileSha256.Count == runtime.FileSha256.Count && snapshot.FileSha256.All(x =>
            runtime.FileSha256.TryGetValue(x.Key, out string? hash) &&
            string.Equals(hash, x.Value, StringComparison.OrdinalIgnoreCase));
}
