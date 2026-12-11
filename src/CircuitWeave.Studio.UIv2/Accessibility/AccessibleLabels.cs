using CircuitWeave.Studio.UIv2.Localization;

namespace CircuitWeave.Studio.UIv2.Accessibility;

/// <summary>UI-owned accessible names; supplied document and graph identities remain verbatim.</summary>
public static class AccessibleLabels
{
    // Preserve the existing English API for callers not yet wired to UiLanguage.
    public static string OpenStage(string stage) => OpenStage(stage, UiLanguage.English);
    public static string OpenStage(string stage, UiLanguage language) =>
        UiStrings.OpenEngineeringStage(stage, language);

    public static string InspectNode(string id) => InspectNode(id, UiLanguage.English);
    public static string InspectNode(string id, UiLanguage language) =>
        UiStrings.InspectPublishedGraphNode(id, language);

    public static string CloseTab(string name) => CloseTab(name, UiLanguage.English);
    public static string CloseTab(string name, UiLanguage language) =>
        UiStrings.CloseDocument(name, language);

    public static string OpenPublication => OpenPublicationFor(UiLanguage.English);
    public static string OpenPublicationFor(UiLanguage language) =>
        UiStrings.OpenValidatedPublication(language);
}
