# CircuitWeave Studio UIv2 — вход в актуальную документацию

**Срез:** 18 ноября 2026, master `e6749d7f2af6b0eb8c48b97c325d21611d5224e1`. Исходники PR [#39–#48](https://github.com/yuriyyak23/CircuitWeave.Studio/pulls?q=is%3Apr+is%3Amerged) объединены. Это **source-merge**, не Windows build/native QA и не independent hardware evidence.

**С чего начать:**
- [Актуальный post-merge статус 8 стадий и общих UX](strategy/PHASE_PROGRESS.md)
- [Реестр 20 независимых незакрытых направлений, приоритеты, blockers и ссылки](strategy/migration/OPEN_ITERATION_REGISTER_2026-11-18.md)
- [Один общий промпт для итеративных маленьких Draft PR](strategy/migration/prompts/PROMPT_CONTINUE_INDEPENDENT_ITERATIONS.md)
- [20 детальных планов миграции](strategy/migration/README.md) и [12 узких тематических промптов](strategy/migration/prompts/README.md)
- [Единые короткие правила исполнения/тестов](strategy/migration/EXECUTION_RULES.md) · [Wiring/settings audit](strategy/migration/WIRING_AND_SETTINGS_AUDIT.md)

## Список 20 планов

| Стадии S01–S08 | Общие UIv2 UX-итерации |
|---|---|
| [S01 Sources](strategy/migration/PLAN_S01-SOURCES.md) | [UXV2-BASE](strategy/migration/PLAN_UXV2-BASE.md) |
| [S02 Bindings](strategy/migration/PLAN_S02-BINDINGS.md) | [UXV2-DOCS](strategy/migration/PLAN_UXV2-DOCS.md) |
| [S03 HWIR](strategy/migration/PLAN_S03-HWIR.md) | [UXV2-SETTINGS-SETUP](strategy/migration/PLAN_UXV2-SETTINGS-SETUP.md) |
| [S04 Optimization](strategy/migration/PLAN_S04-OPTIMIZATION.md) | [UXV2-WELCOME](strategy/migration/PLAN_UXV2-WELCOME.md) |
| [S05 RTL](strategy/migration/PLAN_S05-RTL.md) | [UXV2-COMPARE](strategy/migration/PLAN_UXV2-COMPARE.md) |
| [S06 Simulation](strategy/migration/PLAN_S06-SIMULATION.md) | [UXV2-REVIEW](strategy/migration/PLAN_UXV2-REVIEW.md) |
| [S07 Verification](strategy/migration/PLAN_S07-VERIFICATION.md) | [UXV2-CPU-RETIRE](strategy/migration/PLAN_UXV2-CPU-RETIRE.md) |
| [S08 Physical](strategy/migration/PLAN_S08-PHYSICAL.md) | [UXV2-TRACE](strategy/migration/PLAN_UXV2-TRACE.md) |
| | [UXV2-IMPORT](strategy/migration/PLAN_UXV2-IMPORT.md) |
| | [UXV2-TOOLS](strategy/migration/PLAN_UXV2-TOOLS.md) |
| | [UXV2-ANALYTICS](strategy/migration/PLAN_UXV2-ANALYTICS.md) |
| | [UXV2-QA](strategy/migration/PLAN_UXV2-QA.md) |

**Приоритеты и next actions у этих планов различаются.** Их исторические заголовки `Planned/NotImplemented` не следует воспринимать как live status после merge; использовать [реестр](strategy/migration/OPEN_ITERATION_REGISTER_2026-11-18.md) и проверку исходников актуального master.

## Нормативные границы

[Architecture](ARCHITECTURE.md) · [Security](SECURITY.md) · [Implementation roadmap](IMPLEMENTATION_ROADMAP.md) · [Shared UX](strategy/SHARED-UX.md) · [Data & trust](strategy/DATA-AND-TRUST.md) · [Acceptance](strategy/ACCEPTANCE.md) · [Delivery plan](strategy/DELIVERY-PLAN.md) · [Implementation ledgers](implementation/) · [Contract proposals](Contracts/).

UIv2 — WinUI 3 / .NET 11 read-only проект над admitted immutable `StudioWorkspaceSession`; не создаёт EDA executor, registry, второй source-map/SV parser и independent verifier. External tools — [внешний roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md), а не встроенная Studio-подсистема.
