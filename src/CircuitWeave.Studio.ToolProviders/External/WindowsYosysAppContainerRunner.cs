using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders.External;

public static class YosysExecutionPolicy
{
    public static bool IsSourceExecutionEnabled => false;
    public const string SourceExecutionBlockedReason = "Yosys source execution is disabled because AppContainer can read some files outside the selected stage via HDL includes.";
}

/// <summary>Confined, fixed-action runner for the approved Windows Yosys installation.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsYosysAppContainerRunner(YosysWindowsInstallation installation) : IToolProcessRunner
{
    public static string IdentityArgument(YosysWindowsInstallation installation) =>
        "studio-identity-" + installation.IdentitySha256;

    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Yosys confinement requires Windows x64.");
        ArgumentNullException.ThrowIfNull(installation);
        if (!SafeToolPaths.Equal(launch.ExecutablePath, installation.ExecutablePath) ||
            !launch.ExecutableSha256.Equals(installation.FileSha256["yosys.exe"], StringComparison.OrdinalIgnoreCase) ||
            launch.Arguments.Count < 2 || launch.Arguments[0] != IdentityArgument(installation))
            throw new InvalidDataException("Yosys installation differs from the approved identity.");

        string arguments;
        bool structuralRun;
        bool versionInspection = launch.Arguments.Count == 2 && launch.Arguments[1] == "-V";
        if (versionInspection)
        { arguments = "-V"; structuralRun = false; }
        else if (launch.Arguments.Count == 6 && launch.Arguments[1] == "-Q" && launch.Arguments[2] == "-T" &&
                 launch.Arguments[3] == "-q" && launch.Arguments[4] == "-p" &&
                 Regex.IsMatch(launch.Arguments[5], @"\Aread_verilog -sv(?:(?: -I(?:[A-Za-z0-9_][A-Za-z0-9_.-]*/)*[A-Za-z0-9_][A-Za-z0-9_.-]*)|(?: -D[A-Za-z_][A-Za-z0-9_]*=[A-Za-z0-9_]+)|(?: (?:[A-Za-z0-9_][A-Za-z0-9_.-]*/)*[A-Za-z0-9_][A-Za-z0-9_.-]*\.(?:v|sv)))+; hierarchy -top [A-Za-z_][A-Za-z0-9_]{0,127}; proc; opt; write_json\z", RegexOptions.CultureInvariant))
        { arguments = launch.Arguments[5]; structuralRun = true; }
        else throw new InvalidDataException("Only the fixed Yosys version or structural action is supported.");
        AppContainerInputTreeManifest sourceTree = launch.AppContainerInputTree ??
            throw new InvalidDataException("Yosys broker requires host-created stage pins for every action.");
        if (versionInspection && (sourceTree.FileSha256.Count != 0 || sourceTree.Directories.Count != 1 ||
                !string.Equals(sourceTree.Directories.Single(), "", StringComparison.Ordinal) ||
                launch.Environment.Count != 0))
            throw new InvalidDataException("Yosys version inspection requires an empty input tree and environment.");
        if (structuralRun && !YosysExecutionPolicy.IsSourceExecutionEnabled)
            throw new InvalidDataException("BLOCKED: " + YosysExecutionPolicy.SourceExecutionBlockedReason);

        string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        SafeToolPaths.CheckComponentsNoLinks(temp, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(launch.WorkingDirectory, directory: true);
        if (!SafeToolPaths.Equal(Path.GetDirectoryName(launch.WorkingDirectory)!, temp) ||
            !Path.GetFileName(launch.WorkingDirectory).StartsWith("cw-yosys-", StringComparison.Ordinal))
            throw new InvalidDataException("Expected a temporary Studio Yosys source stage.");

        using WindowsAppContainerRunJournal journal = WindowsAppContainerRunJournal.Begin();
        Dictionary<string, string> installPins = installation.FileSha256.ToDictionary(entry => entry.Key,
            entry => entry.Value, StringComparer.OrdinalIgnoreCase);
        string binPath = Path.Combine(journal.RunDirectory, "install");
        journal.PlanDirectory("install", binPath, installPins, [""]);
        Directory.CreateDirectory(binPath);
        DirectoryInfo bin = new(binPath);
        string profile = "CircuitWeave.Yosys." + journal.RunId;
        journal.PlanProfile(profile);
        IntPtr sid = IntPtr.Zero;
        DirectoryInfo? privateStage = null;
        try
        {
            foreach ((string? name, string? digest) in installation.FileSha256)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string original = name == "yosys.exe" ? installation.ExecutablePath : Path.Combine(installation.LibraryDirectory, name);
                SafeToolPaths.CheckComponentsNoLinks(original, directory: false);
                string target = Path.Combine(bin.FullName, name);
                await using (FileStream source = new FileStream(original, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous))
                await using (FileStream destination = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
                {
                    await source.CopyToAsync(destination, cancellationToken);
                }
                await using FileStream copied = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
                byte[] actual = await SHA256.HashDataAsync(copied, cancellationToken);
                if (!CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(digest)))
                    throw new InvalidDataException("STALE: Yosys executable or dependency differs from the approved identity.");
            }
            int hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profile, profile,
                "CircuitWeave temporary Yosys process", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            SecurityIdentifier container = new SecurityIdentifier(sid);
            string privateTemp = journal.CreatePrivateTempDirectory(container, profile);
            string privateStagePath = Path.Combine(journal.RunDirectory, "stage");
            journal.PlanDirectory("private-stage", privateStagePath, sourceTree.FileSha256, sourceTree.Directories);
            privateStage = await WindowsPinnedToolAppContainer.CopyInputTreeAsync(launch.WorkingDirectory,
                sourceTree, "cw-yosys-", cancellationToken, privateStagePath);
            ToolLaunchSpec privateLaunch = new ToolLaunchSpec(launch.ExecutablePath, privateStage.FullName,
                launch.Arguments, launch.Environment, launch.MaximumOutputBytesPerStream,
                launch.ExecutableSha256, launch.MaximumInputBytes, sourceTree);
            await using WindowsAppContainerReadOnlyTreeLease installLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(bin.FullName, installPins, [""], container,
                    cancellationToken, WindowsAppContainerReadOnlyTreeLease.MaximumInstallationBytes);
            await using WindowsAppContainerReadOnlyTreeLease sourceLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(privateStage.FullName,
                    sourceTree.FileSha256, sourceTree.Directories, container, cancellationToken);
            return await WindowsSlangAppContainerRunner.RunOneShotAsync(Path.Combine(bin.FullName, "yosys.exe"),
                arguments, privateLaunch, sid, cancellationToken, privateTemp, childCreated: journal.RecordChild);
        }
        finally
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            journal.CleanupAndComplete();
        }
    }
}
