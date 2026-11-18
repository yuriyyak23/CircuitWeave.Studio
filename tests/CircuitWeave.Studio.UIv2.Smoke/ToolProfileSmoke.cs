using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Tooling;

// Pure TEST-ONLY fixtures; no EDA, process runner or host approval is constructed.
internal static class ToolProfileSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string name)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("UXV2-TOOLS smoke: " + name);
        }

        const string executable = "C:\\test-only\\graphviz\\dot.exe";
        const string report = "C:\\test-only\\installation-report.json";
        const string sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string wrong = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var missing = new ExternalToolStartupSettings(executable, report,
            null, [], "Local profile not found.", false, "", [], null);
        var empty = PassiveToolProfile.FromSettings(missing, profileFileExists: false);
        Check(empty.Readiness == ToolReadiness.NotFound && empty.Pins.Count == 0 &&
            !empty.CanApproveOrRun && empty.Approval == "NotRun",
            "no-profile startup is NotFound and cannot authorize a process");

        var pin = new ExternalToolProfileEntry("graphviz", "1.0", executable, sha);
        var profile = new ExternalToolProfile(report, [pin]);
        var settings = new ExternalToolStartupSettings("C:\\test-only\\external-tools.local.json",
            report, profile, [], null, false, "", [], null);
        var configured = PassiveToolProfile.FromSettings(settings, profileFileExists: true);
        var wrongObservation = new DeclaredExecutableObservation(executable, 120, wrong, true);
        var blocked = PassiveToolProfile.RecordInspection(configured, "graphviz", wrongObservation);
        Check(blocked.Pins.Single().Readiness == ToolReadiness.Blocked &&
            blocked.Pins.Single().ReasonCode == "TOOL_SHA_OR_PE_MISMATCH" &&
            !blocked.CanApproveOrRun, "wrong executable hash is Blocked");

        var matchingObservation = new DeclaredExecutableObservation(executable, 120, sha, true);
        var stale = PassiveToolProfile.MarkStale(configured);
        var ignored = PassiveToolProfile.RecordInspection(stale, "graphviz", matchingObservation);
        Check(ignored.Readiness == ToolReadiness.Stale &&
            ignored.Pins.Single().Readiness == ToolReadiness.Stale &&
            ignored.Approval == "NotRun" && !ignored.CanApproveOrRun,
            "cancelled/superseded inspection never grants approval");
        return checks;
    }
}
