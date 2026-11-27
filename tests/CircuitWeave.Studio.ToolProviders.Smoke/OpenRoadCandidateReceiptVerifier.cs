using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.ToolProviders.External;

internal static class OpenRoadCandidateReceiptVerifier
{
    private const string ResultsDirectoryName = "results";
    private const string FirstName = "openroad-producer-candidate-report-01.json";
    private const string SecondName = "openroad-producer-candidate-report-02.json";
    private const string ExpectedArtifactId = "rtl-000";
    private const string ExpectedTop = "scalar_addw";
    private const string ExpectedProjectId = "hybridcpu-golden-addword-raw";
    private const string ExpectedManifestSha256 = "5F79AC7E09355CCC3FA921B2CC384551F9C1C22207D1F240FE7AA3B97C22278C";
    private const string ExpectedSourceSha256 = "7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C";
    private const string ExpectedSdcSha256 = "2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8";
    private const string ExpectedMetricsSha256 = "F53165CAF57F1415DF3B915BE9283788FD1F1DB62EEA97B64428EB988B648D5E";
    private const string ExpectedNetlistSha256 = "AE591901EA7C48D0D2469DF073D302EC9518E5AA866321F944647DCCA5EC94FE";

    public static async Task VerifyAsync(string[] args)
    {
        if (args.Length != 5)
            throw new ArgumentException("Usage: --verify-openroad-producer-candidate <report-01> <report-02> <studio.project.json> <external-tools.local.json>");

        string firstPath = Path.GetFullPath(args[1]);
        string secondPath = Path.GetFullPath(args[2]);
        string publicationPath = Path.GetFullPath(args[3]);
        string profilePath = Path.GetFullPath(args[4]);
        string reportDirectory = Path.GetDirectoryName(firstPath) ?? throw new InvalidDataException("Report directory is missing.");
        string? asicRoot = new DirectoryInfo(reportDirectory).FullName;
        while (asicRoot is not null && !asicRoot.EndsWith(
                   Path.Combine("HybridCPU", "physical-experiment", "asic"), StringComparison.OrdinalIgnoreCase))
            asicRoot = Directory.GetParent(asicRoot)?.FullName;
        if (asicRoot is null)
            throw new InvalidDataException("Candidate receipts are outside the sample ASIC results layout.");
        string results = Path.Combine(asicRoot, ResultsDirectoryName);
        string relativeFirst = Path.GetRelativePath(results, firstPath);
        string relativeSecond = Path.GetRelativePath(results, secondPath);
        if (relativeFirst.StartsWith("..", StringComparison.Ordinal) ||
            relativeSecond.StartsWith("..", StringComparison.Ordinal) ||
            !Path.GetDirectoryName(firstPath)!.Equals(Path.GetDirectoryName(secondPath), StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(firstPath).Equals(FirstName, StringComparison.Ordinal) ||
            !Path.GetFileName(secondPath).Equals(SecondName, StringComparison.Ordinal))
            throw new InvalidDataException("Candidate receipts are outside the fixed sample ASIC results layout.");

        CheckNoLinks(results, directory: true);
        CheckNoLinks(firstPath, directory: false);
        CheckNoLinks(secondPath, directory: false);
        CheckNoLinks(publicationPath, directory: false);
        CheckNoLinks(profilePath, directory: false);

        byte[] publicationBytes = await ReadBoundedAsync(publicationPath, 1024 * 1024).ConfigureAwait(false);
        if (Sha(publicationBytes) != ExpectedManifestSha256)
            throw new InvalidDataException("Current Core publication manifest SHA differs from the pinned experiment publication.");
        using JsonDocument publication = JsonDocument.Parse(publicationBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement manifest = publication.RootElement;
        Require(String(manifest, "schemaVersion") == "cwstudio.project/v1", "publication schema differs");
        Require(String(manifest, "projectId") == ExpectedProjectId, "publication project ID differs");
        JsonElement[] sourceEntries = manifest.GetProperty("artifacts").EnumerateArray()
            .Where(entry => String(entry, "id") == ExpectedArtifactId).ToArray();
        Require(sourceEntries.Length == 1, "publication must contain exactly one rtl-000 artifact");
        JsonElement sourceEntry = sourceEntries[0];
        Require(String(sourceEntry, "kind") == "systemVerilog", "published candidate kind differs");
        string relativeSource = String(sourceEntry, "relativePath");
        Require(Regex.IsMatch(relativeSource, @"\Asnapshots/[0-9a-f]{64}/rtl-000\.sv\z",
            RegexOptions.CultureInvariant), "published RTL path is not the fixed content-addressed snapshot layout");
        string publicationDirectory = Path.GetDirectoryName(publicationPath)!;
        string sourcePath = Path.GetFullPath(Path.Combine(publicationDirectory,
            relativeSource.Replace('/', Path.DirectorySeparatorChar)));
        string relativeFromPublication = Path.GetRelativePath(publicationDirectory, sourcePath);
        Require(!relativeFromPublication.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relativeFromPublication),
            "published RTL path escaped its publication directory");
        CheckNoLinks(sourcePath, directory: false);
        byte[] sourceBytes = await ReadBoundedAsync(sourcePath, 1024 * 1024).ConfigureAwait(false);
        string sourceSha = Sha(sourceBytes);
        Require(sourceSha == ExpectedSourceSha256 && String(sourceEntry, "sha256").Equals(sourceSha,
            StringComparison.OrdinalIgnoreCase) && sourceEntry.GetProperty("byteLength").GetInt64() == sourceBytes.LongLength,
            "current Core-published RTL bytes do not match the exact manifest identity");

        ExternalToolProfile profile = await ExternalToolProfileReader.ReadAsync(profilePath).ConfigureAwait(false);
        YosysWslRuntimeProfile yosysProfile = profile.YosysWslRuntime ??
            throw new InvalidDataException("Profile has no pinned WSL Yosys runtime.");
        OpenRoadWslRuntimeProfile openRoadProfile = profile.OpenRoadWslRuntime ??
            throw new InvalidDataException("Profile has no pinned OpenROAD runtime.");
        YosysWslRuntimeSnapshot yosys = await YosysWslRuntimeSnapshot.CaptureAsync(
            yosysProfile, includeSky130HdLiberty: true).ConfigureAwait(false);
        OpenRoadWslRuntimeSnapshot openRoad = await OpenRoadWslRuntimeSnapshot.CaptureAsync(
            openRoadProfile).ConfigureAwait(false);

        using JsonDocument first = JsonDocument.Parse(await ReadBoundedAsync(firstPath, 2 * 1024 * 1024).ConfigureAwait(false),
            new JsonDocumentOptions { MaxDepth = 16 });
        using JsonDocument second = JsonDocument.Parse(await ReadBoundedAsync(secondPath, 2 * 1024 * 1024).ConfigureAwait(false),
            new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement firstRun = first.RootElement.GetProperty("first");
        JsonElement firstRepeat = first.RootElement.GetProperty("second");
        JsonElement secondRun = second.RootElement.GetProperty("first");
        JsonElement secondRepeat = second.RootElement.GetProperty("second");
        RequireIdenticalObjects(firstRun, firstRepeat);
        RequireIdenticalObjects(secondRun, secondRepeat);
        RequireIdenticalObjects(firstRun, secondRun,
            ignoredFields: new HashSet<string>(StringComparer.Ordinal) { "ArtifactId" });
        Require(String(firstRun, "ArtifactId") == "sample-rtl-candidate" &&
                String(secondRun, "ArtifactId") == ExpectedArtifactId,
            "the two saved runs do not cover the sample and exact Core publication artifact IDs");
        Require(firstRun.GetProperty("Status").GetInt32() == 1 && secondRun.GetProperty("Status").GetInt32() == 1,
            "report is not CompletedUnqualified");
        Require(String(secondRun, "Top") == ExpectedTop, "top module differs");
        Require(String(firstRun, "SourceSha256") == sourceSha && String(secondRun, "SourceSha256") == sourceSha,
            "source SHA differs");
        Require(String(secondRun, "NetlistSha256") == ExpectedNetlistSha256, "mapped netlist SHA differs");
        Require(String(secondRun, "YosysSha256") == yosys.FileSha256["usr/bin/yosys"], "Yosys executable pin differs");
        Require(String(secondRun, "YosysRuntimeIdentitySha256") == yosys.IdentitySha256, "Yosys runtime pin differs");
        Require(String(secondRun, "OpenRoadVersion") == openRoadProfile.ExpectedVersion, "OpenROAD version differs");
        Require(String(secondRun, "OpenRoadSha256") == openRoad.Files["usr/bin/openroad"].Sha256, "OpenROAD executable pin differs");
        Require(String(secondRun, "OpenRoadRuntimeIdentitySha256") == openRoad.Profile.IdentitySha256.ToUpperInvariant(), "OpenROAD runtime pin differs");
        Require(String(secondRun, "LibertySha256") == openRoadProfile.LibertySha256.ToUpperInvariant(), "Liberty pin differs");
        Require(String(secondRun, "TechnologyLefSha256") == openRoadProfile.TechnologyLefSha256.ToUpperInvariant(), "technology LEF pin differs");
        Require(String(secondRun, "CellLefSha256") == openRoadProfile.CellLefSha256.ToUpperInvariant(), "cell LEF pin differs");
        Require(String(secondRun, "TimingConstraintsSha256") == ExpectedSdcSha256, "experimental SDC identity differs");
        Require(String(secondRun, "MetricsSha256") == ExpectedMetricsSha256, "metrics identity differs");
        Require(String(secondRun, "MetricsSha256") == Sha(JsonBytes(secondRun, "MetricsJson")), "metrics payload hash differs");
        Require(String(secondRun, "TimingReportSha256") == Sha(JsonBytes(secondRun, "TimingReport")), "timing report payload hash differs");
        Require(secondRun.GetProperty("CellAreaUm2").GetDouble() == 982.192, "mapped-cell area differs");
        Require(secondRun.GetProperty("CellCount").GetInt32() == 150 &&
                secondRun.GetProperty("PlacedCellCount").GetInt32() == 150 &&
                secondRun.GetProperty("PlacementFailures").GetInt32() == 0, "placement counts differ");
        Require(secondRun.GetProperty("ExperimentalWorstPathSlackNs").GetDouble() == -0.07898,
            "experimental virtual-clock slack differs");
        Require(String(secondRun, "Message").Contains("sample-only virtual-clock STA smoke", StringComparison.Ordinal) &&
                String(secondRun, "Message").Contains("Unmapped", StringComparison.Ordinal) &&
                String(secondRun, "Message").Contains("no target timing acceptance/routing/power/signoff", StringComparison.Ordinal),
            "report qualification scope is missing or elevated");

        Console.WriteLine("PASS exact Core publication/project/artifact IDs and SHA · saved sample-alias/Core OpenROAD receipts match · current profile/runtime/collateral pins and report payload SHA match · CompletedUnqualified/Unmapped · no EDA process launched · untrusted local integrity only");
    }

    private static void RequireIdenticalObjects(JsonElement first, JsonElement second,
        IReadOnlySet<string>? ignoredFields = null)
    {
        if (first.ValueKind != JsonValueKind.Object || second.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Run receipt pair fields must be objects.");
        var left = first.EnumerateObject().Where(x => ignoredFields?.Contains(x.Name) != true)
            .OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
        var right = second.EnumerateObject().Where(x => ignoredFields?.Contains(x.Name) != true)
            .OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
        if (left.Length != right.Length)
            throw new InvalidDataException("Repeated run receipt has a different field count.");
        for (int i = 0; i < left.Length; i++)
            if (left[i].Name != right[i].Name || left[i].Value.GetRawText() != right[i].Value.GetRawText())
                throw new InvalidDataException("Repeated run receipt differs at field: " + left[i].Name);
    }

    private static byte[] JsonBytes(JsonElement parent, string name) =>
        System.Text.Encoding.UTF8.GetBytes(String(parent, name));

    private static string String(JsonElement element, string name) =>
        element.GetProperty(name).GetString() ?? throw new InvalidDataException("Missing string: " + name);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static void CheckNoLinks(string path, bool directory)
    {
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full) ?? throw new InvalidDataException("Path root is missing.");
        string current = root;
        foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar,
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            FileAttributes attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Refusing reparse point in receipt/source/profile path: " + current);
        }
        FileAttributes final = File.GetAttributes(full);
        if (directory != ((final & FileAttributes.Directory) != 0))
            throw new InvalidDataException("Receipt/source/profile path has unexpected file type.");
    }

    private static async Task<byte[]> ReadBoundedAsync(string path, int maximumBytes)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 || stream.Length > maximumBytes)
            throw new InvalidDataException("Bounded verification file size is invalid: " + Path.GetFileName(path));
        byte[] bytes = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new InvalidDataException("File changed while verifying: " + Path.GetFileName(path));
        return bytes;
    }
}
