using System.Threading.Channels;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.RtlSource.External.Lsp;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record SlangDiagnosticObservation(long Sequence, IReadOnlyList<HdlExternalDiagnostic> Findings);

/// <summary>
/// One approved confined server serving sequential queries against one immutable
/// stage. Ownership of the stage remains with the caller until Completion ends.
/// </summary>
public sealed class SlangPersistentSession : IAsyncDisposable
{
    private readonly Channel<Query> queue = Channel.CreateBounded<Query>(new BoundedChannelOptions(1)
    { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly Channel<SlangDiagnosticObservation> diagnostics =
        Channel.CreateBounded<SlangDiagnosticObservation>(new BoundedChannelOptions(1)
        { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly CancellationTokenSource stop = new();
    private readonly TaskCompletionSource<bool> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task<ToolExecutionReceipt> completion = null!;
    private int closing;

    private SlangPersistentSession() { }
    public Task<ToolExecutionReceipt> Completion => completion;
    public IAsyncEnumerable<SlangDiagnosticObservation> ReadDiagnosticsAsync(CancellationToken token = default) =>
        diagnostics.Reader.ReadAllAsync(token);

    /// <summary>Fail closed when the host detects an invalid source snapshot.</summary>
    internal void Abort()
    {
        queue.Writer.TryComplete();
        try { stop.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    /// <summary>The host must grant the exact duplex request before calling this method.</summary>
    public static async Task<SlangPersistentSession> OpenAsync(ApprovedStudioToolExecutor executor,
        SlangSourceStage stage, StudioToolRequest request, string version, string executableSha256,
        string rulesetSha256, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(request);
        SlangPersistentSession session = new SlangPersistentSession();
        try
        {
            string root = new Uri(Path.TrimEndingDirectorySeparator(request.Workspace) + Path.DirectorySeparatorChar).AbsoluteUri;
            if (!string.Equals(root, stage.Workspace.RootUri, StringComparison.Ordinal))
                throw new ArgumentException("Session stage does not match the approved workspace.");
            await stage.RequireCurrentAsync(token);
            session.completion = session.RunAsync(executor, stage, request, version, executableSha256, rulesetSha256);
            Task winner = await Task.WhenAny(session.ready.Task, session.completion).WaitAsync(token);
            if (winner == session.completion)
            {
                ToolExecutionReceipt failed = await session.completion;
                throw new InvalidDataException("Unable to start approved session: " + failed.Diagnostic);
            }
            try { await session.ready.Task; }
            catch (InvalidDataException)
            {
                ToolExecutionReceipt failed = await session.completion;
                throw new InvalidDataException("Unable to start approved session: " + failed.Diagnostic);
            }
            return session;
        }
        catch
        {
            executor.RevokePendingApproval(request);
            session.stop.Cancel();
            if (session.completion is not null) await session.completion;
            session.stop.Dispose();
            throw;
        }
    }

    public async Task<SlangNavigationResult> QueryAsync(HdlExternalLocation origin, bool findReferences,
        CancellationToken token = default, bool refreshDiagnostics = false, bool refreshAllDiagnostics = false)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if (Volatile.Read(ref closing) != 0 || completion.IsCompleted)
            throw new InvalidOperationException("The slang session is closed; new approval is required.");
        Query query = new Query(origin, findReferences, token, refreshDiagnostics, refreshAllDiagnostics);
        try
        {
            await queue.Writer.WriteAsync(query, token);
            return await query.Result.Task.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            // A canceled LSP call cannot safely share its response stream with a later call.
            try { stop.Cancel(); }
            catch (ObjectDisposedException) { } // Concurrent disposal already stopped the session.
            throw;
        }
        catch (ChannelClosedException) { throw new InvalidOperationException("The slang session has closed."); }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref closing, 1) != 0) return;
        queue.Writer.TryComplete();
        stop.Cancel();
        await completion;
        stop.Dispose();
    }

    private async Task<ToolExecutionReceipt> RunAsync(ApprovedStudioToolExecutor executor,
        SlangSourceStage stage, StudioToolRequest request, string version, string executableSha256, string rules)
    {
        ToolExecutionReceipt? receipt = null;
        try
        {
            receipt = await executor.RunDuplexWithInputTreeAsync(request, async (output, input, token) =>
            {
                long diagnosticSequence = 0;
                SlangLspClient client = new SlangLspClient(stage.Workspace, stage.SourceProbe,
                    new BoundedLspWire(output, input, TimeSpan.FromSeconds(10)), version, executableSha256,
                    rules, requireServerVersion: true, acceptVersionlessDiagnostics: true,
                    announceSavedSnapshot: true);
                await client.InitializePersistentAsync(token);
                ready.TrySetResult(true);
                Task<bool> waitingQuery = queue.Reader.WaitToReadAsync(token).AsTask();
                while (true)
                {
                    Task incoming = client.WaitForServerInputAsync();
                    Task winner = await Task.WhenAny(waitingQuery, incoming);
                    if (winner == incoming)
                    {
                        if (await client.ProcessIdleInputAsync(token))
                        {
                            await stage.RequireCurrentAsync(token);
                            IReadOnlyList<HdlExternalDiagnostic> currentDiagnostics = await client.InspectAsync(stage.Workspace.Source, rules, token);
                            await stage.RequireCurrentAsync(token);
                            diagnostics.Writer.TryWrite(new(++diagnosticSequence, currentDiagnostics));
                        }
                        continue;
                    }
                    if (!await waitingQuery) break;
                    if (!queue.Reader.TryRead(out Query? query))
                    {
                        waitingQuery = queue.Reader.WaitToReadAsync(token).AsTask();
                        continue;
                    }
                    try
                    {
                        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, query.Token);
                        await stage.RequireCurrentAsync(linked.Token);
                        IReadOnlyList<HdlExternalLocation> locations = [];
                        IReadOnlyList<HdlExternalDiagnostic> diagnostics;
                        if (query.RefreshAllDiagnostics)
                            diagnostics = await client.RefreshAllDiagnosticsAsync(stage.Workspace.Source, rules, linked.Token);
                        else if (query.RefreshDiagnostics)
                            diagnostics = await client.RefreshDiagnosticsAsync(stage.Workspace.Source, query.Origin, rules, linked.Token);
                        else
                        {
                            locations = query.References
                                ? await client.FindReferencesAsync(stage.Workspace.Source, query.Origin, linked.Token)
                                : await client.FindDefinitionsAsync(stage.Workspace.Source, query.Origin, linked.Token);
                            diagnostics = await client.InspectAsync(stage.Workspace.Source, rules, linked.Token);
                        }
                        await stage.RequireCurrentAsync(linked.Token);
                        // Receipt describes a running, unqualified session, not an exit status.
                        ToolExecutionReceipt observed = new ToolExecutionReceipt(request.ToolId, "query", ToolRunStatus.CompletedUnqualified,
                            0, executableSha256, null, null, null, null, false,
                            "UNQUALIFIED: observation from an active confined session; verification NOT RUN");
                        long sequence = ++diagnosticSequence;
                        this.diagnostics.Writer.TryWrite(new(sequence, diagnostics));
                        query.Result.TrySetResult(new SlangNavigationResult(observed, locations, diagnostics)
                            { DiagnosticSequence = sequence });
                    }
                    catch (Exception ex)
                    {
                        query.Result.TrySetException(ex);
                        throw;
                    }
                    waitingQuery = queue.Reader.WaitToReadAsync(token).AsTask();
                }
                await stage.RequireCurrentAsync(token);
            }, stage.CreateAppContainerInputManifest(), stop.Token);
            return receipt;
        }
        finally
        {
            ready.TrySetException(new InvalidDataException("The approved slang process did not become ready."));
            queue.Writer.TryComplete();
            diagnostics.Writer.TryComplete();
            while (queue.Reader.TryRead(out Query? pending))
                pending.Result.TrySetException(new InvalidOperationException("The slang session ended before the query completed."));
        }
    }

    private sealed class Query(HdlExternalLocation origin, bool references, CancellationToken token, bool refreshDiagnostics, bool refreshAllDiagnostics)
    {
        public HdlExternalLocation Origin { get; } = origin;
        public bool References { get; } = references;
        public bool RefreshDiagnostics { get; } = refreshDiagnostics;
        public bool RefreshAllDiagnostics { get; } = refreshAllDiagnostics;
        public CancellationToken Token { get; } = token;
        public TaskCompletionSource<SlangNavigationResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
