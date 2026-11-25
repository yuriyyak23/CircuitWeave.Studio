using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.RtlSource.External.Lsp;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record SlangNavigationResult(ToolExecutionReceipt Receipt,
    IReadOnlyList<HdlExternalLocation> Locations, IReadOnlyList<HdlExternalDiagnostic> Diagnostics)
{
    /// <summary>Monotonic within one persistent session; zero for one-shot results.</summary>
    public long DiagnosticSequence { get; init; }
}

/// <summary>A single approved navigation query over a pre-staged, pinned source set.</summary>
public sealed class SlangDefinitionSession(
    ApprovedStudioToolExecutor executor,
    SlangSourceStage stage,
    string serverVersion,
    string executableSha256,
    string rulesetSha256)
{
    public async Task<(ToolExecutionReceipt Receipt, IReadOnlyList<HdlExternalLocation> Locations)>
        FindAsync(StudioToolRequest request, HdlExternalLocation origin, CancellationToken cancellationToken = default)
    {
        SlangNavigationResult result = await NavigateAsync(request, origin, findReferences: false, cancellationToken);
        return (result.Receipt, result.Locations);
    }

    public async Task<SlangNavigationResult> NavigateAsync(StudioToolRequest request,
        HdlExternalLocation origin, bool findReferences, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        PinnedHdlWorkspace workspace = stage.Workspace;
        IHdlCurrentSourceProbe sourceProbe = stage.SourceProbe;
        string requestRoot = new Uri(Path.TrimEndingDirectorySeparator(request.Workspace) +
            Path.DirectorySeparatorChar).AbsoluteUri;
        if (!string.Equals(requestRoot, workspace.RootUri, StringComparison.Ordinal))
        {
            executor.RevokePendingApproval(request);
            throw new ArgumentException("The LSP snapshot must use the approved staging directory.", nameof(request));
        }
        IReadOnlyList<HdlExternalLocation>? locations = null;
        IReadOnlyList<HdlExternalDiagnostic>? diagnostics = null;
        try { await stage.RequireCurrentAsync(cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            executor.RevokePendingApproval(request);
            return Empty(new(request.ToolId, "", ToolRunStatus.Cancelled, -1, null, null, null,
                null, null, false, "Blocked: stage check cancelled"));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            executor.RevokePendingApproval(request);
            return Empty(new(request.ToolId, "", ToolRunStatus.Blocked, -1, null, null, null,
                null, null, false, "Blocked: stage check failed (" + ex.Message + ")"));
        }
        AppContainerInputTreeManifest inputTree = stage.CreateAppContainerInputManifest();
        ToolExecutionReceipt receipt = await executor.RunDuplexWithInputTreeAsync(request, async (output, input, token) =>
        {
            BoundedLspWire wire = new BoundedLspWire(output, input, TimeSpan.FromSeconds(10));
            SlangLspClient client = new SlangLspClient(workspace, sourceProbe, wire, serverVersion,
                executableSha256, rulesetSha256, requireServerVersion: true,
                acceptVersionlessDiagnostics: true, announceSavedSnapshot: true);
            locations = findReferences
                ? await client.FindReferencesAsync(workspace.Source, origin, token)
                : await client.FindDefinitionsAsync(workspace.Source, origin, token);
            diagnostics = await client.InspectAsync(workspace.Source, rulesetSha256, token);
            await stage.RequireCurrentAsync(token);
        }, inputTree, cancellationToken);

        if (receipt.Status != ToolRunStatus.CompletedUnqualified)
            return Empty(receipt);
        try { await stage.RequireCurrentAsync(cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Empty(receipt with { Status = ToolRunStatus.Cancelled, ExitCode = -1,
                Diagnostic = "Blocked: final stage check cancelled" });
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return Empty(receipt with { Status = ToolRunStatus.Blocked, ExitCode = -1,
                Diagnostic = "Blocked: final stage check failed (" + ex.Message + ")" });
        }
        if (locations is null || diagnostics is null ||
            !string.Equals(receipt.ExecutableSha256, executableSha256, StringComparison.OrdinalIgnoreCase))
            return Empty(receipt with { Status = ToolRunStatus.Blocked, ExitCode = -1,
                Diagnostic = "Blocked: missing session result or executable identity mismatch" });
        return new(receipt, locations, diagnostics);
    }

    private static SlangNavigationResult Empty(ToolExecutionReceipt receipt) =>
        new(receipt, Array.Empty<HdlExternalLocation>(), Array.Empty<HdlExternalDiagnostic>());
}
