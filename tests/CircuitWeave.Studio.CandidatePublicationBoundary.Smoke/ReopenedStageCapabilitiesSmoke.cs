using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;

internal static class ReopenedStageCapabilitiesSmoke
{
    public static void Run(Action<bool, string> check)
    {
        // Synthetic Core advertisement for the Integration consumer.
        const string advertisement = """
            {"schema":"circuitweave.reopened-stage-capabilities/v1","resultSchema":"circuitweave.reopened-stage/v1",
             "maximumBytes":1048576,"projectPin":"hardwarebridge/project-pin/v1","scalar":"scalar-resume-v2",
             "scalarInput":"circuitweave.scalar-resume-input/v1","maximumInputBytes":2097152,"scheduleMaximumBytes":1048576,
             "requiresSelectionPin":true,"requiresTransitionPin":true,"transition":"transition-stage-v1","elastic":"elastic-v2",
             "composition":"circuitweave.fixed-bindings/v2","maximumInlineCompositionBytes":98304,
             "projectSdk":true,"transitionSdk":true,"requiresIsolatedHost":true,"requiresCurrentInputLease":true,
             "automaticRetry":false,"hasFreshCscEvidence":false,"statuses":["CandidateOnly","BackendFailed"],
             "publication":"NotRun","verification":"NotRun"}
            """;
        var supported = StudioArchitectureCapabilities.ReadReopenedStageV1(Encoding.UTF8.GetBytes(advertisement));
        check(supported is { ProjectSdk: true, TransitionSdk: true }, "supported stage advertisement preserves SDK capability flags");
        var withoutSdk = JsonNode.Parse(advertisement)!.AsObject();
        withoutSdk["projectSdk"] = false;
        withoutSdk["transitionSdk"] = false;
        check(StudioArchitectureCapabilities.ReadReopenedStageV1(Encoding.UTF8.GetBytes(withoutSdk.ToJsonString()))
            is { ProjectSdk: false, TransitionSdk: false }, "unavailable SDK advertisement preserves unavailable flags");

        RefuseCapability("projectSdk", JsonValue.Create(false));
        RefuseCapability("publication", JsonValue.Create("CandidateOnly"));
        RefuseCapability("requiresIsolatedHost", JsonValue.Create(false));
        RefuseCapability("requiresCurrentInputLease", JsonValue.Create(false));
        RefuseCapability("automaticRetry", JsonValue.Create(true));
        RefuseCapability("resultSchema", JsonValue.Create("circuitweave.reopened-stage/v2"));
        void RefuseCapability(string field, JsonNode? value)
        {
            var changed = JsonNode.Parse(advertisement)!.AsObject();
            changed[field] = value;
            bool refused = false;
            try { _ = StudioArchitectureCapabilities.ReadReopenedStageV1(Encoding.UTF8.GetBytes(changed.ToJsonString())); }
            catch (InvalidDataException) { refused = true; }
            check(refused, $"incompatible stage advertisement rejects {field}");
        }
    }
}
