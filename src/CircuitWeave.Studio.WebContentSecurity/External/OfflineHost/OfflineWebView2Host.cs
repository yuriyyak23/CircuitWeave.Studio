// SPDX-License-Identifier: GPL-3.0-only
// Late-bound adapter: this portable net11 library cannot reference the Windows-only
// WinUI/WebView2 SDK without a forbidden csproj change. No project-supplied type
// or arbitrary plugin is accepted: the CoreWebView2 runtime identity is checked.
using System.Reflection;
using System.Security.Cryptography;
using CircuitWeave.Studio.WebContentSecurity.External;

namespace CircuitWeave.Studio.WebContentSecurity.External.OfflineHost;

/// <summary>
/// Installs WebView2 deny-by-default hooks BEFORE its first navigation. Only
/// attach to an un-navigated CoreWebView2 on the WinUI UI thread, after consent.
/// Unsupported SDK/settings fail attachment. This is not a tool executor.
/// </summary>
public sealed class OfflineWebView2Host : IDisposable
{
    private readonly object _core;
    private readonly OfflineViewerSession _session;
    private readonly Func<string> _currentSnapshotDigest;
    private readonly Action<ExternalEmbeddedViewerSelection> _onSelection;
    private readonly List<(EventInfo Event, Delegate Handler)> _subscriptions = [];
    private bool _disposed;

    private OfflineWebView2Host(object core, OfflineViewerSession session,
        Func<string> currentSnapshotDigest,
        Action<ExternalEmbeddedViewerSelection> onSelection)
    {
        _core = core;
        _session = session;
        _currentSnapshotDigest = currentSnapshotDigest;
        _onSelection = onSelection;
    }

    /// <param name="approvedSdkAssemblySha256">
    /// SHA-256 of the trusted deployed Microsoft.Web.WebView2.Core.dll (not a
    /// digest supplied by project contents). An unknown hash blocks launch.
    /// </param>
    /// <param name="approvedBrowserVersion">
    /// Exact version string of the permitted installed WebView2 Runtime.
    /// This is not a SHA-256 attestation of the Chromium executable.
    /// </param>
    public static OfflineWebView2Host Attach(
        object coreWebView2, OfflineViewerSession session,
        Func<string> currentSnapshotDigest,
        Action<ExternalEmbeddedViewerSelection> onSelection,
        string approvedSdkAssemblySha256, string approvedBrowserVersion,
        bool explicitUserApproval)
    {
        ArgumentNullException.ThrowIfNull(coreWebView2);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(currentSnapshotDigest);
        ArgumentNullException.ThrowIfNull(onSelection);
        if (!explicitUserApproval || !session.IsActive)
            throw new InvalidOperationException("Viewer launch requires current user approval.");
        var type = coreWebView2.GetType();
        var assembly = type.Assembly;
        if (type.FullName != "Microsoft.Web.WebView2.Core.CoreWebView2" ||
            assembly.GetName().Name != "Microsoft.Web.WebView2.Core")
            throw new NotSupportedException("Only the actual Microsoft WebView2 Core SDK is permitted.");
        if (!IsLowerSha256(approvedSdkAssemblySha256) ||
            string.IsNullOrWhiteSpace(assembly.Location) ||
            !File.Exists(assembly.Location) ||
            !string.Equals(HashFile(assembly.Location), approvedSdkAssemblySha256,
                StringComparison.Ordinal))
            throw new InvalidOperationException("WebView2 SDK binary is not pinned/attested.");
        var environment = Read(coreWebView2, "Environment");
        if (string.IsNullOrWhiteSpace(approvedBrowserVersion) ||
            !string.Equals(Read(environment, "BrowserVersionString") as string,
                approvedBrowserVersion, StringComparison.Ordinal))
            throw new InvalidOperationException("WebView2 Runtime version is not approved.");
        // A persistent/shared profile can retain service-worker, cache and origin
        // state across projects. Require an off-the-record profile *named for this
        // exact session* before installing any handlers or navigating.
        if (!HasApprovedProfile(Read(coreWebView2, "Profile"), session.RequiredProfileName))
            throw new InvalidOperationException("WebView2 needs an isolated session-bound InPrivate profile.");
        var previousSource = coreWebView2.GetType().GetProperty("Source")?.GetValue(coreWebView2) as string;
        if (previousSource is not null && previousSource != "" &&
            previousSource != "about:blank")
            throw new InvalidOperationException("A previously navigated WebView2 cannot be attached.");
        if (!string.Equals(currentSnapshotDigest(), session.SnapshotDigest,
                StringComparison.Ordinal))
            throw new InvalidOperationException("Stale viewer snapshot.");

        var host = new OfflineWebView2Host(coreWebView2, session,
            currentSnapshotDigest, onSelection);
        try
        {
            host.Configure();
            return host;
        }
        catch
        {
            host.Dispose();
            throw;
        }
    }

    /// <summary>Only callable on an attached, explicitly approved host.</summary>
    public void NavigateApproved()
    {
        if (_disposed || !_session.AllowsTopLevelNavigation(_session.EntryUrl) ||
            _currentSnapshotDigest() != _session.SnapshotDigest)
            throw new InvalidOperationException("Inactive or stale offline host.");
        Invoke(_core, "Navigate", _session.EntryUrl);
    }

    private void Configure()
    {
        var settings = Read(_core, "Settings");
        foreach (var key in new[]
        {
            "AreDevToolsEnabled", "AreDefaultContextMenusEnabled",
            "AreDefaultScriptDialogsEnabled", "AreHostObjectsAllowed",
            "IsStatusBarEnabled", "IsBuiltInErrorPageEnabled",
            "IsZoomControlEnabled", "IsPasswordAutosaveEnabled",
            "IsGeneralAutofillEnabled", "AreBrowserAcceleratorKeysEnabled",
            "IsPinchZoomEnabled", "IsSwipeNavigationEnabled"
        })
            Write(settings, key, false);

        // The first-party selection script is the only execution permitted.
        Write(settings, "IsScriptEnabled", true);
        Write(settings, "IsWebMessageEnabled", true);

        // Intercept ALL resource kinds, including remote/external requests.
        var method = _core.GetType().GetMethods().SingleOrDefault(x =>
            x.Name == "AddWebResourceRequestedFilter" &&
            x.GetParameters().Length == 2);
        if (method is null) throw new NotSupportedException("Missing deny-all resource filter.");
        var contextType = method.GetParameters()[1].ParameterType;
        InvokeMethod(_core, method, "*", Enum.Parse(contextType, "All"));

        Subscribe("WebResourceRequested", nameof(OnWebResourceRequested));
        Subscribe("NavigationStarting", nameof(OnNavigationStarting));
        Subscribe("FrameNavigationStarting", nameof(OnFrameNavigationStarting));
        Subscribe("NewWindowRequested", nameof(OnNewWindowRequested));
        Subscribe("DownloadStarting", nameof(OnDownloadStarting));
        Subscribe("PermissionRequested", nameof(OnPermissionRequested));
        Subscribe("WebMessageReceived", nameof(OnWebMessageReceived));
        Subscribe("ProcessFailed", nameof(OnProcessFailed));
    }

    private void Subscribe(string eventName, string methodName)
    {
        var info = _core.GetType().GetEvent(eventName) ??
            throw new NotSupportedException("Missing WebView2 safety event: " + eventName);
        var method = GetType().GetMethod(methodName,
            BindingFlags.Instance | BindingFlags.NonPublic) ??
            throw new MissingMethodException(methodName);
        var handler = Delegate.CreateDelegate(info.EventHandlerType!, this, method);
        info.AddEventHandler(_core, handler);
        _subscriptions.Add((info, handler));
    }

    private void OnNavigationStarting(object? sender, object args)
    {
        // Always cancel first. A malicious/unexpected navigation revokes the host.
        Write(args, "Cancel", true);
        try
        {
            var url = Read(args, "Uri") as string;
            if (!_disposed && _session.AllowsTopLevelNavigation(url) &&
                _currentSnapshotDigest() == _session.SnapshotDigest)
            {
                Write(args, "Cancel", false);
                return;
            }
        }
        catch { /* cancellation is already installed */ }
        _session.Close();
        Stop();
    }

    private void OnFrameNavigationStarting(object? sender, object args) =>
        Write(args, "Cancel", true);

    private void OnNewWindowRequested(object? sender, object args) =>
        Write(args, "Handled", true);

    private void OnDownloadStarting(object? sender, object args) =>
        Write(args, "Cancel", true);

    private void OnPermissionRequested(object? sender, object args)
    {
        try
        {
            var property = args.GetType().GetProperty("State") ??
                throw new NotSupportedException("Cannot deny WebView2 permissions.");
            property.SetValue(args, Enum.Parse(property.PropertyType, "Deny"));
        }
        catch
        {
            _session.Close();
            Stop();
            // Still blocked for release until real Chromium permission E2E.
        }
    }

    private void OnWebResourceRequested(object? sender, object args)
    {
        var denied = OfflineWebResponse.Denied();
        try
        {
            // Install the denial before inspecting any untrusted request data.
            AssignResponse(args, denied);
            if (_disposed || !_session.IsActive) return;
            var request = Read(args, "Request");
            var url = Read(request, "Uri") as string;
            var method = Read(request, "Method") as string;
            var response = _session.Respond(url, method);
            if (response.Allowed && !_disposed && _session.IsActive &&
                _currentSnapshotDigest() == _session.SnapshotDigest)
                AssignResponse(args, response);
        }
        catch
        {
            _session.Close();
            // If response construction failed, attempt denial again and stop.
            // No claim of network isolation on native callback failure without E2E.
            try { AssignResponse(args, denied); } catch { /* native API unavailable */ }
            Stop();
        }
    }

    private void AssignResponse(object args, OfflineWebResponse response)
    {
        var environment = Read(_core, "Environment");
        var method = environment.GetType().GetMethods().SingleOrDefault(x =>
            x.Name == "CreateWebResourceResponse" &&
            x.GetParameters().Length == 4) ??
            throw new NotSupportedException("Cannot create an isolated WebView2 response.");
        var native = InvokeMethod(environment, method,
            response.OpenBody(), response.StatusCode,
            response.Allowed ? "OK" : "Forbidden", response.Headers);
        Write(args, "Response", native);
    }

    private void OnWebMessageReceived(object? sender, object args)
    {
        if (_disposed) return;
        try
        {
            var source = Read(args, "Source") as string;
            var json = Read(args, "WebMessageAsJson") as string;
            if (_session.TryReceiveSelection(source, json,
                    _currentSnapshotDigest(), out var selection) &&
                selection is not null && !_disposed && _session.IsActive &&
                _currentSnapshotDigest() == _session.SnapshotDigest)
                _onSelection(selection);
        }
        catch
        {
            // A malformed browser message or a consumer error never grants access.
        }
    }

    private void OnProcessFailed(object? sender, object args)
    {
        _session.Close();
        Stop();
    }

    /// <summary>
    /// Portable admission check for a session-specific InPrivate profile.
    /// True here is NOT sufficient to admit a WebView2: Attach also requires
    /// actual SDK type, binary SHA-256, runtime version and UI consent.
    /// </summary>
    public static bool HasApprovedProfile(object? profile, string requiredName)
    {
        if (profile is null || string.IsNullOrEmpty(requiredName))
            return false;
        try
        {
            var type = profile.GetType();
            return type.GetProperty("IsInPrivateModeEnabled")?.GetValue(profile) is true &&
                   string.Equals(type.GetProperty("ProfileName")?.GetValue(profile) as string,
                       requiredName, StringComparison.Ordinal);
        }
        catch { return false; }
    }

    private static object Read(object instance, string name) =>
        instance.GetType().GetProperty(name)?.GetValue(instance) ??
        throw new NotSupportedException("Missing WebView2 property: " + name);

    private static void Write(object instance, string name, object? value)
    {
        var property = instance.GetType().GetProperty(name);
        if (property?.CanWrite != true)
            throw new NotSupportedException("Missing writable WebView2 property: " + name);
        property.SetValue(instance, value);
    }

    private static object? InvokeMethod(object instance, MethodInfo method,
        params object?[] args) => method.Invoke(instance, args);

    private static void Invoke(object instance, string name, params object?[] args)
    {
        var method = instance.GetType().GetMethod(name) ??
            throw new NotSupportedException("Missing WebView2 method: " + name);
        method.Invoke(instance, args);
    }

    private static bool IsLowerSha256(string? value) =>
        value is { Length: 64 } && value.All(c =>
            c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private void Stop()
    {
        try { _core.GetType().GetMethod("Stop")?.Invoke(_core, null); }
        catch { /* caller must dispose the WinUI control on the UI thread */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _session.Close();
        Stop();
        foreach (var (info, handler) in _subscriptions)
        {
            try { info.RemoveEventHandler(_core, handler); }
            catch { /* host owner still must close/dispose the WebView2 control */ }
        }
        _subscriptions.Clear();
    }
}
