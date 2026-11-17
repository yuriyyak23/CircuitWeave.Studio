using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Integrations;

/// <summary>
/// Compiler data boundary. The UI only receives a validated immutable session from
/// ReadOnlyProjectGateway. Producer stage execution belongs to CircuitWeave.
/// </summary>
internal interface IAcceptedPublicationConsumer
{
    void Accept(StudioWorkspaceSession inspectedPublication);
}

internal static class CompilerBoundary
{
    public static bool IsDisplayOnly => true;
    public static string Producer => "CircuitWeave";
    public static string Consumer => "CircuitWeave Studio UIv2";
}

