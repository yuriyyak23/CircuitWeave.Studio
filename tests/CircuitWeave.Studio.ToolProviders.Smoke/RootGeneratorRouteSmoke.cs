using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using System.Text;

internal static class RootGeneratorRouteSmoke
{
    public static async Task RunAsync()
    {
        RecordingRunner runner = new();
        await WslCgroupProcessRunner.RunRootGeneratorRouteAsync(runner, "wsl.exe", "Ubuntu",
            "/runtime", "/runtime/loader", "/runtime/lib", "/runtime/dash",
            "/runtime/python3", "/runtime/driver",
            "/runtime/driver/tools/linux/run-csharp-hls-generator-route.py",
            ["--capture", "/private/capture.json"], ".",
            ["usr/bin/python3", "capture/dotnet/dotnet", "usr/bin/bwrap", "usr/bin/cw-cgroup-dir"],
            new Dictionary<string, string>(),
            1024, TimeSpan.FromSeconds(5), CancellationToken.None);

        if (runner.Launches.Count != 2)
            throw new Exception("Root generator route did not perform one guest run followed by confirmed cleanup.");
        string setup = runner.Launches[0].Arguments.Last();
        if (!runner.Launches[0].Arguments.Contains("root") ||
            !setup.Contains("/sys/fs/cgroup/cw-studio-", StringComparison.Ordinal) ||
            !setup.Contains("export PATH='/runtime/usr/bin'", StringComparison.Ordinal) ||
            !setup.Contains("export PYTHONHOME='/runtime/usr'", StringComparison.Ordinal) ||
            !setup.Contains("'/runtime/python3' '-B' '-I' '-S' '-c'", StringComparison.Ordinal) ||
            !setup.Contains("/usr/bin/chmod -R go-w", StringComparison.Ordinal) ||
            !setup.Contains("'/runtime/usr/bin/cw-cgroup-dir' mkdir", StringComparison.Ordinal) ||
            !setup.Contains("'/runtime/driver/tools/linux/run-csharp-hls-generator-route.py'", StringComparison.Ordinal) ||
            !Encoding.UTF8.GetString(runner.Launches[0].StandardInput ?? []).Contains("capture/dotnet/dotnet", StringComparison.Ordinal) ||
            setup.Contains("cw-run-nobody", StringComparison.Ordinal))
            throw new Exception("Root route did not retain cgroup limits and invoke only the pinned coordinator as root: " +
                string.Join(" | ", runner.Launches[0].Arguments));

        RecordingRunner refused = new();
        try
        {
            await WslCgroupProcessRunner.RunRootGeneratorRouteAsync(refused, "wsl.exe", "Ubuntu",
                "/runtime", "/runtime/loader", "/runtime/lib", "/runtime/dash",
                "/runtime/python3", "/runtime/driver", "/runtime/driver/custom-route.py",
                [], ".", ["usr/bin/python3", "capture/dotnet/dotnet", "usr/bin/bwrap", "usr/bin/cw-cgroup-dir"],
                new Dictionary<string, string>(), 1024,
                TimeSpan.FromSeconds(5), CancellationToken.None);
            throw new Exception("Root route accepted an entrypoint outside Core's pinned generator coordinator.");
        }
        catch (InvalidDataException)
        {
            if (refused.Launches.Count != 0)
                throw new Exception("Invalid root route entrypoint reached WSL before refusal.");
        }

        RecordingRunner outsideRuntime = new();
        try
        {
            await WslCgroupProcessRunner.RunRootGeneratorRouteAsync(outsideRuntime, "wsl.exe", "Ubuntu",
                "/runtime", "/runtime/loader", "/runtime/lib", "/runtime/dash",
                "/home/user/python3", "/runtime/driver",
                "/runtime/driver/tools/linux/run-csharp-hls-generator-route.py",
                [], ".", ["usr/bin/python3", "capture/dotnet/dotnet", "usr/bin/bwrap", "usr/bin/cw-cgroup-dir"],
                new Dictionary<string, string>(), 1024,
                TimeSpan.FromSeconds(5), CancellationToken.None);
            throw new Exception("Root route accepted an unpinned Python runtime outside the runtime root.");
        }
        catch (InvalidDataException)
        {
            if (outsideRuntime.Launches.Count != 0)
                throw new Exception("Unpinned Python runtime reached WSL before refusal.");
        }

        Console.WriteLine("PASS root generator route is limited to the pinned coordinator, remains in a disposable cgroup, and confirms cleanup");

        RecordingRunner stagedRunner = new();
        await WslCgroupProcessRunner.RunAsync(stagedRunner, "wsl.exe", "Ubuntu",
            "/runtime", "/runtime/loader", "/runtime/lib", "/runtime/dash",
            ["/runtime/tool"], ".", new Dictionary<string, string>(), 1024,
            TimeSpan.FromSeconds(5), CancellationToken.None,
            shellLoaderWsl: "/host/loader", shellLibraryWsl: "/host/lib",
            runtimeExecutablePaths: ["usr/bin/cw-cgroup-dir", "usr/bin/cw-run-nobody"],
            shellDashWsl: "/usr/bin/dash",
            writableOutputDirectoriesWsl: ["/stage/output"]);
        string stagedSetup = stagedRunner.Launches[0].Arguments.Last();
        if (stagedRunner.Launches.Count != 2 ||
            !stagedRunner.Launches[0].Arguments.Contains("/host/loader") ||
            !stagedRunner.Launches[0].Arguments.Contains("/usr/bin/dash") ||
            !stagedSetup.Contains("/usr/bin/chmod -R go-w", StringComparison.Ordinal) ||
            !stagedSetup.Contains("/usr/bin/chmod 777 -- '/stage/output'", StringComparison.Ordinal) ||
            !stagedSetup.Contains("'/runtime/usr/bin/cw-cgroup-dir'", StringComparison.Ordinal) ||
            !stagedSetup.Contains("'/runtime/usr/bin/cw-run-nobody'", StringComparison.Ordinal))
            throw new Exception("Ordinary staged WSL route did not restore pinned executable modes under the host shell.");
        Console.WriteLine("PASS ordinary staged WSL route restores only pinned executables before using the hash-locked cgroup helper");

        RecordingRunner unsafeOutput = new();
        try
        {
            await WslCgroupProcessRunner.RunAsync(unsafeOutput, "wsl.exe", "Ubuntu",
                "/runtime", "/runtime/loader", "/runtime/lib", "/runtime/dash",
                ["/runtime/tool"], ".", new Dictionary<string, string>(), 1024,
                TimeSpan.FromSeconds(5), CancellationToken.None,
                writableOutputDirectoriesWsl: ["/stage/../outside"]);
            throw new Exception("Staged WSL route accepted an output path containing traversal.");
        }
        catch (InvalidDataException)
        {
            if (unsafeOutput.Launches.Count != 0)
                throw new Exception("Malformed WSL output path reached process launch before refusal.");
        }
        Console.WriteLine("PASS staged WSL output directory grant rejects traversal before process launch");
    }

    private sealed class RecordingRunner : IToolProcessRunner
    {
        public List<ToolLaunchSpec> Launches { get; } = [];

        public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
        {
            Launches.Add(launch);
            return Task.FromResult(new ToolProcessResult(0, [], [], false));
        }
    }
}
