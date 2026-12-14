using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Safety;

// Synthetic, TEST-ONLY fixtures; never hardware evidence.
internal static class OverviewCapabilitiesSmoke
{
    public static int Run()
    {
        int count = 0;
        void Check(bool ok, string name)
        {
            count++;
            if (!ok) throw new InvalidOperationException("UXV2 P0 smoke: " + name);
        }

        foreach (bool hasProject in new[] { false, true })
        foreach (bool loading in new[] { false, true })
        {
            Check(CommandPaletteIndex.IsPresentationEnabled(StudioCommandId.RefreshPublication, hasProject, loading)
                == (hasProject && !loading), "refresh presentation matches project/load context");
            Check(CommandPaletteIndex.IsPresentationEnabled(StudioCommandId.CancelLoad, hasProject, loading)
                == loading, "cancel presentation matches load context");
            Check(CommandPaletteIndex.IsPresentationEnabled(StudioCommandId.OpenPublication, hasProject, loading),
                "explicit open remains available for load supersession");
            Check(!CommandPaletteIndex.IsPresentationEnabled(StudioCommandId.Find, hasProject, loading) &&
                  !CommandPaletteIndex.IsPresentationEnabled((StudioCommandId)999, hasProject, loading),
                "non-allowlisted commands cannot be selected");
        }
        StudioCommandId[] loadCommands = [StudioCommandId.RefreshPublication, StudioCommandId.CancelLoad];
        Check(CommandPaletteIndex.FirstEnabledVisibleCommand(loadCommands, false, false) is null,
            "Enter cannot dispatch either disabled load command without a project");
        Check(CommandPaletteIndex.FirstEnabledVisibleCommand(loadCommands, true, false) ==
              StudioCommandId.RefreshPublication, "Enter selects visible enabled refresh");
        Check(CommandPaletteIndex.FirstEnabledVisibleCommand(loadCommands, true, true) ==
              StudioCommandId.CancelLoad, "Enter skips disabled refresh while loading");
        Check(CommandPaletteIndex.FirstEnabledVisibleCommand(loadCommands, false, true) ==
              StudioCommandId.CancelLoad, "initial load can be cancelled without accepted project");
        Check(CommandPaletteIndex.FirstEnabledVisibleCommand([], true, false) is null,
            "empty palette has no Enter action");
        var hiddenMatch = Enumerable.Repeat(StudioCommandId.CancelLoad, CommandPaletteIndex.VisibleResultLimit)
            .Append(StudioCommandId.OpenSettings).ToArray();
        Check(CommandPaletteIndex.FirstEnabledVisibleCommand(hiddenMatch, true, false) is null,
            "Enter never selects a command beyond the displayed limit");
        var visible = CommandPaletteIndex.FindVisibleCommands("");
        Check(visible.Count == CommandPaletteIndex.VisibleResultLimit &&
              visible.SequenceEqual(CommandPaletteIndex.FindCommands("").Take(CommandPaletteIndex.VisibleResultLimit)),
            "keyboard and rendered command ordering use one bounded projection");
        Check(CommandPaletteIndex.Find("Исходники", UiLanguage.Russian).SequenceEqual([WorkbenchView.Sources]) &&
              CommandPaletteIndex.Find("systemverilog", UiLanguage.Russian).SequenceEqual([WorkbenchView.Rtl]) &&
              CommandPaletteIndex.Find("Диагностика", UiLanguage.Russian).SequenceEqual([WorkbenchView.Diagnostics]),
            "localized routes and English engineering names remain searchable in Russian");
        Check(CommandPaletteIndex.FindCommands("Открыть публикацию", UiLanguage.Russian)
                .Contains(StudioCommandId.OpenPublication) &&
              CommandPaletteIndex.FindCommands("Open publication", UiLanguage.Russian)
                .Contains(StudioCommandId.OpenPublication),
            "localized and English command search preserve identity");
        Check(CommandPaletteIndex.Find(new string(' ', 129)).Count == 0 &&
              CommandPaletteIndex.FindVisibleCommands(new string(' ', 129)).Count == 0,
            "overlong input is rejected before trimming");

        Check(OverviewRecentHints.Project(null).Count == 0 &&
              OverviewRecentHints.Project([]).Count == 0, "empty recent hints are not invented");
        string[] recentInput = Enumerable.Range(0, UiPreferenceStore.MaxRecent + 2)
            .Select(i => "test-only/" + i + "/studio.project.json").ToArray();
        Check(OverviewRecentHints.Project(recentInput).SequenceEqual(recentInput.Take(UiPreferenceStore.MaxRecent)),
            "recent hints preserve exact order and are capped at the existing preference limit");
        Check(OverviewRecentHints.Project(["A/studio.project.json", "", "a/studio.project.json",
                " B/studio.project.json"]).SequenceEqual(["A/studio.project.json", " B/studio.project.json"]),
            "recent presentation removes blanks and duplicates without rewriting path identity");
        Check(OverviewRecentHints.Project(["unavailable-test-path"]).Single() == "unavailable-test-path",
            "recent presentation does not read or admit a path");
        Check(UiStrings.NoProject(UiLanguage.English) == "No project" &&
              UiStrings.NoProject(UiLanguage.Russian) == "Нет проекта" &&
              UiStrings.SnapshotRevision(42, UiLanguage.English) == "Snapshot 42",
            "status uses existing bilingual project labels and invariant revision");
        Check(RunPolicyPresentation.RequestedMode(UiCSharpHlsModePreference.Qualification, UiLanguage.English) ==
              "Qualification" && RunPolicyPresentation.CompactAcceptedPolicy(UiLanguage.English).Contains("NotEstablished"),
            "requested qualification preference cannot establish the accepted policy");

        var empty = StageOverviewProjector.Build(null, false, 0);
        Check(empty.Count == 8 && empty.All(x =>
            x.Artifact == OverviewArtifactState.NoProject &&
            x.Execution == OverviewExecutionState.Unknown &&
            x.Evidence == OverviewEvidenceState.Unknown &&
            x.Tool == OverviewToolState.NotInspected),
            "all empty facets are unknown/no-project");
        Check(empty.All(x => x.Availability is
            { State: StageDataState.NoProject, Freshness: StageFreshness.NotEstablished,
                Execution: StageExecutionState.NotEstablished, Capability: StageCapabilityState.NotEstablished,
                Trust: StageObservationTrust.Unknown, CurrentItems: 0 }),
            "RF2 no project cannot establish any stage execution, capability or trust");
        Check(StageAvailabilityProjector.For(StageId.Physical, null, true, 5).State == StageDataState.NoProject,
            "RF2 stale flag without an accepted snapshot does not invent a project");
        Check(OverviewUiStrings.Translate("Project Overview", UiLanguage.Russian) == "Обзор проекта" &&
            OverviewUiStrings.StageTitle(StageId.Hwir, UiLanguage.Russian) == "HWIR" &&
            OverviewUiStrings.StageTitle(StageId.Sources, UiLanguage.Russian) == "Исходники" &&
            OverviewUiStrings.ArtifactSummary(empty.Single(x => x.Stage.Id == StageId.Sources), UiLanguage.Russian) == "Нет проекта" &&
            OverviewUiStrings.Translate("fixture publication title", UiLanguage.Russian) == "fixture publication title",
            "Russian Overview localizes UI-owned labels while preserving unknown producer/project text");
        Check(OverviewUiStrings.Translate("Open repository sample · StructuralOnly", UiLanguage.Russian) ==
            "Открыть тестовый проект · только структурные данные" &&
            OverviewUiStrings.Translate("Explicitly open HybridCPU repository sample; no tools or producer are started", UiLanguage.Russian)
                .Contains("не запускаются", StringComparison.Ordinal),
            "sample entry is Russian and explicitly states that producer/tools do not start");
        Check(RepositorySampleLocator.HasExpectedProjectId("hybridcpu-studio-examples") &&
            !RepositorySampleLocator.HasExpectedProjectId("replacement-project"),
            "repository sample admission is bound to its expected project identity");

        string locatorRoot = Path.Combine(Path.GetTempPath(), "cw-sample-locator-" + Guid.NewGuid().ToString("N"));
        string packagedRoot = Path.Combine(Path.GetTempPath(), "cw-packaged-sample-" + Guid.NewGuid().ToString("N"));
        try
        {
            string marker = Path.Combine(locatorRoot, "src", "CircuitWeave.Studio.UIv2", "CircuitWeave.Studio.UIv2.csproj");
            string sample = Path.Combine(locatorRoot, "samples", "HybridCPU", "studio.project.json");
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            Directory.CreateDirectory(Path.GetDirectoryName(sample)!);
            File.WriteAllText(marker, "TEST-ONLY");
            File.WriteAllText(sample, "TEST-ONLY");
            string nested = Path.Combine(locatorRoot, "bin", "x64");
            Directory.CreateDirectory(nested);
            Check(RepositorySampleLocator.Find(nested) == Path.GetFullPath(sample),
                "repository sample locator resolves only from an ancestor checkout marker");
            File.Delete(sample);
            Check(RepositorySampleLocator.Find(nested) is null,
                "repository sample locator reports unavailable when fixture is missing");

            string packagedManifest = Path.Combine(packagedRoot, "samples", "HybridCPU", "studio.project.json");
            Directory.CreateDirectory(Path.GetDirectoryName(packagedManifest)!);
            File.WriteAllText(packagedManifest, "TEST-ONLY");
            Check(RepositorySampleLocator.Find(packagedRoot) == Path.GetFullPath(packagedManifest),
                "packaged sample resolves beside the app without source-checkout markers");
            File.Delete(packagedManifest);
            Check(RepositorySampleLocator.Find(packagedRoot) is null,
                "packaged sample remains unavailable when its fixture is absent");
        }
        finally
        {
            if (Directory.Exists(locatorRoot)) Directory.Delete(locatorRoot, recursive: true);
            if (Directory.Exists(packagedRoot)) Directory.Delete(packagedRoot, recursive: true);
        }

        const string sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string wrongSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture", "top",
            "TEST-ONLY", [new StudioGraphNode("top", "Top", StudioGraphNodeKind.Module)],
            [], Trust: StudioDocumentTrust.StructuralOnly);
        var artifact = new StudioArtifactReference("hwir", StudioArtifactKind.HardwareIr,
            "fixture.hwir.json", sha, 128);
        var project = new StudioProjectManifest(StudioContractVersions.Project, "fixture",
            "TEST-ONLY publication", [artifact], "hwir");
        var inspected = new StudioArtifactInspection(artifact, "TEST-ONLY/fixture.hwir.json",
            sha, true, 128);
        var session = new StudioWorkspaceSession("TEST-ONLY/studio.project.json",
            project, graph, [inspected], null, null, null, null, []);
        Check(session.ArtifactSetCoherence == StudioArtifactSetCoherence.Pinned,
            "fully pinned artifact set exposes byte coherence availability");
        Check((session with { Artifacts = [inspected with { HasDeclaredDigest = false }] })
                .ArtifactSetCoherence == StudioArtifactSetCoherence.Unavailable,
            "missing declared SHA exposes unavailable coherence");
        Check((session with { Artifacts = [inspected with { Artifact = artifact with { ByteLength = null } }] })
                .ArtifactSetCoherence == StudioArtifactSetCoherence.Unavailable,
            "missing declared length exposes unavailable coherence");
        Check((session with { Artifacts = [] }).ArtifactSetCoherence ==
            StudioArtifactSetCoherence.Unavailable,
            "empty artifact set does not claim publication coherence");
        Check((session with { Artifacts = [inspected with { ActualSha256 = wrongSha }] })
                .ArtifactSetCoherence == StudioArtifactSetCoherence.Unavailable &&
            (session with { Artifacts = [inspected with { ActualSize = 127 }] })
                .ArtifactSetCoherence == StudioArtifactSetCoherence.Unavailable,
            "mismatched inspected bytes cannot claim pinned artifact set");
        Check((session with { Artifacts = [inspected with
            { Artifact = artifact with { Sha256 = "x" }, ActualSha256 = "x" }] })
                .ArtifactSetCoherence == StudioArtifactSetCoherence.Unavailable,
            "invalid digest cannot claim a pinned artifact set");

        StageOverviewRow Row(StudioWorkspaceSession value, long revision = 5, bool stale = false) =>
            StageOverviewProjector.Build(value, stale, revision)
                .Single(x => x.Stage.Id == StageId.Hwir);

        var admitted = Row(session);
        Check(admitted.Artifact == OverviewArtifactState.Inspected &&
            admitted.ObservedItems == 1 &&
            admitted.ArtifactSummary.Contains("graph nodes", StringComparison.Ordinal),
            "unique HWIR SHA/length and top module reveal one graph node");
        Check(OverviewUiStrings.ArtifactSummary(admitted, UiLanguage.Russian) == "Узлов графа: 1" &&
            OverviewUiStrings.TranslateDynamic("Choose a node in the published structural graph.", UiLanguage.Russian) ==
                "Выберите узел в опубликованном структурном графе.",
            "Russian Overview localizes stage summaries and guided task copy");
        Check(OverviewUiStrings.TranslateDynamic("Open an accepted studio.project.json before inspecting this stage.", UiLanguage.Russian) ==
            "Откройте принятый studio.project.json, чтобы изучить этот этап." &&
            OverviewUiStrings.WorkspaceAutomationName(StageId.Sources, UiLanguage.Russian) == "Открыть рабочую область «Исходники»",
            "Russian Overview localizes next actions and stage workspace accessible names");
        Check(OverviewUiStrings.TranslateDynamic("HWIR unavailable: fixture refusal detail", UiLanguage.Russian) ==
            "HWIR недоступен: fixture refusal detail",
            "Russian Overview translates only the fixed refusal prefix and preserves producer detail");
        Check(admitted.Evidence == OverviewEvidenceState.Unknown &&
            admitted.Execution == OverviewExecutionState.Unknown &&
            admitted.Tool == OverviewToolState.NotInspected,
            "graph integrity does not imply proof, execution or tool approval");
        var graphAvailability = StageAvailabilityProjector.For(StageId.Hwir, session, false, 5);
        Check(graphAvailability == admitted.Availability &&
            graphAvailability is { State: StageDataState.AvailableUnqualified,
                Freshness: StageFreshness.AcceptedSnapshot, Artifacts: 1, CurrentItems: 1,
                Trust: StageObservationTrust.Unqualified, Execution: StageExecutionState.NotEstablished,
                Capability: StageCapabilityState.NotEstablished },
            "RF2 Overview consumes the same passive HWIR observation without granting a live run");
        Check(StageAvailabilityProjector.For(StageId.Hwir, session, false, -1) is
            { State: StageDataState.NoArtifact, CurrentItems: 0, Trust: StageObservationTrust.Unknown },
            "RF2 invalid graph revision is refused by the existing identity guard");
        Check(StageAvailabilityProjector.For(StageId.Hwir, session with { Artifacts = [] }, false, 5) is
            { State: StageDataState.NoArtifact, CurrentItems: 0, Trust: StageObservationTrust.Unknown },
            "RF2 common projector rejects graph DTO without exact admitted bytes");

        Check(Row(session with { Artifacts = [] }).Artifact == OverviewArtifactState.Absent,
            "unbound graph DTO is not advertised as admitted HWIR");
        Check(Row(session with { Artifacts = [inspected with { ActualSha256 = wrongSha }] })
                .Artifact == OverviewArtifactState.Absent,
            "wrong SHA fails closed");
        Check(Row(session with { Artifacts = [inspected with { ActualSize = 127 }] })
                .Artifact == OverviewArtifactState.Absent,
            "wrong byte length fails closed");
        Check(Row(session with { Artifacts = [inspected, inspected] })
                .Artifact == OverviewArtifactState.Absent,
            "duplicate identity fails closed");
        Check(Row(session with { Graph = graph with { TopModuleId = "missing" } })
                .Artifact == OverviewArtifactState.Absent,
            "invalid or missing top module fails closed");
        Check(Row(session with { Artifacts = [inspected with { ActualSize = 0 }] })
                .Artifact == OverviewArtifactState.Absent,
            "zero-length graph is never an accepted artifact");

        var staleRow = Row(session, stale: true);
        Check(staleRow.Artifact == OverviewArtifactState.Stale &&
            staleRow.ObservedItems == 0 &&
            staleRow.Evidence == OverviewEvidenceState.Unknown &&
            staleRow.NextAction.Contains("Revalidate", StringComparison.Ordinal),
            "stale graph cannot preserve current inspection/qualified status");
        Check(staleRow.Availability is { State: StageDataState.AvailableUnqualified,
            Freshness: StageFreshness.Stale, Artifacts: 1, CurrentItems: 0,
            Trust: StageObservationTrust.Unknown, Execution: StageExecutionState.NotEstablished,
            Capability: StageCapabilityState.NotEstablished },
            "RF2 historical observation remains distinct from current availability and trust");
        Check(StageAvailabilityProjector.For(StageId.Optimization, session, true, 5) is
            { State: StageDataState.NoArtifact, Freshness: StageFreshness.Stale, CurrentItems: 0 },
            "RF2 freshness and missing data are independent");

        var all = StageOverviewProjector.Build(session, false, 5);
        Check(all.Count == 8 && all.Count(x => x.Artifact == OverviewArtifactState.Inspected) == 1,
            "only exact admitted HWIR is present; no phantom pipeline progress");
        Check(all.All(x => x.Execution == OverviewExecutionState.Unknown &&
            x.Tool == OverviewToolState.NotInspected &&
            x.Evidence != OverviewEvidenceState.Unqualified),
            "unrelated stages cannot inherit HWIR trust");
        Check(all.Single(x => x.Stage.Id == StageId.Physical).Artifact ==
            OverviewArtifactState.NotAssessed,
            "missing independent physical adapter is not signoff or asserted absence");
        Check(all.Single(x => x.Stage.Id == StageId.Physical).Availability is
            { State: StageDataState.NotAssessed, Freshness: StageFreshness.AcceptedSnapshot,
                Artifacts: 0, CurrentItems: 0, Trust: StageObservationTrust.Unknown },
            "RF2 physical zero count is NotAssessed, not observed absence");
        Check(all.All(x => x.Availability is
            { Execution: StageExecutionState.NotEstablished, Capability: StageCapabilityState.NotEstablished }),
            "RF2 all passive observations lack execution and capability authority");
        var readyGuide = admitted.Guide;
        Check(readyGuide is { CanOpen: true } && staleRow.Guide is { CanOpen: false } &&
            empty.Where(x => x.Guide is not null).All(x => x.Guide is { CanOpen: false }) &&
            Row(session with { Artifacts = [inspected with { ActualSha256 = wrongSha }] })
                .Guide is { CanOpen: false },
            "guided graph task requires the current exact admitted graph");

        var fst = new StudioArtifactReference("fst", StudioArtifactKind.FstWaveform,
            "fixture.fst", sha, 128);
        var fstSession = session with
        {
            Artifacts = [inspected, new StudioArtifactInspection(fst, "TEST-ONLY/fixture.fst", sha, true, 128)]
        };
        var simulation = StageOverviewProjector.Build(fstSession, false, 5)
            .Single(x => x.Stage.Id == StageId.Simulation);
        Check(simulation.Artifact == OverviewArtifactState.Inspected &&
            simulation.Guide is { CanOpen: false },
            "FST presence cannot enable the built-in VCD guided task");

        var rtl = new StudioArtifactReference("rtl", StudioArtifactKind.SystemVerilog,
            "fixture.sv", sha, 128);
        var report = new StudioArtifactReference("report", StudioArtifactKind.VerificationReport,
            "fixture.report.json", sha, 128);
        var reviewable = session with
        {
            Project = project with { Artifacts = [artifact, rtl, report] },
            Artifacts = [inspected,
                new StudioArtifactInspection(rtl, "TEST-ONLY/fixture.sv", sha, true, 128),
                new StudioArtifactInspection(report, "TEST-ONLY/fixture.report.json", wrongSha, true, 128)]
        };
        var review = StageOverviewProjector.Build(reviewable, false, 5);
        Check(review.Single(x => x.Stage.Id == StageId.Rtl).Guide is { CanOpen: true } &&
            review.Single(x => x.Stage.Id == StageId.Verification).Guide is { CanOpen: false },
            "review actions distinguish exact RTL from wrong-SHA report metadata");
        var physical = review.Single(x => x.Stage.Id == StageId.Physical);
        Check(physical.Guide is { CanOpen: true } &&
            physical.Artifact == OverviewArtifactState.NotAssessed &&
            physical.Evidence == OverviewEvidenceState.Unknown &&
            StageOverviewProjector.Build(reviewable, true, 5)
                .Where(x => x.Guide is not null).All(x => !x.Guide!.CanOpen),
            "physical prerequisites need a current publication and do not assert report admission");

        // This existing smoke entry point remains the sole Program.cs hook;
        // PR #30 can append its own S03 hook without an adjacent-file conflict.
        count += DocumentNavigationSmoke.Run();
        return count;
    }
}
