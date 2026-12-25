using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.Integration;

/// <summary>One independently captured file-bearing compiler input in response order.</summary>
public sealed record StudioCompilerInputProjectionPinV1(string Kind, string Path);

/// <summary>Owns the stage lease for as long as projected arguments are in use.</summary>
public sealed class StudioExternalEditorConfigCompilerProjectionV1 : IDisposable
{
    private readonly StudioExternalEditorConfigStageV1 _stage;
    public ImmutableArray<string> Arguments { get; }
    public string WorkingDirectory { get; }
    internal StudioExternalEditorConfigCompilerProjectionV1(StudioExternalEditorConfigStageV1 stage,
        ImmutableArray<string> arguments, string workingDirectory) =>
        (_stage, Arguments, WorkingDirectory) = (stage, arguments, workingDirectory);
    public void Dispose() => _stage.Dispose();
}

public static class ExternalEditorConfigCompilerProjectionV1
{
    /// <summary>
    /// Projects a bounded captured response to an ordered argv for a Host-owned compiler caller.
    /// The original working directory is retained for all unchanged relative switches.
    /// This operation supplies no compiler authority or path-sensitive equivalence evidence.
    /// </summary>
    public static StudioExternalEditorConfigCompilerProjectionV1 StageAndProject(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        IReadOnlyList<StudioExternalEditorConfigScopeSourceBytesV1> orderedSourceBytes,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioCompilerInputProjectionPinV1> orderedInputs, CancellationToken token = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(orderedInputs);
        if (responseBytes.Length is < 1 or > 2 * 1024 * 1024 || orderedInputs.Count is < 1 or > 512)
            throw Refuse("Response or input inventory exceeds the projection bound.");
        byte[] response = responseBytes.ToArray();
        string sha = Convert.ToHexStringLower(SHA256.HashData(response));
        if (sha != expectedResponseSha256 || sha != capture.ResponseSha256)
            throw Refuse("Response bytes differ from the independently pinned capture.");
        var pins = new StudioCompilerInputProjectionPinV1[orderedInputs.Count];
        for (int i = 0; i < pins.Length; i++)
            pins[i] = orderedInputs[i] ?? throw Refuse("Missing compiler input pin.");
        string[] args = Parse(response);
        var inputArgIndices = new int[pins.Length];
        int ordinal = 0;
        for (int i = 0; i < args.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string arg = args[i];
            (string? kind, string? value) = Classify(arg);
            if (kind is null) continue;
            if (ordinal >= pins.Length || pins[ordinal].Kind != kind || value is null ||
                value.Length == 0 || value.IndexOfAny([';', ',', '*', '?', '"', '\0']) >= 0)
                throw Refuse("Compiler input kind or operand is ambiguous.");
            string path = Path.GetFullPath(value, capture.WorkingDirectory);
            if (!Path.IsPathFullyQualified(pins[ordinal].Path) ||
                !path.Equals(pins[ordinal].Path, StringComparison.OrdinalIgnoreCase))
                throw Refuse("Compiler input path differs from its ordered independent pin.");
            inputArgIndices[ordinal++] = i;
        }
        if (ordinal != pins.Length) throw Refuse("Compiler input inventory is incomplete.");

        var stage = ExternalEditorConfigScopeMaterializerV1.Stage(capture, expected, orderedSourceBytes, token);
        try
        {
            var sources = stage.Plan.Sources.ToDictionary(row => row.InputOrdinal);
            var configs = stage.Plan.AnalyzerConfigs.ToDictionary(row => row.InputOrdinal);
            var sourcePaths = stage.Plan.Sources.ToDictionary(row => row.OriginalPath, StringComparer.OrdinalIgnoreCase);
            foreach (var row in stage.Plan.Sources)
                MatchPin(row.InputOrdinal, "source", row.OriginalPath);
            foreach (var row in stage.Plan.AnalyzerConfigs)
                MatchPin(row.InputOrdinal, "analyzerConfig", row.OriginalPath);

            void MatchPin(int index, string kind, string path)
            {
                if (index >= pins.Length || pins[index].Kind != kind ||
                    !path.Equals(pins[index].Path, StringComparison.OrdinalIgnoreCase))
                    throw Refuse("Stage plan does not join the ordered compiler input inventory.");
            }

            for (int i = 0; i < pins.Length; i++)
            {
                int index = inputArgIndices[i];
                string arg = args[index];
                switch (pins[i].Kind)
                {
                    case "source":
                        if (!sources.TryGetValue(i, out var source)) throw Refuse("Missing staged source.");
                        args[index] = source.StagedPath;
                        break;
                    case "analyzerConfig":
                        if (!configs.TryGetValue(i, out var config)) throw Refuse("Missing staged analyzer config.");
                        args[index] = arg[..(arg.IndexOf(':') + 1)] + config.StagedPath;
                        break;
                    case "embeddedFile":
                        if (!sourcePaths.TryGetValue(pins[i].Path, out var embedded))
                            throw Refuse("Embedded input is not a staged source.");
                        args[index] = arg[..(arg.IndexOf(':') + 1)] + embedded.StagedPath;
                        break;
                }
            }
            // ArgumentList callers must also account for the executable and outer switches.
            if (args.Sum(arg => (long)arg.Length + 3) > 32760)
                throw Refuse("Projected argv exceeds the Windows command-line budget.");
            return new(stage, ImmutableArray.CreateRange(args), capture.WorkingDirectory);
        }
        catch { stage.Dispose(); throw; }
    }

    private static (string? Kind, string? Value) Classify(string arg)
    {
        if (arg.Length == 0 || arg.Any(char.IsControl) || arg.StartsWith('@'))
            throw Refuse("Empty, control-bearing or nested response argument.");
        if (arg[0] is not ('/' or '-'))
        {
            if (!arg.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                throw Refuse("Unsupported positional compiler input.");
            return ("source", arg);
        }
        int colon = arg.IndexOf(':');
        string option = arg[1..(colon < 0 ? arg.Length : colon)].ToLowerInvariant();
        string? kind = option switch
        {
            "r" or "reference" => "metadataReference",
            "a" or "analyzer" => "analyzer",
            "additionalfile" => "additionalFile",
            "analyzerconfig" => "analyzerConfig",
            "embed" => "embeddedFile",
            "sourcelink" => "sourceLink",
            _ => null
        };
        if (kind is not null)
        {
            if (colon < 0) throw Refuse("Implicit compiler file input is unsupported.");
            string value = arg[(colon + 1)..];
            if (kind == "metadataReference" && value.Contains('='))
                throw Refuse("Aliased references require a separate contract.");
            return (kind, value);
        }
        if (option is "noconfig" or "nologo" or "nostdlib" or "nostdlib+" or
            "unsafe-" or "checked-" or "d" or "define" or "t" or "target" or
            "langversion" or "nullable" or "nullable+" or "nullable-" or
            "out" or "refout" or "doc" or "pdb" or "generatedfilesout" or
            "warn" or "w" or "nowarn" or "warnaserror" or "warnaserror+" or "warnaserror-" or
            "debug" or "debug+" or "debug-" or "optimize" or "optimize+" or "optimize-" or
            "deterministic" or "deterministic+" or "utf8output" or "fullpaths" or
            "errorreport" or "filealign" or "highentropyva" or "highentropyva+" or
            "highentropyva-" or "reportanalyzer" or "preferreduilang")
            return (null, null);
        if (option == "platform" && colon > 0 && arg[(colon + 1)..].Equals("anycpu", StringComparison.OrdinalIgnoreCase) ||
            option == "features" && colon > 0 && arg[(colon + 1)..] == "InterceptorsNamespaces=;Microsoft.Extensions.Validation.Generated")
            return (null, null);
        throw Refuse("Unsupported compiler switch.");
    }

    private static string[] Parse(byte[] response)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(response); }
        catch (DecoderFallbackException e) { throw new InvalidDataException("Response is not UTF-8.", e); }
        if (text.StartsWith('\uFEFF')) text = text[1..];
        if (text.Contains('\0') || text.Contains('@') ||
            text.Split(['\r', '\n']).Any(line => line.TrimStart().StartsWith('#')))
            throw Refuse("Ambiguous response text.");
        string command = "csc.exe " + text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ');
        // The native parser has a Windows command-line length limit.
        if (command.Length > 32760) throw Refuse("Response exceeds the native argv parsing budget.");
        IntPtr pointer = CommandLineToArgvW(command, out int count);
        if (pointer == IntPtr.Zero) throw Refuse("Windows argv parsing failed.");
        try
        {
            if (count is < 2 or > 8193) throw Refuse("Response argv count exceeds the bound.");
            var args = new string[count - 1];
            for (int i = 1; i < count; i++)
                args[i - 1] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer, i * IntPtr.Size))
                    ?? throw Refuse("Windows argv contains a null entry.");
            return args;
        }
        finally { LocalFree(pointer); }
    }

    private static InvalidDataException Refuse(string message) => new(message);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr pointer);
}
