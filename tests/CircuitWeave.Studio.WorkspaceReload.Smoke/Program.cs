using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Model.SecureArtifacts;

static void Check(bool ok, string what)
{
    if (!ok) throw new InvalidOperationException("S03 smoke: " + what);
}

static async Task Eventually(Func<bool> condition, string what)
{
    var deadline = DateTime.UtcNow.AddSeconds(8);
    while (DateTime.UtcNow < deadline)
    {
        if (condition()) return;
        await Task.Delay(30);
    }
    Check(false, what);
}

if (args.Length == 1 && args[0] == "--project-artifact-budget-smoke")
{
    const int artifactLimit = 10_000;
    StudioProjectManifest AtCount(int count) => new(
        StudioContractVersions.Project,
        "artifact-budget",
        "Artifact budget boundary",
        Enumerable.Range(0, count).Select(i => new StudioArtifactReference(
            "artifact-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            StudioArtifactKind.HardwareIr,
            "artifacts/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json"))
            .ToArray());

    byte[] atLimitBytes = JsonSerializer.SerializeToUtf8Bytes(AtCount(artifactLimit), StudioJson.Options);
    StudioProjectManifest atLimit = StudioJson.DeserializeStrict<StudioProjectManifest>(atLimitBytes);
    Check(atLimit.Artifacts.Count == artifactLimit,
        "project admission accepts exactly the maximum artifact reference count");

    byte[] overLimitBytes = JsonSerializer.SerializeToUtf8Bytes(AtCount(artifactLimit + 1), StudioJson.Options);
    bool overLimitRefused = false;
    try { _ = StudioJson.DeserializeStrict<StudioProjectManifest>(overLimitBytes); }
    catch (JsonException ex) when (ex.Message.Contains("artifacts", StringComparison.Ordinal))
    { overLimitRefused = true; }
    Check(overLimitRefused, "project admission refuses one artifact reference over the configured maximum");

    string duplicatePath = Path.Combine(Path.GetTempPath(), "cwstudio-duplicate-id-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        StudioProjectManifest duplicate = AtCount(2) with
        {
            Artifacts = [
                new("duplicate", StudioArtifactKind.HardwareIr, "artifacts/one.json"),
                new("duplicate", StudioArtifactKind.HardwareIr, "artifacts/two.json")]
        };
        await File.WriteAllBytesAsync(duplicatePath,
            JsonSerializer.SerializeToUtf8Bytes(duplicate, StudioJson.Options));
        StudioLoadResult<StudioProjectManifest> result = await new JsonStudioProjectReader().ReadAsync(duplicatePath);
        Check(!result.Success && result.Error?.Contains("Duplicate or missing artifact ID", StringComparison.Ordinal) == true,
            "project reader refuses duplicate artifact IDs rather than selecting one");
    }
    finally { File.Delete(duplicatePath); }

    Console.WriteLine("S03 project artifact budget smoke: 3 checks passed.");
    return;
}

const string Hwir = """
    {"schemaVersion":"hwir/v0.1","topModule":"top","modules":[
      {"id":"top","name":"top","ports":[],"nodes":[],"instances":[]}
    ]}
    """;

byte[] duplicateYosysCellBytes = System.Text.Encoding.UTF8.GetBytes(
    """{"modules":{"top":{"ports":{},"cells":{"$add":{"type":"$add"},"$add":{"type":"$not"}}}}}""");
StudioYosysNetlistPreview duplicateYosysCellPreview = YosysNetlistPreviewReader.Read(
    "duplicate-cell-test", Convert.ToHexString(SHA256.HashData(duplicateYosysCellBytes)),
    duplicateYosysCellBytes);
Check(!duplicateYosysCellPreview.HasSummary &&
      duplicateYosysCellPreview.UnavailableReason?.Contains("Cell inventory is duplicated", StringComparison.Ordinal) == true,
    "Yosys structural preview refuses duplicate cell names");
byte[] missingYosysMapsBytes = System.Text.Encoding.UTF8.GetBytes("{\"modules\":{\"top\":{\"ports\":{}}}}");
StudioYosysNetlistPreview missingYosysMapsPreview = YosysNetlistPreviewReader.Read(
    "missing-maps-test", Convert.ToHexString(SHA256.HashData(missingYosysMapsBytes)),
    missingYosysMapsBytes);
Check(!missingYosysMapsPreview.HasSummary &&
      missingYosysMapsPreview.UnavailableReason?.Contains("missing, duplicated, or malformed", StringComparison.Ordinal) == true,
    "Yosys structural preview refuses a module with a missing cells map");
byte[] malformedYosysMapsBytes = System.Text.Encoding.UTF8.GetBytes("{\"modules\":{\"top\":{\"ports\":[],\"cells\":{}}}}");
StudioYosysNetlistPreview malformedYosysMapsPreview = YosysNetlistPreviewReader.Read(
    "malformed-maps-test", Convert.ToHexString(SHA256.HashData(malformedYosysMapsBytes)),
    malformedYosysMapsBytes);
Check(!malformedYosysMapsPreview.HasSummary &&
      malformedYosysMapsPreview.UnavailableReason?.Contains("missing, duplicated, or malformed", StringComparison.Ordinal) == true,
    "Yosys structural preview refuses a ports map with the wrong JSON shape");

var workspace = Path.Combine(Path.GetTempPath(), "cwstudio-s03-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(workspace);
var manifestPath = Path.Combine(workspace, "studio.project.json");
var loader = new StudioWorkspaceLoader();
if (args.Length != 0 && (args.Length != 2 || args[0] != "--mlir-file"))
    throw new ArgumentException("Use --mlir-file <explicit local MLIR artifact>.");
var externalMlir = args.Length == 2 ? await File.ReadAllBytesAsync(Path.GetFullPath(args[1])) : null;
if (externalMlir is { Length: > 1_000_000 }) throw new ArgumentException("MLIR fixture exceeds preview limit.");

async Task<(StudioProjectManifest Manifest, string HwirPath, string RtlPath)> Bundle(
    string id, char directoryId, string? projectId = null)
{
    var snapshot = Path.Combine(workspace, "snapshots", new string(directoryId, 64));
    Directory.CreateDirectory(snapshot);
    var hwir = Path.Combine(snapshot, "hwir-preview.json");
    var rtl = Path.Combine(snapshot, "candidate.sv");
    var mlir = Path.Combine(snapshot, "candidate.mlir");
    var invalidMlir = Path.Combine(snapshot, "invalid.mlir");
    var physicalReport = Path.Combine(snapshot, "timing.rpt");
    var invalidPhysicalReport = Path.Combine(snapshot, "binary.rpt");
    var oversizedPhysicalReport = Path.Combine(snapshot, "oversized.rpt");
    var aggregateReportA = Path.Combine(snapshot, "aggregate-a.rpt");
    var aggregateReportB = Path.Combine(snapshot, "aggregate-b.rpt");
    var unrelatedReport = Path.Combine(snapshot, "unrelated.json");
    var yosysNetlist = Path.Combine(snapshot, "netlist.json");
    var malformedYosysNetlist = Path.Combine(snapshot, "malformed-netlist.json");
    var duplicateYosysNetlist = Path.Combine(snapshot, "duplicate-netlist.json");
    var oversizedYosysNetlist = Path.Combine(snapshot, "oversized-netlist.json");
    await File.WriteAllTextAsync(hwir, Hwir);
    await File.WriteAllTextAsync(rtl, "module top; endmodule\n// " + id + "\n");
    await File.WriteAllTextAsync(mlir, "module { hw.module @top() {} }\n");
    await File.WriteAllBytesAsync(invalidMlir, [0xff]);
    await File.WriteAllTextAsync(physicalReport, "wns -0.125\ntns -1.5\n");
    await File.WriteAllBytesAsync(invalidPhysicalReport, [0xff]);
    await File.WriteAllBytesAsync(oversizedPhysicalReport, new byte[256 * 1024 + 1]);
    byte[] AggregateText(char fill) => System.Text.Encoding.ASCII.GetBytes(
        string.Concat(Enumerable.Repeat(new string(fill, 4095) + "\n", 64)));
    await File.WriteAllBytesAsync(aggregateReportA, AggregateText('A'));
    await File.WriteAllBytesAsync(aggregateReportB, AggregateText('B'));
    await File.WriteAllTextAsync(unrelatedReport, "{}\n");
    await File.WriteAllTextAsync(yosysNetlist,
        """{"creator":"Yosys","modules":{"top":{"ports":{"a":{"direction":"input","bits":[1]},"y":{"direction":"output","bits":[2]}},"cells":{"$add$1":{"type":"$add","connections":{}},"inv":{"type":"not","connections":{}}}},"leaf":{"ports":{},"cells":{}}}}""");
    await File.WriteAllTextAsync(malformedYosysNetlist, "{\"modules\": [}");
    await File.WriteAllTextAsync(duplicateYosysNetlist,
        "{\"modules\":{\"top\":{\"ports\":{},\"cells\":{}},\"top\":{\"ports\":{},\"cells\":{}}}}");
    await File.WriteAllTextAsync(oversizedYosysNetlist,
        "{\"modules\":{},\"padding\":\"" + new string('x', YosysNetlistPreviewReader.MaximumBytes) + "\"}");
    async Task<StudioArtifactReference> Artifact(
        string name, StudioArtifactKind kind, string file, string? mediaType = null)
    {
        var bytes = await File.ReadAllBytesAsync(file);
        var relative = Path.GetRelativePath(workspace, file).Replace('\\', '/');
        return new(name, kind, relative,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), bytes.LongLength, mediaType);
    }
    var artifacts = new List<StudioArtifactReference>
    {
        await Artifact("hwir", StudioArtifactKind.HardwareIr, hwir),
        await Artifact("rtl", StudioArtifactKind.SystemVerilog, rtl),
        await Artifact("mlir", StudioArtifactKind.Mlir, mlir),
        await Artifact("mlir-invalid", StudioArtifactKind.Mlir, invalidMlir),
        await Artifact("sta-report", StudioArtifactKind.VerificationReport, physicalReport,
            "opensta/wns-tns-text/v1"),
        await Artifact("binary-report", StudioArtifactKind.VerificationReport, invalidPhysicalReport,
            "nextpnr/fpga-text/v1"),
        await Artifact("oversized-report", StudioArtifactKind.VerificationReport, oversizedPhysicalReport,
            "openroad/placement-text/v1"),
        await Artifact("aggregate-a", StudioArtifactKind.VerificationReport, aggregateReportA,
            "openroad/placement-text/v1"),
        await Artifact("aggregate-b", StudioArtifactKind.VerificationReport, aggregateReportB,
            "openroad/placement-text/v1"),
        await Artifact("unrecognized-report", StudioArtifactKind.VerificationReport, unrelatedReport,
            "application/json"),
        await Artifact("yosys-netlist", StudioArtifactKind.YosysNetlist, yosysNetlist,
            "application/json"),
        await Artifact("malformed-yosys-netlist", StudioArtifactKind.YosysNetlist, malformedYosysNetlist,
            "application/json"),
        await Artifact("duplicate-yosys-netlist", StudioArtifactKind.YosysNetlist, duplicateYosysNetlist,
            "application/json"),
        await Artifact("oversized-yosys-netlist", StudioArtifactKind.YosysNetlist, oversizedYosysNetlist,
            "application/json")
    };
    if (externalMlir is not null)
    {
        var externalPath = Path.Combine(snapshot, "external.mlir");
        await File.WriteAllBytesAsync(externalPath, externalMlir);
        artifacts.Add(await Artifact("mlir-external", StudioArtifactKind.Mlir, externalPath));
    }
    return (new StudioProjectManifest(StudioContractVersions.Project, projectId ?? id, id, artifacts, "hwir"),
        hwir, rtl);
}

async Task Publish(StudioProjectManifest manifest)
{
    var stagedPointer = Path.Combine(workspace, "manifest.next-" + Guid.NewGuid().ToString("N"));
    await File.WriteAllTextAsync(stagedPointer, JsonSerializer.Serialize(manifest, StudioJson.Options));
    for (int attempt = 0; ; attempt++)
    {
        try
        {
            File.Move(stagedPointer, manifestPath, overwrite: true); // manifest published LAST
            return;
        }
        catch (UnauthorizedAccessException) when (attempt < 7)
        {
            // High-frequency watcher publication can encounter a transient Windows
            // replacement denial. Retry only the test publisher's atomic commit.
            await Task.Delay(20);
        }
    }
}

try
{
    var first = await Bundle("first", 'a');
    await Publish(first.Manifest);
    Stopwatch loaderTimer = Stopwatch.StartNew();
    var imported = await loader.OpenAsync(manifestPath);
    loaderTimer.Stop();
    Console.WriteLine($"S03 synthetic loader sample: {loaderTimer.Elapsed.TotalMilliseconds:F1} ms; includes four Yosys JSON candidates, one above the 2 MiB preview cap; not GUI latency.");
    Check(imported.Success && imported.Value is not null, "original import remains valid");
    var firstSession = imported.Value!;
    var manifestBytesForPin = await File.ReadAllBytesAsync(manifestPath);
    string exactManifestPin = Convert.ToHexStringLower(SHA256.HashData(manifestBytesForPin));
    int pinnedCallbackCount = 0;
    var pinnedLoader = new StudioWorkspaceLoader((_, _) =>
    {
        Interlocked.Increment(ref pinnedCallbackCount);
        return Task.CompletedTask;
    });
    var wrongManifestPin = await pinnedLoader.OpenPinnedAsync(manifestPath, new string('0', 64));
    Check(!wrongManifestPin.Success && pinnedCallbackCount == 0,
        "pinned import refuses a manifest mismatch before callback or artifact admission");
    var exactManifestImport = await pinnedLoader.OpenPinnedAsync(manifestPath, exactManifestPin);
    Check(exactManifestImport.Success && exactManifestImport.Value?.Project.ProjectId == firstSession.Project.ProjectId &&
          pinnedCallbackCount == 1 && string.Equals(exactManifestImport.Value.ProjectManifestSha256,
              exactManifestPin, StringComparison.OrdinalIgnoreCase),
        "exact manifest pin admits the same fixture after the callback");
    Check(firstSession.Project.ProjectId == "first" &&
          firstSession.ProjectPath == manifestPath &&
          firstSession.Artifacts.All(a => a.HasDeclaredDigest) &&
          firstSession.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
          firstSession.RtlText!.Contains("module top", StringComparison.Ordinal) &&
          firstSession.Diagnostics.Any(d => d.Contains("not RTL equivalence", StringComparison.Ordinal)),
        "source API and candidate-only trust preserved");
    Check(firstSession.Artifacts is not List<StudioArtifactInspection>,
        "published inspection list is not mutable List");
    Check(firstSession.ArtifactSetCoherence == StudioArtifactSetCoherence.Pinned,
        "fully pinned v1 publication exposes available artifact coherence");
    Check(firstSession.PhysicalReportPreviews?.Count == 5 &&
          firstSession.PhysicalReportPreviews.Single(x => x.ArtifactId == "sta-report").Text ==
              "wns -0.125\ntns -1.5\n" &&
          firstSession.PhysicalReportPreviews.Single(x => x.ArtifactId == "binary-report").Text is null &&
          firstSession.PhysicalReportPreviews.Single(x => x.ArtifactId == "binary-report")
              .UnavailableReason!.Contains("ASCII", StringComparison.Ordinal) &&
          firstSession.PhysicalReportPreviews.Single(x => x.ArtifactId == "oversized-report").Text is null &&
          firstSession.PhysicalReportPreviews.Single(x => x.ArtifactId == "oversized-report")
              .UnavailableReason!.Contains("256 KiB", StringComparison.Ordinal) &&
          firstSession.PhysicalReportPreviews.Single(x => x.ArtifactId == "aggregate-b").Text is null &&
          firstSession.PhysicalReportPreviews.Single(x => x.ArtifactId == "aggregate-b")
              .UnavailableReason!.Contains("budget", StringComparison.Ordinal) &&
          firstSession.PhysicalReportPreviews.All(x => x.ArtifactId != "unrecognized-report"),
        "physical report preview is exact-format, hash-bound, safe-text-only and bounded per-report/aggregate");
    Check(firstSession.YosysNetlistPreviews?.Single(x => x.ArtifactId == "yosys-netlist") is
        { HasSummary: true, Modules: 2, Ports: 2, Cells: 2 },
        "Yosys JSON summary counts only modules, ports and cells from the captured exact bytes");
    Check(firstSession.YosysNetlistPreviews?.Single(x => x.ArtifactId == "malformed-yosys-netlist") is
        { HasSummary: false, UnavailableReason: not null } malformedYosys &&
          malformedYosys.UnavailableReason.Contains("malformed", StringComparison.Ordinal) &&
          firstSession.YosysNetlistPreviews.Single(x => x.ArtifactId == "duplicate-yosys-netlist") is
              { HasSummary: false, UnavailableReason: not null } duplicateYosys &&
          duplicateYosys.UnavailableReason.Contains("duplicated", StringComparison.Ordinal) &&
          firstSession.YosysNetlistPreviews.Single(x => x.ArtifactId == "oversized-yosys-netlist") is
              { HasSummary: false, UnavailableReason: not null } oversizedYosys &&
          oversizedYosys.UnavailableReason.Contains("2 MiB", StringComparison.Ordinal),
        "Yosys JSON preview refuses malformed, duplicate-key and over-limit candidates without losing integrity admission");

    // A persisted Recent entry is only a path hint. If the manifest disappears,
    // a reload must refuse it without replacing the already accepted snapshot.
    var missingManifestPath = manifestPath + ".recent-missing";
    var missingManifestEvents = new ConcurrentQueue<StudioWorkspaceReloadEventArgs>();
    using (var missingManifestCoordinator = new StudioWorkspaceReloadCoordinator(
               manifestPath, loader.OpenAsync, TimeSpan.FromSeconds(5)))
    {
        await missingManifestCoordinator.ReloadAsync();
        var acceptedBeforeMissing = missingManifestCoordinator.CurrentSession;
        Check(acceptedBeforeMissing?.Project.ProjectId == "first",
            "Recent missing-manifest fixture establishes last-good session");
        missingManifestCoordinator.StateChanged += (_, e) => missingManifestEvents.Enqueue(e);
        File.Move(manifestPath, missingManifestPath);
        try
        {
            await missingManifestCoordinator.ReloadAsync();
            Check(ReferenceEquals(missingManifestCoordinator.CurrentSession, acceptedBeforeMissing) &&
                missingManifestEvents.Any(e => e.Phase == StudioWorkspaceReloadPhase.Rejected &&
                    e.CurrentSession?.Project.ProjectId == "first"),
                "missing Recent manifest is refused and the last-good accepted session remains available");
        }
        finally
        {
            File.Move(missingManifestPath, manifestPath, overwrite: true);
        }
    }
    if (OperatingSystem.IsWindows() && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture ==
        System.Runtime.InteropServices.Architecture.X64)
    {
        var unsupportedLoader = new StudioWorkspaceLoader(new StudioSecureArtifactReader(
            _ => { }, _ => throw new PlatformNotSupportedException("deterministic unsupported-platform refusal")));
        var unsupported = await unsupportedLoader.OpenAsync(manifestPath);
        Check(!unsupported.Success && unsupported.Error?.Contains("deterministic unsupported-platform refusal",
                  StringComparison.Ordinal) == true,
            "unsupported secure-reader platform returns a load refusal instead of escaping OpenAsync");
    }

    // v1 remains compatible when optional pins are absent, but the accepted session
    // must make the resulting cross-artifact coherence limitation explicit.
    var originalManifest = first.Manifest;
    var legacyDirectory = Path.Combine(workspace, "legacy-unpinned");
    Directory.CreateDirectory(legacyDirectory);
    var legacyFiles = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (var artifact in first.Manifest.Artifacts)
    {
        var sourcePath = Path.GetFullPath(Path.Combine(workspace,
            artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
        var targetPath = Path.Combine(legacyDirectory, Path.GetFileName(sourcePath));
        File.Copy(sourcePath, targetPath, overwrite: true);
        legacyFiles.Add(artifact.Id, Path.GetRelativePath(workspace, targetPath).Replace('\\', '/'));
    }
    StudioProjectManifest LegacyManifest(IEnumerable<StudioArtifactReference> artifacts) =>
        first.Manifest with { Artifacts = artifacts.Select(a => a with { RelativePath = legacyFiles[a.Id] }).ToArray() };
    foreach (var unpinnedArtifact in new[]
             {
                 first.Manifest.Artifacts[0] with { Sha256 = null },
                 first.Manifest.Artifacts[0] with { ByteLength = null },
                 first.Manifest.Artifacts[0] with { Sha256 = null, ByteLength = null }
             })
    {
        var unpinned = LegacyManifest(first.Manifest.Artifacts.Select(a => a.Id == unpinnedArtifact.Id
            ? unpinnedArtifact : a));
        await Publish(unpinned);
        var acceptedUnpinned = await loader.OpenAsync(manifestPath);
        Check(acceptedUnpinned.Success && acceptedUnpinned.Value?.ArtifactSetCoherence ==
              StudioArtifactSetCoherence.Unavailable,
            "v1 missing SHA/length remains readable and reports coherence unavailable: " + acceptedUnpinned.Error);
        Check(acceptedUnpinned.Value!.Diagnostics.Any(d => d.Contains("Legacy artifact admission", StringComparison.Ordinal)),
            "legacy path-based admission is explicitly diagnosed");
    }

    // An unpinned RTL can be replaced after manifest capture and admitted beside
    // the old-generation HWIR. It is intentionally accepted for legacy v1, with
    // an explicit unavailable state instead of an immutable-publication claim.
    var legacyUnpinned = LegacyManifest(first.Manifest.Artifacts.Select(a => a with { Sha256 = null, ByteLength = null }));
    await Publish(legacyUnpinned);
    var legacyRtlPath = Path.Combine(workspace, legacyFiles["rtl"].Replace('/', Path.DirectorySeparatorChar));
    var legacyRtlBytes = await File.ReadAllBytesAsync(legacyRtlPath);
    var replaceUnpinnedAfterCapture = 0;
    var unpinnedRacingLoader = new StudioWorkspaceLoader(async (_, token) =>
    {
        if (Interlocked.Exchange(ref replaceUnpinnedAfterCapture, 0) == 1)
            await File.WriteAllTextAsync(legacyRtlPath, "module other_generation; endmodule\n", token);
    });
    try
    {
        Volatile.Write(ref replaceUnpinnedAfterCapture, 1);
        var mixed = await unpinnedRacingLoader.OpenAsync(manifestPath);
        Check(mixed.Success && mixed.Value?.ArtifactSetCoherence == StudioArtifactSetCoherence.Unavailable &&
              !mixed.Value.Artifacts.Single(a => a.Artifact.Id == "rtl").ActualSha256.Equals(
                  Convert.ToHexString(SHA256.HashData(legacyRtlBytes)).ToLowerInvariant(),
                  StringComparison.OrdinalIgnoreCase),
            "mixed-generation unpinned v1 set remains explicitly coherence-unavailable");
    }
    finally
    {
        await File.WriteAllBytesAsync(legacyRtlPath, legacyRtlBytes);
        await Publish(originalManifest);
    }

    // Deterministically replace the pointer after its bytes have been captured but
    // before parsing/copying begins. The loader must reject the mixed publication.
    var replacement = await Bundle("replacement-during-admission", '2');
    var replaceOnNextCapture = 0;
    var racingLoader = new StudioWorkspaceLoader(async (_, token) =>
    {
        if (Interlocked.Exchange(ref replaceOnNextCapture, 0) == 1)
            await Publish(replacement.Manifest);
    });
    var admissionEvents = new ConcurrentQueue<StudioWorkspaceReloadEventArgs>();
    using (var admissionCoordinator = new StudioWorkspaceReloadCoordinator(
               manifestPath,
               (path, token) => Volatile.Read(ref replaceOnNextCapture) == 1
                   ? racingLoader.OpenAsync(path, token)
                   : loader.OpenAsync(path, token),
               TimeSpan.FromSeconds(1)))
    {
        await admissionCoordinator.ReloadAsync();
        var accepted = admissionCoordinator.CurrentSession;
        Check(accepted?.Project.ProjectId == "first", "admission fixture establishes last-good");
        admissionCoordinator.StateChanged += (_, e) => admissionEvents.Enqueue(e);
        Volatile.Write(ref replaceOnNextCapture, 1);
        await admissionCoordinator.ReloadAsync();
        Check(ReferenceEquals(admissionCoordinator.CurrentSession, accepted) &&
              admissionEvents.Any(e => e.Phase == StudioWorkspaceReloadPhase.Rejected &&
                  e.Diagnostic?.Contains("Manifest changed during import", StringComparison.Ordinal) == true),
            "manifest replacement during admission is rejected and last-good is retained");
    }
    await Publish(first.Manifest);

    // Replace a referenced artifact after the loader has captured the manifest bytes.
    // The pinned digest must reject the new bytes, and the reload coordinator must
    // keep the previously admitted session. Restore the fixture even if an assertion fails.
    var firstRtlBytes = await File.ReadAllBytesAsync(first.RtlPath);
    var replaceArtifactOnNextCapture = 0;
    var artifactRacingLoader = new StudioWorkspaceLoader(async (_, token) =>
    {
        if (Interlocked.Exchange(ref replaceArtifactOnNextCapture, 0) == 1)
            await File.WriteAllTextAsync(first.RtlPath, "module substituted; endmodule\n", token);
    });
    var artifactEvents = new ConcurrentQueue<StudioWorkspaceReloadEventArgs>();
    try
    {
        using var artifactCoordinator = new StudioWorkspaceReloadCoordinator(
            manifestPath,
            (path, token) => Volatile.Read(ref replaceArtifactOnNextCapture) == 1
                ? artifactRacingLoader.OpenAsync(path, token)
                : loader.OpenAsync(path, token),
            TimeSpan.FromSeconds(1));
        await artifactCoordinator.ReloadAsync();
        var acceptedArtifactSession = artifactCoordinator.CurrentSession;
        Check(acceptedArtifactSession?.Project.ProjectId == "first",
            "artifact race fixture establishes last-good");
        artifactCoordinator.StateChanged += (_, e) => artifactEvents.Enqueue(e);
        Volatile.Write(ref replaceArtifactOnNextCapture, 1);
        await artifactCoordinator.ReloadAsync();
        Check(ReferenceEquals(artifactCoordinator.CurrentSession, acceptedArtifactSession) &&
              artifactEvents.Any(e => e.Phase == StudioWorkspaceReloadPhase.Rejected &&
                  (e.Diagnostic?.Contains("SHA-256 mismatch", StringComparison.Ordinal) == true ||
                   e.Diagnostic?.Contains("byte length differs", StringComparison.OrdinalIgnoreCase) == true ||
                   e.Diagnostic?.Contains("single-link", StringComparison.OrdinalIgnoreCase) == true ||
                   e.Diagnostic?.Contains("reparse", StringComparison.OrdinalIgnoreCase) == true ||
                   e.Diagnostic?.Contains("handle-based", StringComparison.OrdinalIgnoreCase) == true ||
                   e.Diagnostic?.Contains("no-follow", StringComparison.OrdinalIgnoreCase) == true)),
            "artifact replacement after manifest capture fails pinned digest and retains last-good");
    }
    finally
    {
        await File.WriteAllBytesAsync(first.RtlPath, firstRtlBytes);
    }

    // The secure reader owns pinned artifact reads now. Keep the legacy streaming
    // copier's bounded-copy mutation test separate from the secure handle admission
    // tests in WorkspaceSecurity.Smoke; this seam remains exercised for unpinned data.
    var largeRtlBytes = System.Text.Encoding.UTF8.GetBytes(
        "module top; endmodule\n//" + new string('x', 256 * 1024));
    await File.WriteAllBytesAsync(first.RtlPath, largeRtlBytes);
    var largeRtlHash = Convert.ToHexString(SHA256.HashData(largeRtlBytes)).ToLowerInvariant();
    var largeRtlManifest = first.Manifest with
    {
        Artifacts = first.Manifest.Artifacts.Select(a => a.Id == "rtl"
            ? a with { Sha256 = largeRtlHash, ByteLength = largeRtlBytes.LongLength }
            : a).ToArray()
    };
    await Publish(largeRtlManifest);
    var truncateDuringCopy = 0;
    var mutationDenied = 0;
    var mutationSucceeded = 0;
    var inCopyLoader = new StudioWorkspaceLoader(
        new StudioSecureArtifactReader(_ => { }, relativePath =>
        {
            if (relativePath == largeRtlManifest.Artifacts.Single(a => a.Id == "rtl").RelativePath &&
                Interlocked.Exchange(ref truncateDuringCopy, 0) == 1)
            {
                // Windows secure open intentionally omits write sharing. If the
                // mutation succeeds, subsequent size/digest checks must reject it.
                try
                {
                    using var source = new FileStream(first.RtlPath, FileMode.Open, FileAccess.Write,
                        FileShare.ReadWrite | FileShare.Delete);
                    source.SetLength(0);
                    source.Flush();
                    Interlocked.Exchange(ref mutationSucceeded, 1);
                }
                catch (IOException) { Interlocked.Exchange(ref mutationDenied, 1); }
                catch (UnauthorizedAccessException) { Interlocked.Exchange(ref mutationDenied, 1); }
            }
        }));
    var inCopyEvents = new ConcurrentQueue<StudioWorkspaceReloadEventArgs>();
    try
    {
        using var inCopyCoordinator = new StudioWorkspaceReloadCoordinator(
            manifestPath,
            (path, token) => Volatile.Read(ref truncateDuringCopy) == 1
                ? inCopyLoader.OpenAsync(path, token)
                : loader.OpenAsync(path, token),
            TimeSpan.FromSeconds(1));
        await inCopyCoordinator.ReloadAsync();
        var acceptedInCopySession = inCopyCoordinator.CurrentSession;
        Check(acceptedInCopySession?.Project.ProjectId == "first",
            "in-copy race fixture establishes last-good");
        inCopyCoordinator.StateChanged += (_, e) => inCopyEvents.Enqueue(e);
        Volatile.Write(ref truncateDuringCopy, 1);
        await inCopyCoordinator.ReloadAsync();
        bool secureReadRejectedMutation = inCopyEvents.Any(e => e.Phase == StudioWorkspaceReloadPhase.Rejected &&
                  (e.Diagnostic?.Contains("SHA-256 mismatch", StringComparison.Ordinal) == true ||
                   e.Diagnostic?.Contains("size mismatch", StringComparison.OrdinalIgnoreCase) == true ||
                   e.Diagnostic?.Contains("changed size", StringComparison.OrdinalIgnoreCase) == true ||
                   e.Diagnostic?.Contains("byte length differs", StringComparison.OrdinalIgnoreCase) == true));
        bool secureHandleProtectedBytes = mutationDenied == 1 &&
            inCopyCoordinator.CurrentSession?.Artifacts.Single(a => a.Artifact.Id == "rtl").ActualSha256 == largeRtlHash;
        Check(Volatile.Read(ref truncateDuringCopy) == 0 &&
              (secureReadRejectedMutation || secureHandleProtectedBytes) &&
              (!secureReadRejectedMutation || ReferenceEquals(inCopyCoordinator.CurrentSession, acceptedInCopySession)),
            "secure handle denies concurrent write or rejects changed bytes and preserves last-good on rejection");
    }
    finally
    {
        await File.WriteAllBytesAsync(first.RtlPath, firstRtlBytes);
        await Publish(originalManifest);
    }

    Check(firstSession.MlirPreviews?.Count == (externalMlir is null ? 2 : 3) &&
          firstSession.MlirPreviews[0].Text!.Contains("hw.module", StringComparison.Ordinal) &&
          firstSession.MlirPreviews[0].HasDeclaredDigest && firstSession.MlirPreviews[1].HasDeclaredDigest &&
          firstSession.MlirPreviews[1].Text is null &&
          firstSession.MlirPreviews[1].UnavailableReason!.Contains("UTF-8", StringComparison.Ordinal),
        "verified MLIR previews show text and reject invalid UTF-8 without rejecting workspace");
    if (externalMlir is not null)
    {
        var actual = firstSession.MlirPreviews!.Single(x => x.ArtifactId == "mlir-external");
        Check(actual.Text is not null && System.Text.Encoding.UTF8.GetBytes(actual.Text).SequenceEqual(externalMlir) &&
              actual.Sha256.Equals(Convert.ToHexString(SHA256.HashData(externalMlir)), StringComparison.OrdinalIgnoreCase),
            "explicit MLIR output survives hash-checked workspace import");
        Console.WriteLine("PASS explicit local MLIR imported as candidate text; CIRCT was not launched by Studio.");
    }
    var mlirPath = Path.Combine(Path.GetDirectoryName(first.HwirPath)!, "candidate.mlir");
    var originalMlir = await File.ReadAllBytesAsync(mlirPath);
    await File.WriteAllTextAsync(mlirPath, "modified MLIR");
    var changedMlir = await loader.OpenAsync(manifestPath);
    Check(!changedMlir.Success, "changed MLIR fails artifact integrity check");
    await File.WriteAllBytesAsync(mlirPath, originalMlir);

    var updates = new ConcurrentQueue<StudioWorkspaceReloadEventArgs>();
    using (var coordinator = new StudioWorkspaceReloadCoordinator(
               manifestPath, loader.OpenAsync, TimeSpan.FromMilliseconds(130)))
    {
        coordinator.StateChanged += (_, e) => updates.Enqueue(e);
        await coordinator.ReloadAsync();
        await Eventually(() => coordinator.CurrentSession?.Project.ProjectId == "first",
            "first publish visible");
        var old = coordinator.CurrentSession!;

        // Publisher-like staging writes must NOT publish until atomic pointer rename.
        var second = await Bundle("second", 'b', "first");
        await File.WriteAllTextAsync(Path.Combine(workspace, "unrelated.tmp"), "staging");
        await Task.Delay(350);
        Check(ReferenceEquals(coordinator.CurrentSession, old),
            "staging/unrelated writes ignored");
        await Publish(second.Manifest);
        await Eventually(() => coordinator.CurrentSession?.Project.ProjectId == "first" &&
                               !ReferenceEquals(coordinator.CurrentSession, old),
            "manifest rename publishes second snapshot");
        Check(!ReferenceEquals(coordinator.CurrentSession, old), "atomic session swap");
        var sameProjectSession = coordinator.CurrentSession!;

        var foreign = await Bundle("foreign", '3');
        await Publish(foreign.Manifest);
        long foreignGeneration = coordinator.Generation;
        await coordinator.ReloadAsync();
        await Eventually(() => updates.Any(e => e.Generation > foreignGeneration &&
            e.Phase == StudioWorkspaceReloadPhase.Rejected &&
            e.Diagnostic?.Contains("identity", StringComparison.OrdinalIgnoreCase) == true),
            "foreign project identity is rejected");
        Check(ReferenceEquals(coordinator.CurrentSession, sameProjectSession),
            "foreign project identity rejection preserves exact last-good session");
        await Publish(second.Manifest);
        long restoredGeneration = coordinator.Generation;
        await coordinator.ReloadAsync();
        await Eventually(() => updates.Any(e => e.Generation > restoredGeneration &&
            e.Phase == StudioWorkspaceReloadPhase.Published),
            "same-project pointer restored after foreign identity refusal");

        // Multiple manifests in a burst coalesce to the final generation.
        var third = await Bundle("third", 'c', "first");
        var fourth = await Bundle("fourth", 'd', "first");
        var fifth = await Bundle("fifth", 'e', "first");
        await Publish(third.Manifest);
        await Publish(fourth.Manifest);
        await Publish(fifth.Manifest);
        await Eventually(() => coordinator.CurrentSession?.Project.ProjectId == "first" &&
                               coordinator.CurrentSession.Project.Title == "fifth",
            "last manifest wins on burst");
        await Task.Delay(400);
        Check(coordinator.CurrentSession?.Project.ProjectId == "first" &&
              coordinator.CurrentSession.Project.Title == "fifth",
            "no stale post-burst overwrite");
        var stable = coordinator.CurrentSession!;
        var publishedBefore = updates.Count(e => e.Phase == StudioWorkspaceReloadPhase.Published);
        await File.WriteAllTextAsync(Path.Combine(workspace, "noise.json"), "1");
        await File.AppendAllTextAsync(Path.Combine(workspace, "noise.json"), "2");
        await Task.Delay(300);
        Check(updates.Count(e => e.Phase == StudioWorkspaceReloadPhase.Published) ==
              publishedBefore, "artifact notifications do not cause a reload cycle");

        // A manual ReloadAsync awaits its own generation, not a later watcher
        // generation that supersedes it. Wait for a terminal rejection from a
        // generation started for this pointer before asserting retained identity.
        async Task ReloadRejected(string what, Func<StudioWorkspaceReloadEventArgs, bool>? detail = null)
        {
            long before = coordinator.Generation;
            await coordinator.ReloadAsync();
            await Eventually(() => updates.Any(e => e.Generation > before &&
                e.Phase == StudioWorkspaceReloadPhase.Rejected &&
                (detail is null || detail(e))), what + ": terminal rejection");
            Check(ReferenceEquals(coordinator.CurrentSession, stable), what + ": retained exact session");
        }

        // Bad byte digest: preserve the previously validated session.
        var tampered = await Bundle("tampered", '6', "first");
        await File.AppendAllTextAsync(tampered.RtlPath, "// modified after digest\n");
        await Publish(tampered.Manifest);
        await ReloadRejected("hash mismatch rejects without partial replacement", e =>
            e.Diagnostic?.Contains("SHA-256", StringComparison.Ordinal) == true ||
            e.Diagnostic?.Contains("digest", StringComparison.OrdinalIgnoreCase) == true ||
            e.Diagnostic?.Contains("byte length differs", StringComparison.OrdinalIgnoreCase) == true);

        // Incomplete folder and old manifest do not replace the snapshot.
        var missing = await Bundle("missing", '7', "first");
        File.Delete(missing.HwirPath);
        await Publish(missing.Manifest);
        await ReloadRejected("manifest referencing incomplete folder rejected");
        var stale = await Bundle("stale", '8', "first");
        // Make the pointer invalid before it becomes observable. Publishing a
        // valid snapshot and deleting its RTL afterward can legitimately race
        // with a watcher that already captured all valid immutable bytes.
        File.Delete(stale.RtlPath);
        await Publish(stale.Manifest);
        await ReloadRejected("deleted referenced artifact rejected");

        // Directory link even when it resolves to an otherwise-valid inside snapshot.
        var link = Path.Combine(workspace, "snapshots", new string('f', 64));
        var linked = false;
        try
        {
            Directory.CreateSymbolicLink(link, Path.GetDirectoryName(first.HwirPath)!);
            linked = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            PlatformNotSupportedException) { /* Windows without symlink privilege */ }
        if (linked)
        {
            var path = "snapshots/" + new string('f', 64) + "/hwir-preview.json";
            var evil = first.Manifest with
            {
                ProjectId = "first",
                Artifacts = first.Manifest.Artifacts.Select(a =>
                    a.Id == "hwir" ? a with { RelativePath = path } : a).ToArray()
            };
            await Publish(evil);
            await ReloadRejected("reparse link rejected before reading");
        }

        // Scan succeeded, then an artifact was unlinked before the next Read.
        var raced = await Bundle("lost-after-scan", '9', "first");
        var checkedPath = new WorkspaceArtifactLocator().ResolveExistingPath(
            workspace, raced.Manifest.Artifacts[0]);
        Check(File.Exists(checkedPath), "pre-read scan located artifact");
        File.Delete(checkedPath);
        await Publish(raced.Manifest);
        await ReloadRejected("file disappearing between scan and read never replaces snapshot");

        // Two different artifact IDs naming one path must be rejected before capture,
    // even when both digests and lengths are individually correct.
    var alias = await Bundle("alias", '1', "first");
    var aliasedManifest = alias.Manifest with
    {
        Artifacts = alias.Manifest.Artifacts.Concat(
            [alias.Manifest.Artifacts[0] with { Id = "same-file-other-id" }]).ToArray()
    };
    await Publish(aliasedManifest);
    var aliasImport = await loader.OpenAsync(manifestPath);
    Check(!aliasImport.Success &&
          aliasImport.Error?.Contains("collid", StringComparison.OrdinalIgnoreCase) == true,
        "manifest artifact path alias rejected before snapshot capture");
    await ReloadRejected("path alias rejection retains previous session", e =>
        e.Diagnostic?.Contains("collid", StringComparison.OrdinalIgnoreCase) == true);

    // Recovery from all failures: no sticky rejected state.
        var recovered = await Bundle("recovered", '0', "first");
        await Publish(recovered.Manifest);
        var recoveredImport = await loader.OpenAsync(manifestPath);
        Check(recoveredImport.Success && recoveredImport.Value?.Project.ProjectId == "first" &&
            recoveredImport.Value.Graph.Trust == StudioDocumentTrust.StructuralOnly,
            "recovery fixture directly admits through ordinary loader: " + recoveredImport.Error);
        long recoveryBefore = coordinator.Generation;
        await coordinator.ReloadAsync();
        await Eventually(() => coordinator.CurrentSession?.Project.ProjectId == "first" &&
            updates.Any(e => e.Generation > recoveryBefore && e.Phase == StudioWorkspaceReloadPhase.Published &&
                e.CurrentSession?.Project.Title == "recovered"),
            "valid snapshot replaces prior one after rejections");
        Check(!ReferenceEquals(coordinator.CurrentSession, stable),
            "recovery commits a new complete accepted session");
        Check(updates.Where(e => e.Phase == StudioWorkspaceReloadPhase.Published)
              .All(e => e.CurrentSession!.Graph.Trust == StudioDocumentTrust.StructuralOnly),
            "no publish promotes proof");
    }

    // Adversarial noncooperative loaders: cancellation and generation are checked
    // even when an outdated operation completes successfully OUT OF ORDER.
    await Publish(first.Manifest);
    var raceBaseImport = await loader.OpenAsync(manifestPath);
    var raceAlternativeImport = await loader.OpenAsync(manifestPath);
    Check(raceBaseImport.Success && raceBaseImport.Value is not null &&
          raceAlternativeImport.Success && raceAlternativeImport.Value is not null &&
          !ReferenceEquals(raceBaseImport.Value, raceAlternativeImport.Value),
        "out-of-order race sessions are independently admitted from the same restored manifest");
    var raceBaseSession = raceBaseImport.Value!;
    var raceAlternativeSession = raceAlternativeImport.Value!;
    var slow = new TaskCompletionSource<StudioLoadResult<StudioWorkspaceSession>>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var fast = new TaskCompletionSource<StudioLoadResult<StudioWorkspaceSession>>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var call = 0;
    using (var concurrent = new StudioWorkspaceReloadCoordinator(
        manifestPath,
        (_, _) => Interlocked.Increment(ref call) == 1 ? slow.Task : fast.Task,
        TimeSpan.FromSeconds(1)))
    {
        var observed = new ConcurrentQueue<StudioWorkspaceReloadEventArgs>();
        concurrent.StateChanged += (_, e) => observed.Enqueue(e);
        var pendingOld = concurrent.ReloadAsync();
        var pendingNew = concurrent.ReloadAsync();
        var independentlyAdmittedSession = raceAlternativeSession;
        Check(independentlyAdmittedSession.Project.ProjectId == raceBaseSession.Project.ProjectId,
            "out-of-order race uses a second independently admitted session for the same project");
        fast.SetResult(new(independentlyAdmittedSession, null));
        await pendingNew;
        slow.SetResult(new(raceBaseSession, null));
        await pendingOld;
        Check(ReferenceEquals(concurrent.CurrentSession, independentlyAdmittedSession) &&
              observed.Count(e => e.Phase == StudioWorkspaceReloadPhase.Published) == 1,
            $"old and canceled result cannot overwrite last generation (current={concurrent.CurrentSession?.Project.ProjectId}, published={observed.Count(e => e.Phase == StudioWorkspaceReloadPhase.Published)}, calls={call}, events={string.Join("|", observed.Select(e => e.Phase + ":" + e.Diagnostic))})");
    }

    // A newer failed generation must retain the last accepted session and must
    // also prevent an older successful operation from publishing afterward.
    var supersededSuccess = new TaskCompletionSource<StudioLoadResult<StudioWorkspaceSession>>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var newestFailure = new TaskCompletionSource<StudioLoadResult<StudioWorkspaceSession>>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var generationCall = 0;
    using (var failedNewest = new StudioWorkspaceReloadCoordinator(
               manifestPath,
               (_, _) => Interlocked.Increment(ref generationCall) switch
               {
                   1 => Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(raceBaseSession, null)),
                   2 => supersededSuccess.Task,
                   _ => newestFailure.Task
               },
               TimeSpan.FromSeconds(1)))
    {
        var observed = new ConcurrentQueue<StudioWorkspaceReloadEventArgs>();
        failedNewest.StateChanged += (_, e) => observed.Enqueue(e);
        await failedNewest.ReloadAsync();
        var acceptedBeforeRace = failedNewest.CurrentSession;
        Check(acceptedBeforeRace is not null, "race fixture establishes last-good session");

        var oldOperation = failedNewest.ReloadAsync();
        var newOperation = failedNewest.ReloadAsync();
        newestFailure.SetResult(new(null, "newest publication is incomplete"));
        await newOperation;
        supersededSuccess.SetResult(new(raceAlternativeSession, null));
        await oldOperation;

        Check(ReferenceEquals(failedNewest.CurrentSession, acceptedBeforeRace) &&
              observed.Count(e => e.Phase == StudioWorkspaceReloadPhase.Published) == 1 &&
              observed.Any(e => e.Phase == StudioWorkspaceReloadPhase.Rejected &&
                  e.Diagnostic?.Contains("incomplete", StringComparison.Ordinal) == true),
            "newest rejection preserves last-good and blocks older successful generation");
    }

    var delayed = new TaskCompletionSource<StudioLoadResult<StudioWorkspaceSession>>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var cancellationCall = 0;
    using (var canceled = new StudioWorkspaceReloadCoordinator(
               manifestPath,
               (_, _) => Interlocked.Increment(ref cancellationCall) == 1
                   ? Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(raceBaseSession, null))
                   : delayed.Task,
               TimeSpan.FromSeconds(1)))
    {
        await canceled.ReloadAsync();
        var acceptedBeforeCancel = canceled.CurrentSession;
        Check(acceptedBeforeCancel?.Project.ProjectId == "first",
            "cancellation fixture establishes last-good session");
        using var cancellation = new CancellationTokenSource();
        var task = canceled.ReloadAsync(cancellation.Token);
        cancellation.Cancel();
        delayed.SetResult(new(raceBaseSession, null));
        await task;
        Check(ReferenceEquals(canceled.CurrentSession, acceptedBeforeCancel) &&
              canceled.CurrentSession?.Project.ProjectId == "first",
            "external cancellation drops late load and preserves last-good accepted session");
    }

    // A reentrant observer that starts a new load cannot cause later observers to
    // see the obsolete Loading event or a stale successful publication.
    var entered = 0;
    var seen = new List<long>();
    using (var reentrant = new StudioWorkspaceReloadCoordinator(
               manifestPath, (_, _) => Task.FromResult(
                   new StudioLoadResult<StudioWorkspaceSession>(raceBaseSession, null)),
               TimeSpan.FromSeconds(5)))
    {
        reentrant.StateChanged += (_, e) =>
        {
            if (e.Phase == StudioWorkspaceReloadPhase.Loading &&
                Interlocked.Increment(ref entered) == 1)
                _ = reentrant.ReloadAsync();
        };
        reentrant.StateChanged += (_, e) =>
        {
            seen.Add(e.Generation);
        };
        await reentrant.ReloadAsync();
        await Eventually(() => reentrant.CurrentSession is not null,
            "reentrant latest generation completes independently");
        Check(seen.SequenceEqual(seen.Order()) &&
              seen.All(g => g == reentrant.Generation) &&
              reentrant.CurrentSession is not null,
            "reentrant event dispatch cannot publish an obsolete generation");
    }

    // A failing watcher subscriber must not prevent subsequent observers or
    // poison future FS events, even under manifest pointer rename bursts.
    var delivered = 0;
    using (var watcher = new StudioProjectWatcher(manifestPath, TimeSpan.FromMilliseconds(10)))
    {
        watcher.ArtifactsChanged += (_, _) => throw new InvalidOperationException("broken UI");
        watcher.ArtifactsChanged += (_, _) => Interlocked.Increment(ref delivered);
        for (var i = 0; i < 30; i++) await Publish(first.Manifest);
        await Eventually(() => Volatile.Read(ref delivered) > 0,
            "watcher notifies healthy subscriber after burst");
    }

    var faulted = 0;
    var faultDiagnostic = "";
    using (var faultWatcher = new StudioProjectWatcher(manifestPath, TimeSpan.FromSeconds(30)))
    {
        faultWatcher.Faulted += (_, _) => throw new InvalidOperationException("broken fault observer");
        faultWatcher.Faulted += (_, e) =>
        {
            Interlocked.Increment(ref faulted);
            faultDiagnostic = e.Diagnostic;
        };
        faultWatcher.PublishFault(new IOException("synthetic buffer overflow"));
        Check(Volatile.Read(ref faulted) == 1 &&
              faultDiagnostic.Contains("synthetic buffer overflow", StringComparison.Ordinal),
            "synthetic watcher fault is delivered to healthy observers despite a throwing subscriber");
        faultWatcher.Dispose(); // cancel the scheduled rescan before any change notification
    }

    var late = new TaskCompletionSource<StudioLoadResult<StudioWorkspaceSession>>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var disposed = new StudioWorkspaceReloadCoordinator(
        manifestPath, (_, _) => late.Task, TimeSpan.FromSeconds(1));
    var afterDispose = new ConcurrentQueue<StudioWorkspaceReloadEventArgs>();
    disposed.StateChanged += (_, e) => afterDispose.Enqueue(e);
    var running = disposed.ReloadAsync();
    disposed.Dispose();
    late.SetResult(new(firstSession, null));
    await running;
    Check(disposed.CurrentSession is null &&
          !afterDispose.Any(e => e.Phase == StudioWorkspaceReloadPhase.Published),
        "dispose prevents late publication");
    bool throws = false;
    try { await disposed.ReloadAsync(); }
    catch (ObjectDisposedException) { throws = true; }
    Check(throws, "reload after disposal refused");
}
finally
{
    Directory.Delete(workspace, recursive: true);
}

Console.WriteLine("Studio S03 workspace reload smoke PASS (read-only, no RTL verification).");

