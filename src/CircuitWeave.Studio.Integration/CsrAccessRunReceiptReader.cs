using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Read-only presentation data bound to a loaded CSR candidate snapshot.</summary>
public sealed record StudioCsrCandidateRunReceipt(
    string ProjectId, string ProjectLabel, string ReceiptSha256, string Status, string Trust,
    IReadOnlyList<StudioCsrReceiptSource> Sources,
    int SourceVectorCount,
    int SimulatedVectorCount, string SimulationResult, string CirctVersion,
    string CirctArchiveSha256, string CirctExecutableSha256, string IverilogVersion, string IverilogExecutableSha256,
    IReadOnlyList<StudioCsrReceiptArtifact> Artifacts, string RunHwirArtifactSha256,
    string PublishedPreviewSha256, bool RunHwirArtifactMatchesReceipt);

public sealed record StudioCsrReceiptArtifact(string Id, string Sha256);
public sealed record StudioCsrReceiptSource(string Name, string Sha256);

/// <summary>
/// Parses only the explicitly supported producer CSR receipt contracts from their
/// already inspected project artifacts. Every referenced output digest is compared
/// with the importer's captured artifact identity. Producer tool strings remain declarations.
/// </summary>
public sealed class CsrCandidateRunReceiptReader
{
    private const int MaxReceiptBytes = 16 * 1024;
    private sealed record Contract(string ProjectId, string ProjectLabel, string ReceiptId, string Schema,
        string[] RootProperties, (string Property, string ArtifactId, StudioArtifactKind Kind)[] BoundArtifacts,
        string? RunHwirArtifactId, bool PowerControl);

    private static readonly Contract[] Contracts =
    [
        new("hybridcpu-csr-access", "CSR access", "csr-access-run-receipt", "circuitweave.csr-access-run/v1",
            ["schema", "status", "sourceSha256", "hwirSha256", "hwirArtifactSha256", "mlirSha256", "rtlSha256",
             "vectorsSha256", "sourceVectorCount", "simulatedVectorCount", "simulationResult", "simulationLogSha256",
             "circtVersion", "circtArchiveSha256", "circtExecutableSha256", "circtLogSha256", "iverilogVersion",
             "iverilogExecutableSha256", "iverilogLogSha256", "testbenchSha256", "trust"],
            [
                ("mlirSha256", "csr-access-mlir", StudioArtifactKind.Mlir),
                ("rtlSha256", "csr-access-rtl", StudioArtifactKind.SystemVerilog),
                ("vectorsSha256", "csr-access-vectors", StudioArtifactKind.CandidateRunProvenance),
                ("simulationLogSha256", "csr-access-simulation", StudioArtifactKind.CandidateRunProvenance),
                ("circtLogSha256", "csr-access-circt-log", StudioArtifactKind.CandidateRunProvenance),
                ("iverilogLogSha256", "csr-access-iverilog-log", StudioArtifactKind.CandidateRunProvenance),
                ("testbenchSha256", "csr-access-testbench", StudioArtifactKind.CandidateRunProvenance)
            ], "csr-access-run-hwir", false),
        new("hybridcpu-power-control-csr", "Power-control CSR", "power-control-run-receipt", "circuitweave.power-control-csr-run/v1",
            ["schema", "status", "sourceCommit", "sourceHashes", "hwirSha256", "hwirArtifactSha256", "mlirSha256",
             "rtlSha256", "vectorsSha256", "sourceVectorCount", "simulatedVectorCount", "circtVersion",
             "circtExecutableSha256", "circtArchiveSha256", "iverilogVersion", "iverilogExecutableSha256",
             "simulationResult", "simulationLogSha256", "circtToolLogSha256", "iverilogToolLogSha256",
             "testbenchSha256", "waveform", "claim"],
            [
                ("mlirSha256", "power-control-mlir", StudioArtifactKind.Mlir),
                ("rtlSha256", "power-control-rtl", StudioArtifactKind.SystemVerilog),
                ("vectorsSha256", "power-control-vectors", StudioArtifactKind.CandidateRunProvenance),
                ("simulationLogSha256", "power-control-simulation-log", StudioArtifactKind.CandidateRunProvenance),
                ("circtToolLogSha256", "power-control-circt-tool-log", StudioArtifactKind.CandidateRunProvenance),
                ("iverilogToolLogSha256", "power-control-iverilog-tool-log", StudioArtifactKind.CandidateRunProvenance),
                ("testbenchSha256", "power-control-testbench", StudioArtifactKind.CandidateRunProvenance)
            ], "power-control-run-hwir", true)
    ];

    private static Contract ForProject(string projectId) => Contracts.SingleOrDefault(item => item.ProjectId == projectId)
        ?? throw new InvalidDataException("No supported CSR candidate is loaded.");

    public static bool IsSupportedProject(string? projectId) =>
        projectId is not null && Contracts.Any(item => item.ProjectId == projectId);

    public string GetReceiptArtifactId(StudioProjectManifest project) => ForProject(project.ProjectId).ReceiptId;

    public string GetRunHwirArtifactId(StudioProjectManifest project) =>
        ForProject(project.ProjectId).RunHwirArtifactId ?? string.Empty;

    public StudioCsrCandidateRunReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default,
        IReadOnlyList<StudioCapturedSourceFile>? capturedSourceFiles = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        Contract contract = ForProject(project.ProjectId);
        if (receiptBytes.Length > MaxReceiptBytes)
            throw new InvalidDataException("CSR receipt exceeds the 16 KiB limit.");
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("CSR receipt artifacts are not a unique projection of the loaded manifest.");
        StudioArtifactInspection receipt = One(inspections, contract.ReceiptId, StudioArtifactKind.CandidateRunProvenance);
        if (receipt.ActualSize is <= 0 or > MaxReceiptBytes || !receipt.HasDeclaredDigest ||
            receipt.Artifact.ByteLength != receipt.ActualSize ||
            !SameDigest(receipt.Artifact.Sha256, receipt.ActualSha256) ||
            receiptBytes.Length != receipt.ActualSize)
            throw new InvalidDataException("CSR receipt is not pinned to the loaded project snapshot.");
        byte[] bytes = receiptBytes.ToArray();
        if (!SameDigest(Convert.ToHexString(SHA256.HashData(bytes)), receipt.ActualSha256))
            throw new InvalidDataException("CSR receipt bytes do not match the imported identity.");

        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
        JsonElement root = document.RootElement;
        EnsureUniqueProperties(root);
        RequireExactProperties(root, contract.RootProperties);
        if (String(root, "schema", 128) != contract.Schema ||
            String(root, "status", 128) != "candidate-rtl-simulated")
            throw new InvalidDataException("Unsupported CSR receipt schema or status.");
        if (contract.PowerControl)
        {
            string commit = String(root, "sourceCommit", 40);
            if (commit.Length != 40 || commit.Any(character => !Uri.IsHexDigit(character)) ||
                String(root, "waveform", 64) != "not produced" ||
                String(root, "claim", 256) != "finite combinational candidate only; expected behavior is separately coded from exact pinned source; no Golden equivalence, CPU or binding proof")
                throw new InvalidDataException("Unsupported power-control CSR receipt scope.");
        }
        else if (String(root, "trust", 256) != "StructuralOnly; candidate simulation is not Golden equivalence")
            throw new InvalidDataException("Unsupported CSR receipt trust label.");
        List<StudioCsrReceiptSource> sources = ReadSources(root, contract.PowerControl);
        // Bind source declarations to the already loaded source-capture index.
        // This is an identity consistency check only: the capture report is still
        // producer supplied and does not establish source authenticity or proof.
        if (capturedSourceFiles is null || capturedSourceFiles.Count == 0)
            throw new InvalidDataException("CSR receipt requires the loaded source-capture index.");
        foreach (StudioCsrReceiptSource source in sources)
        {
            string expectedPathSuffix = ExpectedSourcePathSuffix(source.Name);
            StudioCapturedSourceFile[] matchingSources = capturedSourceFiles
                .Where(item => NormalizeSourcePath(item.Path).EndsWith(expectedPathSuffix, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (matchingSources.Length != 1 || !SameDigest(matchingSources[0].Sha256, source.Sha256))
                throw new InvalidDataException("CSR receipt source digest does not match its uniquely identified captured source file: " + source.Name + ".");
        }

        List<StudioCsrReceiptArtifact> artifacts = new();
        foreach ((string property, string id, StudioArtifactKind kind) in contract.BoundArtifacts)
        {
            string declared = Digest(Required(root, property), property);
            StudioArtifactInspection linked = One(inspections, id, kind);
            if (!linked.HasDeclaredDigest || linked.Artifact.ByteLength != linked.ActualSize ||
                !SameDigest(linked.Artifact.Sha256, linked.ActualSha256) || !SameDigest(declared, linked.ActualSha256))
                throw new InvalidDataException("CSR receipt digest does not match inspected artifact " + id + ".");
            artifacts.Add(new(id, linked.ActualSha256.ToLowerInvariant()));
        }

        string hwirDigest = Digest(Required(root, "hwirArtifactSha256"), "hwirArtifactSha256");
        _ = Digest(Required(root, "hwirSha256"), "hwirSha256");
        StudioArtifactInspection hwir = One(inspections, project.DefaultGraphArtifactId ?? "hwir",
            StudioArtifactKind.HardwareIr);
        StudioArtifactInspection[] runHwirCandidates = inspections
            .Where(item => item.Artifact.Id == contract.RunHwirArtifactId).ToArray();
        if (runHwirCandidates.Length > 1)
            throw new InvalidDataException("CSR run HWIR artifact is duplicated.");
        bool runHwirMatchesReceipt = false;
        if (runHwirCandidates.Length == 1)
        {
            StudioArtifactInspection runHwir = runHwirCandidates[0];
            if (runHwir.Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
                !runHwir.HasDeclaredDigest || runHwir.ActualSize <= 0 ||
                runHwir.Artifact.ByteLength != runHwir.ActualSize ||
                !SameDigest(runHwir.Artifact.Sha256, runHwir.ActualSha256) ||
                !SameDigest(hwirDigest, runHwir.ActualSha256))
                throw new InvalidDataException("CSR receipt digest does not match the pinned run HWIR artifact.");
            runHwirMatchesReceipt = true;
        }
        return new StudioCsrCandidateRunReceipt(
            contract.ProjectId, contract.ProjectLabel, receipt.ActualSha256.ToLowerInvariant(), "candidate-rtl-simulated",
            contract.PowerControl
                ? "StructuralOnly · finite candidate simulation; no Golden equivalence, CPU or binding proof"
                : "StructuralOnly · candidate simulation is not Golden equivalence",
            Array.AsReadOnly(sources.ToArray()),
            PositiveCount(root, "sourceVectorCount"), PositiveCount(root, "simulatedVectorCount"),
            String(root, "simulationResult", 256), String(root, "circtVersion", 256),
            Digest(Required(root, "circtArchiveSha256"), "circtArchiveSha256"),
            Digest(Required(root, "circtExecutableSha256"), "circtExecutableSha256"),
            String(root, "iverilogVersion", 256), Digest(Required(root, "iverilogExecutableSha256"), "iverilogExecutableSha256"),
            Array.AsReadOnly(artifacts.ToArray()), hwirDigest, hwir.ActualSha256.ToLowerInvariant(), runHwirMatchesReceipt);
    }

    private static List<StudioCsrReceiptSource> ReadSources(JsonElement root, bool powerControl)
    {
        string property = powerControl ? "sourceHashes" : "sourceSha256";
        JsonElement source = Required(root, property);
        EnsureUniqueProperties(source);
        if (powerControl)
        {
            string[] expected = ["PowerControlCsr.cs", "CPU_Core.FSM.cs", "CsrAddresses.cs"];
            RequireExactProperties(source, expected);
            return expected.Select(name => new StudioCsrReceiptSource(name, Digest(Required(source, name), property + "." + name)))
                .ToList();
        }
        RequireExactProperties(source, "csrFile", "policy");
        return [
            new("CSR source", Digest(Required(source, "csrFile"), property + ".csrFile")),
            new("CSR policy", Digest(Required(source, "policy"), property + ".policy"))
        ];
    }

    private static string ExpectedSourcePathSuffix(string sourceName) => sourceName switch
    {
        "PowerControlCsr.cs" => "/Arch/PowerControlCsr.cs",
        "CPU_Core.FSM.cs" => "/CloseToHSL/Core/Architecture/State/Pipeline/CPU_Core.FSM.cs",
        "CsrAddresses.cs" => "/Arch/CsrAddresses.cs",
        "CSR source" => "/CloseToHSL/Core/Architecture/Registers/CSR/CsrFile.cs",
        "CSR policy" => "/CloseToHSL/Core/Architecture/Registers/CSR/CsrAccessPolicy.cs",
        _ => throw new InvalidDataException("Unsupported CSR source identity: " + sourceName + ".")
    };

    private static string NormalizeSourcePath(string path) => path.Replace('\\', '/');

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> inspections, string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] found = inspections.Where(x => x.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind)
            throw new InvalidDataException("CSR receipt is missing a unique inspected artifact: " + id);
        return found[0];
    }

    private static string String(JsonElement root, string name, int max) =>
        BoundedString(Required(root, name), name, max);
    private static JsonElement Required(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
            throw new InvalidDataException("CSR receipt is missing property: " + name);
        return value;
    }
    private static string BoundedString(JsonElement value, string name, int max)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } text ||
            text.Length == 0 || text.Length > max || text.EnumerateRunes().Any(rune => rune == Rune.ReplacementChar ||
                Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate))
            throw new InvalidDataException("Invalid CSR receipt text field: " + name);
        return text;
    }
    private static int PositiveCount(JsonElement root, string name)
    {
        if (!root.GetProperty(name).TryGetInt32(out int value) || value <= 0 || value > 10_000_000)
            throw new InvalidDataException("Invalid CSR receipt vector count: " + name);
        return value;
    }
    private static string Digest(JsonElement value, string name)
    {
        string text = BoundedString(value, name, 64);
        if (text.Length != 64 || text.Any(c => !Uri.IsHexDigit(c)))
            throw new InvalidDataException("Invalid CSR receipt SHA-256: " + name);
        return text;
    }
    private static bool SameDigest(string? left, string? right) => left is { Length: 64 } && right is { Length: 64 } &&
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static void RequireExactProperties(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object || element.EnumerateObject().Count() != names.Length ||
            names.Any(name => !element.TryGetProperty(name, out _)))
            throw new InvalidDataException("CSR receipt has missing or unsupported properties.");
    }
    private static void EnsureUniqueProperties(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("CSR receipt object expected.");
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate CSR receipt property.");
    }
}
