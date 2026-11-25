using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External.Lsp;
using CircuitWeave.Studio.RtlSource.External;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Captured ordered source context; revalidation reads every selected original file.</summary>
public sealed class YosysSourceSet(PinnedHdlWorkspace workspace, IHdlCurrentSourceProbe probe)
{
    public string SnapshotSha256 => workspace.Source.SnapshotDigest;
    public HdlSourceSnapshot Context => workspace.Source;
    public IReadOnlyList<HdlPinnedFile> Files => workspace.Files;
    public Task RequireCurrentAsync(CancellationToken token = default) => workspace.RequireCurrentAsync(probe, token);
}

public sealed record YosysMultiFileResult(ToolRunStatus Status, string Message,
    YosysSourceSet? Sources = null, string? Json = null, string? JsonSha256 = null);

/// <summary>One explicitly approved, bounded multi-file structural observation.</summary>
public sealed class YosysMultiFileRun
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(20);
    private const string PathPattern = @"\A(?:[A-Za-z0-9_][A-Za-z0-9_.-]*/)*[A-Za-z0-9_][A-Za-z0-9_.-]*\z";

    public async Task<YosysMultiFileResult> RunAsync(YosysWindowsInstallation installation,
        string expectedVersion, string sourceRoot, IReadOnlyList<string> files, string top,
        IReadOnlyList<string> includes, IReadOnlyDictionary<string, string> defines,
        bool userApproved, CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits = null)
    {
        if (!userApproved) return new(ToolRunStatus.Blocked, "No explicit consent for this run.");
        if (cancellationToken.IsCancellationRequested) return new(ToolRunStatus.Cancelled, "Yosys run cancelled.");
        if (!YosysExecutionPolicy.IsSourceExecutionEnabled)
            return new(ToolRunStatus.Blocked, YosysExecutionPolicy.SourceExecutionBlockedReason);
        try
        {
            if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64)
                throw new InvalidDataException("Yosys execution requires Windows x64.");
            if (!Regex.IsMatch(expectedVersion ?? "", @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z", RegexOptions.CultureInvariant) ||
                !Regex.IsMatch(top ?? "", @"\A[A-Za-z_][A-Za-z0-9_]{0,127}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Enter a pinned version and simple top module name.");
            if (files is null || includes is null || defines is null || files.Count is < 1 or > PinnedHdlWorkspace.MaximumFiles ||
                includes.Count > 32 || defines.Count > 64)
                throw new InvalidDataException("Invalid source selection or context limits.");
            // Caller-owned IReadOnlyList and IReadOnlyDictionary can still be mutable.
            // Freeze once before validation and before the first asynchronous operation.
            files = Array.AsReadOnly(files.ToArray());
            includes = Array.AsReadOnly(includes.ToArray());
            defines = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                defines.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal));
            if (files.Count is < 1 or > PinnedHdlWorkspace.MaximumFiles || includes.Count > 32 || defines.Count > 64 ||
                files.Any(x => !Regex.IsMatch(x ?? "", PathPattern, RegexOptions.CultureInvariant)) ||
                includes.Any(x => !Regex.IsMatch(x ?? "", PathPattern, RegexOptions.CultureInvariant)) ||
                defines.Any(x => !Regex.IsMatch(x.Key ?? "", @"\A[A-Za-z_][A-Za-z0-9_]{0,63}\z") ||
                    !Regex.IsMatch(x.Value ?? "", @"\A[A-Za-z0-9_]{1,64}\z")))
                throw new InvalidDataException("Use safe relative paths and literal alphanumeric defines.");
            string[] compileFiles = files.Where(x => x.EndsWith(".sv", StringComparison.Ordinal) || x.EndsWith(".v", StringComparison.Ordinal)).ToArray();
            if (compileFiles.Length == 0) throw new InvalidDataException("Select at least one .sv or .v compilation file.");
            if (files.Any(x => !(x.EndsWith(".sv", StringComparison.Ordinal) || x.EndsWith(".v", StringComparison.Ordinal) ||
                                 x.EndsWith(".svh", StringComparison.Ordinal) || x.EndsWith(".vh", StringComparison.Ordinal))))
                throw new InvalidDataException("Only lowercase .v, .sv, .vh and .svh names are supported.");
            await installation.RequireCurrentAsync(cancellationToken);
            using SlangSourceStage stage = await SlangSourceStage.CreateYosysAsync(sourceRoot, files, top!, includes, defines, cancellationToken);
            string marker = WindowsYosysAppContainerRunner.IdentityArgument(installation);
            ApprovedToolAction version = new ApprovedToolAction("version", "yosys-structural", [marker, "-V"], Budget, 4096);
            IEnumerable<string> options = includes.Select(x => "-I" + x).Concat(defines.OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => "-D" + x.Key + "=" + x.Value)).Concat(compileFiles);
            string script = "read_verilog -sv " + string.Join(' ', options) + "; hierarchy -top " + top + "; proc; opt; write_json";
            ApprovedToolAction action = new ApprovedToolAction("netlist", "yosys-structural", [marker, "-Q", "-T", "-q", "-p", script], Budget, 1024 * 1024);
            ApprovedToolProvider provider = new ApprovedToolProvider("yosys", expectedVersion!, installation.FileSha256["yosys.exe"],
                Path.GetDirectoryName(installation.ExecutablePath)!, installation.ExecutablePath, stage.Root, [version, action]);
            ApprovedToolBridge bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]),
                new WindowsYosysAppContainerRunner(installation), executionLimits: executionLimits);
            ToolExecutionReceipt versionResult = await ExecuteAsync(version);
            if (versionResult.Status != ToolRunStatus.CompletedUnqualified) return new(versionResult.Status, YosysFailureMessage.Format(versionResult));
            string line = versionResult.CapturedStdout.Trim();
            if (!(line == "Yosys " + expectedVersion || line.StartsWith("Yosys " + expectedVersion + " ", StringComparison.Ordinal)))
                return new(ToolRunStatus.Blocked, "Unexpected Yosys version: " + line);
            await stage.RequireCurrentAsync(cancellationToken);
            ToolExecutionReceipt result = await ExecuteAsync(action);
            if (result.Status != ToolRunStatus.CompletedUnqualified) return new(result.Status, YosysFailureMessage.Format(result));
            await stage.RequireCurrentAsync(cancellationToken);
            return new(ToolRunStatus.CompletedUnqualified, "STRUCTURAL ONLY · verification NotRun",
                new YosysSourceSet(stage.Workspace, stage.SourceProbe), result.CapturedStdout, result.CapturedStdoutSha256);

            Task<ToolExecutionReceipt> ExecuteAsync(ApprovedToolAction selected)
            {
                AppContainerInputTreeManifest inputTree = stage.CreateAppContainerInputManifest();
                StudioToolRequest request = inputTree.Bind(new StudioToolRequest("yosys", selected.ExactArguments, stage.Root, Budget));
                bridge.ApprovalGate.ApproveOnce(request, selected.Id, selected.Permission);
                return bridge.Executor.RunDetailedWithInputTreeAsync(request, inputTree, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return new(ToolRunStatus.Cancelled, "Yosys run cancelled."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                   ArgumentException or BadImageFormatException or NotSupportedException or
                                   System.ComponentModel.Win32Exception)
        { return new(ToolRunStatus.Blocked, ex.Message); }
    }
}
