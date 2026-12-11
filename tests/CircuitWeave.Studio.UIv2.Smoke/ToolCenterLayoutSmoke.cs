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

        return checks;
    }
}
