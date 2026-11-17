// EXT07: strictly data-only, fixture-candidate IP/CSR projection.
// Neither the JSON nor its SHA is producer attestation or qualification.
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration.External.IpViews;

public sealed record IpFileView(string Path, string Role, string Sha256);
public sealed record IpDependencyView(string CoreId, string LockedRevision, string ContentDigest);
public sealed record IpParameterView(string Name, string Value);
public sealed record IpBusView(string Protocol, ulong MemoryBase, ulong MemorySize,
    int LatencyCycles, string Clock, string Reset, string ResetPolarity);
public sealed record IpRegisterView(string Name, ulong OffsetBytes, int WidthBits,
    string Access, ulong ResetValue);
public sealed record IpCsrView(ulong BaseAddress, ulong SizeBytes,
    ImmutableArray<IpRegisterView> Registers);
public sealed record IpCoreView(string CoreId, string Producer, string Kind,
    string LockedRevision, string SpdxIdentifier, string NoticePath,
    string Qualification, ImmutableArray<IpFileView> Files,
    ImmutableArray<IpDependencyView> Dependencies, ImmutableArray<IpParameterView> Parameters,
    IpBusView? Bus, IpCsrView? Csr);
/// <summary>
/// Only the bounded fixture reader can create a snapshot. Keeping the constructor
/// internal prevents fabricated public DTOs from masquerading as admitted results.
/// The snapshot still is NOT producer evidence or IP qualification.
/// </summary>
public sealed record IpCatalogCandidateSnapshot
{
    internal IpCatalogCandidateSnapshot(string schemaVersion, string snapshotDigest,
        string artifactDigest, string trustLabel, ImmutableArray<IpCoreView> cores)
    {
        SchemaVersion = schemaVersion;
        SnapshotDigest = snapshotDigest;
        ArtifactDigest = artifactDigest;
        TrustLabel = trustLabel;
        Cores = cores;
    }

    public string SchemaVersion { get; }
    public string SnapshotDigest { get; }
    public string ArtifactDigest { get; }
    public string TrustLabel { get; }
    public ImmutableArray<IpCoreView> Cores { get; }
}

/// <summary>
/// An immutable display-only projection of an explicitly supplied fixture candidate.
/// Does not read a workspace path, resolve files, install tools, or execute scripts.
/// In particular this class MUST NOT be used to admit a future producer schema.
/// </summary>
public static class IpCatalogCandidateReader
{
    public const string FixtureSchema = "cwstudio.ipcatalog.fixture/v1";
    public const string FixtureRole = "ip-catalog-fixture";
    public const int MaxPayloadBytes = 1024 * 1024;

    /// <summary>
    /// Consumes already-bound bytes from a caller-supplied immutable artifact.
    /// A matching digest checks byte identity only, never authenticity or proof.
    /// </summary>
    public static IpCatalogCandidateSnapshot Read(ExternalIpBuildArtifact artifact,
        ReadOnlyMemory<byte> bytes, string activeSnapshotDigest)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        if (artifact.Role != FixtureRole ||
            // These are *not* independently checked in the fixture consumer.
            // Reject rather than silently ignoring alleged provider, policy,
            // target or proof identities that might be mistaken for approval.
            artifact.IpProviderId is not null ||
            artifact.LicensePolicyDigest is not null ||
            artifact.TargetDigest is not null ||
            artifact.QualificationEvidenceDigest is not null ||
            !Digest(artifact.SnapshotDigest) || !Digest(activeSnapshotDigest) ||
            !Digest(artifact.ArtifactDigest) ||
            artifact.SnapshotDigest != activeSnapshotDigest)
            throw Fail("Non-fixture role, evidence claim or stale snapshot.");
        if (bytes.Length is 0 or > MaxPayloadBytes)
            throw Fail("IP candidate payload exceeds the 1 MiB bound or is empty.");
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(bytes.Span)),
            artifact.ArtifactDigest, StringComparison.OrdinalIgnoreCase))
            throw Fail("Candidate payload SHA-256 differs from pinned artifact.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = 24 });
            RejectDuplicateKeys(doc.RootElement);
            JsonElement root = doc.RootElement;
            Fields(root, "schemaVersion", "snapshotDigest", "cores");
            if (Text(root, "schemaVersion") != FixtureSchema)
                throw Fail("Unsupported IP candidate schema; producer schema is not admitted.");
            if (Text(root, "snapshotDigest") != activeSnapshotDigest)
                throw Fail("Stale or mismatched producer snapshot identity.");

            List<IpCoreView> cores = new List<IpCoreView>();
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement item in Array(Prop(root, "cores"), 256))
            {
                IpCoreView core = ReadCore(item);
                if (!ids.Add(core.CoreId)) throw Fail("Duplicate core identity.");
                cores.Add(core);
            }
            if (cores.Count == 0) throw Fail("Empty catalog is not a published view.");
            Dictionary<string, IpCoreView> byId = cores.ToDictionary(c => c.CoreId, StringComparer.OrdinalIgnoreCase);
            foreach (IpCoreView core in cores)
                foreach (IpDependencyView dependency in core.Dependencies)
                {
                    if (dependency.CoreId.Equals(core.CoreId, StringComparison.OrdinalIgnoreCase))
                        throw Fail("Self-referential IP dependency.");
                    if (byId.TryGetValue(dependency.CoreId, out IpCoreView? target) &&
                        dependency.LockedRevision != target.LockedRevision)
                        throw Fail("Dependency lock conflicts with published core revision.");
                }
            // Only edges whose target is in this candidate are inspectable. An
            // external reference is retained as a declaration, not resolved.
            Dictionary<string, byte> visit = new(StringComparer.OrdinalIgnoreCase);
            foreach (IpCoreView core in cores) CheckDependencyCycles(core);

            void CheckDependencyCycles(IpCoreView core)
            {
                if (visit.TryGetValue(core.CoreId, out byte state))
                {
                    if (state == 1) throw Fail("Cyclic published IP dependencies.");
                    return;
                }
                visit.Add(core.CoreId, 1);
                foreach (IpDependencyView dependency in core.Dependencies)
                    if (byId.TryGetValue(dependency.CoreId, out IpCoreView? target))
                        CheckDependencyCycles(target);
                visit[core.CoreId] = 2;
            }
            return new(FixtureSchema, activeSnapshotDigest, artifact.ArtifactDigest,
                "FIXTURE CANDIDATE / UNQUALIFIED / NOT RUN",
                cores.OrderBy(c => c.CoreId, StringComparer.Ordinal).ToImmutableArray());
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Malformed bounded IP candidate JSON.", ex);
        }
    }

    private static IpCoreView ReadCore(JsonElement item)
    {
        Fields(item, "coreId", "producer", "kind", "revision", "spdx", "noticePath",
            "qualification", "files", "dependencies", "parameters", "bus", "csr");
        string id = Text(item, "coreId");
        if (id.Length > 160 || !id.All(c => IsWord(c) || c is ':' or '.' or '-' or '/'))
            throw Fail("Invalid stable core ID.");
        string producer = Text(item, "producer");
        string kind = Text(item, "kind");
        string expected = producer switch
        {
            "FuseSoC" or "Bender" => "Fileset",
            "PeakRDL" or "RgGen" => "RegisterMap",
            "PULPCommonCells" or "PULPAXI" => "Ip",
            _ => throw Fail("Unrecognized IP producer.")
        };
        if (kind != expected) throw Fail("IP producer/kind mismatch.");
        string revision = Text(item, "revision");
        if (!Revision(revision)) throw Fail("Core revision must be a pinned 40-digit commit.");
        string spdx = Text(item, "spdx");
        if (!Spdx(spdx)) throw Fail("Missing, ambiguous or unsupported SPDX identifier.");
        string noticePath = SafePath(Text(item, "noticePath"), false);
        string qualification = Text(item, "qualification");
        if (qualification is not ("Unqualified" or "Blocked"))
            throw Fail("Fixture cannot claim qualification or verification.");

        List<IpFileView> files = new List<IpFileView>();
        HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement file in Array(Prop(item, "files"), 4096))
        {
            Fields(file, "path", "role", "sha256");
            string path = SafePath(Text(file, "path"), true);
            if (!paths.Add(path)) throw Fail("Duplicate or case-aliased file path.");
            string role = Text(file, "role");
            if (role is not ("rtl" or "include" or "data" or "registerSpec"))
                throw Fail("Executable/script file roles are forbidden.");
            string sha = Text(file, "sha256");
            if (!Digest(sha)) throw Fail("Unpinned source file.");
            files.Add(new(path, role, sha));
        }
        List<IpDependencyView> dependencies = new List<IpDependencyView>();
        HashSet<string> seenDeps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement dep in Array(Prop(item, "dependencies"), 512))
        {
            Fields(dep, "coreId", "revision", "contentDigest");
            string depId = Text(dep, "coreId");
            if (depId.Length > 160 ||
                !depId.All(c => IsWord(c) || c is ':' or '.' or '-' or '/'))
                throw Fail("Invalid dependency ID.");
            if (!seenDeps.Add(depId)) throw Fail("Duplicate locked dependency.");
            string lockRevision = Text(dep, "revision");
            string contentDigest = Text(dep, "contentDigest");
            if (!Revision(lockRevision) || !Digest(contentDigest))
                throw Fail("Dependency lacks an immutable revision/content digest.");
            dependencies.Add(new(depId, lockRevision, contentDigest));
        }
        List<IpParameterView> parameters = new List<IpParameterView>();
        HashSet<string> paramNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement parameter in Array(Prop(item, "parameters"), 512))
        {
            Fields(parameter, "name", "value");
            string name = Symbol(Text(parameter, "name"));
            if (!paramNames.Add(name)) throw Fail("Duplicate parameter.");
            parameters.Add(new(name, Text(parameter, "value")));
        }
        JsonElement busElement = Prop(item, "bus");
        IpBusView? bus = busElement.ValueKind == JsonValueKind.Null ? null : ReadBus(busElement);
        JsonElement csrElement = Prop(item, "csr");
        IpCsrView? csr = csrElement.ValueKind == JsonValueKind.Null ? null : ReadCsr(csrElement);
        if (kind == "RegisterMap" && csr is null)
            throw Fail("Register-map producer lacks a CSR address map.");
        if (producer == "PULPAXI" && bus is null)
            throw Fail("AXI IP lacks bus clock/reset and memory metadata.");
        if (csr is not null && bus is not null)
        {
            ulong busEnd = End(bus.MemoryBase, bus.MemorySize);
            ulong csrEnd = End(csr.BaseAddress, csr.SizeBytes);
            if (csr.BaseAddress < bus.MemoryBase || csrEnd > busEnd)
                throw Fail("CSR address range exceeds declared bus memory bounds.");
        }
        return new(id, producer, kind, revision, spdx, noticePath, qualification,
            files.OrderBy(f => f.Path, StringComparer.Ordinal).ToImmutableArray(),
            dependencies.OrderBy(d => d.CoreId, StringComparer.Ordinal).ToImmutableArray(),
            parameters.OrderBy(p => p.Name, StringComparer.Ordinal).ToImmutableArray(),
            bus, csr);
    }

    private static IpBusView ReadBus(JsonElement bus)
    {
        Fields(bus, "protocol", "memoryBase", "memorySize", "latencyCycles",
            "clock", "reset", "resetPolarity");
        string protocol = Text(bus, "protocol");
        if (protocol is not ("AXI4" or "AXI4-Lite" or "APB" or "Wishbone"))
            throw Fail("Unknown bus protocol.");
        ulong start = Unsigned(bus, "memoryBase");
        ulong size = Unsigned(bus, "memorySize");
        End(start, size);
        JsonElement latency = Prop(bus, "latencyCycles");
        if (latency.ValueKind != JsonValueKind.Number ||
            !latency.TryGetInt32(out int cycles) || cycles < 0 || cycles > 1000000)
            throw Fail("Invalid bounded bus latency.");
        string polarity = Text(bus, "resetPolarity");
        if (polarity is not ("active-low" or "active-high"))
            throw Fail("Invalid reset polarity.");
        return new(protocol, start, size, cycles,
            Symbol(Text(bus, "clock")), Symbol(Text(bus, "reset")), polarity);
    }

    private static IpCsrView ReadCsr(JsonElement csr)
    {
        Fields(csr, "baseAddress", "sizeBytes", "registers");
        ulong start = Unsigned(csr, "baseAddress");
        ulong size = Unsigned(csr, "sizeBytes");
        End(start, size);
        List<IpRegisterView> registers = new List<IpRegisterView>();
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<(ulong Start, ulong End)> ranges = new List<(ulong Start, ulong End)>();
        foreach (JsonElement reg in Array(Prop(csr, "registers"), 8192))
        {
            Fields(reg, "name", "offsetBytes", "widthBits", "access", "resetValue");
            string name = Symbol(Text(reg, "name"));
            if (!names.Add(name)) throw Fail("Duplicate register name.");
            ulong offset = Unsigned(reg, "offsetBytes");
            JsonElement width = Prop(reg, "widthBits");
            if (width.ValueKind != JsonValueKind.Number ||
                !width.TryGetInt32(out int bits) || bits is not (8 or 16 or 32 or 64))
                throw Fail("Unsupported CSR register width.");
            ulong bytes = (ulong)(bits / 8);
            if (offset > size || bytes > size - offset ||
                // A relative offset can be aligned while the actual address
                // is misaligned if baseAddress is not aligned.
                (start + offset) % bytes != 0)
                throw Fail("CSR register out of bounds or misaligned.");
            ranges.Add((offset, End(offset, bytes)));
            string access = Text(reg, "access");
            if (access is not ("RO" or "RW" or "WO" or "W1C"))
                throw Fail("Unknown CSR access mode.");
            ulong reset = Unsigned(reg, "resetValue");
            if (bits < 64 && reset >= (1UL << bits))
                throw Fail("CSR reset value exceeds register width.");
            registers.Add(new(name, offset, bits, access, reset));
        }
        // Sorting once is O(n log n), unlike per-register Any() (O(n²));
        // essential for hostile but within-budget 8192-register candidates.
        ranges.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        for (int i = 1; i < ranges.Count; i++)
            if (ranges[i].Start < ranges[i - 1].End)
                throw Fail("Overlapping CSR register addresses.");
        return new(start, size,
            registers.OrderBy(r => r.OffsetBytes).ThenBy(r => r.Name, StringComparer.Ordinal)
                .ToImmutableArray());
    }

    private static ulong End(ulong start, ulong size)
    {
        if (size == 0 || size > ulong.MaxValue - start)
            throw Fail("Zero length or overflowing address range.");
        return start + size;
    }

    private static ulong Unsigned(JsonElement item, string property)
    {
        JsonElement value = Prop(item, property);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetUInt64(out ulong number))
            throw Fail("Expected unsigned integer: " + property);
        return number;
    }

    private static string Symbol(string value)
    {
        if (value.Length > 96 || !(char.IsAsciiLetter(value[0]) || value[0] == '_') ||
            !value.Skip(1).All(c => IsWord(c) || c is '.' or '$'))
            throw Fail("Invalid signal, register or parameter identifier.");
        return value;
    }

    private static string SafePath(string path, bool artifact)
    {
        if (path.Length > 240 || path[0] == '/' ||
            path.Split('/').Any(s => s is "" or "." or ".." ||
                s.Any(c => !(IsWord(c) || c is '.' or '-')) ||
                IsWindowsDeviceName(s)))
            throw Fail("Untrusted path (must be portable relative data-only path).");
        if (artifact)
        {
            string extension = Path.GetExtension(path);
            if (extension is not (".sv" or ".v" or ".svh" or ".vh" or ".rdl" or
                ".json" or ".yaml" or ".yml" or ".mem" or ".hex" or ".txt"))
                throw Fail("Scripts, binaries and other unreviewed file types are refused.");
        }
        else if (!(path.EndsWith(".txt", StringComparison.Ordinal) ||
                   path.EndsWith(".md", StringComparison.Ordinal)))
            throw Fail("NOTICE path must be a relative text reference.");
        return path;
    }

    // Display paths must never later be accepted by a Windows path resolver
    // as DOS devices (including e.g. CON.sv or LPT1.rdl).
    private static bool IsWindowsDeviceName(string segment)
    {
        string stem = segment.Split('.')[0];
        return stem.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
            (stem.Length == 4 &&
                (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                 stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
                stem[3] is >= '1' and <= '9');
    }

    private static bool IsWord(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';
    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Revision(string? value) => value is { Length: 40 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Spdx(string value) =>
        value.Length <= 80 &&
        !new[] { "NOASSERTION", "NONE", "UNKNOWN", "UNLICENSED", "NOT_VALIDATED" }
            .Contains(value, StringComparer.OrdinalIgnoreCase) &&
        char.IsAsciiLetterOrDigit(value[0]) &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+');

    private static JsonElement Prop(JsonElement item, string property) =>
        item.TryGetProperty(property, out JsonElement value) ? value :
            throw Fail("Missing required field: " + property);
    private static string Text(JsonElement item, string property)
    {
        JsonElement value = Prop(item, property);
        if (value.ValueKind != JsonValueKind.String)
            throw Fail("Missing string: " + property);
        string text;
        try { text = value.GetString()!; }
        catch (InvalidOperationException ex)
        {
            throw new InvalidDataException("Invalid Unicode string in IP candidate field: " + property, ex);
        }
        if (text.Length is 0 or > 256 || HasUnpairedSurrogate(text) || text.EnumerateRunes().Any(rune =>
                Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            throw Fail("Invalid candidate display string: " + property);
        return text;
    }
    private static bool HasUnpairedSurrogate(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]))
            {
                if (++i >= text.Length || !char.IsLowSurrogate(text[i])) return true;
            }
            else if (char.IsLowSurrogate(text[i])) return true;
        }
        return false;
    }
    private static IEnumerable<JsonElement> Array(JsonElement element, int max)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() > max)
            throw Fail("Invalid or oversized candidate collection.");
        return element.EnumerateArray();
    }
    private static void Fields(JsonElement item, params string[] required)
    {
        if (item.ValueKind != JsonValueKind.Object)
            throw Fail("Expected a schema object.");
        HashSet<string> expected = new HashSet<string>(required, StringComparer.Ordinal);
        foreach (JsonProperty property in item.EnumerateObject())
            if (!expected.Remove(property.Name))
                throw Fail("Unexpected or duplicate schema field: " + property.Name);
        if (expected.Count != 0)
            throw Fail("Required producer fields are missing.");
    }
    private static void RejectDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!seen.Add(property.Name)) throw Fail("Duplicate JSON property.");
                RejectDuplicateKeys(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in element.EnumerateArray())
                RejectDuplicateKeys(child);
    }
    private static InvalidDataException Fail(string why) =>
        new("EXT07 candidate refused: " + why);
}
