using CircuitWeave.Studio.UIv2.Localization;

internal static class BindingsLocalizationSmoke
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string name)
        {
            checks++;
            if (!value) throw new InvalidOperationException("Bindings localization smoke: " + name);
        }

        Check(BindingsUiStrings.Translate("Bindings & IP", UiLanguage.Russian) == "Привязки и IP" &&
              BindingsUiStrings.Translate("Diagnostic triage", UiLanguage.Russian) == "Разбор диагностики",
            "Russian translates stage header and mode labels");
        Check(BindingsUiStrings.Translate("Exact ID / symbol / target", UiLanguage.Russian) ==
                "Точный ID / символ / цель" &&
              BindingsUiStrings.Translate("Filter binding resolution", UiLanguage.Russian) ==
                "Фильтр по состоянию разрешения привязки" &&
              BindingsUiStrings.Translate("Sort bindings by ", UiLanguage.Russian) ==
                "Сортировать привязки по " &&
              BindingsUiStrings.Translate("Clock", UiLanguage.Russian) == "Тактовый сигнал" &&
              BindingsUiStrings.Translate("Latency", UiLanguage.Russian) == "Задержка",
            "Russian translates matrix search, filter and sort accessibility copy");
        Check(BindingsUiStrings.Translate("Bindings & IP", UiLanguage.English) == "Bindings & IP" &&
              BindingsUiStrings.Translate("unmapped-provider-Ω", UiLanguage.Russian) == "unmapped-provider-Ω" &&
              BindingsUiStrings.Translate("PRODUCER_BLOCKED", UiLanguage.Russian) == "PRODUCER_BLOCKED",
            "English, provider identities and producer diagnostic codes remain unchanged");

        return checks;
    }
}
