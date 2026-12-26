using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.Integration;

/// <summary>One independently captured file-bearing compiler input in response order.</summary>
public sealed record StudioCompilerInputProjectionPinV1(string Kind, string Path)
{
    /// <summary>
    /// Optional zero-based token index in the pinned response-expanded argv. The legacy
    /// planning entry point ignores no supplied index and refuses indexed rows; use the
    /// explicit indexed entry point to validate this field.
    /// </summary>
    public int? ArgumentIndex { get; init; }
}

/// <summary>Owns a planning-stage lease. Other compiler inputs are not pinned or held.</summary>
public sealed class StudioExternalEditorConfigCompilerProjectionV1 : IDisposable
{
    private readonly StudioExternalEditorConfigStageV1 _stage;
    public ImmutableArray<string> PlannedArguments { get; }
    public ImmutableArray<StudioCompilerInputProjectionPinV1> UnverifiedInputs { get; }
    public bool CanAuthorizeCompilerExecution => false;
    public string WorkingDirectory { get; }
    public int RequiredDirectoryHandles => _stage.RequiredDirectoryHandles;
    internal StudioExternalEditorConfigCompilerProjectionV1(StudioExternalEditorConfigStageV1 stage,
        ImmutableArray<string> arguments, string workingDirectory,
        ImmutableArray<StudioCompilerInputProjectionPinV1> unverifiedInputs) =>
        (_stage, PlannedArguments, WorkingDirectory, UnverifiedInputs) =
            (stage, arguments, workingDirectory, unverifiedInputs);
    public void Dispose() => _stage.Dispose();
}

public static class ExternalEditorConfigCompilerProjectionV1
{
    /// <summary>
    /// Plans ordered argument paths from a bounded response. The result is not executable authority.
    /// The original working directory is retained for all unchanged relative switches.
    /// This operation supplies no compiler authority or path-sensitive equivalence evidence.
    /// </summary>
    public static StudioExternalEditorConfigCompilerProjectionV1 StageAndPlan(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        IReadOnlyList<StudioExternalEditorConfigScopeSourceBytesV1> orderedSourceBytes,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioCompilerInputProjectionPinV1> orderedInputs, CancellationToken token = default)
    {
        ImmutableArray<StudioCompilerInputProjectionPinV1> frozenInputs = FreezePins(orderedInputs);
        return StageAndPlanCore(capture, expected, orderedSourceBytes, responseBytes, expectedResponseSha256,
            frozenInputs, default, default, token);
    }

    /// <summary>
    /// Opt-in planning path for HB rows whose ArgumentIndex is the zero-based token index
    /// in the independently pinned response-expanded argv. It excludes the external @rsp
    /// token and any Host-injected prefix. Existing StageAndPlan callers keep their contract.
    /// </summary>
    public static StudioExternalEditorConfigCompilerProjectionV1 StageAndPlanIndexedV1(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        IReadOnlyList<StudioExternalEditorConfigScopeSourceBytesV1> orderedSourceBytes,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioCompilerInputProjectionPinV1> orderedInputs, CancellationToken token = default)
    {
        ImmutableArray<StudioCompilerInputProjectionPinV1> frozenInputs = FreezePins(orderedInputs);
        if (frozenInputs.Length is < 1 or > 512)
            throw Refuse("Indexed compiler input inventory is outside the existing projection bound.");
        var indices = new int[frozenInputs.Length];
        int previous = -1;
        for (int i = 0; i < frozenInputs.Length; i++)
        {
            StudioCompilerInputProjectionPinV1 pin = frozenInputs[i];
            if (pin.ArgumentIndex is not int index || index < 0 || index <= previous)
                throw Refuse("Indexed compiler input rows require unique increasing response token indices.");
            indices[i] = index;
            previous = index;
        }
        return StageAndPlanCore(capture, expected, orderedSourceBytes, responseBytes, expectedResponseSha256,
            frozenInputs, default, ImmutableArray.CreateRange(indices), token);
    }

    private static ImmutableArray<StudioCompilerInputProjectionPinV1> FreezePins(
        IReadOnlyList<StudioCompilerInputProjectionPinV1> orderedInputs)
    {
        ArgumentNullException.ThrowIfNull(orderedInputs);
        int count = orderedInputs.Count;
        if (count is < 1 or > 512)
            throw Refuse("Compiler input inventory is outside the existing projection bound.");
        var frozen = ImmutableArray.CreateBuilder<StudioCompilerInputProjectionPinV1>(count);
        for (int i = 0; i < count; i++)
        {
            StudioCompilerInputProjectionPinV1 pin = orderedInputs[i] ??
                throw Refuse("Compiler input pin is missing.");
            frozen.Add(pin with { });
        }
        return frozen.MoveToImmutable();
    }

    internal static StudioExternalEditorConfigCompilerProjectionV1 StageAndPlanCore(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected,
        IReadOnlyList<StudioExternalEditorConfigScopeSourceBytesV1> orderedSourceBytes,
        ReadOnlyMemory<byte> responseBytes, string expectedResponseSha256,
        IReadOnlyList<StudioCompilerInputProjectionPinV1> orderedInputs,
        ImmutableArray<StudioExternalEditorConfigRawInputV1> fullClosure,
        ImmutableArray<int> expectedArgumentIndices, CancellationToken token,
        Action<ImmutableArray<string>>? preflight = null)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(orderedInputs);
        _ = ExternalEditorConfigCaptureV1Reader.AbsolutePath(capture.WorkingDirectory, "working directory");
        if (responseBytes.Length is < 1 or > 2 * 1024 * 1024 || orderedInputs.Count is < 1 or > 512)
            throw Refuse("Response or input inventory exceeds the projection bound.");
        byte[] response = responseBytes.ToArray();
        string sha = Convert.ToHexStringLower(SHA256.HashData(response));
        if (sha != expectedResponseSha256 || sha != capture.ResponseSha256)
            throw Refuse("Response bytes differ from the independently pinned capture.");
        var pins = new StudioCompilerInputProjectionPinV1[orderedInputs.Count];
        for (int i = 0; i < pins.Length; i++)
            pins[i] = orderedInputs[i] ?? throw Refuse("Missing compiler input pin.");
        bool indexed = !expectedArgumentIndices.IsDefault;
        if (!indexed && pins.Any(pin => pin.ArgumentIndex is not null))
            throw Refuse("ArgumentIndex requires the explicit indexed planning entry point.");
        if (indexed && expectedArgumentIndices.Length != pins.Length)
            throw Refuse("Indexed argument positions differ from the ordered compiler input inventory.");
        if (indexed)
        {
            int previousIndex = -1;
            for (int i = 0; i < pins.Length; i++)
            {
                if (pins[i].ArgumentIndex != expectedArgumentIndices[i] || expectedArgumentIndices[i] <= previousIndex)
                    throw Refuse("Indexed compiler input rows changed or are not in unique response token order.");
                previousIndex = expectedArgumentIndices[i];
            }
        }
        if (!fullClosure.IsDefault)
        {
            if (fullClosure.Length != pins.Length) throw Refuse("Full closure count differs from the input pins.");
            for (int i = 0; i < pins.Length; i++)
                if (fullClosure[i].InputOrdinal != i || fullClosure[i].Kind != pins[i].Kind ||
                    !fullClosure[i].Path.Equals(pins[i].Path, StringComparison.OrdinalIgnoreCase) ||
                    indexed && fullClosure[i].ArgumentIndex != expectedArgumentIndices[i])
                    throw Refuse("Full closure differs from the ordered input pins.");
        }
        ParsedArgument[] args = Parse(response);
        var inputArgIndices = new int[pins.Length];
        int ordinal = 0;
        for (int i = 0; i < args.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            ParsedArgument parsedArgument = args[i];
            string arg = parsedArgument.Value;
            (string? kind, string? value) = Classify(arg);
            if (kind is null) continue;
            if (ordinal >= pins.Length || pins[ordinal].Kind != kind || value is null ||
                value.Length == 0 || value.IndexOfAny([';', '*', '?', '"', '\0']) >= 0 ||
                value.Contains(',') && kind is not ("source" or "sourceLink") &&
                    !(kind == "embeddedFile" && parsedArgument.QuotedOperand))
                throw Refuse("Compiler input kind or operand is ambiguous.");
            if (indexed && expectedArgumentIndices[ordinal] != i)
                throw Refuse("Compiler input token index differs from its independently pinned ArgumentIndex.");
            _ = ExternalEditorConfigCaptureV1Reader.AbsoluteFilePath(pins[ordinal].Path, "compiler input pin");
            string path = Path.GetFullPath(value, capture.WorkingDirectory);
            _ = ExternalEditorConfigCaptureV1Reader.AbsoluteFilePath(path, "compiler input operand");
            if (!Path.IsPathFullyQualified(pins[ordinal].Path) ||
                !path.Equals(pins[ordinal].Path, StringComparison.OrdinalIgnoreCase))
                throw Refuse("Compiler input path differs from its ordered independent pin.");
            inputArgIndices[ordinal++] = i;
        }
        if (ordinal != pins.Length) throw Refuse("Compiler input inventory is incomplete.");

        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(orderedSourceBytes);
        ArgumentNullException.ThrowIfNull(expected.OrderedSources);
        ArgumentNullException.ThrowIfNull(expected.OrderedAnalyzerConfigs);
        int sourceCount = expected.OrderedSources.Count;
        int configCount = expected.OrderedAnalyzerConfigs.Count;
        if (sourceCount is < 1 or > 512 || configCount is < 1 or > 256 ||
            sourceCount + configCount > 512 || orderedSourceBytes.Count != sourceCount)
            throw Refuse("Scope inventories exceed the planning bound.");
        // Freeze all caller-owned lists before preflight and reuse the same inputs for staging.
        var frozenSources = new StudioExternalEditorConfigScopeSourcePinV1[sourceCount];
        var frozenBytes = new StudioExternalEditorConfigScopeSourceBytesV1[sourceCount];
        var frozenConfigs = new StudioExternalEditorConfigScopeConfigPinV1[configCount];
        for (int i = 0; i < sourceCount; i++)
        {
            frozenSources[i] = expected.OrderedSources[i];
            frozenBytes[i] = orderedSourceBytes[i];
        }
        for (int i = 0; i < configCount; i++) frozenConfigs[i] = expected.OrderedAnalyzerConfigs[i];
        var frozenExpected = expected with { OrderedSources = frozenSources, OrderedAnalyzerConfigs = frozenConfigs };
        var material = ExternalEditorConfigCaptureV1Reader.PrepareScopeMaterial(capture, frozenExpected, frozenBytes);
        string[] planned = Project(material.Plan);
        preflight?.Invoke(ImmutableArray.CreateRange(planned));

        // Physical staging starts only after all joins and the argv budget have passed.
        var stage = ExternalEditorConfigScopeMaterializerV1.StageCore(capture, frozenExpected, frozenBytes, fullClosure, token);
        try
        {
            if (!material.Plan.StagingRoot.Equals(stage.Plan.StagingRoot, StringComparison.OrdinalIgnoreCase) ||
                !material.Plan.Sources.SequenceEqual(stage.Plan.Sources) ||
                !material.Plan.AnalyzerConfigs.SequenceEqual(stage.Plan.AnalyzerConfigs) ||
                !planned.SequenceEqual(Project(stage.Plan), StringComparer.Ordinal))
                throw Refuse("Materialized stage differs from the preflight plan.");
            preflight?.Invoke(ImmutableArray.CreateRange(planned));
            var unverified = fullClosure.IsDefault
                ? pins.Where(pin => pin.Kind is not ("source" or "analyzerConfig" or "embeddedFile")).ToImmutableArray()
                : ImmutableArray<StudioCompilerInputProjectionPinV1>.Empty;
            return new(stage, ImmutableArray.CreateRange(planned), capture.WorkingDirectory, unverified);
        }
        catch
        {
            stage.Dispose();
            // The Host owns quarantine/cleanup of the private stage, including failed projections.
            throw;
        }

        string[] Project(StudioExternalEditorConfigScopePlanV1 plan)
        {
            var allPaths = fullClosure.IsDefault ? null :
                ExternalEditorConfigScopeMaterializerV1.PlanClosurePaths(plan, fullClosure, token);
            var sources = plan.Sources.ToDictionary(row => row.InputOrdinal);
            var configs = plan.AnalyzerConfigs.ToDictionary(row => row.InputOrdinal);
            var sourcePaths = plan.Sources.ToDictionary(row => row.OriginalPath, StringComparer.OrdinalIgnoreCase);
            foreach (var row in plan.Sources) MatchPin(row.InputOrdinal, "source", row.OriginalPath);
            foreach (var row in plan.AnalyzerConfigs) MatchPin(row.InputOrdinal, "analyzerConfig", row.OriginalPath);

            void MatchPin(int index, string kind, string path)
            {
                if (index >= pins.Length || pins[index].Kind != kind ||
                    !path.Equals(pins[index].Path, StringComparison.OrdinalIgnoreCase))
                    throw Refuse("Stage plan does not join the ordered compiler input inventory.");
            }

            string[] projected = args.Select(argument => argument.Value).ToArray();
            for (int i = 0; i < pins.Length; i++)
            {
                int index = inputArgIndices[i];
                string arg = projected[index];
                switch (pins[i].Kind)
                {
                    case "source":
                        if (!sources.TryGetValue(i, out var source)) throw Refuse("Missing staged source.");
                        projected[index] = source.StagedPath;
                        break;
                    case "analyzerConfig":
                        if (!configs.TryGetValue(i, out var config)) throw Refuse("Missing staged analyzer config.");
                        projected[index] = arg[..(arg.IndexOf(':') + 1)] + config.StagedPath;
                        break;
                    case "embeddedFile":
                        if (!sourcePaths.TryGetValue(pins[i].Path, out var embedded))
                            throw Refuse("Embedded input is not a staged source.");
                        string embeddedPath = embedded.StagedPath;
                        if (embeddedPath.IndexOfAny([',', ';']) >= 0) embeddedPath = "\"" + embeddedPath + "\"";
                        projected[index] = arg[..(arg.IndexOf(':') + 1)] + embeddedPath;
                        break;
                    default:
                        if (allPaths is not null)
                            projected[index] = arg[..(arg.IndexOf(':') + 1)] + allPaths[pins[i].Path];
                        break;
                }
            }
            // ArgumentList callers must also account for the executable and outer switches.
            if (projected.Sum(arg => (long)arg.Length + 3) > 32760)
                throw Refuse("Projected argv exceeds the Windows command-line budget.");
            return projected;
        }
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

    private readonly record struct ParsedArgument(string Value, bool QuotedOperand);

    private static ParsedArgument[] Parse(byte[] response)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(response); }
        catch (DecoderFallbackException e) { throw new InvalidDataException("Response is not UTF-8.", e); }
        if (text.StartsWith('\uFEFF')) text = text[1..];
        // Only whole positional source paths and whole file-switch operands may be quoted.
        // No escapes, concatenated fragments, comments or nested response syntax.
        if (text.IndexOfAny(['#', '@']) >= 0 ||
            text.Any(c => char.IsControl(c) && c is not ('\t' or '\r' or '\n')) ||
            text.Any(c => char.IsWhiteSpace(c) && c is not (' ' or '\t' or '\r' or '\n')))
            throw Refuse("Ambiguous response grammar is outside the planning profile.");
        static bool Separator(char c) => c is ' ' or '\t' or '\r' or '\n';
        var args = new List<ParsedArgument>();
        int position = 0;
        while (position < text.Length)
        {
            while (position < text.Length && Separator(text[position])) position++;
            if (position == text.Length) break;
            int start = position;
            while (position < text.Length && !Separator(text[position]) && text[position] != '"') position++;
            string arg = text[start..position];
            bool quotedOperand = false;
            if (position < text.Length && text[position] == '"')
            {
                string prefix = arg;
                if (prefix.Length != 0 && (prefix[0] is not ('/' or '-') ||
                    prefix[^1] != ':' || prefix.IndexOf(':') != prefix.Length - 1))
                    throw Refuse("Quoted response operand has an unsupported prefix.");
                int content = ++position;
                while (position < text.Length && text[position] != '"')
                {
                    if (text[position] is '\t' or '\r' or '\n')
                        throw Refuse("Quoted response operand contains a line break or tab.");
                    position++;
                }
                if (position == text.Length || position == content || text[position - 1] == '\\')
                    throw Refuse("Unterminated, empty or escaped quoted operand.");
                arg = prefix + text[content..position++];
                quotedOperand = true;
                if (position < text.Length && !Separator(text[position]))
                    throw Refuse("Concatenated quoted response fragments are unsupported.");
                var (kind, _) = Classify(arg);
                if (kind is null || prefix.Length == 0 && kind != "source" ||
                    prefix.Length != 0 && kind == "source")
                    throw Refuse("Quotes are permitted only around a complete file operand.");
            }
            if (arg.Length == 0 || args.Count >= 8192) throw Refuse("Response argument count exceeds the bound.");
            args.Add(new ParsedArgument(arg, quotedOperand));
        }
        if (args.Count == 0) throw Refuse("Response has no arguments.");
        return args.ToArray();
    }

    private static InvalidDataException Refuse(string message) => new(message);
}
