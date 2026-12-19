# Открытые границы Studio

| Владелец | Условие закрытия |
|---|---|
| Studio, Core, HB | На согласованных pins выполнить structural v3 → exact staged publication → accepted workspace → authoritative reopen. Зафиксировать отказ при stale pins, отмене и недоступной authority. |
| Core и Studio · ADR-0023 / F06 / RF6-F03 | Закрепить execution isolation, requested/applied mode, session/result, run и manifest в атомарном producer contract. Для Qualification требуется независимое решение. |
| HB и Core · Actual8080 ADC | Замкнуть SDK, imports, packages и generator inputs. Получить доверенную execution-bound attestation на свежем захвате. |
| Studio + Core · ранжирование RAM | Подтвердить на закреплённом образе opt-in ram-ranked-publication-v1, повторное открытие и exact replay с исходным ranked-report.json. Проверить отказ при несовпадении report, invocation, lineage и manifest. |
| Core · temporal exploration | Определить отдельный checkpoint contract для точного replay выбранного temporal варианта. Текущий discovery сообщает Unsupported. |
| Studio + HB · scalar resume и restart | Подключить discovery scalar-resume-v1, передавать Semantic/Bir stage keys и закреплённый schedule в общий HB workspace. Для отдельной команды reopen владелец deployment должен передать в AttachCatalog approved reuse pins, deployment pins и acquireCurrent. Сборка с SDK и reacquire после restart не подтверждены. |
| HB · повторное открытие RAM | Для `CSharpHlsBridgeWorkspace.CatalogSession.OpenPhysical` подтвердить на закреплённом SDK выдачу BIR, Architecture и HWIR в рамках одной аренды с проверкой исходного project pin и retention id. При отказе authority исключать пакет из сравнения. Если отказ относится к активному пакету, сохранять последний принятый снимок с отметкой stale. |
| Studio · S06–S08 | Подтвердить привязку simulation, waveform и functional/temporal evidence к exact design. Для target flow требуются закреплённые инструменты, входы и результат запуска. |

[Действующий план Studio](../../src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/README.md) · [Очередь Core, HB и Studio](../../../CircuitWeave-main/docs/TODO.md)
