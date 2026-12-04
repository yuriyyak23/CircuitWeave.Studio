using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Per-run output storage on WSL ext4. A Windows NTFS bind is not writable by the UID 65534
/// producer sandbox, so only bounded output bytes cross back to the Windows host.
/// </summary>
internal sealed class WslPrivateOutputStage : IAsyncDisposable
{
    private static readonly Regex LeafPattern = new(@"\A[A-Za-z0-9._-]{1,128}\z", RegexOptions.CultureInvariant);
    private readonly IToolProcessRunner _runner;
    private readonly string _wslExe;
    private readonly string _distribution;
    private readonly string _workingDirectory;
    private readonly IReadOnlyDictionary<string, string> _environment;
    private bool _disposed;

    public string DirectoryWsl { get; }

    private WslPrivateOutputStage(IToolProcessRunner runner, string wslExe, string distribution,
        string workingDirectory, IReadOnlyDictionary<string, string> environment, string directoryWsl)
    {
        _runner = runner; _wslExe = wslExe; _distribution = distribution;
        _workingDirectory = workingDirectory; _environment = environment; DirectoryWsl = directoryWsl;
    }

    public static async Task<WslPrivateOutputStage> CreateAsync(IToolProcessRunner runner, string wslExe,
        string distribution, string workingDirectory, IReadOnlyDictionary<string, string> environment,
        bool allowSandboxWriter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runner);
        string path = "/tmp/cw-studio-output-" + Guid.NewGuid().ToString("N");
        WslPrivateOutputStage stage = new(runner, wslExe, distribution, workingDirectory, environment, path);
        await stage.RunRootCommandAsync(["/usr/bin/mkdir", "--", path], 4096, cancellationToken)
            .ConfigureAwait(false);
        try
        {
            // 01733 permits the isolated nobody UID to create unreadable files, while the sticky
            // bit prevents other UIDs from replacing or removing each other's output entries.
            await stage.RunRootCommandAsync(["/usr/bin/chmod", allowSandboxWriter ? "01733" : "0700", "--", path],
                4096, cancellationToken).ConfigureAwait(false);
            return stage;
        }
        catch
        {
            await stage.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<byte[]> ReadFileAsync(string leafName, int maximumBytes, CancellationToken cancellationToken)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WslPrivateOutputStage));
        if (!LeafPattern.IsMatch(leafName) || maximumBytes is < 1 or > 1024 * 1024 * 1024)
            throw new InvalidDataException("WSL output filename or byte bound is invalid.");
        string path = DirectoryWsl + "/" + leafName;
        await RunRootCommandAsync(["/usr/bin/test", "!", "-L", path], 4096, cancellationToken)
            .ConfigureAwait(false);
        await RunRootCommandAsync(["/usr/bin/test", "-f", path], 4096, cancellationToken)
            .ConfigureAwait(false);
        ToolProcessResult result = await RunRootCommandAsync(
            ["/usr/bin/cat", "--", path], maximumBytes, cancellationToken)
            .ConfigureAwait(false);
        if (result.StandardOutput.Length is < 1 || result.OutputTruncated)
            throw new InvalidDataException("WSL output is empty or exceeds its bounded transfer limit: " + leafName);
        return result.StandardOutput;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        if (!Regex.IsMatch(DirectoryWsl, @"\A/tmp/cw-studio-output-[0-9a-f]{32}\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Refusing to remove a WSL output path outside the private per-run namespace.");
        _ = await RunRootCommandAsync(["/usr/bin/rm", "-rf", "--", DirectoryWsl], 4096,
            CancellationToken.None).ConfigureAwait(false);
    }

    private async Task<ToolProcessResult> RunRootCommandAsync(IReadOnlyList<string> arguments,
        int maximumOutputBytes, CancellationToken cancellationToken)
    {
        ToolLaunchSpec launch = new(_wslExe, _workingDirectory,
            ["-d", _distribution, "--user", "root", "--exec", .. arguments],
            _environment, maximumOutputBytes, "", 0);
        ToolProcessResult result = await _runner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0 || result.OutputTruncated || result.StandardError.Length != 0)
            throw new InvalidDataException("WSL private output stage command failed (exit " +
                result.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ").");
        return result;
    }
}
