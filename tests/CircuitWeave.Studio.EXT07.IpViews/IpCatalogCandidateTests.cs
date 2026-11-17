using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration.External;
using CircuitWeave.Studio.Integration.External.IpViews;
using Xunit;

namespace CircuitWeave.Studio.EXT07.IpViews;

public sealed class IpCatalogCandidateTests
{
    private static readonly string Snapshot = new('a', 64);
    private static readonly string Revision = new('1', 40);
    private static readonly string Digest = new('b', 64);

    private static JsonObject Core(string id, string producer, string kind)
    {
        var isRdl = kind == "RegisterMap";
        var core = new JsonObject
        {
            ["coreId"] = id,
            ["producer"] = producer,
            ["kind"] = kind,
            ["revision"] = Revision,
            ["spdx"] = "Apache-2.0",
            ["noticePath"] = "licenses/NOTICE.txt",
            ["qualification"] = "Unqualified",
            ["files"] = new JsonArray(new JsonObject
            {
                ["path"] = isRdl ? "registers/top.rdl" : "rtl/top.sv",
                ["role"] = isRdl ? "registerSpec" : "rtl",
                ["sha256"] = Digest
            }),
            ["dependencies"] = new JsonArray(),
            ["parameters"] = new JsonArray(new JsonObject
            {
                ["name"] = "DATA_WIDTH", ["value"] = "32"
            }),
            ["bus"] = null,
            ["csr"] = null
        };
        if (producer == "PULPAXI")
        {
            core["dependencies"] = new JsonArray(new JsonObject
            {
                ["coreId"] = "pulp:common:fifo",
                ["revision"] = Revision,
                ["contentDigest"] = Digest
            });
            core["bus"] = new JsonObject
            {
                ["protocol"] = "AXI4",
                ["memoryBase"] = 4096UL,
                ["memorySize"] = 4096UL,
                ["latencyCycles"] = 2,
                ["clock"] = "clk_i",
                ["reset"] = "rst_ni",
                ["resetPolarity"] = "active-low"
            };
        }
        if (isRdl || producer == "PULPAXI")
            core["csr"] = new JsonObject
            {
                ["baseAddress"] = 4096UL,
                ["sizeBytes"] = 256UL,
                ["registers"] = new JsonArray(
                    new JsonObject
                    {
                        ["name"] = "CTRL", ["offsetBytes"] = 0UL,
                        ["widthBits"] = 32, ["access"] = "RW", ["resetValue"] = 0UL
                    },
                    new JsonObject
                    {
                        ["name"] = "STATUS", ["offsetBytes"] = 4UL,
                        ["widthBits"] = 32, ["access"] = "RO", ["resetValue"] = 0UL
                    })
            };
        return core;
    }

    private static JsonObject Fixture()
    {
        return new JsonObject
        {
            ["schemaVersion"] = IpCatalogCandidateReader.FixtureSchema,
            ["snapshotDigest"] = Snapshot,
            ["cores"] = new JsonArray(
                Core("acme:files:fusesoc", "FuseSoC", "Fileset"),
                Core("acme:files:bender", "Bender", "Fileset"),
                Core("acme:csr:peak", "PeakRDL", "RegisterMap"),
                Core("acme:csr:rggen", "RgGen", "RegisterMap"),
                Core("pulp:common:fifo", "PULPCommonCells", "Ip"),
                Core("pulp:axi:crossbar", "PULPAXI", "Ip"))
        };
    }

    private static byte[] Utf8(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString());
    private static string Sha(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static IpCatalogCandidateSnapshot Read(JsonNode node)
    {
        var bytes = Utf8(node);
        return ReadBytes(bytes);
    }

    private static IpCatalogCandidateSnapshot ReadBytes(byte[] bytes, string? role = null,
        string? artifactDigest = null, string? artifactSnapshot = null,
        string? activeSnapshot = null, string? evidence = null,
        string? providerId = null, string? licensePolicyDigest = null,
        string? targetDigest = null)
    {
        var artifact = new ExternalIpBuildArtifact(artifactSnapshot ?? Snapshot,
            role ?? IpCatalogCandidateReader.FixtureRole, artifactDigest ?? Sha(bytes),
            providerId, licensePolicyDigest, targetDigest, evidence);
        return IpCatalogCandidateReader.Read(artifact, bytes, activeSnapshot ?? Snapshot);
    }

    [Fact]
    public void SixProducersAndAllReadOnlyRowsAreProjectedDeterministically()
    {
        var a = Read(Fixture());
        var b = Read(Fixture());
        Assert.Equal(IpCatalogCandidateReader.FixtureSchema, a.SchemaVersion);
        Assert.Equal("FIXTURE CANDIDATE / UNQUALIFIED / NOT RUN", a.TrustLabel);
        Assert.Equal(6, a.Cores.Length);
        Assert.Equal(a.Cores.Select(c => c.CoreId), b.Cores.Select(c => c.CoreId));
        Assert.Equal(6, a.Cores.Select(c => c.Producer).Distinct().Count());
        Assert.All(a.Cores, c => Assert.Equal("Unqualified", c.Qualification));
        var rows = IpCatalogReadOnlyRows.Build(a);
        Assert.Equal(rows.ToArray(), IpCatalogReadOnlyRows.Build(b).ToArray());
        Assert.Contains(rows, r => r.Section == "Dependency" &&
            r.Value.Contains(Revision, StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Section == "License" &&
            r.Label.Contains("SPDX", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Section == "Register" &&
            r.Value.Contains("offset=0x4", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Section == "Bus" && r.Label == "Latency cycles (declared)");
        Assert.Contains(rows, r => r.Section == "Bus" && r.Label == "Clock");
        Assert.Contains(rows, r => r.Section == "Bus" && r.Label == "Reset");
        Assert.Contains(rows, r => r.Section == "Parameter");
        Assert.Contains(rows, r => r.Section == "Fileset");
        Assert.All(rows, r => Assert.Contains("NOT RUN", r.TrustLabel));
    }

    [Fact]
    public void PublishedDependencyCycleIsRejectedWhileAcyclicAndExternalReferencesRemainDeclarations()
    {
        var fixture = Fixture();
        var cores = fixture["cores"]!.AsArray();
        JsonObject Dependency(string id) => new()
        {
            ["coreId"] = id, ["revision"] = Revision, ["contentDigest"] = Digest
        };
        cores[0]!["dependencies"] = new JsonArray(Dependency("acme:files:bender"));
        cores[1]!["dependencies"] = new JsonArray(Dependency("external:missing:core"));
        Assert.Equal(6, Read(fixture).Cores.Length);
        cores[1]!["dependencies"] = new JsonArray(Dependency("acme:csr:peak"));
        cores[2]!["dependencies"] = new JsonArray(Dependency("acme:files:fusesoc"));
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    [Fact]
    public void BlockedCoreRemainsBlockedAndCannotBeShownAsVerified()
    {
        var fixture = Fixture();
        fixture["cores"]![5]!["qualification"] = "Blocked";
        var snapshot = Read(fixture);
        Assert.Equal("Blocked", snapshot.Cores.Single(c => c.Producer == "PULPAXI").Qualification);
        var rows = IpCatalogReadOnlyRows.Build(snapshot);
        Assert.Contains(rows, r => r.CoreId == "pulp:axi:crossbar" &&
            r.TrustLabel.Contains("Blocked", StringComparison.Ordinal) &&
            r.TrustLabel.Contains("NOT RUN", StringComparison.Ordinal));
    }

    [Fact]
    public void OnlyReaderCanMintAnAcceptedFixtureSnapshot()
    {
        Assert.DoesNotContain(typeof(IpCatalogCandidateSnapshot).GetConstructors(),
            constructor => constructor.IsPublic);
        Assert.DoesNotContain(typeof(IpCatalogCandidateSnapshot)
            .GetProperties(), property => property.SetMethod is { IsPublic: true });
    }

    [Theory]
    [InlineData("\u202a")]
    [InlineData("\u202c")]
    [InlineData("\u2066")]
    [InlineData("\u2069")]
    [InlineData("\u200f")]
    [InlineData("\u00ad")]
    [InlineData("\u200b")]
    [InlineData("\u2028")]
    [InlineData("\u2029")]
    public void DecodedDisplayStringsRejectUnicodeFormatAndSeparators(string marker)
    {
        var fixture = Fixture();
        fixture["cores"]![5]!["parameters"]![0]!["value"] = "before" + marker + "after";
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    [Fact]
    public void DecodedDisplayStringsKeepOrdinaryUnicode()
    {
        var fixture = Fixture();
        fixture["cores"]![5]!["parameters"]![0]!["value"] = "宽度 μ 🧪";
        var snapshot = Read(fixture);
        Assert.Equal("宽度 μ 🧪", snapshot.Cores.Single(c => c.CoreId == "pulp:axi:crossbar")
            .Parameters.Single(p => p.Name == "DATA_WIDTH").Value);
    }

    [Fact]
    public void InvalidUtf16EscapeIsRejectedAsInvalidCandidateData()
    {
        string json = Encoding.UTF8.GetString(Utf8(Fixture()))
            .Replace("\"value\":\"32\"", "\"value\":\"\\uD800\"", StringComparison.Ordinal);
        var error = Assert.Throws<InvalidDataException>(() =>
            ReadBytes(Encoding.UTF8.GetBytes(json)));
        Assert.Contains("Invalid Unicode string", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("future-production-schema")]
    [InlineData("stale-schema")]
    [InlineData("stale-snapshot")]
    [InlineData("duplicate-core")]
    [InlineData("csr-out-of-bounds")]
    [InlineData("csr-overlap")]
    [InlineData("csr-bus-out-of-bounds")]
    [InlineData("csr-reset-out-of-bounds")]
    [InlineData("missing-spdx")]
    [InlineData("unknown-spdx")]
    [InlineData("notice-traversal")]
    [InlineData("absolute-source-path")]
    [InlineData("source-path-traversal")]
    [InlineData("script-file")]
    [InlineData("script-field")]
    [InlineData("fake-verified")]
    [InlineData("unpinned-lock")]
    [InlineData("conflicting-lock")]
    [InlineData("duplicate-parameter")]
    [InlineData("duplicate-register")]
    [InlineData("duplicate-file")]
    [InlineData("address-overflow")]
    [InlineData("bad-bus-latency")]
    [InlineData("latency-as-string")]
    [InlineData("latency-as-null")]
    [InlineData("width-as-string")]
    [InlineData("width-as-null")]
    [InlineData("csr-base-misaligned")]
    [InlineData("windows-device-source")]
    [InlineData("windows-device-notice")]
    [InlineData("lowercase-none-license")]
    [InlineData("not-validated-license")]
    [InlineData("unrecognized-producer")]
    public void MalformedUnqualifiedOrUntrustedCandidateIsRejected(string scenario)
    {
        var json = Fixture();
        var cores = json["cores"]!.AsArray();
        var axi = cores[5]!.AsObject();
        var csr = axi["csr"]!.AsObject();
        var regs = csr["registers"]!.AsArray();
        var dep = axi["dependencies"]!.AsArray()[0]!.AsObject();
        switch (scenario)
        {
            case "future-production-schema": json["schemaVersion"] = "cwstudio.ipcatalog/v1"; break;
            case "stale-schema": json["schemaVersion"] = "cwstudio.ipcatalog.fixture/v0"; break;
            case "stale-snapshot": json["snapshotDigest"] = new string('c', 64); break;
            case "duplicate-core": cores.Add(cores[0]!.DeepClone()); break;
            case "csr-out-of-bounds": regs[1]!["offsetBytes"] = 256UL; break;
            case "csr-overlap": regs[1]!["offsetBytes"] = 0UL; break;
            case "csr-bus-out-of-bounds": csr["baseAddress"] = 8192UL; break;
            case "csr-reset-out-of-bounds":
                regs[0]!["widthBits"] = 8;
                regs[0]!["resetValue"] = 256UL; break;
            case "missing-spdx": axi.Remove("spdx"); break;
            case "unknown-spdx": axi["spdx"] = "NOASSERTION"; break;
            case "notice-traversal": axi["noticePath"] = "../licenses/NOTICE.txt"; break;
            case "absolute-source-path": axi["files"]![0]!["path"] = "/tmp/evil.sv"; break;
            case "source-path-traversal": axi["files"]![0]!["path"] = "rtl/../secret.sv"; break;
            case "script-file": axi["files"]![0]!["path"] = "rtl/gen.sh"; break;
            case "script-field": axi["command"] = "bash -c 'evil'"; break;
            case "fake-verified": axi["qualification"] = "Verified"; break;
            case "unpinned-lock": dep["revision"] = "main"; break;
            case "conflicting-lock": dep["revision"] = new string('f', 40); break;
            case "duplicate-parameter":
                axi["parameters"]!.AsArray().Add(axi["parameters"]![0]!.DeepClone()); break;
            case "duplicate-register": regs[1]!["name"] = "CTRL"; break;
            case "duplicate-file":
                axi["files"]!.AsArray().Add(axi["files"]![0]!.DeepClone()); break;
            case "address-overflow":
                axi["bus"]!["memoryBase"] = ulong.MaxValue; break;
            case "bad-bus-latency": axi["bus"]!["latencyCycles"] = -1; break;
            case "latency-as-string": axi["bus"]!["latencyCycles"] = "2"; break;
            case "latency-as-null": axi["bus"]!["latencyCycles"] = null; break;
            case "width-as-string": regs[0]!["widthBits"] = "32"; break;
            case "width-as-null": regs[0]!["widthBits"] = null; break;
            case "csr-base-misaligned": csr["baseAddress"] = 4098UL; break;
            case "windows-device-source": axi["files"]![0]!["path"] = "rtl/CON.sv"; break;
            case "windows-device-notice": axi["noticePath"] = "licenses/NUL.txt"; break;
            case "lowercase-none-license": axi["spdx"] = "none"; break;
            case "not-validated-license": axi["spdx"] = "NOT_VALIDATED"; break;
            case "unrecognized-producer": axi["producer"] = "GenericShell"; break;
            default: throw new InvalidOperationException(scenario);
        }
        Assert.Throws<InvalidDataException>(() => Read(json));
    }

    [Fact]
    public void DuplicateJsonPropertyIsRejectedBeforeDeserializing()
    {
        var json = Fixture().ToJsonString();
        json = json.Replace("\"spdx\":\"Apache-2.0\"",
            "\"spdx\":\"Apache-2.0\",\"spdx\":\"MIT\"", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => ReadBytes(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void HashRoleEvidenceAndActiveSnapshotAreIndependentRefusalGates()
    {
        var bytes = Utf8(Fixture());
        Assert.Throws<InvalidDataException>(() =>
            ReadBytes(bytes, artifactDigest: new string('0', 64)));
        Assert.Throws<InvalidDataException>(() => ReadBytes(bytes, role: "ip-catalog"));
        Assert.Throws<InvalidDataException>(() =>
            ReadBytes(bytes, activeSnapshot: new string('c', 64)));
        Assert.Throws<InvalidDataException>(() =>
            ReadBytes(bytes, evidence: new string('d', 64)));
        Assert.Throws<InvalidDataException>(() =>
            ReadBytes(bytes, artifactSnapshot: new string('c', 64)));
        Assert.Throws<InvalidDataException>(() =>
            ReadBytes(bytes, providerId: "compiler-fixture"));
        Assert.Throws<InvalidDataException>(() =>
            ReadBytes(bytes, licensePolicyDigest: new string('e', 64)));
        Assert.Throws<InvalidDataException>(() =>
            ReadBytes(bytes, targetDigest: new string('f', 64)));
    }

    [Fact]
    public void MaximalBoundedCsrWindowRemainsValidWithoutQuadraticOverlapChecks()
    {
        // 8,192 legal 32-bit registers fit within the 1 MiB JSON budget.
        // Together with the malformed/overlap tests, this protects the
        // sorted-adjacent overlap algorithm against accidental regression.
        var fixture = Fixture();
        var axi = fixture["cores"]![5]!.AsObject();
        var csr = axi["csr"]!.AsObject();
        csr["sizeBytes"] = 32768UL;
        axi["bus"]!["memorySize"] = 65536UL;
        var regs = new JsonArray();
        for (var i = 0; i < 8192; i++)
            regs.Add(new JsonObject
            {
                ["name"] = "R" + i.ToString("D4"),
                ["offsetBytes"] = (ulong)(i * 4),
                ["widthBits"] = 32,
                ["access"] = "RW",
                ["resetValue"] = 0UL
            });
        csr["registers"] = regs;
        var data = Utf8(fixture);
        Assert.InRange(data.Length, 1, IpCatalogCandidateReader.MaxPayloadBytes);
        var snapshot = ReadBytes(data);
        Assert.Equal(8192, snapshot.Cores.Single(c => c.Producer == "PULPAXI").Csr!.Registers.Length);
    }

    [Fact]
    public void PayloadLimitMalformedJsonAndCommandsCannotBecomeExecution()
    {
        var excessive = new byte[IpCatalogCandidateReader.MaxPayloadBytes + 1];
        Assert.Throws<InvalidDataException>(() => ReadBytes(excessive));
        Assert.Throws<InvalidDataException>(() => ReadBytes(Encoding.UTF8.GetBytes("{")));
        var fixture = Fixture();
        fixture["cores"]![5]!["parameters"]![0]!["value"] =
            "ignored-as-text; never a launch request";
        var rows = IpCatalogReadOnlyRows.Build(Read(fixture));
        Assert.Contains(rows, row => row.Section == "Parameter" &&
            row.Value == "ignored-as-text; never a launch request");
    }
}
