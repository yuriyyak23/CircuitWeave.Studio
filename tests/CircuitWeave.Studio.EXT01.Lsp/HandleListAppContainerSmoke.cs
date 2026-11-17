using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

/// <summary>Explicit test-only check that the shared AppContainer runner inherits only stdio handles.</summary>
internal static class HandleListAppContainerSmoke
{
    public static async Task RunAsync(string fixturePath)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The handle-list AppContainer probe requires Windows x64.");
        string executable = Path.GetFullPath(fixturePath);
        if (!File.Exists(executable) || !string.Equals(Path.GetFileName(executable), "job-handle-probe.exe",
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pass the locally built job-handle-probe.exe fixture.");

        Native.SecurityAttributes security = new Native.SecurityAttributes
        {
            Length = Marshal.SizeOf<Native.SecurityAttributes>(),
            InheritHandle = true
        };
        using SafeWaitHandle allowed = Native.CreateEvent(ref security, true, false, null);
        using SafeWaitHandle excluded = Native.CreateEvent(ref security, true, false, null);
        if (allowed.IsInvalid || excluded.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create inheritable test events.");

        DirectoryInfo stage = Directory.CreateTempSubdirectory("cw-handle-probe-");
        try
        {
            string digest = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(executable)));
            var launch = new ToolLaunchSpec(executable, stage.FullName, [], new Dictionary<string, string>(),
                maximumOutputBytesPerStream: 4096, executableSha256: digest, maximumInputBytes: 0);
            using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            ToolProcessResult ping = await WindowsPinnedToolAppContainer.RunAsync(launch,
                "job-handle-probe.exe", "cw-handle-probe-", "--appcontainer-ping", deadline.Token);
            if (ping.ExitCode != 42)
                throw new InvalidDataException($"AppContainer fixture launch control failed (exit {ping.ExitCode}).");
            Console.WriteLine("PASS native handle fixture launched inside AppContainer");

            string undeclared = Path.Combine(stage.FullName, "undeclared.txt");
            await File.WriteAllTextAsync(undeclared, "must not enter private copy");
            try
            {
                await WindowsPinnedToolAppContainer.RunAsync(launch, "job-handle-probe.exe",
                    "cw-handle-probe-", "--appcontainer-ping", deadline.Token);
                throw new InvalidDataException("Undeclared source-stage entry was copied into an AppContainer private stage.");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("differs from its pinned manifest", StringComparison.Ordinal))
            {
                Console.WriteLine("PASS private AppContainer staging refused an undeclared source-stage entry");
            }
            finally { File.Delete(undeclared); }

            List<string> observations = [];
            foreach (SafeWaitHandle candidate in new[] { allowed, excluded })
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                ToolProcessResult result = await WindowsPinnedToolAppContainer.RunAsync(launch,
                    "job-handle-probe.exe", "cw-handle-probe-",
                    "--handle-query " + HandleNumber(candidate), deadline.Token);
                if (!result.StdoutText.StartsWith("HANDLE_QUERY_STARTED\n", StringComparison.Ordinal))
                    throw new InvalidDataException("AppContainer handle query did not reach the fixture.");
                // An absent handle is reported as FALSE on ordinary processes. Windows
                // strict handle checking may instead terminate the AppContainer child
                // with STATUS_INVALID_HANDLE; both outcomes deny the queried handle.
                if (result.ExitCode == 42 || (result.ExitCode != 50 &&
                    result.ExitCode != unchecked((int)0xC0000008)))
                    throw new InvalidDataException($"AppContainer child could use unrelated handle (exit {result.ExitCode}).");
                if (Native.WaitForSingleObject(candidate, 0) != Native.WaitTimeout)
                    throw new InvalidDataException("An unrelated inheritable event was signalled by the AppContainer child.");
                observations.Add(result.ExitCode == unchecked((int)0xC0000008)
                    ? "STATUS_INVALID_HANDLE" : "GetHandleInformation=false");
            }

            Console.WriteLine("PASS shared AppContainer runner excluded two unrelated inheritable event handles " +
                "(" + string.Join(", ", observations) + "); only its three stdio handles are allowlisted.");
            await VerifyEnvironmentAsync(executable);
        }
        finally
        {
            stage.Delete(recursive: true);
        }
    }

    private static string HandleNumber(SafeWaitHandle handle) =>
        handle.DangerousGetHandle().ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);

    [SupportedOSPlatform("windows")]
    private static async Task VerifyEnvironmentAsync(string executable)
    {
        DirectoryInfo stage = Directory.CreateTempSubdirectory("cw-env-probe-");
        try
        {
            using Process host = new();
            host.StartInfo = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = stage.FullName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            host.StartInfo.ArgumentList.Add("--environment-query");
            host.StartInfo.Environment.Clear();
            host.StartInfo.Environment["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") ??
                throw new InvalidOperationException("SystemRoot is unavailable.");
            host.StartInfo.Environment["PATH"] = "C:\\host-positive-control";
            host.StartInfo.Environment["CW_EXT01_HOST_MARKER"] = "host-positive-control";
            host.StartInfo.Environment["CW_EXT01_LAUNCH_MARKER"] = "launch-spec-marker";
            foreach (string key in new[] { "USERPROFILE", "LOCALAPPDATA", "APPDATA", "TEMP", "TMP" })
                host.StartInfo.Environment[key] = stage.FullName;
            if (!host.Start()) throw new InvalidOperationException("Could not start host environment fixture.");
            using (CancellationTokenSource deadline = new(TimeSpan.FromSeconds(10)))
            {
                Task<string> stdout = host.StandardOutput.ReadToEndAsync(deadline.Token);
                Task<string> stderr = host.StandardError.ReadToEndAsync(deadline.Token);
                try { await host.WaitForExitAsync(deadline.Token); }
                catch (OperationCanceledException)
                {
                    try { host.Kill(entireProcessTree: true); }
                    catch (InvalidOperationException) { }
                    throw new TimeoutException("Host environment fixture exceeded its deadline.");
                }
                string hostObservation = (await stdout).TrimEnd('\r', '\n');
                string hostError = await stderr;
                const string hostExpected = "host_marker=1 launch_marker=1 path=1 userprofile_stage=1 " +
                    "localappdata_present=1 localappdata_stage=1 localappdata_within_stage=1 appdata_stage=1 " +
                    "temp_present=1 temp_stage=1 temp_within_stage=1 tmp_present=1 tmp_stage=1 " +
                    "tmp_within_stage=1 systemroot=1";
                if (host.ExitCode != 0 || hostError.Length != 0 ||
                    !string.Equals(hostObservation, hostExpected, StringComparison.Ordinal))
                    throw new InvalidDataException("Host environment positive control failed: " +
                        hostObservation + " " + hostError);
            }
            Console.WriteLine("PASS environment fixture host control observed marker variables and PATH");

            string digest = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(executable)));
            var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["CW_EXT01_HOST_MARKER"] = "host-positive-control",
                ["CW_EXT01_LAUNCH_MARKER"] = "launch-spec-marker",
                ["PATH"] = "C:\\untrusted-path"
            };
            var launch = new ToolLaunchSpec(executable, stage.FullName, [], environment,
                maximumOutputBytesPerStream: 4096, executableSha256: digest, maximumInputBytes: 0);
            using CancellationTokenSource appContainerDeadline = new(TimeSpan.FromSeconds(15));
            ToolProcessResult confined = await WindowsPinnedToolAppContainer.RunAsync(launch,
                "job-handle-probe.exe", "cw-env-probe-", "--environment-query", appContainerDeadline.Token);
            Dictionary<string, string> observed = confined.StdoutText.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Split('=', 2))
                .Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);
            bool Is(string key, string value) => observed.TryGetValue(key, out string? actual) && actual == value;
            bool IsWithinStage(string variable) => Is(variable + "_stage", "1") ||
                Is(variable + "_within_stage", "1");
            if (confined.ExitCode != 0 || confined.OutputTruncated ||
                !Is("host_marker", "0") || !Is("launch_marker", "0") || !Is("path", "0") ||
                !Is("userprofile_stage", "1") || !Is("localappdata_present", "1") ||
                !IsWithinStage("localappdata") || !Is("appdata_stage", "1") ||
                !Is("temp_present", "1") || !IsWithinStage("temp") ||
                !Is("tmp_present", "1") || !IsWithinStage("tmp") || !Is("systemroot", "1"))
                throw new InvalidDataException("AppContainer environment allowlist failed: exit=" + confined.ExitCode +
                    ", stdout=" + confined.StdoutText + ", stderr=" + confined.StderrText);
            Console.WriteLine("PASS AppContainer environment policy: " + confined.StdoutText.Trim());
        }
        finally { stage.Delete(recursive: true); }
    }

    private static class Native
    {
        internal const uint WaitTimeout = 0x00000102;

        [StructLayout(LayoutKind.Sequential)]
        internal struct SecurityAttributes
        {
            public int Length;
            public IntPtr SecurityDescriptor;
            [MarshalAs(UnmanagedType.Bool)] public bool InheritHandle;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateEventW")]
        internal static extern SafeWaitHandle CreateEvent(ref SecurityAttributes security,
            [MarshalAs(UnmanagedType.Bool)] bool manualReset, [MarshalAs(UnmanagedType.Bool)] bool initialState,
            string? name);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern uint WaitForSingleObject(SafeWaitHandle handle, uint milliseconds);
    }
}
