using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Export.GraphLayouts;

/// <summary>
/// This approval must be supplied explicitly by the trusted host, never read from
/// cwstudio.project/trace/source metadata. Absolute native binary, exact byte hash,
/// exact "-V" text and a short wall-clock deadline are all mandatory.
/// </summary>
public sealed record GraphvizToolApproval(
    string AbsoluteExecutablePath, string ExecutableSha256,
    string ExactVersionOutput, TimeSpan Timeout);

public enum GraphvizLayoutOutcome { CandidateReady, Blocked, CleanupUnconfirmed }

public sealed record GraphvizLayoutResult(
    GraphvizLayoutOutcome Outcome,
    SafeSvgDocument? DisplaySvg,
    string? CandidateSvgSha256,
    string? DotSha256,
    string? CacheIdentity,
    string Diagnostic)
{
    public bool SourceIsVerified => false;

    /// <summary>Digest of the exact sanitized markup returned for display/save.</summary>
    public string? DisplaySvgSha256 => DisplaySvg is null ? null :
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(DisplaySvg.Markup)))
            .ToLowerInvariant();
}

/// <summary>
/// Narrow process bridge: no shell, path from metadata, custom arguments,
/// environment-driven plugin loading, or trustworthy hardware claims.
/// Invalid output is never returned as displayable markup.
/// </summary>
public sealed class PinnedGraphvizLayoutProvider
{
    private const long MaximumExecutableBytes = 128L * 1024 * 1024;
    private static readonly SemaphoreSlim ProcessSlots = new(2, 2);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly DeterministicGraphLayout _layout = new();
    private readonly IGraphvizProcessRunner? _processRunner;

    public PinnedGraphvizLayoutProvider(IGraphvizProcessRunner? processRunner = null) => _processRunner = processRunner;

    public async Task<GraphvizLayoutResult> RenderAsync(
        StudioGraphSnapshot graph, GraphvizToolApproval? approval,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        GraphLayoutDocument layout;
        try { layout = _layout.Create(graph, cancellationToken); }
        catch (InvalidDataException ex)
        {
            return Blocked("Blocked: invalid candidate graph: " + ex.Message);
        }

        if (approval is null)
            return Blocked("Blocked: no explicitly approved pinned Graphviz provider.", layout);

        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bool slotHeld = false;
        try
        {
            ValidateApproval(approval);
            // The wall-clock budget also covers queueing, hashing and version checks.
            deadline.CancelAfter(approval.Timeout);
            await ProcessSlots.WaitAsync(deadline.Token);
            slotHeld = true;
            string executable = approval.AbsoluteExecutablePath;
            if (!await MatchesApprovalAsync(approval, deadline.Token))
                return Blocked("Blocked: executable is not a pinned native binary.", layout);

            ProcessOutput versionResult = await RunAsync(executable, "-V", null, 16 * 1024, deadline.Token);
            if (versionResult.ExitCode != 0)
                return Blocked("Blocked: Graphviz version query failed.", layout);
            string version = StrictUtf8.GetString(
                versionResult.Stderr.Length == 0 ? versionResult.Stdout : versionResult.Stderr).Trim();
            if (!version.Equals(approval.ExactVersionOutput, StringComparison.Ordinal))
                return Blocked("Blocked: Graphviz version mismatch.", layout);
            // Close the version -> render replacement window as far as a
            // path-based ProcessStartInfo permits. A true handle-bound launch
            // requires a separately qualified OS-specific process broker.
            ValidateApproval(approval);
            if (!await MatchesApprovalAsync(approval, deadline.Token))
                return Blocked("Blocked: executable changed after version query.", layout);

            ProcessOutput output = await RunAsync(executable, "-Tsvg", layout.Dot,
                SvgDisplaySanitizer.MaximumSvgBytes, deadline.Token);
            if (output.ExitCode != 0)
                return Blocked("Blocked: Graphviz exited with code " + output.ExitCode + ".", layout);
            string candidate = StrictUtf8.GetString(output.Stdout);
            string digest = Convert.ToHexString(SHA256.HashData(output.Stdout)).ToLowerInvariant();
            if (!GraphvizSvgPreamble.TryRemoveKnownDoctype(candidate, out string? normalized) ||
                normalized is null)
                return Blocked("Blocked: unrecognized or unsafe SVG doctype.", layout, digest);
            // Even a recognized Graphviz prologue is never parsed as DTD.
            if (!SvgDisplaySanitizer.TryCreate(normalized, out SafeSvgDocument? safe, out string? message))
                return Blocked(message, layout, digest);
            ValidateApproval(approval);
            if (!await MatchesApprovalAsync(approval, deadline.Token))
                return Blocked("Blocked: executable changed during rendering.", layout, digest);

            return new GraphvizLayoutResult(
                GraphvizLayoutOutcome.CandidateReady, safe, digest,
                layout.DotSha256, ComputeProviderCacheIdentity(layout, approval),
                "Candidate-only structural layout. Static SVG policy passed; NOT VERIFIED.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (OperationCanceledException)
        {
            return Blocked("Blocked: Graphviz timed out.", layout);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or Win32Exception or DecoderFallbackException)
        {
            return Blocked("Blocked: Graphviz provider unavailable or rejected (" +
                ex.GetType().Name + ").", layout);
        }
        finally
        {
            if (slotHeld)
                ProcessSlots.Release();
        }
    }

    /// <summary>
    /// DOT identity is renderer-independent; an SVG cache key MUST also bind
    /// exact tool bytes/version, renderer arguments and static SVG policy.
    /// Still only an integrity/cache key, never evidence.
    /// </summary>
    public static string ComputeProviderCacheIdentity(
        GraphLayoutDocument layout, GraphvizToolApproval approval)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(approval);
        string keyMaterial = string.Join("\n", "cwstudio.s07.graphviz-svg/v2",
            layout.CacheIdentity, approval.ExecutableSha256.ToLowerInvariant(),
            approval.ExactVersionOutput, "-Tsvg", SvgDisplaySanitizer.PolicyVersion);
        return Convert.ToHexString(
            SHA256.HashData(StrictUtf8.GetBytes(keyMaterial))).ToLowerInvariant();
    }

    private static async Task<bool> MatchesApprovalAsync(
        GraphvizToolApproval approval, CancellationToken cancellationToken)
    {
        await using FileStream stream = new FileStream(
            approval.AbsoluteExecutablePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            81920, FileOptions.SequentialScan);
        if (stream.Length is < 4 or > MaximumExecutableBytes)
            return false;
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, cancellationToken);
        if (!IsNativeBinary(header))
            return false;
        stream.Position = 0;
        string actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
        return actual.Equals(approval.ExecutableSha256, StringComparison.OrdinalIgnoreCase);
    }

    private static GraphvizLayoutResult Blocked(
        string reason, GraphLayoutDocument? layout = null, string? svgDigest = null) =>
        new(GraphvizLayoutOutcome.Blocked, null, svgDigest,
            layout?.DotSha256, layout?.CacheIdentity, reason);

    private static void ValidateApproval(GraphvizToolApproval approval)
    {
        string path = approval.AbsoluteExecutablePath;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path != Path.GetFullPath(path) || !File.Exists(path))
            throw new InvalidDataException("Executable path must be existing, absolute and canonical.");
        if (approval.ExecutableSha256 is not { Length: 64 } sha ||
            sha.Any(c => !Uri.IsHexDigit(c)) ||
            string.IsNullOrWhiteSpace(approval.ExactVersionOutput) ||
            approval.ExactVersionOutput.Length > 256 ||
            approval.ExactVersionOutput.Contains('\n') ||
            approval.ExactVersionOutput.Contains('\r') ||
            approval.Timeout < TimeSpan.FromMilliseconds(50) ||
            approval.Timeout > TimeSpan.FromSeconds(30))
            throw new InvalidDataException("Approval requires exact hash, version and bounded timeout.");

        // Reject symlinks/junctions in every path component, not only the executable.
        FileInfo file = new FileInfo(path);
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.LinkTarget is not null)
            throw new InvalidDataException("Reparse-point executable is forbidden.");
        string? parent = Path.GetDirectoryName(path);
        while (!string.IsNullOrEmpty(parent))
        {
            DirectoryInfo directory = new DirectoryInfo(parent);
            if (!directory.Exists ||
                (directory.Attributes & FileAttributes.ReparsePoint) != 0 ||
                directory.LinkTarget is not null)
                throw new InvalidDataException("Reparse-point directory is forbidden.");
            string? next = Path.GetDirectoryName(parent);
            if (next == parent) break;
            parent = next;
        }
    }

    private static bool IsNativeBinary(byte[] header) =>
        (header[0] == 0x7f && header[1] == (byte)'E' &&
         header[2] == (byte)'L' && header[3] == (byte)'F') ||
        (header[0] == (byte)'M' && header[1] == (byte)'Z') ||
        (header[0] == 0xfe && header[1] == 0xed && header[2] == 0xfa &&
         (header[3] == 0xce || header[3] == 0xcf)) ||
        (header[0] == 0xcf && header[1] == 0xfa && header[2] == 0xed &&
         header[3] == 0xfe);

    private async Task<ProcessOutput> RunAsync(
        string executable, string singleArgument, string? input,
        int maximumOutputBytes, CancellationToken cancellationToken)
    {
        if (_processRunner is not null)
        {
            byte[]? inputBytes = input is null ? null : StrictUtf8.GetBytes(input);
            GraphvizProcessResult result = await _processRunner.RunAsync(new GraphvizProcessRequest(executable,
                Path.GetTempPath(), singleArgument, inputBytes, maximumOutputBytes), cancellationToken);
            if (result.OutputTruncated || result.StandardOutput.Length > maximumOutputBytes || result.StandardError.Length > 16 * 1024)
                throw new InvalidDataException("Graphviz output exceeded its byte budget.");
            return new ProcessOutput(result.ExitCode, result.StandardOutput, result.StandardError);
        }
        ProcessStartInfo start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath()
        };
        // No argv or executable path is ever supplied by the snapshot or manifest.
        start.ArgumentList.Add(singleArgument);
        start.Environment.Clear();
        foreach (string? name in new[] { "DOTNET_ROOT", "DOTNET_ROOT_X64", "SYSTEMROOT", "WINDIR" })
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
                start.Environment[name] = value;

        using Process process = new Process { StartInfo = start };
        if (!process.Start())
            throw new IOException("Provider could not start.");
        try
        {
            Task<byte[]> stdout = ReadBoundedAsync(process.StandardOutput.BaseStream,
                maximumOutputBytes, cancellationToken);
            Task<byte[]> stderr = ReadBoundedAsync(process.StandardError.BaseStream,
                16 * 1024, cancellationToken);
            Task write = WriteInputAsync(process.StandardInput.BaseStream, input, cancellationToken);
            await Task.WhenAll(stdout, stderr, write, process.WaitForExitAsync(cancellationToken));
            return new ProcessOutput(process.ExitCode, await stdout, await stderr);
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
        }
    }

    private static async Task WriteInputAsync(
        Stream stream, string? text, CancellationToken cancellationToken)
    {
        try
        {
            if (text is not null)
                await stream.WriteAsync(StrictUtf8.GetBytes(text), cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }
        finally { await stream.DisposeAsync(); }
    }

    private static async Task<byte[]> ReadBoundedAsync(
        Stream stream, int maximum, CancellationToken cancellationToken)
    {
        using MemoryStream output = new MemoryStream();
        byte[] buffer = new byte[8192];
        while (true)
        {
            int count = await stream.ReadAsync(buffer, cancellationToken);
            if (count == 0) break;
            if (output.Length + count > maximum)
                throw new InvalidDataException("Provider output exceeded its byte budget.");
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }

    private sealed record ProcessOutput(int ExitCode, byte[] Stdout, byte[] Stderr);
}
