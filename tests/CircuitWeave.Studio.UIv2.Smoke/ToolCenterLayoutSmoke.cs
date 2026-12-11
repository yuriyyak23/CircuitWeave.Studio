using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Integrations;
using CircuitWeave.Studio.UIv2.Tooling;

internal static class ToolCenterLayoutSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Tool Center layout smoke: " + name);
        }

        Check(ToolCenterLayoutProjection.ForWidth(420) == ToolCenterLayoutMode.Compact &&
            ToolCenterLayoutProjection.ForWidth(759.9) == ToolCenterLayoutMode.Compact,
            "narrow Tool Center uses stacked pin and catalog rows");
        Check(ToolCenterLayoutProjection.ForWidth(ToolCenterLayoutProjection.CompactWidthDip) ==
                ToolCenterLayoutMode.Wide &&
            ToolCenterLayoutProjection.ForWidth(1200) == ToolCenterLayoutMode.Wide,
            "threshold and wide Tool Center keep the column layout");
        Check(ToolCenterLayoutProjection.ForWidth(double.NaN) == ToolCenterLayoutMode.Wide &&
            ToolCenterLayoutProjection.ForWidth(double.PositiveInfinity) == ToolCenterLayoutMode.Wide,
            "non-finite viewport falls back to stable wide layout");

        var empty = ToolCatalogProjection.Build(ToolProfileSnapshot.NotLoaded);
        Check(empty.Select(r => r.Route?.Id).Distinct().SequenceEqual(ToolRouteCatalog.All.Select(r => r.Id)),
            "all canonical catalog routes remain visible without a profile");
        Check(empty.All(r => r.Pin is null && r.Readiness == ToolReadiness.NotInspected),
            "missing pins do not imply missing executables");
        Check(empty.Select(r => r.Key).Distinct(StringComparer.Ordinal).Count() == empty.Count,
            "unique component row keys");

        const string sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string report = "test-only-report.json";
        ExternalToolProfileEntry Entry(string id) => new(id, "1.0", "test-only-" + id + ".exe", sha);
        var profile = new ExternalToolProfile(report,
            [Entry("CIRCT-FIRTOOL"), Entry("vvp"), Entry("verible-format"),
             Entry("oss-cad-suite"), Entry("unknown-tool"), Entry("graphviz")]);
        var settings = new ExternalToolStartupSettings("test-only-profile.json",
            report, profile, [], null, false, "", [], null);
        var configured = PassiveToolProfile.FromSettings(settings, true);
        var mixed = configured with
        {
            Pins = configured.Pins.Select(p => p.Id == "graphviz"
                ? p with { Readiness = ToolReadiness.Inspected, ReasonCode = "TOOL_SHA_PE_INSPECTED_NO_APPROVAL" }
                : p.Id == "vvp" ? p with { Readiness = ToolReadiness.Blocked, ReasonCode = "TEST_REFUSAL" } : p).ToArray()
        };
        var rows = ToolCatalogProjection.Build(mixed);
        Check(rows.Single(r => r.ComponentId == "CIRCT-FIRTOOL").Route?.Id == "circt" &&
              rows.Single(r => r.ComponentId == "vvp").Route?.Id == "iverilog" &&
              rows.Single(r => r.ComponentId == "verible-format").Route?.Id == "verible" &&
              rows.Single(r => r.ComponentId == "oss-cad-suite").Route?.Id == "yosys",
            "existing provider component IDs join canonical routes case-insensitively");
        Check(rows.Single(r => r.ComponentId == "circt").Pin is null &&
              rows.Single(r => r.ComponentId == "circt").ReasonCode == "TOOL_NO_LOCAL_PIN_CONFIGURED",
            "unconfigured sibling remains visible without inventing file absence");
        Check(rows.Single(r => r.ComponentId == "unknown-tool").Route is null &&
              rows.Single(r => r.ComponentId == "unknown-tool").Pin is not null &&
              rows.Count(r => r.Pin is not null) == mixed.Pins.Count,
            "profile-only pins remain visible exactly once, with no route inferred");
        Check(ToolCatalogProjection.Apply(rows, "test_refusal", ToolReadiness.Blocked,
                ToolCatalogSort.Catalog).Single().ComponentId == "vvp" &&
              ToolCatalogProjection.Apply(rows, "test_refusal", ToolReadiness.Inspected,
                ToolCatalogSort.Catalog).Count == 0,
            "diagnostic search combines with actual readiness filter");
        Check(ToolCatalogProjection.Apply(rows, "graphviz", ToolReadiness.Inspected,
                ToolCatalogSort.Name).Single().ComponentId == "graphviz" &&
              ToolCatalogProjection.Apply(rows, "not-a-tool", null, ToolCatalogSort.Name).Count == 0,
            "name search and empty result");
        var sorted = ToolCatalogProjection.Apply(rows, "", null, ToolCatalogSort.Name);
        Check(sorted.Select(r => r.Name).SequenceEqual(
                rows.Select(r => r.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)) &&
              ToolCatalogProjection.Apply(rows, "", null, ToolCatalogSort.Readiness)
                .Select(r => r.Readiness).SequenceEqual(rows.Select(r => r.Readiness).OrderBy(r => r)),
            "deterministic name and readiness sort");
        Check(ToolCatalogProjection.BoundQuery(new string('x', 500)).Length ==
              ToolCatalogProjection.MaximumQuery, "bounded search query");

        var stale = ToolCatalogProjection.Build(PassiveToolProfile.MarkStale(mixed));
        Check(stale.All(r => r.Readiness == ToolReadiness.Stale) &&
              ToolCatalogProjection.Apply(stale, "", ToolReadiness.Inspected, ToolCatalogSort.Catalog).Count == 0,
            "stale snapshot cannot retain current inspected presentation");
        var incomplete = ToolCatalogProjection.Build(mixed with { Pins = mixed.Pins.Take(1).ToArray() });
        Check(incomplete.Single(r => r.ComponentId == "graphviz").ReasonCode ==
              "TOOL_PIN_NOT_OBSERVED_IN_BOUNDED_SNAPSHOT",
            "truncated profile snapshot does not claim that unseen pins are unconfigured");
        var duplicate = ToolCatalogProjection.Build(mixed with { Pins = [.. mixed.Pins, mixed.Pins[0]] });
        Check(duplicate.Single(r => r.ComponentId.Equals("circt-firtool", StringComparison.OrdinalIgnoreCase))
              is { Pin: null, Readiness: ToolReadiness.Blocked, ReasonCode: "TOOL_PIN_AMBIGUOUS" },
            "ambiguous component cannot receive actionable pin selection");
        Check(!mixed.CanApproveOrRun && mixed.Approval == "NotRun",
            "presentation has no effect on execution approval");

        var memo = new ToolCatalogMemoKey(mixed);
        Check(memo.Equals(new ToolCatalogMemoKey(mixed)) &&
            !memo.Equals(new ToolCatalogMemoKey(mixed with { })) &&
            !memo.Equals(new ToolCatalogMemoKey(PassiveToolProfile.MarkStale(mixed))),
            "memo uses exact snapshot identity; equal-value replacement and stale snapshots rebuild");

        var time = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var observed = mixed with
        {
            Pins = mixed.Pins.Select(pin => pin.Id == "graphviz" ? pin with
                { ExecutableDiagnostic = new(pin.Id, ToolExecutableOutcome.Matched, "TEST_SHA_MATCH", time, 42, sha, true) }
                : pin.Id == "vvp" ? pin with
                { ExecutableDiagnostic = new(pin.Id, ToolExecutableOutcome.IdentityMismatch, "TEST_OBSERVED_MISMATCH", time.AddMinutes(1)) }
                : pin.Id == "unknown-tool" ? pin with
                { ExecutableDiagnostic = new("wrong-id", ToolExecutableOutcome.Matched, "TEST_WRONG_ID", time.AddHours(1)) }
                : pin).ToArray()
        };
        var observationRows = ToolCatalogProjection.Build(observed);
        var coverage = ToolInventoryCoverage.From(observationRows);
        Check(coverage.PinnedRows == observed.Pins.Count && coverage.Matched == 1 &&
            coverage.Refused == 1 && coverage.NotRun == observed.Pins.Count - 2 &&
            coverage.LatestObservationUtc == time.AddMinutes(1),
            "coverage partitions current unique pins and rejects wrong-ID observations");
        Check(coverage.Rows == observationRows.Count && coverage.Stale == 0 &&
            coverage.UnpinnedOrAmbiguous == observationRows.Count - observed.Pins.Count,
            "coverage does not invent an observation for catalog-only rows");
        Check(ToolCatalogProjection.Apply(observationRows, "test_observed_mismatch", ToolReadiness.Blocked,
            ToolCatalogSort.Observation, ToolExecutableOutcome.IdentityMismatch).Single().ComponentId == "vvp" &&
            ToolCatalogProjection.Apply(observationRows, "test_observed_mismatch", null,
                ToolCatalogSort.Catalog, ToolExecutableOutcome.Matched).Count == 0,
            "search, readiness and actual observation filters compose without promoting readiness");
        Check(ToolCatalogProjection.Apply(observationRows, "", null, ToolCatalogSort.Observation)
            .Select(row => row.Outcome).SequenceEqual(observationRows.Select(row => row.Outcome).OrderBy(value => value)),
            "observation ordering is deterministic");
        var oldCoverage = ToolInventoryCoverage.From(ToolCatalogProjection.Build(PassiveToolProfile.MarkStale(observed)));
        Check(oldCoverage.Stale == observationRows.Count && oldCoverage.PinnedRows == 0 &&
            oldCoverage.LatestObservationUtc is null && oldCoverage.Matched == 0,
            "stale observations cannot contribute current coverage or timestamps");
        var noCoverage = ToolInventoryCoverage.From(empty);
        Check(noCoverage.PinnedRows == 0 && noCoverage.LatestObservationUtc is null &&
            noCoverage.UnpinnedOrAmbiguous == empty.Count, "no profile gives unknown coverage, not missing binaries");
        Check(observationRows.Single(row => row.ComponentId == "vvp").Guidance.Contains("trusted setup source") &&
            observationRows.Single(row => row.ComponentId == "circt").Guidance.Contains("not proof of absence"),
            "remediation distinguishes mismatch from unobserved pin");
        var chosen = observed.Pins.Single(pin => pin.Id == "graphviz");
        Check(ToolCatalogProjection.CanInspect(observed, chosen, false, false) &&
            !ToolCatalogProjection.CanInspect(observed, chosen, true, false) &&
            !ToolCatalogProjection.CanInspect(observed, chosen, false, true) &&
            !ToolCatalogProjection.CanInspect(observed, chosen with { }, false, false),
            "selected recheck uses current exact pin and existing busy guards");
        Check(!ToolCatalogProjection.CanInspect(PassiveToolProfile.MarkStale(observed), chosen, false, false) &&
            !ToolCatalogProjection.CanInspect(observed with { Readiness = ToolReadiness.Blocked }, chosen, false, false) &&
            !ToolCatalogProjection.CanInspect(observed with { Pins = [.. observed.Pins, chosen] }, chosen, false, false),
            "stale, blocked and ambiguous selected recheck cannot invoke the existing callback");
        var substituted = chosen with { ExecutablePath = "test-only-substituted.exe" };
        var substitutedSnapshot = observed with { Pins = observed.Pins.Select(pin =>
            ReferenceEquals(pin, chosen) ? substituted : pin).ToArray() };
        Check(!ToolCatalogProjection.CanInspect(substitutedSnapshot, substituted, false, false) &&
            !ToolCatalogProjection.CanInspect(observed with
            { Settings = settings with { Profile = profile with { Tools = [.. profile.Tools, profile.Tools.Last()] } } },
                chosen, false, false),
            "substituted path and duplicate provider entry refuse selected recheck");

        var wsl = ToolWslInventory.From(observed);
        Check(wsl.Count == 4 && wsl.All(row => row.State == ToolWslDeclarationState.NotDeclared),
            "all four typed WSL routes visible as not declared, not missing installation");
        var declared = profile with
        {
            YosysWslRuntime = new("test-distro", "test-root", "test-version", new Dictionary<string, string>
                { ["test-file"] = sha }, sha),
            NextpnrWslRuntime = new("test-nextpnr", "test-lock", sha, sha, "test-nextpnr-version"),
            OpenStaWslRuntime = new("test-sta-distro", "test-sta", "test-sta-lock", sha, sha, "test-sta-version")
        };
        var declarationSnapshot = observed with { Settings = settings with { Profile = declared } };
        var typed = ToolWslInventory.From(declarationSnapshot);
        Check(typed.Single(row => row.Id == "yosys-wsl") is
                { State: ToolWslDeclarationState.Declared, DeclaredFileCount: 1, LockPath: null } &&
            typed.Single(row => row.Id == "nextpnr-wsl") is
                { State: ToolWslDeclarationState.Declared, Distribution: null, LockPath: "test-lock" } &&
            typed.Single(row => row.Id == "opensta-wsl") is
                { State: ToolWslDeclarationState.Declared, Distribution: "test-sta-distro" } &&
            typed.Single(row => row.Id == "openroad-wsl").State == ToolWslDeclarationState.NotDeclared,
            "WSL declarations stay separate and do not fabricate missing distribution/lock fields");
        var roadProfile = declared with
        {
            OpenRoadWslRuntime = new("test-road-distro", "test-road", "test-road-lock", sha, sha,
                "test-road-version", "test-liberty", sha, "test-tech-lef", sha, "test-cell-lef", sha)
        };
        Check(ToolWslInventory.From(observed with { Settings = settings with { Profile = roadProfile } })
            .Single(row => row.Id == "openroad-wsl") is
            { State: ToolWslDeclarationState.Declared, Distribution: "test-road-distro", LockSha256: sha },
            "OpenROAD declaration uses its own typed lock, not the OpenSTA or Windows pin");
        Check(ToolWslInventory.From(PassiveToolProfile.MarkStale(declarationSnapshot))
            .All(row => row.State == ToolWslDeclarationState.NoCurrentProfile && row.Directory is null) &&
            ToolWslInventory.From(ToolProfileSnapshot.NotLoaded).All(row => row.State == ToolWslDeclarationState.NoCurrentProfile),
            "stale or absent profile suppresses old WSL declarations");
        Check(!observed.CanApproveOrRun && observed.Approval == "NotRun",
            "observation coverage and selected action presentation do not grant approval");

        return checks;
    }
}
