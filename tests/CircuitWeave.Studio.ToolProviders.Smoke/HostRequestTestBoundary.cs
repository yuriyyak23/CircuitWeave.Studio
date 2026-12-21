using System.Reflection;
using System.Text.Json;
using CircuitWeave.Studio.ToolProviders.External;

// Invoke the same private validation functions used by the host's request inspection.
internal static class HostRequestTestBoundary
{
    private static T Bind<T>(string name) where T : Delegate =>
        (typeof(CSharpHlsProducerHost).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingMethodException(name)).CreateDelegate<T>();

    private static readonly Func<JsonElement, CancellationToken, bool> Requires =
        Bind<Func<JsonElement, CancellationToken, bool>>("RequestUsesGeneratorAttestation");
    private static readonly Action<JsonElement, CSharpHlsProducerRuntimeProfile> Validate =
        Bind<Action<JsonElement, CSharpHlsProducerRuntimeProfile>>("ValidateRequestToolchain");

    internal static bool RequiresAttestation(byte[] bytes)
    {
        using JsonDocument document = JsonDocument.Parse(bytes);
        return Requires(document.RootElement, default);
    }

    internal static void ValidateToolchain(byte[] bytes, CSharpHlsProducerRuntimeProfile profile)
    {
        using JsonDocument document = JsonDocument.Parse(bytes);
        Validate(document.RootElement, profile);
    }
}
