using System.Text.Json;
using CircuitWeave.Studio.RtlSource.External;

namespace CircuitWeave.Studio.RtlSource.External.Lsp;

/// <summary>
/// Read-only LSP client for a preauthorized stdio stream. The caller MUST hold an explicit,
/// single-use ApprovedToolBridge grant and an independently OS-confined server process.
/// No process is started here. Outputs remain UNQUALIFIED parser observations.
/// </summary>
public sealed class SlangLspClient : IExternalHdlLanguageService, IExternalHdlDiagnosticSource
{
    private readonly PinnedHdlWorkspace _workspace;
    private readonly IHdlCurrentSourceProbe _probe;
    private readonly BoundedLspWire _wire;
    private readonly string _toolVersion;
    private readonly string _rulesetSha256;
    private readonly bool _requireServerVersion;
    private readonly bool _acceptVersionlessDiagnostics;
    private readonly bool _announceSavedSnapshot;
    private readonly SemaphoreSlim _serial = new(1, 1);
    private readonly List<HdlExternalDiagnostic> _diagnostics = new();
    private bool _initialized;
    private bool _poisoned;
    private int _nextId;
    private CancellationToken? _idleLifetime;
    private Task<JsonDocument>? _pendingRead;

    public SlangLspClient(PinnedHdlWorkspace workspace, IHdlCurrentSourceProbe probe,
        BoundedLspWire wire, string pinnedToolVersion, string executableSha256,
        string diagnosticRulesetSha256, bool requireServerVersion = false,
        bool acceptVersionlessDiagnostics = false, bool announceSavedSnapshot = false)
    {
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _wire = wire ?? throw new ArgumentNullException(nameof(wire));
        if (string.IsNullOrWhiteSpace(pinnedToolVersion) || pinnedToolVersion.Length > 128 ||
            !PinnedHdlWorkspace.IsDigest(executableSha256) ||
            !PinnedHdlWorkspace.IsDigest(diagnosticRulesetSha256))
            throw new ArgumentException("An externally checked version and native executable pin are required.");
        _toolVersion = pinnedToolVersion;
        _rulesetSha256 = diagnosticRulesetSha256.ToLowerInvariant();
        _requireServerVersion = requireServerVersion;
        _acceptVersionlessDiagnostics = acceptVersionlessDiagnostics;
        _announceSavedSnapshot = announceSavedSnapshot;
        // Caller-owned strings are labels, never approval or hardware proof.
    }

    public Task<IReadOnlyList<HdlExternalLocation>> FindDefinitionsAsync(
        HdlSourceSnapshot source, HdlExternalLocation from, CancellationToken cancellationToken) =>
        NavigateAsync(source, from, "textDocument/definition", cancellationToken);

    public Task<IReadOnlyList<HdlExternalLocation>> FindReferencesAsync(
        HdlSourceSnapshot source, HdlExternalLocation from, CancellationToken cancellationToken) =>
        NavigateAsync(source, from, "textDocument/references", cancellationToken);

    private async Task<IReadOnlyList<HdlExternalLocation>> NavigateAsync(
        HdlSourceSnapshot source, HdlExternalLocation origin, string method,
        CancellationToken cancellationToken)
    {
        await _serial.WaitAsync(cancellationToken);
        try
        {
            EnsureUsable();
            _workspace.CheckIdentity(source);
            HdlPinnedFile file = _workspace.CheckOrigin(origin);
            await _workspace.RequireCurrentAsync(_probe, cancellationToken);
            await EnsureInitializedAsync(cancellationToken);
            var position = new { line = origin.Line - 1, character = origin.Column - 1 };
            object parameters = method == "textDocument/references"
                ? (object)new { textDocument = new { uri = file.FileUri }, position,
                    context = new { includeDeclaration = true } }
                : new { textDocument = new { uri = file.FileUri }, position };
            JsonElement result = await CallAsync(method, parameters, cancellationToken);
            HdlExternalLocation[] mapped = ParseLocations(result);
            await _workspace.RequireCurrentAsync(_probe, cancellationToken);
            return Array.AsReadOnly(mapped);
        }
        catch
        {
            _poisoned = true; // Fail closed even for malformed JSON element types or coordinates.
            throw;
        }
        finally { _serial.Release(); }
    }

    /// <summary>
    /// Only already observed push diagnostics. Versionless findings are returned only
    /// when explicitly enabled by a host using a fresh confined immutable stage.
    /// An empty result does not establish a clean analysis.
    /// </summary>
    public async Task<IReadOnlyList<HdlExternalDiagnostic>> InspectAsync(
        HdlSourceSnapshot source, string RulesetDigest, CancellationToken cancellationToken)
    {
        await _serial.WaitAsync(cancellationToken);
        try
        {
            EnsureUsable();
            _workspace.CheckIdentity(source);
            if (!PinnedHdlWorkspace.IsDigest(RulesetDigest) ||
                !string.Equals(RulesetDigest, _rulesetSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Diagnostic ruleset is missing or differs from the pinned session.");
            await _workspace.RequireCurrentAsync(_probe, cancellationToken);
            await EnsureInitializedAsync(cancellationToken);
            await _workspace.RequireCurrentAsync(_probe, cancellationToken);
            return Array.AsReadOnly(_diagnostics.ToArray());
        }
        catch
        {
            _poisoned = true;
            throw;
        }
        finally { _serial.Release(); }
    }

    /// <summary>Requests bounded document symbols and returns diagnostics observed
    /// before its response. Delivery may continue after the response; this is not a clean bill of health.</summary>
    public async Task<IReadOnlyList<HdlExternalDiagnostic>> RefreshDiagnosticsAsync(
        HdlSourceSnapshot source, HdlExternalLocation origin, string rulesetDigest, CancellationToken cancellationToken)
    {
        await _serial.WaitAsync(cancellationToken);
        try
        {
            EnsureUsable();
            _workspace.CheckIdentity(source);
            HdlPinnedFile file = _workspace.CheckOrigin(origin);
            if (!PinnedHdlWorkspace.IsDigest(rulesetDigest) ||
                !string.Equals(rulesetDigest, _rulesetSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Diagnostic ruleset is missing or differs from the pinned session.");
            await _workspace.RequireCurrentAsync(_probe, cancellationToken);
            await EnsureInitializedAsync(cancellationToken);
            _ = await CallAsync("textDocument/documentSymbol", new { textDocument = new { uri = file.FileUri } }, cancellationToken);
            await _workspace.RequireCurrentAsync(_probe, cancellationToken);
            return Array.AsReadOnly(_diagnostics.ToArray());
        }
        catch { _poisoned = true; throw; }
        finally { _serial.Release(); }
    }

    /// <summary>Prompt observations for each selected document; asynchronous delivery can continue afterwards.</summary>
    public async Task<IReadOnlyList<HdlExternalDiagnostic>> RefreshAllDiagnosticsAsync(
        HdlSourceSnapshot source, string rulesetDigest, CancellationToken cancellationToken)
    {
        await _serial.WaitAsync(cancellationToken);
        try
        {
            EnsureUsable();
            _workspace.CheckIdentity(source);
            if (!PinnedHdlWorkspace.IsDigest(rulesetDigest) ||
                !string.Equals(rulesetDigest, _rulesetSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Diagnostic ruleset is missing or differs from the pinned session.");
            await _workspace.RequireCurrentAsync(_probe, cancellationToken);
            await EnsureInitializedAsync(cancellationToken);
            foreach (HdlPinnedFile file in _workspace.Files)
                _ = await CallAsync("textDocument/documentSymbol", new { textDocument = new { uri = file.FileUri } }, cancellationToken);
            await _workspace.RequireCurrentAsync(_probe, cancellationToken);
            return Array.AsReadOnly(_diagnostics.ToArray());
        }
        catch { _poisoned = true; throw; }
        finally { _serial.Release(); }
    }

    /// <summary>Initialize once before an explicitly approved persistent session becomes ready.</summary>
    public async Task InitializePersistentAsync(CancellationToken token)
    {
        await _serial.WaitAsync(token);
        try
        {
            EnsureUsable();
            await _workspace.RequireCurrentAsync(_probe, token);
            await EnsureInitializedAsync(token);
            await _workspace.RequireCurrentAsync(_probe, token);
            _idleLifetime = token;
        }
        catch { _poisoned = true; throw; }
        finally { _serial.Release(); }
    }

    /// <summary>One shared read is retained when an idle session receives a query.</summary>
    public Task WaitForServerInputAsync()
    {
        EnsureUsable();
        if (_idleLifetime is null) throw new InvalidOperationException("Persistent LSP session is not initialized.");
        return _pendingRead ??= _wire.ReadAsync(_idleLifetime.Value);
    }

    public async Task<bool> ProcessIdleInputAsync(CancellationToken token)
    {
        await _serial.WaitAsync(token);
        try
        {
            EnsureUsable();
            using JsonDocument message = await TakeNextMessageAsync(token);
            JsonElement root = message.RootElement;
            if (!root.TryGetProperty("method", out JsonElement method) || method.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Unexpected LSP response while idle.");
            return await WithDeadlineAsync(ct => HandleServerMethodAsync(root, method.GetString()!, ct), token);
        }
        catch { _poisoned = true; throw; }
        finally { _serial.Release(); }
    }

    private async Task<JsonDocument> TakeNextMessageAsync(CancellationToken token)
    {
        if (_idleLifetime is null) return await _wire.ReadAsync(token);
        Task<JsonDocument> pending = _pendingRead ??= _wire.ReadAsync(_idleLifetime.Value);
        JsonDocument result = await pending.WaitAsync(token);
        _pendingRead = null;
        return result;
    }

    private async Task<bool> HandleServerMethodAsync(JsonElement root, string name, CancellationToken token)
    {
        if (root.TryGetProperty("id", out JsonElement serverId))
        {
            await _wire.SendAsync(new { jsonrpc = "2.0", id = serverId.Clone(),
                error = new { code = -32601, message = "EXT01 refuses all server requests" } }, token);
            return false;
        }
        if (name != "textDocument/publishDiagnostics") return false;
        if (!root.TryGetProperty("params", out JsonElement parameters))
            throw new InvalidDataException("Missing diagnostics parameters.");
        CaptureDiagnostics(parameters);
        return true;
    }

    private void EnsureUsable()
    {
        if (_poisoned) throw new InvalidDataException("LSP stream poisoned; new explicit approval required.");
    }

    private async Task EnsureInitializedAsync(CancellationToken ct)
    {
        if (_initialized) return;
        // Only text sync, references and definition; no executeCommand, configuration, edits,
        // workspace folders, diagnostics pull, dynamic registration or applyEdit support.
        JsonElement initializeResult = await CallAsync("initialize", new
        {
            processId = (int?)null,
            // Keep the pinned directory identity unchanged; slang-server passes rootUri
            // to current_path(), which can reject a trailing separator in a sandbox.
            rootUri = _workspace.RootUri.TrimEnd('/'),
            capabilities = new
            {
                general = new { positionEncodings = new[] { "utf-16" } },
                textDocument = new
                {
                    definition = new { dynamicRegistration = false, linkSupport = true },
                    references = new { dynamicRegistration = false },
                    synchronization = new { dynamicRegistration = false, didSave = false }
                },
                workspace = new { applyEdit = false, executeCommand = new { dynamicRegistration = false },
                    workspaceEdit = new { documentChanges = false } }
            },
            workspaceFolders = (object?)null,
            // A hint, not a slang-server configuration contract. The server must be confined and
            // separately provisioned with the exact ext01.f/server.json data from the host.
            initializationOptions = new { circuitWeaveReadOnlySnapshot = _workspace.Source.SnapshotDigest }
        }, ct, maxServerFrames: 256);
        if (initializeResult.ValueKind != JsonValueKind.Object ||
            !initializeResult.TryGetProperty("capabilities", out JsonElement capabilities) ||
            capabilities.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("LSP initialization did not return capabilities.");
        if (_requireServerVersion &&
            (!initializeResult.TryGetProperty("serverInfo", out JsonElement serverInfo) ||
             serverInfo.ValueKind != JsonValueKind.Object ||
             !serverInfo.TryGetProperty("name", out JsonElement name) ||
             name.ValueKind != JsonValueKind.String || name.GetString() != "slang-server" ||
             !serverInfo.TryGetProperty("version", out JsonElement version) ||
             version.ValueKind != JsonValueKind.String ||
             version.GetString()?.Trim() != _toolVersion))
            throw new InvalidDataException("LSP server identity or version differs from the configured pin.");
        if (capabilities.TryGetProperty("positionEncoding", out JsonElement positionEncoding) &&
            (positionEncoding.ValueKind != JsonValueKind.String ||
             positionEncoding.GetString() != "utf-16"))
            throw new InvalidDataException("LSP server did not agree on UTF-16 coordinates.");
        bool supportsSymbols = capabilities.TryGetProperty("documentSymbolProvider", out JsonElement symbols) &&
            (symbols.ValueKind == JsonValueKind.True || symbols.ValueKind == JsonValueKind.Object);
        bool supportsHover = capabilities.TryGetProperty("hoverProvider", out JsonElement hover) &&
            (hover.ValueKind == JsonValueKind.True || hover.ValueKind == JsonValueKind.Object);
        async Task SynchronizeDocumentAsync(HdlPinnedFile file)
        {
            if (supportsHover)
                _ = await CallAsync("textDocument/hover", new { textDocument = new { uri = file.FileUri },
                    position = new { line = 0, character = 0 } }, ct, maxServerFrames: 256);
            else if (supportsSymbols)
                _ = await CallAsync("textDocument/documentSymbol", new { textDocument = new { uri = file.FileUri } }, ct, maxServerFrames: 256);
        }
        await SendNotificationAsync("initialized", new { }, ct);
        foreach (HdlPinnedFile file in _workspace.Files)
        {
            await SendNotificationAsync("textDocument/didOpen", new
            {
                textDocument = new
                {
                    uri = file.FileUri, languageId = "systemverilog",
                    version = file.DocumentVersion, text = file.Utf8Text
                }
            }, ct);
            if (_announceSavedSnapshot) await SynchronizeDocumentAsync(file);
        }
        // The host has already written and verified this immutable stage. Announce
        // those saved bytes only when requested by the host and supported by LSP.
        JsonElement save = default;
        bool supportsSave = capabilities.TryGetProperty("textDocumentSync", out JsonElement sync) &&
            sync.ValueKind == JsonValueKind.Object && sync.TryGetProperty("save", out save) &&
            (save.ValueKind == JsonValueKind.Object || save.ValueKind == JsonValueKind.True);
        bool includeText = supportsSave && save.ValueKind == JsonValueKind.Object &&
            save.TryGetProperty("includeText", out JsonElement include) && include.ValueKind == JsonValueKind.True;
        if (_announceSavedSnapshot && supportsSave)
        {
            foreach (HdlPinnedFile file in _workspace.Files)
            {
                object saved = includeText
                    ? new { textDocument = new { uri = file.FileUri }, text = file.Utf8Text }
                    : new { textDocument = new { uri = file.FileUri } };
                await SendNotificationAsync("textDocument/didSave", saved, ct);
                await SynchronizeDocumentAsync(file);
            }
        }
        _initialized = true;
    }

    private async Task SendNotificationAsync(string method, object parameters, CancellationToken ct)
    {
        await WithDeadlineAsync(async token =>
        {
            await _wire.SendAsync(new { jsonrpc = "2.0", method, @params = parameters }, token);
            return true;
        }, ct);
    }

    private Task<JsonElement> CallAsync(string method, object parameters, CancellationToken ct, int maxServerFrames = 32) =>
        WithDeadlineAsync(async token =>
        {
            int id = checked(++_nextId);
            await _wire.SendAsync(new { jsonrpc = "2.0", id, method, @params = parameters }, token);
            // Initialization barriers may receive many file notifications. Both
            // cases remain frame bounded; the confined transport also caps total stdout.
            for (int count = 0; count < maxServerFrames; count++)
            {
                using JsonDocument message = await TakeNextMessageAsync(token);
                JsonElement root = message.RootElement;
                if (root.TryGetProperty("method", out JsonElement incoming))
                {
                    if (incoming.ValueKind != JsonValueKind.String)
                        throw new InvalidDataException("Malformed server method.");
                    await HandleServerMethodAsync(root, incoming.GetString()!, token);
                    continue;
                }
                if (!root.TryGetProperty("id", out JsonElement returnedId) ||
                    returnedId.ValueKind != JsonValueKind.Number ||
                    !returnedId.TryGetInt32(out int responseId) || responseId != id)
                    throw new InvalidDataException("Out-of-order or invalid LSP response ID.");
                if (root.TryGetProperty("error", out JsonElement error) &&
                    error.ValueKind != JsonValueKind.Null)
                    throw new InvalidDataException("LSP server returned an error for " + method);
                if (!root.TryGetProperty("result", out JsonElement result))
                    throw new InvalidDataException("Missing LSP result.");
                return result.Clone();
            }
            throw new InvalidDataException($"Too many LSP notifications before {method} response (limit {maxServerFrames}).");
        }, ct);

    private async Task<T> WithDeadlineAsync<T>(Func<CancellationToken, Task<T>> operation,
        CancellationToken external)
    {
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(external);
        deadline.CancelAfter(_wire.Timeout);
        try { return await operation(deadline.Token); }
        catch (OperationCanceledException) when (!external.IsCancellationRequested)
        { throw new TimeoutException("Bounded LSP operation timed out."); }
    }

    private HdlExternalLocation[] ParseLocations(JsonElement result)
    {
        if (result.ValueKind == JsonValueKind.Null)
            return [];
        JsonElement[] items = result.ValueKind == JsonValueKind.Array
            ? result.EnumerateArray().ToArray() : new[] { result };
        if (items.Length > 4096)
            throw new InvalidDataException("Too many LSP locations.");
        List<HdlExternalLocation> locations = new List<HdlExternalLocation>(items.Length);
        foreach (JsonElement item in items)
        {
            if (item.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid location object.");
            bool linked = item.TryGetProperty("targetUri", out JsonElement targetUri);
            string uri = (linked ? targetUri : item.GetProperty("uri")).GetString() ??
                throw new InvalidDataException("Missing source URI.");
            JsonElement range = linked ? item.GetProperty("targetSelectionRange") : item.GetProperty("range");
            (HdlExternalLocation? start, HdlExternalLocation? end) = CheckedRange(uri, range);
            if (linked)
            {
                // LocationLink must not point its selection outside the enclosing
                // target range. Both ranges belong to the same exact pinned file.
                (HdlExternalLocation? outerStart, HdlExternalLocation? outerEnd) = CheckedRange(uri, item.GetProperty("targetRange"));
                if (Compare(start, outerStart) < 0 || Compare(end, outerEnd) > 0)
                    throw new InvalidDataException("LSP target selection escapes target range.");
            }
            locations.Add(start);
        }
        return locations.ToArray();
    }


    private (HdlExternalLocation Start, HdlExternalLocation End) CheckedRange(
        string uri, JsonElement range)
    {
        JsonElement start = range.GetProperty("start");
        JsonElement end = range.GetProperty("end");
        HdlExternalLocation from = _workspace.Map(uri, start.GetProperty("line").GetInt32(),
            start.GetProperty("character").GetInt32());
        HdlExternalLocation to = _workspace.Map(uri, end.GetProperty("line").GetInt32(),
            end.GetProperty("character").GetInt32());
        if (Compare(from, to) > 0)
            throw new InvalidDataException("Reversed LSP source range.");
        return (from, to);
    }

    private static int Compare(HdlExternalLocation a, HdlExternalLocation b)
    {
        int line = a.Line.CompareTo(b.Line);
        return line != 0 ? line : a.Column.CompareTo(b.Column);
    }

    private void CaptureDiagnostics(JsonElement incoming)
    {
        string uri = incoming.GetProperty("uri").GetString() ??
            throw new InvalidDataException("Missing diagnostic URI.");
        HdlPinnedFile file = _workspace.FromUri(uri);
        bool hasVersion = incoming.TryGetProperty("version", out JsonElement version) &&
            version.ValueKind != JsonValueKind.Null;
        if (!hasVersion && !_acceptVersionlessDiagnostics)
        {
            // LSP permits an omitted version. Without it we cannot bind findings to
            // this snapshot, but a versionless replacement must invalidate older findings.
            _diagnostics.RemoveAll(d => d.Location?.FileId == file.RelativePath);
            return;
        }
        if (hasVersion && (version.ValueKind != JsonValueKind.Number ||
            version.GetInt32() != file.DocumentVersion))
            throw new InvalidDataException("Invalid/stale published diagnostic version.");
        JsonElement array = incoming.GetProperty("diagnostics");
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > 500)
            throw new InvalidDataException("Diagnostic count exceeds bound.");
        // Replacement semantics for a published document; never merge different versions.
        _diagnostics.RemoveAll(d => d.Location?.FileId == file.RelativePath);
        foreach (JsonElement diagnostic in array.EnumerateArray())
        {
            if (_diagnostics.Count >= 500)
                throw new InvalidDataException("Too many accumulated diagnostics.");
            (HdlExternalLocation? loc, HdlExternalLocation? endLoc) = CheckedRange(uri, diagnostic.GetProperty("range"));
            string message = diagnostic.GetProperty("message").GetString() ?? "";
            if (message.Length is < 1 or > 2048)
                throw new InvalidDataException("Invalid diagnostic message size.");
            int severity = diagnostic.TryGetProperty("severity", out JsonElement severityElement)
                ? severityElement.GetInt32() : 3;
            if (severity is < 1 or > 4)
                throw new InvalidDataException("Invalid diagnostic severity.");
            string code = diagnostic.TryGetProperty("code", out JsonElement codeElement)
                ? codeElement.ToString() : "slang";
            if (code.Length is < 1 or > 128)
                throw new InvalidDataException("Invalid diagnostic code.");
            _diagnostics.Add(new HdlExternalDiagnostic(code,
                severity switch { 1 => "Error", 2 => "Warning", 3 => "Information", _ => "Hint" },
                message, loc, _toolVersion)
            {
                EndLine = endLoc.Line, EndColumn = endLoc.Column,
                DocumentVersionConfirmed = hasVersion
            });
        }
    }
}
