using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record YosysStructuralResult(ToolRunStatus Status, string Message,
    string? SourceSha256 = null, string? Json = null, string? JsonSha256 = null);

/// <summary>Approved one-file structural observation; no proof or semantic equivalence is produced.</summary>
public sealed class YosysStructuralRun
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(20);

    public async Task<YosysStructuralResult> RunAsync(YosysWindowsInstallation installation,
        string expectedVersion, string sourcePath, string top, bool userApproved,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits = null)
    {
        if (!userApproved) return new(ToolRunStatus.Blocked, "No explicit consent for this run.");
        if (cancellationToken.IsCancellationRequested) return new(ToolRunStatus.Cancelled, "Yosys run cancelled.");
        if (!YosysExecutionPolicy.IsSourceExecutionEnabled)
            return new(ToolRunStatus.Blocked, YosysExecutionPolicy.SourceExecutionBlockedReason);
        DirectoryInfo? stage = null;
        string? stagedSource = null;
        try
        {
            if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64)
                throw new InvalidDataException("Yosys execution requires Windows x64.");
            if (!Regex.IsMatch(expectedVersion ?? "", @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z", RegexOptions.CultureInvariant) ||
                !Regex.IsMatch(top ?? "", @"\A[A-Za-z_][A-Za-z0-9_]{0,127}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Enter a pinned version and a simple top module name.");
            string source = SafeToolPaths.RequireCanonicalAbsolute(sourcePath);
            if (!string.Equals(Path.GetExtension(source), ".sv", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Path.GetExtension(source), ".v", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select a local .sv or .v source.");
            byte[] bytes = await ReadSourceAsync(source, cancellationToken);
            _ = Utf8.GetString(bytes);
            byte[] sourceDigest = SHA256.HashData(bytes);
            await installation.RequireCurrentAsync(cancellationToken);
            string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
            SafeToolPaths.CheckComponentsNoLinks(temp, directory: true);
            stage = Directory.CreateTempSubdirectory("cw-yosys-");
            stagedSource = Path.Combine(stage.FullName, "input.sv");
            await File.WriteAllBytesAsync(stagedSource, bytes, cancellationToken);
            AppContainerInputTreeManifest sourceTree = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { ["input.sv"] = Convert.ToHexString(sourceDigest) }, [""]);
            string marker = WindowsYosysAppContainerRunner.IdentityArgument(installation);
            ApprovedToolAction version = new ApprovedToolAction("version", "yosys-structural", [marker, "-V"], Budget, 4096);
            string script = "read_verilog -sv input.sv; hierarchy -top " + top + "; proc; opt; write_json";
            ApprovedToolAction structural = new ApprovedToolAction("netlist", "yosys-structural",
                [marker, "-Q", "-T", "-q", "-p", script], Budget, 1024 * 1024);
            ApprovedToolProvider provider = new ApprovedToolProvider("yosys", expectedVersion!, installation.FileSha256["yosys.exe"],
                Path.GetDirectoryName(installation.ExecutablePath)!, installation.ExecutablePath, stage.FullName,
                [version, structural]);
            ApprovedToolBridge bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]),
                new WindowsYosysAppContainerRunner(installation), executionLimits: executionLimits);
            ToolExecutionReceipt probe = await ExecuteAsync(version);
            if (probe.Status != ToolRunStatus.CompletedUnqualified) return new(probe.Status, YosysFailureMessage.Format(probe));
            string line = probe.CapturedStdout.Trim();
            if (!(line == "Yosys " + expectedVersion || line.StartsWith("Yosys " + expectedVersion + " ", StringComparison.Ordinal)))
                return new(ToolRunStatus.Blocked, "Unexpected Yosys version: " + line);
            await RequireSourceAsync();
            ToolExecutionReceipt result = await ExecuteAsync(structural);
            if (result.Status != ToolRunStatus.CompletedUnqualified) return new(result.Status, YosysFailureMessage.Format(result));
            await RequireSourceAsync();
            return new(ToolRunStatus.CompletedUnqualified, "STRUCTURAL ONLY · verification NotRun",
                Convert.ToHexString(sourceDigest), result.CapturedStdout, result.CapturedStdoutSha256);

            Task<ToolExecutionReceipt> ExecuteAsync(ApprovedToolAction action)
            {
                StudioToolRequest request = sourceTree.Bind(new StudioToolRequest("yosys", action.ExactArguments, stage.FullName, Budget));
                bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
                return bridge.Executor.RunDetailedWithInputTreeAsync(request, sourceTree, cancellationToken);
            }
            async Task RequireSourceAsync()
            {
                byte[] current = await ReadSourceAsync(source, cancellationToken);
                byte[] staged = await ReadSourceAsync(stagedSource, cancellationToken);
                if (!CryptographicOperations.FixedTimeEquals(sourceDigest, SHA256.HashData(current)) ||
                    !CryptographicOperations.FixedTimeEquals(sourceDigest, SHA256.HashData(staged)) ||
                    Directory.EnumerateFileSystemEntries(stage.FullName).Count() != 1)
                    throw new InvalidDataException("STALE: source or staging tree changed.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return new(ToolRunStatus.Cancelled, "Yosys run cancelled."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                   ArgumentException or BadImageFormatException or NotSupportedException or
                                   System.ComponentModel.Win32Exception)
        { return new(ToolRunStatus.Blocked, ex.Message); }
        finally
        {
            try
            {
                if (stage is not null)
                {
                    SafeToolPaths.CheckComponentsNoLinks(stage.FullName, directory: true);
                    if (stagedSource is not null) File.Delete(stagedSource);
                    stage.Delete();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static async Task<byte[]> ReadSourceAsync(string path, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        if (file.Length is < 1 or > 1024 * 1024) throw new InvalidDataException("Source must be 1 byte to 1 MiB.");
        byte[] bytes = new byte[(int)file.Length];
        await file.ReadExactlyAsync(bytes, token);
        if (file.ReadByte() != -1) throw new InvalidDataException("Source changed while reading.");
        return bytes;
    }
}
