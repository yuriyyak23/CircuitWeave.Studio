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
    private readonly byte[]? _standardInput;
    internal void ClearStandardInput() { if (_standardInput is not null) Array.Clear(_standardInput); }
    public byte[]? StandardInput => _standardInput?.ToArray();
    public string ExecutableSha256 { get; }
    internal External.AppContainerInputTreeManifest? AppContainerInputTree { get; }
    internal string? PublicationClaimChallenge { get; init; }
    internal Func<Guid, bool>? AuthorizePublicationClaim { get; init; }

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
        _standardInput = standardInput?.ToArray();
        ExecutableSha256 = executableSha256;
        AppContainerInputTree = appContainerInputTree;
    }
}

/// <summary>Digests describe captured bytes only; truncated capture is never an integrity artifact.</summary>
public sealed record ToolProcessResult(int ExitCode, byte[] StandardOutput, byte[] StandardError,
    bool OutputTruncated, bool StartedAndRunning = false)
{
    internal Guid? PublicationClaimAttemptId { get; init; }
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
    private const string PublicationClaimReadyPrefix = "CW-CLAIM-READY/1 ";
    private const int PublicationClaimAttemptHexLength = 32;

    internal static int GetPublicationClaimReadyByteCount(string challenge) =>
        PublicationClaimReadyPrefix.Length + challenge.Length + 1 + PublicationClaimAttemptHexLength + 1;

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
        var claim = launch.PublicationClaimChallenge is null ? null :
            new TaskCompletionSource<(Guid Attempt, byte[] Bytes)?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using Process process = new Process { StartInfo = start };
        List<Task> tasks = new(4);
        int killFailed = 0;
        Exception? pumpFailure = null;
        void Stop()
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (process.HasExited) { }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or
                AggregateException or NotSupportedException)
            {
                Interlocked.Exchange(ref killFailed, 1);
            }
        }
        bool completed = false;
        cancellationToken.ThrowIfCancellationRequested();
        if (!process.Start())
            throw new IOException("Native process could not start");
        try
        {
            using CancellationTokenRegistration termination = linked.Token.Register(Stop);
            _afterProcessStart?.Invoke(launch);
            // Start both readers before pumping input: the child may fill an output pipe
            // before it consumes stdin. Any failed pump must also stop the other pumps.
            Task Guard(Task task) => task.ContinueWith(t =>
            {
                if (t.Exception is { } error && !linked.IsCancellationRequested)
                {
                    Interlocked.CompareExchange(ref pumpFailure, error.GetBaseException(), null);
                    linked.Cancel();
                }
                return t;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).Unwrap();
            tasks.Add(Guard(stdout.DrainAsync(process.StandardOutput.BaseStream, linked.Token)));
            tasks.Add(Guard(claim is null
                ? stderr.DrainAsync(process.StandardError.BaseStream, linked.Token)
                : stderr.DrainClaimAsync(process.StandardError.BaseStream, launch.PublicationClaimChallenge!, claim, linked.Token)));
            tasks.Add(Guard(PumpInputAsync(process, launch.StandardInput, claim?.Task, launch.AuthorizePublicationClaim, linked.Token)));
            tasks.Add(process.WaitForExitAsync(linked.Token));
            // A pump may remain blocked after cancellation. Enter bounded cleanup even then.
            Task completion = Task.WhenAll(tasks);
            try { await completion.WaitAsync(linked.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                _ = completion.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                if (Volatile.Read(ref pumpFailure) is { } failure)
                    throw new IOException("Tool input or output transfer failed.", failure);
                throw;
            }
            linked.Token.ThrowIfCancellationRequested();
            if (Volatile.Read(ref killFailed) != 0)
                throw new ToolCleanupUnconfirmedException("Tool process tree termination unconfirmed.");
            completed = true;
        }
        catch (Exception ex) when (ex is not ToolCleanupUnconfirmedException &&
            (cancellationToken.IsCancellationRequested || quotaExceeded.IsCancellationRequested))
        {
            if (cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException(cancellationToken);
        }
        finally
        {
            if (!completed)
            {
                Stop();
                linked.Cancel();
                try
                {
                    await Task.WhenAll(tasks.Append(process.WaitForExitAsync(CancellationToken.None)))
                        .WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                }
                catch (Exception) { /* Pump tasks can legitimately finish as cancelled/faulted. */ }
                // Root exit and completion of the bounded pumps are observable;
                // detached descendants still require OS containment, not this check.
                if (Volatile.Read(ref killFailed) != 0 || !process.HasExited || tasks.Any(task => !task.IsCompleted))
                    throw new ToolCleanupUnconfirmedException("Bounded process root or pipe cleanup unconfirmed.");
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new ToolProcessResult(process.HasExited ? process.ExitCode : -1,
            stdout.Bytes, stderr.Bytes, stdout.Truncated || stderr.Truncated || quotaExceeded.IsCancellationRequested)
        {
            PublicationClaimAttemptId = stderr.PublicationClaimAttemptId
        };
    }

    private static async Task PumpInputAsync(Process process, byte[]? input, Task<(Guid Attempt, byte[] Bytes)?>? claim, Func<Guid, bool>? authorizeClaim, CancellationToken token)
    {
        try
        {
            if (input is { Length: > 0 })
            {
                await process.StandardInput.BaseStream.WriteAsync(input, token).ConfigureAwait(false);
                await process.StandardInput.BaseStream.FlushAsync(token).ConfigureAwait(false);
                Array.Clear(input);
            }
            if (claim is not null && await claim.WaitAsync(token).ConfigureAwait(false) is { } decision)
            {
                token.ThrowIfCancellationRequested();
                if (authorizeClaim?.Invoke(decision.Attempt) != true) return;
                try
                {
                    await process.StandardInput.BaseStream.WriteAsync(decision.Bytes, token).ConfigureAwait(false);
                    await process.StandardInput.BaseStream.FlushAsync(token).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    // Core may close input when its claim deadline expires. Drain
                    // the original result or refusal under the existing process budget.
                    token.ThrowIfCancellationRequested();
                }
            }
        }
        finally { if (input is not null) Array.Clear(input); process.StandardInput.Close(); }
    }

    private sealed class PipeCapture(int limit, CancellationTokenSource quotaExceeded)
    {
        private readonly MemoryStream _captured = new();
        private int _controlBytes;
        internal Guid? PublicationClaimAttemptId { get; private set; }
        public bool Truncated { get; private set; }
        public byte[] Bytes => _captured.ToArray();

        public async Task DrainClaimAsync(Stream stream, string challenge, TaskCompletionSource<(Guid Attempt, byte[] Bytes)?> claim,
            CancellationToken token)
        {
            byte[] prefix = Encoding.ASCII.GetBytes(PublicationClaimReadyPrefix + challenge + " ");
            byte[] line = new byte[GetPublicationClaimReadyByteCount(challenge)];
            int length = 0;
            try
            {
                while (length < line.Length && length < limit)
                {
                    if (await stream.ReadAsync(line.AsMemory(length, 1), token).ConfigureAwait(false) == 0) break;
                    if (line[length++] == (byte)'\n' || length <= prefix.Length && line[length - 1] != prefix[length - 1])
                        break;
                }
                string idText = length == line.Length
                    ? Encoding.ASCII.GetString(line, prefix.Length, PublicationClaimAttemptHexLength) : "";
                if (length == line.Length && line[^1] == (byte)'\n' &&
                    idText.All(char.IsAsciiHexDigitLower) && Guid.TryParseExact(idText, "N", out Guid id) && id != Guid.Empty)
                {
                    _controlBytes = length;
                    PublicationClaimAttemptId = id;
                    claim.TrySetResult((id, Encoding.ASCII.GetBytes($"CW-CLAIM/1 {challenge} {id:N}\n")));
                }
                else
                {
                    _captured.Write(line, 0, length);
                    claim.TrySetResult(null);
                }
                await DrainAsync(stream, token).ConfigureAwait(false);
            }
            finally { claim.TrySetResult(null); }
        }

        public async Task DrainAsync(Stream stream, CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[8192];
            while (true)
            {
                int read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0) return;
                int allowed = Math.Min(read, limit - _controlBytes - (int)_captured.Length);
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
