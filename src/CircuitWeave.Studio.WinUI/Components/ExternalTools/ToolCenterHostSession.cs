using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.WaveformViewers;
using CircuitWeave.Studio.Export.GraphLayouts;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>
/// WinUI-owned trusted host session for fixed, profile-pinned version actions.
/// Never constructed from a project, installation report or download metadata.
/// Creation and inspection require separate user gestures. Run requires a distinct,
/// expiring one-use approval through ApprovedCapabilityPanelSession.
/// </summary>
internal sealed class ToolCenterHostSession : IDisposable
{
    private readonly ApprovedCapabilityPanelSession _approved;
    private readonly ExternalToolHostSession _hostSession;
    private readonly string _workRoot;
    private readonly object _lifecycleLock = new();
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;

    private ToolCenterHostSession(ApprovedCapabilityPanelSession approved,
        ExternalToolHostSession hostSession,
        string workRoot, string acceptedIdentity)
    {
        _approved = approved;
        _hostSession = hostSession;
        _workRoot = workRoot;
        AcceptedIdentity = acceptedIdentity;
        approved.SwitchWorkspace(new ExternalWorkspaceBinding(
            acceptedIdentity, workRoot, new HashSet<string>(StringComparer.Ordinal),
            new Dictionary<string, string>(StringComparer.Ordinal)));
    }

    internal string AcceptedIdentity { get; }
    internal long Revision => _approved.Revision;

    // In particular, caller MUST verify that acceptedIdentity comes from the current
    // validated StudioWorkspaceSession, and must reject a pending load/stale snapshot.
    internal static ToolCenterHostSession Create(
        ExternalToolStartupSettings? startup, string acceptedIdentity)
    {
        if (string.IsNullOrWhiteSpace(acceptedIdentity) || acceptedIdentity == "NO PROJECT")
            throw new InvalidOperationException("No accepted workspace revision.");
        if (startup?.Profile is not { } profile || startup.Problem is not null ||
            startup.CreatedProfile)
            throw new InvalidOperationException(
                "A trusted local external-tools profile is required; report/download metadata is not a provider.");

        string tempRoot = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        if (string.IsNullOrWhiteSpace(tempRoot) || !Path.IsPathFullyQualified(tempRoot))
            throw new InvalidOperationException("Local host temporary directory is unavailable.");
        if (OperatingSystem.IsWindows() &&
            new DriveInfo(Path.GetPathRoot(tempRoot)!).DriveType == DriveType.Network)
            throw new InvalidOperationException("Host work directory cannot be a network drive.");
        // Match the exact working-root policy used by the fixed version providers.
        // Guard each ancestor before creating the next host-owned directory.
        RequireNoLinks(tempRoot, directoryExpected: true);
        string appRoot = Path.Combine(tempRoot, "CircuitWeaveStudio");
        Directory.CreateDirectory(appRoot);
        RequireNoLinks(appRoot, directoryExpected: true);
        string root = Path.Combine(appRoot, "tool-center-sessions");
        Directory.CreateDirectory(root);
        RequireNoLinks(root, directoryExpected: true);
        string work = Path.Combine(root, "ux11-" + Guid.NewGuid().ToString("N"));
        // User-initiated host action only. No directory access is performed by Reactor Render().
        Directory.CreateDirectory(work);
        ExternalToolHostSession? host = null;
        try
        {
            RequireNoLinks(work, directoryExpected: true);
            host = ExternalToolHostSession.Create(profile, work);
            List<ExternalCapabilityBinding> bindings = new List<ExternalCapabilityBinding>();
            foreach (string toolId in ToolCenterProjection.HostVersionToolIds)
            {
                if (ToolCenterProjection.HostCapability(toolId) is not { } route) continue;
                string version = host.Registry.TryGet(route.ProviderId, out ApprovedToolProvider? provider)
                    ? provider.VersionPin : string.Empty;
                StudioExternalCapability capability = new StudioExternalCapability(route.ProviderId, route.CapabilityId,
                    version, "windows", Array.Empty<string>(), ["version"]);
                bindings.Add(new ExternalCapabilityBinding(capability, "version"));
            }
            // A trusted profile may contain only a dedicated capability such as GTKWave's
            // opaque preview-token handoff. An empty generic version catalog is valid here;
            // the dedicated workflow still uses the same registered host/approval bridge.
            ApprovedCapabilityPanelSession panel =
                ApprovedCapabilityPanelSession.CreateFromHostSession(host, bindings);
            return new ToolCenterHostSession(panel, host, work, acceptedIdentity);
        }
        catch
        {
            try { Directory.Delete(work, recursive: false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            throw;
        }
    }

    // Test-only seam for the UX11 host-wrapper smoke. Production construction still goes
    // through Create() above, which validates the startup profile and creates its own host.
    internal static ToolCenterHostSession CreateForTesting(
        ExternalToolHostSession hostSession, string acceptedIdentity)
    {
        ArgumentNullException.ThrowIfNull(hostSession);
        if (string.IsNullOrWhiteSpace(acceptedIdentity) || acceptedIdentity == "NO PROJECT")
            throw new InvalidOperationException("No accepted workspace revision.");
        ApprovedCapabilityPanelSession approved = ApprovedCapabilityPanelSession.CreateFromHostSession(
            hostSession, Array.Empty<ExternalCapabilityBinding>());
        return new ToolCenterHostSession(approved, hostSession,
            hostSession.TrustedWorkingDirectory, acceptedIdentity);
    }

    internal async Task<ExternalToolView> InspectAsync(string capabilityId, CancellationToken token)
    {
        ThrowIfDisposed();
        return await _approved.InspectCapabilityAsync(capabilityId, token);
    }

    internal bool ApproveOnce(string capabilityId, long expectedRevision)
    {
        ThrowIfDisposed();
        return expectedRevision == Revision && _approved.ApproveOnce(capabilityId, expectedRevision);
    }

    internal bool TryRevokePending(string capabilityId)
    {
        if (_disposed) return false;
        return _approved.TryRevokePending(capabilityId);
    }

    internal bool HasPendingApproval(string capabilityId)
    {
        if (_disposed) return false;
        return _approved.HasPendingApproval(capabilityId);
    }

    internal Task<ToolExecutionReceipt> RunApprovedAsync(string capabilityId, long expectedRevision,
        CancellationToken token)
    {
        ThrowIfDisposed();
        return _approved.RunApprovedAsync(capabilityId, expectedRevision, token);
    }

    internal VeriblePin? GetVeriblePin(bool formatter)
    {
        ThrowIfDisposed();
        string id = formatter ? "verible-format" : "verible";
        if (!_hostSession.Registry.TryGet(id, out ApprovedToolProvider? provider)) return null;
        return new VeriblePin(provider.AbsoluteExecutablePath, provider.VersionPin,
            provider.ExecutableSha256);
    }

    internal Task<VeribleLintResult> RunVeribleLintAsync(string acceptedIdentity,
        string sourcePath, CancellationToken token)
    {
        ThrowIfCurrent(acceptedIdentity);
        VeriblePin? pin = GetVeriblePin(formatter: false);
        if (pin is null) return Task.FromResult(new VeribleLintResult(
            ToolRunStatus.Blocked, "The trusted profile does not contain a Verible lint pin."));
        return VeribleLint.CreateForHostSession(_hostSession).RunAsync(pin, sourcePath,
            userApproved: true, token);
    }

    internal Task<VeribleFormatResult> RunVeribleFormatAsync(string acceptedIdentity,
        string sourcePath, CancellationToken token)
    {
        ThrowIfCurrent(acceptedIdentity);
        VeriblePin? pin = GetVeriblePin(formatter: true);
        if (pin is null) return Task.FromResult(new VeribleFormatResult(
            ToolRunStatus.Blocked, "The trusted profile does not contain a Verible formatter pin."));
        return VeribleFormat.CreateForHostSession(_hostSession).RunAsync(pin, sourcePath,
            userApproved: true, token);
    }

    internal async Task<ViewerOpenResult> OpenGtkWaveAsync(string acceptedIdentity,
        ViewerLaunchPreview preview, CancellationToken token)
    {
        CancellationToken lifetimeToken;
        lock (_lifecycleLock)
        {
            ThrowIfCurrent(acceptedIdentity);
            lifetimeToken = _lifetime.Token;
        }
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken);
        return await new GtkWaveApprovedHandoff().OpenAsync(_hostSession, preview,
            userApproved: true, linked.Token);
    }

    internal async Task<GraphvizLayoutResult> RenderGraphvizCandidateAsync(
        string acceptedIdentity, CircuitWeave.Studio.Contracts.StudioGraphSnapshot graph,
        CancellationToken token)
    {
        ThrowIfCurrent(acceptedIdentity);
        ArgumentNullException.ThrowIfNull(graph);
        if (!_hostSession.Registry.TryGet("graphviz", out ApprovedToolProvider? provider) ||
            _hostSession.GraphvizRuntime is null)
            return new GraphvizLayoutResult(GraphvizLayoutOutcome.Blocked, null, null,
                null, null, "Graphviz is not configured with a trusted executable and runtime map.");

        string exactVersion = "dot - graphviz version " + provider.VersionPin;
        GraphvizLayoutResult result = await new GraphvizApprovedHost(_hostSession).RenderAsync(
            graph, exactVersionOutput: exactVersion, userApproved: true, token);
        ThrowIfCurrent(acceptedIdentity);
        return result;
    }

    private void ThrowIfCurrent(string acceptedIdentity)
    {
        ThrowIfDisposed();
        if (!string.Equals(AcceptedIdentity, acceptedIdentity, StringComparison.Ordinal))
            throw new InvalidOperationException("Tool Center action belongs to a stale workspace revision.");
    }

    internal void Revoke(string capabilityId)
    {
        if (!_disposed) _approved.Revoke(capabilityId);
    }

    internal void Cancel()
    {
        if (!_disposed) _approved.Cancel();
    }

    private static void RequireNoLinks(string directory, bool directoryExpected)
    {
        if (!directoryExpected) throw new ArgumentException("Directory required.");
        // Local preflight before creating a child of this host-owned folder.
        // The actual trusted path policy is still enforced by ExternalToolHostSession.Create.
        string current = Path.GetFullPath(directory);
        while (true)
        {
            FileAttributes attrs = File.GetAttributes(current);
            if ((attrs & FileAttributes.ReparsePoint) != 0 ||
                (attrs & FileAttributes.Directory) == 0 ||
                new DirectoryInfo(current).LinkTarget is not null)
                throw new IOException("Tool Center host directory is linked or not a directory.");
            string? parent = Path.GetDirectoryName(current);
            if (parent is null || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                break;
            current = parent;
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        lock (_lifecycleLock)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _lifetime.Cancel(); // interrupts GTKWave version/staging/open work owned by this accepted session
        _approved.Dispose(); // cancels pending native run and invalidates one-use approval
        // Do not recursively delete a tool's output while a cancelled process might still
        // hold the directory. Only remove the empty host-created leaf opportunistically.
        try { Directory.Delete(_workRoot, recursive: false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }
}
