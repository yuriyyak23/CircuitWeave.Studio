using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.EvidenceExplorer.External;
using CircuitWeave.Studio.Export.GraphLayouts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.WinUI.Components;
using Microsoft.UI.Xaml.Automation.Peers;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>
/// Deterministic WinUI-local projection tests, runnable via --ux11-self-test before native UI startup.
/// Graphviz wrapper coverage uses an isolated pinned apphost fixture and fake runner; no external EDA process starts.
/// Windows GUI/Narrator/DPI require separate real-host QA.
/// </summary>
internal static class ToolCenterSmoke
{
    internal static int Run(TextWriter output)
    {
        int failures = 0;
        void Check(bool condition, string description)
        {
            output.WriteLine((condition ? "PASS " : "FAIL ") + description);
            if (!condition) failures++;
        }
        WaveformPreviewOriginDisclosure sampleOrigin = WaveformPreviewOriginProjection.Describe(null, isDemonstrationSample: true);
        WaveformPreviewOriginDisclosure localWaveOrigin = WaveformPreviewOriginProjection.Describe(null, isDemonstrationSample: false);
        WaveformPreviewOriginDisclosure publishedWaveOrigin = WaveformPreviewOriginProjection.Describe(
            new StudioWaveformArtifactSelection(@"C:\published\studio.project.json", "project-demo",
                new StudioArtifactReference("trace-vcd", StudioArtifactKind.VcdWaveform, "traces/demo.vcd"),
                @"C:\published\traces\demo.vcd", new string('A', 64), 1024),
            isDemonstrationSample: false);
        Check(sampleOrigin.Label.Contains("demonstration sample", StringComparison.OrdinalIgnoreCase) &&
              sampleOrigin.Detail.Contains("not a simulation result", StringComparison.Ordinal) &&
              sampleOrigin.Detail.Contains("RTL verification NotRun", StringComparison.Ordinal) &&
              !localWaveOrigin.Label.Contains("sample", StringComparison.OrdinalIgnoreCase) &&
              localWaveOrigin.Detail.Contains("producer origin", StringComparison.Ordinal) &&
              localWaveOrigin.Detail.Contains("NotRun", StringComparison.Ordinal) &&
              publishedWaveOrigin.Label.Contains("Published workspace artifact", StringComparison.Ordinal) &&
              publishedWaveOrigin.Detail.Contains("project-demo", StringComparison.Ordinal) &&
              publishedWaveOrigin.Detail.Contains("trace-vcd", StringComparison.Ordinal) &&
              publishedWaveOrigin.Detail.Contains("RTL verification NotRun", StringComparison.Ordinal),
            "waveform preview discloses published, operator-selected and demonstration origins without implying RTL verification");
        Check(ToolCenterProjection.MayOpenFromWorkspace(12, 12, true, false, true, false),
            "explicit IP Providers route accepts the current validated workspace revision");
        Check(!ToolCenterProjection.MayOpenFromWorkspace(11, 12, true, false, true, false) &&
              !ToolCenterProjection.MayOpenFromWorkspace(12, 12, false, false, true, false) &&
              !ToolCenterProjection.MayOpenFromWorkspace(12, 12, true, true, true, false) &&
              !ToolCenterProjection.MayOpenFromWorkspace(12, 12, true, false, false, false) &&
              !ToolCenterProjection.MayOpenFromWorkspace(12, 12, true, false, true, true),
            "IP Providers route rejects stale revision/epoch/warning, absent workspace and active load");
        Check(ToolCenterProjection.HostInspectBlockReason(false, false, true, false, false, null, true, true)
                  ?.Contains("Select", StringComparison.Ordinal) == true &&
              ToolCenterProjection.HostInspectBlockReason(true, false, true, false, false, null, true, true)
                  ?.Contains("no passive host inspection", StringComparison.Ordinal) == true &&
              ToolCenterProjection.HostInspectBlockReason(true, true, true, false, false, null, true, true) is null &&
              ToolCenterProjection.HostInspectBlockReason(true, true, false, false, false, null, true, true)
                  ?.Contains("current workspace", StringComparison.Ordinal) == true &&
              ToolCenterProjection.HostInspectBlockReason(true, true, true, true, false, null, true, true)
                  ?.Contains("already running", StringComparison.Ordinal) == true &&
              ToolCenterProjection.HostInspectBlockReason(true, true, true, false, true, null, true, true)
                  ?.Contains("file inspection", StringComparison.Ordinal) == true &&
              ToolCenterProjection.HostInspectBlockReason(true, true, true, false, false, "STALE", true, true)
                  ?.Contains("profile problem", StringComparison.Ordinal) == true &&
              ToolCenterProjection.HostInspectBlockReason(true, true, true, false, false, null, false, false)
                  ?.Contains("local tool settings", StringComparison.Ordinal) == true &&
              ToolCenterProjection.HostInspectBlockReason(true, true, true, false, false, null, true, false)
                  ?.Contains("pinned profile", StringComparison.Ordinal) == true,
            "passive host inspection reports disabled reasons for selection/capability/workspace/busy/profile and enables eligible pins");
        ExternalToolStartupSettings firstRunSettings = new ExternalToolStartupSettings("", "", null,
            Array.Empty<InstalledToolDeclaration>(), null, true, "", Array.Empty<DownloadedExternalArtifact>(), null);
        string firstRunGuidance = ToolCenterProjection.SetupGuidance(firstRunSettings);
        Check(firstRunGuidance.Contains("No executable pins", StringComparison.Ordinal) &&
              firstRunGuidance.Contains("Installation reports", StringComparison.Ordinal) &&
              firstRunGuidance.Contains("download reports", StringComparison.Ordinal) &&
              firstRunGuidance.Contains("permission to run", StringComparison.Ordinal),
            "first-run guidance distinguishes executable pins, installation declarations, download metadata and permission");
        Check(ToolCenterProjection.SetupGuidance(null).Contains("nothing runs automatically", StringComparison.Ordinal) &&
              ToolCenterProjection.SetupGuidance(firstRunSettings with { Problem = "STALE profile" })
                  .Contains("Setup is blocked", StringComparison.Ordinal),
            "missing and stale first-run setup states provide safe next steps");
        ExternalToolStartupRoute setupRoute = ExternalToolStartupRoute.ForSettings(firstRunSettings,
            Path.Combine(Path.GetTempPath(), "published-app"));
        ExternalToolStartupRoute failureRoute = ExternalToolStartupRoute.ForFailure(
            new UnauthorizedAccessException("private profile path"));
        Check(setupRoute.Panel == "inventory" &&
              setupRoute.Guidance.Contains("download-report.json", StringComparison.OrdinalIgnoreCase) &&
              setupRoute.Guidance.Contains("will not run", StringComparison.OrdinalIgnoreCase) &&
              failureRoute.Panel == "inventory" &&
              failureRoute.Guidance.Contains("Access denied", StringComparison.Ordinal) &&
              !failureRoute.Guidance.Contains("private profile path", StringComparison.Ordinal),
            "first-run and unreadable-profile startup route into the in-app inventory with path-safe passive guidance");
        Check(ExternalToolStartupRoute.ShouldKeepInventoryOpen(setupRoute.Guidance, false, "Architecture") &&
              !ExternalToolStartupRoute.ShouldKeepInventoryOpen(setupRoute.Guidance, false, "inventory") &&
              !ExternalToolStartupRoute.ShouldKeepInventoryOpen(setupRoute.Guidance, true, "Architecture") &&
              !ExternalToolStartupRoute.ShouldKeepInventoryOpen(null, false, "Architecture"),
            "first-run inventory stays open across workspace restoration until the user dismisses guidance");
        string accessDenied = ExternalToolSetupDiagnostics.DescribeProfileFailure(
            new UnauthorizedAccessException(@"C:\private\external-tools.local.json"));
        Check(accessDenied.Contains("Access denied", StringComparison.Ordinal) &&
              accessDenied.Contains("permissions", StringComparison.OrdinalIgnoreCase) &&
              !accessDenied.Contains(@"C:\private", StringComparison.OrdinalIgnoreCase),
            "permission-denied setup message is actionable without echoing the absolute path");
        string deniedDownload = ExternalToolSetupDiagnostics.DescribeDownloadReportFailure(
            new UnauthorizedAccessException(@"C:\private\download-report.json"));
        Check(deniedDownload.Contains("optional download metadata report", StringComparison.Ordinal) &&
              !deniedDownload.Contains(@"C:\private", StringComparison.OrdinalIgnoreCase),
            "download metadata permission failure stays separate from installation state and omits absolute paths");
        string formalFixture = Path.Combine(Path.GetTempPath(), "cw-ux11-formal-cancel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(formalFixture);
        try
        {
            File.WriteAllText(Path.Combine(formalFixture, "status"), "PASS\n");
            string formalRun = Path.Combine(formalFixture, "engine", "run");
            Directory.CreateDirectory(formalRun);
            File.WriteAllText(Path.Combine(formalRun, "status"), "PASS\n");
            File.WriteAllText(Path.Combine(formalRun, "logfile.txt"), "DONE (PASS)\n");
            NativeFormalFileCapture captured = NativeFormalFileCapture.LoadAsync(
                formalFixture, ["status"]).GetAwaiter().GetResult();
            FormalReportInspection report = captured.InspectWithoutScope("sby");
            FormalReportFileSelection currentSelection = new FormalReportFileSelection("status", captured, report,
                "Existing capture", Changed: false);
            FormalReportFileSelection cancelledSelection = FormalReportFileSelection.ApplyPickerResult(
                currentSelection, formalFixture, Array.Empty<string>());
            Check(!cancelledSelection.Changed && cancelledSelection.Paths == currentSelection.Paths &&
                  ReferenceEquals(cancelledSelection.Capture, captured) &&
                  ReferenceEquals(cancelledSelection.Report, report) &&
                  cancelledSelection.Message.Contains("cancelled", StringComparison.OrdinalIgnoreCase),
                "formal file picker cancellation reports cancellation and preserves selected files and captured report");
            FormalReportFileSelection selectedFiles = FormalReportFileSelection.ApplyPickerResult(
                currentSelection, formalFixture,
                new[] { Path.Combine(formalRun, "status"), Path.Combine(formalRun, "logfile.txt") });
            Check(selectedFiles.Changed && selectedFiles.Paths == "engine/run/status;engine/run/logfile.txt" &&
                  selectedFiles.Capture is null && selectedFiles.Report is null &&
                  selectedFiles.Message.Contains("Selected 2 report files", StringComparison.Ordinal) &&
                  selectedFiles.Message.Contains("no tool has run", StringComparison.Ordinal),
                "formal file picker maps successful in-root choices to relative paths and clears prior capture without running tools");
            string outsideFormal = Path.Combine(Path.GetTempPath(), "cw-ux11-formal-outside-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outsideFormal);
            try
            {
                string outsideFile = Path.Combine(outsideFormal, "status");
                File.WriteAllText(outsideFile, "PASS\n");
                bool outsideRejected = false;
                try
                {
                    _ = FormalReportFileSelection.ApplyPickerResult(
                        currentSelection, formalFixture, new[] { outsideFile });
                }
                catch (InvalidDataException) { outsideRejected = true; }
                Check(outsideRejected,
                    "formal file picker rejects a selected report outside its validated root");
            }
            finally { Directory.Delete(outsideFormal, recursive: true); }
        }
        finally { Directory.Delete(formalFixture, recursive: true); }
        string unboundFormalDisclosure = FormalReportPanelDisclosure.ScopeMessage(
            hasPublishedSelection: false, selectionIsCurrent: true);
        string currentFormalDisclosure = FormalReportPanelDisclosure.ScopeMessage(
            hasPublishedSelection: true, selectionIsCurrent: true);
        string staleFormalDisclosure = FormalReportPanelDisclosure.ScopeMessage(
            hasPublishedSelection: true, selectionIsCurrent: false);
        Check(unboundFormalDisclosure.Contains("No manifest-bound producer candidate", StringComparison.Ordinal) &&
              !unboundFormalDisclosure.Contains("scope and report bytes are manifest-bound", StringComparison.Ordinal) &&
              currentFormalDisclosure.Contains("Producer-declared scope and report bytes are manifest-bound", StringComparison.Ordinal) &&
              currentFormalDisclosure.Contains("does not authenticate a tool run", StringComparison.Ordinal) &&
              currentFormalDisclosure.Contains("Formal remains NotRun", StringComparison.Ordinal) &&
              FormalReportPanelDisclosure.HeaderSubtitle(true, true).Contains("UNQUALIFIED / Formal NotRun", StringComparison.Ordinal) &&
              staleFormalDisclosure.Contains("STALE", StringComparison.Ordinal) &&
              FormalReportPanelDisclosure.HeaderSubtitle(true, false).Contains("STALE", StringComparison.Ordinal),
            "formal report disclosure distinguishes unbound, current manifest-bound and stale producer candidates without qualifying execution");
        Check(FormalReportPanelAutomationNames.Preview.Length == 4 &&
              FormalReportPanelAutomationNames.Preview.All(name => !string.IsNullOrWhiteSpace(name)) &&
              FormalReportPanelAutomationNames.Preview.Distinct(StringComparer.Ordinal).Count() ==
                  FormalReportPanelAutomationNames.Preview.Length,
            "formal reader status and captured preview file, range and text have unique AutomationNames");
        ToolCenterSessionExitCleanup exitCleanup = new ToolCenterSessionExitCleanup();
        int sessionCancelCalls = 0;
        exitCleanup.Track(null); // The panel may mount before its host session exists.
        exitCleanup.Track(() => sessionCancelCalls++); // InspectHostAsync creates it later.
        exitCleanup.Cancel();
        Check(sessionCancelCalls == 1,
            "Tool Center unmount cleanup follows a host session created after the initial render");
        ToolCenterItem Find(IReadOnlyList<ToolCenterItem> items, string id) =>
            items.Single(x => x.Definition.Id == id);

        StudioArtifactInspection timelineVcd = new StudioArtifactInspection(
            new StudioArtifactReference("trace-primary", StudioArtifactKind.VcdWaveform, "traces/trace.vcd"),
            @"C:\published\traces\trace.vcd", new string('C', 64), true, 2048);
        StudioArtifactInspection duplicateTimelineVcd = timelineVcd with
        {
            Artifact = new StudioArtifactReference("trace-duplicate", StudioArtifactKind.VcdWaveform,
                "other/trace.vcd"),
            AbsolutePath = @"C:\published\other\trace.vcd"
        };
        Check(ReferenceEquals(WaveformTimelineSourceSelection.FindExactVcd(new[] { timelineVcd }, "trace.vcd"), timelineVcd) &&
              WaveformTimelineSourceSelection.FindExactVcd(new[] { timelineVcd, duplicateTimelineVcd }, "trace.vcd") is null &&
              WaveformTimelineSourceSelection.FindExactVcd(new[] { timelineVcd }, "different.vcd") is null,
            "timeline GTKWave handoff resolves only the unique VCD matching the preview source and refuses ambiguity");

        IReadOnlyList<ToolCenterItem> empty = ToolCenterProjection.Build(null);
        Check(Find(empty, "verible").Stage == ToolCenterStage.Unsupported,
            "missing provider is unsupported, not installed");
        Check(Find(empty, "iverilog").Definition.FixedArguments.Contains("-V", StringComparison.Ordinal) &&
              Find(empty, "vvp").Definition.FixedArguments.Contains("-V", StringComparison.Ordinal) &&
              Find(empty, "circt-firtool").Definition.FixedArguments.Contains("--version", StringComparison.Ordinal),
            "Icarus compiler, vvp and firtool rows describe only their fixed version actions");
        Check(Find(empty, "bender").Definition.LegacyPanel == "bender" &&
              Find(empty, "edalize").Definition.LegacyPanel == "edalize" &&
              Find(empty, "bender").Definition.FixedArguments == "No executable action" &&
              Find(empty, "edalize").Definition.FixedArguments == "No executable action" &&
              ToolCenterProjection.HostCapability("bender") is null &&
              ToolCenterProjection.HostCapability("edalize") is null,
            "Bender and Edalize route only to their inert bounded declaration previews");
        ExternalToolStartupSettings pulpSources = new ExternalToolStartupSettings("", "", null,
            [new InstalledToolDeclaration("pulp-axi", "git-source", "source", "2026-11-10",
                 @"C:\inventory\sources\pulp-axi", "", "", new string('A', 64), new string('B', 64), ""),
             new InstalledToolDeclaration("pulp-common-cells", "git-source", "source", "2026-11-10",
                 @"C:\inventory\sources\pulp-common-cells", "", "", new string('A', 64), new string('B', 64), "")],
            null, false, "", [], null);
        IReadOnlyList<ToolCenterItem> pulpRows = ToolCenterProjection.Build(pulpSources);
        Check(new[] { "pulp-axi", "pulp-common-cells" }.All(id =>
                  Find(pulpRows, id).Stage == ToolCenterStage.SourceCheckout &&
                  Find(pulpRows, id).Definition.LegacyPanel == "bender" &&
                  Find(pulpRows, id).Definition.AdditionalWorkflows?.SequenceEqual(["fusesoc"]) == true &&
                  Find(pulpRows, id).Definition.FixedArguments == "No executable action" &&
                  ToolCenterProjection.HostCapability(id) is null),
            "PULP source checkouts route to explicit bounded Bender and FuseSoC readers without resolver or host capability");
        Check(Find(empty, "ip-binding").Definition.LegacyPanel == "ipbinding" &&
              Find(empty, "ip-binding").Definition.FixedArguments == "No executable action" &&
              ToolCenterProjection.HostCapability("ip-binding") is null &&
              Find(empty, "python-eda").Definition.LegacyPanel == "python" &&
              Find(empty, "python-eda").Definition.FixedArguments == "No executable action" &&
              ToolCenterProjection.HostCapability("python-eda") is null,
            "IP binding and python-eda metadata rows route only to existing inert inspection panels");
        Check(Find(empty, "wavecrux").Definition.LegacyPanel == "waveviewer" &&
              Find(empty, "wavecrux").Definition.FixedArguments == "No executable action" &&
              ToolCenterProjection.HostCapability("wavecrux") is null,
            "WaveCrux catalog row opens the offline CSV import panel without registering or launching a decoder");
        Check(Find(empty, "sby").Definition.LegacyPanel == "formal" &&
              Find(empty, "eqy").Definition.LegacyPanel == "formal-eqy" &&
              Find(empty, "mcy").Definition.LegacyPanel == "formal-mcy" &&
              new[] { "sby", "eqy", "mcy" }.All(id =>
                  Find(empty, id).Definition.FixedArguments.Contains("No executable action", StringComparison.Ordinal) &&
                  ToolCenterProjection.HostCapability(id) is null),
            "SBY, EQY and MCY have separate report-only catalog routes without executable capabilities");
        Check(ToolCenterProjection.FormalToolForWorkflow("formal") == "sby" &&
              ToolCenterProjection.FormalToolForWorkflow("formal-eqy") == "eqy" &&
              ToolCenterProjection.FormalToolForWorkflow("formal-mcy") == "mcy",
            "formal catalog routes preselect the matching bounded report-reader profile");
        ExternalToolStartupSettings installedFormalInventory = new ExternalToolStartupSettings("", "", null,
            new[] { "sby", "eqy", "mcy" }.Select(id => new InstalledToolDeclaration(id,
                "binary-archive", "extracted", "2026-11-10", @"C:\inventory\packages",
                $@"C:\inventory\packages\oss-cad-suite\oss-cad-suite\bin\{id}.exe", "",
                new string('A', 64), new string('B', 64), "oss-cad-suite")).ToArray(),
            null, false, "", [], null);
        IReadOnlyList<ToolCenterItem> installedFormalRows = ToolCenterProjection.Build(installedFormalInventory);
        Check(new[] { "sby", "eqy", "mcy" }.All(id =>
                  Find(installedFormalRows, id).Stage == ToolCenterStage.ReportedInstallation &&
                  Find(installedFormalRows, id).Definition.LegacyPanel is not null &&
                  Find(installedFormalRows, id).Definition.FixedArguments.Contains("No executable action", StringComparison.Ordinal) &&
                  ToolCenterProjection.HostCapability(id) is null),
            "installed SBY/EQY/MCY binaries remain report-only reader routes without executable capabilities");
        Check(new[] { "surfer", "klayout" }.All(id =>
                  Find(empty, id).Stage == ToolCenterStage.Unsupported &&
                  Find(empty, id).Definition.FixedArguments == "No executable action" &&
                  ToolCenterProjection.HostCapability(id) is null) &&
              Find(empty, "verilator").Stage == ToolCenterStage.Unsupported &&
              Find(empty, "verilator").Definition.FixedArguments == "version: --version (no source arguments)" &&
              ToolCenterProjection.HostCapability("verilator") == ("verilator", "verilator-version") &&
              Find(empty, "rohd-schematic-viewer").Definition.Group == "Source projects" &&
              Find(empty, "rohd-wave-viewer").Definition.Group == "Source projects" &&
              Find(empty, "wellen").Definition.Group == "Libraries" &&
              new[] { "rohd-schematic-viewer", "rohd-wave-viewer", "wellen" }.All(id =>
                  Find(empty, id).Definition.FixedArguments == "No executable action" &&
                  ToolCenterProjection.HostCapability(id) is null),
            "uninstalled viewers/layout and source/library entries stay descriptive inventory with no executable route");
        Check(empty.All(x => x.Stage != ToolCenterStage.InspectedBinary),
            "empty startup never creates runtime observations");
        string[] fixedVersionIds = ToolCenterProjection.HostVersionToolIds.ToArray();
        string[] routedCatalogIds = ToolCenterProjection.Known
            .Where(item => ToolCenterProjection.HostCapability(item.Id) is not null)
            .Select(item => item.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        Check(fixedVersionIds.Distinct(StringComparer.Ordinal).Count() == fixedVersionIds.Length &&
              fixedVersionIds.All(id => ToolCenterProjection.HostCapability(id) is not null) &&
              fixedVersionIds.OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(routedCatalogIds) &&
              fixedVersionIds.Length == 10,
            "every fixed-version catalog route has one unique host capability and no catalog route is omitted");

        const string iverilogPath = @"C:\inventory\packages\oss-cad-suite\oss-cad-suite\bin\iverilog.exe";
        ExternalToolStartupSettings iverilogInventory = new ExternalToolStartupSettings("", "", null,
            new[] { new InstalledToolDeclaration("iverilog", "binary-archive", "extracted", "2026-11-10",
                @"C:\inventory\packages", iverilogPath, "", new string('A', 64), new string('B', 64),
                "oss-cad-suite") }, null, false, "", [], null);
        DeclaredExecutableObservation observedIverilog = new DeclaredExecutableObservation(iverilogPath, 4096, new string('B', 64), true);
        Check(Find(ToolCenterProjection.Build(iverilogInventory, null, "iverilog", observedIverilog), "iverilog").Stage ==
                  ToolCenterStage.ObservedUnpinned &&
              ToolCenterProjection.HostCapability("iverilog") == ("iverilog", "iverilog-version") &&
              Find(ToolCenterProjection.Build(iverilogInventory), "iverilog").Definition.FixedArguments ==
                  "version: -V (no source arguments)",
            "Icarus passive byte inspection remains unqualified and has only its fixed version action mapping");
        Check(Find(ToolCenterProjection.Build(iverilogInventory, null, "iverilog",
                  observedIverilog with { Path = @"C:\wrong\iverilog.exe" }), "iverilog").Stage == ToolCenterStage.Blocked &&
              Find(ToolCenterProjection.Build(iverilogInventory, null, "iverilog",
                  observedIverilog with { WindowsX64Pe = false }), "iverilog").Stage == ToolCenterStage.Blocked,
            "Icarus passive inspection rejects an unrelated executable path and non-native file bytes");

        ExternalToolStartupSettings verilatorInventory = new ExternalToolStartupSettings("", "", null,
            [new InstalledToolDeclaration("verilator", "binary-archive", "extracted",
                "2026-11-10", "C:\\inventory\\packages", "C:\\inventory\\packages\\oss-cad-suite\\oss-cad-suite\\bin\\verilator_bin.exe",
                "", new string('A', 64), new string('B', 64), "oss-cad-suite")], null, false, "", [], null);
        ToolCenterItem declaredVerilator = Find(ToolCenterProjection.Build(verilatorInventory), "verilator");
        Check(declaredVerilator.Stage == ToolCenterStage.ReportedInstallation &&
              declaredVerilator.Pin is null &&
              ToolCenterProjection.HostCapability("verilator") == ("verilator", "verilator-version") &&
              ToolCenterProjection.HostVersionToolIds.Contains("verilator", StringComparer.Ordinal) &&
              declaredVerilator.Declaration?.PackageId == "oss-cad-suite" &&
              declaredVerilator.Declaration.Version == "2026-11-10" &&
              declaredVerilator.Declaration.ExecutableSha256 == new string('B', 64) &&
              declaredVerilator.Definition.FixedArguments == "version: --version (no source arguments)" &&
              declaredVerilator.Definition.Constraints.Contains("Compilation and simulation remain Blocked", StringComparison.Ordinal),
            "Verilator report exposes metadata and the fixed version-only route while compilation and simulation remain Blocked");
        const string verilatorPath = @"C:\inventory\packages\oss-cad-suite\oss-cad-suite\bin\verilator_bin.exe";
        DeclaredExecutableObservation verilatorObservation = new DeclaredExecutableObservation(verilatorPath, 4096, new string('B', 64), true);
        ToolCenterItem observedVerilator = Find(ToolCenterProjection.Build(verilatorInventory, null,
            "verilator", verilatorObservation), "verilator");
        Check(observedVerilator.Stage == ToolCenterStage.ObservedUnpinned && observedVerilator.Pin is null &&
              ToolCenterProjection.HostCapability("verilator") == ("verilator", "verilator-version") &&
              observedVerilator.Definition.FixedArguments == "version: --version (no source arguments)",
            "passive Verilator inspection remains ObservedUnpinned; the fixed route does not create a profile pin or approval");
        Check(Find(ToolCenterProjection.Build(verilatorInventory, null, "verilator",
                  verilatorObservation with { Path = @"C:\wrong\verilator_bin.exe" }), "verilator").Stage ==
                  ToolCenterStage.Blocked &&
              Find(ToolCenterProjection.Build(verilatorInventory, null, "verilator",
                  verilatorObservation with { WindowsX64Pe = false }), "verilator").Stage ==
                  ToolCenterStage.Blocked,
            "Verilator inspection rejects an unrelated path and non-native executable bytes");
        ExternalToolStartupSettings failedVerilatorInventory = verilatorInventory with
        {
            Declarations = [verilatorInventory.Declarations[0] with { Status = "blocked" }]
        };
        Check(Find(ToolCenterProjection.Build(failedVerilatorInventory, null,
                  "verilator", verilatorObservation), "verilator").Stage == ToolCenterStage.Blocked,
            "blocked Verilator installation declaration cannot be promoted by passive byte inspection");
        ExternalToolStartupSettings catalogOnly = new ExternalToolStartupSettings("", "", null, [], null, false, "",
            [new DownloadedExternalArtifact("surelog", "baseline", "windows",
                "source", "error", "", "", "", "", 0, false, "P2", "source", "",
                "Source metadata only", "private failure detail", "untrusted reason"),
             new DownloadedExternalArtifact("hоst", "baseline", "windows", "binary", "planned",
                "", "", "", "", 0, false)], null);
        IReadOnlyList<ToolCenterItem> catalogOnlyRows = ToolCenterProjection.Build(catalogOnly);
        ToolCenterItem surelog = Find(catalogOnlyRows, "surelog");
        Check(surelog.Stage == ToolCenterStage.DownloadMetadata && surelog.Definition.Title == "Surelog" &&
              surelog.Definition.Group == "HDL" && surelog.Pin is null &&
              ToolCenterProjection.HostCapability("surelog") is null &&
              surelog.Definition.FixedArguments == "No executable action" &&
              ToolCenterProjection.Matches(surelog, "Surelog", "HDL"),
            "catalog-only tools receive searchable readable cards without pins, capabilities, or executable actions");
        Check(Find(catalogOnlyRows, "hоst").Definition.Title.All(char.IsAscii) &&
              Find(catalogOnlyRows, "hоst").Definition.Title.Contains('?') &&
              ToolCenterProjection.HostCapability("hоst") is null,
            "non-ASCII catalog IDs are neutralized in generated titles and cannot map to a capability");
        ExternalToolStartupSettings ambiguousCatalog = new ExternalToolStartupSettings("", "", null, [], null, false, "",
            [new DownloadedExternalArtifact("GTKWAVE", "baseline", "linux", "source", "planned",
                "attacker-version", "unrelated.tar", "", "", 0, false),
             new DownloadedExternalArtifact("gtkwave", "viewers", "windows", "binary", "planned",
                "different-version", "different.zip", "", "", 0, false),
             new DownloadedExternalArtifact("odd-tool", "baseline", "all", "source", "planned",
                "one", "a.tar", "", "", 0, false),
             new DownloadedExternalArtifact("ODD-TOOL", "pdk", "all", "binary", "planned",
                "two", "b.zip", "", "", 0, false)], null);
        IReadOnlyList<ToolCenterItem> ambiguousRows = ToolCenterProjection.Build(ambiguousCatalog);
        ToolCenterItem ambiguousGtkWave = Find(ambiguousRows, "gtkwave");
        Check(ambiguousGtkWave.Download is null &&
              ambiguousGtkWave.Stage == ToolCenterStage.Unsupported &&
              ToolCenterProjection.HostCapability("gtkwave") is null,
            "case-colliding downloader IDs cannot populate a known tool row or create a generic GTKWave capability");
        Check(!ambiguousRows.Any(row => string.Equals(row.Definition.Id, "odd-tool",
                  StringComparison.OrdinalIgnoreCase)),
            "case-colliding unknown downloader IDs are omitted instead of selecting metadata by report order");
        ExternalToolStartupSettings pdks = new ExternalToolStartupSettings("", "", null, [], null, false, "",
            [new DownloadedExternalArtifact("sky130", "pdk", "linux",
                "source", "error", "", "", "", "", 0, false)], null);
        ToolCenterItem sky130 = Find(ToolCenterProjection.Build(pdks), "sky130");
        Check(sky130.Definition.Group == "PDK" &&
              ToolCenterProjection.Matches(sky130, "sky130", "PDK") &&
              ToolCenterProjection.Matches(sky130, "sky130", "All"),
            "catalog PDK tools can be found through their own area filter and the complete inventory");
        Dictionary<string, string> catalogGroups = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["analog"] = "Analog", ["asic"] = "Physical", ["baseline"] = "HDL",
            ["fpga"] = "FPGA", ["multiphysics"] = "Multiphysics", ["pdk"] = "PDK",
            ["physical"] = "Physical", ["verification"] = "Verification", ["viewers"] = "Viewers"
        };
        foreach ((string catalogGroup, string area) in catalogGroups)
        {
            string id = "catalog-" + catalogGroup;
            ExternalToolStartupSettings areaStartup = new ExternalToolStartupSettings("", "", null, [], null, false, "",
                [new DownloadedExternalArtifact(id, catalogGroup, "all", "source", "planned",
                    "", "", "", "", 0, false)], null);
            ToolCenterItem item = Find(ToolCenterProjection.Build(areaStartup), id);
            Check(item.Definition.Group == area && ToolCenterProjection.Matches(item, id, area) &&
                  item.Stage == ToolCenterStage.DownloadMetadata &&
                  ToolCenterProjection.HostCapability(id) is null,
                $"catalog group {catalogGroup} maps to browseable {area} metadata without an executable capability");
        }

        Dictionary<string, (string ProviderId, string CapabilityId)> expectedCapabilities = new Dictionary<string, (string ProviderId, string CapabilityId)>
        {
            ["graphviz"] = ("graphviz", "graphviz-version"),
            ["circt"] = ("circt", "circt-version"),
            ["circt-firtool"] = ("circt-firtool", "circt-firtool-version"),
            ["oss-cad-suite"] = ("yosys", "yosys-version"),
            ["slang-server"] = ("slang-server", "slang-version"),
            ["verible"] = ("verible", "verible-version"),
            ["verible-format"] = ("verible-format", "verible-format-version"),
            ["vvp"] = ("vvp", "vvp-version"),
            ["iverilog"] = ("iverilog", "iverilog-version"),
            ["verilator"] = ("verilator", "verilator-version")
        };
        foreach ((string id, (string provider, string capability)) in expectedCapabilities)
            Check(ToolCenterProjection.HostCapability(id) == (provider, capability),
                $"{id} maps only to its explicit host capability identity");
        Check(ToolCenterProjection.HostCapability("gtkwave") is null &&
              ToolCenterProjection.HostCapability("unknown") is null,
            "viewer and unsupported tools cannot be promoted by a generic host capability");
        Check(ToolCenterProjection.HasPhysicalDashboardWorkflow("openroad") &&
              ToolCenterProjection.HasPhysicalDashboardWorkflow("opensta") &&
              !ToolCenterProjection.HasPhysicalDashboardWorkflow("yosys") &&
              ToolCenterProjection.HostCapability("openroad") is null &&
              ToolCenterProjection.HostCapability("opensta") is null &&
              Find(empty, "openroad").Definition.FixedArguments == "No executable action" &&
              Find(empty, "opensta").Definition.FixedArguments == "No executable action",
            "OpenROAD/OpenSTA catalog rows route only to read-only physical reports and expose no executable capability");

        const string executable = @"C:\tools\verible-verilog-lint.exe";
        string digest = new('A', 64);
        ExternalToolProfile profile = new ExternalToolProfile(@"C:\tools\installation-report.json",
            [new ExternalToolProfileEntry("verible", "v1", executable, digest)]);
        ExternalToolStartupSettings startup = new ExternalToolStartupSettings(@"C:\tools\external-tools.local.json",
            @"C:\tools\installation-report.json", profile, [], null, false, "", [], null);
        ExternalToolStartupSettings sourceInventory = startup with
        {
            Declarations =
            [
                new InstalledToolDeclaration("rohd-schematic-viewer", "git-source", "source-only", "", "", "", ""),
                new InstalledToolDeclaration("rohd-wave-viewer", "git-source", "source-only", "", "", "", ""),
                new InstalledToolDeclaration("wavecrux", "git-source", "source-only", "", "", "", ""),
                new InstalledToolDeclaration("wellen", "git-source", "source-only", "", "", "", "")
            ]
        };
        Check(new[] { "rohd-schematic-viewer", "rohd-wave-viewer", "wavecrux", "wellen" }.All(id =>
                  Find(ToolCenterProjection.Build(sourceInventory), id).Stage == ToolCenterStage.SourceCheckout),
            "declared ROHD/WaveCrux/wellen sources remain source checkouts rather than installed applications");
        ExternalToolStartupSettings devOnlyPython = startup with
        {
            Profile = null,
            Declarations = [new InstalledToolDeclaration("python-eda", "venv", "installed-dev-only",
                "3.12", @"C:\dev\venv", "", "")]
        };
        Check(Find(ToolCenterProjection.Build(devOnlyPython), "python-eda").Stage ==
                  ToolCenterStage.ReportedInstallation,
            "development Python EDA declaration remains report metadata, not a runnable pin");
        IReadOnlyList<ToolCenterItem> pinned = ToolCenterProjection.Build(startup);
        Check(Find(pinned, "verible").Stage == ToolCenterStage.Configured,
            "profile pin alone is not an installed/qualified runtime");
        Check(Find(ToolCenterProjection.Build(startup, "Old snapshot"), "verible")
                  .Reason.Contains("stale", StringComparison.OrdinalIgnoreCase),
            "stale accepted revision remains explicitly stale");
        DeclaredExecutableObservation observation = new DeclaredExecutableObservation(executable, 40000, digest, true);
        Check(Find(ToolCenterProjection.Build(startup, null, "verible", observation),
                  "verible").Stage == ToolCenterStage.InspectedBinary,
            "exact inspected PE and local pin allow only unqualified binary stage");
        Check(Find(ToolCenterProjection.Build(startup, null, "verible",
                  observation with { Sha256 = new string('B', 64) }), "verible").Stage ==
                  ToolCenterStage.Blocked, "mismatched binary digest blocks");
        Check(Find(ToolCenterProjection.Build(startup, null, "verible",
                  observation with { WindowsX64Pe = false }), "verible").Stage ==
                  ToolCenterStage.Blocked, "non-native executable blocks");
        ExternalToolStartupSettings broken = startup with { Problem = "Stale or corrupt profile" };
        Check(Find(ToolCenterProjection.Build(broken, null, "verible", observation),
                  "verible").Stage == ToolCenterStage.Blocked,
            "corrupt/stale settings dominate the observation");

        DownloadedExternalArtifact downloads = new DownloadedExternalArtifact("graphviz", "viewers", "win-x64",
            "binary", "downloaded", "1", "graphviz.zip", @"C:\cache\graphviz.zip",
            digest, 50000, true);
        ExternalToolStartupSettings metadata = startup with { Profile = null, DownloadedArtifacts = [downloads] };
        Check(Find(ToolCenterProjection.Build(metadata), "graphviz").Stage ==
                  ToolCenterStage.DownloadMetadata,
            "verified downloader hash still is not an installed runtime");
        Check(ToolCenterProjection.DownloadVersionLabel(downloads).Contains(
                  "Download version (metadata only; not installed runtime or executable pin): 1",
                  StringComparison.Ordinal) &&
              Find(ToolCenterProjection.Build(metadata), "graphviz").Stage == ToolCenterStage.DownloadMetadata,
            "download version is disclosed separately while remaining non-actionable metadata");
        InstalledToolDeclaration source = new InstalledToolDeclaration("fusesoc", "source", "source-only",
            "1", @"C:\source", "", "Python");
        ExternalToolStartupSettings sourceOnly = startup with { Profile = null, Declarations = [source] };
        Check(Find(ToolCenterProjection.Build(sourceOnly), "fusesoc").Stage ==
                  ToolCenterStage.SourceCheckout, "source checkout cannot become runnable tool");
        Check(Find(ToolCenterProjection.Build(sourceOnly, null, "fusesoc",
                  new DeclaredExecutableObservation(@"C:\source\not-a-provider.exe", 4096, digest, true)),
                  "fusesoc").Stage == ToolCenterStage.SourceCheckout,
            "even an observed PE cannot promote source-only checkout");
        ExternalToolStartupSettings failedReport = startup with
        {
            Profile = null,
            Declarations = [new InstalledToolDeclaration("verible", "binary-archive",
                "failed", "1", @"C:\tools", executable, "")]
        };
        Check(Find(ToolCenterProjection.Build(failedReport, null, "verible", observation),
                  "verible").Stage == ToolCenterStage.Blocked,
            "failed report cannot be promoted by an unrelated PE observation");
        ExternalToolStartupSettings extra = startup with
        {
            Profile = null,
            Declarations = [new InstalledToolDeclaration("unknown-native", "binary-archive",
                "extracted", "1", @"C:\bin", @"C:\bin\tool.exe", "")]
        };
        Check(Find(ToolCenterProjection.Build(extra), "unknown-native").Definition.LegacyPanel is null,
            "unknown installation cannot register a new host workflow");
        Check(Find(ToolCenterProjection.Build(extra), "unknown-native").Stage ==
                  ToolCenterStage.ReportedInstallation, "extracted report remains declaration only");
        Check(Find(ToolCenterProjection.Build(extra, null, "unknown-native",
                  new DeclaredExecutableObservation(@"C:\bin\tool.exe", 4096, digest, true)),
                  "unknown-native").Stage == ToolCenterStage.ObservedUnpinned,
            "unpinned report file inspection never becomes installed or approved");
        Check(Find(ToolCenterProjection.Build(extra, null, "unknown-native",
                  new DeclaredExecutableObservation(@"C:\wrong\tool.exe", 4096, digest, true)),
                  "unknown-native").Stage == ToolCenterStage.Blocked,
            "unrelated PE path cannot promote a report declaration");
        Check(ToolCenterProjection.Build(extra).Count(x =>
            ToolCenterProjection.Matches(x, "netlist", "HDL")) > 0,
            "search finds operation text within HDL filter");
        Check(ToolCenterProjection.Build(extra).Count(x =>
            ToolCenterProjection.Matches(x, "netlist", "CSR")) == 0,
            "area filter excludes unrelated operations");
        ExternalToolStartupSettings runtime = startup with
        {
            Profile = profile with
            {
                YosysRuntime = new YosysRuntimeProfile(@"C:\tools\lib",
                    new Dictionary<string, string> { ["z.dll"] = digest, ["a.dll"] = digest },
                    digest)
            }
        };
        Check(ToolCenterProjection.RuntimePins(runtime, "oss-cad-suite")
                  .Select(x => x.Key).SequenceEqual(["a.dll", "z.dll"]),
            "runtime pins are deterministically sorted and never executable evidence");
        Check(!ToolCenterProjection.Known.Any(x => x.LegacyPanel == "catalog"),
            "opening Tool Center never routes through an execution handler");
        int selectedCards = 0, openedReadOnly = 0, inspectedFiles = 0, inspectedHosts = 0,
            approvals = 0, launches = 0;
        ToolCenterUiIntentHandlers intentHandlers = new ToolCenterUiIntentHandlers(
            SelectCard: () => selectedCards++, OpenReadOnlyWorkflow: () => openedReadOnly++,
            InspectFile: () => inspectedFiles++, InspectHost: () => inspectedHosts++,
            Approve: () => approvals++, Run: () => launches++);
        ToolCenterUiIntentRouter.Dispatch(ToolCenterUiIntent.OpenCenter, intentHandlers);
        ToolCenterUiIntentRouter.Dispatch(ToolCenterUiIntent.SelectCard, intentHandlers);
        ToolCenterUiIntentRouter.Dispatch(ToolCenterUiIntent.OpenReadOnlyWorkflow, intentHandlers);
        Check(selectedCards == 1 && openedReadOnly == 1 && inspectedFiles == 0 &&
              inspectedHosts == 0 && approvals == 0 && launches == 0,
            "opening Center, selecting a card and opening a read-only workflow invoke no inspection, approval or run handler");
        int cancelledFileOperations = 0, cancelledHostOperations = 0;
        bool sameSelectionCancelled = ToolCenterSelectionLifecycle.CancelOnChange(
            "yosys", "YOSYS", () => cancelledFileOperations++, () => cancelledHostOperations++);
        bool changedSelectionCancelled = ToolCenterSelectionLifecycle.CancelOnChange(
            "yosys", "verible", () => cancelledFileOperations++, () => cancelledHostOperations++);
        Check(!sameSelectionCancelled && changedSelectionCancelled &&
              cancelledFileOperations == 1 && cancelledHostOperations == 1,
            "Tool Center selection change cancels prior file and host operations once, while same-card reselect is inert");
        string hdlSelected = ToolCenterFilterAccessibility.AutomationName("HDL", selected: true, trustStage: false);
        string hdlUnselected = ToolCenterFilterAccessibility.AutomationName("HDL", selected: false, trustStage: false);
        string availableSelected = ToolCenterFilterAccessibility.AutomationName("Available", selected: true, trustStage: true);
        string blockedUnselected = ToolCenterFilterAccessibility.AutomationName("Blocked", selected: false, trustStage: true);
        string allAreas = ToolCenterFilterAccessibility.AutomationName("All", selected: true, trustStage: false);
        string allStages = ToolCenterFilterAccessibility.AutomationName("All", selected: true, trustStage: true);
        Check(hdlSelected == "HDL capability area, selected" &&
              hdlUnselected == "HDL capability area, not selected" &&
              availableSelected == "Available trust stage, selected" &&
              blockedUnselected == "Blocked trust stage, not selected" &&
              allAreas != allStages,
            "Tool Center capability and trust-stage filters expose unique AutomationNames with selection state");
        Check(ToolCenterSearchAccessibility.ClearName == "Clear tool search" &&
              ToolCenterSearchAccessibility.CanClear("yosys") &&
              !ToolCenterSearchAccessibility.CanClear("") &&
              !ToolCenterSearchAccessibility.CanClear(null),
            "Tool Center clear-search control has a descriptive accessible name and is enabled only for an active query");
        Check(ToolCenterPaginationAccessibility.Summary(25, 1, 3) ==
                  "Tool Center results: 25; page 2 of 3" &&
              ToolCenterPaginationAccessibility.SummaryLiveSetting == AutomationLiveSetting.Polite &&
              ToolCenterPaginationAccessibility.PreviousName(1, 3) ==
                  "Previous tool page; current page 2 of 3" &&
              ToolCenterPaginationAccessibility.NextName(1, 3) ==
                  "Next tool page; current page 2 of 3" &&
              ToolCenterPaginationAccessibility.Summary(0, 0, 0) ==
                  "Tool Center results: 0; page 1 of 1",
            "Tool Center pagination announces result count and current page, including empty results");
        Check(ToolCenterRuntimePinPaginationAccessibility.Summary(17, 1, 2) ==
                  "Pinned dependency inventory: 17 files; page 2 of 2; inventory only, no semantic proof" &&
              ToolCenterRuntimePinPaginationAccessibility.PreviousName(1, 2) ==
                  "Previous pinned dependency page; current page 2 of 2" &&
              ToolCenterRuntimePinPaginationAccessibility.NextName(1, 2) ==
                  "Next pinned dependency page; current page 2 of 2" &&
              ToolCenterRuntimePinPaginationAccessibility.Summary(0, 0, 0) ==
                  "Pinned dependency inventory: 0 files; page 1 of 1; inventory only, no semantic proof",
            "Tool Center dependency pagination announces inventory count/page and keeps empty pages explicit");
        ExternalToolProfileEntry graphviz = new ExternalToolProfileEntry("graphviz", "12.0", @"C:\graphviz\bin\dot.exe", digest);
        ExternalToolProfile graphvizProfile = profile with
        {
            Tools = [graphviz],
            GraphvizRuntime = new GraphvizRuntimeProfile(@"C:\graphviz\lib\graphviz",
                new Dictionary<string, string> { ["bin/dot.exe"] = digest }, digest)
        };
        ExternalToolStartupSettings graphvizStartup = startup with { Profile = graphvizProfile };
        IReadOnlyList<ToolCenterItem> graphvizRows = ToolCenterProjection.Build(graphvizStartup);
        ExternalToolView hostRow = new ExternalToolView(ToolCenterProjection.HostCapability("graphviz")!.Value.CapabilityId, "graphviz",
            "Graphviz -V", ExternalToolAvailability.Available, ExternalToolConsent.None,
            graphviz.Version, digest, false, 1, "Host-only pinned bytes and runtime matched");
        Check(Find(graphvizRows, "graphviz").Stage == ToolCenterStage.Configured,
            "pin plus runtime map is only configured before host inspection");
        Check(Find(ToolCenterProjection.WithHostInspection(graphvizRows, hostRow, true, graphvizStartup), "graphviz").Stage ==
                  ToolCenterStage.HostAvailable,
            "exact mapped host inspection may report action availability, not evidence");
        Check(Find(ToolCenterProjection.WithHostInspection(graphvizRows, hostRow, false), "graphviz").Stage ==
                  ToolCenterStage.Configured,
            "stale workspace cannot inherit available host result");
        Check(Find(ToolCenterProjection.WithHostInspection(graphvizRows,
                  hostRow with { ExecutableSha256 = new string('B', 64) }, true), "graphviz").Stage ==
                  ToolCenterStage.Configured,
            "mismatched host executable identity cannot promote configured pin");
        Check(Find(ToolCenterProjection.WithHostInspection(graphvizRows,
                  hostRow with { Availability = ExternalToolAvailability.Blocked,
                                 Diagnostic = "runtime mismatch" }, true), "graphviz").Stage ==
                  ToolCenterStage.Blocked,
            "actual host blocked runtime always appears blocked");
        Check(Find(ToolCenterProjection.WithHostInspection(
                  ToolCenterProjection.Build(metadata), hostRow, true), "graphviz").Stage ==
                  ToolCenterStage.DownloadMetadata,
            "download metadata never becomes available due to unrelated host observation");
        Check(Find(ToolCenterProjection.WithHostInspection(
                  ToolCenterProjection.Build(graphvizStartup with { Problem = "STALE" }),
                  hostRow, true), "graphviz").Stage == ToolCenterStage.Blocked,
            "host result cannot bypass stale or corrupt startup profile");

        ExternalToolProfileEntry circtPin = new ExternalToolProfileEntry("circt", "1.163.0", @"C:\circt\bin\circt-opt.exe", digest);
        ExternalToolProfile circtProfile = profile with
        {
            Tools = [circtPin],
            CirctRuntime = new CirctRuntimeProfile(@"C:\circt\bin",
                new Dictionary<string, string> { ["circt-opt.exe"] = digest }, digest)
        };
        ExternalToolStartupSettings circtStartup = startup with { Profile = circtProfile };
        ExternalToolView circtHostRow = new ExternalToolView("circt-version", "circt", "CIRCT --version",
            ExternalToolAvailability.Available, ExternalToolConsent.None, circtPin.Version,
            digest, false, 1, "Host runtime matched");
        Check(Find(ToolCenterProjection.WithHostInspection(ToolCenterProjection.Build(circtStartup),
                  circtHostRow, true, circtStartup), "circt").Stage == ToolCenterStage.HostAvailable,
            "generic mapped CIRCT host capability promotes only its matching pin");
        Check(Find(ToolCenterProjection.WithHostInspection(graphvizRows,
                  circtHostRow, true, graphvizStartup), "graphviz").Stage == ToolCenterStage.Configured,
            "a different mapped provider cannot promote the selected inventory row");

        VvpRuntimeProfile vvpRuntime = new VvpRuntimeProfile(@"C:\oss\bin", @"C:\oss\lib",
            new Dictionary<string, string> { ["bin/vvp.exe"] = digest }, digest, "14.0");
        ExternalToolProfileEntry vvpPin = new ExternalToolProfileEntry("vvp", "2026-11-10", @"C:\oss\bin\vvp.exe", digest);
        ExternalToolStartupSettings vvpStartup = startup with { Profile = profile with { Tools = [vvpPin], VvpRuntime = vvpRuntime } };
        Check(ToolCenterProjection.RuntimePins(vvpStartup, "vvp").Single().Key == "bin/vvp.exe" &&
              ToolCenterProjection.RuntimeIdentity(vvpStartup, "vvp") == (@"C:\oss\lib", digest),
            "vvp runtime identity and sorted file pins are available to the catalog projection");
        ExternalToolView vvpHostRow = new("vvp-version", "vvp", "vvp -V",
            ExternalToolAvailability.Available, ExternalToolConsent.None, vvpPin.Version,
            digest, false, 1, "Pinned runtime bytes matched");
        Check(Find(ToolCenterProjection.WithHostInspection(ToolCenterProjection.Build(vvpStartup),
                  vvpHostRow, true, vvpStartup), "vvp").Stage == ToolCenterStage.HostAvailable,
            "vvp host readiness compares the package pin while its runtime keeps the separate candidate CLI version");
        Check(ToolCenterProjection.ExpectedVersion(vvpStartup, "vvp", vvpPin) == "14.0",
            "vvp expected CLI version is surfaced separately from the package release");
        Check(!ToolCenterProjection.SafeToolOutput("\u202Everified\u0001\u0007", 64).Contains('\u202E') &&
              !ToolCenterProjection.SafeToolOutput("\u202Everified\u0001\u0007", 64).Contains('\u0001'),
            "native output preview strips bidi spoofing and control characters");
        string initialHostStatusName = ToolCenterStatusAccessibility.AutomationName(
            "Host operation status", "Host runtime NOT INSPECTED. Available requires explicit inspection.");
        string completedHostStatusName = ToolCenterStatusAccessibility.AutomationName(
            "Host operation status", "HOST INSPECTION: Available · version observed · NOT VERIFIED hardware.");
        string blockedHostStatusName = ToolCenterStatusAccessibility.AutomationName(
            "Host operation status", "BLOCKED host setup/inspect: denied C:\\Users\\Alice\\private\\tool.exe \u202E\u0001");
        Check(initialHostStatusName.Contains("NOT INSPECTED", StringComparison.Ordinal) &&
              completedHostStatusName.Contains("HOST INSPECTION: Available", StringComparison.Ordinal) &&
              blockedHostStatusName.Contains("BLOCKED host setup/inspect", StringComparison.Ordinal) &&
              blockedHostStatusName.Contains("[path and remaining diagnostic omitted]", StringComparison.Ordinal) &&
              !blockedHostStatusName.Contains("C:\\Users\\Alice", StringComparison.OrdinalIgnoreCase),
            "Tool Center host status accessible names expose current state while redacting absolute paths");
        Check(ToolCenterStatusAccessibility.AsyncStatusLiveSetting == AutomationLiveSetting.Polite,
            "asynchronous Tool Center and GTKWave status updates use polite live-region announcements");
        Check(new[] { initialHostStatusName, completedHostStatusName, blockedHostStatusName }
                  .All(name => name.Length <= ToolCenterStatusAccessibility.MaximumNameLength &&
                      name.All(character => !char.IsControl(character) &&
                          char.GetUnicodeCategory(character) != System.Globalization.UnicodeCategory.Format)) &&
              !blockedHostStatusName.Contains('\u202E') && !blockedHostStatusName.Contains('\u0001'),
            "Tool Center host status accessible names are bounded and contain no control or bidi-format characters");
        string windowsSpacePathName = ToolCenterStatusAccessibility.AutomationName(
            "Host operation status", "Denied C:\\Users\\Alice Smith\\private\\tool.exe with trailing diagnostic");
        string posixSpacePathName = ToolCenterStatusAccessibility.AutomationName(
            "Host operation status", "Denied /home/alice/My Projects/secrets/file with trailing diagnostic");
        Check(windowsSpacePathName.Contains("[path and remaining diagnostic omitted]", StringComparison.Ordinal) &&
              !windowsSpacePathName.Contains("Alice Smith", StringComparison.Ordinal) &&
              !windowsSpacePathName.Contains("private\\tool.exe", StringComparison.Ordinal) &&
              !windowsSpacePathName.Contains("trailing diagnostic", StringComparison.Ordinal) &&
              posixSpacePathName.Contains("[path and remaining diagnostic omitted]", StringComparison.Ordinal) &&
              !posixSpacePathName.Contains("My Projects", StringComparison.Ordinal) &&
              !posixSpacePathName.Contains("secrets/file", StringComparison.Ordinal),
            "Tool Center status accessible names redact full Windows/POSIX paths containing spaces and their suffixes");
        string inspectionStatusName = ToolCenterStatusAccessibility.AutomationName(
            "Passive file inspection status", "BLOCKED passive inspection: Access denied C:\\private\\tool.exe");
        Check(inspectionStatusName.StartsWith("Passive file inspection status: ", StringComparison.Ordinal) &&
              inspectionStatusName.Contains("[path and remaining diagnostic omitted]", StringComparison.Ordinal) &&
              !inspectionStatusName.Contains("C:\\private", StringComparison.OrdinalIgnoreCase),
            "Tool Center passive file status accessible name is descriptive and path-redacted");
        string ipBindingInitialStatusName = IpBindingExamplePanelAutomationNames.Status(
            "Select a local CircuitWeave ip-binding.v0.1-shaped JSON file.");
        string ipBindingCancelStatusName = IpBindingExamplePanelAutomationNames.Status(
            "Selection cancelled · current binding path unchanged.");
        string ipBindingBlockedStatusName = IpBindingExamplePanelAutomationNames.Status(
            "Blocked · Access denied C:\\Users\\Alice Smith\\private\\binding.json");
        string ipBindingLongStatusName = IpBindingExamplePanelAutomationNames.Status(new string('x', 1000));
        Check(IpBindingExamplePanelAutomationNames.All.Length == 1 &&
              ipBindingInitialStatusName.Contains("Select a local CircuitWeave", StringComparison.Ordinal) &&
              ipBindingCancelStatusName.Contains("Selection cancelled", StringComparison.Ordinal) &&
              ipBindingBlockedStatusName.Contains("[path and remaining diagnostic omitted]", StringComparison.Ordinal) &&
              !ipBindingBlockedStatusName.Contains("Alice Smith", StringComparison.Ordinal) &&
              ipBindingLongStatusName.Length <= ToolCenterStatusAccessibility.MaximumNameLength &&
              new[] { ipBindingInitialStatusName, ipBindingCancelStatusName, ipBindingBlockedStatusName, ipBindingLongStatusName }
                  .All(name => name.StartsWith("IP binding inspection status: ", StringComparison.Ordinal) &&
                               name.Length <= ToolCenterStatusAccessibility.MaximumNameLength),
            "IP binding inspection status accessible name covers initial, cancelled, blocked/path-redacted and bounded states");
        string slangInitialStatusName = SlangDefinitionPanelAutomationNames.Status(
            "Select a pinned source tree. Source sessions are disabled.");
        string slangCancelStatusName = SlangDefinitionPanelAutomationNames.Status(
            "Cancellation requested · session closed; new approval required.");
        string slangBlockedStatusName = SlangDefinitionPanelAutomationNames.Status(
            "Blocked · C:\\Users\\Alice Smith\\workspace\\source.sv could not be read.");
        string slangLongStatusName = SlangDefinitionPanelAutomationNames.Status(new string('x', 1000));
        Check(slangInitialStatusName.Contains("Source sessions are disabled", StringComparison.Ordinal) &&
              slangCancelStatusName.Contains("Cancellation requested", StringComparison.Ordinal) &&
              slangBlockedStatusName.Contains("[path and remaining diagnostic omitted]", StringComparison.Ordinal) &&
              !slangBlockedStatusName.Contains("Alice Smith", StringComparison.Ordinal) &&
              new[] { slangInitialStatusName, slangCancelStatusName, slangBlockedStatusName, slangLongStatusName }
                  .All(name => name.StartsWith("Slang definition session status: ", StringComparison.Ordinal) &&
                               name.Length <= ToolCenterStatusAccessibility.MaximumNameLength),
            "Slang session status accessible name covers initial, cancelled, blocked/path-redacted and bounded states");
        string graphvizCandidateStatusName = ToolCenterGraphvizAccessibility.CandidateStatus(
            GraphvizLayoutOutcome.CandidateReady, "Candidate SVG is ready.");
        string graphvizBlockedStatusName = ToolCenterGraphvizAccessibility.CandidateStatus(
            GraphvizLayoutOutcome.Blocked, "Unable to read C:\\Users\\Alice Smith\\workspace\\design.dot");
        string graphvizLongStatusName = ToolCenterGraphvizAccessibility.CandidateStatus(
            GraphvizLayoutOutcome.Blocked, new string('x', 1000));
        Check(graphvizCandidateStatusName.Contains("CandidateReady", StringComparison.Ordinal) &&
              graphvizBlockedStatusName.Contains("Blocked", StringComparison.Ordinal) &&
              graphvizBlockedStatusName.Contains("[path and remaining diagnostic omitted]", StringComparison.Ordinal) &&
              !graphvizBlockedStatusName.Contains("Alice Smith", StringComparison.Ordinal) &&
              new[] { graphvizCandidateStatusName, graphvizBlockedStatusName, graphvizLongStatusName }
                  .All(name => name.StartsWith("Graphviz candidate render status: ", StringComparison.Ordinal) &&
                               name.Length <= ToolCenterStatusAccessibility.MaximumNameLength),
            "Graphviz candidate status accessible name covers ready, blocked/path-redacted and bounded states");
        string waveformInitialStatusName = ToolCenterStatusAccessibility.AutomationName(
            "Waveform preview and handoff status", "Viewer NotRun · candidate preview has not been checked.");
        string waveformBlockedStatusName = ToolCenterStatusAccessibility.AutomationName(
            "Waveform preview and handoff status", "BLOCKED reading C:\\Users\\Alice Smith\\captures\\trace.vcd due to access denied");
        GtkWavePanelCancellationMessage viewerCancel =
            GtkWavePanelCancellationStatus.Requested(GtkWavePanelOperation.ViewerHandoff);
        GtkWavePanelCancellationMessage runtimeCancel =
            GtkWavePanelCancellationStatus.Requested(GtkWavePanelOperation.RuntimeCheck);
        string waveformCancelStatusName = ToolCenterStatusAccessibility.AutomationName(
            "Waveform preview and handoff status", viewerCancel.Main);
        string gtkWaveRuntimeCancelName = ToolCenterStatusAccessibility.AutomationName(
            "Pinned GTKWave runtime status", runtimeCancel.Runtime);
        Check(waveformInitialStatusName.Contains("Viewer NotRun", StringComparison.Ordinal) &&
              waveformBlockedStatusName.Contains("BLOCKED", StringComparison.Ordinal) &&
              waveformBlockedStatusName.Contains("[path and remaining diagnostic omitted]", StringComparison.Ordinal) &&
              !waveformBlockedStatusName.Contains("Alice Smith", StringComparison.Ordinal) &&
              waveformCancelStatusName.Contains("Cancellation requested", StringComparison.Ordinal) &&
              waveformCancelStatusName.Contains("handoff", StringComparison.OrdinalIgnoreCase) &&
              gtkWaveRuntimeCancelName.Contains("runtime check", StringComparison.OrdinalIgnoreCase) &&
              new[] { waveformInitialStatusName, waveformBlockedStatusName, waveformCancelStatusName, gtkWaveRuntimeCancelName }
                  .All(name => name.Length <= ToolCenterStatusAccessibility.MaximumNameLength),
            "waveform and GTKWave runtime status accessible names expose initial, blocked, cancel and path-safe states");
        Check(!WorkbenchPreview.Path("C:\\formal\\\u202Ereport\u0001").Contains('\u202E') &&
              !WorkbenchPreview.Path("C:\\formal\\\u202Ereport\u0001").Contains('\u0001'),
            "formal report root preview strips bidi and control characters");
        Check(ToolCenterProjection.SafeToolOutput(new string('x', 1000), 64).Length < 160,
            "native output preview is bounded without increasing tool output caps");
        string exportFixture = Path.Combine(Path.GetTempPath(), "cwstudio-ux11-" + Guid.NewGuid().ToString("N"));
        string projectDirectory = Path.Combine(exportFixture, "project");
        string outputDirectory = Path.Combine(exportFixture, "output");
        Directory.CreateDirectory(projectDirectory);
        Directory.CreateDirectory(outputDirectory);
        string projectManifest = Path.Combine(projectDirectory, "cwstudio.project.json");
        File.WriteAllText(projectManifest, "fixture");
        try
        {
            Check(GraphvizCandidateExportPolicy.IsSafeDestination(
                    Path.Combine(outputDirectory, "layout.svg"), projectManifest),
                "sanitized Graphviz SVG may be saved as a new SVG outside the project");
            Check(!GraphvizCandidateExportPolicy.IsSafeDestination(
                    Path.Combine(projectDirectory, "layout.svg"), projectManifest),
                "sanitized Graphviz SVG cannot be saved inside the published project");
            Check(!GraphvizCandidateExportPolicy.IsSafeDestination(
                    Path.Combine(outputDirectory, "layout.txt"), projectManifest),
                "Graphviz export policy accepts only the selected SVG format");
        }
        finally { Directory.Delete(exportFixture, recursive: true); }
        StudioImmediateDispatchReceipt dispatchReceipt = new StudioImmediateDispatchReceipt(new('A', 64), 359_488,
            new('B', 64), new('C', 64), new('D', 64), "unattested-candidate",
            "UNQUALIFIED; no Golden equivalence; no formal proof", "immediate-dispatch-high-multiply-v1");
        StudioProjectManifest dispatchProject = new StudioProjectManifest(StudioContractVersions.Project,
            ImmediateDispatchReceiptReader.SupportedProjectId, "Dispatch fixture", [], "hwir");
        StudioGraphSnapshot dispatchGraph = new StudioGraphSnapshot(StudioContractVersions.Graph, "snapshot-1",
            "top", "Dispatch fixture", [], [], Trust: StudioDocumentTrust.StructuralOnly);
        StudioWorkspaceSession dispatchWorkspace = new StudioWorkspaceSession(
            Path.Combine(Path.GetTempPath(), "dispatch-fixture", "cwstudio.project.json"),
            dispatchProject, dispatchGraph, [], null, null, null, null, [],
            ImmediateDispatchReceipt: dispatchReceipt);
        StudioProjectManifest powerProject = dispatchProject with
        {
            ProjectId = CsrCandidateRunReceiptReader.IsSupportedProject("hybridcpu-power-control-csr")
                ? "hybridcpu-power-control-csr" : "unsupported"
        };
        StudioGraphSnapshot runGraph = new StudioGraphSnapshot(StudioContractVersions.Graph, "run-hwir-snapshot",
            "power_top", "Producer run HWIR", [new StudioGraphNode("n1", "top \u202Einstance\u0001",
                StudioGraphNodeKind.Module)], [new StudioGraphEdge("e1", "n1", "n1",
                StudioGraphEdgeKind.Instantiates)], Trust: StudioDocumentTrust.StructuralOnly);
        StudioWorkspaceSession runHwirWorkspace = dispatchWorkspace with
        {
            Project = powerProject,
            CsrCandidateRunHwir = new StudioCsrCandidateRunHwir("power-control-run-hwir",
                new('9', 64), runGraph, true)
        };
        CsrAccessReceiptPanel.RunHwirView? runHwirView = CsrAccessReceiptPanel.ProjectRunHwir(runHwirWorkspace);
        Check(runHwirView is { ArtifactId: "power-control-run-hwir", NodeCount: 1,
                  EdgeCount: 1, TopModuleMatches: true },
            "power-control producer run-HWIR remains separately projected from exact workspace snapshot");
        Check(runHwirView is not null && !runHwirView.Nodes[0].Contains('\u202E') &&
              !runHwirView.Nodes[0].Contains('\u0001'),
            "producer graph labels strip bidi and control characters before display");
        Check(CsrAccessReceiptPanel.ProjectRunHwir(runHwirWorkspace with
                  { Project = powerProject with { ProjectId = "unsupported-project" } }) is null &&
              CsrAccessReceiptPanel.ProjectRunHwir(runHwirWorkspace with { CsrCandidateRunHwir = null }) is null,
            "producer run-HWIR projection rejects unsupported project and missing snapshot");
        IReadOnlyList<ProducerRunReceiptRow> dispatchRows =
            ProducerRunReceiptProjection.Build(dispatchWorkspace, null);
        Check(dispatchRows.Count == 1 && dispatchRows[0].Details.Any(line => line.Contains("359488", StringComparison.Ordinal)) &&
              dispatchRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)),
            "exact-project immediate-dispatch summary displays producer counts and trust boundary");
        Check(!dispatchRows.SelectMany(row => row.Details).Any(line => line.Contains("fixture\\cwstudio", StringComparison.OrdinalIgnoreCase)),
            "producer receipt summary never displays project absolute paths");
        Check(ProducerRunReceiptProjection.Build(dispatchWorkspace, "stale snapshot")
                  .Single().Title.Contains("STALE", StringComparison.Ordinal),
            "stale workspace suppresses current producer receipt presentation");
        Check(ProducerRunReceiptProjection.Build(dispatchWorkspace with
                  { Project = dispatchProject with { ProjectId = "unrecognized-project" } }, null).Count == 0,
            "receipt summary projection requires the exact supported producer project ID");
        StudioProjectManifest schedulerProject = dispatchProject with { ProjectId = SchedulerRunEvidenceReceiptReader.SupportedProjectId };
        StudioWorkspaceSession schedulerWorkspace = dispatchWorkspace with
        {
            Project = schedulerProject,
            SchedulerRunEvidenceReceipt = new StudioSchedulerRunEvidenceReceipt(new('E', 64), "PASS", "PASS", 521,
                "PASS", 264, 13, "UNQUALIFIED")
        };
        Check(ProducerRunReceiptProjection.Build(schedulerWorkspace, null).Single().Details.Any(line =>
                line.Contains("compile.log is unbound", StringComparison.Ordinal)),
            "scheduler receipt presentation preserves the unbound compile.log caveat");
        StudioProjectManifest cycleCounterProject = dispatchProject with
            { ProjectId = SchedulerCycleCounterReceiptReader.SupportedProjectId };
        StudioWorkspaceSession cycleCounterWorkspace = dispatchWorkspace with
        {
            Project = cycleCounterProject,
            SchedulerCycleCounterReceipt = new StudioSchedulerCycleCounterReceipt(new('A', 64),
                "candidate-structural-only (producer-reported)", new('B', 64), new('C', 64), new('D', 40),
                4, 64, new('E', 64), new('F', 64), "Icarus Verilog 12.0", new('1', 64), new('2', 64),
                1028, 736, 11, 736, 32768, new('3', 64),
                ["no full scheduler or Processor claim"], "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> cycleCounterRows = ProducerRunReceiptProjection.Build(cycleCounterWorkspace, null);
        Check(cycleCounterRows.Single().Details.Any(line => line.Contains("not independently authenticated", StringComparison.Ordinal)) &&
              cycleCounterRows.Single().Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)),
            "scheduler cycle-counter summary labels source claims and leaves formal status unqualified");
        StudioProjectManifest stageflowProject = dispatchProject with
            { ProjectId = StageflowCsrSemanticsReceiptReader.SupportedProjectId };
        StudioWorkspaceSession stageflowWorkspace = dispatchWorkspace with
        {
            Project = stageflowProject,
            StageflowCsrSemanticsReceipt = new StudioStageflowCsrSemanticsReceipt(new('A', 64), "passed",
                3360, 40, 42, 8, 5, 2, 24, "UNQUALIFIED", new('B', 64), new('C', 64), new('D', 64))
        };
        IReadOnlyList<ProducerRunReceiptRow> stageflowRows =
            ProducerRunReceiptProjection.Build(stageflowWorkspace, null);
        Check(stageflowRows.Single().Details.Any(line => line.Contains("3360", StringComparison.Ordinal)) &&
              stageflowRows.Single().Details.Any(line => line.Contains("excludes RTL, clock/reset and Golden equivalence", StringComparison.Ordinal)) &&
              stageflowRows.Single().Details.Any(line => line.Contains("StructuralOnly · Formal NotRun", StringComparison.Ordinal)),
            "StageFlow CSR semantics summary preserves producer scope and non-proof status");
        Check(ProducerRunReceiptProjection.Build(stageflowWorkspace, "stale snapshot").Single().Title
                  .Contains("STALE", StringComparison.Ordinal),
            "stale StageFlow workspace suppresses captured receipt presentation");
        StudioProjectManifest smtProject = dispatchProject with { ProjectId = SmtRankTailReceiptReader.SupportedProjectId };
        StudioWorkspaceSession smtWorkspace = dispatchWorkspace with
        {
            Project = smtProject,
            SmtRankTailReceipts = new StudioSmtRankTailReceiptSummary(new('F', 64), new('1', 64),
                33_554_432, 131_072, 6, "UNQUALIFIED")
        };
        Check(ProducerRunReceiptProjection.Build(smtWorkspace, null).Single().Details.Any(line =>
                line.Contains("no C#↔HWIR↔RTL", StringComparison.Ordinal)),
            "SMT rank-tail UI explicitly rejects equivalence interpretation");
        StudioProjectManifest smtCollectedProject = dispatchProject with { ProjectId = SmtRankCollectedCrosscheckReader.SupportedProjectId };
        StudioWorkspaceSession smtCollectedWorkspace = dispatchWorkspace with
        {
            Project = smtCollectedProject,
            SmtRankCollectedCrosscheck = new StudioSmtRankCollectedCrosscheck(new('A', 64), 4761,
                "separately coded oracle", "passed", "bounded sampled inputs", "UNQUALIFIED")
        };
        IReadOnlyList<ProducerRunReceiptRow> smtCollectedRows =
            ProducerRunReceiptProjection.Build(smtCollectedWorkspace, null);
        Check(smtCollectedRows.Single().Details.Any(line => line.Contains("Producer-reported vectors: 4761", StringComparison.Ordinal)) &&
              smtCollectedRows.Single().Details.Any(line => line.Contains("does not authenticate source", StringComparison.Ordinal)) &&
              !string.Join("\n", smtCollectedRows.Single().Details).Contains("C:\\", StringComparison.Ordinal),
            "SMT rank-collected UI labels producer cross-check unqualified, rejects proof, and omits source paths");
        Check(ProducerRunReceiptProjection.Build(smtCollectedWorkspace with { SmtRankCollectedCrosscheck = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase),
            "missing SMT rank-collected cross-check summary remains an unavailable read-only fallback");
        StudioProjectManifest storageEventProject = dispatchProject with { ProjectId = CsrStorageEventCrosscheckReader.SupportedProjectId };
        StudioWorkspaceSession storageEventWorkspace = dispatchWorkspace with
        {
            Project = storageEventProject,
            CsrStorageEventCrosscheck = new StudioCsrStorageEventCrosscheck(new('B', 64), "passed",
                "independent HWIR interpreter vs separately coded CsrFile dictionary/policy oracle",
                3360, 40, 42, 8, 5, 2, 24,
                "passed for body gate, pipeline enable, abstract reservation success/failure and ulong wrap boundary",
                "combinational one-event outputs and next-value muxes; no reservation timing, exception runtime, physical memory, clock, reset, RTL or Golden equivalence",
                "UNQUALIFIED")
        };
        IReadOnlyList<ProducerRunReceiptRow> storageEventRows =
            ProducerRunReceiptProjection.Build(storageEventWorkspace, null);
        Check(storageEventRows.Single().Details.Any(line => line.Contains("3360", StringComparison.Ordinal)) &&
              storageEventRows.Single().Details.Any(line => line.Contains("no reservation timing", StringComparison.Ordinal)) &&
              storageEventRows.Single().Details.Any(line => line.Contains("StructuralOnly · Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", storageEventRows.Single().Details).Contains("C:\\", StringComparison.Ordinal),
            "CSR storage-event summary shows bounded producer scope without paths or proof claims");
        Check(ProducerRunReceiptProjection.Build(storageEventWorkspace with { CsrStorageEventCrosscheck = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(storageEventWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale CSR storage-event cross-check is not presented as current evidence");
        StudioProjectManifest pipelineMemoryProject = dispatchProject with
            { ProjectId = PipelineMemoryStepReceiptReader.SupportedProjectId };
        StudioWorkspaceSession pipelineMemoryWorkspace = dispatchWorkspace with
        {
            Project = pipelineMemoryProject,
            PipelineMemoryStepReceipts = new StudioPipelineMemoryStepReceipts(
                new('A', 64), new('B', 64), new('C', 64), "candidateOnly",
                "candidate-rtl-simulated-unqualified", "PASS (producer-reported)", new('D', 64),
                new('E', 64), new('F', 64), new('1', 64), new('2', 64), new('3', 64),
                3, 400, 400, 200, 29, 1, 1, 1, 1,
                ["no physical clocks, reset, or RAM ports", "no CPU or Golden equivalence"],
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> pipelineMemoryRows =
            ProducerRunReceiptProjection.Build(pipelineMemoryWorkspace, null);
        Check(pipelineMemoryRows.Count == 1 &&
              pipelineMemoryRows[0].Title.Contains("Pipeline memory-step", StringComparison.Ordinal) &&
              pipelineMemoryRows[0].Details.Any(line => line.Contains("PASS · producer-reported only", StringComparison.Ordinal)) &&
              pipelineMemoryRows[0].Details.Any(line => line.Contains("semantic metadata, not the manifest SHA", StringComparison.Ordinal)) &&
              pipelineMemoryRows[0].Details.Any(line => line.Contains("StructuralOnly · Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", pipelineMemoryRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "pipeline memory-step UI labels evaluator PASS unqualified, separates HWIR semantic digest, and omits paths");
        Check(ProducerRunReceiptProjection.Build(pipelineMemoryWorkspace with { PipelineMemoryStepReceipts = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(pipelineMemoryWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale pipeline memory-step receipt summary is suppressed");
        StudioProjectManifest assistRankedProject = dispatchProject with
            { ProjectId = AssistRankedCandidateChainReader.SupportedProjectId };
        StudioWorkspaceSession assistRankedWorkspace = dispatchWorkspace with
        {
            Project = assistRankedProject,
            AssistRankedCandidateChain = new StudioAssistRankedCandidateChain(
                new('A', 64), new('B', 64), new('C', 64), "passed (producer-reported)",
                "IndependentCombinationalDifferential (producer-reported)",
                "generated-independent-executor-expected-values (producer-reported)", "UNQUALIFIED",
                new('D', 64), new('E', 64), new('F', 64), new('1', 64), new('2', 64), new('3', 64),
                38, 6, 32, 134, 5092, [1, 0, 0, 0],
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> assistRankedRows =
            ProducerRunReceiptProjection.Build(assistRankedWorkspace, null);
        Check(assistRankedRows.Count == 1 &&
              assistRankedRows[0].Title.Contains("Assist-ranked", StringComparison.Ordinal) &&
              assistRankedRows[0].Details.Any(line => line.Contains("IndependentCombinationalDifferential", StringComparison.Ordinal) &&
                  line.Contains("not an attestation", StringComparison.Ordinal)) &&
              assistRankedRows[0].Details.Any(line => line.Contains("generated expected values", StringComparison.Ordinal) &&
                  line.Contains("producer-reported only", StringComparison.Ordinal)) &&
              assistRankedRows[0].Details.Any(line => line.Contains("rank0=1", StringComparison.Ordinal)) &&
              assistRankedRows[0].Details.Any(line => line.Contains("Attempt HWIR/MLIR/RTL", StringComparison.Ordinal)) &&
              assistRankedRows[0].Details.Any(line => line.Contains("StructuralOnly · Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", assistRankedRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "assist-ranked UI keeps differential claims unqualified, lists bound outputs, and omits paths");
        Check(ProducerRunReceiptProjection.Build(assistRankedWorkspace with { AssistRankedCandidateChain = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(assistRankedWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale assist-ranked receipt summary is suppressed");
        StudioWorkspaceSession assistReservationWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = AssistReservationReader.SupportedProjectId },
            AssistReservation = new StudioAssistReservationSummary(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64), new('F', 64),
                24192, 11, "passed (producer-reported)", "passed (producer-reported)",
                "Combinational sampled-state projection; no Golden equivalence or cycle/reset validation.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> assistReservationRows =
            ProducerRunReceiptProjection.Build(assistReservationWorkspace, null);
        Check(assistReservationRows.Count == 1 &&
              assistReservationRows[0].Title.Contains("Assist reservation", StringComparison.Ordinal),
            "assist-reservation UI shows an exact-project receipt row");
        Check(assistReservationRows[0].Details.Any(line => line.Contains("24192 semantic vectors", StringComparison.Ordinal) &&
                  line.Contains("11 directed RTL scenarios", StringComparison.Ordinal)),
            "assist-reservation UI labels producer-reported sample counts");
        Check(assistReservationRows[0].Details.Any(line => line.Contains("Testbench is manifest-pinned but not receipt-linked", StringComparison.OrdinalIgnoreCase)) &&
              assistReservationRows[0].Details.Any(line => line.Contains("Tool hashes and source pins", StringComparison.Ordinal)),
            "assist-reservation UI distinguishes manifest links from source/tool claims");
        Check(assistReservationRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", assistReservationRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "assist-reservation UI preserves unqualified limits and omits paths");
        Check(ProducerRunReceiptProjection.Build(assistReservationWorkspace with { AssistReservation = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(assistReservationWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale assist-reservation receipt summary is suppressed");
        StudioWorkspaceSession assistAttemptChainWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = AssistAttemptChainReader.SupportedProjectId },
            AssistAttemptChain = new StudioAssistAttemptChainSummary(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64),
                4096, 4108, 12, "passed (producer-reported)", "StructuralOnly",
                "Source-pinned sampled-input attempt control; no Golden equivalence.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> assistAttemptChainRows =
            ProducerRunReceiptProjection.Build(assistAttemptChainWorkspace, null);
        Check(assistAttemptChainRows.Count == 1 &&
              assistAttemptChainRows[0].Details.Any(line => line.Contains("4096 vectors", StringComparison.Ordinal) &&
                  line.Contains("4108 semantic vectors including 12 directed cases", StringComparison.Ordinal)),
            "assist-attempt-chain UI keeps semantic and RTL counts distinct");
        Check(assistAttemptChainRows[0].Details.Any(line => line.Contains("VCD was not emitted", StringComparison.Ordinal)) &&
              assistAttemptChainRows[0].Details.Any(line => line.Contains("not an attestation", StringComparison.Ordinal)) &&
              assistAttemptChainRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", assistAttemptChainRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "assist-attempt-chain UI preserves evidence limits and omits paths");
        Check(ProducerRunReceiptProjection.Build(assistAttemptChainWorkspace with { AssistAttemptChain = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(assistAttemptChainWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale assist-attempt-chain summary is suppressed");
        StudioWorkspaceSession stageBLaneWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = StageBLaneReader.SupportedProjectId },
            StageBLane = new StudioStageBLaneSummary(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64),
                74744, 65536, 5120, 7, "passed (producer-reported)", "passed (producer-reported)",
                "Combinational lane materialization; no scheduler state commit or Golden equivalence.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> stageBLaneRows =
            ProducerRunReceiptProjection.Build(stageBLaneWorkspace, null);
        Check(stageBLaneRows.Count == 1 &&
              stageBLaneRows[0].Details.Any(line => line.Contains("74744 vectors", StringComparison.Ordinal) &&
                  line.Contains("exhaustive lane-6 masks: 65536", StringComparison.Ordinal) &&
                  line.Contains("replay chooser cases: 5120", StringComparison.Ordinal) &&
                  line.Contains("directed RTL scenarios: 7", StringComparison.Ordinal)),
            "stage-B lane UI labels bounded producer-reported counts");
        Check(stageBLaneRows[0].Details.Any(line => line.Contains("scheduler state mutation/commit", StringComparison.Ordinal)) &&
              stageBLaneRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", stageBLaneRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "stage-B lane UI preserves scope limits and omits paths");
        Check(ProducerRunReceiptProjection.Build(stageBLaneWorkspace with { StageBLane = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(stageBLaneWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale stage-B lane summary is suppressed");
        StudioWorkspaceSession smtAssistWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = SmtAssistRankReachabilityReader.SupportedProjectId },
            SmtAssistRankReachability = new StudioSmtAssistRankReachabilitySummary(
                new('A', 64), 396, "passed (producer-reported)",
                "separately coded Assist entry/quota/owner-guard equation",
                "three early returns and AssistBundleQuota=1; prior rank commit bits are abstract inputs; candidate admission outcomes are not modeled",
                "UNQUALIFIED; StructuralOnly; Formal NotRun; no solver or proof")
        };
        IReadOnlyList<ProducerRunReceiptRow> smtAssistRows =
            ProducerRunReceiptProjection.Build(smtAssistWorkspace, null);
        Check(smtAssistRows.Count == 1 &&
              smtAssistRows[0].Details.Any(line => line.Contains("396", StringComparison.Ordinal) &&
                  line.Contains("receipt SHA-256", StringComparison.Ordinal)) &&
              smtAssistRows[0].Details.Any(line => line.Contains("No SMT solver executable, run log or solver result", StringComparison.Ordinal)) &&
              smtAssistRows[0].Details.Any(line => line.Contains("not inspected or displayed", StringComparison.Ordinal)) &&
              smtAssistRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", smtAssistRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "SMT Assist UI shows only manifest-bound crosscheck and hides source paths");
        Check(ProducerRunReceiptProjection.Build(smtAssistWorkspace with { SmtAssistRankReachability = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(smtAssistWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale SMT Assist crosscheck is suppressed");
        StudioWorkspaceSession consumedSlotsWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = ConsumedDecodedBundleSlotsReader.SupportedProjectId },
            ConsumedDecodedBundleSlots = new StudioConsumedDecodedBundleSlotsSummary(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64), new('F', 64),
                4240, 3, 9, 5, "RTL_SIMULATION_PASS_SOURCE_FACTS_ONLY",
                "Icarus comparison against dynamically compiled Roslyn-extracted Processor methods; zero-output mutant detected.",
                "Packet lanes and current foreground transport descriptors are independent inputs, not proven to share one live cycle.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> consumedSlotsRows =
            ProducerRunReceiptProjection.Build(consumedSlotsWorkspace, null);
        Check(consumedSlotsRows.Count == 1 &&
              consumedSlotsRows[0].Title.Contains("Consumed decoded-bundle slots", StringComparison.Ordinal) &&
              consumedSlotsRows[0].Details.Any(line => line.Contains("4240", StringComparison.Ordinal) &&
                  line.Contains("producer-reported", StringComparison.OrdinalIgnoreCase)) &&
              consumedSlotsRows[0].Details.Any(line => line.Contains("3 of 12", StringComparison.Ordinal) &&
                  line.Contains("producer declarations only", StringComparison.Ordinal)),
            "consumed-slots UI labels producer status and only the manifest-bound receipt hashes");
        Check(consumedSlotsRows[0].Details.Any(line => line.Contains("not source-byte attestation", StringComparison.Ordinal)) &&
              consumedSlotsRows[0].Details.Any(line => line.Contains("differs from preview-file SHA", StringComparison.Ordinal)) &&
              consumedSlotsRows[0].Details.Any(line => line.Contains("share one live Processor cycle", StringComparison.Ordinal)) &&
              consumedSlotsRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", consumedSlotsRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "consumed-slots UI preserves fact-boundary and HWIR digest caveats without paths");
        Check(ProducerRunReceiptProjection.Build(consumedSlotsWorkspace with { ConsumedDecodedBundleSlots = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(consumedSlotsWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale consumed-slots receipt is suppressed");
        StudioWorkspaceSession pageFaultWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = PageFaultDeliveryRtlReceiptReader.SupportedProjectId },
            PageFaultDeliveryRtlReceipt = new StudioPageFaultDeliveryRtlReceipt(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64),
                6, 3, "PASS (producer-reported)", "DETECTED (producer-reported)",
                "Icarus Verilog 14.0-devel", "Icarus vvp 14.0-devel",
                "Combinational delivery branch projection after a source-resolved winner; helper/runtime facts only.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> pageFaultRows =
            ProducerRunReceiptProjection.Build(pageFaultWorkspace, null);
        Check(pageFaultRows.Count == 1 &&
              pageFaultRows[0].Title.Contains("Page-fault delivery RTL check", StringComparison.Ordinal) &&
              pageFaultRows[0].Details.Any(line => line.Contains("6 total", StringComparison.Ordinal) &&
                  line.Contains("3 runtime-derived", StringComparison.Ordinal)) &&
              pageFaultRows[0].Details.Any(line => line.Contains(" · RTL:", StringComparison.Ordinal) &&
                  line.Contains("vectors:", StringComparison.Ordinal) && line.Contains("MLIR:", StringComparison.Ordinal)),
            "page-fault delivery UI exposes bounded producer claims and manifest-linked receipts");
        Check(pageFaultRows[0].Details.Any(line => line.Contains("excludes arbitration", StringComparison.Ordinal)) &&
              pageFaultRows[0].Details.Any(line => line.Contains("runtime-comparison", StringComparison.Ordinal) &&
                  line.Contains("excluded", StringComparison.Ordinal)) &&
              pageFaultRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", pageFaultRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "page-fault delivery UI preserves scope and excludes path-bearing sibling artifacts");
        Check(ProducerRunReceiptProjection.Build(pageFaultWorkspace with { PageFaultDeliveryRtlReceipt = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(pageFaultWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale page-fault delivery receipt is suppressed");
        StudioWorkspaceSession stageAwareWinnerWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = StageAwareFaultWinnerRtlReceiptReader.SupportedProjectId },
            StageAwareFaultWinnerRtlReceipt = new StudioStageAwareFaultWinnerRtlReceipt(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64),
                268, 3, "PASS (producer-reported)", "DETECTED (producer-reported)",
                "Icarus Verilog 14.0-devel", "Icarus vvp 14.0-devel",
                "Combinational stage winner arbitration from materialized lane facts. No clock/reset/stall/replay or downstream trap equivalence.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> stageAwareWinnerRows =
            ProducerRunReceiptProjection.Build(stageAwareWinnerWorkspace, null);
        Check(stageAwareWinnerRows.Count == 1 &&
              stageAwareWinnerRows[0].Title.Contains("Stage-aware fault-winner RTL check", StringComparison.Ordinal) &&
              stageAwareWinnerRows[0].Details.Any(line => line.Contains("268 total", StringComparison.Ordinal) &&
                  line.Contains("3 runtime-derived", StringComparison.Ordinal)) &&
              stageAwareWinnerRows[0].Details.Any(line => line.Contains(" · RTL:", StringComparison.Ordinal) &&
                  line.Contains("vectors:", StringComparison.Ordinal) && line.Contains("MLIR:", StringComparison.Ordinal)),
            "stage-aware winner UI exposes bounded producer claims and manifest-linked receipts");
        Check(stageAwareWinnerRows[0].Details.Any(line => line.Contains("excludes clock", StringComparison.Ordinal)) &&
              stageAwareWinnerRows[0].Details.Any(line => line.Contains("Captured sources", StringComparison.Ordinal) &&
                  line.Contains("excluded", StringComparison.Ordinal)) &&
              stageAwareWinnerRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", stageAwareWinnerRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "stage-aware winner UI preserves scope and excludes source paths and mutant claims");
        Check(ProducerRunReceiptProjection.Build(stageAwareWinnerWorkspace with { StageAwareFaultWinnerRtlReceipt = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(stageAwareWinnerWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale stage-aware winner receipt is suppressed");
        StudioWorkspaceSession trapEntryWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = TrapEntryRetireRtlReceiptReader.SupportedProjectId },
            TrapEntryRetireRtlReceipt = new StudioTrapEntryRetireRtlReceipt(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), "PASS_VECTOR_CHECK",
                "CombinationalProjectionOnly", "processor_trap_entry_retire_projection", 4, 0,
                "Combinational trap-entry projection; no pipeline retirement or sequential equivalence.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> trapEntryRows =
            ProducerRunReceiptProjection.Build(trapEntryWorkspace, null);
        Check(trapEntryRows.Count == 1 &&
              trapEntryRows[0].Title.Contains("Trap-entry/retire combinational RTL check", StringComparison.Ordinal) &&
              trapEntryRows[0].Details.Any(line => line.Contains("PASS_VECTOR_CHECK", StringComparison.Ordinal) &&
                  line.Contains("CombinationalProjectionOnly", StringComparison.Ordinal)) &&
              trapEntryRows[0].Details.Any(line => line.StartsWith("Producer-reported rows: 4 · mismatches: 0",
                  StringComparison.Ordinal)),
            "trap-entry/retire UI labels the four-row producer claim and its combinational claim level");
        Check(trapEntryRows[0].Details.Any(line => line.Contains("receipt:", StringComparison.Ordinal) &&
                  line.Contains("SystemVerilog input:", StringComparison.Ordinal) &&
                  line.Contains("MLIR input:", StringComparison.Ordinal) && line.Contains("vectors input:", StringComparison.Ordinal)) &&
              trapEntryRows[0].Details.Any(line => line.Contains("Source pins, tool paths", StringComparison.Ordinal)) &&
              trapEntryRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", trapEntryRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "trap-entry/retire UI shows bound inputs and withholds path-bearing source/tool/runtime claims");
        Check(ProducerRunReceiptProjection.Build(trapEntryWorkspace with { TrapEntryRetireRtlReceipt = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(trapEntryWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale trap-entry/retire receipt is suppressed");
        StudioWorkspaceSession schedulerTdmWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = SchedulerTdmPhaseReceiptReader.SupportedProjectId },
            SchedulerTdmPhaseReceipt = new StudioSchedulerTdmPhaseReceipt(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64), new('F', 64), new('1', 64),
                "candidate-structural-only", "phase scope", 1028, 736, 8, 5, 3, 736,
                "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> schedulerTdmRows =
            ProducerRunReceiptProjection.Build(schedulerTdmWorkspace, null);
        Check(schedulerTdmRows.Count == 1 &&
              schedulerTdmRows[0].Title.Contains("Scheduler TDM phase simulation", StringComparison.Ordinal) &&
              schedulerTdmRows[0].Details.Any(line => line.Contains("1028 attempts", StringComparison.Ordinal) &&
                  line.Contains("736 accepted", StringComparison.Ordinal) && line.Contains("5 forced", StringComparison.Ordinal)) &&
              schedulerTdmRows[0].Details.Any(line => line.Contains("Manifest-bound SHA-256", StringComparison.Ordinal) &&
                  line.Contains("testbench", StringComparison.Ordinal) && line.Contains("simulation log", StringComparison.Ordinal)),
            "scheduler TDM UI shows bounded candidate counts and manifest-bound publication artifacts");
        Check(schedulerTdmRows[0].Details.Any(line => line.Contains("not manifest-bound", StringComparison.Ordinal)) &&
              schedulerTdmRows[0].Details.Any(line => line.Contains("C#-to-RTL", StringComparison.Ordinal)) &&
              schedulerTdmRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", schedulerTdmRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "scheduler TDM UI preserves source-hash and equivalence limits without paths");
        Check(ProducerRunReceiptProjection.Build(schedulerTdmWorkspace with { SchedulerTdmPhaseReceipt = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(schedulerTdmWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale scheduler TDM receipt is suppressed");
        StudioWorkspaceSession legacyRankWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = SchedulerTdmLegacyRankReceiptReader.SupportedProjectId },
            SchedulerTdmLegacyRankReceipt = new StudioSchedulerTdmLegacyRankReceipt(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64), new('F', 64),
                new('G', 64), new('H', 64), new('I', 64), "candidate-structural-only", "candidate scope",
                ["Pipelined FSP dynamic gate", "boundary guard dynamic gate",
                    "smt_port_valid_mask & smt_port_nonnull_mask: per-VT ready port predicate",
                    "eligible_virtual_thread_mask & 0x0f: four-way runnable normalization; visible-ready intersection and background bits derived in HWIR"],
                ["forceTdm=0: [0,1,2,3]", "forceTdm=1: [1,2,3,0]", "selected only in CreditFairnessEnabled=false branch"],
                1028, 736, 6, 1, 1, 736, "UNQUALIFIED; StructuralOnly; Formal NotRun")
        };
        IReadOnlyList<ProducerRunReceiptRow> legacyRankRows =
            ProducerRunReceiptProjection.Build(legacyRankWorkspace, null);
        Check(legacyRankRows.Count == 1 &&
              legacyRankRows[0].Title.Contains("Scheduler TDM legacy rank", StringComparison.Ordinal) &&
              legacyRankRows[0].Details.Any(line => line.Contains("6 phase hits", StringComparison.Ordinal) &&
                  line.Contains("1 forced", StringComparison.Ordinal) && line.Contains("1 legacy rotations", StringComparison.Ordinal)) &&
              legacyRankRows[0].Details.Any(line => line.Contains("Manifest-bound SHA-256", StringComparison.Ordinal) &&
                  line.Contains("RTL", StringComparison.Ordinal) && line.Contains("testbench", StringComparison.Ordinal)),
            "scheduler TDM legacy-rank UI shows producer counts and manifest-bound outputs");
        Check(legacyRankRows[0].Details.Any(line => line.Contains("selected only in CreditFairnessEnabled=false", StringComparison.Ordinal)) &&
              legacyRankRows[0].Details.Any(line => line.Contains("not manifest-bound", StringComparison.Ordinal)) &&
              legacyRankRows[0].Details.Any(line => line.Contains("ready-mask construction", StringComparison.Ordinal)) &&
              legacyRankRows[0].Details.Any(line => line.Contains("smt_port_valid_mask", StringComparison.Ordinal) &&
                  line.Contains("0x0f", StringComparison.Ordinal)) &&
              legacyRankRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", legacyRankRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "scheduler TDM legacy-rank UI preserves unbound source/logic claims without paths");
        Check(ProducerRunReceiptProjection.Build(legacyRankWorkspace with { SchedulerTdmLegacyRankReceipt = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(legacyRankWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale scheduler TDM legacy-rank receipt is suppressed");
        StudioWorkspaceSession smtLegalityWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = SmtLegalityGuardPlaneCrosscheckReader.SupportedProjectId },
            SmtLegalityGuardPlaneCrosscheck = new StudioSmtLegalityGuardPlaneCrosscheck(
                new('A', 64), "passed", 12_288,
                "independently coded C# guard equations against evaluated HWIR",
                "boundary precedence; known-owner context mismatch; kernel/domain certificate behavior; replay-vs-structural certificate selection gates; certificate allow result is supplied input",
                "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported model crosscheck only.")
        };
        IReadOnlyList<ProducerRunReceiptRow> smtLegalityRows =
            ProducerRunReceiptProjection.Build(smtLegalityWorkspace, null);
        Check(smtLegalityRows.Count == 1 &&
              smtLegalityRows[0].Title.Contains("SMT legality guard plane", StringComparison.Ordinal) &&
              smtLegalityRows[0].Details.Any(line => line.Contains("12288", StringComparison.Ordinal)) &&
              smtLegalityRows[0].Details.Any(line => line.Contains("Manifest-bound receipt SHA-256", StringComparison.Ordinal)),
            "SMT legality guard-plane UI shows the receipt-bound producer crosscheck and vector count");
        Check(smtLegalityRows[0].Details.Any(line => line.Contains("certificate allow result is a supplied input", StringComparison.Ordinal)) &&
              smtLegalityRows[0].Details.Any(line => line.Contains("not establish C#-to-HWIR/RTL equivalence", StringComparison.Ordinal)) &&
              smtLegalityRows[0].Details.Any(line => line.Contains("source pins, source map and paths are excluded", StringComparison.Ordinal)) &&
              smtLegalityRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", smtLegalityRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "SMT legality guard-plane UI preserves supplied-input, no-equivalence and path limits");
        Check(ProducerRunReceiptProjection.Build(smtLegalityWorkspace with { SmtLegalityGuardPlaneCrosscheck = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(smtLegalityWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale SMT legality guard-plane crosscheck is suppressed");
        StudioWorkspaceSession smtDuplicateRetryWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = SmtDuplicateRetryCrosscheckReader.SupportedProjectId },
            SmtDuplicateRetryCrosscheck = new StudioSmtDuplicateRetryCrosscheck(
                new('A', 64), "passed", 256,
                "independent attempt-state equations over all boolean input combinations",
                "Fixed source-guarded TypedSlotEnabled branch; abstract class admission/lane outcomes; first commit clears candidate and makes duplicate skip; failure preserves candidate for retry; budget and rejection effects gated by reached attempt. Not full policy/temporal/RTL/Golden equivalence.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported abstract attempt-state crosscheck only; not full policy, temporal, RTL, Golden equivalence, or proof.")
        };
        IReadOnlyList<ProducerRunReceiptRow> smtDuplicateRetryRows =
            ProducerRunReceiptProjection.Build(smtDuplicateRetryWorkspace, null);
        Check(smtDuplicateRetryRows.Count == 1 &&
              smtDuplicateRetryRows[0].Title.Contains("SMT duplicate retry", StringComparison.Ordinal) &&
              smtDuplicateRetryRows[0].Details.Any(line => line.Contains("256", StringComparison.Ordinal)) &&
              smtDuplicateRetryRows[0].Details.Any(line => line.Contains("Manifest-bound receipt SHA-256", StringComparison.Ordinal)) &&
              smtDuplicateRetryRows[0].Details.Any(line => line.Contains("no output artifact digest links", StringComparison.Ordinal)),
            "SMT duplicate-retry UI shows the bounded producer claim and binds only the receipt");
        Check(string.Join("\n", smtDuplicateRetryRows[0].Details).Contains("not full policy", StringComparison.Ordinal) &&
              string.Join("\n", smtDuplicateRetryRows[0].Details).Contains("Formal NotRun", StringComparison.Ordinal) &&
              string.Join("\n", smtDuplicateRetryRows[0].Details).Contains("source map and paths are excluded", StringComparison.Ordinal) &&
              !string.Join("\n", smtDuplicateRetryRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "SMT duplicate-retry UI preserves scope limits and omits sibling paths");
        Check(ProducerRunReceiptProjection.Build(smtDuplicateRetryWorkspace with { SmtDuplicateRetryCrosscheck = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(smtDuplicateRetryWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale SMT duplicate-retry crosscheck is suppressed");
        StudioWorkspaceSession smtNominationRepeatWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = SmtNominationRepeatCandidateReader.SupportedProjectId },
            SmtNominationRepeatCandidate = new StudioSmtNominationRepeatCandidate(
                new('A', 64), "unqualified", 7,
                "VT-aware admission suppresses repeats after commit; legality and other state remain external.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported admission candidate only; legality and other state remain external; no RTL, temporal, or Golden equivalence or proof.")
        };
        IReadOnlyList<ProducerRunReceiptRow> smtNominationRepeatRows =
            ProducerRunReceiptProjection.Build(smtNominationRepeatWorkspace, null);
        Check(smtNominationRepeatRows.Count == 1 &&
              smtNominationRepeatRows[0].Title.Contains("SMT nomination repeat", StringComparison.Ordinal) &&
              smtNominationRepeatRows[0].Details.Any(line => line.Contains("7", StringComparison.Ordinal)) &&
              smtNominationRepeatRows[0].Details.Any(line => line.Contains("Manifest-bound receipt SHA-256", StringComparison.Ordinal)) &&
              smtNominationRepeatRows[0].Details.Any(line => line.Contains("No source, RTL, temporal or Golden equivalence", StringComparison.Ordinal)),
            "SMT nomination-repeat UI shows the bounded unqualified admission candidate");
        Check(string.Join("\n", smtNominationRepeatRows[0].Details).Contains("paths and digests omitted", StringComparison.Ordinal) &&
              string.Join("\n", smtNominationRepeatRows[0].Details).Contains("source-map artifacts are excluded", StringComparison.Ordinal) &&
              string.Join("\n", smtNominationRepeatRows[0].Details).Contains("Formal NotRun", StringComparison.Ordinal) &&
              !string.Join("\n", smtNominationRepeatRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "SMT nomination-repeat UI omits producer source paths and keeps trust limits");
        Check(ProducerRunReceiptProjection.Build(smtNominationRepeatWorkspace with { SmtNominationRepeatCandidate = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(smtNominationRepeatWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale SMT nomination-repeat candidate is suppressed");
        StudioWorkspaceSession typedSlotReceiptWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = TypedSlotFactsRunReceiptReader.SupportedProjectId },
            FormalRunCandidates = Array.Empty<StudioFormalRunCandidate>(),
            TypedSlotFactsRunReceipt = new StudioTypedSlotFactsRunReceipt(
                new('A', 64), "PASS", 12_002, 0,
                "Combinational source-bounded projection of typed slot bundle facts. Occupied/class/HardPinned facts are inputs; no lane allocation, admission, HardPinned lane-6 legality, state, clock/reset/stall/replay, scheduler, or CPU equivalence is claimed.",
                "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported simulation receipt only; no C#-to-HWIR/RTL or Golden equivalence or proof.")
        };
        IReadOnlyList<ProducerRunReceiptRow> typedSlotReceiptRows =
            ProducerRunReceiptProjection.Build(typedSlotReceiptWorkspace, null);
        Check(typedSlotReceiptRows.Count == 1 &&
              typedSlotReceiptRows[0].Title.Contains("Typed-slot facts", StringComparison.Ordinal) &&
              typedSlotReceiptRows[0].Details.Any(line => line.Contains("12002 compared vectors", StringComparison.Ordinal)) &&
              typedSlotReceiptRows[0].Details.Any(line => line.Contains("Studio did not run", StringComparison.Ordinal)) &&
              typedSlotReceiptRows[0].Details.Any(line => line.Contains("Manifest-bound receipt SHA-256", StringComparison.Ordinal)),
            "typed-slot receipt UI shows only bounded producer-reported simulation summary");
        Check(string.Join("\n", typedSlotReceiptRows[0].Details).Contains("No C#-to-HWIR/RTL", StringComparison.Ordinal) &&
              string.Join("\n", typedSlotReceiptRows[0].Details).Contains("paths, commands", StringComparison.Ordinal) &&
              string.Join("\n", typedSlotReceiptRows[0].Details).Contains("Formal NotRun", StringComparison.Ordinal) &&
              !string.Join("\n", typedSlotReceiptRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "typed-slot receipt UI excludes local commands and preserves no-equivalence limits");
        Check(ProducerRunReceiptProjection.Build(typedSlotReceiptWorkspace with { TypedSlotFactsRunReceipt = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(typedSlotReceiptWorkspace, "stale snapshot").Single()
                .Title.Contains("STALE", StringComparison.Ordinal),
            "missing or stale typed-slot receipt is suppressed");
        StudioWorkspaceSession composedPageFaultWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = PageFaultComposedRtlReceiptReader.SupportedProjectId },
            PageFaultComposedRtlReceipt = new StudioPageFaultComposedRtlReceipt(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64), new('F', 64),
                false, 298, 9, 3, "PASS (producer-reported)",
                "INCONSISTENT producer receipt: RTL digest does not match published RTL. UNQUALIFIED; StructuralOnly; Formal NotRun.")
        };
        IReadOnlyList<ProducerRunReceiptRow> composedPageFaultRows =
            ProducerRunReceiptProjection.Build(composedPageFaultWorkspace, null);
        Check(composedPageFaultRows.Count == 1 &&
              composedPageFaultRows[0].Title.Contains("Composed page-fault", StringComparison.Ordinal) &&
              composedPageFaultRows[0].Details.Any(line => line.Contains("298 total", StringComparison.Ordinal)) &&
              composedPageFaultRows[0].Details.Any(line => line.Contains("Manifest-bound SHA-256", StringComparison.Ordinal)),
            "composed page-fault UI shows bounded producer counts and independently pinned outputs");
        Check(string.Join("\n", composedPageFaultRows[0].Details).Contains("unbound", StringComparison.Ordinal) &&
              string.Join("\n", composedPageFaultRows[0].Details).Contains("inconsistent producer receipt", StringComparison.Ordinal) &&
              string.Join("\n", composedPageFaultRows[0].Details).Contains("no C#", StringComparison.OrdinalIgnoreCase) &&
              string.Join("\n", composedPageFaultRows[0].Details).Contains("Formal NotRun", StringComparison.Ordinal) &&
              !string.Join("\n", composedPageFaultRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "composed page-fault UI discloses RTL digest mismatch, no proof and no local paths");
        StudioPageFaultComposedRtlReceipt composedPageFaultV2 = composedPageFaultWorkspace.PageFaultComposedRtlReceipt! with
        {
            ReceiptSchema = PageFaultComposedRtlReceiptReader.CurrentReceiptSchema,
            CandidateRtlDigestMatchesArtifact = true,
            VectorsDigestMatchesArtifact = true,
            Qualification = "V2 receipt links exact candidate RTL and vectors bytes only; UNQUALIFIED; StructuralOnly; Formal NotRun."
        };
        IReadOnlyList<ProducerRunReceiptRow> composedPageFaultV2Rows = ProducerRunReceiptProjection.Build(
            composedPageFaultWorkspace with { PageFaultComposedRtlReceipt = composedPageFaultV2 }, null);
        string composedPageFaultV2Details = string.Join("\n", composedPageFaultV2Rows.Single().Details);
        Check(composedPageFaultV2Details.Contains(PageFaultComposedRtlReceiptReader.CurrentReceiptSchema, StringComparison.Ordinal) &&
              composedPageFaultV2Details.Contains("manifest-bound byte association", StringComparison.Ordinal) &&
              composedPageFaultV2Details.Contains("Receipt vectors digest matches published vector bytes: yes", StringComparison.Ordinal) &&
              composedPageFaultV2Details.Contains("bytes only", StringComparison.Ordinal) &&
              composedPageFaultV2Details.Contains("Formal NotRun", StringComparison.Ordinal) &&
              composedPageFaultV2Details.Contains("No C# ↔ HWIR ↔ RTL equivalence or proof is established", StringComparison.Ordinal),
            "composed page-fault v2 UI shows digest-bound bytes without promoting producer claims to proof");
        Check(ProducerRunReceiptProjection.Build(composedPageFaultWorkspace with { PageFaultComposedRtlReceipt = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(composedPageFaultWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale composed page-fault receipt is suppressed");
        StudioWorkspaceSession vectorSegmentWorkspace = dispatchWorkspace with
        {
            Project = dispatchProject with { ProjectId = VectorSegmentReadRtlReceiptReader.SupportedProjectId },
            VectorSegmentReadRtlReceipt = new StudioVectorSegmentReadRtlReceipt(
                new('A', 64), new('B', 64), new('C', 64), new('D', 64), new('E', 64), new('F', 64),
                new('1', 64), new('2', 64), "PASS_STRUCTURAL_LIFECYCLE_RTL_VS_INDEPENDENT_ORACLE", "producer comparison", 4096, 65, 70,
                "UNQUALIFIED; StructuralOnly; Formal NotRun. Not C#-to-RTL or Processor equivalence.")
        };
        IReadOnlyList<ProducerRunReceiptRow> vectorSegmentRows =
            ProducerRunReceiptProjection.Build(vectorSegmentWorkspace, null);
        Check(vectorSegmentRows.Count == 1 &&
              vectorSegmentRows[0].Title.Contains("Vector-segment lifecycle RTL", StringComparison.Ordinal) &&
              vectorSegmentRows[0].Details.Any(line => line.Contains("4096 vectors", StringComparison.Ordinal) &&
                  line.Contains("65 inputs", StringComparison.Ordinal) && line.Contains("70 outputs", StringComparison.Ordinal)) &&
              vectorSegmentRows[0].Details.Any(line => line.Contains("Manifest-bound SHA-256", StringComparison.Ordinal) &&
                  line.Contains("lifecycle HWIR", StringComparison.Ordinal) && line.Contains("testbench", StringComparison.Ordinal)),
            "vector-segment UI shows bounded producer dimensions and manifest-bound lifecycle outputs");
        Check(vectorSegmentRows[0].Details.Any(line => line.Contains("simulation-log hash", StringComparison.Ordinal) &&
                  line.Contains("not bound", StringComparison.Ordinal)) &&
              vectorSegmentRows[0].Details.Any(line => line.Contains("not displayed or followed", StringComparison.Ordinal)) &&
              vectorSegmentRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              !string.Join("\n", vectorSegmentRows[0].Details).Contains("C:\\", StringComparison.Ordinal),
            "vector-segment UI keeps unbound simulation metadata and path-bearing siblings outside the projection");
        Check(ProducerRunReceiptProjection.Build(vectorSegmentWorkspace with { VectorSegmentReadRtlReceipt = null }, null)
                .Single().Title.Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
              ProducerRunReceiptProjection.Build(vectorSegmentWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "missing or stale vector-segment receipt is suppressed");
        ProducerRunReceiptRow receiptA11yRow = assistRankedRows[0];
        Check(ProducerRunReceiptAccessibility.ExpanderName(1) ==
                  "Captured producer run receipts, data only, unqualified, 1 summaries" &&
              ProducerRunReceiptAccessibility.RowName(receiptA11yRow).Contains("Assist-ranked RTL differential receipt", StringComparison.Ordinal) &&
              ProducerRunReceiptAccessibility.RowName(receiptA11yRow).Contains("unqualified", StringComparison.Ordinal) &&
              ProducerRunReceiptAccessibility.RowName(receiptA11yRow).EndsWith(receiptA11yRow.Details.Count + " details", StringComparison.Ordinal) &&
              !ProducerRunReceiptAccessibility.RowName(receiptA11yRow).Contains("C:\\", StringComparison.Ordinal),
            "producer receipt expander and summaries expose bounded, path-free accessible names");
        StudioWorkspaceSession formalCandidateWorkspace = dispatchWorkspace with
        {
            FormalRunCandidates = [new StudioFormalRunCandidate("ext14-formal-sby-scope_1",
                new('C', 64), "sby", "1.0", "scope_1", "PASS", "ext14-004",
                new('D', 64), 1, "UNQUALIFIED · StructuralOnly · Formal NotRun")]
        };
        IReadOnlyList<ProducerRunReceiptRow> formalRows =
            ProducerRunReceiptProjection.Build(formalCandidateWorkspace, null);
        Check(formalRows.Count == 1 && formalRows[0].Title.Contains("SBY formal candidate", StringComparison.Ordinal) &&
              formalRows[0].Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)) &&
              formalRows[0].Details.Any(line => line.Contains("scope_1", StringComparison.Ordinal)),
            "formal candidate appears in Verification dashboard as scoped unqualified data");
        Check(ProducerRunReceiptProjection.Build(formalCandidateWorkspace, "stale snapshot").Single().Title
                .Contains("STALE", StringComparison.Ordinal),
            "stale formal candidate summary is suppressed");
        StudioProjectManifest vectorProject = dispatchProject with { ProjectId = VectorPodCsrReceiptReader.SupportedProjectId };
        StudioWorkspaceSession vectorWorkspace = dispatchWorkspace with
        {
            Project = vectorProject,
            VectorPodCsrReceipts = new StudioVectorPodCsrReceiptSummary(vectorProject.ProjectId, "csr-v3",
                new('2', 64), new('3', 64), new('4', 64), "PASS", "finite", "PASS", "PASS",
                12, 4, 3, 12, 7, 5, true, true, false, "UNQUALIFIED")
        };
        IReadOnlyList<ProducerRunReceiptRow> vectorRows = ProducerRunReceiptProjection.Build(vectorWorkspace, null);
        Check(vectorRows.Single().Details.Any(line => line.Contains("not independently authenticated", StringComparison.Ordinal)) &&
              vectorRows.Single().Details.Any(line => line.Contains("Formal NotRun", StringComparison.Ordinal)),
            "VectorPod UI labels producer claims unauthenticated and leaves formal NotRun");
        StudioWorkspaceSession legacyVectorWorkspace = dispatchWorkspace with
        {
            Project = vectorProject,
            LegacyVectorPodCsrReceipts = new StudioLegacyVectorPodCsrReceiptSummary(
                new('5', 64), new('6', 64), new('7', 64), 96, "PASS", 8, "v1-legacy", "UNQUALIFIED")
        };
        Check(ProducerRunReceiptProjection.Build(legacyVectorWorkspace, null).Single().Title
                  .Contains("Legacy VectorPod", StringComparison.Ordinal),
            "legacy VectorPod receipts remain a separate labeled UI projection");
        Check(VeribleLintPanelAutomationNames.All.Count == 10 &&
              VeribleLintPanelAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              VeribleLintPanelAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  VeribleLintPanelAutomationNames.All.Count,
            "Verible source, lint, formatting, cancellation and status controls have distinct automation names");
        Check(VeriblePanelCancellationStatus.Requested.Contains("waiting for the current Verible operation to stop", StringComparison.Ordinal) &&
              VeriblePanelCancellationStatus.Cancelled(VeriblePanelOperation.LintRecheck).Contains("current source was not reverified", StringComparison.Ordinal) &&
              VeriblePanelCancellationStatus.Cancelled(VeriblePanelOperation.LintRecheck).Contains("captured lint result remains", StringComparison.Ordinal) &&
              VeriblePanelCancellationStatus.Cancelled(VeriblePanelOperation.FormatRecheck).Contains("captured formatting preview remains", StringComparison.Ordinal) &&
              VeriblePanelCancellationStatus.Cancelled(VeriblePanelOperation.Lint).Contains("no new lint result was accepted", StringComparison.Ordinal) &&
              VeriblePanelCancellationStatus.Cancelled(VeriblePanelOperation.FormatPreview).Contains("source was not changed", StringComparison.Ordinal),
            "Verible cancellation reports request, prior captured result and unverified current source for rechecks");
        using (CancellationTokenSource veribleRecheck = new())
        using (CancellationTokenSource unrelatedVeribleOperation = new())
        {
            VeriblePanelCancellationState cancellation = new VeriblePanelCancellationState();
            cancellation.Request(veribleRecheck, VeriblePanelOperation.LintRecheck);
            bool unrelatedConsumed = cancellation.TryTakeCompletion(unrelatedVeribleOperation, out _);
            bool explicitCompleted = cancellation.TryTakeCompletion(veribleRecheck, out string recheckCompletion);
            bool replayed = cancellation.TryTakeCompletion(veribleRecheck, out _);
            cancellation.Request(veribleRecheck, VeriblePanelOperation.FormatRecheck);
            cancellation.Invalidate();
            bool propOrSourceChangeOverwritten = cancellation.TryTakeCompletion(veribleRecheck, out _);
            Check(!unrelatedConsumed && explicitCompleted && !replayed && !propOrSourceChangeOverwritten &&
                  recheckCompletion.Contains("captured lint result remains", StringComparison.Ordinal) &&
                  recheckCompletion.Contains("current source was not reverified", StringComparison.Ordinal),
                "Verible cancel completion is one-shot, exact-operation-bound and suppressed after source/host invalidation");
        }
        Check(WaveCruxCsvPanelAutomationNames.All.Count == 7 &&
              WaveCruxCsvPanelAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              WaveCruxCsvPanelAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  WaveCruxCsvPanelAutomationNames.All.Count,
            "WaveCrux CSV actions and status have complete unique AutomationNames");
        Check(InstallationReportPanelAutomationNames.All.Count == 14 &&
              InstallationReportPanelAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              InstallationReportPanelAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  InstallationReportPanelAutomationNames.All.Count,
            "installation profile, report, download metadata, setup actions, cancel and status controls have unique AutomationNames");
        string[] installationInspectionNames =
        [
            InstallationReportPanelAutomationNames.InspectConfigured("oss-cad-suite"),
            InstallationReportPanelAutomationNames.InspectConfigured("circt"),
            InstallationReportPanelAutomationNames.InspectDeclared("sby"),
            InstallationReportPanelAutomationNames.InspectDeclared("verible"),
            InstallationReportPanelAutomationNames.InspectGtkWaveCandidate("oss-cad-suite")
        ];
        Check(installationInspectionNames.Distinct(StringComparer.Ordinal).Count() == installationInspectionNames.Length &&
              installationInspectionNames.All(name => !name.Any(char.IsControl)) &&
              InstallationReportPanelAutomationNames.InspectDeclared("sby\nlaunch") ==
                  "Inspect declared executable for sby?launch without launching it" &&
              InstallationReportPanelAutomationNames.InspectConfigured("\u202E") ==
                  "Inspect configured unknown tool executable against its local SHA-256 pin",
            "dynamic installation inspection actions have unique tool context and neutralize unsafe ID characters");
        Check(PythonRuntimePanelStatus.CancellationRequested.Contains("waiting for the current Python metadata operation to stop", StringComparison.Ordinal) &&
              PythonRuntimePanelStatus.Cancelled(PythonRuntimePanelOperation.Inventory).Contains("no new byte snapshot was accepted", StringComparison.Ordinal) &&
              PythonRuntimePanelStatus.Cancelled(PythonRuntimePanelOperation.Recheck).Contains("existing snapshot was not refreshed", StringComparison.Ordinal) &&
              PythonRuntimePanelStatus.Cancelled(PythonRuntimePanelOperation.PackageMetadata).Contains("no new package observations were accepted", StringComparison.Ordinal) &&
              PythonRuntimePanelStatus.Cancelled(PythonRuntimePanelOperation.DeclarationReview).Contains("no new comparison was accepted", StringComparison.Ordinal),
            "Python runtime explicit cancellation reports request and operation-specific no-result status without implying stale/current state");
        using (CancellationTokenSource pythonRecheck = new())
        using (CancellationTokenSource unrelatedPythonOperation = new())
        {
            PythonRuntimePanelCancellationState cancellation = new PythonRuntimePanelCancellationState();
            cancellation.Request(pythonRecheck, PythonRuntimePanelOperation.Recheck);
            bool unrelatedConsumed = cancellation.TryTakeCompletion(unrelatedPythonOperation, out _);
            bool explicitCompleted = cancellation.TryTakeCompletion(pythonRecheck, out string recheckCompletion);
            bool explicitReplayed = cancellation.TryTakeCompletion(pythonRecheck, out _);
            cancellation.Request(pythonRecheck, PythonRuntimePanelOperation.Inventory);
            cancellation.Invalidate();
            bool selectionChangeOverwritten = cancellation.TryTakeCompletion(pythonRecheck, out _);
            Check(!unrelatedConsumed && explicitCompleted &&
                  recheckCompletion.Contains("existing snapshot was not refreshed", StringComparison.Ordinal) &&
                  !explicitReplayed && !selectionChangeOverwritten,
                "Python runtime cancellation completion is one-shot, operation-bound and suppressed after selection invalidation");
        }
        Check(YosysNetlistPanelAutomationNames.All.Count == 27 &&
              YosysNetlistPanelAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              YosysNetlistPanelAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  YosysNetlistPanelAutomationNames.All.Count,
            "Yosys install, blocked-run, netlist selection and structural lookup controls have unique AutomationNames");
        string localReadDenied = LocalReaderPanelUi.Failure(new UnauthorizedAccessException(
            @"Access to C:\private-user\restricted.rdl is denied."));
        string localReadIo = LocalReaderPanelUi.Failure(new FileNotFoundException(
            "Could not find file 'C:\\private-user\\missing.core'.", @"C:\private-user\missing.core"));
        string localPickerCom = LocalReaderPanelUi.Failure(new System.Runtime.InteropServices.COMException(
            "Picker failed for C:\\private-user\\restricted.rdl."));
        Check(!LocalReaderPanelUi.CanRead(false, null) && !LocalReaderPanelUi.CanRead(false, "  ") &&
              !LocalReaderPanelUi.CanRead(true, "C:\\tmp\\selected.core") &&
              LocalReaderPanelUi.CanRead(false, "C:\\tmp\\selected.core") &&
              LocalReaderPanelUi.SelectionPrompt("a local .core file").Contains("NotRun", StringComparison.Ordinal) &&
              LocalReaderPanelUi.SelectionPrompt("a saved PeakRDL dump").Contains("NotRun", StringComparison.Ordinal) &&
              LocalReaderPanelUi.SelectionPrompt("a local .rdl file").Contains("NotRun", StringComparison.Ordinal) &&
              localReadDenied.StartsWith("Blocked · The selected local file could not be accessed", StringComparison.Ordinal) &&
              !localReadDenied.Contains("private-user", StringComparison.Ordinal) && localReadDenied.Length <= 200 &&
              !localReadIo.Contains("private-user", StringComparison.Ordinal) &&
              !localPickerCom.Contains("private-user", StringComparison.Ordinal),
            "FuseSoC, PeakRDL and SystemRDL readers and pickers gate blank paths and redact access-denied, I/O and picker paths");
        Check(FuseSocCorePanelAutomationNames.All.Count == 10 &&
              FuseSocCorePanelAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              FuseSocCorePanelAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  FuseSocCorePanelAutomationNames.All.Count,
            "FuseSoC selected-file, text-read, recheck, cancellation and captured-text controls have unique AutomationNames");
        Check(BenderManifestPanelAutomationNames.All.Length == 10 &&
              BenderManifestPanelAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              BenderManifestPanelAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  BenderManifestPanelAutomationNames.All.Length,
            "Bender path, picker, inert text read, recheck, cancellation, status, observed path, digest, preview and truncation have unique AutomationNames");
        Check(EdalizeConfigPanelAutomationNames.All.Length == 10 &&
              EdalizeConfigPanelAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              EdalizeConfigPanelAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  EdalizeConfigPanelAutomationNames.All.Length,
            "Edalize path, picker, inert text read, recheck, cancellation, status, observed path, digest, preview and truncation have unique AutomationNames");
        Check(SystemRdlSourcePanelAutomationNames.All.Length == 9 &&
              SystemRdlSourcePanelAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              SystemRdlSourcePanelAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  SystemRdlSourcePanelAutomationNames.All.Length,
            "SystemRDL path, file choice, raw read, recheck, cancellation, status and bounded candidate output have unique AutomationNames");
        Check(PeakRdlDumpPanelAutomationNames.All.Length == 12 &&
              PeakRdlDumpPanelAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              PeakRdlDumpPanelAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  PeakRdlDumpPanelAutomationNames.All.Length,
            "PeakRDL dump path, actions, status, lookups, filters and result summaries have unique AutomationNames");
        Check(CsrAccessReceiptAutomationNames.All.Count == 12 &&
              CsrAccessReceiptAutomationNames.All.All(name => !string.IsNullOrWhiteSpace(name)) &&
              CsrAccessReceiptAutomationNames.All.Distinct(StringComparer.Ordinal).Count() ==
                  CsrAccessReceiptAutomationNames.All.Count,
            "CSR receipt availability, qualification, producer status and bounded run-HWIR sections have unique AutomationNames");
        try
        {
            using ToolCenterHostSession forbidden = ToolCenterHostSession.Create(null, "NO PROJECT");
            Check(false, "host cannot initialize from missing profile or missing workspace");
        }
        catch (InvalidOperationException)
        {
            Check(true, "host cannot initialize from missing profile or missing workspace");
        }
        failures += ToolCenterGraphvizHostSmoke.RunAsync(output).GetAwaiter().GetResult();
        output.WriteLine(failures == 0 ? "UX11 projection smoke: PASS" :
            "UX11 projection smoke: FAIL " + failures);
        return failures == 0 ? 0 : 1;
    }
}
