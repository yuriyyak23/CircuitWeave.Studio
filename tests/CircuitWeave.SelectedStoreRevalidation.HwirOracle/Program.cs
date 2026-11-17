using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using HybridCPU.Compiler.HardwareBridge.Hwir;

const string activeHead = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
if (args.Length != 2 || !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[1]))
    throw new ArgumentException("Expected absolute model root and new candidate output directory.");
string modelRoot = Path.GetFullPath(args[0]);
string output = Path.GetFullPath(args[1]);
string producerRoot = Path.GetFullPath(Environment.CurrentDirectory);
string artifactRoot = Path.Combine(producerRoot, "artifacts", "processor-20261114");
if (!output.StartsWith(artifactRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Directory.Exists(output) || File.Exists(output))
    throw new InvalidDataException("Candidate output must be new below Producer artifacts/processor-20261114.");
string modelRepo = Directory.GetParent(modelRoot)?.FullName ?? throw new InvalidDataException("Model repository root missing.");
string actualHead = (await Run("git", ["-C", modelRepo, "rev-parse", "HEAD"])).Trim();
if (actualHead != activeHead) throw new InvalidDataException("Model HEAD changed: " + actualHead);

byte[] memory = Read(BridgeHwirSelectedStoreRevalidation.MemoryPath);
byte[] layout = Read(BridgeHwirSelectedStoreRevalidation.LayoutPath);
byte[] retire = Read(BridgeHwirSelectedStoreRevalidation.RetirePath);
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
HwValidatedDesign candidate = BridgeHwirSelectedStoreRevalidation.Compile(memory, layout, retire, toolchain);
byte[] hwir = new CanonicalHwirSerializer().Serialize(candidate);
byte[] mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(candidate,
    new HardwareBackendOptions("circt-cli", string.Empty, null, new Dictionary<string, string>())).Text);
byte[] drifted = (byte[])memory.Clone(); drifted[0] ^= 1;
bool sourceDriftRejected = false;
try { _ = BridgeHwirSelectedStoreRevalidation.Compile(drifted, layout, retire, toolchain); }
catch (InvalidDataException) { sourceDriftRejected = true; }
if (!sourceDriftRejected) throw new InvalidDataException("Bridge accepted source hash drift.");

List<Case> cases = MakeCases();
byte[] vectorBytes = JsonSerializer.SerializeToUtf8Bytes(cases.Select(ToJson).ToArray(), new JsonSerializerOptions { WriteIndented = true });
byte[] tb = Encoding.UTF8.GetBytes(MakeTestbench(cases));
Directory.CreateDirectory(output);
WriteNew("selected-store-revalidation.hwir.json", hwir);
WriteNew("selected-store-revalidation.mlir", mlir);
WriteNew("selected-store-revalidation.vectors.json", vectorBytes);
WriteNew("selected-store-revalidation.tb.sv", tb);
WriteNew("source-active-memory.cs", memory);
WriteNew("source-active-layout.cs", layout);
WriteNew("source-active-retire.cs", retire);
var receipt = new
{
    schema = "circuitweave.selected-store-revalidation-candidate/v1", status = "SOURCE_BOUND_COMBINATIONAL_REVALIDATION_CANDIDATE",
    modelHead = actualHead, goldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9",
    sources = new[] {
        new { path = BridgeHwirSelectedStoreRevalidation.MemoryPath, sha256 = Sha(memory) },
        new { path = BridgeHwirSelectedStoreRevalidation.LayoutPath, sha256 = Sha(layout) },
        new { path = BridgeHwirSelectedStoreRevalidation.RetirePath, sha256 = Sha(retire) } },
    hwir = new { path = "selected-store-revalidation.hwir.json", sha256 = Sha(hwir), canonicalDigest = candidate.CanonicalDigest },
    mlir = new { path = "selected-store-revalidation.mlir", sha256 = Sha(mlir) },
    vectors = new { path = "selected-store-revalidation.vectors.json", sha256 = Sha(vectorBytes), count = cases.Count },
    testbench = new { path = "selected-store-revalidation.tb.sv", sha256 = Sha(tb) },
    negativeSourceHashDriftRejected = sourceDriftRejected,
    scope = new[] { "combinational revalidation predicate", "no backing publication/ticket terminalization", "no physical RAM timing contract", "active-only; no selected-layout Golden parity" }
};
WriteNew("candidate-provenance.json", JsonSerializer.SerializeToUtf8Bytes(receipt, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(new { receipt.status, count = cases.Count, output, candidate.CanonicalDigest, sourceDriftRejected }));

byte[] Read(string relative) => File.ReadAllBytes(Path.Combine(modelRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
void WriteNew(string name, byte[] bytes) { using var stream = new FileStream(Path.Combine(output, name), FileMode.CreateNew, FileAccess.Write, FileShare.None); stream.Write(bytes); }
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static async Task<string> Run(string exe, string[] args)
{
    using var p = new System.Diagnostics.Process { StartInfo = new(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false } };
    foreach (string arg in args) p.StartInfo.ArgumentList.Add(arg);
    p.Start(); string stdout = await p.StandardOutput.ReadToEndAsync(); string stderr = await p.StandardError.ReadToEndAsync(); await p.WaitForExitAsync();
    if (p.ExitCode != 0) throw new InvalidOperationException(exe + " failed: " + stderr); return stdout;
}

record Segment(int Offset, ulong Physical, ushort Length);
record Layout(ulong Generation, IReadOnlyList<Segment> Segments);
record Case(string Name, bool TranslationSucceeded, ulong CapturedGeneration, ulong CurrentGeneration, ulong AccessSize,
    bool BankCheck, Layout Captured, Layout Current, IReadOnlyList<bool> Authorized,
    bool LayoutFactsInvalid, bool TranslationFault, bool Remapped, bool DomainFault, bool Allowed);

static List<Case> MakeCases()
{
    const ulong max = ulong.MaxValue;
    var rows = new List<Case>();
    Layout one(ulong gen, ulong address, ushort len) => new(gen, [new Segment(0, address, len)]);
    void Add(string name, bool translated, Layout cap, Layout cur, ulong size, bool bank, IReadOnlyList<bool>? auth = null)
    {
        bool capOk = Valid(cap, size), curOk = Valid(cur, size), valid = capOk && curOk;
        bool same = valid && cap.Generation == cur.Generation && cap.Segments.SequenceEqual(cur.Segments);
        bool all = auth is not null && auth.Take(cap.Segments.Count).All(x => x);
        rows.Add(new(name, translated, cap.Generation, cur.Generation, size, bank, cap, cur, auth ?? [], !valid,
            !translated, translated && valid && !same, translated && valid && same && bank && !all,
            translated && valid && same && (!bank || all)));
    }
    var single = one(1, 0x100, 4);
    Add("same-authorized", true, single, one(1, 0x100, 4), 4, true, [true]);
    Add("same-no-domain-check", true, single, one(1, 0x100, 4), 4, false, [false]);
    Add("domain-revoked", true, single, one(1, 0x100, 4), 4, true, [false]);
    var split = new Layout(2, [new(0, 0x100, 2), new(2, 0x200, 2)]);
    Add("second-segment-domain-revoked", true, split, split, 4, true, [true, false]);
    Add("generation-remap", true, single, one(2, 0x100, 4), 4, true, [true]);
    Add("physical-remap", true, single, one(1, 0x104, 4), 4, true, [true]);
    Add("ordered-remap", true, new(3, [new(0, 0x100, 2), new(2, 0x200, 2)]), new(3, [new(0, 0x200, 2), new(2, 0x100, 2)]), 4, true, [true, true]);
    Add("segment-count-remap", true, one(4, 0x100, 4), new(4, [new(0, 0x100, 2), new(2, 0x200, 2)]), 4, true, [true]);
    Add("translation-failed", false, single, one(1, 0x100, 4), 4, true, [true]);
    foreach (ulong size in new ulong[] { 1, 2, 4, 8 })
    {
        Layout l = new(10 + size, Enumerable.Range(0, (int)size).Select(i => new Segment(i, (ulong)(0x1000 + i * 0x100), 1)).ToArray());
        Add("valid-size-" + size, true, l, l, size, true, Enumerable.Repeat(true, l.Segments.Count).ToArray());
    }
    Add("max-address-valid", true, one(5, max - 3, 4), one(5, max - 3, 4), 4, false);
    Add("physical-overflow-captured", true, one(5, max - 2, 4), one(5, max - 2, 4), 4, false);
    Add("physical-overflow-current", true, one(5, 0x100, 4), one(5, max - 2, 4), 4, false);
    Add("zero-length", true, one(5, 0x100, 0), one(5, 0x100, 0), 4, false);
    Add("offset-gap", true, new(5, [new(1, 0x100, 4)]), new(5, [new(1, 0x100, 4)]), 4, false);
    Add("incomplete-coverage", true, one(5, 0x100, 2), one(5, 0x100, 2), 4, false);
    Add("overrun-coverage", true, one(5, 0x100, 8), one(5, 0x100, 8), 4, false);
    Add("empty-layout", true, new(5, []), new(5, []), 4, false);
    var nine = new Layout(5, Enumerable.Range(0, 9).Select(i => new Segment(i, (ulong)(0x200 + i * 16), 1)).ToArray());
    Add("count-over-eight", true, nine, nine, 8, false);
    Add("unsupported-size", true, one(5, 0x100, 3), one(5, 0x100, 3), 3, false);
    Add("current-offset-gap", true, one(7, 0x100, 4), new(7, [new(1, 0x100, 4)]), 4, false);
    Add("current-incomplete-coverage", true, one(7, 0x100, 4), one(7, 0x100, 2), 4, false);
    return rows;
}

static bool Valid(Layout layout, ulong size)
{
    if (size is not (1 or 2 or 4 or 8) || layout.Segments.Count is < 1 or > 8) return false;
    ulong cursor = 0;
    foreach (Segment segment in layout.Segments)
    {
        if (segment.Length == 0 || segment.Offset < 0 || (ulong)segment.Offset != cursor ||
            segment.Length > size - cursor || segment.Physical > ulong.MaxValue - ((ulong)segment.Length - 1)) return false;
        cursor += segment.Length;
    }
    return cursor == size;
}

static object ToJson(Case c) => new
{
    name = c.Name, translationSucceeded = c.TranslationSucceeded, capturedGeneration = c.CapturedGeneration,
    currentGeneration = c.CurrentGeneration, accessSize = c.AccessSize, bankCheck = c.BankCheck,
    capturedSegments = c.Captured.Segments, currentSegments = c.Current.Segments, authorized = c.Authorized,
    expected = new { layoutFactsInvalid = c.LayoutFactsInvalid, translationFault = c.TranslationFault, remapped = c.Remapped, domainFault = c.DomainFault, allowed = c.Allowed }
};

static string MakeTestbench(IReadOnlyList<Case> cases)
{
    var b = new StringBuilder(); b.AppendLine("module tb;");
    b.AppendLine("reg translation_succeeded,bank_domain_check_enabled; reg [63:0] captured_generation_u64,current_generation_u64,store_access_size_u64,captured_segment_count_u64,current_segment_count_u64;");
    foreach (string side in new[] { "captured", "current" }) for (int i = 0; i < 8; i++)
        b.AppendLine($"reg [63:0] {side}_segment_{i}_logical_offset_u64,{side}_segment_{i}_physical_address_u64; reg [15:0] {side}_segment_{i}_length_u16;");
    for (int i = 0; i < 8; i++) b.AppendLine($"reg captured_segment_{i}_range_domain_authorized;");
    b.AppendLine("wire layout_facts_invalid,translation_fault,layout_remapped,domain_fault,revalidation_allowed; selected_store_revalidation dut(.*);");
    b.AppendLine("integer checked; initial begin checked=0;");
    foreach (Case c in cases)
    {
        b.AppendLine($"// {c.Name}");
        b.AppendLine($"translation_succeeded=1'b{Bit(c.TranslationSucceeded)}; bank_domain_check_enabled=1'b{Bit(c.BankCheck)};");
        b.AppendLine($"captured_generation_u64=64'd{c.CapturedGeneration}; current_generation_u64=64'd{c.CurrentGeneration}; store_access_size_u64=64'd{c.AccessSize};");
        b.AppendLine($"captured_segment_count_u64=64'd{c.Captured.Segments.Count}; current_segment_count_u64=64'd{c.Current.Segments.Count};");
        for (int i = 0; i < 8; i++)
        {
            Segment x = i < c.Captured.Segments.Count ? c.Captured.Segments[i] : new(0, 0, 0);
            Segment y = i < c.Current.Segments.Count ? c.Current.Segments[i] : new(0, 0, 0);
            b.AppendLine($"captured_segment_{i}_logical_offset_u64=64'd{x.Offset}; captured_segment_{i}_physical_address_u64=64'd{x.Physical}; captured_segment_{i}_length_u16=16'd{x.Length};");
            b.AppendLine($"current_segment_{i}_logical_offset_u64=64'd{y.Offset}; current_segment_{i}_physical_address_u64=64'd{y.Physical}; current_segment_{i}_length_u16=16'd{y.Length};");
            b.AppendLine($"captured_segment_{i}_range_domain_authorized=1'b{Bit(i < c.Authorized.Count && c.Authorized[i])};");
        }
        b.AppendLine("#1;");
        b.AppendLine($"if ({{layout_facts_invalid,translation_fault,layout_remapped,domain_fault,revalidation_allowed}} !== 5'b{Bit(c.LayoutFactsInvalid)}{Bit(c.TranslationFault)}{Bit(c.Remapped)}{Bit(c.DomainFault)}{Bit(c.Allowed)}) $fatal(1, \"{c.Name} got=%b%b%b%b%b\",layout_facts_invalid,translation_fault,layout_remapped,domain_fault,revalidation_allowed);");
        b.AppendLine("checked=checked+1;");
    }
    b.AppendLine("$display(\"PASS selected-store revalidation vectors=%0d\",checked); $finish; end endmodule"); return b.ToString();
}
static char Bit(bool v) => v ? '1' : '0';
