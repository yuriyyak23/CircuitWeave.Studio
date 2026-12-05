using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders;

/// <summary>Immutable launch specification constructed only after permission and executable pin checks.</summary>
public sealed class ToolLaunchSpec
{
    public string ExecutablePath { get; }
    public string WorkingDirectory { get; }
    public IReadOnlyList<string> Arguments { get; }
    public IReadOnlyDictionary<string, string> Environment { get; }
    public int MaximumOutputBytesPerStream { get; }
    public int MaximumInputBytes { get; }
    public byte[]? StandardInput { get; }
    public string ExecutableSha256 { get; }
    internal External.AppContainerInputTreeManifest? AppContainerInputTree { get; }

    internal ToolLaunchSpec(string executablePath, string workingDirectory, IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string> environment, int maximumOutputBytesPerStream,
        string executableSha256, int maximumInputBytes,
        External.AppContainerInputTreeManifest? appContainerInputTree = null,
        byte[]? standardInput = null)
    {
        ExecutablePath = executablePath;
        WorkingDirectory = workingDirectory;
        Arguments = Array.AsReadOnly(arguments.ToArray());
        Environment = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(environment, StringComparer.OrdinalIgnoreCase));
        MaximumOutputBytesPerStream = maximumOutputBytesPerStream;
        MaximumInputBytes = maximumInputBytes;
        if (standardInput is { Length: > 0 } && standardInput.Length > maximumInputBytes)
            throw new InvalidDataException("Standard input exceeds its byte budget.");
        StandardInput = standardInput?.ToArray();
        ExecutableSha256 = executableSha256;
        AppContainerInputTree = appContainerInputTree;
    }
}

/// <summary>Digests describe captured bytes only; truncated capture is never an integrity artifact.</summary>
public sealed record ToolProcessResult(int ExitCode, byte[] StandardOutput, byte[] StandardError,
    bool OutputTruncated, bool StartedAndRunning = false)
{
    public string CapturedStdoutSha256 => Convert.ToHexString(SHA256.HashData(StandardOutput));
    public string CapturedStderrSha256 => Convert.ToHexString(SHA256.HashData(StandardError));
    public string StdoutText => Encoding.UTF8.GetString(StandardOutput);
    public string StderrText => Encoding.UTF8.GetString(StandardError);
}

/// <summary>Can be replaced by a no-process runner for hermetic positive/negative tests.</summary>
public interface IToolProcessRunner
{
    Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken);
}

/// <summary>
/// No shell, no command-line concatenation, no inherited environment and bounded pipes.
/// Killing descendants uses Process.Kill(entireProcessTree: true), which is best-effort;
/// detached processes require OS sandbox/job containment outside this portable library.
/// </summary>
public sealed class BoundedProcessRunner : IToolProcessRunner
{
    private readonly Action<ToolLaunchSpec>? _afterProcessStart;

    public BoundedProcessRunner() { }

    internal BoundedProcessRunner(Action<ToolLaunchSpec> afterProcessStart) =>
        _afterProcessStart = afterProcessStart ?? throw new ArgumentNullException(nameof(afterProcessStart));

    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ProcessStartInfo start = new ProcessStartInfo
        {
            FileName = launch.ExecutablePath,
            WorkingDirectory = launch.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        // ArgumentList performs OS-specific quoting; never build a shell command string.
        foreach (string arg in launch.Arguments)
            start.ArgumentList.Add(arg);
        start.Environment.Clear();
        foreach ((string? key, string? value) in launch.Environment)
            start.Environment.Add(key, value);

        using CancellationTokenSource quotaExceeded = new CancellationTokenSource();
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, quotaExceeded.Token);
        PipeCapture stdout = new PipeCapture(launch.MaximumOutputBytesPerStream, quotaExceeded);
        PipeCapture stderr = new PipeCapture(launch.MaximumOutputBytesPerStream, quotaExceeded);
        Task[] tasks = [];
        bool completed = false;
        using Process process = new Process { StartInfo = start };
        if (!process.Start())
            throw new IOException("Native process could not start");
        try
        {
            using CancellationTokenRegistration termination = linked.Token.Register(() => KillProcessTree(process));
            _afterProcessStart?.Invoke(launch);
            // Start both readers before pumping input: the child may fill an output pipe
            // before it consumes stdin. Any failed pump must also stop the other pumps.
            Task Guard(Task task) => task.ContinueWith(t =>
            {
                if (t.IsFaulted) linked.Cancel();
                return t;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).Unwrap();
            tasks = [Guard(stdout.DrainAsync(process.StandardOutput.BaseStream, linked.Token)),
                Guard(stderr.DrainAsync(process.StandardError.BaseStream, linked.Token)),
                Guard(PumpInputAsync(process, launch.StandardInput, linked.Token)),
                process.WaitForExitAsync(linked.Token)];
            await Task.WhenAll(tasks);
            completed = true;
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested || quotaExceeded.IsCancellationRequested)
        {
            if (cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException(cancellationToken);
        }
        finally
        {
            if (!completed)
            {
                KillProcessTree(process);
                linked.Cancel();
                try
                {
                    await Task.WhenAll(tasks.Append(process.WaitForExitAsync(CancellationToken.None)))
                        .WaitAsync(TimeSpan.FromSeconds(2));
                }
                catch (Exception) { /* Pump tasks can legitimately finish as cancelled/faulted. */ }
                // Root exit and completion of the bounded pumps are observable;
                // detached descendants still require OS containment, not this check.
                if (!process.HasExited || tasks.Any(task => !task.IsCompleted))
                    throw new ToolCleanupUnconfirmedException("Bounded process root or pipe cleanup unconfirmed.");
            }
        }
        return new ToolProcessResult(process.HasExited ? process.ExitCode : -1,
            stdout.Bytes, stderr.Bytes, stdout.Truncated || stderr.Truncated || quotaExceeded.IsCancellationRequested);
    }

    private static async Task PumpInputAsync(Process process, byte[]? input, CancellationToken token)
    {
        try
        {
            if (input is { Length: > 0 })
            {
                await process.StandardInput.BaseStream.WriteAsync(input, token);
                await process.StandardInput.BaseStream.FlushAsync(token);
            }
        }
        finally { process.StandardInput.Close(); }
    }

    private static void KillProcessTree(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private sealed class PipeCapture(int limit, CancellationTokenSource quotaExceeded)
    {
        private readonly MemoryStream _captured = new();
        public bool Truncated { get; private set; }
        public byte[] Bytes => _captured.ToArray();

        public async Task DrainAsync(Stream stream, CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[8192];
            while (true)
            {
                int read = await stream.ReadAsync(buffer, cancellationToken);
                if (read == 0) return;
                int allowed = Math.Min(read, limit - (int)_captured.Length);
                if (allowed > 0)
                    _captured.Write(buffer, 0, allowed);
                if (read > allowed)
                {
                    Truncated = true;
                    quotaExceeded.Cancel();
                    return;
                }
            }
        }
    }
}
