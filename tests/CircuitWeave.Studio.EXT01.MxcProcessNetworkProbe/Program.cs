using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Mxc.Sdk.V1;

// Explicit research only; a pass is not a production security boundary.
if (!OperatingSystem.IsWindows() || args.Length is not (2 or 4))
    throw new ArgumentException("Supply fixture EXE and SHA-256; optionally job launcher EXE and SHA-256.");
var fixture = Path.GetFullPath(args[0]);
async Task VerifyAsync(string path, string digest)
{
    if (!Regex.IsMatch(digest, @"\A[0-9a-fA-F]{64}\z")) throw new InvalidDataException("Invalid fixture pin.");
    await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    if (file.Length is < 1 or > 16 * 1024 * 1024 ||
        !string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(file)), digest, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Fixture SHA-256 mismatch or size outside policy.");
}
await VerifyAsync(fixture, args[1]);
var launcher = args.Length == 4 ? Path.GetFullPath(args[2]) : null;
if (launcher is not null) await VerifyAsync(launcher, args[3]);
var stage = Directory.CreateTempSubdirectory("cw-mxc-process-network-");
var copy = Path.Combine(stage.FullName, "probe.exe");
var guardCopy = Path.Combine(stage.FullName, "job-guard.exe");
var cleanupSafe = true;
try
{
    File.Copy(fixture, copy);
    await VerifyAsync(copy, args[1]);
    if (launcher is not null)
    {
        File.Copy(launcher, guardCopy);
        await VerifyAsync(guardCopy, args[3]);
    }
    await Observe(false, false);
    await Observe(true, false);
    if (launcher is not null)
    {
        await Observe(false, true);
        await Observe(true, true);
        await Observe(false, true, 1);
        await Observe(false, true, 2);
        await Observe(true, true, 2);
        await ObserveAbruptHostTermination();
        await ObserveKillOnClose();
        await ObserveAbruptMxcTermination(0);
        await ObserveAbruptMxcTermination(1);
        await ObserveAbruptMxcTermination(2);
    }
}
finally
{
    if (cleanupSafe) stage.Delete(recursive: true);
    else Console.Error.WriteLine("Stage retained because process termination was not confirmed: " + stage.FullName);
}

async Task ObserveAbruptMxcTermination(int stopMode)
{
    var request = new ContainerRequest($"\"{guardCopy}\" --external-watch")
    {
        WorkingDirectory = stage.FullName,
        Filesystem = new FilesystemPolicy { ReadonlyPaths = { stage.FullName } },
        Network = new NetworkPolicy { Egress = new NetworkEgressPolicy { Default = NetworkAction.Deny },
            Ingress = new NetworkIngressPolicy { Default = NetworkAction.Deny, HostLoopback = NetworkAction.Deny } },
        Ui = new UiPolicy { Disable = false },
        Containment = new Containment.ProcessContainer { Ui = new ProcessContainerUiPolicy { Isolation = ProcessContainerUiIsolation.Desktop } },
        TimeoutMs = 15000, InheritDefaultEnvironment = false,
        Environment = new Dictionary<string, string> { ["SYSTEMROOT"] = Environment.GetEnvironmentVariable("SystemRoot")!, ["LOCALAPPDATA"] = stage.FullName }
    };
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    using var container = await MxcContainer.SpawnAsync(request, cancellationToken: timeout.Token);
    Process? owner = null;
    Process? payload = null;
    try
    {
        if (container.Warnings.Count != 0 || container.StandardOutput is null || container.StandardError is null)
            throw new IOException("MXC warnings or missing streams.");
        using var output = new StreamReader(container.StandardOutput);
        var line = await output.ReadLineAsync(timeout.Token);
        var match = Regex.Match(line ?? "", @"\Apayload_pid=([0-9]+)\z");
        if (!match.Success) throw new InvalidDataException("Missing payload identity.");
        owner = Process.GetProcessById(checked((int)container.Id));
        payload = Process.GetProcessById(int.Parse(match.Groups[1].Value));
        _ = owner.Handle; _ = payload.Handle;
        if (owner.HasExited || payload.HasExited ||
            !string.Equals(owner.MainModule?.FileName, guardCopy, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(payload.MainModule?.FileName, copy, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unexpected or exited process identity.");
        if (stopMode == 2)
        {
            // Research runner policy: explicit cancellation triggers bounded process cleanup.
            using var cancellation = new CancellationTokenSource();
            using var registration = cancellation.Token.Register(() => container.Kill());
            cancellation.Cancel();
        }
        else if (stopMode == 1) container.Kill();
        else owner.Kill(); // no tree kill: the job must terminate the payload
        await owner.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await payload.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        if (payload.ExitCode == 43) throw new InvalidDataException("Payload completed normally.");
        Console.WriteLine(stopMode switch {
            0 => "MXC PASS abrupt job-owner termination stopped independently observed payload",
            1 => "MXC PASS container Kill stopped independently observed owner and payload",
            _ => "MXC PASS token-triggered Kill stopped independently observed owner and payload" });
    }
    finally
    {
        try
        {
            if (owner is not null && !owner.HasExited) owner.Kill();
            if (payload is not null && !payload.HasExited) { payload.Kill(); await payload.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
            try { container.Kill(); } catch (InvalidOperationException) { }
            await container.WaitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        { cleanupSafe = false; }
        payload?.Dispose(); owner?.Dispose();
    }
}

async Task ObserveAbruptHostTermination()
{
    using var owner = Process.Start(new ProcessStartInfo(guardCopy, "--external-watch")
    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
      RedirectStandardError = true, WorkingDirectory = stage.FullName })
        ?? throw new IOException("Job owner failed to start.");
    Process? payload = null;
    try
    {
        var line = await owner.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var match = Regex.Match(line ?? "", @"\Apayload_pid=([0-9]+)\z");
        if (!match.Success) throw new InvalidDataException("Missing payload identity.");
        payload = Process.GetProcessById(int.Parse(match.Groups[1].Value));
        _ = payload.Handle; // retain the observed process handle against PID reuse
        if (payload.HasExited || !string.Equals(payload.MainModule?.FileName, copy, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unexpected payload identity or already exited.");
        owner.Kill(); // kill only the owner; the job must terminate the payload
        await owner.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await payload.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        if (payload.ExitCode == 43) throw new InvalidDataException("Payload completed normally instead of being terminated.");
        Console.WriteLine("HOST PASS abrupt job-owner termination stopped independently observed payload");
    }
    finally
    {
        try
        {
            if (!owner.HasExited) owner.Kill();
            await owner.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            if (payload is not null && !payload.HasExited) { payload.Kill(); await payload.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        { cleanupSafe = false; }
        payload?.Dispose();
    }
}

async Task ObserveKillOnClose()
{
    var request = new ContainerRequest($"\"{guardCopy}\" --kill-check")
    {
        WorkingDirectory = stage.FullName,
        Filesystem = new FilesystemPolicy { ReadonlyPaths = { stage.FullName } },
        Network = new NetworkPolicy { Egress = new NetworkEgressPolicy { Default = NetworkAction.Deny },
            Ingress = new NetworkIngressPolicy { Default = NetworkAction.Deny, HostLoopback = NetworkAction.Deny } },
        Ui = new UiPolicy { Disable = false },
        Containment = new Containment.ProcessContainer { Ui = new ProcessContainerUiPolicy { Isolation = ProcessContainerUiIsolation.Desktop } },
        TimeoutMs = 10000, InheritDefaultEnvironment = false,
        Environment = new Dictionary<string, string> { ["SYSTEMROOT"] = Environment.GetEnvironmentVariable("SystemRoot")!, ["LOCALAPPDATA"] = stage.FullName }
    };
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    using var process = await MxcContainer.SpawnAsync(request, cancellationToken: timeout.Token);
    try
    {
        if (process.Warnings.Count != 0 || process.StandardOutput is null || process.StandardError is null)
            throw new IOException("MXC warnings or missing streams.");
        var stdout = ReadBounded(process.StandardOutput, timeout.Token);
        var stderr = ReadBounded(process.StandardError, timeout.Token);
        var result = await process.WaitAsync(timeout.Token);
        var output = await stdout;
        if (result.ExitCode != 0 || (await stderr).Length != 0 ||
            !Regex.IsMatch(output, @"\APASS kill-on-close terminated observed payload; exit=\d+\r?\n\z"))
            throw new InvalidDataException("MXC kill-on-close control failed: " + output);
        Console.WriteLine("MXC " + output.TrimEnd());
    }
    finally
    {
        try
        {
            try { process.Kill(); } catch (InvalidOperationException) { }
            await process.WaitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        { cleanupSafe = false; }
    }
}

async Task Observe(bool confined, bool guarded, int breakaway = 0)
{
    var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start(1);
    try
    {
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var executable = guarded ? guardCopy : copy;
        var argument = (breakaway == 1 ? "--breakaway-allow " : breakaway == 2 ? "--breakaway-deny " : "") + port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var accepted = listener.AcceptTcpClientAsync(timeout.Token).AsTask();
        string output;
        if (!confined)
        {
            using var p = Process.Start(new ProcessStartInfo(executable, argument)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
              WorkingDirectory = stage.FullName }) ?? throw new IOException("Host fixture failed to start.");
            try
            {
                var stdout = ReadBounded(p.StandardOutput.BaseStream, timeout.Token);
                var stderr = ReadBounded(p.StandardError.BaseStream, timeout.Token);
                await p.WaitForExitAsync(timeout.Token);
                output = await stdout;
                if (p.ExitCode != 0 || (await stderr).Length != 0) throw new InvalidDataException("Host fixture failed.");
            }
            finally
            {
                try
                {
                    if (!p.HasExited) p.Kill(entireProcessTree: true);
                    await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
                { cleanupSafe = false; }
            }
        }
        else
        {
            var request = new ContainerRequest($"\"{executable}\" {argument}")
            {
                WorkingDirectory = stage.FullName, Filesystem = new FilesystemPolicy { ReadonlyPaths = { stage.FullName } },
                Network = new NetworkPolicy { Egress = new NetworkEgressPolicy { Default = NetworkAction.Deny },
                    Ingress = new NetworkIngressPolicy { Default = NetworkAction.Deny, HostLoopback = NetworkAction.Deny } },
                Ui = new UiPolicy { Disable = false },
                Containment = new Containment.ProcessContainer { Ui = new ProcessContainerUiPolicy { Isolation = ProcessContainerUiIsolation.Desktop } },
                TimeoutMs = 10000, InheritDefaultEnvironment = false,
                Environment = new Dictionary<string, string> { ["SYSTEMROOT"] = Environment.GetEnvironmentVariable("SystemRoot")!, ["LOCALAPPDATA"] = stage.FullName }
            };
            using var p = await MxcContainer.SpawnAsync(request, cancellationToken: timeout.Token);
            try
            {
                if (p.Warnings.Count != 0 || p.StandardOutput is null || p.StandardError is null)
                    throw new IOException("MXC warnings or missing streams.");
                var stdout = ReadBounded(p.StandardOutput, timeout.Token);
                var stderr = ReadBounded(p.StandardError, timeout.Token);
                var result = await p.WaitAsync(timeout.Token);
                output = await stdout;
                if (result.ExitCode != 0 || (await stderr).Length != 0) throw new InvalidDataException("MXC fixture failed.");
            }
            finally
            {
                try
                {
                    try { p.Kill(); } catch (InvalidOperationException) { }
                    await p.WaitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
                { cleanupSafe = false; }
            }
        }
        var match = Regex.Match(output, @"\Achild_error=(\d+) child_exit=(\d+) socket_error=(\d+)\r?\n\z");
        if (!match.Success) throw new InvalidDataException("Malformed fixture output.");
        int childError = int.Parse(match.Groups[1].Value), childExit = int.Parse(match.Groups[2].Value), socketError = int.Parse(match.Groups[3].Value);
        if (socketError == 0)
        {
            using var socket = await accepted.WaitAsync(TimeSpan.FromSeconds(2), timeout.Token);
        }
        else if (accepted.IsCompletedSuccessfully) throw new InvalidDataException("Socket error conflicts with accepted connection.");
        if (!confined && !guarded && (childError != 0 || childExit != 42 || socketError != 0))
            throw new InvalidDataException("Host positive control failed.");
        if (guarded && breakaway == 0 && childError != 1816)
            throw new InvalidDataException("Job-guarded payload did not report ERROR_NOT_ENOUGH_QUOTA (1816).");
        if (guarded && breakaway == 0 && childExit != 0)
            throw new InvalidDataException("Job-guarded fixture reported an unexpected child exit.");
        if (confined && !guarded && launcher is not null && (childError != 0 || childExit != 42))
            throw new InvalidDataException("Direct MXC child positive control failed; job result cannot be attributed.");
        if (!confined && guarded && socketError != 0)
            throw new InvalidDataException("Job guard unexpectedly prevented host socket control.");
        if (breakaway == 1 && (childError != 0 || childExit != 42))
            throw new InvalidDataException("Breakaway-allowed positive control did not create child.");
        if (breakaway == 2 && (childError != 5 || childExit != 0))
            throw new InvalidDataException("Breakaway attempt was not denied with ERROR_ACCESS_DENIED.");
        if (breakaway != 0)
            Console.WriteLine($"{(confined ? "MXC" : "HOST")} BREAKAWAY {(breakaway == 1 ? "ALLOW" : "DENY")}: child_error={childError}, child_exit={childExit}, socket_error={socketError}");
        Console.WriteLine($"{(confined ? "MXC" : "HOST CONTROL")}{(guarded ? " + JOB" : "")}: child_error={childError}, child_exit={childExit}, socket_error={socketError}");
        if (confined)
            Console.WriteLine("Observation only: zero means access succeeded; other errors need interpretation. No production isolation claim.");
    }
    finally { listener.Stop(); }
}

static async Task<string> ReadBounded(Stream stream, CancellationToken token)
{
    using var reader = new StreamReader(stream);
    var buffer = new char[257]; var used = 0;
    while (used < buffer.Length)
    {
        var count = await reader.ReadAsync(buffer.AsMemory(used), token);
        if (count == 0) return new string(buffer, 0, used);
        used += count;
    }
    throw new InvalidDataException("Fixture output exceeds 256 characters.");
}
