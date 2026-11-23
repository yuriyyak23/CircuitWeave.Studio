using CircuitWeave.Studio.UIv2.Localization;

internal static class HwirLocalizationSmoke
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string name)
        {
            checks++;
            if (!value) throw new InvalidOperationException("HWIR localization smoke: " + name);
        }

        Check(HwirUiStrings.Translate("Graph", UiLanguage.Russian) == "Граф" &&
              HwirUiStrings.Translate("Hierarchy", UiLanguage.Russian) == "Иерархия" &&
              HwirUiStrings.Translate("Table", UiLanguage.Russian) == "Таблица",
            "Russian translates HWIR views");
        Check(HwirUiStrings.Translate("Search admitted HWIR node IDs, Control F", UiLanguage.Russian)
                == "Поиск ID принятых узлов HWIR, Ctrl+F" &&
              HwirUiStrings.Translate("Clock edges", UiLanguage.Russian) == "Тактовые связи" &&
              HwirUiStrings.Translate("Depth ", UiLanguage.Russian) == "Глубина " &&
              HwirUiStrings.Translate("Graph Inspector", UiLanguage.Russian) == "Инспектор графа" &&
              HwirUiStrings.Translate("Snapshot: ", UiLanguage.Russian) == "Снимок: ",
            "Russian translates search accessibility, graph filters and inspector chrome");
        Check(HwirUiStrings.Translate("Graph", UiLanguage.English) == "Graph" &&
              HwirUiStrings.Translate("producer-node:Ω", UiLanguage.Russian) == "producer-node:Ω" &&
              HwirUiStrings.Translate("PRODUCER_DIAGNOSTIC", UiLanguage.Russian) == "PRODUCER_DIAGNOSTIC",
            "English and graph/provider data remain verbatim");

        return checks;
    }
}
