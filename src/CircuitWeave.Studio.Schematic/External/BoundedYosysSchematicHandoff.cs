// SPDX-License-Identifier: GPL-3.0-only
// EXT-02: bounded, renderer-neutral file handoff. No process, browser or SVG entry point.
using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Schematic.External;

public enum SchematicHandoffIdentityKind
{
    Module, Port, PortBit, Net, NetBit, Cell, CellPin, CellPinBit
}

/// <summary>
/// An identity from the validated Yosys snapshot, scoped to the exact input digest
/// and instantiated hierarchy path. Numeric bits are Yosys net IDs, not HDL names.
/// This is candidate navigation data, NOT proof of HWIR equivalence.
/// </summary>
public sealed record SchematicHandoffIdentity(
    string SelectionId,
    SchematicHandoffIdentityKind Kind,
    string InstancePath,
    string YosysModuleId,
    string YosysElementId,
    string Name,
    string? NetName,
    int? HdlBitIndex,
    string? YosysBitId,
    int? YosysNumericBitId,
    string? Constant,
    SchematicDirection? Direction,
    string? CellType,
    string? ReferencedModule,
    int? PinBitOrdinal = null);

public sealed class SchematicHandoffRejectedException(string message) : Exception(message);

/// <summary>
/// Immutable snapshot with a copy-only JSON handoff. The trusted UI must obtain
/// user consent and an already approved destination stream before calling CopyToAsync.
/// Neither preparation nor copying launches a viewer or opens a file path.
/// LookupAsync recognizes HOST sidecar IDs only, never untrusted ROHD/DOM IDs.
/// </summary>
public sealed class SchematicHandoffPackage : IExternalSchematicSelectionMap
{
    private readonly byte[] _source;
    private readonly IReadOnlyDictionary<string, SchematicHandoffIdentity> _byId;

    internal SchematicHandoffPackage(byte[] source, ExternalSchematicViewRequest request,
        string sha256, string mapSha256, SchematicHandoffIdentity[] identities)
    {
        _source = source;
        Request = request;
        NetlistDigest = sha256;
        SelectionMapDigest = mapSha256;
        Identities = Array.AsReadOnly(identities);
        _byId = new ReadOnlyDictionary<string, SchematicHandoffIdentity>(
            identities.ToDictionary(i => i.SelectionId, StringComparer.Ordinal));
    }

    public ExternalSchematicViewRequest Request { get; }
    public string NetlistDigest { get; }
    public string SelectionMapDigest { get; }
    public IReadOnlyList<SchematicHandoffIdentity> Identities { get; }
    public int JsonByteLength => _source.Length;
    public StudioDocumentTrust Trust => StudioDocumentTrust.StructuralOnly;
    public StudioEvidenceStatus Verification => StudioEvidenceStatus.NotRun;
    public string Notice => "Validated Yosys JSON handoff only; structural candidate, no HWIR equivalence or verification.";
    public ExternalSchematicViewCandidate Candidate =>
        new("application/json", NetlistDigest, SelectionMapDigest, null);

    public async Task CopyToAsync(Stream explicitlyApprovedDestination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(explicitlyApprovedDestination);
        if (!explicitlyApprovedDestination.CanWrite)
            throw new ArgumentException("An already approved writable destination is required.",
                nameof(explicitlyApprovedDestination));
        cancellationToken.ThrowIfCancellationRequested();
        await explicitlyApprovedDestination.WriteAsync(_source.AsMemory(), cancellationToken);
    }

    public Task<ExternalSchematicSelection?> LookupAsync(string netlistDigest,
        string rendererElementId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(netlistDigest, NetlistDigest, StringComparison.OrdinalIgnoreCase) ||
            rendererElementId is null || !_byId.TryGetValue(rendererElementId, out SchematicHandoffIdentity? entry))
            return Task.FromResult<ExternalSchematicSelection?>(null);
        // Only a real HDL-declared port/net bit has an HDL index. A cell pin's
        // bit ordinal is deliberately separate and MUST NOT become BitRange.
        // Numeric wire IDs and actual constants remain in the host identity map.
        string? bitRange = (entry.Kind is SchematicHandoffIdentityKind.PortBit or
            SchematicHandoffIdentityKind.NetBit) && entry.HdlBitIndex is int bit
            ? "[" + bit.ToString(CultureInfo.InvariantCulture) + "]" : null;
        return Task.FromResult<ExternalSchematicSelection?>(
            new ExternalSchematicSelection(NetlistDigest, entry.InstancePath,
                entry.NetName, bitRange, null));
    }
}

/// <summary>
/// ST-EXT-02 safe mode: exact-byte, digest-checked Yosys JSON external handoff.
/// Reuses YosysNetlistInspector; never parses SVG, runs Yosys/netlistsvg/Flutter,
/// embeds a WebView2 control, downloads assets, or infers HWIR mapping.
/// </summary>
public sealed class BoundedYosysSchematicHandoff
{
    public const int MaximumJsonBytes = 4 * 1024 * 1024;
    public const int MaximumSelectionCount = 12_000;
    public const int MaximumInstanceCount = 512;
    public const int MaximumHierarchyPathLength = 1024;
    private readonly YosysNetlistInspector _inspector = new();

    public SchematicHandoffPackage Prepare(ReadOnlyMemory<byte> netlistJson,
        ExternalSchematicViewRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (netlistJson.Length is < 1 or > MaximumJsonBytes)
            throw new SchematicHandoffRejectedException("Yosys JSON exceeds handoff byte limits.");
        if (request.MaximumVisibleElements is < 1 or > MaximumSelectionCount)
            throw new SchematicHandoffRejectedException("Invalid selection budget.");
        if (request.NetlistDigest is not { Length: 64 } provided ||
            provided.Any(c => !Uri.IsHexDigit(c)))
            throw new SchematicHandoffRejectedException("Expected SHA-256 digest is required.");

        // Copy first: subsequent mutation of the caller's input cannot change the
        // artifact for which the selection map and digest were computed.
        byte[] owned = netlistJson.ToArray();
        byte[] shaBytes = SHA256.HashData(owned);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(provided), shaBytes))
            throw new SchematicHandoffRejectedException("Netlist SHA-256 mismatch.");
        string digest = Convert.ToHexString(shaBytes).ToLowerInvariant();

        SchematicSnapshot snapshot;
        try { snapshot = _inspector.Parse(owned, request.TopModule, cancellationToken); }
        catch (UnsupportedYosysNetlistException ex)
        {
            throw new SchematicHandoffRejectedException("Inspector rejected netlist: " + ex.Message);
        }
        // The inspector establishes structural admissibility. This additional
        // narrow handoff gate rejects markup/bidi strings anywhere in the raw
        // JSON, including creator/attributes the schematic snapshot omits.
        RejectUnsafeJsonStrings(owned, cancellationToken);

        string rootPath = CanonicalSegment(snapshot.TopModule);
        string selectedPath = request.SelectedHierarchyPath;
        if (string.IsNullOrEmpty(selectedPath) || selectedPath.Length > MaximumHierarchyPathLength ||
            !(selectedPath.Equals(rootPath, StringComparison.Ordinal) ||
              selectedPath.StartsWith(rootPath + "/", StringComparison.Ordinal)))
            throw new SchematicHandoffRejectedException("Noncanonical or out-of-root hierarchy selection.");

        Dictionary<string, SchematicModule> modules = snapshot.Modules.ToDictionary(m => m.Name, StringComparer.Ordinal);
        SchematicModule root = modules[snapshot.TopModule];
        List<SchematicHandoffIdentity> identities = new List<SchematicHandoffIdentity>();
        HashSet<string> seenIds = new HashSet<string>(StringComparer.Ordinal);
        Stack<(SchematicModule Module, string Path)> stack = new Stack<(SchematicModule Module, string Path)>();
        stack.Push((root, rootPath));
        int instances = 0;
        bool matched = false;

        void Add(SchematicHandoffIdentityKind kind, string path, string moduleId,
            string elementId, string name, string? netName = null,
            int? hdlIndex = null, SchematicBit? bit = null,
            SchematicDirection? direction = null, string? cellType = null,
            string? referencedModule = null, int? pinBitOrdinal = null)
        {
            CheckName(name);
            if (identities.Count >= request.MaximumVisibleElements)
                throw new SchematicHandoffRejectedException("Visible selection budget exceeded.");
            string material = string.Join("\n", "cwstudio.ext02.selection/v2", digest,
                kind.ToString(), path, moduleId, elementId, name, netName ?? "",
                hdlIndex?.ToString(CultureInfo.InvariantCulture) ?? "", bit?.Id ?? "",
                direction?.ToString() ?? "", cellType ?? "", referencedModule ?? "",
                pinBitOrdinal?.ToString(CultureInfo.InvariantCulture) ?? "");
            string id = "ext02:" + Hash(Encoding.UTF8.GetBytes(material));
            if (!seenIds.Add(id))
                throw new SchematicHandoffRejectedException("Duplicate schematic selection identity.");
            identities.Add(new SchematicHandoffIdentity(id, kind, path, moduleId,
                elementId, name, netName, hdlIndex, bit?.Id, bit?.NumericId,
                bit?.Constant, direction, cellType, referencedModule, pinBitOrdinal));
        }

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (SchematicModule? module, string? path) = stack.Pop();
            if (++instances > MaximumInstanceCount)
                throw new SchematicHandoffRejectedException("Hierarchy expansion budget exceeded.");
            CheckName(module.Name);
            bool isVisible = path == selectedPath ||
                path.StartsWith(selectedPath + "/", StringComparison.Ordinal);
            if (path == selectedPath) matched = true;
            if (isVisible)
            {
                Add(SchematicHandoffIdentityKind.Module, path, module.Id, module.Id, module.Name);
                foreach (SchematicPort port in module.Ports)
                {
                    Add(SchematicHandoffIdentityKind.Port, path, module.Id, port.Id,
                        port.Vector.Name, direction: port.Direction);
                    AddVectorBits(SchematicHandoffIdentityKind.PortBit, path, module.Id,
                        port.Id, port.Vector, null, port.Direction);
                }
                foreach (SchematicNet net in module.Nets)
                {
                    Add(SchematicHandoffIdentityKind.Net, path, module.Id, net.Id,
                        net.Vector.Name, netName: net.Vector.Name);
                    AddVectorBits(SchematicHandoffIdentityKind.NetBit, path, module.Id,
                        net.Id, net.Vector, net.Vector.Name, null);
                }
                foreach (SchematicCell cell in module.Cells)
                {
                    string cellPath = AppendInstancePath(path, cell.Name);
                    Add(SchematicHandoffIdentityKind.Cell, cellPath, module.Id, cell.Id,
                        cell.Name, cellType: cell.Type, referencedModule: cell.ModuleReference);
                    foreach (SchematicPin pin in cell.Pins)
                    {
                        Add(SchematicHandoffIdentityKind.CellPin, cellPath, module.Id,
                            pin.Id, pin.Name, direction: pin.Direction);
                        for (int i = 0; i < pin.Bits.Count; ++i)
                            Add(SchematicHandoffIdentityKind.CellPinBit, cellPath, module.Id,
                                pin.Id, pin.Name, bit: pin.Bits[i],
                                direction: pin.Direction, pinBitOrdinal: i);
                    }
                }
            }
            // Instantiation, not declaration, is the identity scope. A reused module
            // therefore has distinct selection IDs for each instance of every net.
            for (int i = module.Cells.Count - 1; i >= 0; --i)
            {
                SchematicCell cell = module.Cells[i];
                if (cell.ModuleReference is string child)
                    stack.Push((modules[child], AppendInstancePath(path, cell.Name)));
            }
        }

        if (!matched)
            throw new SchematicHandoffRejectedException("Selected hierarchy instance does not exist.");
        SchematicHandoffIdentity[] array = identities.ToArray();
        string mapData = "cwstudio.ext02.map/v2\n" + digest + "\n" + selectedPath + "\n" +
            string.Join("\n", array.Select(x => x.SelectionId));
        // Requests accepted in uppercase must work with the returned LookupAsync.
        ExternalSchematicViewRequest canonicalRequest = request with { NetlistDigest = digest };
        return new SchematicHandoffPackage(owned, canonicalRequest, digest,
            Hash(Encoding.UTF8.GetBytes(mapData)), array);

        void AddVectorBits(SchematicHandoffIdentityKind kind, string path, string moduleId,
            string ownerId, SchematicVector vector, string? netName,
            SchematicDirection? direction)
        {
            for (int i = 0; i < vector.Bits.Count; ++i)
            {
                int hdlIndex = vector.Offset + (vector.Upto ? vector.Width - 1 - i : i);
                Add(kind, path, moduleId, ownerId, vector.Name,
                    netName, hdlIndex, vector.Bits[i], direction);
            }
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    // Narrow display safety gate over already inspector-validated JSON: handles
    // escaped \u003c / \u0026 as decoded text. No SVG/HTML parser is introduced.
    private static void RejectUnsafeJsonStrings(ReadOnlySpan<byte> json, CancellationToken ct)
    {
        Utf8JsonReader reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = 32 });
        int count = 0;
        while (reader.Read())
        {
            if ((++count & 1023) == 0) ct.ThrowIfCancellationRequested();
            if (reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName)
                CheckSafeText(reader.GetString()!);
        }
        ct.ThrowIfCancellationRequested();
    }

    private static string CanonicalSegment(string name)
    {
        CheckName(name);
        if (name is "." or "..")
            throw new SchematicHandoffRejectedException("Dot path segments are forbidden.");
        string segment = Uri.EscapeDataString(name);
        if (segment.Length > MaximumHierarchyPathLength)
            throw new SchematicHandoffRejectedException("Hierarchy path length budget exceeded.");
        return segment;
    }

    private static string AppendInstancePath(string parent, string name)
    {
        string segment = CanonicalSegment(name);
        if (parent.Length + 1L + segment.Length > MaximumHierarchyPathLength)
            throw new SchematicHandoffRejectedException("Hierarchy path length budget exceeded.");
        return parent + "/" + segment;
    }

    private static void CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new SchematicHandoffRejectedException("Empty schematic identity/path component.");
        CheckSafeText(name);
    }

    private static void CheckSafeText(string text)
    {
        if (text.Any(c => c is '<' or '>' or '&' ||
            char.IsControl(c) || char.IsSurrogate(c) ||
            char.GetUnicodeCategory(c) is UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            throw new SchematicHandoffRejectedException("Unsafe markup or control text in Yosys handoff.");
    }
}
