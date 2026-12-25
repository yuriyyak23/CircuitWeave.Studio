using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;

namespace CircuitWeave.Studio.Integration;

/// <summary>Independent deployment pin for a compiler tool file.</summary>
public sealed record StudioCompilerToolFilePinV1(string Path, long ByteLength, string Sha256);

/// <summary>
/// Owns tool-file and stage leases. The Host must keep this alive until the child exits.
/// Child environment is inherited with an optional caller-supplied delta or full replacement.
/// Tool runtime dependencies and execution authority remain the Host's responsibility.
/// </summary>
public sealed class StudioExternalEditorConfigHostCompilerPlanV1 : IDisposable
{
    private readonly StudioExternalEditorConfigRawClosurePlanV1 _closure;
    private readonly List<IDisposable> _tools;
    private bool _disposed;
    public string ExecutablePath { get; }
    public string WorkingDirectory => _closure.WorkingDirectory;
    public ImmutableArray<string> ArgumentList { get; }
    public ImmutableDictionary<string, string?> EnvironmentAssignments { get; }
    public bool ReplaceInheritedEnvironment { get; }
    public bool CanAuthorizeCompilerExecution => false;
    internal StudioExternalEditorConfigHostCompilerPlanV1(string executable,
        ImmutableArray<string> arguments, ImmutableDictionary<string, string?> environment,
        bool replaceInheritedEnvironment,
        StudioExternalEditorConfigRawClosurePlanV1 closure, List<IDisposable> tools) =>
        (ExecutablePath, ArgumentList, EnvironmentAssignments, ReplaceInheritedEnvironment, _closure, _tools) =
            (executable, arguments, environment, replaceInheritedEnvironment, closure, tools);

    /// <summary>
    /// Creates a mutable, unstarted process description with inherited environment,
    /// then applies the plan's caller-supplied delta or full replacement.
    /// The Host must establish authority and retain this plan until the child exits.
    /// Runtime dependencies and subsequent StartInfo mutations are outside this plan.
    /// </summary>
    public ProcessStartInfo CreateUnstartedStartInfo()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var info = new ProcessStartInfo(ExecutablePath) { UseShellExecute = false, WorkingDirectory = WorkingDirectory };
        foreach (string argument in ArgumentList) info.ArgumentList.Add(argument);
        if (ReplaceInheritedEnvironment) info.Environment.Clear();
        foreach (var assignment in EnvironmentAssignments)
            if (assignment.Value is null) info.Environment.Remove(assignment.Key);
            else info.Environment[assignment.Key] = assignment.Value;
        return info;
    }

    /// <summary>
    /// Checks mutable process fields immediately before a Host-owned launch.
    /// A successful check does not bind or authorize the later Start call.
    /// </summary>
    public void VerifyPlanFieldsAtObservation(ProcessStartInfo info)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(info);
        if (info.UseShellExecute || !info.FileName.Equals(ExecutablePath, StringComparison.OrdinalIgnoreCase) ||
            !info.WorkingDirectory.Equals(WorkingDirectory, StringComparison.OrdinalIgnoreCase) ||
            info.ArgumentList.Count != ArgumentList.Length)
            throw new InvalidDataException("ProcessStartInfo fields differ from the held compiler plan.");
        for (int i = 0; i < ArgumentList.Length; i++)
            if (!string.Equals(info.ArgumentList[i], ArgumentList[i], StringComparison.Ordinal))
                throw new InvalidDataException("ProcessStartInfo argument order differs from the held compiler plan.");
        foreach (var assignment in EnvironmentAssignments)
        {
            bool present = info.Environment.TryGetValue(assignment.Key, out string? value);
            if (assignment.Value is null ? present : !present || !string.Equals(value, assignment.Value, StringComparison.Ordinal))
                throw new InvalidDataException("ProcessStartInfo environment differs from the held plan.");
        }
        if (ReplaceInheritedEnvironment && info.Environment.Count != EnvironmentAssignments.Count(pair => pair.Value is not null))
            throw new InvalidDataException("ProcessStartInfo contains missing or additional environment entries.");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _closure.Dispose();
        for (int i = _tools.Count - 1; i >= 0; i--) _tools[i].Dispose();
        _tools.Clear();
    }
}

public static class ExternalEditorConfigHostCompilerPlanV1
{
    /// <summary>
    /// Prepares a direct-argv dotnet exec plan from independently pinned tools and raw inputs.
    /// No process is started. The caller owns stage cleanup/quarantine even on partial failure.
    /// </summary>
    public static StudioExternalEditorConfigHostCompilerPlanV1 Prepare(
        StudioCompilerToolFilePinV1 dotnet, StudioCompilerToolFilePinV1 csc,
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioExternalEditorConfigRawInputV1> orderedInputs, CancellationToken token = default) =>
        Prepare(dotnet, csc, capture, expected, responseBytes, expectedResponseSha256, orderedInputs, null, token);

    public static StudioExternalEditorConfigHostCompilerPlanV1 Prepare(
        StudioCompilerToolFilePinV1 dotnet, StudioCompilerToolFilePinV1 csc,
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioExternalEditorConfigRawInputV1> orderedInputs,
        IReadOnlyDictionary<string, string?>? environmentAssignments, CancellationToken token = default) =>
        Prepare(dotnet, csc, capture, expected, responseBytes, expectedResponseSha256, orderedInputs,
            environmentAssignments, replaceInheritedEnvironment: false, token);

    public static StudioExternalEditorConfigHostCompilerPlanV1 Prepare(
        StudioCompilerToolFilePinV1 dotnet, StudioCompilerToolFilePinV1 csc,
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioExternalEditorConfigRawInputV1> orderedInputs,
        IReadOnlyDictionary<string, string?>? environmentAssignments,
        bool replaceInheritedEnvironment, CancellationToken token = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        ArgumentNullException.ThrowIfNull(dotnet);
        ArgumentNullException.ThrowIfNull(csc);
        ArgumentNullException.ThrowIfNull(expected);
        ImmutableDictionary<string, string?> environment = FreezeEnvironment(environmentAssignments, replaceInheritedEnvironment);
        string dotnetPath = ExternalEditorConfigCaptureV1Reader.AbsoluteFilePath(dotnet.Path, "dotnet tool");
        string cscPath = ExternalEditorConfigCaptureV1Reader.AbsoluteFilePath(csc.Path, "Csc tool");
        if (dotnet.ByteLength <= 0 || csc.ByteLength <= 0 ||
            !Digest(dotnet.Sha256) || !Digest(csc.Sha256) ||
            !Path.GetFileName(dotnetPath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(cscPath).Equals("csc.dll", StringComparison.OrdinalIgnoreCase) ||
            dotnetPath.Equals(cscPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Tool roles require dotnet.exe and csc.dll.");
        ExternalEditorConfigCaptureV1Reader.RejectStageOverlap(expected.StagingRoot, dotnetPath);
        ExternalEditorConfigCaptureV1Reader.RejectStageOverlap(expected.StagingRoot, cscPath);
        var handles = new List<IDisposable>();
        StudioExternalEditorConfigRawClosurePlanV1? closure = null;
        try
        {
            HoldTool(dotnet with { Path = dotnetPath }, expected.StagingRoot, handles, token);
            HoldTool(csc with { Path = cscPath }, expected.StagingRoot, handles, token);
            closure = ExternalEditorConfigRawClosureV1.StageAndPlanWithPreflight(capture, expected, responseBytes,
                expectedResponseSha256, orderedInputs, token, planned => _ = BuildArguments(dotnet, csc, planned));
            var frozen = BuildArguments(dotnet, csc, closure.PlannedArguments);
            return new(dotnetPath, frozen, environment, replaceInheritedEnvironment, closure, handles);
        }
        catch
        {
            closure?.Dispose();
            for (int i = handles.Count - 1; i >= 0; i--) handles[i].Dispose();
            throw;
        }
    }

    private static ImmutableDictionary<string, string?> FreezeEnvironment(
        IReadOnlyDictionary<string, string?>? assignments, bool replaceInheritedEnvironment)
    {
        var result = ImmutableDictionary.CreateBuilder<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (assignments is null) return result.ToImmutable();
        foreach (var pair in assignments)
        {
            if (string.IsNullOrEmpty(pair.Key) || pair.Key.Contains('=') || pair.Key.Any(char.IsControl) ||
                pair.Value?.Any(char.IsControl) == true || replaceInheritedEnvironment && pair.Value is null ||
                !result.TryAdd(pair.Key, pair.Value))
                throw new InvalidDataException("Environment assignment is malformed or duplicated.");
        }
        return result.ToImmutable();
    }

    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static ImmutableArray<string> BuildArguments(StudioCompilerToolFilePinV1 dotnet,
        StudioCompilerToolFilePinV1 csc, ImmutableArray<string> planned)
    {
        if (planned.Any(arg => arg.Equals("/noconfig", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-noconfig", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The response must not contain the outer /noconfig switch.");
        var arguments = ImmutableArray.CreateBuilder<string>(planned.Length + 3);
        arguments.Add("exec");
        arguments.Add(csc.Path);
        arguments.Add("/noconfig");
        arguments.AddRange(planned);
        var frozen = arguments.MoveToImmutable();
        long size = 2L + dotnet.Path.Length + 1;
        foreach (string argument in frozen) size += 1 + QuotedLength(argument);
        if (size > 32767)
            throw new InvalidDataException($"Windows command-line upper bound {size} exceeds 32767 characters.");
        return frozen;
    }

    // The independently pinned length bounds this read. Without a separate approved
    // resource limit, a large pin can still consume substantial I/O and time.
    private static void HoldTool(StudioCompilerToolFilePinV1 pin, string stageRoot,
        List<IDisposable> handles, CancellationToken token)
    {
        string path = ExternalEditorConfigCaptureV1Reader.AbsoluteFilePath(pin.Path, "compiler tool");
        _ = ExternalEditorConfigCaptureV1Reader.AbsolutePath(stageRoot, "stage root");
        ExternalEditorConfigCaptureV1Reader.RejectStageOverlap(stageRoot, path);
        if (pin.ByteLength <= 0 || pin.Sha256 is not { Length: 64 })
            throw new InvalidDataException("Compiler tool pin is invalid.");
        var chain = new Stack<string>();
        for (DirectoryInfo? dir = new FileInfo(path).Directory; dir is not null; dir = dir.Parent) chain.Push(dir.FullName);
        while (chain.TryPop(out string? dir))
        {
            token.ThrowIfCancellationRequested();
            handles.Add(ExternalEditorConfigScopeMaterializerV1.LockDirectory(dir));
        }
        FileStream input = ExternalEditorConfigScopeMaterializerV1.OpenRegularFile(path);
        handles.Add(input);
        if (input.Length != pin.ByteLength) throw new InvalidDataException("Compiler tool length differs.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        long read = 0;
        int n;
        while ((n = input.Read(buffer)) != 0)
        {
            token.ThrowIfCancellationRequested();
            read += n;
            if (read > pin.ByteLength) throw new InvalidDataException("Compiler tool grew during capture.");
            hash.AppendData(buffer, 0, n);
        }
        if (read != pin.ByteLength || input.Length != pin.ByteLength ||
            Convert.ToHexStringLower(hash.GetHashAndReset()) != pin.Sha256)
            throw new InvalidDataException("Compiler tool raw SHA-256 differs.");
        input.Position = 0;
    }

    // Upper bound for the Windows quoting used by ProcessStartInfo.ArgumentList.
    private static long QuotedLength(string argument)
    {
        if (argument.Length != 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"')) return argument.Length;
        long length = 2;
        int slashes = 0;
        foreach (char c in argument)
        {
            if (c == '\\') { slashes++; continue; }
            length += c == '"' ? 2L * slashes + 2 : slashes + 1L;
            slashes = 0;
        }
        return length + 2L * slashes;
    }
}
