# Компактные исполнительные промпты для миграции UIv2

**Один общий повторяемый промпт для новых независимых Draft PR:** [**PROMPT_CONTINUE_INDEPENDENT_ITERATIONS**](PROMPT_CONTINUE_INDEPENDENT_ITERATIONS.md). Полный текущий 20-направленный backlog: [OPEN_ITERATION_REGISTER](../OPEN_ITERATION_REGISTER_2026-11-18.md). PR #39–#48 уже в master; тематические промпты ниже — шаблоны для ещё открытых подзадач, а не просьбы повторно реализовать слитое.

**12 промптов вместо 19**; 20 отдельных планов (19 исходных + UXV2-SETTINGS-SETUP). Их можно выполнять независимо, **в каждом PR реализуя лишь небольшой инкремент**, а не весь объединённый блок.

**Нет локальной .NET 11/Windows среды:** GitHub Actions используются по возможности; если CI недоступен, честно `NotRun/Unknown` и 1–3 целевых теста максимум. Полная native QA — отдельный release gate.

| Промпт | Фазы (все охвачены) | Приоритет |
|---|---|---|
| [**01-SHELL-DOCS**](PROMPT_01-SHELL-DOCS.md) | UXV2-BASE, UXV2-DOCS | P0 |
| [**02-SETTINGS-WELCOME**](PROMPT_02-SETTINGS-WELCOME.md) | UXV2-SETTINGS-SETUP, UXV2-WELCOME, UXV2-BASE | P0/P1 |
| [**03-SOURCES-IMPORT**](PROMPT_03-SOURCES-IMPORT.md) | S01-SOURCES, UXV2-IMPORT | P1/P2 |
| [**04-BINDINGS-IP**](PROMPT_04-BINDINGS-IP.md) | S02-BINDINGS | P1 |
| [**05-HWIR-OPT**](PROMPT_05-HWIR-OPT.md) | S03-HWIR, S04-OPTIMIZATION | P1 |
| [**06-RTL**](PROMPT_06-RTL.md) | S05-RTL | P1 |
| [**07-SIM-CPU**](PROMPT_07-SIM-CPU.md) | S06-SIMULATION, UXV2-CPU-RETIRE | P0/P1 |
| [**08-VERIFY-TRACE**](PROMPT_08-VERIFY-TRACE.md) | S07-VERIFICATION, UXV2-TRACE | P0/P1 |
| [**09-PHYS-ANALYTICS**](PROMPT_09-PHYS-ANALYTICS.md) | S08-PHYSICAL, UXV2-ANALYTICS | P1/P2 |
| [**10-COMPARE-REVIEW**](PROMPT_10-COMPARE-REVIEW.md) | UXV2-COMPARE, UXV2-REVIEW | P0/P2 |
| [**11-TOOLS-HOST**](PROMPT_11-TOOLS-HOST.md) | UXV2-TOOLS, UXV2-SETTINGS-SETUP | P1 |
| [**12-QA-RELEASE**](PROMPT_12-QA-RELEASE.md) | UXV2-QA | P1 |

**Обязательная дополнительная задача:** [полный wiring/settings audit](../WIRING_AND_SETTINGS_AUDIT.md) (классы old WinUI, new UIv2, setup wizard, язык English/Русский, пути, installation report, public ToolProviders API, запрет второго host).

Сводные правила реализации: [EXECUTION_RULES.md](../EXECUTION_RULES.md).

Каждый промпт самодостаточен: роль, вводные, точные кодовые ссылки, классы/переиспользование, wiring, задачи, ограниченные тесты, результаты CI и требуемый Draft PR.
