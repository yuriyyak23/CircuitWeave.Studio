using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;

internal static class PipeLifecycleSmoke
{
    public static async Task RunChildAsync(string mode, string marker, string? parentMarker = null)
    {
        if (mode == "parent-with-child")
        {
            if (parentMarker is null) throw new InvalidOperationException("Parent PID marker is required.");
            string assemblyPath = Assembly.GetEntryAssembly()?.Location ??
                throw new InvalidOperationException("Missing smoke assembly path.");
            string appHostPath = Path.ChangeExtension(assemblyPath, ".exe");
            string exe = File.Exists(appHostPath) ? appHostPath :
                Environment.ProcessPath ?? throw new InvalidOperationException("Missing fixture executable.");
            bool dotnetHost = Path.GetFileNameWithoutExtension(exe)
                .Equals("dotnet", StringComparison.OrdinalIgnoreCase);
            using Process child = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = exe,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            if (dotnetHost) child.StartInfo.ArgumentList.Add(assemblyPath);
            child.StartInfo.ArgumentList.Add("--pipe-fixture");
            child.StartInfo.ArgumentList.Add("child-wait");
            child.StartInfo.ArgumentList.Add(marker);
            if (!child.Start()) throw new IOException("Child fixture could not start.");
            await File.WriteAllTextAsync(parentMarker, Environment.ProcessId.ToString());
            await Task.Delay(TimeSpan.FromMinutes(1));
            return;
        }

        await File.WriteAllTextAsync(marker, Environment.ProcessId.ToString());
        if (mode is "blocked" or "child-wait")
        {
            await Task.Delay(TimeSpan.FromMinutes(1));
            return;
        }
        // The output exceeds a typical pipe capacity before any input is consumed.
        await Console.OpenStandardOutput().WriteAsync(new byte[256 * 1024]);
        await Console.OpenStandardOutput().FlushAsync();
        await Console.OpenStandardInput().CopyToAsync(Stream.Null);
    }

    public static async Task RunAsync()
    {
        string assemblyPath = Assembly.GetEntryAssembly()?.Location ??
            throw new InvalidOperationException("Missing smoke assembly path.");
        string appHostPath = Path.ChangeExtension(assemblyPath, ".exe");
        string exe = File.Exists(appHostPath) ? appHostPath :
            Environment.ProcessPath ?? throw new InvalidOperationException("Missing fixture executable.");
        string root = Path.GetDirectoryName(exe)!;
        string[] hostPrefix = Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? [assemblyPath]
            : [];
        string sha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(exe)));
        string marker = Path.Combine(root, "pipe-fixture-" + Guid.NewGuid().ToString("N") + ".txt");
        string childMarker = marker + ".child";
        string parentMarker = marker + ".parent";
        try
        {
            async Task<ToolExecutionReceipt> Execute(string mode, TimeSpan timeout, CancellationToken token,
                string? childPidMarker = null, string? parentPidMarker = null)
            {
                string[] argv = [.. hostPrefix, "--pipe-fixture", mode,
                    childPidMarker ?? marker, parentPidMarker ?? ""];
                var action = new ApprovedToolAction("pipe", "fixture", argv, timeout,
                    maximumOutputBytesPerStream: 512 * 1024, allowEmptyStdout: true,
                    maximumInputBytes: 1024 * 1024);
                var provider = new ApprovedToolProvider("pipe", "1", sha, root, exe, root, [action]);
                var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]));
                var request = new StudioToolRequest("pipe", argv, root, timeout, new byte[1024 * 1024]);
                bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
                return await bridge.Executor.RunDetailedAsync(request, token);
            }

            var positive = await Execute("output-first", TimeSpan.FromSeconds(15), CancellationToken.None);
            if (positive.Status != ToolRunStatus.CompletedUnqualified || positive.CapturedStdout.Length != 256 * 1024)
                throw new Exception("Concurrent output-before-input control failed: " + positive.Status +
                    "; exit=" + positive.ExitCode + "; captured=" + positive.CapturedStdout.Length +
                    "; diagnostic=" + positive.Diagnostic + "; stderr=" + positive.CapturedStderr);
            File.Delete(marker);

            using var cancel = new CancellationTokenSource();
            Task<ToolExecutionReceipt> pending = Execute("blocked", TimeSpan.FromSeconds(15), cancel.Token);
            int pid = await WaitForPidAsync(marker);
            cancel.Cancel();
            var cancelled = await pending.WaitAsync(TimeSpan.FromSeconds(10));
            if (cancelled.Status != ToolRunStatus.Cancelled || IsAlive(pid))
                throw new Exception("Blocked stdin cancellation left fixture running: " + cancelled.Status);
            File.Delete(marker);

            using var treeCancel = new CancellationTokenSource();
            pending = Execute("parent-with-child", TimeSpan.FromSeconds(15), treeCancel.Token,
                childMarker, parentMarker);
            int parentPid = await WaitForPidAsync(parentMarker);
            int childPid = await WaitForPidAsync(childMarker);
            treeCancel.Cancel();
            var treeCancelled = await pending.WaitAsync(TimeSpan.FromSeconds(10));
            await WaitForExitAsync(parentPid);
            await WaitForExitAsync(childPid);
            if (treeCancelled.Status != ToolRunStatus.Cancelled || IsAlive(parentPid) || IsAlive(childPid))
                throw new Exception("Process-tree cancellation left a fixture process running: " +
                    treeCancelled.Status + "; parent=" + IsAlive(parentPid) + "; child=" + IsAlive(childPid));
            File.Delete(childMarker);
            File.Delete(parentMarker);

            pending = Execute("blocked", TimeSpan.FromSeconds(3), CancellationToken.None);
            pid = await WaitForPidAsync(marker);
            var timed = await pending.WaitAsync(TimeSpan.FromSeconds(10));
            if (timed.Status != ToolRunStatus.TimedOut || IsAlive(pid))
                throw new Exception("Blocked stdin timeout left fixture running: " + timed.Status);
            Console.WriteLine("PASS bounded runner output-before-input, direct cancellation/timeout, and descendant cancellation cleanup");
        }
        finally
        {
            File.Delete(marker);
            File.Delete(childMarker);
            File.Delete(parentMarker);
        }
    }

    private static async Task<int> WaitForPidAsync(string marker)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!deadline.IsCancellationRequested)
        {
            try
            {
                if (File.Exists(marker) && int.TryParse(await File.ReadAllTextAsync(marker), out int pid)) return pid;
            }
            catch (IOException) { /* child is still publishing its marker */ }
            await Task.Delay(20, deadline.Token);
        }
        throw new TimeoutException("Fixture did not start.");
    }

    private static bool IsAlive(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }

    private static async Task WaitForExitAsync(int pid)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (!IsAlive(pid)) return;
            await Task.Delay(20);
        }
        throw new TimeoutException("Fixture process did not exit after tree cancellation: " + pid);
    }
}
