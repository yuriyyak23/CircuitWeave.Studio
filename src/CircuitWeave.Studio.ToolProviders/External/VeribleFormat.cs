using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External.Lsp;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record VeribleFormatResult(ToolRunStatus Status, string Message,
    string? SourceSha256 = null, string? Preview = null)
{
    /// <summary>Exact text comparison only; null when no formatting result is available.</summary>
    public bool? OutputMatchesSource { get; init; }
}

/// <summary>Explicit one-shot formatting preview; never writes the selected source.</summary>
public sealed class VeribleFormat
{
    internal const string Id = "verible-format";
    private const string Permission = "hdl-format-preview";
    private const string FileName = "input.sv";
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static readonly ApprovedToolAction VersionAction = new("version", Permission, ["--version"], Budget, 4096);
    internal static readonly ApprovedToolAction FormatAction = new("preview", Permission,
        ["--inplace=false", "--failsafe_success=false", FileName], Budget, 1024 * 1024);

    private readonly IToolProcessRunner? runner;
    private readonly ExternalToolHostSession? hostSession;

    public VeribleFormat(IToolProcessRunner? runner = null) => this.runner = runner;

    private VeribleFormat(IToolProcessRunner? runner, ExternalToolHostSession hostSession)
    {
        this.runner = runner;
        this.hostSession = hostSession ?? throw new ArgumentNullException(nameof(hostSession));
    }

    /// <summary>Use the profile-pinned provider and the same registry/approval bridge as the host session.</summary>
    public static VeribleFormat CreateForHostSession(ExternalToolHostSession hostSession) =>
        new(null, hostSession);

    public static Task CheckPinAsync(VeriblePin pin, CancellationToken token) =>
        VeribleLint.CheckPinAsync(pin, "verible-verilog-format.exe", token);

    public static async Task RequireCurrentAsync(string sourcePath, string expectedSha256, CancellationToken token)
    {
        byte[] current = await ReadSourceAsync(SafeToolPaths.RequireCanonicalAbsolute(sourcePath), token);
        if (!Convert.ToHexString(SHA256.HashData(current)).Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("STALE: source changed after formatting.");
    }

    public Task<VeribleFormatResult> RunAsync(VeriblePin pin, string sourcePath,
        bool userApproved, CancellationToken token = default,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits = null)
        => RunCoreAsync(pin, sourcePath, null, null, userApproved, token, executionLimits);

    /// <summary>Creates a formatting preview from immutable admitted bytes without reopening their source path.</summary>
    public Task<VeribleFormatResult> RunCapturedAsync(VeriblePin pin, ReadOnlyMemory<byte> capturedSource,
        string expectedSourceSha256, bool userApproved, CancellationToken token = default,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits = null)
    {
        byte[] privateCopy = capturedSource.ToArray();
        return RunCoreAsync(pin, null, privateCopy, expectedSourceSha256,
            userApproved, token, executionLimits);
    }

    private async Task<VeribleFormatResult> RunCoreAsync(VeriblePin pin, string? sourcePath,
        byte[]? capturedSource, string? expectedSourceSha256, bool userApproved,
        CancellationToken token,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits)
    {
        if (!userApproved) return new(ToolRunStatus.Blocked, "No explicit consent for this run.");
        DirectoryInfo? stage = null;
        string? stagedFile = null;
        try
        {
            await CheckPinAsync(pin, token);
            string? path = sourcePath is null ? null : SafeToolPaths.RequireCanonicalAbsolute(sourcePath);
            if (path is not null && !Path.GetExtension(path).Equals(".sv", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select a local .sv file.");
            byte[] input = capturedSource?.ToArray() ?? await ReadSourceAsync(path!, token);
            if (input.Length > 256 * 1024)
                throw new InvalidDataException("Source exceeds the 256 KiB preview limit.");
            if (expectedSourceSha256 is not null && (!PinnedHdlWorkspace.IsDigest(expectedSourceSha256) ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(input),
                    Convert.FromHexString(expectedSourceSha256))))
                return new(ToolRunStatus.Blocked, "STALE: captured RTL differs from accepted artifact SHA-256.");
            string text = Utf8.GetString(input);
            if (string.IsNullOrWhiteSpace(text) || text.Contains('\0'))
                throw new InvalidDataException("Select a nonempty UTF-8 source file.");
            byte[] inputHash = SHA256.HashData(input);
            string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
            SafeToolPaths.CheckComponentsNoLinks(temp, directory: true);
            stage = Directory.CreateTempSubdirectory("cw-verible-format-");
            stagedFile = Path.Combine(stage.FullName, FileName);
            await using (FileStream staged = new FileStream(stagedFile, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous))
                await staged.WriteAsync(input, token);
            AppContainerInputTreeManifest inputTree = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { [FileName] = Convert.ToHexString(SHA256.HashData(input)) }, [""]);
            ApprovedToolBridge bridge;
            if (hostSession is not null)
            {
                if (!hostSession.Registry.TryGet(Id, out ApprovedToolProvider? registered) ||
                    registered.VersionPin != pin.Version ||
                    !registered.ExecutableSha256.Equals(pin.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    !SafeToolPaths.Equal(registered.AbsoluteExecutablePath, pin.Path) ||
                    !registered.Actions.ContainsKey(VersionAction.Id) ||
                    !registered.Actions.ContainsKey(FormatAction.Id))
                    return new(ToolRunStatus.Blocked, "The shared host registry does not contain this exact Verible formatter pin and actions.");
                bridge = hostSession.Bridge;
            }
            else
            {
                ApprovedToolProvider provider = new ApprovedToolProvider(Id, pin.Version, pin.Sha256,
                    Path.GetDirectoryName(pin.Path)!, pin.Path, stage.FullName, [VersionAction, FormatAction]);
                if (runner is null && !OperatingSystem.IsWindows())
                    return new(ToolRunStatus.Blocked, "The formatter requires Windows x64 AppContainer confinement.");
                IToolProcessRunner confinedRunner = runner ?? new WindowsVeribleFormatAppContainerRunner();
                bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), confinedRunner,
                    executionLimits: executionLimits);
            }
            if (!OperatingSystem.IsWindows() && runner is null && hostSession is not null)
                return new(ToolRunStatus.Blocked, "The formatter requires Windows x64 AppContainer confinement.");
            async Task<ToolExecutionReceipt> Execute(ApprovedToolAction action)
            {
                StudioToolRequest request = inputTree.Bind(new StudioToolRequest(Id, action.ExactArguments, stage.FullName, Budget));
                bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
                return await bridge.Executor.RunDetailedWithInputTreeAsync(request, inputTree, token);
            }
            ToolExecutionReceipt version = await Execute(VersionAction);
            if (version.Status != ToolRunStatus.CompletedUnqualified) return new(version.Status, version.Diagnostic);
            if (version.CapturedStdout.Split('\n', 2)[0].TrimEnd('\r') != "Version\t" + pin.Version ||
                version.CapturedStderr.Length != 0)
                return new(ToolRunStatus.Blocked, "Unexpected formatter version.");
            ToolExecutionReceipt result = await Execute(FormatAction);
            if (result.Status != ToolRunStatus.CompletedUnqualified) return new(result.Status, result.Diagnostic);
            bool sourceUnchanged = true;
            if (path is not null)
            {
                byte[] current = await ReadSourceAsync(path, token);
                sourceUnchanged = CryptographicOperations.FixedTimeEquals(inputHash, SHA256.HashData(current));
            }
            byte[] stagedCurrent = await ReadSourceAsync(stagedFile, token);
            if (!sourceUnchanged ||
                !CryptographicOperations.FixedTimeEquals(inputHash, SHA256.HashData(stagedCurrent)))
                return new(ToolRunStatus.Blocked, "STALE: source or staged bytes changed during formatting.");
            return new(ToolRunStatus.CompletedUnqualified, "Formatting preview only; original file unchanged.",
                Convert.ToHexString(inputHash), result.CapturedStdout)
                { OutputMatchesSource = string.Equals(text, result.CapturedStdout, StringComparison.Ordinal) };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return new(ToolRunStatus.Cancelled, "Formatting preview cancelled."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                   ArgumentException or BadImageFormatException or DecoderFallbackException)
        { return new(ToolRunStatus.Blocked, ex.Message); }
        finally
        {
            try
            {
                if (stage is not null)
                {
                    SafeToolPaths.CheckComponentsNoLinks(stage.FullName, directory: true);
                    if (stagedFile is not null) File.Delete(stagedFile);
                    stage.Delete();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Security.SecurityException)
                { throw new ToolCleanupUnconfirmedException("Private tool staging cleanup unconfirmed.", ex); }
        }
    }

    private static async Task<byte[]> ReadSourceAsync(string path, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous);
        if (stream.Length > 256 * 1024) throw new InvalidDataException("Source exceeds the 256 KiB preview limit.");
        byte[] bytes = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes, token);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Source grew while being read.");
        return bytes;
    }
}
