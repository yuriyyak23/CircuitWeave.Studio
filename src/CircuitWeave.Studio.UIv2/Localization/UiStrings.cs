namespace CircuitWeave.Studio.UIv2.Localization;

public enum UiLanguage { English, Russian }

/// <summary>UI language only; never translate published artifact bytes.</summary>
public static class UiStrings
{
    public static string Label(string english, string russian, UiLanguage language) =>
        language == UiLanguage.Russian ? russian : english;

    public static string Overview(UiLanguage language) =>
        Label("Project Overview", "Обзор проекта", language);

    public static string NoArtifact(UiLanguage language) =>
        Label("No published artifact", "Нет опубликованного артефакта", language);
}

