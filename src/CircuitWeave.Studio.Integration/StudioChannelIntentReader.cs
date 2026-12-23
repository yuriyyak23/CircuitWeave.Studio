using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>A channel declaration bound to pinned HWIR and sequential intent.</summary>
public sealed record StudioDeclaredChannelIntent(string ModuleId, string ChannelNodeId,
    string ClockPort, string PayloadPort, string ValidPort, string ReadyPort)
{
    public string Protocol => "ready-valid";
    public bool HoldPayloadWhileStalled => true;
}

/// <summary>Reads separately pinned sequential channel intent without asserting behavior.</summary>
public static class StudioChannelIntentReader
{
    internal const int MaximumIntentBytes = 256 * 1024;
    internal const int MaximumCanonicalHwirBytes = 8 * 1024 * 1024;
    private const int MaximumCanonicalHwirDepth = 48;
    private const int MaximumRows = 512;
    private const int MaximumModules = 81;
    private const int MaximumIdentifierBytes = 1024;

    private sealed record SourceChannel(string ModuleId, string ChannelNodeId, string PayloadPort,
        string ValidPort, string ReadyPort, bool HoldPayloadWhileStalled);

    private sealed record ExportChannel(string ModuleId, string ChannelNodeId, string ClockPort,
        string PayloadPort, string ValidPort, string ReadyPort, string Protocol, bool HoldPayloadWhileStalled);

    private sealed record Signal(int Width, string Signedness, bool FourState, string Direction, string Kind);

    public static IReadOnlyList<StudioDeclaredChannelIntent> Read(ReadOnlyMemory<byte> sidecar,
        string expectedSidecarSha256, ReadOnlyMemory<byte> canonicalHwir, string expectedCanonicalHwirArtifactSha256,
        ReadOnlyMemory<byte> sequentialIntent, string independentSequentialIntentSha256, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (sidecar.Length is < 1 or > MaximumIntentBytes || sequentialIntent.Length is < 1 or > MaximumIntentBytes ||
            canonicalHwir.Length is < 1 or > MaximumCanonicalHwirBytes)
            throw Invalid("A channel intent document exceeds its byte limit.");

        // ReadOnlyMemory may alias a caller-owned array. Hash and parse the same frozen bytes.
        byte[] ownedSidecar = sidecar.ToArray();
        byte[] ownedHwir = canonicalHwir.ToArray();
        byte[] ownedIntent = sequentialIntent.ToArray();
        VerifyDigest(ownedSidecar, expectedSidecarSha256, "channel intent sidecar");
        VerifyDigest(ownedHwir, expectedCanonicalHwirArtifactSha256, "canonical HWIR artifact");
        VerifyDigest(ownedIntent, independentSequentialIntentSha256, "sequential intent");
        try
        {
            return ReadCore(ownedSidecar, ownedHwir, ownedIntent, independentSequentialIntentSha256, token);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or
            FormatException or OverflowException)
        {
            throw new InvalidDataException("Channel intent declarations are malformed.", error);
        }
    }

    private static IReadOnlyList<StudioDeclaredChannelIntent> ReadCore(ReadOnlyMemory<byte> sidecar,
        ReadOnlyMemory<byte> canonicalHwir, ReadOnlyMemory<byte> sequentialIntent,
        string independentSequentialIntentSha256, CancellationToken token)
    {
        using IncrementalHash identity = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        identity.AppendData(Encoding.UTF8.GetBytes("CircuitWeave/HWIR/canonical/v1\n"));
        identity.AppendData(canonicalHwir.Span);
        string expectedCanonicalHwirSha256 = Convert.ToHexStringLower(identity.GetHashAndReset());

        using JsonDocument sidecarDocument = Parse(sidecar, 8);
        using JsonDocument intentDocument = Parse(sequentialIntent, 8);
        using JsonDocument hwirDocument = Parse(canonicalHwir, MaximumCanonicalHwirDepth);
        JsonElement sidecarRoot = sidecarDocument.RootElement;
        ExactFields(sidecarRoot, "schema", "canonicalHwirSha256", "sequentialIntentSha256", "channels");
        RequireString(sidecarRoot, "schema", "circuitweave.csharp-hls-channel-intent/v1");
        RequireString(sidecarRoot, "canonicalHwirSha256", expectedCanonicalHwirSha256);
        RequireString(sidecarRoot, "sequentialIntentSha256", independentSequentialIntentSha256);

        List<ExportChannel> exports = ReadExports(sidecarRoot.GetProperty("channels"));
        List<SourceChannel> sourceChannels = ReadIntent(intentDocument.RootElement,
            expectedCanonicalHwirSha256, token, out Dictionary<string, JsonElement> clocks);
        JsonElement hwirRoot = hwirDocument.RootElement;
        ExactFields(hwirRoot, "schemaVersion", "domain", "topModule", "modules", "toolchain", "evidence");
        RequireString(hwirRoot, "schemaVersion", "hwir/v0.1");
        RequireString(hwirRoot, "domain", "CircuitWeave/HWIR/canonical/v1");

        Dictionary<string, JsonElement> modules = ReadModules(hwirRoot.GetProperty("modules"), token);
        if (!modules.ContainsKey(Identifier(hwirRoot, "topModule")))
            throw Invalid("Canonical HWIR top module is missing.");
        HashSet<(string Module, string Channel)> hwirChannels = new();
        foreach ((string moduleId, JsonElement module) in modules)
        {
            token.ThrowIfCancellationRequested();
            JsonElement nodes = module.GetProperty("nodes");
            if (nodes.ValueKind != JsonValueKind.Array || nodes.GetArrayLength() > 4096)
                throw Invalid("Canonical HWIR nodes are missing or exceed their limit.");
            foreach (JsonElement node in nodes.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (OptionalString(node, "kind") == "channel" &&
                    !hwirChannels.Add((moduleId, Identifier(node, "id"))))
                    throw Invalid("Canonical HWIR repeats a channel node.");
                if (hwirChannels.Count > MaximumRows)
                    throw Invalid("Canonical HWIR exceeds the supported channel count.");
            }
        }
        if (!hwirChannels.SetEquals(sourceChannels.Select(row => (row.ModuleId, row.ChannelNodeId))))
            throw Invalid("Sequential intent does not cover the exact canonical HWIR channel set.");
        if (exports.Count != sourceChannels.Count)
            throw Invalid("The exported channel set differs from sequential intent.");

        List<StudioDeclaredChannelIntent> result = new(exports.Count);
        for (int index = 0; index < exports.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            ExportChannel exported = exports[index];
            SourceChannel source = sourceChannels[index];
            if (exported.ModuleId != source.ModuleId || exported.ChannelNodeId != source.ChannelNodeId ||
                exported.PayloadPort != source.PayloadPort || exported.ValidPort != source.ValidPort ||
                exported.ReadyPort != source.ReadyPort || !source.HoldPayloadWhileStalled)
                throw Invalid("The exported channel row differs from the independently pinned intent.");
            if (!modules.TryGetValue(source.ModuleId, out JsonElement module))
                throw Invalid("Sequential intent names a module absent from canonical HWIR.");
            if (!clocks.TryGetValue(source.ModuleId, out JsonElement sourceClock) ||
                GetString(sourceClock, "clockPort") != exported.ClockPort || GetString(sourceClock, "edge") != "Rising")
                throw Invalid("The exported clock differs from independently pinned channel intent.");
            ValidateClock(module, sourceClock);
            ValidateChannel(module, source, exported, token);
            result.Add(new(source.ModuleId, source.ChannelNodeId, exported.ClockPort,
                source.PayloadPort, source.ValidPort, source.ReadyPort));
        }

        token.ThrowIfCancellationRequested();
        return Array.AsReadOnly(result.ToArray());
    }

    private static List<ExportChannel> ReadExports(JsonElement rows)
    {
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > MaximumRows)
            throw Invalid("The sidecar channel array is invalid or too large.");
        List<ExportChannel> result = new(rows.GetArrayLength());
        HashSet<(string Module, string Channel)> seen = new();
        foreach (JsonElement row in rows.EnumerateArray())
        {
            ExactFields(row, "moduleId", "channelNodeId", "clockPort", "payloadPort", "validPort", "readyPort",
                "protocol", "holdPayloadWhileStalled");
            string module = Identifier(row, "moduleId");
            string channel = Identifier(row, "channelNodeId");
            if (!seen.Add((module, channel))) throw Invalid("The sidecar repeats a module/channel key.");
            string protocol = GetString(row, "protocol");
            bool hold = GetBoolean(row, "holdPayloadWhileStalled");
            if (protocol != "ready-valid" || !hold) throw Invalid("The sidecar channel declaration is unsupported.");
            result.Add(new(module, channel, Identifier(row, "clockPort"), Identifier(row, "payloadPort"),
                Identifier(row, "validPort"), Identifier(row, "readyPort"), protocol, hold));
        }
        if (!result.SequenceEqual(result.OrderBy(item => item.ModuleId, StringComparer.Ordinal)
                .ThenBy(item => item.ChannelNodeId, StringComparer.Ordinal)))
            throw Invalid("The sidecar rows are not in canonical order.");
        return result;
    }

    private static List<SourceChannel> ReadIntent(JsonElement root, string expectedHwir, CancellationToken token,
        out Dictionary<string, JsonElement> clockBindings)
    {
        ExactFields(root, "version", "canonicalHwirSha256", "goldenSourceSha256", "clocks", "memories", "channels", "cpu");
        RequireString(root, "version", "cw-sequential-intent/v1");
        RequireString(root, "canonicalHwirSha256", expectedHwir);
        RequireDigest(GetString(root, "goldenSourceSha256"));
        JsonElement clocks = root.GetProperty("clocks");
        JsonElement memories = root.GetProperty("memories");
        JsonElement channels = root.GetProperty("channels");
        if (clocks.ValueKind != JsonValueKind.Array || memories.ValueKind != JsonValueKind.Array ||
            channels.ValueKind != JsonValueKind.Array || clocks.GetArrayLength() > MaximumRows ||
            memories.GetArrayLength() > MaximumRows || channels.GetArrayLength() > MaximumRows)
            throw Invalid("A sequential intent array is invalid or too large.");

        clockBindings = new(StringComparer.Ordinal);
        foreach (JsonElement clock in clocks.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            ExactFields(clock, "moduleId", "clockPort", "edge", "reset", "enablePort", "stallPort");
            string module = Identifier(clock, "moduleId");
            if (!clockBindings.TryAdd(module, clock)) throw Invalid("Sequential intent repeats a module clock binding.");
            _ = Identifier(clock, "clockPort");
            if (GetString(clock, "edge") is not ("Rising" or "Falling")) throw Invalid("Invalid clock edge.");
            ValidateReset(clock.GetProperty("reset"));
            ValidateNullableIdentifier(clock.GetProperty("enablePort"));
            ValidateNullableIdentifier(clock.GetProperty("stallPort"));
        }

        foreach (JsonElement memory in memories.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            ExactFields(memory, "moduleId", "memoryNodeId", "readAddressPort", "readDataPort", "readEnablePort",
                "writeAddressPort", "writeDataPort", "writeEnablePort");
            foreach (JsonProperty property in memory.EnumerateObject()) _ = Identifier(memory, property.Name);
        }

        List<SourceChannel> result = new(channels.GetArrayLength());
        HashSet<(string Module, string Channel)> seen = new();
        foreach (JsonElement channel in channels.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            ExactFields(channel, "moduleId", "channelNodeId", "payloadPort", "validPort", "readyPort", "holdPayloadWhileStalled");
            string module = Identifier(channel, "moduleId");
            string node = Identifier(channel, "channelNodeId");
            if (!seen.Add((module, node))) throw Invalid("Sequential intent repeats a channel key.");
            result.Add(new(module, node, Identifier(channel, "payloadPort"), Identifier(channel, "validPort"),
                Identifier(channel, "readyPort"), GetBoolean(channel, "holdPayloadWhileStalled")));
        }

        JsonElement cpu = root.GetProperty("cpu");
        if (cpu.ValueKind != JsonValueKind.Null)
        {
            ExactFields(cpu, "smtContexts", "typedLanes", "hardPinnedLane", "rank4Disposition", "storeReplayStatus", "trapRetireStatus");
            if (GetPositiveInt(cpu, "smtContexts") != 4 || GetPositiveInt(cpu, "typedLanes") != 8 ||
                GetPositiveInt(cpu, "hardPinnedLane") != 6 || GetString(cpu, "rank4Disposition") != "unresolved" ||
                GetString(cpu, "storeReplayStatus") != "unqualified" || GetString(cpu, "trapRetireStatus") != "unqualified")
                throw Invalid("Sequential intent CPU shape overrides an unresolved contract.");
        }
        return result.OrderBy(item => item.ModuleId, StringComparer.Ordinal)
            .ThenBy(item => item.ChannelNodeId, StringComparer.Ordinal).ToList();
    }

    private static void ValidateReset(JsonElement reset)
    {
        if (reset.ValueKind == JsonValueKind.Null) return;
        ExactFields(reset, "signal", "kind", "polarity", "value");
        _ = Identifier(reset, "signal");
        if (GetString(reset, "kind") is not ("Synchronous" or "Asynchronous") ||
            GetString(reset, "polarity") is not ("ActiveHigh" or "ActiveLow"))
            throw Invalid("Sequential intent reset enum is malformed.");
        _ = GetString(reset, "value");
    }

    private static Dictionary<string, JsonElement> ReadModules(JsonElement rows, CancellationToken token)
    {
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > MaximumModules)
            throw Invalid("Canonical HWIR module array is invalid or too large.");
        Dictionary<string, JsonElement> result = new(StringComparer.Ordinal);
        foreach (JsonElement module in rows.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (module.ValueKind != JsonValueKind.Object || !module.TryGetProperty("id", out JsonElement id) ||
                id.ValueKind != JsonValueKind.String || !result.TryAdd(Identifier(module, "id"), module))
                throw Invalid("Canonical HWIR has a malformed or duplicate module.");
        }
        return result;
    }

    private static void ValidateClock(JsonElement module, JsonElement source)
    {
        JsonElement domains = module.GetProperty("clockDomains");
        JsonElement contract = module.GetProperty("contract");
        if (domains.ValueKind != JsonValueKind.Array || domains.GetArrayLength() != 1 ||
            contract.ValueKind != JsonValueKind.Object || GetString(contract, "kind") != "Clocked")
            throw Invalid("Channel intent requires an explicit clocked module contract.");
        JsonElement domain = domains[0];
        JsonElement reset = source.GetProperty("reset");
        if (!JsonElement.DeepEquals(reset, contract.GetProperty("reset")))
            throw Invalid("The declared reset differs from canonical HWIR.");
        string? resetSignal = reset.ValueKind == JsonValueKind.Null ? null : GetString(reset, "signal");
        JsonElement domainReset = domain.GetProperty("resetName");
        if (resetSignal is null ? domainReset.ValueKind != JsonValueKind.Null : GetString(domainReset) != resetSignal)
            throw Invalid("The clock domain reset differs from pinned intent.");

        void RequireInput(string name, string kind)
        {
            JsonElement[] matches = module.GetProperty("ports").EnumerateArray()
                .Where(port => GetString(port, "name") == name).Take(2).ToArray();
            if (matches.Length != 1 || GetString(matches[0], "direction") != "Input" ||
                GetString(matches[0], "kind") != kind || GetPositiveInt(matches[0].GetProperty("type"), "width") != 1 ||
                GetString(matches[0].GetProperty("type"), "signedness") != "Unsigned" ||
                GetBoolean(matches[0].GetProperty("type"), "fourState"))
                throw Invalid("A sequential clock/control input differs from canonical HWIR.");
        }

        if (resetSignal is not null)
        {
            if (GetString(reset, "kind") != "Synchronous" || GetString(reset, "polarity") != "ActiveHigh")
                throw Invalid("The declared reset is outside the sequential channel profile.");
            RequireInput(resetSignal, "Reset");
        }
        JsonElement enable = source.GetProperty("enablePort");
        JsonElement stall = source.GetProperty("stallPort");
        if (enable.ValueKind != JsonValueKind.Null) RequireInput(GetString(enable), "Data");
        if (stall.ValueKind != JsonValueKind.Null)
        {
            if (enable.ValueKind == JsonValueKind.Null || GetString(stall) == GetString(enable))
                throw Invalid("Stall requires a separate declared enable input.");
            RequireInput(GetString(stall), "Data");
        }
    }

    private static void ValidateChannel(JsonElement module, SourceChannel source, ExportChannel exported,
        CancellationToken token)
    {
        if (!module.TryGetProperty("clockDomains", out JsonElement domains) || domains.ValueKind != JsonValueKind.Array ||
            domains.GetArrayLength() != 1)
            throw Invalid("A channel module needs one declared clock domain.");
        JsonElement domain = domains[0];
        if (GetString(domain, "name") != exported.ClockPort || GetString(domain, "edge") != "Rising" ||
            !module.TryGetProperty("contract", out JsonElement contract) || contract.ValueKind != JsonValueKind.Object ||
            GetString(contract, "kind") != "Clocked")
            throw Invalid("The exported channel clock differs from canonical HWIR.");
        if (!module.TryGetProperty("ports", out JsonElement ports) || ports.ValueKind != JsonValueKind.Array)
            throw Invalid("Canonical HWIR module ports are missing.");
        Dictionary<string, Signal> signals = new(StringComparer.Ordinal);
        foreach (JsonElement port in ports.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            string name = Identifier(port, "name");
            ExactFields(port, "name", "direction", "type", "kind", "clockDomain");
            JsonElement type = port.GetProperty("type");
            ExactFields(type, "width", "signedness", "fourState");
            int width = GetPositiveInt(type, "width");
            string direction = GetString(port, "direction");
            string kind = GetString(port, "kind");
            string signedness = GetString(type, "signedness");
            bool fourState = GetBoolean(type, "fourState");
            if (direction is not ("Input" or "Output" or "InOut") ||
                kind is not ("Data" or "Clock" or "Reset" or "Channel" or "Memory") ||
                signedness is not ("Unsigned" or "Signed" or "Mixed") ||
                !signals.TryAdd(name, new(width, signedness, fourState, direction, kind)))
                throw Invalid("Canonical HWIR contains a malformed or duplicate port.");
        }
        if (!module.TryGetProperty("nodes", out JsonElement nodes) || nodes.ValueKind != JsonValueKind.Array)
            throw Invalid("Canonical HWIR module nodes are missing.");
        JsonElement? matchedNode = null;
        foreach (JsonElement node in nodes.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty("id", out JsonElement nodeId) &&
                nodeId.ValueKind == JsonValueKind.String && nodeId.GetString() == source.ChannelNodeId)
            {
                if (matchedNode is not null) throw Invalid("Canonical HWIR repeats a channel node.");
                matchedNode = node;
            }
        }
        if (matchedNode is not { } found || OptionalString(found, "kind") is not (null or "channel") ||
            GetString(found, "clockDomain") != exported.ClockPort ||
            !found.TryGetProperty("payloadType", out JsonElement payloadType) ||
            !found.TryGetProperty("valid", out JsonElement validNode) ||
            !found.TryGetProperty("ready", out JsonElement readyNode) ||
            GetString(validNode) != source.ValidPort || GetString(readyNode) != source.ReadyPort ||
            !signals.TryGetValue(exported.ClockPort, out Signal? clock) || clock.Kind != "Clock" ||
            clock.Direction != "Input" || clock.Width != 1 || clock.Signedness != "Unsigned" || clock.FourState ||
            !signals.TryGetValue(source.ValidPort, out Signal? valid) || !signals.TryGetValue(source.ReadyPort, out Signal? ready) ||
            !signals.TryGetValue(source.PayloadPort, out Signal? payload) ||
            source.ValidPort == source.ReadyPort || source.ValidPort == source.PayloadPort || source.ReadyPort == source.PayloadPort ||
            source.ChannelNodeId == source.ValidPort || source.ChannelNodeId == source.ReadyPort || source.ChannelNodeId == source.PayloadPort ||
            valid.Width != 1 || ready.Width != 1 || valid.Signedness != "Unsigned" || ready.Signedness != "Unsigned" ||
            valid.FourState || ready.FourState || valid.Direction is not ("Input" or "Output") ||
            valid.Kind is "Clock" or "Reset" || ready.Kind is "Clock" or "Reset" || payload.Kind is "Clock" or "Reset" ||
            ready.Direction is not ("Input" or "Output") || valid.Direction == ready.Direction ||
            payload.Direction != valid.Direction || !MatchesType(payloadType, payload))
            throw Invalid("The exported ready-valid declaration differs from canonical HWIR.");
    }

    private static bool MatchesType(JsonElement type, Signal signal) =>
        type.ValueKind == JsonValueKind.Object && GetPositiveInt(type, "width") == signal.Width &&
        GetString(type, "signedness") == signal.Signedness && GetBoolean(type, "fourState") == signal.FourState;

    private static void ExactFields(JsonElement element, params string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Object) throw Invalid("An intent object is malformed.");
        HashSet<string> allowed = new(expected, StringComparer.Ordinal);
        HashSet<string> actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!allowed.Contains(property.Name) || !actual.Add(property.Name))
                throw Invalid("An intent object contains an unknown or duplicate field.");
        if (actual.Count != allowed.Count) throw Invalid("An intent object is missing a required field.");
    }

    private static string Identifier(JsonElement element, string property) =>
        Identifier(GetString(element, property));

    private static string Identifier(string value) =>
        !string.IsNullOrWhiteSpace(value) && Encoding.UTF8.GetByteCount(value) <= MaximumIdentifierBytes
            ? value : throw Invalid("An identifier is empty or too large.");

    private static string GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) ? GetString(value) : throw Invalid("A string field is missing.");

    private static string GetString(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text
            ? text : throw Invalid("A string field is malformed.");

    private static bool GetBoolean(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean() : throw Invalid("A boolean field is malformed.");

    private static int GetPositiveInt(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out int number) && number > 0 ? number : throw Invalid("An integer field is malformed.");

    private static string? OptionalString(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) ? GetString(value) : null;

    private static void ValidateNullableIdentifier(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Null) _ = Identifier(GetString(value));
    }

    private static void VerifyDigest(ReadOnlySpan<byte> bytes, string expected, string label)
    {
        RequireDigest(expected);
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), expected, StringComparison.Ordinal))
            throw Invalid("The " + label + " digest differs from its independent pin.");
    }

    private static void RequireDigest(string value)
    {
        if (value is not { Length: 64 } || value.Any(character => character is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw Invalid("An expected SHA-256 pin is malformed.");
    }

    private static void RequireString(JsonElement element, string property, string expected)
    {
        if (GetString(element, property) != expected) throw Invalid("A schema or digest field differs from its independent expectation.");
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes, int maximumDepth)
    {
        try
        {
            JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = maximumDepth, AllowDuplicateProperties = false });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                throw Invalid("An intent document root is not an object.");
            }
            return document;
        }
        catch (JsonException error) { throw new InvalidDataException("An intent document is malformed or too deep.", error); }
    }

    private static InvalidDataException Invalid(string message) => new(message);
}
