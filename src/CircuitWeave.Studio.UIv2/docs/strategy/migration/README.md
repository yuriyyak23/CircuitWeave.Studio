# Миграция WinUI → UIv2: 20 направлений / 12 исполнительных промптов

**Состояние:** это **целевые миграционные планы**, не live статусы слияния. На `master` 18.11.2026 **PR #39–#48 merged**; текущие Partial/Blocked/NotRun — в [реестре 20 открытых итераций](OPEN_ITERATION_REGISTER_2026-11-18.md) и [сводке](../PHASE_PROGRESS.md). Для следующей самостоятельной code-итерации — [**универсальный промпт**](prompts/PROMPT_CONTINUE_INDEPENDENT_ITERATIONS.md). Не переписывать все `[ ]` без проверки кода и native QA. Старые классы даны как референсы, `internal` нельзя импортировать в UIv2 напрямую. В промптах явные классы для переноса, setup wizard, язык и пути внешних программ.

[Каталог исполнительных промптов](prompts/README.md) · [точная карта обвязки/настроек](WIRING_AND_SETTINGS_AUDIT.md) · [сокращённые правила тестирования](EXECUTION_RULES.md).

| Отдельный план фазы | Исполнительный промпт |
|---|---|
| [PLAN_S01-SOURCES](PLAN_S01-SOURCES.md) | [PROMPT_03-SOURCES-IMPORT](prompts/PROMPT_03-SOURCES-IMPORT.md) |
| [PLAN_S02-BINDINGS](PLAN_S02-BINDINGS.md) | [PROMPT_04-BINDINGS-IP](prompts/PROMPT_04-BINDINGS-IP.md) |
| [PLAN_S03-HWIR](PLAN_S03-HWIR.md) | [PROMPT_05-HWIR-OPT](prompts/PROMPT_05-HWIR-OPT.md) |
| [PLAN_S04-OPTIMIZATION](PLAN_S04-OPTIMIZATION.md) | [PROMPT_05-HWIR-OPT](prompts/PROMPT_05-HWIR-OPT.md) |
| [PLAN_S05-RTL](PLAN_S05-RTL.md) | [PROMPT_06-RTL](prompts/PROMPT_06-RTL.md) |
| [PLAN_S06-SIMULATION](PLAN_S06-SIMULATION.md) | [PROMPT_07-SIM-CPU](prompts/PROMPT_07-SIM-CPU.md) |
| [PLAN_S07-VERIFICATION](PLAN_S07-VERIFICATION.md) | [PROMPT_08-VERIFY-TRACE](prompts/PROMPT_08-VERIFY-TRACE.md) |
| [PLAN_S08-PHYSICAL](PLAN_S08-PHYSICAL.md) | [PROMPT_09-PHYS-ANALYTICS](prompts/PROMPT_09-PHYS-ANALYTICS.md) |
| [PLAN_UXV2-ANALYTICS](PLAN_UXV2-ANALYTICS.md) | [PROMPT_09-PHYS-ANALYTICS](prompts/PROMPT_09-PHYS-ANALYTICS.md) |
| [PLAN_UXV2-BASE](PLAN_UXV2-BASE.md) | [PROMPT_02-SETTINGS-WELCOME](prompts/PROMPT_02-SETTINGS-WELCOME.md) |
| [PLAN_UXV2-COMPARE](PLAN_UXV2-COMPARE.md) | [PROMPT_10-COMPARE-REVIEW](prompts/PROMPT_10-COMPARE-REVIEW.md) |
| [PLAN_UXV2-CPU-RETIRE](PLAN_UXV2-CPU-RETIRE.md) | [PROMPT_07-SIM-CPU](prompts/PROMPT_07-SIM-CPU.md) |
| [PLAN_UXV2-DOCS](PLAN_UXV2-DOCS.md) | [PROMPT_01-SHELL-DOCS](prompts/PROMPT_01-SHELL-DOCS.md) |
| [PLAN_UXV2-IMPORT](PLAN_UXV2-IMPORT.md) | [PROMPT_03-SOURCES-IMPORT](prompts/PROMPT_03-SOURCES-IMPORT.md) |
| [PLAN_UXV2-QA](PLAN_UXV2-QA.md) | [PROMPT_12-QA-RELEASE](prompts/PROMPT_12-QA-RELEASE.md) |
| [PLAN_UXV2-REVIEW](PLAN_UXV2-REVIEW.md) | [PROMPT_10-COMPARE-REVIEW](prompts/PROMPT_10-COMPARE-REVIEW.md) |
| [PLAN_UXV2-SETTINGS-SETUP](PLAN_UXV2-SETTINGS-SETUP.md) | [PROMPT_11-TOOLS-HOST](prompts/PROMPT_11-TOOLS-HOST.md) |
| [PLAN_UXV2-TOOLS](PLAN_UXV2-TOOLS.md) | [PROMPT_11-TOOLS-HOST](prompts/PROMPT_11-TOOLS-HOST.md) |
| [PLAN_UXV2-TRACE](PLAN_UXV2-TRACE.md) | [PROMPT_08-VERIFY-TRACE](prompts/PROMPT_08-VERIFY-TRACE.md) |
| [PLAN_UXV2-WELCOME](PLAN_UXV2-WELCOME.md) | [PROMPT_02-SETTINGS-WELCOME](prompts/PROMPT_02-SETTINGS-WELCOME.md) |

## Порядок

1. P0: Settings/Welcome и Shell/Documents → SHA-bound artifact tabs, split, persisted preference, English/Русский, Setup Wizard (без EDA процесса).
2. P0: CPU/Retire, независимые Compare/Trace; P1: Source, Bindings, HWIR/MLIR, RTL, Simulation, Verification.
3. P1: Tool Center inspector только через существующий ToolProviders API, не через копию internal `ToolCenterHostSession`.
4. P1/P2: Physical/Analytics, explicit C# Template Wizard, Review, deferred release QA.

Не смешивать установку инструмента, профиль pin, фактическое инспектирование байтов и one-use approval. UIv2 **не запускает установщик или EDA при открытии**.

[Архитектура](../README.md) · [Delivery Plan](../DELIVERY-PLAN.md) · [Trust](../DATA-AND-TRUST.md)
