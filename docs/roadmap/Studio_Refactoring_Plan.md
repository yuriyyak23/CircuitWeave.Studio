# План модернизации CircuitWeave Studio

Срез от 23.11.2026. Studio HEAD `6dc41b3`, Core HEAD `23c01bf`. При сверке в обоих деревьях есть локальные изменения. Для проверки релиза нужен результат с точным SHA и отдельно зафиксированным состоянием дерева.

**Граница платформ:** основной продукт — Windows CircuitWeave Studio. Непосредственный запуск, UI-портирование и standalone packaging Studio под Linux сейчас не планируются. Linux-специфичный runtime/host support допустим только в объёме, необходимом для запуска или обслуживания approved external tools под Windows через WSL; это не означает поддержку Linux-версии Studio. Изоляционные свойства WSL должны оцениваться только по отдельному security/evidence gate.

| Приоритет | Долг и владелец | Критерий закрытия |
|---|---|---|
| P0 · STUDIO-QA | Studio: CI проверяемой ревизии и приёмка основного UIv2 | Restore, Release x64 build и smoke с доступными шагами и логами. Покрыть изменения общих зависимостей и обеспечить проверку master. Отдельно открыть окно и реальную публикацию, проверить tabs/split, клавиатуру и фокус, UIA/Narrator, High Contrast, DPI и отсутствие неявных EDA-процессов. |
| P0 · STUDIO-E2E | Core + Studio: сквозной сценарий современного bounded candidate | Зафиксировать producer SHA, SDK и вход, получить публикацию штатным publisher, открыть штатным loader и в UIv2. Проверить инвентарь стадий и диагностические fallback. Негативы: wrong SHA/length, отсутствующий файл, неподдерживаемая схема, незавершённая публикация, отмена и сохранение last-good. |
| P0 · STUDIO-ADMISSION | Studio Integration + QA: нагрузка и смена публикаций | Измерить admission, staging, повторный SHA, память и отмену при больших VCD, source inventory и графах около 10k. Управляемые тесты конкурентной замены и повторного открытия подтверждают отсутствие смешения ревизий и сохранение last-good. Измерения фиксируют вход, лимиты и конфигурацию машины. |
| P0 · STUDIO-IDENTITY | Core публикует, Integration допускает, UIv2 показывает точные связи | Начать с одной связи source↔HWIR↔RTL для bounded candidate. Проверять exact artifact ID/SHA, symbol/span, module/instance, bit range и transform lineage. Неверный SHA, отсутствующий или неоднозначный endpoint дают явный отказ. MLIR, VCD и verifier findings подключаются по отдельным опубликованным связям. |
| P0 · STUDIO-PROVENANCE | Studio + Core: общая проекция происхождения по стадиям | Переиспользовать Evidence Matrix и существующие модели доверия. Отдельно показывать состояние артефакта, наблюдаемое исполнение, source admission и независимое hardware evidence. Отдельные fixtures для недоступной, устаревшей и неоднозначной связи. |
| P1 · STUDIO-CSC | Core + Studio: bounded Compiler Provenance Inspector | Версионированная проекция closure и выбранных source entries, MethodDef, generated outputs, PE/PDB identity и причин отказа. Для argv определить безопасный публикуемый набор полей. Архивные capture остаются у владельца. Studio показывает только допущенные данные и сохраняет статус unqualified software facts. |
| P1 · STUDIO-PASSES | Core journal → Integration admission → S04 UI | Версионированный атомарный журнал с точными входами и выходами, состояниями и длительностями. См. [предлагаемый контракт](../../src/CircuitWeave.Studio.UIv2/docs/Contracts/S04_PASS_EXECUTION_JOURNAL_PROPOSED.md). |
| P1 · STUDIO-TEMPORAL | Core verification + Studio: typed CPU/retire и witness | Согласовать clock/timebase, context/lane, retire и first mismatch. Допускать только данные с точными scope и authority. 4 SMT × 8 lanes и Golden↔RTL alignment остаются зависимостями producer. |
| P2 · STUDIO-RELEASE | Studio + владельцы интеграций | Physical reports требуют scoped timing/target/corner/constraints. Approved viewers требуют отдельной проверки разрешения, runtime и lifecycle. Packaging требует результатов CI, provenance, подписи и clean install. |

Сначала выполнить QA, producer-consumer E2E и проверку admission. Затем подключать точные связи и общую проекцию стадий, начиная с уже доступной producer-публикации. Планы отдельных рабочих областей, включая настройки, вкладки и доступность, ведутся в [планах UIv2](../../src/CircuitWeave.Studio.UIv2/docs/strategy/migration/README.md).

## Подтверждённый прогресс и оставшаяся работа

| Область | Подтверждено | Открыто |
|---|---|---|
| Windows QA | В журнале 23.11 зафиксированы локальные Release x64 build и smoke. Штатный Windows UIA API подтвердил фокус кнопки открытия публикации при старте. | Hosted CI для проверяемого SHA, возврат из sample и точных вкладок, отмена автофокуса при вводе, Narrator, High Contrast, DPI и полная клавиатурная навигация. См. [QA](../../src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-QA.md). |
| UIv2 | Общая MRU для стадий и артефактов, keyboard-разделители, опциональный watcher с явной перезагрузкой, пассивный Tool Center, RU/EN для части Settings, Bindings и HWIR. Для Theme подтверждены Finish/restart и Cancel на изолированной сборке. | Реальные сценарии watcher и смены ревизии, приёмка всех полей Settings, оставшаяся локализация и доступность. |
| Producer → Studio | Чистые Core `9d0b4b9` и Bridge `e0fdfde` выпустили MultiplyWord candidate. 23.11 тот же SHA/manifest повторно прошёл 15 ConsumerE2E checks и открылся в Release UIv2; Overview и HWIR согласованы, StructuralOnly. Stage-aware v4 также прошёл 14 file-only checks и native spot-check. | Нет publication из текущего dirty Core HEAD `23c01bf5`. Core V3 audit намеренно отказывает до CWR3; RTL/formal/source admission остаются отдельными. Для разблокировки current-producer E2E Core owner публикует Studio manifest от точной объявленной Core/Bridge revision и tree state (для dirty tree — digest patch/tree) и передаёт manifest SHA + root. |
| Admission | Полностью pinned артефакты читаются через handle-bound reader. WorkspaceReload покрывает last-good, замену manifest и pinned RTL, усечение при копировании. Неполные v1 pins читаются с диагностикой. | Остаточные риски manifest pointer, sidecars и дополнительных чтений. Нагрузочный baseline MultiplyWord мал: 14 узлов/25 рёбер и отдельный прогон VCD около 4,47 МБ. Нужны реальные большие наборы, отмена и воспроизводимые измерения. |
| Tools | UIv2 пассивно показал выбранный профиль. Машинная сверка 23.11 зафиксировала совпадение 10 executable и 656 объявленных runtime pins. | Host approval, CLI-version, runtime closure и lifecycle. См. [External Tools](External_Tools_Refactor_Plan.md). |

## Producer baseline

Core публикует bounded кандидаты и развивает staged Bridge/Csc transport. По локальному отчёту Core capture-v2 содержит фактические response-файлы, cwd и порядок аргументов для пяти Csc tasks. Повторный запуск pinned SDK в изолированном исходном корне сопоставил 44 из 44 зарегистрированных PE/PDB хешей. Ранний вывод об отсутствии response bytes относится к прежнему capture. Эта проверка подтверждает локальную повторяемость зарегистрированных выходов. Независимый Core replay и допуск точной closure, изоляция generators/analyzers, согласованный набор Processor selectors и trusted handoff остаются открытыми.

V2 staged transport и V3 linkage описывают candidate facts. Найденные в изменённом дереве варианты V3/V4 и transport fixtures требуют сверки с текущим CLI и контрактом перед использованием. Совпадение Csc outputs, точный MethodDef и структурный artifact не поднимают источник до admitted или hardware evidence. Studio потребляет версионированную bounded публикацию через существующий loader. См. [producer backlog для Studio](CIRCUITWEAVE_COMPILER_TODO.md).

Следующий шаг: расширить native keyboard/UIA acceptance и проверить last-good при ошибке в GUI; затем согласовать одну точную producer-owned связь между стадиями. Долг отдельных UI областей и проверяемые сценарии ведутся в планах UIv2. [Очередь UIv2](../../src/CircuitWeave.Studio.UIv2/docs/strategy/migration/OPEN_ITERATION_REGISTER_2026-11-18.md) · [Промпт модернизации](Studio_Modernization_Prompt.md).

### Launch checkpoint 23.11.2026

Корневой launcher и профиль запуска направлены в UIv2; зависимости UIv2 от прежнего дерева устранены. Чистая архивная копия с наложенными изменениями открыла sample по пути с пробелами. Текущий UIv2 открыл MultiplyWord и Core stage-aware fault-winner publication; для обеих проверены Overview и HWIR через штатный loader/UI. Native keyboard spot-check подтвердил Ctrl+Tab/Ctrl+Shift+Tab и Enter-переход из Overview в Verification, включая фокус в Evidence Matrix search. Малый malformed-manifest GUI сценарий подтвердил stale last-good и восстановление повторным открытием. Полная keyboard/Narrator/High Contrast/DPI, cancel/watcher GUI acceptance остаются открытыми. Подробности, точные ревизии и NotRun: [локальный checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md). Следующий приоритет — продолжить доступные native accessibility/system-mode gates; повторить current-producer ConsumerE2E сразу после публикации Core owner от точной объявленной revision/tree state, затем согласовать точную межстадийную связь.

### Native High Contrast gate follow-up 23.11.2026

Windows Settings allowed applying the built-in `Сумерки` contrast scheme and visibly changed system colors; `Нет` was applied afterward to restore the starting appearance. The UIv2 windows remained minimized and the CUA host could not restore them. App rendering under High Contrast, Narrator, and DPI remain **NotRun**. Continue native acceptance when a visible UIv2 window can be kept available while changing the system mode.

### Локальная повторная проверка 23.11.2026

На Studio HEAD `6dc41b37c8da8bd64cc55be836bc911a641af86a` с незакоммиченным деревом Release x64 build UIv2 прошёл (0 предупреждений/ошибок), UIv2 smoke — 1,041 checks, WorkspaceReload — PASS, WorkspaceSecurity — PASS с пропуском symlink fixture из-за привилегий. MultiplyWord и stage-aware ConsumerE2E прошли 15 и 14 checks. Hosted CI неизвестен. Core и HardwareBridge остаются dirty; публикация от текущего Core tree не найдена. Полные детали и ограничения — в [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### High Contrast spot-check UIv2 23.11.2026

На открытой stage-aware публикации Windows-схема `Сумерки` подтвердила различимость меню, вкладок, кнопок, узлов графа и инспектора на HWIR-странице; UIA оставался доступен и сообщал фокус в поиске HWIR. После проверки применено `Нет`, исходная системная и UI-палитра вернулась. Это закрывает только один визуальный spot-check. Narrator, DPI, другие страницы и полная клавиатурная приёмка открыты. Подробности в [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### Native keyboard repeat UIv2 23.11.2026

Повторная проверка на stage-aware публикации подтвердила Ctrl+Tab SystemVerilog → HWIR с фокусом UIA в поиске узла и Ctrl+Shift+Tab HWIR → Verification с фокусом UIA в Evidence Matrix search. После Tab/Shift+Tab screenshot показывал контур на вкладке Verification, тогда как UIA всё ещё сообщала Evidence Matrix search. Маршрутизация работает; соответствие видимого и сообщаемого фокуса остаётся открытым. Narrator, DPI и полная клавиатурная приёмка не закрыты. См. [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### DPI spot-check UIv2 23.11.2026

Windows Display Settings showed 100% at 1920×1080. Temporarily applied 125% with stage-aware Verification open; menu, navigator, tabs, evidence controls/card, footer and UIA controls remained present without viewport clipping. Restored 100% and verified return to normal UI. Это ограниченная проверка двух scale values на одном разрешении; multi-monitor, resize, all-page and DPI-awareness qualifications плюс Narrator остаются открытыми. Подробности в [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### Narrator launch spot-check UIv2 23.11.2026

Win+Ctrl+Enter запустил Narrator; стартовый экран закрыт, UIv2 вернулся в Verification, где UIA показала поиск Evidence Matrix и ожидаемый NotRun. Narrator выключен. Подтверждены только запуск и наличие UIA-дерева; речевые объявления и навигация экранным диктором остаются NotRun. Подробности в [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### Sources UIA spot-check UIv2 23.11.2026

UIA exposed the bounded Sources summary (25,000 records, 25,157 tree rows), read-only captured-source editor and a page of lines 82–201/399 on the stage-aware snapshot. Это подтверждает наличие проекции в одной runtime-сцене, не производительность, identity всей публикации или полный keyboard/Narrator acceptance. Открытие/прокрутка GUI и latency остаются NotRun; см. [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md) и [S01](../../src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S01-SOURCES.md).

### Повторная локальная проверка UIv2 и доступной Core publication 23.11.2026

На dirty Studio HEAD `6dc41b37c8da8bd64cc55be836bc911a641af86a` Release x64 build прошёл (0 предупреждений/ошибок), UIv2 pure smoke — 1,041 checks. ConsumerE2E прошёл 15 checks для MultiplyWord clean-baseline manifest SHA `441e9fb32d358b36d353cf225b2e08c6ea82b328e9da7f7dd6443d622212581a`; это не публикация текущего dirty Core. Более новый AddWord capture/repro содержит receipts, не `studio.project.json`. Локальных CI-логов нет, `gh` отсутствует, публичный Actions API exact-SHA запрос ответил 404; CI остаётся Unknown. См. [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### Clean-source launch UIv2 23.11.2026

Из source snapshot без `bin/obj` запущен корневой CMD с `--project` и абсолютным Core-путём публикации с пробелами; видимое окно UIv2 показало MultiplyWord как Snapshot 1, StructuralOnly / NOT VERIFIED. Visual Studio profile указывает на тот же csproj, IDE не запускалась. Debug build при первом запуске выдал 82 warning, ошибок сборки не было. Installer и exact git-clean checkout ещё не квалифицированы; отдельный процессный snapshot не является непрерывным мониторингом. [README](../../README.md) теперь показывает штатный CMD/`--project`; детали в [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### Native Physical layout follow-up 23.11.2026

Заголовок `СОСТОЯНИЕ АРТЕФАКТА` в Physical prerequisites обрезался в русском UI при фиксированной ширине 115 DIP. Добавлен перенос текста; Release x64 build прошёл без предупреждений/ошибок, smoke — 1,041 pure checks, и native screenshot на MultiplyWord подтвердил две полностью видимые строки при 100%. Physical по-прежнему показывает `Unsupported`/`Unknown`/`NotSupported`, без signoff. На Verification → stage navigation наблюдалось расхождение: видимый focus outline переходил между Stage-кнопками, UIA всё ещё называла Evidence Matrix search; Enter на визуально сфокусированной Physical Design открыл страницу. Это локальная native spot-check, не полная проверка keyboard/UIA/Narrator. Narrator speech и полный keyboard/focus, High Contrast на Physical и DPI/page matrix остаются `NotRun`; см. [UX QA](../../src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-QA.md), [S08](../../src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S08-PHYSICAL.md) и [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

Повторный focus repro подтвердил, что CUA UIA summary и видимая keyboard focus рамка расходятся и меняются независимо; источник ещё не локализован между app и accessibility adapter. Это не основание менять tab order. Точный native `AutomationElement.FocusedElement` trace и Narrator speech остаются следующими требованиями для закрытия keyboard/accessibility acceptance.

В той же acceptance-итерации на MultiplyWord открыты Overview, Verification и Physical Design: `Ctrl+Tab` выбрал Verification, `Ctrl+Shift+Tab` — Overview, `Ctrl+W` закрыл Physical Design и вернул Overview при сохранённой Verification. Это частичная положительная проверка stage tabs; порядок полного MRU-цикла, артефактные вкладки, split focus/close, resize и узкое окно остаются `NotRun`. Ссылки: [UX QA](../../src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-QA.md), [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### External Tools host boundary recheck · 2026-11-23

На dirty Studio HEAD `6dc41b37c8da8bd64cc55be836bc911a641af86a` `EXT03.Viewers` прошёл 26 hermetic cases; `EXT10.ToolPanels` — 76 assertions. Отдельная пассивная `--validate-profile` команда завершилась exit 0: 10 executable SHA/native-x64 PE pins и настроенные runtime maps совпали; startup validation не запускала инструменты. Команды, ограничения и результаты записаны в [External Tools queue](External_Tools_Integration_Queue.md), [EXT03](../implementation/EXT03_Viewers.md) и [External Tools plan](External_Tools_Refactor_Plan.md). Реальные Graphviz/GTKWave/EDA процессы, CLI version probes и Windows viewer lifecycle не запускались. PHYS-EXT-01 остаётся blocked на reviewed input broker и Core-owned stage IO contract.

### Producer publication follow-up · 23.11.2026

The latest available filesystem publications were exercised with the new generic ConsumerE2E mode. The Nov-23 manifest is clean-baseline MultiplyWord (`441e9fb32d358b36d353cf225b2e08c6ea82b328e9da7f7dd6443d622212581a`); the Nov-21 raw candidate is `60000e8b3e3d4ce9ae3bb96196f8f973ebb45db21143f6de52e321d942a0be78`, whose embedded receipt names Core `b5c44685197a40df99a4d48891120b12475c6ca5`. Both load correctly, but neither proves publication from current dirty Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75`. Exact current-tree publication remains open with the owner; see [checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### Admission/reload smoke follow-up · 23.11.2026

`WorkspaceSecurity.Smoke` and `WorkspaceReload.Smoke` passed after adding the generic publication ConsumerE2E mode. Security covered wrong/mutated SHA, missing pins, size and path refusal, cancellation-before-open, and pinned-handle mutation; the Windows symbolic-link privilege fixture was skipped. Reload smoke passed. Exact commands and limits are recorded in the [launch checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

### External Tools fixture recheck · 23.11.2026

`CircuitWeave.Studio.GraphLayout.Smoke` passed on its native test-apphost fixture; `EXT10.ToolPanels` passed 76 assertions. The fixture is not Graphviz. UIv2 still has no `GraphvizApprovedHost` caller, so product launch and actual render remain `NotRun` and are tracked in [technical debt](../technical-debt/TODO.md). The Core S08 test passed 57 data-only + 24 synthetic checks, while real EDA/signoff remains blocked. See the [External Tools queue](External_Tools_Integration_Queue.md) and [S08 plan](../../src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S08-PHYSICAL.md).

### EXT11 large-corpus loader observation · 23.11.2026

The pinned local `dispatch-signedrem` candidate (manifest SHA-256 `968da08b4a80b1450c426c7bcb32165fc7a46c8645772ff4fed9348c7c6ebbc7`, 94,744,517 artifact bytes) passed two same-input loader/index benchmark runs: admission 4,487–5,383 ms, graph 8,911 nodes / 24,464 edges, CSR build 64 ms, and VCD indexing of 21.5 MB / 551,091 events in 1,197–1,241 ms. These are reader-side measurements with uncontrolled file cache, from an unqualified candidate publication; they do not establish current-Core provenance or GUI responsiveness. Cancellation injection passed. Graphviz, Wellen and GUI latency remain `NotRun`. Details and exact command are in [EXT11 performance notes](../implementation/EXT11_Performance.md). The next performance step is a separately measured native GUI scenario and a publication pinned to the exact current Core revision, once available.
