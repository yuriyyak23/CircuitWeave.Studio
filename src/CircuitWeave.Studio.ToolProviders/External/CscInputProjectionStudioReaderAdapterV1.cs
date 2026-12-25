#if STUDIO_BRIDGE_CAPTURE
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using CircuitWeave.Studio.Integration;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Maps an explicitly supplied Host projection bridge to the strict Studio reader.
/// The caller owns the independent ExpectedContext provider; this adapter never builds
/// expected pins from the producer request and does not authorize or launch a compiler.
/// </summary>
[SupportedOSPlatform("windows")]
public static class CscInputProjectionStudioReaderAdapterV1
{
    private const int ExistingResponseByteBound = 2 * 1024 * 1024;

    /// <summary>
    /// Creates a reader-only HB bridge. The supplied provider receives Host attempt metadata
    /// only and must return independently pinned response, input, tool, and EditorConfig facts.
    /// </summary>
    public static LocalCompilerHost.CscInputProjectionBridgeV1 CreateReaderOnlyBridge(
        LocalCompilerHost.CscInputProjectionExpectedContextProviderV1 callerOwnedExpectedContextProvider)
    {
        ArgumentNullException.ThrowIfNull(callerOwnedExpectedContextProvider);
        return new(callerOwnedExpectedContextProvider, ReadAndStage);
    }

    /// <summary>
    /// Runs one Host reader-only capture using an independently supplied ExpectedContext provider.
    /// The Host returns a typed outcome with compiler execution still NotRun.
    /// </summary>
    public static Task<int> RunReaderOnlyAsync(string project, string sdk, string graph, string core,
        string outputParent, CancellationToken token,
        LocalCompilerHost.CscInputProjectionExpectedContextProviderV1 callerOwnedExpectedContextProvider)
    {
        LocalCompilerHost.CscInputProjectionBridgeV1 bridge =
            CreateReaderOnlyBridge(callerOwnedExpectedContextProvider);
        return LocalProjectHost.RunCscInputProjectionReaderOnlyAsync(
            project, sdk, graph, core, outputParent, token, bridge);
    }

    private static LocalCompilerHost.CscInputProjectionResultV1 ReadAndStage(
        LocalCompilerHost.CscInputProjectionRequestV1 request,
        LocalCompilerHost.CscInputProjectionExpectedContextV1 expected,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(expected);
        PreflightBounds(request, expected, token);

        StudioCscInputProjectionPlanV1? plan = null;
        try
        {
            plan = ExternalEditorConfigCscInputProjectionV1Reader.ReadAndStage(
                ToStudioRequest(request, token), ToStudioExpectedContext(expected, token), token);
            var joins = ImmutableArray.CreateBuilder<LocalCompilerHost.CscInputProjectionJoinV1>(plan.Joins.Length);
            for (int i = 0; i < plan.Joins.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                StudioCscInputProjectionJoinV1 row = plan.Joins[i];
                joins.Add(new LocalCompilerHost.CscInputProjectionJoinV1(
                    row.Ordinal, row.ArgumentIndex, row.Kind, row.OriginalPath, row.OriginalSha256,
                    row.StagedPath, row.StagedLength, row.StagedSha256));
            }
            token.ThrowIfCancellationRequested();
            var result = new LocalCompilerHost.CscInputProjectionResultV1(plan.Arguments, joins.MoveToImmutable(), plan);
            plan = null;
            return result;
        }
        finally
        {
            plan?.Dispose();
        }
    }

    private static void PreflightBounds(LocalCompilerHost.CscInputProjectionRequestV1 request,
        LocalCompilerHost.CscInputProjectionExpectedContextV1 expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (request.ResponseBytes.IsDefault || request.ResponseBytes.Length is < 1 or > ExistingResponseByteBound)
            throw Refuse("Response bytes exceed the existing 2 MiB bound.");
        if (request.SidecarBytes.IsDefaultOrEmpty ||
            request.SidecarBytes.Length > ExternalEditorConfigCaptureV1Reader.MaximumDocumentBytes)
            throw Refuse("External EditorConfig sidecar is missing or exceeds the existing 8 MiB bound.");
        if (request.Inputs.IsDefaultOrEmpty || request.Inputs.Length > ExternalEditorConfigRawClosureV1.MaximumInputs ||
            expected.OrderedInputs.IsDefault || request.Inputs.Length != expected.OrderedInputs.Length)
            throw Refuse("Input rows exceed the existing 512-row bound or differ from ExpectedContext.");
        if (request.RuntimeFiles.IsDefault || expected.RuntimeFiles.IsDefault ||
            request.RuntimeFiles.Length > 4096 || request.RuntimeFiles.Length != expected.RuntimeFiles.Length)
            throw Refuse("Runtime rows exceed the existing 4096-row bound or differ from ExpectedContext.");
        ArgumentNullException.ThrowIfNull(request.Dotnet);
        ArgumentNullException.ThrowIfNull(request.Compiler);
        ArgumentNullException.ThrowIfNull(expected.Dotnet);
        ArgumentNullException.ThrowIfNull(expected.Compiler);

        LocalCompilerHost.CscInputProjectionEditorConfigCaptureExpectedV1 editor =
            expected.EditorConfigCapture ?? throw Refuse("Independent EditorConfig ExpectedContext is missing.");
        LocalCompilerHost.CscInputProjectionScopePlanExpectedV1 scope =
            editor.ScopePlan ?? throw Refuse("Independent Host scope plan is missing.");
        if (editor.OrderedConfigs.IsDefault || editor.OrderedConfigs.Length is < 1 or >
            ExternalEditorConfigCaptureV1Reader.MaximumConfigCount ||
            scope.OrderedSources.IsDefault || scope.OrderedSources.Length is < 1 or >
            ExternalEditorConfigRawClosureV1.MaximumInputs ||
            scope.OrderedAnalyzerConfigs.IsDefault || scope.OrderedAnalyzerConfigs.Length is < 1 or >
            ExternalEditorConfigCaptureV1Reader.MaximumConfigCount ||
            scope.OrderedSources.Length + scope.OrderedAnalyzerConfigs.Length > ExternalEditorConfigRawClosureV1.MaximumInputs)
            throw Refuse("Expected EditorConfig scope rows exceed existing bounds.");

        long inputBytes = 0;
        for (int i = 0; i < request.Inputs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            LocalCompilerHost.CscInputProjectionInputV1 row = request.Inputs[i] ??
                throw Refuse("Input row is missing.");
            if (row.RawBytes.IsDefault || row.ByteLength < 0 ||
                row.ByteLength > ExternalEditorConfigRawClosureV1.MaximumFileBytes ||
                row.RawBytes.Length != row.ByteLength ||
                row.ByteLength > ExternalEditorConfigRawClosureV1.MaximumAggregateBytes - inputBytes)
                throw Refuse("Raw input row exceeds existing per-file or aggregate bounds.");
            inputBytes += row.ByteLength;
        }

        long captureConfigBytes = 0;
        for (int i = 0; i < editor.OrderedConfigs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            LocalCompilerHost.CscInputProjectionEditorConfigRowExpectedV1 row = editor.OrderedConfigs[i] ??
                throw Refuse("Expected external EditorConfig row is missing.");
            if (row.ByteLength < 0 || row.ByteLength > ExternalEditorConfigCaptureV1Reader.MaximumConfigBytes ||
                row.ByteLength > ExternalEditorConfigCaptureV1Reader.MaximumAggregateConfigBytes - captureConfigBytes)
                throw Refuse("Expected external EditorConfig rows exceed existing byte bounds.");
            captureConfigBytes += row.ByteLength;
        }

        long scopeConfigBytes = 0;
        for (int i = 0; i < scope.OrderedSources.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (scope.OrderedSources[i] is null)
                throw Refuse("Expected source scope pin is missing.");
        }
        for (int i = 0; i < scope.OrderedAnalyzerConfigs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            LocalCompilerHost.CscInputProjectionScopeAnalyzerConfigPinV1 row = scope.OrderedAnalyzerConfigs[i] ??
                throw Refuse("Expected analyzer-config scope pin is missing.");
            if (row.ByteLength < 0 || row.ByteLength > ExternalEditorConfigCaptureV1Reader.MaximumConfigBytes ||
                row.Bytes.IsDefault || row.Bytes.Length != row.ByteLength ||
                row.ByteLength > ExternalEditorConfigCaptureV1Reader.MaximumAggregateConfigBytes - scopeConfigBytes)
                throw Refuse("Expected analyzer-config bytes exceed existing preallocation bounds.");
            scopeConfigBytes += row.ByteLength;
        }

        for (int i = 0; i < request.RuntimeFiles.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (request.RuntimeFiles[i] is null || expected.RuntimeFiles[i] is null)
                throw Refuse("Runtime pin row is missing.");
        }
        long expectedInputBytes = 0;
        for (int i = 0; i < expected.OrderedInputs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            LocalCompilerHost.CscInputProjectionInputExpectedV1 row = expected.OrderedInputs[i] ??
                throw Refuse("Expected input pin row is missing.");
            if (row.ByteLength < 0 || row.ByteLength > ExternalEditorConfigRawClosureV1.MaximumFileBytes ||
                row.ByteLength > ExternalEditorConfigRawClosureV1.MaximumAggregateBytes - expectedInputBytes)
                throw Refuse("Expected input pins exceed existing per-file or aggregate bounds.");
            expectedInputBytes += row.ByteLength;
        }
    }

    private static StudioCscInputProjectionRequestV1 ToStudioRequest(
        LocalCompilerHost.CscInputProjectionRequestV1 request, CancellationToken token)
    {
        var inputs = ImmutableArray.CreateBuilder<StudioCscInputProjectionInputV1>(request.Inputs.Length);
        for (int i = 0; i < request.Inputs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            LocalCompilerHost.CscInputProjectionInputV1 row = request.Inputs[i];
            inputs.Add(new StudioCscInputProjectionInputV1(row.Ordinal, row.ArgumentIndex, row.Kind,
                row.OriginalPath, row.ByteLength, row.Sha256, row.RawBytes));
        }

        return new StudioCscInputProjectionRequestV1(request.Schema, request.InvocationId, request.AttemptId,
            request.RequestSha256, request.DeadlineUtc, request.WorkingDirectory,
            request.ResponseBytes, request.ResponseSha256, request.SidecarBytes, request.SidecarSha256,
            inputs.MoveToImmutable(), ToStudioToolPin(request.Dotnet), ToStudioToolPin(request.Compiler),
            ToStudioToolPins(request.RuntimeFiles, token));
    }

    private static StudioCscInputProjectionExpectedContextV1 ToStudioExpectedContext(
        LocalCompilerHost.CscInputProjectionExpectedContextV1 expected, CancellationToken token)
    {
        LocalCompilerHost.CscInputProjectionEditorConfigCaptureExpectedV1 editor =
            expected.EditorConfigCapture;
        LocalCompilerHost.CscInputProjectionScopePlanExpectedV1 scope =
            editor.ScopePlan;

        var editorConfigs = ImmutableArray.CreateBuilder<StudioExternalEditorConfigExpectedV1>(editor.OrderedConfigs.Length);
        for (int i = 0; i < editor.OrderedConfigs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            LocalCompilerHost.CscInputProjectionEditorConfigRowExpectedV1 row = editor.OrderedConfigs[i];
            editorConfigs.Add(new StudioExternalEditorConfigExpectedV1(row.InputOrdinal, row.Path, row.ScopeDirectory,
                row.WorkingDirectoryRelativeToScope, row.ByteLength, row.Sha256));
        }
        var sourcePins = ImmutableArray.CreateBuilder<StudioExternalEditorConfigScopeSourcePinV1>(scope.OrderedSources.Length);
        for (int i = 0; i < scope.OrderedSources.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            LocalCompilerHost.CscInputProjectionScopeSourcePinV1 row = scope.OrderedSources[i];
            sourcePins.Add(new StudioExternalEditorConfigScopeSourcePinV1(row.InputOrdinal, row.Path,
                row.ByteLength, row.Sha256));
        }
        var analyzerConfigs = ImmutableArray.CreateBuilder<StudioExternalEditorConfigScopeConfigPinV1>(scope.OrderedAnalyzerConfigs.Length);
        for (int i = 0; i < scope.OrderedAnalyzerConfigs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            LocalCompilerHost.CscInputProjectionScopeAnalyzerConfigPinV1 row = scope.OrderedAnalyzerConfigs[i];
            analyzerConfigs.Add(new StudioExternalEditorConfigScopeConfigPinV1(row.InputOrdinal, row.Path,
                row.ByteLength, row.Sha256, row.Bytes));
        }
        var studioScope = new StudioExternalEditorConfigScopePlanExpectedV1(
            scope.StagingRoot, sourcePins.MoveToImmutable(), analyzerConfigs.MoveToImmutable());
        var studioEditor = new StudioExternalEditorConfigCaptureExpectedV1(
            editor.ResponseSha256, editor.WorkingDirectory, editorConfigs.MoveToImmutable())
        {
            ScopePlan = studioScope
        };
        var inputPins = ImmutableArray.CreateBuilder<StudioCscInputProjectionInputExpectedV1>(expected.OrderedInputs.Length);
        for (int i = 0; i < expected.OrderedInputs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            LocalCompilerHost.CscInputProjectionInputExpectedV1 row = expected.OrderedInputs[i];
            inputPins.Add(new StudioCscInputProjectionInputExpectedV1(row.Ordinal, row.ArgumentIndex, row.Kind,
                row.OriginalPath, row.ByteLength, row.Sha256));
        }

        return new StudioCscInputProjectionExpectedContextV1(expected.InvocationId, expected.AttemptId,
            expected.RequestSha256, expected.DeadlineUtc, expected.WorkingDirectory, expected.ResponseSha256,
            expected.SidecarSha256, inputPins.MoveToImmutable(), ToStudioToolPin(expected.Dotnet),
            ToStudioToolPin(expected.Compiler), ToStudioToolPins(expected.RuntimeFiles, token), studioEditor);
    }

    private static StudioCscInputProjectionToolPinV1 ToStudioToolPin(
        LocalCompilerHost.CscInputProjectionToolPinV1 pin) =>
        new(pin.Path, pin.ByteLength, pin.Sha256);

    private static ImmutableArray<StudioCscInputProjectionToolPinV1> ToStudioToolPins(
        ImmutableArray<LocalCompilerHost.CscInputProjectionToolPinV1> pins, CancellationToken token)
    {
        var mapped = ImmutableArray.CreateBuilder<StudioCscInputProjectionToolPinV1>(pins.Length);
        for (int i = 0; i < pins.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            mapped.Add(ToStudioToolPin(pins[i]));
        }
        return mapped.MoveToImmutable();
    }

    private static InvalidDataException Refuse(string message) => new(message);
}
#endif
