using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CircuitWeave.Studio.Integration;

/// <summary>One observed raw compiler input in the csc-input-projection/v1 envelope.</summary>
public sealed record StudioCscInputProjectionInputV1(
    int Ordinal, int ArgumentIndex, string Kind, string OriginalPath,
    long ByteLength, string Sha256, ImmutableArray<byte> RawBytes);

/// <summary>One observed tool identity in the csc-input-projection/v1 envelope.</summary>
public sealed record StudioCscInputProjectionToolPinV1(string Path, long ByteLength, string Sha256);

/// <summary>
/// Immutable in-process representation of the proposed HB envelope. It is not a JSON wire
/// contract and does not provide compiler authority or deployment approval.
/// </summary>
public sealed record StudioCscInputProjectionRequestV1(
    string Schema,
    Guid InvocationId,
    Guid AttemptId,
    string RequestSha256,
    DateTimeOffset DeadlineUtc,
    string WorkingDirectory,
    ImmutableArray<byte> ResponseBytes,
    string ResponseSha256,
    ImmutableArray<byte> SidecarBytes,
    string? SidecarSha256,
    ImmutableArray<StudioCscInputProjectionInputV1> Inputs,
    StudioCscInputProjectionToolPinV1 Dotnet,
    StudioCscInputProjectionToolPinV1 Compiler,
    ImmutableArray<StudioCscInputProjectionToolPinV1> RuntimeFiles);

/// <summary>One independently supplied input expectation; never derived from Request.</summary>
public sealed record StudioCscInputProjectionInputExpectedV1(
    int Ordinal, int ArgumentIndex, string Kind, string OriginalPath,
    long ByteLength, string Sha256);

/// <summary>
/// Caller-owned expected context. The caller must pin every identity and scope value
/// independently of the producer request, including the trusted StagingRoot in EditorConfigCapture.ScopePlan.
/// </summary>
public sealed record StudioCscInputProjectionExpectedContextV1(
    Guid InvocationId,
    Guid AttemptId,
    string RequestSha256,
    DateTimeOffset DeadlineUtc,
    string WorkingDirectory,
    string ResponseSha256,
    string? SidecarSha256,
    ImmutableArray<StudioCscInputProjectionInputExpectedV1> OrderedInputs,
    StudioCscInputProjectionToolPinV1 Dotnet,
    StudioCscInputProjectionToolPinV1 Compiler,
    ImmutableArray<StudioCscInputProjectionToolPinV1> RuntimeFiles,
    StudioExternalEditorConfigCaptureExpectedV1 EditorConfigCapture);

/// <summary>Exact input-to-stage mapping established by the existing raw closure materializer.</summary>
public sealed record StudioCscInputProjectionJoinV1(
    int Ordinal,
    int ArgumentIndex,
    string Kind,
    string OriginalPath,
    string OriginalSha256,
    string StagedPath,
    long StagedLength,
    string StagedSha256);

/// <summary>
/// Owns the stage lease for one independently verified request. Disposal releases handles;
/// the Host retains this object until its child Job drains and owns cleanup or quarantine.
/// </summary>
public sealed class StudioCscInputProjectionPlanV1 : IDisposable
{
    private readonly StudioExternalEditorConfigRawClosurePlanV1 _stageLease;
    public Guid InvocationId { get; }
    public Guid AttemptId { get; }
    public DateTimeOffset DeadlineUtc { get; }
    public string WorkingDirectory => _stageLease.WorkingDirectory;
    public ImmutableArray<string> Arguments => _stageLease.PlannedArguments;
    public ImmutableArray<StudioCscInputProjectionJoinV1> Joins { get; }
    public int RequiredDirectoryHandles => _stageLease.RequiredDirectoryHandles;
    public bool CanAuthorizeCompilerExecution => false;

    internal StudioCscInputProjectionPlanV1(StudioExternalEditorConfigRawClosurePlanV1 stageLease,
        Guid invocationId, Guid attemptId, DateTimeOffset deadlineUtc,
        ImmutableArray<StudioCscInputProjectionJoinV1> joins) =>
        (_stageLease, InvocationId, AttemptId, DeadlineUtc, Joins) =
            (stageLease, invocationId, attemptId, deadlineUtc, joins);

    public void Dispose() => _stageLease.Dispose();
}

/// <summary>
/// Strict reader for the logical in-process csc-input-projection/v1 envelope. It requires a
/// separately supplied ExpectedContext, validates every producer row and pin, then delegates
/// to the existing external-EditorConfig sidecar reader and indexed raw-closure planner.
/// </summary>
public static class ExternalEditorConfigCscInputProjectionV1Reader
{
    public const string Schema = "csc-input-projection/v1";
    private const int ExistingResponseByteBound = 2 * 1024 * 1024;
    private const int HashChunkBytes = 64 * 1024;

    public static StudioCscInputProjectionPlanV1 ReadAndStage(
        StudioCscInputProjectionRequestV1 request,
        StudioCscInputProjectionExpectedContextV1? expected,
        CancellationToken token = default)
    {
        if (request is null) throw Refuse("csc-input-projection/v1 request is missing.");
        if (expected is null) throw Refuse("Independent csc-input-projection ExpectedContext is required.");
        expected = FreezeExpectedContext(expected, token);
        PreflightBounds(request, expected, token);
        token.ThrowIfCancellationRequested();
        ValidateContext(request, expected, token);

        if (request.SidecarBytes.IsDefaultOrEmpty || request.SidecarSha256 is null)
            throw Refuse("External EditorConfig sidecar is absent; this reader requires a pinned sidecar.");
        if (expected.SidecarSha256 is null || !Digest(expected.SidecarSha256) ||
            !EqualSha(request.SidecarSha256, expected.SidecarSha256))
            throw Refuse("Sidecar SHA differs from the independent expected pin.");

        StudioExternalEditorConfigCaptureV1 capture = ExternalEditorConfigCaptureV1Reader.Read(
            CopyWithCancellation(request.SidecarBytes, token), expected.EditorConfigCapture);
        if (!EqualSha(capture.CaptureBytesSha256, expected.SidecarSha256))
            throw Refuse("Sidecar bytes differ from the independent expected pin.");

        var rawInputs = ImmutableArray.CreateBuilder<StudioExternalEditorConfigRawInputV1>(request.Inputs.Length);
        for (int i = 0; i < request.Inputs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            StudioCscInputProjectionInputV1 row = request.Inputs[i];
            StudioCscInputProjectionInputExpectedV1 pin = expected.OrderedInputs[i];
            if (row.Ordinal != i || row.Ordinal != pin.Ordinal || row.ArgumentIndex != pin.ArgumentIndex ||
                row.Kind != pin.Kind || !PathEquals(row.OriginalPath, pin.OriginalPath) ||
                row.ByteLength != pin.ByteLength || !EqualSha(row.Sha256, pin.Sha256) ||
                row.RawBytes.IsDefault || row.RawBytes.Length != row.ByteLength ||
                !EqualSha(Sha(row.RawBytes.AsSpan(), token), pin.Sha256))
                throw Refuse("Raw input row differs from its independent ordered pin.");

            rawInputs.Add(new StudioExternalEditorConfigRawInputV1(row.Ordinal, row.Kind,
                row.OriginalPath, row.ByteLength, row.Sha256, row.RawBytes)
            {
                ArgumentIndex = row.ArgumentIndex
            });
        }

        StudioExternalEditorConfigScopePlanExpectedV1 scopePlan =
            expected.EditorConfigCapture.ScopePlan ??
            throw Refuse("Independent ExpectedContext has no Host-owned scope plan and StagingRoot.");
        StudioExternalEditorConfigRawClosurePlanV1? stage = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (expected.DeadlineUtc <= DateTimeOffset.UtcNow)
                throw Refuse("Expected Host deadline expired before staging.");
            stage = ExternalEditorConfigRawClosureV1.StageAndPlanIndexedV1(capture, scopePlan,
                CopyWithCancellation(request.ResponseBytes, token), expected.ResponseSha256,
                rawInputs.MoveToImmutable(), token);
            if (expected.DeadlineUtc <= DateTimeOffset.UtcNow)
                throw Refuse("Expected Host deadline expired during staging.");

            var joins = ImmutableArray.CreateBuilder<StudioCscInputProjectionJoinV1>(stage.OrderedRawInputs.Length);
            for (int i = 0; i < stage.OrderedRawInputs.Length; i++)
            {
                StudioExternalEditorConfigRawInputV1 row = stage.OrderedRawInputs[i];
                joins.Add(new(row.InputOrdinal, row.ArgumentIndex ??
                        throw Refuse("Indexed stage lost its response token position."),
                    row.Kind, row.Path, row.Sha256,
                    ExternalEditorConfigCaptureV1Reader.MapDriveRelative(scopePlan.StagingRoot, row.Path),
                    row.ByteLength, row.Sha256));
            }
            var result = new StudioCscInputProjectionPlanV1(stage, request.InvocationId,
                request.AttemptId, request.DeadlineUtc, joins.MoveToImmutable());
            stage = null;
            return result;
        }
        finally
        {
            stage?.Dispose();
        }
    }

    private static void PreflightBounds(StudioCscInputProjectionRequestV1 request,
        StudioCscInputProjectionExpectedContextV1 expected, CancellationToken token)
    {
        if (request.ResponseBytes.IsDefault || request.ResponseBytes.Length is < 1 or > ExistingResponseByteBound)
            throw Refuse("Response bytes exceed the existing 2 MiB bound.");
        if (request.SidecarBytes.IsDefault || request.SidecarBytes.Length > ExternalEditorConfigCaptureV1Reader.MaximumDocumentBytes)
            throw Refuse("Sidecar bytes exceed the existing 8 MiB document bound.");
        if (request.Inputs.IsDefaultOrEmpty || request.Inputs.Length > ExternalEditorConfigRawClosureV1.MaximumInputs ||
            expected.OrderedInputs.IsDefault || request.Inputs.Length != expected.OrderedInputs.Length)
            throw Refuse("Input row count exceeds the existing 512-row bound or differs from ExpectedContext.");
        if (request.RuntimeFiles.IsDefault || expected.RuntimeFiles.IsDefault || request.RuntimeFiles.Length > 4096 ||
            request.RuntimeFiles.Length != expected.RuntimeFiles.Length)
            throw Refuse("Runtime file count exceeds the existing 4096-row bound or differs from ExpectedContext.");
        StudioExternalEditorConfigCaptureExpectedV1 editorConfig = expected.EditorConfigCapture ??
            throw Refuse("Independent EditorConfig ExpectedContext is missing.");
        if (string.IsNullOrWhiteSpace(request.WorkingDirectory) || string.IsNullOrWhiteSpace(expected.WorkingDirectory) ||
            !Digest(expected.RequestSha256) || !Digest(expected.ResponseSha256) ||
            string.IsNullOrWhiteSpace(editorConfig.WorkingDirectory) || !Digest(editorConfig.ResponseSha256) ||
            editorConfig.OrderedConfigs is null || editorConfig.OrderedConfigs.Count is < 1 or >
            ExternalEditorConfigCaptureV1Reader.MaximumConfigCount || editorConfig.ScopePlan is null)
            throw Refuse("Independent EditorConfig scope pins are missing or exceed existing bounds.");

        long aggregateBytes = 0;
        for (int i = 0; i < request.Inputs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            StudioCscInputProjectionInputV1 row = request.Inputs[i];
            if (row is null || row.RawBytes.IsDefault || row.ByteLength < 0 ||
                row.ByteLength > ExternalEditorConfigRawClosureV1.MaximumFileBytes ||
                row.RawBytes.Length != row.ByteLength ||
                row.ByteLength > ExternalEditorConfigRawClosureV1.MaximumAggregateBytes - aggregateBytes)
                throw Refuse("Raw input row exceeds existing per-file or aggregate byte bounds.");
            aggregateBytes += row.ByteLength;
        }
    }

    private static StudioCscInputProjectionExpectedContextV1 FreezeExpectedContext(
        StudioCscInputProjectionExpectedContextV1 expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        StudioExternalEditorConfigCaptureExpectedV1 editorConfig = expected.EditorConfigCapture ??
            throw Refuse("Independent EditorConfig ExpectedContext is missing.");
        StudioExternalEditorConfigScopePlanExpectedV1 scopePlan = editorConfig.ScopePlan ??
            throw Refuse("Independent ExpectedContext has no Host-owned scope plan and StagingRoot.");

        ImmutableArray<StudioCscInputProjectionInputExpectedV1> inputs = FreezeImmutable(expected.OrderedInputs,
            1, ExternalEditorConfigRawClosureV1.MaximumInputs, static row => row with { }, token,
            "ExpectedContext input pins");
        ImmutableArray<StudioCscInputProjectionToolPinV1> runtimeFiles = FreezeImmutable(expected.RuntimeFiles,
            0, 4096, static pin => pin with { }, token, "ExpectedContext runtime pins");
        ImmutableArray<StudioExternalEditorConfigExpectedV1> configs = FreezeUntrustedList(
            editorConfig.OrderedConfigs, 1, ExternalEditorConfigCaptureV1Reader.MaximumConfigCount,
            static pin => pin with { }, token, "ExpectedContext EditorConfig rows");
        ImmutableArray<StudioExternalEditorConfigScopeSourcePinV1> sources = FreezeUntrustedList(
            scopePlan.OrderedSources, 1, ExternalEditorConfigRawClosureV1.MaximumInputs,
            static pin => pin with { }, token, "ExpectedContext scope source rows");
        ImmutableArray<StudioExternalEditorConfigScopeConfigPinV1> analyzerConfigs =
            FreezeScopeConfigPins(scopePlan.OrderedAnalyzerConfigs, token);
        if (sources.Length + analyzerConfigs.Length > ExternalEditorConfigRawClosureV1.MaximumInputs)
            throw Refuse("ExpectedContext scope rows exceed the existing 512-row bound.");

        var frozenScopePlan = scopePlan with
        {
            OrderedSources = sources,
            OrderedAnalyzerConfigs = analyzerConfigs
        };
        var frozenEditorConfig = editorConfig with
        {
            OrderedConfigs = configs,
            ScopePlan = frozenScopePlan
        };
        return expected with
        {
            OrderedInputs = inputs,
            Dotnet = FreezeTool(expected.Dotnet, "expected dotnet"),
            Compiler = FreezeTool(expected.Compiler, "expected compiler"),
            RuntimeFiles = runtimeFiles,
            EditorConfigCapture = frozenEditorConfig
        };
    }

    private static ImmutableArray<T> FreezeImmutable<T>(ImmutableArray<T> source, int minimum, int maximum,
        Func<T, T> clone, CancellationToken token, string label) where T : class
    {
        if (source.IsDefault || source.Length < minimum || source.Length > maximum)
            throw Refuse(label + " is default or outside existing bounds.");
        var frozen = ImmutableArray.CreateBuilder<T>(source.Length);
        for (int i = 0; i < source.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            T? row = source[i];
            if (row is null) throw Refuse(label + " contains a null row.");
            frozen.Add(clone(row));
        }
        return frozen.MoveToImmutable();
    }

    private static ImmutableArray<T> FreezeUntrustedList<T>(IReadOnlyList<T>? source, int minimum, int maximum,
        Func<T, T> clone, CancellationToken token, string label) where T : class
    {
        if (source is null) throw Refuse(label + " is missing.");
        int count;
        try { count = source.Count; }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            throw Refuse(label + " changed while its count was read.");
        }
        if (count < minimum || count > maximum)
            throw Refuse(label + " is outside existing bounds.");

        var frozen = new T[count];
        try
        {
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                T? row = source[i];
                if (row is null) throw Refuse(label + " contains a null row.");
                frozen[i] = clone(row);
            }
            if (source.Count != count)
                throw Refuse(label + " changed row count during snapshot.");
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                T? row = source[i];
                if (row is null || !EqualityComparer<T>.Default.Equals(row, frozen[i]))
                    throw Refuse(label + " changed while its snapshot was copied.");
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            throw Refuse(label + " changed while its snapshot was copied.");
        }
        return ImmutableArray.CreateRange(frozen);
    }

    private static ImmutableArray<StudioExternalEditorConfigScopeConfigPinV1> FreezeScopeConfigPins(
        IReadOnlyList<StudioExternalEditorConfigScopeConfigPinV1>? source, CancellationToken token)
    {
        int count = ReadCount(source, 1, ExternalEditorConfigCaptureV1Reader.MaximumConfigCount,
            "ExpectedContext scope config rows");
        var observed = new StudioExternalEditorConfigScopeConfigPinV1[count];
        long aggregateBytes = 0;

        // Check every row's length and the aggregate before hashing or allocating byte copies.
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            StudioExternalEditorConfigScopeConfigPinV1 row = ReadAt(source!, i,
                "ExpectedContext scope config rows");
            if (row.ByteLength is < 0 or > ExternalEditorConfigCaptureV1Reader.MaximumConfigBytes ||
                row.Bytes.IsDefault || row.Bytes.Length != row.ByteLength ||
                row.ByteLength > ExternalEditorConfigCaptureV1Reader.MaximumAggregateConfigBytes - aggregateBytes)
                throw Refuse("Expected scope config bytes exceed existing per-file or aggregate bounds.");
            aggregateBytes += row.ByteLength;
            observed[i] = row;
        }
        if (ReadCount(source, count, count, "ExpectedContext scope config rows") != count)
            throw Refuse("Expected scope config row count changed during snapshot.");

        var frozen = new StudioExternalEditorConfigScopeConfigPinV1[count];
        aggregateBytes = 0;
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            StudioExternalEditorConfigScopeConfigPinV1 row = ReadAt(source!, i,
                "ExpectedContext scope config rows");
            if (!SameScopeConfigFields(row, observed[i]) || row.ByteLength < 0 ||
                row.ByteLength > ExternalEditorConfigCaptureV1Reader.MaximumConfigBytes ||
                row.Bytes.IsDefault || row.Bytes.Length != row.ByteLength ||
                row.ByteLength > ExternalEditorConfigCaptureV1Reader.MaximumAggregateConfigBytes - aggregateBytes)
                throw Refuse("Expected scope config row changed or exceeds existing byte bounds.");
            aggregateBytes += row.ByteLength;
            if (!Digest(row.Sha256) ||
                !EqualSha(Sha(row.Bytes.AsSpan(), token), row.Sha256))
                throw Refuse("Expected scope config bytes differ from their independently pinned SHA.");
            ImmutableArray<byte> bytes = ImmutableArray.CreateRange(row.Bytes);
            if (!EqualSha(Sha(bytes.AsSpan(), token), row.Sha256))
                throw Refuse("Copied scope config bytes differ from their independently pinned SHA.");
            frozen[i] = row with { Bytes = bytes };
        }

        if (ReadCount(source, count, count, "ExpectedContext scope config rows") != count)
            throw Refuse("Expected scope config row count changed during snapshot.");
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            StudioExternalEditorConfigScopeConfigPinV1 row = ReadAt(source!, i,
                "ExpectedContext scope config rows");
            if (!SameScopeConfigFields(row, frozen[i]) || row.Bytes.IsDefault ||
                !row.Bytes.AsSpan().SequenceEqual(frozen[i].Bytes.AsSpan()))
                throw Refuse("Expected scope config row changed while its bytes were copied.");
        }
        return ImmutableArray.CreateRange(frozen);
    }

    private static int ReadCount<T>(IReadOnlyList<T>? source, int minimum, int maximum, string label)
    {
        if (source is null) throw Refuse(label + " is missing.");
        int count;
        try { count = source.Count; }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            throw Refuse(label + " changed while its count was read.");
        }
        if (count < minimum || count > maximum) throw Refuse(label + " is outside existing bounds.");
        return count;
    }

    private static T ReadAt<T>(IReadOnlyList<T> source, int index, string label) where T : class
    {
        try
        {
            T? row = source[index];
            return row ?? throw Refuse(label + " contains a null row.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            throw Refuse(label + " changed while its snapshot was copied.");
        }
    }

    private static bool SameScopeConfigFields(StudioExternalEditorConfigScopeConfigPinV1 left,
        StudioExternalEditorConfigScopeConfigPinV1 right) =>
        left.InputOrdinal == right.InputOrdinal && left.Path == right.Path &&
        left.ByteLength == right.ByteLength && left.Sha256 == right.Sha256;

    private static StudioCscInputProjectionToolPinV1 FreezeTool(
        StudioCscInputProjectionToolPinV1? pin, string label) =>
        pin is null ? throw Refuse(label + " is missing.") : pin with { };

    private static void ValidateContext(StudioCscInputProjectionRequestV1 request,
        StudioCscInputProjectionExpectedContextV1 expected, CancellationToken token)
    {
        if (request.Schema != Schema || request.InvocationId == Guid.Empty || request.AttemptId == Guid.Empty ||
            request.InvocationId != expected.InvocationId || request.AttemptId != expected.AttemptId ||
            !Digest(request.RequestSha256) || !EqualSha(request.RequestSha256, expected.RequestSha256) ||
            request.DeadlineUtc.Offset != TimeSpan.Zero || expected.DeadlineUtc.Offset != TimeSpan.Zero ||
            request.DeadlineUtc != expected.DeadlineUtc || expected.DeadlineUtc <= DateTimeOffset.UtcNow)
            throw Refuse("Request correlation or deadline differs from its independent ExpectedContext.");

        string workingDirectory = ExternalEditorConfigCaptureV1Reader.AbsolutePath(
            request.WorkingDirectory, "request working directory");
        string expectedWorkingDirectory = ExternalEditorConfigCaptureV1Reader.AbsolutePath(
            expected.WorkingDirectory, "expected working directory");
        if (!workingDirectory.Equals(expectedWorkingDirectory, StringComparison.OrdinalIgnoreCase))
            throw Refuse("Request working directory differs from its independent ExpectedContext.");

        if (request.ResponseBytes.IsEmpty ||
            !Digest(request.ResponseSha256) || !EqualSha(Sha(request.ResponseBytes.AsSpan(), token), request.ResponseSha256) ||
            !EqualSha(request.ResponseSha256, expected.ResponseSha256))
            throw Refuse("Response bytes or SHA differ from the independent expected pin.");

        StudioExternalEditorConfigCaptureExpectedV1 editorConfig = expected.EditorConfigCapture ??
            throw Refuse("Independent EditorConfig ExpectedContext is missing.");
        if (!EqualSha(editorConfig.ResponseSha256, expected.ResponseSha256) ||
            !PathEquals(editorConfig.WorkingDirectory, expected.WorkingDirectory) ||
            editorConfig.ScopePlan is null)
            throw Refuse("Independent EditorConfig context does not bind response, working directory and scope plan.");

        if (request.Inputs.IsDefaultOrEmpty || expected.OrderedInputs.IsDefault ||
            request.Inputs.Length > ExternalEditorConfigRawClosureV1.MaximumInputs ||
            request.Inputs.Length != expected.OrderedInputs.Length)
            throw Refuse("Complete ordered input inventory is missing or differs from ExpectedContext.");
        int previousArgumentIndex = -1;
        for (int i = 0; i < request.Inputs.Length; i++)
        {
            StudioCscInputProjectionInputV1 row = request.Inputs[i];
            StudioCscInputProjectionInputExpectedV1 pin = expected.OrderedInputs[i];
            if (row is null || pin is null || string.IsNullOrWhiteSpace(row.Kind) ||
                string.IsNullOrWhiteSpace(pin.Kind) || string.IsNullOrWhiteSpace(row.OriginalPath) ||
                string.IsNullOrWhiteSpace(pin.OriginalPath) || row.Ordinal != i || row.Ordinal != pin.Ordinal || row.ArgumentIndex < 0 ||
                row.ArgumentIndex <= previousArgumentIndex || row.ArgumentIndex != pin.ArgumentIndex)
                throw Refuse("Input ordinals or response token indices are missing, repeated or reordered.");
            previousArgumentIndex = row.ArgumentIndex;
        }

        ValidateTool(request.Dotnet, expected.Dotnet, "dotnet");
        ValidateTool(request.Compiler, expected.Compiler, "compiler");
        if (request.RuntimeFiles.IsDefault || expected.RuntimeFiles.IsDefault ||
            request.RuntimeFiles.Length != expected.RuntimeFiles.Length)
            throw Refuse("Ordered runtime tool pins differ from independent ExpectedContext.");
        for (int i = 0; i < request.RuntimeFiles.Length; i++)
            ValidateTool(request.RuntimeFiles[i], expected.RuntimeFiles[i], "runtime file");

        bool requestSidecarAbsent = request.SidecarBytes.IsDefaultOrEmpty && request.SidecarSha256 is null;
        if (request.SidecarBytes.IsDefault || request.SidecarBytes.IsEmpty != (request.SidecarSha256 is null) ||
            !requestSidecarAbsent && !Digest(request.SidecarSha256) ||
            !string.Equals(request.SidecarSha256, expected.SidecarSha256, StringComparison.Ordinal))
            throw Refuse("Sidecar bytes/SHA presence or identity differs from ExpectedContext.");
    }

    private static void ValidateTool(StudioCscInputProjectionToolPinV1 observed,
        StudioCscInputProjectionToolPinV1 expected, string label)
    {
        if (observed is null || expected is null || observed.ByteLength <= 0 || expected.ByteLength <= 0 ||
            observed.ByteLength != expected.ByteLength || !Digest(observed.Sha256) ||
            !EqualSha(observed.Sha256, expected.Sha256) || !PathEquals(observed.Path, expected.Path))
            throw Refuse("Observed " + label + " pin differs from independent ExpectedContext.");
    }

    private static bool PathEquals(string observed, string expected)
    {
        if (string.IsNullOrWhiteSpace(observed) || string.IsNullOrWhiteSpace(expected))
            throw Refuse("Path pin is missing.");
        string left = ExternalEditorConfigCaptureV1Reader.AbsoluteFilePath(observed, "observed input path");
        string right = ExternalEditorConfigCaptureV1Reader.AbsoluteFilePath(expected, "expected input path");
        return left.Equals(right, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool EqualSha(string? left, string? right) =>
        Digest(left) && Digest(right) && string.Equals(left, right, StringComparison.Ordinal);

    private static string Sha(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int offset = 0; offset < bytes.Length; offset += HashChunkBytes)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(bytes.Slice(offset, Math.Min(HashChunkBytes, bytes.Length - offset)));
        }
        token.ThrowIfCancellationRequested();
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    internal static string Sha256WithCancellation(ReadOnlySpan<byte> bytes, CancellationToken token) =>
        Sha(bytes, token);

    internal static (long Length, string Sha256) HashStreamWithCancellation(Stream stream, CancellationToken token)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = GC.AllocateUninitializedArray<byte>(HashChunkBytes);
        long length = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int read = stream.Read(buffer, 0, buffer.Length);
            if (read == 0) break;
            hash.AppendData(buffer.AsSpan(0, read));
            length = checked(length + read);
        }
        token.ThrowIfCancellationRequested();
        return (length, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    private static byte[] CopyWithCancellation(ImmutableArray<byte> bytes, CancellationToken token)
    {
        byte[] copy = GC.AllocateUninitializedArray<byte>(bytes.Length);
        ReadOnlySpan<byte> source = bytes.AsSpan();
        Span<byte> destination = copy;
        for (int offset = 0; offset < source.Length; offset += HashChunkBytes)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(HashChunkBytes, source.Length - offset);
            source.Slice(offset, count).CopyTo(destination.Slice(offset, count));
        }
        token.ThrowIfCancellationRequested();
        return copy;
    }

    private static InvalidDataException Refuse(string message) => new(message);
}
