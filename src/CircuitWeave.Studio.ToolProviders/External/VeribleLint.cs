using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.RtlSource.External.Lsp;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record VeriblePin(string Path, string Version, string Sha256);

public sealed record VeribleLintResult(ToolRunStatus Status, string Message,
    string? SourceSha256 = null, IReadOnlyList<HdlExternalDiagnostic>? Findings = null);

/// <summary>One-shot syntax/style diagnostics for a user-selected local .sv file.</summary>
public sealed class VeribleLint
{
    internal const string Id = "verible";
    private const string Permission = "hdl-lint";
    private const string StagedName = "input.sv";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly TimeSpan RunBudget = TimeSpan.FromSeconds(10);
    internal static readonly ApprovedToolAction VersionAction = new("version", Permission,
        ["--version"], RunBudget, 4096);
    internal static readonly ApprovedToolAction LintAction = new("lint", Permission,
        ["--ruleset=default", "--rules=-module-filename", "--rules_config_search=false",
            "--autofix=no", "--lint_fatal=false", "--parse_fatal=false", StagedName],
        RunBudget, 256 * 1024, allowEmptyStdout: true);

    private readonly IToolProcessRunner? runner;
    private readonly ExternalToolHostSession? hostSession;

    public VeribleLint(IToolProcessRunner? runner = null) => this.runner = runner;

    private VeribleLint(IToolProcessRunner? runner, ExternalToolHostSession hostSession)
    {
        this.runner = runner;
        this.hostSession = hostSession ?? throw new ArgumentNullException(nameof(hostSession));
    }

    /// <summary>Use the profile-pinned provider and the same registry/approval bridge as the host session.</summary>
    public static VeribleLint CreateForHostSession(ExternalToolHostSession hostSession) =>
        new(null, hostSession);

    public static async Task CheckPinAsync(VeriblePin pin, CancellationToken token)
        => await CheckPinAsync(pin, "verible-verilog-lint.exe", token);

    public static async Task RequireCurrentAsync(string sourcePath, string expectedSha256, CancellationToken token)
    {
        HdlSourceObservation current = await new SourceProbe(SafeToolPaths.RequireCanonicalAbsolute(sourcePath)).ReadCurrentAsync(StagedName, token);
        if (!Convert.ToHexString(SHA256.HashData(current.Bytes)).Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("STALE: source changed after lint.");
    }

    /// <summary>Read a bounded excerpt from the same source bytes as an observed diagnostic.</summary>
    public static async Task<SlangSourceExcerpt> ReadExcerptAsync(string sourcePath, string expectedSha256,
        int line, int column, CancellationToken token = default)
    {
        if (!PinnedHdlWorkspace.IsDigest(expectedSha256)) throw new ArgumentException("A captured source digest is required.");
        string canonical = SafeToolPaths.RequireCanonicalAbsolute(sourcePath);
        SourceProbe probe = new SourceProbe(canonical);
        HdlSourceObservation observation = await probe.ReadCurrentAsync(StagedName, token);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(observation.Bytes), Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("STALE: source changed after lint.");
        string[] lines = Utf8.GetString(observation.Bytes).Split('\n');
        if (line < 1 || line > lines.Length || column < 1) throw new InvalidDataException("Invalid source position.");
        string focus = lines[line - 1].TrimEnd('\r');
        int offset = column - 1;
        if (offset > focus.Length || (offset < focus.Length && char.IsLowSurrogate(focus[offset])))
            throw new InvalidDataException("Invalid UTF-16 source position.");
        List<SlangSourceLine> result = new List<SlangSourceLine>();
        for (int n = Math.Max(1, line - 3); n <= Math.Min(lines.Length, line + 3); n++)
        {
            token.ThrowIfCancellationRequested();
            string text = lines[n - 1].TrimEnd('\r');
            int start = n == line ? Math.Clamp(offset - 256, 0, Math.Max(0, text.Length - 512)) : 0;
            if (start > 0 && char.IsLowSurrogate(text[start])) start--;
            int end = Math.Min(text.Length, start + 512);
            if (end < text.Length && char.IsLowSurrogate(text[end])) end--;
            result.Add(new(n, (start > 0 ? "…" : "") + text[start..end] + (end < text.Length ? "…" : "")));
        }
        await RequireCurrentAsync(canonical, expectedSha256, token);
        return new(Path.GetFileName(canonical), line, column, expectedSha256, result.AsReadOnly());
    }

    internal static async Task CheckPinAsync(VeriblePin pin, string executableName, CancellationToken token)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new InvalidDataException("This Verible adapter requires Windows x64.");
        if (!PinnedHdlWorkspace.IsDigest(pin.Sha256) || string.IsNullOrEmpty(pin.Version))
            throw new InvalidDataException("Enter the expected version and executable SHA-256.");
        string path = SafeToolPaths.RequireCanonicalAbsolute(pin.Path);
        if (!string.Equals(Path.GetFileName(path), executableName,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select " + executableName + ".");
        if (!File.Exists(path))
            throw new FileNotFoundException("Verible executable is missing.", path);
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        using (PEReader pe = new PEReader(File.OpenRead(path)))
        {
            PEHeaders headers = pe.PEHeaders;
            if (headers.CoffHeader.Machine != Machine.Amd64 || headers.IsDll ||
                headers.PEHeader is not { Magic: PEMagic.PE32Plus, AddressOfEntryPoint: > 0 } ||
                headers.CorHeader is not null)
                throw new InvalidDataException("Expected a native Windows x64 executable.");
        }
        string actual = await SafeToolPaths.HashNativeExecutableAsync(path, token);
        if (!actual.Equals(pin.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Executable SHA-256 differs from the configured pin.");
    }

    /// <summary>Only the trusted host supplies the explicit, per-click consent decision.</summary>
    public async Task<VeribleLintResult> RunAsync(VeriblePin pin, string sourcePath,
        bool userApproved, CancellationToken token = default,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits = null)
        => await RunCoreAsync(pin, new SourceProbe(sourcePath), expectedSourceSha256: null,
            userApproved, token, executionLimits);

    /// <summary>
    /// Lints an immutable caller-captured RTL byte snapshot. The expected digest must
    /// come from the accepted artifact identity; the method copies and rehashes the
    /// bytes before staging so caller mutation or path replacement cannot change input.
    /// </summary>
    public Task<VeribleLintResult> RunCapturedAsync(VeriblePin pin,
        ReadOnlyMemory<byte> capturedSource, string expectedSourceSha256,
        bool userApproved, CancellationToken token = default,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits = null)
    {
        byte[] immutableBytes = capturedSource.ToArray();
        return RunCoreAsync(pin, new CapturedSourceProbe(immutableBytes),
            expectedSourceSha256, userApproved, token, executionLimits);
    }

    private async Task<VeribleLintResult> RunCoreAsync(VeriblePin pin,
        IHdlCurrentSourceProbe probe, string? expectedSourceSha256, bool userApproved,
        CancellationToken token,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "No explicit consent for this run.");
        DirectoryInfo? staging = null;
        string? stagedFile = null;
        try
        {
            token.ThrowIfCancellationRequested();
            await CheckPinAsync(pin, token);
            HdlSourceObservation original = await probe.ReadCurrentAsync(StagedName, token);
            if (expectedSourceSha256 is not null &&
                (!PinnedHdlWorkspace.IsDigest(expectedSourceSha256) ||
                 !CryptographicOperations.FixedTimeEquals(
                     SHA256.HashData(original.Bytes), Convert.FromHexString(expectedSourceSha256))))
                return new(ToolRunStatus.Blocked,
                    "STALE: captured RTL bytes differ from the accepted artifact SHA-256.");
            string sourceHash = Convert.ToHexString(SHA256.HashData(original.Bytes));
            string sourceText = Utf8.GetString(original.Bytes);
            if (string.IsNullOrWhiteSpace(sourceText))
                throw new InvalidDataException("Select a nonempty UTF-8 SystemVerilog source file.");

            string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
            SafeToolPaths.CheckComponentsNoLinks(temp, directory: true);
            staging = Directory.CreateTempSubdirectory("cw-verible-");
            PinnedHdlWorkspace workspace = PinnedHdlWorkspace.Create(staging.FullName, sourceHash, "input",
                [new(StagedName, sourceText, 1)], [], new Dictionary<string, string>());
            ApprovedToolBridge bridge;
            if (hostSession is not null)
            {
                if (!hostSession.Registry.TryGet(Id, out ApprovedToolProvider? registered) ||
                    registered.VersionPin != pin.Version ||
                    !registered.ExecutableSha256.Equals(pin.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    !SafeToolPaths.Equal(registered.AbsoluteExecutablePath, pin.Path) ||
                    !registered.Actions.ContainsKey(VersionAction.Id) ||
                    !registered.Actions.ContainsKey(LintAction.Id))
                    return new(ToolRunStatus.Blocked, "The shared host registry does not contain this exact Verible lint pin and actions.");
                bridge = hostSession.Bridge;
            }
            else
            {
                ApprovedToolProvider provider = new ApprovedToolProvider(Id, pin.Version, pin.Sha256,
                    Path.GetDirectoryName(pin.Path)!, pin.Path, staging.FullName,
                    [VersionAction, LintAction]);
                if (runner is null && !OperatingSystem.IsWindows())
                    return new(ToolRunStatus.Blocked, "Verible lint requires Windows x64 AppContainer confinement.");
                IToolProcessRunner confinedRunner = runner ?? new WindowsVeribleLintAppContainerRunner();
                bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), confinedRunner,
                    executionLimits: executionLimits);
            }
            if (!OperatingSystem.IsWindows() && runner is null && hostSession is not null)
                return new(ToolRunStatus.Blocked, "Verible lint requires Windows x64 AppContainer confinement.");
            await workspace.RequireCurrentAsync(probe, token);
            stagedFile = Path.Combine(staging.FullName, StagedName);
            await using (FileStream stream = new FileStream(stagedFile, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous))
                await stream.WriteAsync(original.Bytes, token);
            AppContainerInputTreeManifest inputTree = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { [StagedName] = Convert.ToHexString(SHA256.HashData(original.Bytes)) }, [""]);

            ToolExecutionReceipt version = await ExecuteAsync(VersionAction);
            if (version.Status != ToolRunStatus.CompletedUnqualified)
                return new(version.Status, version.Diagnostic);
            string versionLine = version.CapturedStdout.Split('\n', 2)[0].TrimEnd('\r');
            if (versionLine != "Version\t" + pin.Version || version.CapturedStderr.Length != 0)
                return new(ToolRunStatus.Blocked,
                    $"Unexpected Verible version. Expected {pin.Version}, received '{versionLine}'.");

            await workspace.RequireCurrentAsync(probe, token);
            ToolExecutionReceipt lint = await ExecuteAsync(LintAction);
            if (lint.Status != ToolRunStatus.CompletedUnqualified)
                return new(lint.Status, lint.Diagnostic);
            string rules = Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(
                string.Join('\0', LintAction.ExactArguments))));
            // This release prints syntax findings on stdout and style findings on stderr.
            // Both streams must pass the same pinned-location parser.
            string diagnosticText = string.Join('\n', lint.CapturedStdout, lint.CapturedStderr);
            VeribleCapturedReport report = new VeribleCapturedReport(diagnosticText, pin.Version,
                lint.ExecutableSha256!, rules, lint.ExitCode, lint.OutputTruncated)
                { SnapshotDigest = workspace.Source.SnapshotDigest };
            IReadOnlyList<HdlExternalDiagnostic> findings = await new VeribleImportedDiagnostics(workspace, probe, report)
                .InspectAsync(workspace.Source, rules, token);
            return new(ToolRunStatus.CompletedUnqualified, $"{findings.Count} findings for captured bytes.",
                sourceHash, findings);

            Task<ToolExecutionReceipt> ExecuteAsync(ApprovedToolAction action)
            {
                StudioToolRequest request = inputTree.Bind(new StudioToolRequest(Id, action.ExactArguments, staging.FullName, RunBudget));
                bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
                return bridge.Executor.RunDetailedWithInputTreeAsync(request, inputTree, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(ToolRunStatus.Cancelled, "Diagnostic run cancelled.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                   ArgumentException or BadImageFormatException)
        {
            return new(ToolRunStatus.Blocked, ex.Message);
        }
        finally
        {
            try
            {
                if (staging is not null)
                {
                    SafeToolPaths.CheckComponentsNoLinks(staging.FullName, directory: true);
                    if (stagedFile is not null) File.Delete(stagedFile);
                    staging.Delete();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Security.SecurityException)
                { throw new ToolCleanupUnconfirmedException("Private tool staging cleanup unconfirmed.", ex); }
        }
    }

    private sealed class SourceProbe(string path) : IHdlCurrentSourceProbe
    {
        public async Task<HdlSourceObservation> ReadCurrentAsync(string relativePath, CancellationToken token)
        {
            if (relativePath != StagedName ||
                !Path.GetExtension(path).Equals(".sv", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select a local .sv file.");
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous);
            if (stream.Length > PinnedHdlWorkspace.MaximumFileBytes)
                throw new InvalidDataException("SystemVerilog source exceeds 1 MiB.");
            byte[] bytes = new byte[(int)stream.Length];
            await stream.ReadExactlyAsync(bytes, token);
            if (stream.ReadByte() != -1)
                throw new InvalidDataException("Source grew while being read.");
            return new(bytes, 1);
        }
    }

    private sealed class CapturedSourceProbe(byte[] immutableBytes) : IHdlCurrentSourceProbe
    {
        public Task<HdlSourceObservation> ReadCurrentAsync(string relativePath, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (relativePath != StagedName)
                throw new InvalidDataException("Unexpected captured SystemVerilog input path.");
            if (immutableBytes.Length == 0 || immutableBytes.Length > PinnedHdlWorkspace.MaximumFileBytes)
                throw new InvalidDataException("Captured SystemVerilog source is empty or exceeds 1 MiB.");
            return Task.FromResult(new HdlSourceObservation(immutableBytes.ToArray(), 1));
        }
    }
}
