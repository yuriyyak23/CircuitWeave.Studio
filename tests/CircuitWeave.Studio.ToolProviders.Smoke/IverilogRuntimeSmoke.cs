using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class IverilogRuntimeSmoke
{
    public static async Task<int> RunAsync()
    {
        int checks = 0;
        void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new Exception("FAIL Icarus: " + message);
            Console.WriteLine("PASS Icarus: " + message);
        }

        string root = Path.Combine(Path.GetTempPath(), "cw-iverilog-" + Guid.NewGuid().ToString("N"));
        string suite = Path.Combine(root, "suite");
        string bin = Path.Combine(suite, "bin");
        string lib = Path.Combine(suite, "lib");
        string ivl = Path.Combine(lib, "ivl");
        string include = Path.Combine(ivl, "include");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(include);
        string appHost = Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke host required.");
        string nativeDll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll");
        string iverilogExe = Path.Combine(bin, "iverilog.exe");
        File.Copy(appHost, iverilogExe);
        foreach (string helper in new[] { "ivl.exe", "ivlpp.exe", "vhdlpp.exe" })
            File.Copy(appHost, Path.Combine(ivl, helper));
        await File.WriteAllTextAsync(Path.Combine(ivl, "vvp.conf"), "target=vvp\n");
        await File.WriteAllTextAsync(Path.Combine(ivl, "vvp-s.conf"), "target=vvp\n");
        await File.WriteAllTextAsync(Path.Combine(include, "constants.vams"), "// inert fixture\n");
        File.Copy(nativeDll, Path.Combine(ivl, "vvp.tgt"));
        File.Copy(nativeDll, Path.Combine(ivl, "system.vpi"));
        foreach (string name in new[] { "libgcc_s_seh-1.dll", "libstdc++-6.dll", "libwinpthread-1.dll" })
            File.Copy(nativeDll, Path.Combine(lib, name));

        try
        {
            IverilogRuntimeSnapshot snapshot = await IverilogRuntimeSnapshot.CaptureAsync(iverilogExe);
            Check(snapshot.FileSha256.ContainsKey("bin/iverilog.exe") &&
                  snapshot.FileSha256.ContainsKey("lib/ivl/vvp.conf") &&
                  snapshot.FileSha256.ContainsKey("lib/ivl/include/constants.vams") &&
                  snapshot.FileSha256.ContainsKey("lib/libwinpthread-1.dll") &&
                  snapshot.IdentitySha256 == IverilogRuntimeSnapshot.ComputeIdentity(snapshot.FileSha256),
                "snapshot includes executable, support/config/data tree and all three GNU runtime DLLs");

            string yosysExe = Path.Combine(bin, "yosys.exe");
            File.Copy(appHost, yosysExe);
            string digest(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
            string report = Path.Combine(root, "installation-report.json");
            await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new
            {
                schema = "circuitweave.install-report/v1",
                entries = new Dictionary<string, object>
                {
                    ["iverilog"] = new { kind = "binary-archive", status = "extracted", version = "fixture-release", executable = iverilogExe },
                    ["oss-cad-suite"] = new { kind = "binary-archive", status = "extracted", version = "fixture-release", executable = yosysExe }
                }
            }));
            var profileJson = JsonSerializer.Serialize(new
            {
                schema = ExternalToolProfileReader.Schema,
                installationReport = report,
                tools = new[]
                {
                    new { id = "oss-cad-suite", version = "fixture-release", executable = yosysExe, sha256 = digest(yosysExe) },
                    new { id = "iverilog", version = "fixture-release", executable = iverilogExe, sha256 = snapshot.FileSha256["bin/iverilog.exe"] }
                },
                iverilogRuntime = new { suiteRoot = suite, expectedVersion = IverilogVersionProbe.CandidateVersion,
                    identitySha256 = snapshot.IdentitySha256, fileSha256 = snapshot.FileSha256 },
                executionLimits = ExternalToolExecutionLimitDefaults.CreateJsonShape()
            });
            string profilePath = Path.Combine(root, "external-tools.json");
            await File.WriteAllTextAsync(profilePath, profileJson);
            ExternalToolProfile profile = await ExternalToolProfileReader.ReadAsync(profilePath);
            Check(profile.IverilogRuntime?.FileSha256.Count == snapshot.FileSha256.Count &&
                  profile.IverilogRuntime.ExpectedVersion == IverilogVersionProbe.CandidateVersion &&
                  profile.Tools.Single(x => x.Id == "iverilog").Version == "fixture-release",
                "strict profile keeps package release, candidate CLI label and support-tree identity distinct");

            var noConsentRunner = new FixedOutputToolRunner(IverilogVersionProbe.CandidateVersion + "\n");
            ExternalToolHostSession host = ExternalToolHostSession.Create(profile, root, noConsentRunner);
            IverilogVersionProbe probe = new(host);
            IverilogVersionProbeReceipt noConsent = await probe.RunAsync(userApproved: false);
            Check(noConsent.Status == ToolRunStatus.Blocked && noConsentRunner.Count == 0 &&
                  host.Registry.TryGet("iverilog", out ApprovedToolProvider? provider) &&
                  provider!.Actions.Count == 2 && provider.Actions["version"].ExactArguments.SequenceEqual(["-V"]) &&
                  provider.Actions[IverilogSyntaxCheck.CompileAction.Id].ExactArguments
                      .SequenceEqual(["-g2012", "-tnull", "input.sv"]),
                "no consent means no process and registry contains only fixed version and compile-only actions");
            if (OperatingSystem.IsWindows())
            {
                var appContainerRunner = new WindowsIverilogVersionAppContainerRunner(
                    iverilogExe, profile.IverilogRuntime!);
                var arbitraryArguments = new ToolLaunchSpec(iverilogExe, root,
                    ["-o", "escape.vvp", "input.sv"], new Dictionary<string, string>(),
                    4096, snapshot.FileSha256["bin/iverilog.exe"], 1024);
                bool rejectedArguments = false;
                try { await appContainerRunner.RunAsync(arbitraryArguments, CancellationToken.None); }
                catch (InvalidDataException) { rejectedArguments = true; }
                Check(rejectedArguments,
                    "AppContainer runner rejects arbitrary Icarus argv before package copy or process creation");
            }
            IverilogVersionProbeReceipt positive = await probe.RunAsync(userApproved: true);
            Check(positive.Status == ToolRunStatus.CompletedUnqualified && positive.MatchesExpected &&
                  noConsentRunner.Count == 1 && noConsentRunner.LastArguments.SequenceEqual(["-V"]) &&
                  positive.Diagnostic.Contains("does not qualify compilation or simulation", StringComparison.Ordinal),
                "one-use approved version observation checks exact output and stays unqualified");

            var wrongRunner = new FixedOutputToolRunner("Icarus Verilog version 14.0-compatible\n");
            IverilogVersionProbeReceipt wrong = await new IverilogVersionProbe(
                ExternalToolHostSession.Create(profile, root, wrongRunner)).RunAsync(userApproved: true);
            Check(wrong.Status == ToolRunStatus.Blocked && !wrong.MatchesExpected,
                "compatible-looking but non-exact version output is blocked");

            string configFile = Path.Combine(ivl, "vvp.conf");
            var mutateRunner = new MutatingFixedOutputToolRunner(IverilogVersionProbe.CandidateVersion + "\n", configFile);
            IverilogVersionProbeReceipt mutation = await new IverilogVersionProbe(
                ExternalToolHostSession.Create(profile, root, mutateRunner)).RunAsync(userApproved: true);
            Check(mutation.Status == ToolRunStatus.Blocked &&
                  mutation.Diagnostic.Contains("changed during version inspection", StringComparison.Ordinal),
                "support-tree mutation during the approved action invalidates the receipt");
            await File.WriteAllTextAsync(configFile, "target=vvp\n");

            string extra = Path.Combine(ivl, "unexpected.conf");
            await File.WriteAllTextAsync(extra, "unexpected");
            IverilogRuntimeSnapshot withExtra = await IverilogRuntimeSnapshot.CaptureAsync(iverilogExe);
            bool snapshotChanged = withExtra.IdentitySha256 != snapshot.IdentitySha256 &&
                withExtra.FileSha256.ContainsKey("lib/ivl/unexpected.conf");
            Check(snapshotChanged, "support-tree additions change the pinned identity and become stale");
            File.Delete(extra);

            string symlink = Path.Combine(ivl, "alias.conf");
            bool symlinkAvailable = false;
            try { File.CreateSymbolicLink(symlink, configFile); symlinkAvailable = true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
            if (symlinkAvailable)
            {
                bool refused = false;
                try { await IverilogRuntimeSnapshot.CaptureAsync(iverilogExe); }
                catch (IOException) { refused = true; }
                Check(refused, "reparse alias inside support tree is refused");
                File.Delete(symlink);
            }
            else Console.WriteLine("SKIP Icarus snapshot symlink negative (host privilege unavailable)");

            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                bool cancelled = false;
                try { await IverilogRuntimeSnapshot.CaptureAsync(iverilogExe, cancellation.Token); }
                catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled, "snapshot honors cancellation");
            }

            var shortLimits = new Dictionary<string, ApprovedToolExecutionLimits>(
                ExternalToolExecutionLimitDefaults.Create(), StringComparer.Ordinal)
            { ["iverilog"] = new(1, 131_072, 1_024, 1_048_576) };
            var timeoutRunner = new DelayedToolRunner(TimeSpan.FromMilliseconds(50));
            IverilogVersionProbeReceipt timedOut = await new IverilogVersionProbe(
                ExternalToolHostSession.Create(profile with { ExecutionLimits = shortLimits }, root, timeoutRunner))
                .RunAsync(userApproved: true);
            Check(timedOut.Status == ToolRunStatus.TimedOut,
                "version action enforces tighter profile timeout");

            var capability = new StudioExternalCapability("iverilog", "iverilog-version", "fixture-release", "windows", [], []);
            var panelRunner = new FixedOutputToolRunner(IverilogVersionProbe.CandidateVersion + "\n");
            ExternalToolHostSession panelHost = ExternalToolHostSession.Create(profile, root, panelRunner);
            using var panel = ApprovedCapabilityPanelSession.CreateFromHostSession(panelHost,
                [new ExternalCapabilityBinding(capability, "version")]);
            long revision = panel.SwitchWorkspace(new ExternalWorkspaceBinding("iverilog-fixture", root,
                new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal)));
            IReadOnlyList<ExternalToolView> readiness = await panel.InspectAsync();
            Check(readiness.Single().Availability == ExternalToolAvailability.Available && panelRunner.Count == 0,
                "catalog inspection passively hashes the support tree and does not execute Icarus");
            Check((await panel.RunApprovedAsync("iverilog-version", revision)).Status == ToolRunStatus.Blocked && panelRunner.Count == 0 &&
                  panel.ApproveOnce("iverilog-version", revision),
                "catalog requires separate one-use approval before fixed version action");
            Check((await panel.RunApprovedAsync("iverilog-version", revision)).Status == ToolRunStatus.CompletedUnqualified && panelRunner.Count == 1,
                "catalog routes the approved action through the shared host bridge");
            Check((await panel.RunApprovedAsync("iverilog-version", revision)).Status == ToolRunStatus.Blocked &&
                  panelRunner.Count == 1,
                "catalog consumes Icarus one-use approval and blocks replay");

            readiness = await panel.InspectAsync();
            Check(readiness.Single().Availability == ExternalToolAvailability.Available &&
                  panel.ApproveOnce("iverilog-version", panel.Revision),
                "fresh Icarus inspection is required for a second action");
            long staleRevision = panel.Revision;
            panel.SwitchWorkspace(new ExternalWorkspaceBinding("iverilog-fixture-next", root,
                new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal)));
            Check((await panel.RunApprovedAsync("iverilog-version", staleRevision)).Status == ToolRunStatus.Blocked &&
                  panelRunner.Count == 1 && !panel.ApproveOnce("iverilog-version", staleRevision),
                "workspace switch invalidates pending Icarus approval before process creation");

            readiness = await panel.InspectAsync();
            Check(readiness.Single().Availability == ExternalToolAvailability.Available &&
                  panel.ApproveOnce("iverilog-version", panel.Revision),
                "Icarus approval can be reissued only after inspecting the new workspace revision");
            panel.Revoke("iverilog-version");
            Check((await panel.RunApprovedAsync("iverilog-version", panel.Revision)).Status == ToolRunStatus.Blocked &&
                  panelRunner.Count == 1,
                "explicit Icarus revoke clears pending approval without launching");

            string brokenPath = Path.Combine(root, "broken-profile.json");
            string brokenJson = profileJson.Replace(snapshot.IdentitySha256, new string('0', 64), StringComparison.Ordinal);
            await File.WriteAllTextAsync(brokenPath, brokenJson);
            bool invalidIdentity = false;
            try { await ExternalToolProfileReader.ReadAsync(brokenPath); }
            catch (InvalidDataException) { invalidIdentity = true; }
            Check(invalidIdentity, "profile parser rejects a support-tree aggregate identity mismatch");

            string missingRuntimePath = Path.Combine(root, "missing-runtime-profile.json");
            string missingRuntimeJson = JsonSerializer.Serialize(new
            {
                schema = ExternalToolProfileReader.Schema, installationReport = report,
                tools = profile.Tools.Select(x => new { id = x.Id, version = x.Version,
                    executable = x.ExecutablePath, sha256 = x.ExecutableSha256 }).ToArray()
            });
            await File.WriteAllTextAsync(missingRuntimePath, missingRuntimeJson);
            ExternalToolProfile missingRuntime = await ExternalToolProfileReader.ReadAsync(missingRuntimePath);
            var incompleteHost = ExternalToolHostSession.Create(missingRuntime, root, new FixedOutputToolRunner("unused"));
            IverilogVersionProbeReceipt missingMap = await new IverilogVersionProbe(incompleteHost).RunAsync(userApproved: true);
            Check(missingMap.Status == ToolRunStatus.Blocked && !incompleteHost.Registry.TryGet("iverilog", out _) &&
                  incompleteHost.IverilogConfigurationProblem is not null,
                "missing package support-tree map fails closed without registry capability");

            var staleStartupJson = JsonSerializer.Serialize(new
            {
                schema = ExternalToolProfileReader.Schema, installationReport = report,
                tools = profile.Tools.Select(x => new { id = x.Id, version = x.Version,
                    executable = x.ExecutablePath, sha256 = x.ExecutableSha256 }).ToArray(),
                iverilogRuntime = new { suiteRoot = suite, expectedVersion = IverilogVersionProbe.CandidateVersion,
                    identitySha256 = snapshot.IdentitySha256, fileSha256 = snapshot.FileSha256 },
                executionLimits = ExternalToolExecutionLimitDefaults.CreateJsonShape()
            });
            string startupProfilePath = Path.Combine(root, "startup-profile.json");
            await File.WriteAllTextAsync(startupProfilePath, staleStartupJson);
            await File.AppendAllTextAsync(configFile, "changed\n");
            ExternalToolStartupSettings staleStartup = await ExternalToolStartupSettingsLoader.LoadAsync(root, startupProfilePath);
            Check(staleStartup.NeedsSetup && staleStartup.Problem?.Contains("Icarus package support-tree identity stale", StringComparison.Ordinal) == true,
                "startup detects changed Icarus config/support bytes");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return checks;
    }
}
