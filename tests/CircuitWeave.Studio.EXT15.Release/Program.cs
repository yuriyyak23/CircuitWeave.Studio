using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.EXT15;

try
{
    if (args.Length == 0) throw new ArgumentException("Usage: pack|verify|install|uninstall|launch-smoke|selftest");
    switch (args[0])
    {
        case "pack" when args.Length is 6 or 7:
            Console.WriteLine("CANDIDATE: " + ReleasePackage.Pack(args[1], args[2], args[3], args[4], args[5],
                args.Length == 7 ? args[6] : "WinUI"));
            break;
        case "verify" when args.Length == 2:
            var verified = ReleasePackage.Verify(args[1]);
            Console.WriteLine("PASS: pinned archive verified; " + verified.Files.Count + " files; " + verified.RuntimeIdentifier);
            break;
        case "install" when args.Length == 2:
            Console.WriteLine("PASS: offline per-user install " + ReleasePackage.Install(args[1]));
            break;
        case "uninstall" when args.Length == 2:
            ReleasePackage.Uninstall(args[1]);
            Console.WriteLine("PASS: per-user uninstall " + args[1]);
            break;
        case "launch-smoke" when args.Length == 2:
            LaunchSmoke(args[1]);
            break;
        case "selftest" when args.Length == 1:
            SelfTest();
            break;
        default: throw new ArgumentException("Invalid arguments; no implicit launch or install");
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine("BLOCKED: " + ex.GetType().Name + ": " + ex.Message);
    Environment.ExitCode = 2;
}

static void LaunchSmoke(string version)
{
    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Windows-only");
    var root = ReleasePackage.Installation(version);
    var installedManifest = ReleasePackage.VerifyInstallation(version);
    var exe = Path.Combine(root, "app", installedManifest.AppHost);
    if (!File.Exists(exe)) throw new FileNotFoundException("Missing installed apphost", exe);
    using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe)
    {
        UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)!
    }) ?? throw new InvalidOperationException("Failed to start WinUI apphost");
    try
    {
        if (process.WaitForExit(4000))
            throw new InvalidOperationException("WinUI process exited during launch: " + process.ExitCode);
        Console.WriteLine("PROCESS_ONLY: native apphost stayed alive 4 seconds; GUI navigation/accessibility NOT RUN");
    }
    finally
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(10000);
        }
    }
}

static void SelfTest()
{
    if (!OperatingSystem.IsWindows())
        throw new PlatformNotSupportedException("Windows x64 fixture uses the operating system's x64 PE");
    var baseDir = Path.Combine(Path.GetTempPath(), "ext15-" + Guid.NewGuid().ToString("N"));
    var src = Path.Combine(baseDir, "publish");
    Directory.CreateDirectory(src);
    var version = "0.0." + Random.Shared.Next(100000000, 999999999);
    var expectedInstall = ReleasePackage.Installation(version);
    var package = Path.Combine(baseDir, "candidate.zip");
    try
    {
        var pe = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        if (!File.Exists(pe)) throw new FileNotFoundException("Cannot build PE test fixture", pe);
        File.Copy(pe, Path.Combine(src, "CircuitWeave.Studio.WinUI.exe"));
        File.WriteAllText(Path.Combine(src, "CircuitWeave.Studio.WinUI.deps.json"),
            """{"libraries":{"Microsoft.WindowsAppSDK/2.6.6-experimental":{"type":"package"},"Microsoft.UI.Reactor/0.1.0-preview.17":{"type":"package"}}}""");
        File.WriteAllText(Path.Combine(src, "CircuitWeave.Studio.WinUI.runtimeconfig.json"), """{"runtimeOptions":{}}""");
        File.WriteAllText(Path.Combine(src, "sample.js"), "/* static local asset */");
        var dll = Path.Combine(Environment.SystemDirectory, "kernel32.dll");
        if (!File.Exists(dll)) throw new FileNotFoundException("Cannot build native DLL test fixture", dll);
        File.Copy(dll, Path.Combine(src, "native.dll"));
        File.Copy(dll, Path.Combine(src, "native-runtime"));
        var repo = FindRepository();
        var first = ReleasePackage.Pack(src, repo, package, version, "11.0.100");
        Assert(ReleasePackage.Verify(first).Files.Any(f => f.Path == "app/sample.js"), "web file inventoried");
        Assert(ReleasePackage.Verify(first).Files.Any(f => f.Path == "app/native.dll"), "native file pinned");
        Assert(ReleasePackage.Verify(first).Files.Any(f => f.Path == "app/native-runtime"), "extensionless native DLL retained");
        Assert(ReleasePackage.Verify(first).OptionalTools == "UnavailableNotBundled", "optional provider unavailable distinct");
        Assert(!ReleasePackage.Verify(first).NetworkUpdatesEnabled, "no updater enabled by packaging");
        Assert(ReleasePackage.Verify(first).RequiresUserLaunch, "launch requires explicit action");
        Assert(File.ReadAllText(package + ".sha256").Contains("  candidate.zip"), "archive sidecar recorded");
        var second = Path.Combine(baseDir, "candidate2.zip");
        ReleasePackage.Pack(src, repo, second, version, "11.0.100");
        Assert(Hash(package) == Hash(second), "same input produces byte-identical ZIP");
        Reject(() => ReleasePackage.Pack(src, repo, package, version, "11.0.100"), "existing archive not overwritten");
        Assert(Hash(package) == Hash(second), "existing archive preserved");
        Reject(() => ReleasePackage.Pack(src, repo, Path.Combine(baseDir, "missing-target.zip"),
            version, "11.0.100", "UIv2"), "explicit UIv2 target refuses legacy-only payload");
        var uiV2Source = Path.Combine(baseDir, "uiv2-publish");
        Directory.CreateDirectory(uiV2Source);
        foreach (var file in Directory.EnumerateFiles(src))
            File.Copy(file, Path.Combine(uiV2Source, Path.GetFileName(file).Replace(
                "CircuitWeave.Studio.WinUI", "CircuitWeave.Studio.UIv2", StringComparison.Ordinal)));
        var uiV2Package = ReleasePackage.Pack(uiV2Source, repo, Path.Combine(baseDir, "uiv2.zip"),
            version, "11.0.100", "UIv2");
        Assert(ReleasePackage.Verify(uiV2Package).AppHost == "CircuitWeave.Studio.UIv2.exe",
            "explicit UIv2 candidate has exact apphost");
        Reject(() => ReleasePackage.Pack(uiV2Source, repo, Path.Combine(baseDir, "legacy-missing.zip"),
            version, "11.0.100"), "legacy default does not silently select UIv2");
        File.WriteAllText(second + ".sha256", new string('0', 64) + "  candidate2.zip\n");
        Reject(() => ReleasePackage.Verify(second), "tampered SHA256 sidecar");

        var oversizedSidecar = Path.Combine(baseDir, "oversized-sidecar.zip");
        File.Copy(package, oversizedSidecar);
        File.WriteAllText(oversizedSidecar + ".sha256", new string('A', 4097));
        Reject(() => ReleasePackage.Verify(oversizedSidecar), "oversized SHA256 sidecar rejected before text parsing");
        Reject(() => ReleasePackage.ReadBounded(new MemoryStream([1, 2, 3, 4, 5]), 4,
            "bounded metadata stream exceeded"), "metadata stream growth is capped while reading");

        var oversizedManifest = Path.Combine(baseDir, "oversized-manifest.zip");
        using (var zip = ZipFile.Open(oversizedManifest, ZipArchiveMode.Create))
        {
            using var entry = zip.CreateEntry("release-manifest.json").Open();
            entry.Write(new byte[16 * 1024 * 1024 + 1]);
        }
        SignSidecar(oversizedManifest);
        Reject(() => ReleasePackage.Verify(oversizedManifest), "oversized release manifest rejected before JSON deserialization");

        var corrupt = Path.Combine(baseDir, "corrupt.zip");
        File.Copy(package, corrupt);
        using (var zip = ZipFile.Open(corrupt, ZipArchiveMode.Update))
        {
            var e = zip.GetEntry("app/sample.js")!;
            e.Delete();
            using var stream = zip.CreateEntry("app/sample.js").Open();
            stream.Write("/* overwritten */"u8);
        }
        SignSidecar(corrupt);
        Reject(() => ReleasePackage.Verify(corrupt), "corrupted asset rejected even with new archive SHA");

        var traverse = Path.Combine(baseDir, "traverse.zip");
        File.Copy(package, traverse);
        using (var zip = ZipFile.Open(traverse, ZipArchiveMode.Update))
        {
            using var entry = zip.CreateEntry("../escape.txt").Open();
            entry.Write("malicious"u8);
        }
        SignSidecar(traverse);
        Reject(() => ReleasePackage.Verify(traverse), "zip-slip entry rejected");

        foreach (var (name, entryPath, attributes) in new[]
        {
            ("duplicate", "app/sample.js", 0),
            ("case-alias", "APP/SAMPLE.JS", 0),
            ("symlink", "app/link", unchecked((int)0xA0000000)),
            ("ads", "app/sample.js:stream", 0),
            ("device", "app/CON.txt", 0),
            ("unexpected", "app/unexpected.txt", 0)
        })
        {
            var hostile = Path.Combine(baseDir, name + ".zip");
            File.Copy(package, hostile);
            using (var zip = ZipFile.Open(hostile, ZipArchiveMode.Update))
            {
                var added = zip.CreateEntry(entryPath);
                added.ExternalAttributes = attributes;
                using var output = added.Open();
                output.Write("hostile"u8);
            }
            SignSidecar(hostile);
            Reject(() => ReleasePackage.Verify(hostile), name + " archive refused");
        }
        var missingAsset = Path.Combine(baseDir, "missing-asset.zip");
        File.Copy(package, missingAsset);
        using (var zip = ZipFile.Open(missingAsset, ZipArchiveMode.Update))
            zip.GetEntry("app/sample.js")!.Delete();
        SignSidecar(missingAsset);
        Reject(() => ReleasePackage.Verify(missingAsset), "missing pinned ZIP asset refused");
        var badVersion = Path.Combine(baseDir, "invalid-version.zip");
        Reject(() => ReleasePackage.Pack(src, repo, badVersion, "../escape", "11.0.100"),
            "path traversal version refused");
        Assert(!File.Exists(badVersion) && !File.Exists(badVersion + ".sha256"), "failed pack publishes no output");

        foreach (var tool in new[] { "yosys.exe", "circt-opt.exe", "slang-server.exe",
                     "firtool.exe", "verible-verilog-format.exe", "renamed-worker.exe" })
        {
            var toolPath = Path.Combine(src, tool);
            File.Copy(pe, toolPath);
            Reject(() => ReleasePackage.Pack(src, repo, Path.Combine(baseDir, tool + ".zip"),
                version, "11.0.100"), $"silent {tool} bundling denied");
            File.Delete(toolPath);
        }

        var extensionlessTool = Path.Combine(src, "renamed-worker");
        File.Copy(pe, extensionlessTool);
        RejectContaining(() => ReleasePackage.Pack(src, repo, Path.Combine(baseDir, "extensionless-tool.zip"),
            version, "11.0.100"), "External EDA executable must not be bundled", "extensionless PE executable denied at pack");
        File.Delete(extensionlessTool);

        foreach (var tool in new[] { "circt-opt.exe", "slang-server.exe", "renamed-worker.exe", "renamed-worker" })
        {
            var forged = Path.Combine(baseDir, "forged-" + tool + ".zip");
            File.Copy(package, forged);
            ForgePinnedExecutable(forged, "app/" + tool, File.ReadAllBytes(pe));
            RejectContaining(() => ReleasePackage.Verify(forged), "EDA executable bundled",
                $"archive verifier rejects self-consistent {tool}");
        }
        Reject(() => ReleasePackage.Pack(src, repo, Path.Combine(baseDir, "wrong-sdk.zip"),
            version, "11.0.999"), "unpinned SDK refused");

        Assert(!Directory.Exists(expectedInstall), "test version not preinstalled");
        var installed = ReleasePackage.Install(package);
        Assert(installed == expectedInstall && File.Exists(Path.Combine(installed,
            "app", "CircuitWeave.Studio.WinUI.exe")), "unpackaged per-user install");
        Reject(() => ReleasePackage.Install(package), "existing install is not overwritten");
        Assert(ReleasePackage.VerifyInstallation(version).AppHost == "CircuitWeave.Studio.WinUI.exe",
            "installed manifest and file pins revalidate");
        var installedAsset = Path.Combine(installed, "app", "sample.js");
        var originalAsset = File.ReadAllBytes(installedAsset);
        File.AppendAllText(installedAsset, "/* user edit */");
        Reject(() => ReleasePackage.Uninstall(version), "uninstall refuses changed installed asset");
        File.WriteAllBytes(installedAsset, originalAsset);
        var unknown = Path.Combine(installed, "user-notes.txt");
        File.WriteAllText(unknown, "preserve");
        var installedManifest = Path.Combine(installed, "release-manifest.json");
        var originalManifest = File.ReadAllBytes(installedManifest);
        var editedManifest = JsonNode.Parse(originalManifest)!.AsObject();
        var userFileBytes = File.ReadAllBytes(unknown);
        editedManifest["files"]!.AsArray().Add(new JsonObject
        {
            ["path"] = "user-notes.txt",
            ["sha256"] = Convert.ToHexString(SHA256.HashData(userFileBytes)),
            ["size"] = userFileBytes.LongLength,
            ["kind"] = "user-data"
        });
        File.WriteAllText(installedManifest, editedManifest.ToJsonString());
        Reject(() => ReleasePackage.Uninstall(version), "uninstall refuses edited manifest claiming user file");
        Assert(File.Exists(unknown), "edited manifest cannot authorize deleting user file");
        File.WriteAllBytes(installedManifest, originalManifest);
        Reject(() => ReleasePackage.Uninstall(version), "uninstall refuses unknown user data");
        Assert(File.Exists(unknown), "uninstall retains unknown user data");
        File.Delete(unknown);
        var unknownDirectory = Path.Combine(installed, "user-notes", "nested");
        Directory.CreateDirectory(unknownDirectory);
        Reject(() => ReleasePackage.Uninstall(version), "uninstall refuses unknown empty/nested directories");
        Assert(Directory.Exists(unknownDirectory), "uninstall retains unknown empty/nested directories");
        Directory.Delete(Path.Combine(installed, "user-notes"), recursive: true);
        ReleasePackage.Uninstall(version);
        Assert(!Directory.Exists(expectedInstall), "uninstall removes only installed payload");
        Console.WriteLine("PASS: EXT15 independent negative/security tests complete; GUI smoke NOT RUN");
    }
    finally
    {
        if (Directory.Exists(expectedInstall))
            Console.Error.WriteLine("BLOCKED: fixture install persists at " + expectedInstall);
        try { Directory.Delete(baseDir, true); } catch (IOException) { }
    }
}

static string FindRepository()
{
    var cursor = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (cursor is not null)
    {
        if (File.Exists(Path.Combine(cursor.FullName, "LICENSE")) &&
            File.Exists(Path.Combine(cursor.FullName, "CircuitWeave.Studio.WinUI.slnx")))
            return cursor.FullName;
        cursor = cursor.Parent;
    }
    throw new DirectoryNotFoundException("Run selftest from repository checkout");
}

static string Hash(string file)
{
    using var stream = File.OpenRead(file);
    return Convert.ToHexString(SHA256.HashData(stream));
}

static void SignSidecar(string file) => File.WriteAllText(file + ".sha256",
    Hash(file) + "  " + Path.GetFileName(file) + "\n");

static void ForgePinnedExecutable(string archive, string path, byte[] payload)
{
    using (var zip = ZipFile.Open(archive, ZipArchiveMode.Update))
    {
        var manifestEntry = zip.GetEntry("release-manifest.json")!;
        JsonObject manifest;
        using (var input = manifestEntry.Open())
            manifest = JsonNode.Parse(input)!.AsObject();
        manifestEntry.Delete();
        var pins = manifest["files"]!.AsArray();
        pins.Add(new JsonObject
        {
            ["path"] = path,
            ["sha256"] = Convert.ToHexString(SHA256.HashData(payload)),
            ["size"] = payload.LongLength,
            ["kind"] = "data-or-resource"
        });
        using (var output = zip.CreateEntry("release-manifest.json").Open())
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(manifest.ToJsonString() + "\n");
            output.Write(bytes);
        }
        using var executable = zip.CreateEntry(path).Open();
        executable.Write(payload);
    }
    SignSidecar(archive);
}

static void Assert(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}

static void Reject(Action action, string name)
{
    try { action(); }
    catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
    {
        Console.WriteLine("PASS: " + name);
        return;
    }
    throw new InvalidOperationException("FAIL: expected rejection " + name);
}

static void RejectContaining(Action action, string expected, string name)
{
    try { action(); }
    catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
    {
        if (!e.Message.Contains(expected, StringComparison.Ordinal))
            throw new InvalidOperationException($"FAIL: {name}; rejected for wrong reason: {e.Message}", e);
        Console.WriteLine("PASS: " + name);
        return;
    }
    throw new InvalidOperationException("FAIL: expected rejection " + name);
}
