using System.Text.RegularExpressions;
using CircuitWeave.Studio.ToolProviders;

internal sealed class LiveCgroupCleanupFailureRunner : IToolProcessRunner
{
    private static readonly Regex GroupPattern = new(
        @"\bgroup=(/sys/fs/cgroup/cw-studio-[0-9a-f]{32})\b", RegexOptions.CultureInvariant);
    private readonly string _distribution;
    private readonly string _loaderWsl;
    private readonly string _libraryWsl;
    private readonly string _dashWsl;
    private readonly string _helperWsl;
    private readonly BoundedProcessRunner _runner = new();
    private int _calls;
    private ToolLaunchSpec? _template;

    public string? GroupPath { get; private set; }
    public bool NestedCgroupCreated { get; private set; }

    public LiveCgroupCleanupFailureRunner(string distribution, string loaderWsl,
        string libraryWsl, string dashWsl, string helperWsl)
    {
        _distribution = distribution;
        _loaderWsl = loaderWsl;
        _libraryWsl = libraryWsl;
        _dashWsl = dashWsl;
        _helperWsl = helperWsl;
    }

    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch,
        CancellationToken cancellationToken)
    {
        _calls++;
        if (_calls != 1)
            return await _runner.RunAsync(launch, cancellationToken).ConfigureAwait(false);

        _template = launch;
        ToolProcessResult guest = await _runner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
        if (guest.ExitCode != 0 || guest.OutputTruncated || guest.StandardError.Length != 0)
            throw new InvalidOperationException("Live cleanup injection guest did not return a clean success result.");
        string setup = launch.Arguments.LastOrDefault() ?? string.Empty;
        Match match = GroupPattern.Match(setup);
        if (!match.Success) throw new InvalidDataException("Could not capture the generated live cgroup path.");
        GroupPath = match.Groups[1].Value;

        ToolProcessResult injected = await RunAsRootAsync(launch,
            "mkdir " + ShellQuote(GroupPath + "/held"), cancellationToken).ConfigureAwait(false);
        if (injected.ExitCode != 0 || injected.OutputTruncated || injected.StandardError.Length != 0)
            throw new InvalidOperationException("Could not create the live nested cgroup used to refuse cleanup: " +
                injected.StderrText + injected.StdoutText);
        NestedCgroupCreated = true;
        return guest;
    }

    public async Task RecoverInjectedCgroupAsync(CancellationToken cancellationToken)
    {
        if (GroupPath is null) return;
        ToolLaunchSpec template = _template ??
            throw new InvalidOperationException("No live cgroup launch template is available for cleanup.");
        string recovery = "set -eu\n" +
            "group=" + ShellQuote(GroupPath) + "\n" +
            "if [ -d \"$group\" ]; then\n" +
            "  [ ! -s \"$group/cgroup.procs\" ] || exit 125\n" +
            "  rmdir \"$group/held\" 2>/dev/null || true\n" +
            "  " + ShellQuote(_helperWsl) + " rmdir \"$group\"\n" +
            "fi\n" +
            "[ ! -e \"$group\" ] || exit 125\n" +
            "printf 'live-cgroup-recovery=complete\\n'";
        ToolProcessResult recovered = await RunAsRootAsync(template, recovery, cancellationToken)
            .ConfigureAwait(false);
        if (recovered.ExitCode != 0 || recovered.OutputTruncated || recovered.StandardError.Length != 0 ||
            recovered.StdoutText.Trim() != "live-cgroup-recovery=complete")
            throw new InvalidOperationException("Live injected cgroup recovery failed: " +
                recovered.StderrText + recovered.StdoutText);
        GroupPath = null;
    }

    private async Task<ToolProcessResult> RunAsRootAsync(ToolLaunchSpec template, string command,
        CancellationToken cancellationToken)
    {
        ToolLaunchSpec launch = new(template.ExecutablePath, template.WorkingDirectory,
            ["-d", _distribution, "--user", "root", "--exec", _loaderWsl,
                "--library-path", _libraryWsl, _dashWsl, "-c", command],
            template.Environment, 4096, string.Empty, 0);
        return await _runner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
    }

    private static string ShellQuote(string value) => "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
