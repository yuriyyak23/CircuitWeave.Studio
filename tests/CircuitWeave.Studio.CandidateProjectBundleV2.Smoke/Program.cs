using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;

const string fixtureDir = "Fixtures/prototype-project-bundle-v2";
string bundlePath = Path.Combine(AppContext.BaseDirectory, fixtureDir, "synthetic-candidate-rtl.json");
string pinsPath = Path.Combine(AppContext.BaseDirectory, fixtureDir, "expected-pins.json");
if (!File.Exists(bundlePath) || !File.Exists(pinsPath))
{
    Console.Error.WriteLine("SyntheticFixtureOnly Core V2 fixture is not available yet; no synthetic fixture was created by this smoke.");
    return 2;
}

byte[] bundle = await File.ReadAllBytesAsync(bundlePath);
using JsonDocument bundleDoc = JsonDocument.Parse(bundle);
using JsonDocument pinsDoc = JsonDocument.Parse(await File.ReadAllBytesAsync(pinsPath));
JsonElement root = bundleDoc.RootElement;
JsonElement pinsElement = pinsDoc.RootElement;
if (pinsElement.GetProperty("fixtureStatus").GetString() != "synthetic/test-only; not production evidence")
    throw new InvalidDataException("Fixture must remain explicitly synthetic/test-only.");
JsonElement run = root.GetProperty("run");
JsonElement declaration = root.GetProperty("selectedDeclaration");
JsonElement design = root.GetProperty("designSet");
JsonElement rtl = root.GetProperty("rtl");
StudioPrototypeProjectBundleExpectationV2 pins = new(
    pinsElement.GetProperty("runId").GetString()!, pinsElement.GetProperty("requestSha256").GetString()!,
    pinsElement.GetProperty("cscCaptureSha256").GetString()!, pinsElement.GetProperty("candidateHandoffSha256").GetString()!,
    run.GetProperty("producerId").GetString()!, run.GetProperty("producerSha256").GetString()!,
    pinsElement.GetProperty("selectedSourcePath").GetString()!, pinsElement.GetProperty("selectedSourceSha256").GetString()!,
    pinsElement.GetProperty("declaringType").GetString()!, pinsElement.GetProperty("methodSignature").GetString()!,
    pinsElement.GetProperty("selectedSymbolSha256").GetString()!, design.GetProperty("topModule").GetString()!,
    design.GetProperty("canonicalHwirSha256").GetString()!, design.GetProperty("candidateDesignDigest").GetString()!,
    pinsElement.GetProperty("rtlTopModule").GetString()!, pinsElement.GetProperty("emitterReceiptSha256").GetString()!,
    pinsElement.GetProperty("profileSha256").GetString()!, pinsElement.GetProperty("rtlPath").GetString()!,
    pinsElement.GetProperty("rtlSha256").GetString()!);
int checks = 0;
void Check(bool ok, string name) { checks++; if (!ok) throw new InvalidOperationException(name); }
static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
void Refuses(byte[] bytes, StudioPrototypeProjectBundleExpectationV2 expected, string name)
{
    bool refused = false;
    try { _ = CSharpHlsPrototypeProjectBundleReaderV2.Read(bytes, expected); }
    catch (InvalidDataException) { refused = true; }
    Check(refused, name);
}
byte[] Rewrite(byte[] bytes, Action<JsonObject> edit)
{
    JsonObject root = JsonNode.Parse(bytes)?.AsObject() ?? throw new InvalidDataException("Fixture must be a JSON object.");
    edit(root);
    return JsonSerializer.SerializeToUtf8Bytes(root);
}

StudioPrototypeProjectBundleV2 view = CSharpHlsPrototypeProjectBundleReaderV2.Read(bundle, pins);
Check(view.Qualification == "CandidateOnly" && view.RequestedMode == "Prototype" && view.EffectiveMode == "Prototype",
    "compatible Core V2 pair remains CandidateOnly Prototype");
Check(view.SourceRevision == "NotEstablished" && view.SourceToRtl == "Unmapped",
    "projection does not establish revision or Source to RTL mapping");
Check(view.RtlBytes.LongLength == view.RtlByteLength && Sha(view.RtlBytes) == view.RtlSha256,
    "projected RTL bytes match length and digest");
try { _ = PrototypeCandidateHandoffV2Reader.Read(bundle); Check(false, "V1 handoff reader refuses V2 project bundle"); }
catch (InvalidDataException) { Check(true, "V1 handoff reader refuses V2 project bundle"); }
Refuses(Rewrite(bundle, root => root["schema"] = "circuitweave.hwir-prototype-project-bundle/v3"), pins,
    "unknown bundle version is refused");
Refuses(Rewrite(bundle, root => root["requestedMode"] = "Engineering"), pins,
    "requested-mode mutation is refused");
Refuses(Rewrite(bundle, root => root["rtl"]!["topModule"] = "other_top"), pins,
    "RTL top mutation is refused");
Refuses(Rewrite(bundle, root => root["sourceToRtl"] = "Mapped"), pins,
    "mapping promotion is refused");
Refuses(Rewrite(bundle, root => root["rtl"]!["files"]![0]!["contentBase64"] = "AA=="), pins,
    "RTL byte mutation is refused");

Console.WriteLine($"Candidate project bundle V2: {checks} checks passed; fixture is SyntheticFixtureOnly, not production evidence.");
return 0;
