# Реестр открытых задач UIv2

[Единая очередь Studio, producer и External Tools](OPEN_STUDIO_QUEUE_2026-11-18.md). Срез объединённого кода приведён в [сводке](../PHASE_PROGRESS.md). Сверяйте задачи с текущим master и открытыми PR. Native Windows QA выполнена частично. Стартовый фокус кнопки открытия публикации подтверждён Windows UIA. Полная приёмка остаётся открытой.

| Приоритет | Направление | Следующая работа |
|---|---|---|
| P0 | [QA](PLAN_UXV2-QA.md) | Получить hosted CI с логами для проверяемого SHA и продолжить native acceptance. Проверить focus, UIA/Narrator, High Contrast, DPI и отсутствие неявных child processes. |
| P0 | [Воспроизводимость UI по скриншотам](#приёмка-дефектов-ui) | HWIR viewport, переключение вкладок, Light, компоновка Sources, подсветка SystemVerilog и MLIR. |
| P0 | [Shell](PLAN_UXV2-BASE.md) / [Docs](PLAN_UXV2-DOCS.md) | Нативная приёмка разделителей, малых окон, TabView, split focus и точного восстановления. |
| P0 | [Compare](PLAN_UXV2-COMPARE.md) / [Trace](PLAN_UXV2-TRACE.md) | Проверить устаревание и фокус. Added/Removed/Changed, парная навигация и source→RTL ждут точного producer-контракта. |
| P0 | [CPU Retire](PLAN_UXV2-CPU-RETIRE.md) | Нативная приёмка таблицы и поиска sequence. Golden↔RTL alignment и typed lanes ждут producer clock/scope и probe schema. |
| P0/P1 | [Settings](PLAN_UXV2-SETTINGS-SETUP.md) | Проверить native picker, ACL и покрытие локализацией; S08 fixed chrome локализован, S01–S07 и native language QA остаются открыты. Tool Center уже использует единый снимок выбранного профиля. |
| P1 | [Welcome](PLAN_UXV2-WELCOME.md) | Предусмотреть опциональное уведомление об устаревании публикации и проверить нативный first-run UX. |
| P1 | [Sources](PLAN_S01-SOURCES.md) | Вложенные типы и точная навигация по достижимости. Опубликованные зависимости доступны постранично с фильтром. Roslyn mapping остаётся у producer. |
| P1 | [Bindings](PLAN_S02-BINDINGS.md) | Типизированные SystemRDL, PeakRDL и FuseSoC, producer resolver/qualification. |
| P1 | [HWIR](PLAN_S03-HWIR.md) | Нативные измерения графа 10k, focus, viewport и cancellation. Semantic cross-probe требует producer identity. |
| P1 | [Optimization](PLAN_S04-OPTIMIZATION.md) | Pass timeline ждёт [версионированного журнала](../../Contracts/S04_PASS_EXECUTION_JOURNAL_PROPOSED.md). |
| P1 | [RTL](PLAN_S05-RTL.md) | Диагностика с позицией ждёт SHA артефакта и span от producer. Нативная приёмка больших документов. |
| P1 | [Simulation](PLAN_S06-SIMULATION.md) | Большие VCD, нативная приёмка навигации по маркерам A/B, закреплённым сигналам и файлового экспорта. Ограниченные CSV и SVG доступны через буфер обмена и сохранение нового файла. Внешний viewer требует approved host. |
| P1 | [Verification](PLAN_S07-VERIFICATION.md) | Witness/assumptions/first mismatch ждут exact scope и независимого verifier. |
| P1 | [Tools](PLAN_UXV2-TOOLS.md) | Проверить нативное чтение и пагинацию runtime pins. Runtime closure и одноразовое разрешение запуска остаются у ToolProviders/security. |
| P1/P2 | [Analytics](PLAN_UXV2-ANALYTICS.md) | Нативные измерения. Доступны счётчики по типам узлов HWIR и диапазонам разрядности объявлений VCD с provenance. |
| P2 | [Physical](PLAN_S08-PHYSICAL.md) | Типизированные данные по путям для гистограммы Timing и native clipboard QA и [producer scope для signoff](../08-PHYSICAL-CONTRACT-PROPOSAL.md). |
| P2 | [Import](PLAN_UXV2-IMPORT.md) | Native picker, ACL/reparse и проверки коллизий при параллельной записи. Имена и каталог уже перепроверяются перед созданием. |
| P2 | [Review](PLAN_UXV2-REVIEW.md) | Нативная проверка orphan handling для сессионных SHA-bound закладок и редактирования заметок, приватный экспорт с явным подтверждением. |

## Приёмка дефектов UI

Проверить на Windows с публикацией HybridCPU stage-aware fault winner из
пользовательского сценария. Статус проверки — `NotRun`.

- HWIR: Fit на окне с длинным вертикальным рядом узлов, затем панорамирование
  и изменение размеров. Граф обрезается по области просмотра, фон и панель
  состояния остаются неподвижны.
- Вкладки: открыть несколько стадий и артефактов, переключить мышью и
  клавиатурой, закрыть активную вкладку и повторить в split. Выбранная вкладка
  показывает соответствующий документ.
- Settings: переключить Light, Dark и System, применить, закрыть и открыть
  приложение. Проверить фон, текст, контролы, читаемость и High Contrast.
- RTL и Optimization: проверить подсветку на обычной и следующей странице,
  включая комментарии, числа и неполные строки. Копирование сохраняет текст.
- Sources: открыть большой список символов, выделить исходник, показать
  детали. Область кода сохраняет приоритет, вторичные действия и сведения
  доступны по запросу, длинные идентификаторы читаемы в пределах панели.
