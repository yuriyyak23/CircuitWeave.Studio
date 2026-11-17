using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Trusted-host declaration, never read from a workspace manifest.</summary>
public sealed record ExternalCapabilityBinding(
    StudioExternalCapability Capability, string ActionId,
    string? RequiredWorkspaceCapability = null,
    string? RequiredArtifactRole = null, string? RequiredFormatVersion = null);

/// <summary>Only an accepted host snapshot may be bound; project bytes cannot choose executable or argv.</summary>
public sealed record ExternalWorkspaceBinding(
    string Identity, string TrustedWorkingDirectory,
    IReadOnlySet<string> Capabilities, IReadOnlyDictionary<string, string> ArtifactVersions);

public enum ExternalToolAvailability { Unsupported, NotInstalled, Blocked, Available }
public enum ExternalToolConsent { None, ApprovedOnce, Revoked, Disabled }

/// <summary>Immutable, unqualified presentation data; a pin is configuration, not version autodetection.</summary>
public sealed record ExternalToolView(
    string CapabilityId, string ProviderId, string DisplayTitle,
    ExternalToolAvailability Availability, ExternalToolConsent Consent,
    string? VersionPin, string? ExecutableSha256, bool Running, long Revision,
    string Diagnostic);

/// <summary>
/// UI-owned lifecycle on top of the ONE existing registry/executor. No process on construction,
/// workspace switch, or inspection. The caller must wire ApproveOnce and RunApprovedAsync to
/// separate explicit UI gestures. This class is not a new execution implementation.
/// </summary>
public sealed class ApprovedCapabilityPanelSession : IStudioExternalCapabilityView, IDisposable
{
    private readonly ApprovedToolRegistry _registry;
    private readonly ApprovedToolBridge _bridge;
    private readonly TimeProvider _time;
    private readonly GraphvizRuntimeProfile? _graphvizRuntime;
    private readonly string? _graphvizConfigurationProblem;
    private readonly CirctRuntimeProfile? _circtRuntime;
    private readonly string? _circtConfigurationProblem;
    private readonly CirctFirtoolRuntimeProfile? _circtFirtoolRuntime;
    private readonly string? _circtFirtoolConfigurationProblem;
    private readonly YosysRuntimeProfile? _yosysRuntime;
    private readonly string? _yosysConfigurationProblem;
    private readonly ExternalToolHostSession? _hostSession;
    private readonly Dictionary<string, ExternalCapabilityBinding> _bindings;
    private readonly Dictionary<string, ExternalToolAvailability> _inspected = new(StringComparer.Ordinal);
    private readonly HashSet<string> _disabled = new(StringComparer.Ordinal);
    private readonly HashSet<string> _revoked = new(StringComparer.Ordinal);
    private readonly object _sync = new();
    private ExternalWorkspaceBinding? _workspace;
    private (string Id, long Revision, DateTimeOffset Expires)? _pending;
    private CancellationTokenSource? _run;
    private string? _runningCapability;
    private long _revision;
    private bool _disposed;

    public ApprovedCapabilityPanelSession(ApprovedToolRegistry registry, ApprovedToolBridge bridge,
        IEnumerable<ExternalCapabilityBinding> hostBindings, TimeProvider? timeProvider = null)
        : this(registry, bridge, hostBindings, timeProvider, graphvizRuntime: null,
            graphvizConfigurationProblem: null, circtRuntime: null,
            circtConfigurationProblem: null, circtFirtoolRuntime: null,
            circtFirtoolConfigurationProblem: null, yosysRuntime: null,
            yosysConfigurationProblem: null, hostSession: null)
    {
    }

    private ApprovedCapabilityPanelSession(ApprovedToolRegistry registry, ApprovedToolBridge bridge,
        IEnumerable<ExternalCapabilityBinding> hostBindings, TimeProvider? timeProvider,
        GraphvizRuntimeProfile? graphvizRuntime, string? graphvizConfigurationProblem,
        CirctRuntimeProfile? circtRuntime, string? circtConfigurationProblem,
        CirctFirtoolRuntimeProfile? circtFirtoolRuntime, string? circtFirtoolConfigurationProblem,
        YosysRuntimeProfile? yosysRuntime, string? yosysConfigurationProblem,
        ExternalToolHostSession? hostSession)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
        _time = timeProvider ?? TimeProvider.System;
        _graphvizRuntime = graphvizRuntime is null ? null : graphvizRuntime with
        {
            FileSha256 = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                new Dictionary<string, string>(graphvizRuntime.FileSha256, StringComparer.Ordinal))
        };
        _graphvizConfigurationProblem = graphvizConfigurationProblem;
        _circtRuntime = circtRuntime is null ? null : circtRuntime with
        {
            FileSha256 = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                new Dictionary<string, string>(circtRuntime.FileSha256, StringComparer.Ordinal))
        };
        _circtConfigurationProblem = circtConfigurationProblem;
        _circtFirtoolRuntime = circtFirtoolRuntime is null ? null : circtFirtoolRuntime with
        {
            FileSha256 = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                new Dictionary<string, string>(circtFirtoolRuntime.FileSha256, StringComparer.Ordinal))
        };
        _circtFirtoolConfigurationProblem = circtFirtoolConfigurationProblem;
        _yosysRuntime = yosysRuntime is null ? null : yosysRuntime with
        {
            FileSha256 = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                new Dictionary<string, string>(yosysRuntime.FileSha256, StringComparer.OrdinalIgnoreCase))
        };
        _yosysConfigurationProblem = yosysConfigurationProblem;
        _hostSession = hostSession;
        _bindings = new(StringComparer.Ordinal);
        foreach (ExternalCapabilityBinding binding in hostBindings ?? throw new ArgumentNullException(nameof(hostBindings)))
        {
            ArgumentNullException.ThrowIfNull(binding);
            ArgumentNullException.ThrowIfNull(binding.Capability);
            if (string.IsNullOrWhiteSpace(binding.Capability.CapabilityId) ||
                string.IsNullOrWhiteSpace(binding.Capability.ProviderId) ||
                string.IsNullOrWhiteSpace(binding.ActionId) ||
                !_bindings.TryAdd(binding.Capability.CapabilityId, binding))
                throw new ArgumentException("Invalid or duplicate host capability binding", nameof(hostBindings));
        }
    }

    /// <summary>
    /// Bind catalog readiness to the same trusted host session that owns the registry and
    /// approval bridge. Project state cannot supply Graphviz or CIRCT runtime maps.
    /// </summary>
    public static ApprovedCapabilityPanelSession CreateFromHostSession(
        ExternalToolHostSession hostSession,
        IEnumerable<ExternalCapabilityBinding> hostBindings,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(hostSession);
        return new(hostSession.Registry, hostSession.Bridge, hostBindings, timeProvider,
            hostSession.GraphvizRuntime, hostSession.GraphvizConfigurationProblem,
            hostSession.CirctRuntime, hostSession.CirctConfigurationProblem,
            hostSession.CirctFirtoolRuntime, hostSession.CirctFirtoolConfigurationProblem,
            hostSession.YosysRuntime, hostSession.YosysConfigurationProblem, hostSession);
    }

    public IReadOnlyList<StudioExternalCapability> Describe() =>
        Array.AsReadOnly(_bindings.Values.Select(x => x.Capability).ToArray());

    public long Revision { get { lock (_sync) return _revision; } }

    /// <summary>Called only after the host accepts a new immutable workspace. Cancels old runs.</summary>
    public long SwitchWorkspace(ExternalWorkspaceBinding? accepted)
    {
        ExternalWorkspaceBinding? clone = null;
        if (accepted is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(accepted.Identity);
            ArgumentNullException.ThrowIfNull(accepted.Capabilities);
            ArgumentNullException.ThrowIfNull(accepted.ArtifactVersions);
            clone = new(accepted.Identity,
                SafeToolPaths.RequireCanonicalAbsolute(accepted.TrustedWorkingDirectory),
                new HashSet<string>(accepted.Capabilities, StringComparer.Ordinal),
                accepted.ArtifactVersions.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal));
        }
        lock (_sync)
        {
            ThrowIfDisposed();
            _run?.Cancel();
            _workspace = clone;
            _pending = null;
            _inspected.Clear();
            _revoked.Clear();
            return ++_revision;
        }
    }

    public void SetDisabled(string capabilityId, bool disabled)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            RequireBinding(capabilityId);
            if (disabled) { _disabled.Add(capabilityId); _run?.Cancel(); }
            else _disabled.Remove(capabilityId);
            _pending = null;
            _inspected.Clear();
            ++_revision;
        }
    }

    /// <summary>Revokes local consent and cancels any in-flight approved call.</summary>
    public void Revoke(string capabilityId)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            RequireBinding(capabilityId);
            _pending = null;
            _revoked.Add(capabilityId);
            if (_runningCapability == capabilityId) _run?.Cancel();
            _inspected.Clear();
            ++_revision;
        }
    }

    /// <summary>Atomically revoke only a live, current one-use approval; no-op otherwise.</summary>
    public bool TryRevokePending(string capabilityId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capabilityId);
        lock (_sync)
        {
            if (_disposed || !_bindings.ContainsKey(capabilityId) || _pending is not { } pending ||
                pending.Id != capabilityId || pending.Revision != _revision ||
                pending.Expires <= _time.GetUtcNow() || _run is not null)
                return false;
            _pending = null;
            _revoked.Add(capabilityId);
            _inspected.Clear();
            ++_revision;
            return true;
        }
    }

    /// <summary>Whether the capability currently owns a live, current one-use approval.</summary>
    public bool HasPendingApproval(string capabilityId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capabilityId);
        lock (_sync)
            return !_disposed && _bindings.ContainsKey(capabilityId) && _pending is { } pending &&
                pending.Id == capabilityId && pending.Revision == _revision &&
                pending.Expires > _time.GetUtcNow() && _run is null;
    }

    /// <summary>Read-only file/link/native-magic/digest check; never executes --version or a tool.</summary>
    public Task<IReadOnlyList<ExternalToolView>> InspectAsync(CancellationToken token = default) =>
        InspectCoreAsync(null, token);

    /// <summary>Inspect only one host-bound capability when a UI action targets a single catalog row.</summary>
    public async Task<ExternalToolView> InspectCapabilityAsync(string capabilityId,
        CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capabilityId);
        if (!_bindings.ContainsKey(capabilityId)) throw new ArgumentException("Unknown capability.", nameof(capabilityId));
        IReadOnlyList<ExternalToolView> rows = await InspectCoreAsync(capabilityId, token);
        return rows.Single();
    }

    private async Task<IReadOnlyList<ExternalToolView>> InspectCoreAsync(string? onlyCapability,
        CancellationToken token)
    {
        ExternalWorkspaceBinding? workspace;
        long revision;
        lock (_sync) { ThrowIfDisposed(); workspace = _workspace; revision = _revision; }
        ExternalCapabilityBinding[] bindings = _bindings.Values
            .Where(binding => onlyCapability is null || binding.Capability.CapabilityId == onlyCapability)
            .ToArray();
        List<ExternalToolView> output = new List<ExternalToolView>(bindings.Length);
        foreach (ExternalCapabilityBinding binding in bindings)
        {
            token.ThrowIfCancellationRequested();
            StudioExternalCapability c = binding.Capability;
            _registry.TryGet(c.ProviderId, out ApprovedToolProvider? provider);
            ExternalToolAvailability availability;
            string diagnostic;
            if (!MatchesOs(c.TargetOs) || !MatchesWorkspace(binding, workspace))
                (availability, diagnostic) = (ExternalToolAvailability.Unsupported,
                    "Unsupported OS, workspace capability, artifact role or format version");
            else if (provider is null)
            {
                string? incompleteProblem = string.Equals(c.ProviderId, "graphviz", StringComparison.Ordinal)
                    ? _graphvizConfigurationProblem
                    : string.Equals(c.ProviderId, "circt", StringComparison.Ordinal)
                        ? _circtConfigurationProblem
                        : string.Equals(c.ProviderId, "circt-firtool", StringComparison.Ordinal)
                        ? _circtFirtoolConfigurationProblem
                        : string.Equals(c.ProviderId, "yosys", StringComparison.Ordinal)
                        ? _yosysConfigurationProblem
                        : string.Equals(c.ProviderId, "vvp", StringComparison.Ordinal)
                        ? _hostSession?.VvpConfigurationProblem
                        : string.Equals(c.ProviderId, "iverilog", StringComparison.Ordinal)
                        ? _hostSession?.IverilogConfigurationProblem
                        : string.Equals(c.ProviderId, "slang-server", StringComparison.Ordinal)
                            ? _hostSession?.SlangConfigurationProblem : null;
                (availability, diagnostic) = incompleteProblem?.Contains("pinned", StringComparison.OrdinalIgnoreCase) == true
                    ? (ExternalToolAvailability.Blocked, incompleteProblem)
                    : (ExternalToolAvailability.NotInstalled,
                        "No host-approved provider configured; no viewer or binary inferred");
            }
            else if (!provider.Actions.ContainsKey(binding.ActionId) || c.ToolVersion != provider.VersionPin)
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    "Host declaration disagrees with pinned registry action or version");
            else if (workspace is null || !SafeToolPaths.IsWithin(provider.TrustedWorkingRoot,
                         workspace.TrustedWorkingDirectory))
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    "No accepted workspace within approved working root");
            else if (string.Equals(provider.Id, "graphviz", StringComparison.Ordinal) &&
                     string.Equals(binding.ActionId, "render", StringComparison.Ordinal))
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    "Graphviz render must use the sanitized GraphvizApprovedHost path");
            else if (string.Equals(provider.Id, "gtkwave", StringComparison.Ordinal))
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    "GTKWave actions must use the digest-bound GtkWaveApprovedHandoff path");
            else if (string.Equals(provider.Id, "graphviz", StringComparison.Ordinal) && _graphvizRuntime is null)
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    "Trusted Graphviz runtime map is unavailable");
            else if (string.Equals(provider.Id, "circt", StringComparison.Ordinal) && _circtRuntime is null)
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    "Trusted CIRCT runtime map is unavailable");
            else if (string.Equals(provider.Id, "circt-firtool", StringComparison.Ordinal) && _circtFirtoolRuntime is null)
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    _circtFirtoolConfigurationProblem ?? "Trusted CIRCT firtool runtime map is unavailable");
            else if (string.Equals(provider.Id, "yosys", StringComparison.Ordinal) && _yosysRuntime is null)
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    "Trusted Yosys runtime map is unavailable");
            else if (string.Equals(provider.Id, "vvp", StringComparison.Ordinal) && _hostSession?.VvpRuntime is null)
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    _hostSession?.VvpConfigurationProblem ?? "Trusted vvp runtime map is unavailable");
            else if (string.Equals(provider.Id, "iverilog", StringComparison.Ordinal) && _hostSession?.IverilogRuntime is null)
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    _hostSession?.IverilogConfigurationProblem ?? "Trusted Icarus runtime map is unavailable");
            else if (string.Equals(provider.Id, "verilator", StringComparison.Ordinal) && _hostSession?.VerilatorRuntime is null)
                (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                    _hostSession?.VerilatorConfigurationProblem ?? "Trusted Verilator runtime map is unavailable");
            else
            {
                try
                {
                    SafeToolPaths.CheckComponentsNoLinks(provider.TrustedInstallRoot, true);
                    SafeToolPaths.CheckComponentsNoLinks(provider.TrustedWorkingRoot, true);
                    SafeToolPaths.CheckComponentsNoLinks(workspace.TrustedWorkingDirectory, true);
                    if (MissingExecutable(provider.AbsoluteExecutablePath))
                        (availability, diagnostic) = (ExternalToolAvailability.NotInstalled,
                            "Pinned native executable not installed at configured absolute path");
                    else
                    {
                        string digest = await SafeToolPaths.HashNativeExecutableAsync(provider.AbsoluteExecutablePath, token);
                        if (!digest.Equals(provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
                            (availability, diagnostic) = (ExternalToolAvailability.Blocked,
                                "Executable SHA-256 pin mismatch");
                        else if (string.Equals(provider.Id, "graphviz", StringComparison.Ordinal))
                        {
                            GraphvizRuntimeSnapshot runtime = await GraphvizRuntimeSnapshot.CaptureAsync(
                                provider.AbsoluteExecutablePath, _graphvizRuntime!.PluginDirectory, token);
                            bool matches = runtime.FileSha256.Count == _graphvizRuntime.FileSha256.Count &&
                                runtime.FileSha256.All(x => _graphvizRuntime.FileSha256.TryGetValue(x.Key, out string? pin) &&
                                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                        Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                    Convert.FromHexString(runtime.IdentitySha256),
                                    Convert.FromHexString(_graphvizRuntime.IdentitySha256));
                            (availability, diagnostic) = matches
                                ? (ExternalToolAvailability.Available, "Pinned bytes and Graphviz runtime map match; approval still required")
                                : (ExternalToolAvailability.Blocked, "Graphviz runtime identity differs from trusted host pins");
                        }
                        else if (string.Equals(provider.Id, "circt", StringComparison.Ordinal))
                        {
                            bool matches = await CirctRuntimeMatchesAsync(provider, _circtRuntime!, token);
                            (availability, diagnostic) = matches
                                ? (ExternalToolAvailability.Available, "Pinned bytes and CIRCT runtime map match; approval still required")
                                : (ExternalToolAvailability.Blocked, "CIRCT runtime identity differs from trusted host pins");
                        }
                        else if (string.Equals(provider.Id, "circt-firtool", StringComparison.Ordinal))
                        {
                            bool matches = await CirctFirtoolRuntimeMatchesAsync(provider, _circtFirtoolRuntime!, token);
                            (availability, diagnostic) = matches
                                ? (ExternalToolAvailability.Available, "Pinned firtool bytes and separate runtime map match; approval still required")
                                : (ExternalToolAvailability.Blocked, "CIRCT firtool runtime identity differs from trusted host pins");
                        }
                        else if (string.Equals(provider.Id, "yosys", StringComparison.Ordinal))
                        {
                            YosysWindowsInstallation runtime = await YosysWindowsInstallation.CaptureAsync(
                                provider.AbsoluteExecutablePath, _yosysRuntime!.LibraryDirectory, token);
                            bool matches = runtime.FileSha256.Count == _yosysRuntime.FileSha256.Count &&
                                runtime.FileSha256.All(x => _yosysRuntime.FileSha256.TryGetValue(x.Key, out string? pin) &&
                                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                        Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                    Convert.FromHexString(runtime.IdentitySha256),
                                    Convert.FromHexString(_yosysRuntime.IdentitySha256));
                            (availability, diagnostic) = matches
                                ? (ExternalToolAvailability.Available, "Pinned bytes and Yosys runtime map match; approval still required")
                                : (ExternalToolAvailability.Blocked, "Yosys runtime identity differs from trusted host pins");
                        }
                        else if (string.Equals(provider.Id, "vvp", StringComparison.Ordinal))
                        {
                            VvpRuntimeProfile runtimeProfile = _hostSession!.VvpRuntime!;
                            VvpRuntimeSnapshot runtime = await VvpRuntimeSnapshot.CaptureAsync(
                                provider.AbsoluteExecutablePath, runtimeProfile.LibraryDirectory, token);
                            bool matches = runtime.FileSha256.Count == runtimeProfile.FileSha256.Count &&
                                runtime.FileSha256.All(x => runtimeProfile.FileSha256.TryGetValue(x.Key, out string? pin) &&
                                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                        Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                    Convert.FromHexString(runtime.IdentitySha256),
                                    Convert.FromHexString(runtimeProfile.IdentitySha256));
                            (availability, diagnostic) = matches
                                ? (ExternalToolAvailability.Available, "Pinned vvp runtime map matches; approval still required")
                                : (ExternalToolAvailability.Blocked, "vvp runtime identity differs from trusted host pins");
                        }
                        else if (string.Equals(provider.Id, "iverilog", StringComparison.Ordinal))
                        {
                            IverilogRuntimeProfile runtimeProfile = _hostSession!.IverilogRuntime!;
                            IverilogRuntimeSnapshot runtime = await IverilogRuntimeSnapshot.CaptureAsync(
                                provider.AbsoluteExecutablePath, token);
                            bool matches = runtime.FileSha256.Count == runtimeProfile.FileSha256.Count &&
                                runtime.FileSha256.All(x => runtimeProfile.FileSha256.TryGetValue(x.Key, out string? pin) &&
                                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                        Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                    Convert.FromHexString(runtime.IdentitySha256),
                                    Convert.FromHexString(runtimeProfile.IdentitySha256));
                            (availability, diagnostic) = matches
                                ? (ExternalToolAvailability.Available, "Pinned Icarus package support tree matches; approval still required")
                                : (ExternalToolAvailability.Blocked, "Icarus runtime identity differs from trusted host pins");
                        }
                        else if (string.Equals(provider.Id, "verilator", StringComparison.Ordinal))
                        {
                            VerilatorRuntimeProfile runtimeProfile = _hostSession!.VerilatorRuntime!;
                            VerilatorRuntimeSnapshot runtime = await VerilatorRuntimeSnapshot.CaptureAsync(
                                provider.AbsoluteExecutablePath, token);
                            bool matches = runtime.FileSha256.Count == runtimeProfile.FileSha256.Count &&
                                runtime.FileSha256.All(x => runtimeProfile.FileSha256.TryGetValue(x.Key, out string? pin) &&
                                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                        Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                    Convert.FromHexString(runtime.IdentitySha256),
                                    Convert.FromHexString(runtimeProfile.IdentitySha256));
                            (availability, diagnostic) = matches
                                ? (ExternalToolAvailability.Available, "Pinned Verilator suite DLL inventory matches; approval still required")
                                : (ExternalToolAvailability.Blocked, "Verilator runtime identity differs from trusted host pins");
                        }
                        else
                            (availability, diagnostic) = (ExternalToolAvailability.Available,
                                "Pinned bytes match; approval still required");
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                           ArgumentException or NotSupportedException or InvalidDataException or FormatException)
                {
                    (availability, diagnostic) = provider.Id switch
                    {
                        "graphviz" => (ExternalToolAvailability.Blocked, "Graphviz runtime unavailable or stale: " + ex.GetType().Name),
                        "circt" => (ExternalToolAvailability.Blocked, "CIRCT runtime unavailable or stale: " + ex.GetType().Name),
                        "yosys" => (ExternalToolAvailability.Blocked, "Yosys runtime unavailable or stale: " + ex.GetType().Name),
                        "vvp" => (ExternalToolAvailability.Blocked, "vvp runtime unavailable or stale: " + ex.GetType().Name),
                        "iverilog" => (ExternalToolAvailability.Blocked, "Icarus runtime unavailable or stale: " + ex.GetType().Name),
                        "verilator" => (ExternalToolAvailability.Blocked, "Verilator runtime unavailable or stale: " + ex.GetType().Name),
                        _ => (ExternalToolAvailability.Blocked, "Unsafe native executable or directory: " + ex.GetType().Name)
                    };
                }
            }
            lock (_sync)
            {
                if (_disposed || _revision != revision)
                    return Array.AsReadOnly(output.Select(x => x with {
                        Availability = ExternalToolAvailability.Blocked,
                        Diagnostic = "Stale workspace inspection discarded" }).ToArray());
                if (_disabled.Contains(c.CapabilityId))
                    (availability, diagnostic) = (ExternalToolAvailability.Blocked, "Disabled by user");
                _inspected[c.CapabilityId] = availability;
                ExternalToolConsent consent = _disabled.Contains(c.CapabilityId) ? ExternalToolConsent.Disabled :
                    _pending is { } pending && pending.Id == c.CapabilityId &&
                    pending.Revision == revision && pending.Expires > _time.GetUtcNow()
                        ? ExternalToolConsent.ApprovedOnce :
                    _revoked.Contains(c.CapabilityId) ? ExternalToolConsent.Revoked : ExternalToolConsent.None;
                output.Add(new(c.CapabilityId, c.ProviderId, c.CapabilityId,
                    availability, consent, provider?.VersionPin ?? c.ToolVersion,
                    provider?.ExecutableSha256, _runningCapability == c.CapabilityId,
                    revision, diagnostic));
            }
        }
        return Array.AsReadOnly(output.ToArray());
    }

    /// <summary>Pending local consent only; actual executor gate is called at Run gesture.</summary>
    public bool ApproveOnce(string capabilityId, long expectedRevision)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            if (expectedRevision != _revision || _workspace is null ||
                !_inspected.TryGetValue(capabilityId, out ExternalToolAvailability status) ||
                status != ExternalToolAvailability.Available || _disabled.Contains(capabilityId) ||
                _run is not null || _pending is { } p && p.Expires > _time.GetUtcNow())
                return false;
            _revoked.Remove(capabilityId);
            _pending = (capabilityId, _revision, _time.GetUtcNow().AddSeconds(60));
            return true;
        }
    }

    /// <summary>No caller-supplied argv, URL, timeout, binary, permission, or working directory.</summary>
    public async Task<ToolExecutionReceipt> RunApprovedAsync(string capabilityId, long expectedRevision,
        CancellationToken cancellationToken = default)
    {
        StudioToolRequest request;
        ApprovedToolAction action;
        ExternalCapabilityBinding? binding = null;
        ApprovedToolProvider? provider = null;
        CancellationTokenSource run;
        lock (_sync)
        {
            ThrowIfDisposed();
            if (_pending is not { } approval || approval.Id != capabilityId ||
                approval.Revision != expectedRevision || expectedRevision != _revision ||
                approval.Expires <= _time.GetUtcNow() || _disabled.Contains(capabilityId) ||
                _workspace is null || _run is not null ||
                !_inspected.TryGetValue(capabilityId, out ExternalToolAvailability status) ||
                status != ExternalToolAvailability.Available ||
                !_bindings.TryGetValue(capabilityId, out binding) ||
                !_registry.TryGet(binding.Capability.ProviderId, out provider) ||
                !provider.Actions.TryGetValue(binding.ActionId, out action!))
                return Denied(capabilityId, "Blocked: no fresh matching user approval");
            _pending = null; // Consume before any await.
            request = new(provider!.Id, action.ExactArguments, _workspace.TrustedWorkingDirectory,
                action.MaximumDuration);
            _runningCapability = capabilityId;
            _run = run = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        }
        GraphvizRuntimeProfile? graphvizRuntime = string.Equals(binding!.Capability.ProviderId,
            "graphviz", StringComparison.Ordinal) ? _graphvizRuntime : null;
        CirctRuntimeProfile? circtRuntime = string.Equals(binding.Capability.ProviderId,
            "circt", StringComparison.Ordinal) ? _circtRuntime : null;
        CirctFirtoolRuntimeProfile? circtFirtoolRuntime = string.Equals(binding.Capability.ProviderId,
            "circt-firtool", StringComparison.Ordinal) ? _circtFirtoolRuntime : null;
        try
        {
            run.Token.ThrowIfCancellationRequested();
            if (string.Equals(provider!.Id, "graphviz", StringComparison.Ordinal))
            {
                bool runtimeMatches = graphvizRuntime is not null &&
                    await GraphvizRuntimeMatchesAsync(provider!, graphvizRuntime, run.Token);
                if (!runtimeMatches)
                {
                    lock (_sync)
                    {
                        if (!_disposed && _revision == expectedRevision)
                            _inspected[capabilityId] = ExternalToolAvailability.Blocked;
                    }
                    return Denied(capabilityId, "Blocked: Graphviz runtime became stale after approval; no process was started");
                }
            }
            if (string.Equals(provider.Id, "circt", StringComparison.Ordinal))
            {
                bool runtimeMatches = circtRuntime is not null &&
                    await CirctRuntimeMatchesAsync(provider, circtRuntime, run.Token);
                if (!runtimeMatches)
                {
                    lock (_sync)
                    {
                        if (!_disposed && _revision == expectedRevision)
                            _inspected[capabilityId] = ExternalToolAvailability.Blocked;
                    }
                    return Denied(capabilityId, "Blocked: CIRCT runtime became stale after approval; no process was started");
                }

                if (_hostSession is null || !string.Equals(binding.ActionId, "version", StringComparison.Ordinal))
                    return Denied(capabilityId, "Blocked: CIRCT actions must use the shared exact-version probe");

                CirctVersionProbeReceipt probe = await new CirctVersionProbe(_hostSession)
                    .RunAsync(userApproved: true, run.Token);
                ToolExecutionReceipt circtReceipt = new(provider.Id, action.Id, probe.Status,
                    probe.Status == ToolRunStatus.CompletedUnqualified ? 0 : -1,
                    probe.ExecutableSha256, probe.InvocationSha256, null, null, null, false,
                    probe.Diagnostic, probe.CapturedOutput);
                return CompleteRun(capabilityId, expectedRevision, run, circtReceipt);
            }
            if (string.Equals(provider.Id, "circt-firtool", StringComparison.Ordinal))
            {
                bool runtimeMatches = circtFirtoolRuntime is not null &&
                    await CirctFirtoolRuntimeMatchesAsync(provider, circtFirtoolRuntime, run.Token);
                if (!runtimeMatches)
                {
                    lock (_sync)
                    {
                        if (!_disposed && _revision == expectedRevision)
                            _inspected[capabilityId] = ExternalToolAvailability.Blocked;
                    }
                    return Denied(capabilityId, "Blocked: CIRCT firtool runtime became stale after approval; no process was started");
                }

                if (_hostSession is null || !string.Equals(binding.ActionId, "version", StringComparison.Ordinal))
                    return Denied(capabilityId, "Blocked: CIRCT firtool actions must use the shared exact-version probe");

                CirctFirtoolVersionProbeReceipt probe = await new CirctFirtoolVersionProbe(_hostSession)
                    .RunAsync(userApproved: true, run.Token);
                ToolExecutionReceipt firtoolReceipt = new(provider.Id, action.Id, probe.Status,
                    probe.Status == ToolRunStatus.CompletedUnqualified ? 0 : -1,
                    probe.ExecutableSha256, probe.InvocationSha256, null, null, null, false,
                    probe.Diagnostic, probe.CapturedOutput);
                return CompleteRun(capabilityId, expectedRevision, run, firtoolReceipt);
            }
            if (string.Equals(provider.Id, "yosys", StringComparison.Ordinal))
            {
                if (_hostSession is null || !string.Equals(binding.ActionId, "version", StringComparison.Ordinal))
                    return Denied(capabilityId, "Blocked: Yosys actions must use the shared fixed version probe");
                YosysVersionProbeReceipt probe = await new YosysVersionProbe(_hostSession)
                    .RunAsync(userApproved: true, run.Token);
                ToolExecutionReceipt yosysReceipt = new(provider.Id, action.Id, probe.Status,
                    probe.Status == ToolRunStatus.CompletedUnqualified ? 0 : -1,
                    probe.ExecutableSha256, probe.InvocationSha256, null, null, null, false,
                    probe.Diagnostic, probe.CapturedOutput);
                return CompleteRun(capabilityId, expectedRevision, run, yosysReceipt);
            }
            if (string.Equals(provider.Id, "vvp", StringComparison.Ordinal))
            {
                if (_hostSession is null || !string.Equals(binding.ActionId, "version", StringComparison.Ordinal))
                    return Denied(capabilityId, "Blocked: vvp actions must use the shared fixed version probe");
                VvpVersionProbeReceipt probe = await new VvpVersionProbe(_hostSession)
                    .RunAsync(userApproved: true, run.Token);
                ToolExecutionReceipt vvpReceipt = new(provider.Id, action.Id, probe.Status,
                    probe.Status == ToolRunStatus.CompletedUnqualified ? 0 : -1,
                    probe.ExecutableSha256, probe.InvocationSha256, null, null, null, false,
                    probe.Diagnostic, probe.CapturedOutput);
                return CompleteRun(capabilityId, expectedRevision, run, vvpReceipt);
            }
            if (string.Equals(provider.Id, "iverilog", StringComparison.Ordinal))
            {
                if (_hostSession is null || !string.Equals(binding.ActionId, "version", StringComparison.Ordinal))
                    return Denied(capabilityId, "Blocked: Icarus actions must use the shared fixed version probe");
                IverilogVersionProbeReceipt probe = await new IverilogVersionProbe(_hostSession)
                    .RunAsync(userApproved: true, run.Token);
                ToolExecutionReceipt iverilogReceipt = new(provider.Id, action.Id, probe.Status,
                    probe.Status == ToolRunStatus.CompletedUnqualified ? 0 : -1,
                    probe.ExecutableSha256, probe.InvocationSha256, null, null, null, false,
                    probe.Diagnostic, probe.CapturedOutput);
                return CompleteRun(capabilityId, expectedRevision, run, iverilogReceipt);
            }
            if (string.Equals(provider.Id, "verilator", StringComparison.Ordinal))
            {
                if (_hostSession is null || !string.Equals(binding.ActionId, "version", StringComparison.Ordinal))
                    return Denied(capabilityId, "Blocked: Verilator actions must use the shared fixed version probe");
                VerilatorVersionProbeReceipt probe = await new VerilatorVersionProbe(_hostSession)
                    .RunAsync(userApproved: true, run.Token);
                ToolExecutionReceipt verilatorReceipt = new(provider.Id, action.Id, probe.Status,
                    probe.Status == ToolRunStatus.CompletedUnqualified ? 0 : -1,
                    probe.ExecutableSha256, probe.InvocationSha256, null, null, null, false,
                    probe.Diagnostic, probe.CapturedOutput);
                return CompleteRun(capabilityId, expectedRevision, run, verilatorReceipt);
            }
            if (string.Equals(provider.Id, "slang-server", StringComparison.Ordinal))
            {
                if (_hostSession is null || !string.Equals(binding.ActionId, "version", StringComparison.Ordinal))
                    return Denied(capabilityId, "Blocked: slang-server actions must use the shared fixed version probe");
                SlangVersionProbeReceipt probe = await new SlangVersionProbe(_hostSession)
                    .RunAsync(userApproved: true, run.Token);
                ToolExecutionReceipt slangReceipt = new(provider.Id, action.Id, probe.Status,
                    probe.Status == ToolRunStatus.CompletedUnqualified ? 0 : -1,
                    probe.ExecutableSha256, probe.InvocationSha256, null, null, null, false,
                    probe.Diagnostic, probe.CapturedOutput);
                return CompleteRun(capabilityId, expectedRevision, run, slangReceipt);
            }
            if (string.Equals(provider.Id, VeribleLint.Id, StringComparison.Ordinal) ||
                string.Equals(provider.Id, VeribleFormat.Id, StringComparison.Ordinal))
            {
                if (_hostSession is null || !string.Equals(binding.ActionId, "version", StringComparison.Ordinal))
                    return Denied(capabilityId, "Blocked: Verible actions must use the shared fixed version probe");
                VeribleVersionProbeReceipt probe = await new VeribleVersionProbe(_hostSession)
                    .RunAsync(provider.Id, userApproved: true, token: run.Token);
                ToolExecutionReceipt veribleReceipt = new(provider.Id, action.Id, probe.Status,
                    probe.Status == ToolRunStatus.CompletedUnqualified ? 0 : -1,
                    probe.ExecutableSha256, probe.InvocationSha256, null, null, null, false,
                    probe.Diagnostic, probe.CapturedOutput);
                return CompleteRun(capabilityId, expectedRevision, run, veribleReceipt);
            }
            if (string.Equals(provider.Id, "gtkwave", StringComparison.Ordinal))
                return Denied(capabilityId, "Blocked: GTKWave viewer actions must use GtkWaveApprovedHandoff");
            _bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt receipt = await _bridge.Executor.RunDetailedAsync(request, run.Token);
            return CompleteRun(capabilityId, expectedRevision, run, receipt);
        }
        catch (OperationCanceledException)
        {
            return CompleteRun(capabilityId, expectedRevision, run,
                Cancelled(capabilityId, action!.Id, "Cancelled: operation was cancelled."));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return Denied(capabilityId, "Blocked: existing approval gate rejected invocation");
        }
        finally
        {
            lock (_sync)
            {
                if (ReferenceEquals(_run, run)) { _run = null; _runningCapability = null; }
            }
            run.Dispose();
        }
    }

    public void Cancel()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _run?.Cancel();
            _pending = null;
        }
    }

    private ExternalCapabilityBinding RequireBinding(string id) =>
        _bindings.TryGetValue(id, out ExternalCapabilityBinding? binding) ? binding :
            throw new ArgumentOutOfRangeException(nameof(id));

    // File.Exists hides access errors and dangling links. Distinguish missing entries
    // from hostile/unreadable entries before reporting NotInstalled.
    private static bool MissingExecutable(string path)
    {
        try { _ = File.GetAttributes(path); return false; }
        catch (FileNotFoundException)
        {
            return new FileInfo(path).LinkTarget is null;
        }
        catch (DirectoryNotFoundException) { return true; }
    }

    private static async Task<bool> GraphvizRuntimeMatchesAsync(ApprovedToolProvider provider,
        GraphvizRuntimeProfile runtimeProfile, CancellationToken token)
    {
        try
        {
            GraphvizRuntimeSnapshot current = await GraphvizRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, runtimeProfile.PluginDirectory, token);
            return current.FileSha256.Count == runtimeProfile.FileSha256.Count &&
                current.FileSha256.All(x => runtimeProfile.FileSha256.TryGetValue(x.Key, out string? pin) &&
                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                runtimeProfile.FileSha256.TryGetValue("bin/dot.exe", out string? dotHash) &&
                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(dotHash), Convert.FromHexString(provider.ExecutableSha256)) &&
                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(current.IdentitySha256),
                    Convert.FromHexString(runtimeProfile.IdentitySha256));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   ArgumentException or NotSupportedException or FormatException or System.Security.SecurityException)
        { return false; }
    }

    private static async Task<bool> CirctRuntimeMatchesAsync(ApprovedToolProvider provider,
        CirctRuntimeProfile runtimeProfile, CancellationToken token)
    {
        try
        {
            CirctRuntimeSnapshot current = await CirctRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, runtimeProfile.LibraryDirectory, token);
            return current.FileSha256.Count == runtimeProfile.FileSha256.Count &&
                current.FileSha256.All(x => runtimeProfile.FileSha256.TryGetValue(x.Key, out string? pin) &&
                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                runtimeProfile.FileSha256.TryGetValue("circt-opt.exe", out string? executableHash) &&
                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(executableHash), Convert.FromHexString(provider.ExecutableSha256)) &&
                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(current.IdentitySha256), Convert.FromHexString(runtimeProfile.IdentitySha256));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   ArgumentException or NotSupportedException or FormatException or System.Security.SecurityException)
        { return false; }
    }

    private static async Task<bool> CirctFirtoolRuntimeMatchesAsync(ApprovedToolProvider provider,
        CirctFirtoolRuntimeProfile runtimeProfile, CancellationToken token)
    {
        try
        {
            CirctFirtoolRuntimeSnapshot current = await CirctFirtoolRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, runtimeProfile.LibraryDirectory, token);
            return current.FileSha256.Count == runtimeProfile.FileSha256.Count &&
                current.FileSha256.All(x => runtimeProfile.FileSha256.TryGetValue(x.Key, out string? pin) &&
                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        Convert.FromHexString(pin), Convert.FromHexString(x.Value))) &&
                runtimeProfile.FileSha256.TryGetValue("firtool.exe", out string? executableHash) &&
                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(executableHash), Convert.FromHexString(provider.ExecutableSha256)) &&
                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(current.IdentitySha256), Convert.FromHexString(runtimeProfile.IdentitySha256));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   ArgumentException or NotSupportedException or FormatException or System.Security.SecurityException)
        { return false; }
    }

    private static bool MatchesOs(string os) => os.ToLowerInvariant() switch
    {
        "windows" => OperatingSystem.IsWindows(),
        "linux" => OperatingSystem.IsLinux(),
        "macos" => OperatingSystem.IsMacOS(),
        _ => false
    };

    private static bool MatchesWorkspace(ExternalCapabilityBinding binding,
        ExternalWorkspaceBinding? workspace) =>
        workspace is not null &&
        (binding.RequiredWorkspaceCapability is null ||
         workspace.Capabilities.Contains(binding.RequiredWorkspaceCapability)) &&
        (binding.RequiredArtifactRole is null ||
         workspace.ArtifactVersions.TryGetValue(binding.RequiredArtifactRole, out string? version) &&
         string.Equals(version, binding.RequiredFormatVersion, StringComparison.Ordinal));

    private static ToolExecutionReceipt Denied(string id, string reason) =>
        new(id, "", ToolRunStatus.Blocked, -1, null, null, null, null, null, false, reason);

    private ToolExecutionReceipt CompleteRun(string id, long expectedRevision,
        CancellationTokenSource run, ToolExecutionReceipt receipt)
    {
        lock (_sync)
        {
            if (_disposed || expectedRevision != _revision)
                return Denied(id, "Blocked: revoked or stale workspace result");
            if (run.IsCancellationRequested)
                return receipt with
                {
                    Status = ToolRunStatus.Cancelled,
                    ExitCode = -1,
                    CapturedStdoutSha256 = null,
                    CapturedStderrSha256 = null,
                    ArtifactSha256 = null,
                    OutputTruncated = false,
                    Diagnostic = "Cancelled: user cancelled the approved action.",
                    CapturedStdout = "",
                    CapturedStderr = "",
                    StartedAndRunning = false
                };
            return receipt;
        }
    }

    private static ToolExecutionReceipt Cancelled(string id, string actionId, string reason) =>
        new(id, actionId, ToolRunStatus.Cancelled, -1, null, null, null, null, null, false, reason);

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            _run?.Cancel();
            _pending = null;
            _inspected.Clear();
            ++_revision;
        }
    }
}
