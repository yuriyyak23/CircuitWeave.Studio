# UIv2 · дорожная карта Architecture 4.0

| Приоритет | Результат |
|---|---|
| P0 · приёмка RAM | Сквозной прогон structural v3 → выбор → exact staged v2 → accepted workspace → reopen. Проверить отказ при потерянном BridgePin, несовпадении pins, отмене и замене workspace. |
| P0 · capture и policy | Вместе с Core и HB замкнуть Actual8080 ADC, atomic policy/result и execution-bound evidence. Explicit P/E/Q остаются заблокированы до появления producer contract. |
| P1 · восемь стадий | Проверить S01–S08 на одной принятой публикации, включая навигацию, долгие операции, частичные результаты и точную привязку simulation/verification/physical evidence. |
| P1 · DSE и целевые метрики | Использовать текущие structural/Pareto и версии producer capabilities. Вводить новые execution models, цели и target metrics по отдельным контрактам Core. |

[Действующее состояние](../../../../docs/current/STATUS.md) · [Handoff RAM v3/v2](STUDIO_CORE_HB_HANDOFF_20261218.md) · [Критерии закрытия](08_EXECUTION_AND_ACCEPTANCE.md)

[State и lifecycle](02_STATE_AND_LIFECYCLE.md) · [Policy и capture](03_POLICY_AND_PROTOTYPE.md) · [S01–S04](04_HLS_STAGES_01_04.md) · [S05–S08](05_HLS_STAGES_05_08.md) · [UX и производительность](06_UX_PERFORMANCE.md) · [DSE и Qualification](07_ENGINEERING_DSE_QUALIFICATION.md)
