using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class VerilatorRuntimeSmoke
{
    public static async Task RunAsync()
    {
        int assertions = 0;
        void Check(bool value, string name)
        {
            assertions++;
            if (!value) throw new Exception("FAIL: " + name);
            Console.WriteLine("PASS: " + name);
        }

        string root = Path.Combine(Path.GetTempPath(), "cw-verilator-runtime-" + Guid.NewGuid().ToString("N"));
        string bin = Path.Combine(root, "bin");
        string lib = Path.Combine(root, "lib");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(lib);
        try
        {
            string nativeExe = Environment.ProcessPath ?? throw new InvalidOperationException("Smoke apphost required.");
            string nativeDll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll");
            string verilatorExe = Path.Combine(bin, "verilator_bin.exe");
            string yosysExe = Path.Combine(bin, "yosys.exe");
            string gtkExe = Path.Combine(bin, "gtkwave.exe");
            File.Copy(nativeExe, verilatorExe);
            File.Copy(nativeExe, yosysExe);
            File.Copy(nativeExe, gtkExe);
            await File.AppendAllTextAsync(yosysExe, "distinct suite host pin");
            File.Copy(nativeDll, Path.Combine(bin, "fixture-bin.dll"));
            File.Copy(nativeDll, Path.Combine(bin, "fixture-gtk.dll"));
            string[] yosysLibraries = ["libgcc_s_seh-1.dll", "libwinpthread-1.dll", "libstdc++-6.dll", "libffi-8.dll",
                "libreadline8.dll", "libtermcap-0.dll", "tcl86.dll", "zlib1.dll"];
            foreach (string name in yosysLibraries) File.Copy(nativeDll, Path.Combine(lib, name));
            File.Copy(nativeDll, Path.Combine(lib, "fixture-lib.dll"));

            VerilatorRuntimeSnapshot snapshot = await VerilatorRuntimeSnapshot.CaptureAsync(verilatorExe);
            Check(snapshot.FileSha256.Count == 1 + Directory.GetFiles(bin, "*.dll").Length + Directory.GetFiles(lib, "*.dll").Length &&
                  snapshot.FileSha256.ContainsKey("bin/verilator_bin.exe") &&
                  snapshot.FileSha256.ContainsKey("lib/fixture-lib.dll"),
                "Verilator snapshot binds the exact executable and all direct suite-bin/lib DLLs");
            string version = VerilatorVersionProbe.CandidateVersion;
            string reportPath = Path.Combine(root, "installation-report.json");
            string suiteHash = new('A', 64);
            string yosysHash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(yosysExe)));
            var report = new
            {
                schema = "circuitweave.install-report/v1",
                entries = new Dictionary<string, object>
                {
                    ["oss-cad-suite"] = new { kind = "binary-archive", status = "extracted", version = "fixture-release",
                        packageId = "oss-cad-suite", path = root, executable = yosysExe, sha256 = suiteHash, executableSha256 = yosysHash },
                    ["verilator"] = new { kind = "binary-archive", status = "extracted", version = "fixture-release",
                        packageId = "oss-cad-suite", path = root, executable = verilatorExe, sha256 = suiteHash,
                        executableSha256 = snapshot.FileSha256["bin/verilator_bin.exe"] }
                }
            };
            await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(report));
            YosysWindowsInstallation yosysSnapshot = await YosysWindowsInstallation.CaptureAsync(yosysExe, lib);
            GtkWaveRuntimeSnapshot gtkSnapshot = await GtkWaveRuntimeSnapshot.CaptureAsync(gtkExe, lib);
            string profilePath = Path.Combine(root, "external-tools.local.json");
            string profileJson = JsonSerializer.Serialize(new
            {
                schema = ExternalToolProfileReader.Schema,
                installationReport = reportPath,
                tools = new[]
                {
                    new { id = "oss-cad-suite", version = "fixture-release", executable = yosysExe, sha256 = yosysHash },
                    new { id = "gtkwave", version = "fixture-release", executable = gtkExe,
                        sha256 = gtkSnapshot.FileSha256["bin/gtkwave.exe"] },
                    new { id = "verilator", version = "fixture-release", executable = verilatorExe,
                        sha256 = snapshot.FileSha256["bin/verilator_bin.exe"] }
                },
                yosysRuntime = new { libraryDirectory = lib, expectedVersion = "0.70+368",
                    identitySha256 = yosysSnapshot.IdentitySha256, fileSha256 = yosysSnapshot.FileSha256 },
                gtkWaveRuntime = new { libraryDirectory = lib,
                    identitySha256 = gtkSnapshot.IdentitySha256, fileSha256 = gtkSnapshot.FileSha256 },
                verilatorRuntime = new { binDirectory = bin, libraryDirectory = lib, expectedVersion = version,
                    identitySha256 = snapshot.IdentitySha256, fileSha256 = snapshot.FileSha256 },
                executionLimits = ExternalToolExecutionLimitDefaults.CreateJsonShape()
            });
            await File.WriteAllTextAsync(profilePath, profileJson);
            ExternalToolProfile profile = await ExternalToolProfileReader.ReadAsync(profilePath);
            Check(profile.VerilatorRuntime?.FileSha256.Count == snapshot.FileSha256.Count &&
                  profile.VerilatorRuntime.ExpectedVersion == version,
                "Verilator profile validates its distinct executable, suite layout, direct DLL pins and expected CLI version");
            JsonObject nonCanonical = JsonNode.Parse(profileJson)!.AsObject();
            JsonObject filePins = nonCanonical["verilatorRuntime"]!["fileSha256"]!.AsObject();
            JsonNode? executablePin = filePins["bin/verilator_bin.exe"]!.DeepClone();
            filePins.Remove("bin/verilator_bin.exe");
            filePins["BIN/verilator_bin.exe"] = executablePin;
            string nonCanonicalPath = Path.Combine(root, "noncanonical-profile.json");
            await File.WriteAllTextAsync(nonCanonicalPath, nonCanonical.ToJsonString());
            bool nonCanonicalRejected = false;
            try { _ = await ExternalToolProfileReader.ReadAsync(nonCanonicalPath); }
            catch (InvalidDataException) { nonCanonicalRejected = true; }
            Check(nonCanonicalRejected,
                "Verilator profile rejects noncanonical staging prefixes before runtime capture");
            ExternalToolStartupSettings startup = await ExternalToolStartupSettingsLoader.LoadAsync(root, profilePath);
            Check(!startup.NeedsSetup && startup.Problem is null,
                "startup accepts matching Verilator package and DLL pins without launching the executable: " + startup.Problem);

            FixedOutputToolRunner noConsentRunner = new("Verilator " + version + "\n");
            ExternalToolHostSession host = ExternalToolHostSession.Create(profile, root, noConsentRunner);
            VerilatorVersionProbe probe = new(host);
            VerilatorVersionProbeReceipt denied = await probe.RunAsync(userApproved: false);
            Check(denied.Status == ToolRunStatus.Blocked && noConsentRunner.Count == 0 &&
                  host.Registry.TryGet("verilator", out ApprovedToolProvider? provider) &&
                  provider.Actions.Count == 1 && provider.Actions["version"].ExactArguments.SequenceEqual(["--version"]),
                "Verilator registers only fixed --version and makes no call without explicit approval");
            VerilatorVersionProbeReceipt observed = await probe.RunAsync(userApproved: true);
            Check(observed.Status == ToolRunStatus.CompletedUnqualified && observed.MatchesExpected &&
                  noConsentRunner.Count == 1 && noConsentRunner.LastArguments.SequenceEqual(["--version"]),
                "approved Verilator probe uses shared bridge and exact version output; no source action exists");

            ExternalToolHostSession wrongHost = ExternalToolHostSession.Create(profile, root,
                new FixedOutputToolRunner("Verilator 5.999\n"));
            VerilatorVersionProbeReceipt wrong = await new VerilatorVersionProbe(wrongHost).RunAsync(userApproved: true);
            Check(wrong.Status == ToolRunStatus.Blocked && !wrong.MatchesExpected,
                "Verilator version probe rejects a wrong CLI version");
            using (CancellationTokenSource cancelledProbe = new())
            {
                cancelledProbe.Cancel();
                VerilatorVersionProbeReceipt cancelled = await new VerilatorVersionProbe(ExternalToolHostSession.Create(
                    profile, root, new FixedOutputToolRunner("Verilator " + version + "\n")))
                    .RunAsync(userApproved: true, cancelledProbe.Token);
                Check(cancelled.Status == ToolRunStatus.Cancelled,
                    "Verilator version probe propagates cancellation before execution");
            }
            ExternalToolProfile shortLimitProfile = profile with
            {
                ExecutionLimits = new Dictionary<string, ApprovedToolExecutionLimits>(StringComparer.Ordinal)
                {
                    ["verilator"] = new(1, 65_536, 1_024, 1_048_576)
                }
            };
            VerilatorVersionProbeReceipt timedOut = await new VerilatorVersionProbe(ExternalToolHostSession.Create(
                shortLimitProfile, root, new DelayedToolRunner(TimeSpan.FromMilliseconds(100), "Verilator " + version + "\n")))
                .RunAsync(userApproved: true);
            Check(timedOut.Status == ToolRunStatus.TimedOut,
                "Verilator version probe observes the tighter machine-local timeout cap");

            using (ApprovedCapabilityPanelSession panel = ApprovedCapabilityPanelSession.CreateFromHostSession(host,
                [new ExternalCapabilityBinding(new StudioExternalCapability("verilator", "verilator-version",
                    "fixture-release", "windows", [], []), "version")]))
            {
                long revision = panel.SwitchWorkspace(new ExternalWorkspaceBinding("verilator-fixture", root,
                    new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal)));
                Check((await panel.InspectAsync()).Single().Availability == ExternalToolAvailability.Available,
                    "Verilator panel readiness rechecks runtime bytes without process launch");
                Check((await panel.RunApprovedAsync("verilator-version", revision)).Status == ToolRunStatus.Blocked,
                    "Verilator panel refuses Run before its one-use approval gesture");
                Check(panel.ApproveOnce("verilator-version", revision) &&
                      (await panel.RunApprovedAsync("verilator-version", revision)).Status == ToolRunStatus.CompletedUnqualified,
                    "Verilator panel routes the approved action through its fixed version probe");
            }

            string mutationPath = Path.Combine(lib, "libtermcap-0.dll");
            ExternalToolHostSession mutationHost = ExternalToolHostSession.Create(profile, root,
                new MutatingFixedOutputToolRunner("Verilator " + version + "\n", mutationPath));
            VerilatorVersionProbeReceipt mutated = await new VerilatorVersionProbe(mutationHost).RunAsync(userApproved: true);
            Check(mutated.Status == ToolRunStatus.Blocked &&
                  mutated.Diagnostic.Contains("changed during version inspection", StringComparison.Ordinal),
                "Verilator probe blocks DLL mutation across the approved action");
            File.Copy(nativeDll, mutationPath, overwrite: true);

            JsonObject stale = JsonNode.Parse(profileJson)!.AsObject();
            stale["verilatorRuntime"]!["fileSha256"]!["lib/stale.dll"] = new string('B', 64);
            string stalePath = Path.Combine(root, "stale-profile.json");
            await File.WriteAllTextAsync(stalePath, stale.ToJsonString());
            ExternalToolStartupSettings staleStartup = await ExternalToolStartupSettingsLoader.LoadAsync(root, stalePath);
            Check(staleStartup.NeedsSetup && staleStartup.Problem is not null,
                "startup rejects a Verilator runtime map that omits or misidentifies direct DLLs");
            Console.WriteLine($"Verilator fixed-version integration smoke: PASS ({assertions} assertions) · no EDA executable launched · compile/simulation remain Blocked.");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
