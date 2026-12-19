# Открытые границы Studio

| Владелец | Условие закрытия |
|---|---|
| Studio, Core, HB | На согласованных pins выполнить structural v3 → exact staged publication → accepted workspace → authoritative reopen. Зафиксировать отказ при stale pins, отмене и недоступной authority. |
| Core и Studio · ADR-0023 / F06 / RF6-F03 | Закрепить execution isolation, requested/applied mode, session/result, run и manifest в атомарном producer contract. Для Qualification требуется независимое решение. |
| HB и Core · Actual8080 ADC | Замкнуть SDK, imports, packages и generator inputs. Получить доверенную execution-bound attestation на свежем захвате. |
| Core · ранжирование RAM | e2997d1 · Studio запрашивает architecture-capabilities/v1 и ram-ranked-v1 после отдельного одобрения на runtime исходного v3. Выбор Core проверяется по Pareto и checkpoint pins. Для сохранения нужен отдельный exact staged run и принятый workspace. Проверка на образе NotRun. |
| Core · temporal exploration | e2997d1 · Studio подключает temporal-structural-v1 для одного scalar root с interface schedule и пределом 4–18 enabled edges. Для публикации выбранного варианта нужен контракт возобновления по закреплённому HWIR. Текущий discovery сообщает checkpoint Unsupported. Проверка на образе NotRun. |
| HB · повторное открытие RAM | Для `CSharpHlsBridgeWorkspace.CatalogSession.OpenPhysical` подтвердить на закреплённом SDK выдачу BIR, Architecture и HWIR в рамках одной аренды с проверкой исходного project pin и retention id. При отказе authority исключать пакет из сравнения. Если отказ относится к активному пакету, сохранять последний принятый снимок с отметкой stale. |
| Studio · S06–S08 | Подтвердить привязку simulation, waveform и functional/temporal evidence к exact design. Для target flow требуются закреплённые инструменты, входы и результат запуска. |

[Действующий план Studio](../../src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/README.md) · [Очередь Core, HB и Studio](../../../CircuitWeave-main/docs/TODO.md)
