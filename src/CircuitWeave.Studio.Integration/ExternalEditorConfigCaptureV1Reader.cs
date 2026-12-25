using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Independent Host pins for the capture-only external EditorConfig sidecar.</summary>
public sealed record StudioExternalEditorConfigExpectedV1(
    int InputOrdinal, string Path, string ScopeDirectory, string WorkingDirectoryRelativeToScope,
    long ByteLength, string Sha256);

public sealed record StudioExternalEditorConfigCaptureExpectedV1(
    string ResponseSha256, string WorkingDirectory,
    IReadOnlyList<StudioExternalEditorConfigExpectedV1> OrderedConfigs)
{
    public StudioExternalEditorConfigScopePlanExpectedV1? ScopePlan { get; init; }
}

/// <summary>Independent ordered compiler-input pins for a no-I/O scope mapping plan.</summary>
public sealed record StudioExternalEditorConfigScopeSourcePinV1(
    int InputOrdinal, string Path, long ByteLength, string Sha256);

public sealed record StudioExternalEditorConfigScopeConfigPinV1(
    int InputOrdinal, string Path, long ByteLength, string Sha256, ImmutableArray<byte> Bytes);

public sealed record StudioExternalEditorConfigScopePlanExpectedV1(
    string StagingRoot,
    IReadOnlyList<StudioExternalEditorConfigScopeSourcePinV1> OrderedSources,
    IReadOnlyList<StudioExternalEditorConfigScopeConfigPinV1> OrderedAnalyzerConfigs);

public sealed record StudioExternalEditorConfigV1(
    int InputOrdinal, string Path, string ScopeDirectory, string WorkingDirectoryRelativeToScope,
    long ByteLength, string Sha256, ImmutableArray<byte> Bytes);

/// <summary>
/// A structurally pinned raw-input capture. Acceptance does not stage or execute the inputs,
/// establish compiler consumption, or grant admission/publication authority.
/// </summary>
public sealed record StudioExternalEditorConfigCaptureV1(
    string WorkingDirectory, string ResponseSha256,
    ImmutableArray<StudioExternalEditorConfigV1> Configs, string CaptureBytesSha256)
{
    public StudioExternalEditorConfigScopePlanV1? ScopePlan { get; init; }
    public const string EvidenceBoundary =
        "Raw external EditorConfig capture only; scoped staging, compiler consumption, admission and publication are not established.";
}

public sealed record StudioExternalEditorConfigStagePathV1(
    int InputOrdinal, string OriginalPath, string StagedPath, long ByteLength, string Sha256,
    string? OriginalScopeDirectory = null, string? StagedScopeDirectory = null);

/// <summary>
/// Pure path projection for a future private staging operation. It proves only that the
/// drive-relative path graph can be represented without collisions; it does not copy files,
/// preserve every path-sensitive C# behavior, or authorize compiler execution.
/// </summary>
public sealed record StudioExternalEditorConfigScopePlanV1(
    string StagingRoot,
    ImmutableArray<StudioExternalEditorConfigStagePathV1> Sources,
    ImmutableArray<StudioExternalEditorConfigStagePathV1> AnalyzerConfigs)
{
    public bool CanAuthorizeCompilerExecution => false;
    public const string EvidenceBoundary =
        "Drive-relative source/config path plan only; byte staging and path-sensitive compiler equivalence are not established.";
}

/// <summary>Raw source bytes supplied by the Host in compiler input order.</summary>
public sealed record StudioExternalEditorConfigScopeSourceBytesV1(
    int InputOrdinal, string Path, ImmutableArray<byte> Bytes);

public sealed record StudioExternalEditorConfigScopeMaterialRowV1(
    StudioExternalEditorConfigStagePathV1 Path, ImmutableArray<byte> Bytes);

/// <summary>Verified inputs for a Host-owned materializer. No files have been written.</summary>
public sealed record StudioExternalEditorConfigScopeMaterialV1(
    StudioExternalEditorConfigScopePlanV1 Plan,
    ImmutableArray<StudioExternalEditorConfigScopeMaterialRowV1> Sources,
    ImmutableArray<StudioExternalEditorConfigScopeMaterialRowV1> AnalyzerConfigs)
{
    public bool CanAuthorizeCompilerExecution => false;
}

/// <summary>Strict reader for HardwareBridge hardwarebridge/external-editorconfig-capture/v1.</summary>
public static class ExternalEditorConfigCaptureV1Reader
{
    public const string Schema = "hardwarebridge/external-editorconfig-capture/v1";
    public const int MaximumConfigCount = 256;
    public const int MaximumConfigBytes = 4 * 1024 * 1024;
    public const long MaximumAggregateConfigBytes = 4L * 1024 * 1024;
    public const int MaximumDocumentBytes = 8 * 1024 * 1024;
    private const int MaximumPathLength = 4096;
    private const int MaximumInputOrdinal = 511;

    /// <summary>
    /// Reads one bounded sidecar only when its response, working directory and every ordered
    /// config tuple match independently supplied pins. Original bytes are returned unchanged.
    /// </summary>
    public static StudioExternalEditorConfigCaptureV1 Read(
        ReadOnlyMemory<byte> documentBytes, StudioExternalEditorConfigCaptureExpectedV1 expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ValidateExpected(expected);
        if (documentBytes.Length is < 1 or > MaximumDocumentBytes)
            throw Refuse("External EditorConfig capture is missing or outside its document byte bound.");

        byte[] frozen = documentBytes.ToArray();
        string captureSha256 = Sha(frozen);
        try
        {
            using JsonDocument document = JsonDocument.Parse(frozen, new JsonDocumentOptions
            {
                MaxDepth = 5,
                AllowDuplicateProperties = false,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            JsonElement root = document.RootElement;
            Exact(root, "schema", "workingDirectory", "responseSha256", "configs");
            Match(Text(root, "schema", 128), Schema, "schema");
            string workingDirectory = AbsolutePath(Text(root, "workingDirectory", MaximumPathLength), "working directory");
            MatchPath(workingDirectory, expected.WorkingDirectory, "working directory");
            string responseSha256 = Hash(root, "responseSha256");
            Match(responseSha256, expected.ResponseSha256, "response SHA-256");

            JsonElement rows = Get(root, "configs");
            if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > MaximumConfigCount ||
                rows.GetArrayLength() != expected.OrderedConfigs.Count)
                throw Refuse("External EditorConfig row count differs from the independently pinned inventory.");

            var configs = ImmutableArray.CreateBuilder<StudioExternalEditorConfigV1>(rows.GetArrayLength());
            long aggregateBytes = 0;
            int priorOrdinal = -1;
            int rowIndex = 0;
            foreach (JsonElement row in rows.EnumerateArray())
            {
                Exact(row, "inputOrdinal", "path", "scopeDirectory", "workingDirectoryRelativeToScope",
                    "bytes", "sha256", "base64");
                StudioExternalEditorConfigExpectedV1 pin = expected.OrderedConfigs[rowIndex++];
                long ordinalValue = Integer(row, "inputOrdinal");
                if (ordinalValue > MaximumInputOrdinal || ordinalValue <= priorOrdinal)
                    throw Refuse("External EditorConfig operands are not in unique response order.");
                int ordinal = checked((int)ordinalValue);
                if (ordinal != pin.InputOrdinal)
                    throw Refuse("External EditorConfig response input ordinal differs from its independent pin.");
                priorOrdinal = ordinal;

                string path = AbsolutePath(Text(row, "path", MaximumPathLength), "EditorConfig path");
                MatchPath(path, pin.Path, "EditorConfig path");
                if (!FileName(path).Equals(".editorconfig", StringComparison.OrdinalIgnoreCase))
                    throw Refuse("Captured external config is not an .editorconfig file.");

                string scopeDirectory = AbsolutePath(Text(row, "scopeDirectory", MaximumPathLength), "scope directory");
                MatchPath(scopeDirectory, pin.ScopeDirectory, "scope directory");
                string actualParent = ParentDirectory(path);
                MatchPath(scopeDirectory, actualParent, "EditorConfig parent scope");
                if (IsWithin(workingDirectory, path) || !IsWithinOrEqual(scopeDirectory, workingDirectory))
                    throw Refuse("External EditorConfig is not an ancestor-scoped input for the pinned working directory.");

                string relative = Text(row, "workingDirectoryRelativeToScope", MaximumPathLength);
                string computedRelative = RelativeDescendant(scopeDirectory, workingDirectory).Replace('\\', '/');
                if (relative.Contains('\\') || relative.StartsWith("/", StringComparison.Ordinal) ||
                    !string.Equals(relative, computedRelative, StringComparison.Ordinal))
                    throw Refuse("EditorConfig scope-relative working directory is not canonical.");
                Match(relative, pin.WorkingDirectoryRelativeToScope, "scope-relative working directory");

                long declaredLength = Integer(row, "bytes");
                if (declaredLength > MaximumConfigBytes || declaredLength > MaximumAggregateConfigBytes - aggregateBytes)
                    throw Refuse("External EditorConfig bytes exceed the per-file or aggregate bound.");
                string sha256 = Hash(row, "sha256");
                string base64 = TextAllowEmpty(row, "base64", checked((MaximumConfigBytes + 2) / 3 * 4));
                byte[] bytes;
                try { bytes = Convert.FromBase64String(base64); }
                catch (FormatException ex) { throw Refuse("External EditorConfig base64 is malformed.", ex); }
                if (bytes.Length != declaredLength || Convert.ToBase64String(bytes) != base64 || Sha(bytes) != sha256)
                    throw Refuse("External EditorConfig raw length, canonical base64 or SHA-256 differs.");
                if (declaredLength != pin.ByteLength)
                    throw Refuse("External EditorConfig length differs from its independent pin.");
                Match(sha256, pin.Sha256, "raw EditorConfig SHA-256");
                aggregateBytes += declaredLength;
                configs.Add(new(ordinal, path, scopeDirectory, relative, declaredLength, sha256,
                    ImmutableArray.CreateRange(bytes)));
            }

            StudioExternalEditorConfigCaptureV1 capture = new(
                workingDirectory, responseSha256, configs.MoveToImmutable(), captureSha256);
            return expected.ScopePlan is null
                ? capture
                : capture with { ScopePlan = PlanScopePreservingStage(capture, expected.ScopePlan) };
        }
        catch (InvalidDataException) { throw; }
        catch (JsonException ex) { throw Refuse("External EditorConfig capture JSON is malformed.", ex); }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or NotSupportedException)
        { throw Refuse("External EditorConfig capture contains an invalid path, pin or value.", ex); }
    }

    /// <summary>
    /// Validates independently pinned source/config inventories and produces their exact
    /// drive-relative destinations beneath a fresh Host-owned stage root. This method has no
    /// filesystem side effects and does not establish a semantics-preserving compiler run.
    /// </summary>
    public static StudioExternalEditorConfigScopePlanV1 PlanScopePreservingStage(
        StudioExternalEditorConfigCaptureV1 capture, StudioExternalEditorConfigScopePlanExpectedV1 expected)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(expected);
        string stagingRoot = AbsolutePath(expected.StagingRoot, "expected staging root");
        if (stagingRoot.Length <= 3 || stagingRoot.Length > 300 || !PathEquals(stagingRoot, expected.StagingRoot))
            throw Refuse("Expected Host staging root is noncanonical or too long.");
        ArgumentNullException.ThrowIfNull(expected.OrderedSources);
        ArgumentNullException.ThrowIfNull(expected.OrderedAnalyzerConfigs);
        if (expected.OrderedSources.Count is < 1 or > 512 ||
            expected.OrderedAnalyzerConfigs.Count is < 1 or > MaximumConfigCount ||
            expected.OrderedSources.Count + expected.OrderedAnalyzerConfigs.Count > 512)
            throw Refuse("Source or analyzer-config planning inventory is outside its count bound.");

        var allOrdinals = new HashSet<int>();
        var sourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var configPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stagedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sourceRows = ImmutableArray.CreateBuilder<StudioExternalEditorConfigStagePathV1>(expected.OrderedSources.Count);
        var configRows = ImmutableArray.CreateBuilder<StudioExternalEditorConfigStagePathV1>(expected.OrderedAnalyzerConfigs.Count);
        long sourceBytes = 0;
        long configBytes = 0;
        int previousSourceOrdinal = -1;
        foreach (StudioExternalEditorConfigScopeSourcePinV1 source in expected.OrderedSources)
        {
            if (source is null || source.InputOrdinal is < 0 or > MaximumInputOrdinal ||
                source.InputOrdinal <= previousSourceOrdinal || !allOrdinals.Add(source.InputOrdinal) ||
                source.ByteLength is < 0 or > 64L * 1024 * 1024 || !Digest(source.Sha256))
                throw Refuse("Expected source input pin is invalid or unordered.");
            previousSourceOrdinal = source.InputOrdinal;
            sourceBytes += source.ByteLength;
            if (sourceBytes > 256L * 1024 * 1024) throw Refuse("Expected source inputs exceed the aggregate byte bound.");
            string original = AbsoluteFilePath(source.Path, "expected source input path");
            if (!PathEquals(original, source.Path) || !sourcePaths.Add(original))
                throw Refuse("Expected source path is noncanonical or duplicated.");
            RejectStageOverlap(stagingRoot, original);
            string staged = MapDriveRelative(stagingRoot, original);
            if (!stagedPaths.Add(staged)) throw Refuse("Source staging path collides with another input.");
            sourceRows.Add(new(source.InputOrdinal, original, staged, source.ByteLength, source.Sha256));
        }

        var externalByOrdinal = capture.Configs.ToDictionary(config => config.InputOrdinal);
        int previousConfigOrdinal = -1;
        foreach (StudioExternalEditorConfigScopeConfigPinV1 config in expected.OrderedAnalyzerConfigs)
        {
            if (config is null || config.InputOrdinal is < 0 or > MaximumInputOrdinal ||
                config.InputOrdinal <= previousConfigOrdinal || !allOrdinals.Add(config.InputOrdinal) ||
                config.ByteLength is < 0 or > MaximumConfigBytes || !Digest(config.Sha256) || config.Bytes.IsDefault)
                throw Refuse("Expected analyzer-config input pin is invalid or unordered.");
            previousConfigOrdinal = config.InputOrdinal;
            configBytes += config.ByteLength;
            if (configBytes > MaximumAggregateConfigBytes)
                throw Refuse("Expected analyzer-config inputs exceed the aggregate byte bound.");
            string original = AbsoluteFilePath(config.Path, "expected analyzer-config path");
            if (!PathEquals(original, config.Path) || !configPaths.Add(original) ||
                !FileName(original).Equals(".editorconfig", StringComparison.OrdinalIgnoreCase) ||
                config.Bytes.Length != config.ByteLength || Sha(config.Bytes.AsSpan()) != config.Sha256)
                throw Refuse("Expected analyzer-config path, bytes or digest is invalid.");
            RejectStageOverlap(stagingRoot, original);

            StudioExternalEditorConfigV1? capturedExternal = capture.Configs.FirstOrDefault(row =>
                row.InputOrdinal == config.InputOrdinal);
            bool isExternal = !IsWithin(capture.WorkingDirectory, original);
            if (isExternal)
            {
                if (capturedExternal is null || !PathEquals(capturedExternal.Path, original) ||
                    capturedExternal.ByteLength != config.ByteLength || capturedExternal.Sha256 != config.Sha256 ||
                    !capturedExternal.Bytes.AsSpan().SequenceEqual(config.Bytes.AsSpan()))
                    throw Refuse("External analyzer-config pin does not join the capture-only sidecar.");
            }
            else if (capturedExternal is not null)
                throw Refuse("Capture sidecar marks a working-directory config as external.");

            string originalScope = ParentDirectory(original);
            string staged = MapDriveRelative(stagingRoot, original);
            string stagedScope = MapDriveRelative(stagingRoot, originalScope);
            if (!stagedPaths.Add(staged)) throw Refuse("Analyzer-config staging path collides with another input.");
            configRows.Add(new(config.InputOrdinal, original, staged, config.ByteLength, config.Sha256,
                originalScope, stagedScope));
        }

        if (capture.Configs.Length != expected.OrderedAnalyzerConfigs.Count(config =>
                !IsWithin(capture.WorkingDirectory, config.Path)))
            throw Refuse("Capture-only external config rows do not exactly cover the analyzer-config inventory.");
        foreach (StudioExternalEditorConfigScopeConfigPinV1 config in expected.OrderedAnalyzerConfigs)
        {
            foreach (StudioExternalEditorConfigScopeSourcePinV1 source in expected.OrderedSources)
            {
                if (!string.Equals(source.Path[..2], config.Path[..2], StringComparison.OrdinalIgnoreCase))
                    throw Refuse("Source and analyzer-config volumes differ; their scope relation cannot be proven by this plan.");
            }
        }

        return new(stagingRoot, sourceRows.MoveToImmutable(), configRows.MoveToImmutable());
    }

    /// <summary>
    /// Prepares ordered immutable bytes for the previously planned paths. The Host supplies
    /// source bytes independently of the capture and keeps ownership of filesystem staging.
    /// </summary>
    public static StudioExternalEditorConfigScopeMaterialV1 PrepareScopeMaterial(
        StudioExternalEditorConfigCaptureV1 capture,
        StudioExternalEditorConfigScopePlanExpectedV1 expected,
        IReadOnlyList<StudioExternalEditorConfigScopeSourceBytesV1> orderedSourceBytes)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(orderedSourceBytes);
        StudioExternalEditorConfigScopePlanV1 prior = capture.ScopePlan
            ?? throw Refuse("A validated scope plan is required before preparing material.");
        ArgumentNullException.ThrowIfNull(expected.OrderedSources);
        ArgumentNullException.ThrowIfNull(expected.OrderedAnalyzerConfigs);
        if (expected.OrderedSources.Count is < 1 or > 512 ||
            expected.OrderedAnalyzerConfigs.Count is < 1 or > MaximumConfigCount ||
            orderedSourceBytes.Count != expected.OrderedSources.Count)
            throw Refuse("Material inventories are outside the scope plan bounds.");
        // Freeze the caller's lists before validation and use only these copies afterwards.
        var sourcePins = new StudioExternalEditorConfigScopeSourcePinV1[expected.OrderedSources.Count];
        var configPins = new StudioExternalEditorConfigScopeConfigPinV1[expected.OrderedAnalyzerConfigs.Count];
        var sourceInputs = new StudioExternalEditorConfigScopeSourceBytesV1[sourcePins.Length];
        for (int i = 0; i < sourcePins.Length; i++)
        {
            sourcePins[i] = expected.OrderedSources[i];
            sourceInputs[i] = orderedSourceBytes[i];
        }
        for (int i = 0; i < configPins.Length; i++) configPins[i] = expected.OrderedAnalyzerConfigs[i];
        var frozenExpected = expected with { OrderedSources = sourcePins, OrderedAnalyzerConfigs = configPins };
        StudioExternalEditorConfigScopePlanV1 plan = PlanScopePreservingStage(capture, frozenExpected);
        if (!PathEquals(prior.StagingRoot, plan.StagingRoot) ||
            !prior.Sources.SequenceEqual(plan.Sources) ||
            !prior.AnalyzerConfigs.SequenceEqual(plan.AnalyzerConfigs))
            throw Refuse("The existing scope plan differs from the independently pinned plan.");
        var sources = ImmutableArray.CreateBuilder<StudioExternalEditorConfigScopeMaterialRowV1>(plan.Sources.Length);
        for (int i = 0; i < plan.Sources.Length; i++)
        {
            StudioExternalEditorConfigStagePathV1 path = plan.Sources[i];
            StudioExternalEditorConfigScopeSourceBytesV1 source = sourceInputs[i];
            if (source is null || source.InputOrdinal != path.InputOrdinal ||
                !PathEquals(AbsolutePath(source.Path, "source byte path"), path.OriginalPath) ||
                source.Bytes.IsDefault || source.Bytes.Length != path.ByteLength || Sha(source.Bytes.AsSpan()) != path.Sha256)
                throw Refuse("Source bytes differ from the ordered scope plan pin.");
            sources.Add(new(path, source.Bytes));
        }

        var configs = ImmutableArray.CreateBuilder<StudioExternalEditorConfigScopeMaterialRowV1>(plan.AnalyzerConfigs.Length);
        for (int i = 0; i < plan.AnalyzerConfigs.Length; i++)
            configs.Add(new(plan.AnalyzerConfigs[i], configPins[i].Bytes));
        return new(plan, sources.MoveToImmutable(), configs.MoveToImmutable());
    }

    private static void ValidateExpected(StudioExternalEditorConfigCaptureExpectedV1 expected)
    {
        if (!Digest(expected.ResponseSha256)) throw Refuse("Expected response SHA-256 is invalid.");
        string workingDirectory = AbsolutePath(expected.WorkingDirectory, "expected working directory");
        if (!PathEquals(workingDirectory, expected.WorkingDirectory))
            throw Refuse("Expected working directory is not canonical.");
        ArgumentNullException.ThrowIfNull(expected.OrderedConfigs);
        if (expected.OrderedConfigs.Count is < 1 or > MaximumConfigCount)
            throw Refuse("Expected external EditorConfig inventory is outside its count bound.");

        int previous = -1;
        long total = 0;
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (StudioExternalEditorConfigExpectedV1 pin in expected.OrderedConfigs)
        {
            if (pin is null || pin.InputOrdinal is < 0 or > MaximumInputOrdinal || pin.InputOrdinal <= previous ||
                pin.ByteLength is < 0 or > MaximumConfigBytes || !Digest(pin.Sha256))
                throw Refuse("Expected external EditorConfig tuple is invalid or unordered.");
            previous = pin.InputOrdinal;
            total += pin.ByteLength;
            if (total > MaximumAggregateConfigBytes)
                throw Refuse("Expected external EditorConfig aggregate exceeds its byte bound.");

            string path = AbsolutePath(pin.Path, "expected EditorConfig path");
            string scope = AbsolutePath(pin.ScopeDirectory, "expected scope directory");
            if (!PathEquals(path, pin.Path) || !PathEquals(scope, pin.ScopeDirectory) || !paths.Add(path) ||
                !FileName(path).Equals(".editorconfig", StringComparison.OrdinalIgnoreCase) ||
                !PathEquals(ParentDirectory(path), scope))
                throw Refuse("Expected external EditorConfig path or scope is not canonical.");
            if (IsWithin(workingDirectory, path) || !IsWithinOrEqual(scope, workingDirectory))
                throw Refuse("Expected EditorConfig does not have ancestor scope over the working directory.");
            string relative = RelativeDescendant(scope, workingDirectory).Replace('\\', '/');
            if (pin.WorkingDirectoryRelativeToScope != relative)
                throw Refuse("Expected scope-relative working directory is inconsistent.");
        }
    }

    private static void Exact(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object || element.EnumerateObject().Count() != names.Length ||
            element.EnumerateObject().Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() != names.Length ||
            names.Any(name => !element.TryGetProperty(name, out _)))
            throw Refuse("External EditorConfig object has missing, duplicate or unknown fields.");
    }

    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value)
        ? value : throw Refuse("Missing external EditorConfig property " + name + ".");

    private static string Text(JsonElement parent, string name, int maximumLength)
    {
        JsonElement value = Get(parent, name);
        if (value.ValueKind != JsonValueKind.String) throw Refuse("Invalid external EditorConfig text property " + name + ".");
        string? text = value.GetString();
        if (text is null || text.Length is < 1 || text.Length > maximumLength || text.Any(char.IsControl))
            throw Refuse("External EditorConfig text property is empty or outside its bound: " + name + ".");
        return text;
    }

    private static string TextAllowEmpty(JsonElement parent, string name, int maximumLength)
    {
        JsonElement value = Get(parent, name);
        if (value.ValueKind != JsonValueKind.String) throw Refuse("Invalid external EditorConfig text property " + name + ".");
        string? text = value.GetString();
        if (text is null || text.Length > maximumLength || text.Any(char.IsControl))
            throw Refuse("External EditorConfig text property is outside its bound: " + name + ".");
        return text;
    }

    private static long Integer(JsonElement parent, string name) =>
        Get(parent, name).TryGetInt64(out long value) && value >= 0
            ? value : throw Refuse("Invalid non-negative integer property " + name + ".");

    private static string Hash(JsonElement parent, string name)
    {
        string value = Text(parent, name, 64);
        if (!Digest(value)) throw Refuse("Invalid SHA-256 property " + name + ".");
        return value;
    }

    internal static string AbsolutePath(string value, string label)
    {
        if (value.Length is < 3 or > MaximumPathLength || !char.IsAsciiLetter(value[0]) || value[1] != ':' ||
            value[2] != '\\' || value.Contains('/') || value.IndexOfAny([';', ',', '*', '?', '\0']) >= 0 ||
            value.Any(char.IsControl) || value.AsSpan(2).Contains(':'))
            throw Refuse("Invalid absolute " + label + ".");
        string[] components = value[3..].Split('\\');
        bool root = components.Length == 1 && components[0].Length == 0;
        if (!root && components.Any(component => component.Length == 0 || component is "." or ".." ||
                component.EndsWith('.') || component.EndsWith(' ') ||
                component.IndexOfAny(['<', '>', '"', '|']) >= 0 || IsDeviceComponent(component)))
            throw Refuse("Noncanonical absolute " + label + ".");
        return value;
    }

    internal static string AbsoluteFilePath(string value, string label)
    {
        string path = AbsolutePath(value, label);
        if (path.Length == 3) throw Refuse("A drive root cannot be a file: " + label + ".");
        return path;
    }

    private static bool IsDeviceComponent(string component)
    {
        string stem = component.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or "CLOCK$" ||
            stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                stem[3] is >= '0' and <= '9' or '¹' or '²' or '³';
    }

    private static bool IsWithin(string root, string path)
    {
        string prefix = root.EndsWith('\\') ? root : root + "\\";
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWithinOrEqual(string root, string path) =>
        PathEquals(root, path) || IsWithin(root, path);

    private static bool PathEquals(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string ParentDirectory(string path)
    {
        int separator = path.LastIndexOf('\\');
        if (separator < 2) throw Refuse("Windows input path has no parent directory.");
        return separator == 2 ? path[..3] : path[..separator];
    }

    private static string FileName(string path) => path[(path.LastIndexOf('\\') + 1)..];

    private static string RelativeDescendant(string ancestor, string descendant)
    {
        if (PathEquals(ancestor, descendant)) return ".";
        string prefix = ancestor.EndsWith('\\') ? ancestor : ancestor + "\\";
        if (!descendant.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw Refuse("Working directory is not beneath the pinned EditorConfig scope.");
        return descendant[prefix.Length..];
    }

    internal static string MapDriveRelative(string stagingRoot, string originalPath)
    {
        string suffix = originalPath[3..];
        string separator = stagingRoot.EndsWith('\\') ? string.Empty : "\\";
        string mapped = stagingRoot + separator + char.ToUpperInvariant(originalPath[0]) + "\\" + suffix;
        if (mapped.Length > MaximumPathLength)
            throw Refuse("Mapped source/config path exceeds the staging path bound.");
        return mapped;
    }

    internal static void RejectStageOverlap(string stagingRoot, string originalPath)
    {
        string originalDirectory = ParentDirectory(originalPath);
        if (IsWithinOrEqual(stagingRoot, originalPath) || IsWithinOrEqual(originalDirectory, stagingRoot))
            throw Refuse("Host staging root overlaps an original source/config tree.");
    }

    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Match(string actual, string expected, string label)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw Refuse("Pinned external EditorConfig " + label + " differs.");
    }

    private static void MatchPath(string actual, string expected, string label)
    {
        string canonicalExpected = AbsolutePath(expected, "expected " + label);
        if (!PathEquals(actual, canonicalExpected))
            throw Refuse("Pinned external EditorConfig " + label + " differs.");
    }

    private static InvalidDataException Refuse(string message) => new(message);
    private static InvalidDataException Refuse(string message, Exception inner) => new(message, inner);
}
