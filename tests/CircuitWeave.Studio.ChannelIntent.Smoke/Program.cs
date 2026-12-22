using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value);
static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
static void Refuse(Action action, string message)
{
    try { action(); }
    catch (InvalidDataException) { return; }
    throw new InvalidOperationException(message);
}

// Synthetic canonical HWIR and sequential intent. The extra port is deliberately absent from the channel rows.
const string DomainPrefix = "CircuitWeave/HWIR/canonical/v1\n";
byte[] BuildHwir(string extraPort)
{
    string ports = "[" + string.Join(",", new[]
    {
        "{\"name\":\"clk\",\"direction\":\"Input\",\"type\":{\"width\":1,\"signedness\":\"Unsigned\",\"fourState\":false},\"kind\":\"Clock\",\"clockDomain\":\"clk\"}",
        "{\"name\":\"validA\",\"direction\":\"Output\",\"type\":{\"width\":1,\"signedness\":\"Unsigned\",\"fourState\":false},\"kind\":\"Data\",\"clockDomain\":null}",
        "{\"name\":\"readyA\",\"direction\":\"Input\",\"type\":{\"width\":1,\"signedness\":\"Unsigned\",\"fourState\":false},\"kind\":\"Data\",\"clockDomain\":null}",
        "{\"name\":\"payloadA\",\"direction\":\"Output\",\"type\":{\"width\":8,\"signedness\":\"Unsigned\",\"fourState\":false},\"kind\":\"Data\",\"clockDomain\":null}",
        "{\"name\":\"" + JsonSerializer.Serialize(extraPort)[1..^1] + "\",\"direction\":\"Input\",\"type\":{\"width\":8,\"signedness\":\"Unsigned\",\"fourState\":false},\"kind\":\"Data\",\"clockDomain\":null}"
    }) + "]";
    return Utf8("{\"schemaVersion\":\"hwir/v0.1\",\"domain\":\"CircuitWeave/HWIR/canonical/v1\",\"topModule\":\"pipe\",\"modules\":[{\"id\":\"pipe\",\"name\":\"pipe\",\"ports\":" + ports + ",\"nodes\":[{\"id\":\"a\",\"kind\":\"channel\",\"clockDomain\":\"clk\",\"payloadType\":{\"width\":8,\"signedness\":\"Unsigned\",\"fourState\":false},\"valid\":\"validA\",\"ready\":\"readyA\"}],\"contract\":{\"kind\":\"Clocked\",\"reset\":null},\"clockDomains\":[{\"name\":\"clk\",\"edge\":\"Rising\",\"resetName\":null}]}],\"toolchain\":{},\"evidence\":[]}");
}
(byte[] Hwir, byte[] Intent, byte[] Sidecar) Build(string extraPort)
{
    byte[] hwir = BuildHwir(extraPort);
    using IncrementalHash domain = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    domain.AppendData(Utf8(DomainPrefix));
    domain.AppendData(hwir);
    string domainPin = Convert.ToHexStringLower(domain.GetHashAndReset());
    byte[] intent = Utf8("{\"version\":\"cw-sequential-intent/v1\",\"canonicalHwirSha256\":\"" + domainPin + "\",\"goldenSourceSha256\":\"" + new string('a',64) + "\",\"clocks\":[{\"moduleId\":\"pipe\",\"clockPort\":\"clk\",\"edge\":\"Rising\",\"reset\":null,\"enablePort\":null,\"stallPort\":null}],\"memories\":[],\"channels\":[{\"moduleId\":\"pipe\",\"channelNodeId\":\"a\",\"payloadPort\":\"payloadA\",\"validPort\":\"validA\",\"readyPort\":\"readyA\",\"holdPayloadWhileStalled\":true}],\"cpu\":null}");
    string intentPin = Hash(intent);
    byte[] sidecar = Utf8("{\"schema\":\"circuitweave.csharp-hls-channel-intent/v1\",\"canonicalHwirSha256\":\"" + domainPin + "\",\"sequentialIntentSha256\":\"" + intentPin + "\",\"channels\":[{\"moduleId\":\"pipe\",\"channelNodeId\":\"a\",\"clockPort\":\"clk\",\"payloadPort\":\"payloadA\",\"validPort\":\"validA\",\"readyPort\":\"readyA\",\"protocol\":\"ready-valid\",\"holdPayloadWhileStalled\":true}]}");
    return (hwir, intent, sidecar);
}
void CheckRead(string extraPort)
{
    var fixture = Build(extraPort);
    IReadOnlyList<StudioDeclaredChannelIntent> rows = StudioChannelIntentReader.Read(fixture.Sidecar,
        Hash(fixture.Sidecar), fixture.Hwir, Hash(fixture.Hwir), fixture.Intent, Hash(fixture.Intent), CancellationToken.None);
    Require(rows is [{ ModuleId: "pipe", ChannelNodeId: "a", ClockPort: "clk", PayloadPort: "payloadA", ValidPort: "validA", ReadyPort: "readyA" }],
        "Studio consumer changed the synthetic channel mapping.");
}
void CheckRefused(string extraPort)
{
    var fixture = Build(extraPort);
    Refuse(() => StudioChannelIntentReader.Read(fixture.Sidecar, Hash(fixture.Sidecar), fixture.Hwir,
        Hash(fixture.Hwir), fixture.Intent, Hash(fixture.Intent), CancellationToken.None),
        "Studio accepted an oversized synthetic HWIR port identifier.");
}

CheckRead(new string('x', 1024));
CheckRefused(new string('я', 512) + "x"); // 1025 UTF-8 bytes
CheckRefused(new string('я', 513)); // 1026 UTF-8 bytes
var stale = Build(new string('x', 1024));
Refuse(() => StudioChannelIntentReader.Read(stale.Sidecar, new string('0',64), stale.Hwir,
    Hash(stale.Hwir), stale.Intent, Hash(stale.Intent), CancellationToken.None),
    "Studio accepted a mismatched sidecar pin.");
Refuse(() => StudioChannelIntentReader.Read(stale.Sidecar, Hash(stale.Sidecar), stale.Hwir,
    new string('0',64), stale.Intent, Hash(stale.Intent), CancellationToken.None),
    "Studio accepted a mismatched canonical HWIR artifact pin.");
Refuse(() => StudioChannelIntentReader.Read(stale.Sidecar, Hash(stale.Sidecar), stale.Hwir,
    Hash(stale.Hwir), stale.Intent, new string('0',64), CancellationToken.None),
    "Studio accepted a mismatched independent sequential-intent pin.");
byte[] changedIntent = (byte[])stale.Intent.Clone();
changedIntent[^2] ^= 1;
Refuse(() => StudioChannelIntentReader.Read(stale.Sidecar, Hash(stale.Sidecar), stale.Hwir,
    Hash(stale.Hwir), changedIntent, Hash(stale.Intent), CancellationToken.None),
    "Studio accepted changed intent bytes under the old independent pin.");
using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try
    {
        StudioChannelIntentReader.Read(stale.Sidecar, Hash(stale.Sidecar), stale.Hwir,
            Hash(stale.Hwir), stale.Intent, Hash(stale.Intent), cancelled.Token);
        throw new InvalidOperationException("Studio channel-intent reader ignored cancellation.");
    }
    catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
}
Console.WriteLine("A3 synthetic Studio channel-intent consumer: exact pins, cancellation, and 1024/1025/1026-byte port boundary PASS");
