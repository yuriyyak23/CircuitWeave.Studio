# Фаза 7. HardwareBridge: переиспользование и миграция к общему Core producer

## Назначение и границы

Этот файл фиксирует фактическую роль двух соседних репозиториев HardwareBridge и целевую декомпозицию для общего HLS импорта. Он не делает Studio зависимой от текущего Intel8080 exporter. Цель — использовать Bridge как совместимый адаптер/комплект инструментов, а владельцем общего C# семантического анализа, HLS lowering и публикационного контракта сделать `CircuitWeave-main` Core. Не переносить специализированные доказательства или модели HybridCPU в общий импорт.

Проверка репозитория `C:\Users\Yuriy\Desktop\HybridCPU Compilers` на 2026-11-27: HEAD `1534f1cab1b7201eb0dc7522cb9e7a31bd2e5d37`. Рабочее дерево изменено: modified `Compilers/HybridCPU_Compiler/HardwareBridge_intel8080/Intel8080/AddMlirExport/HardwareBridge.Intel8080.AddMlir.csproj` и `Program.cs`; untracked `DraftInputSnapshot.cs` и `README.md` в `.../AddMlirExport`. Эти изменения являются чужой локальной работой; перед реализацией прочитать их актуальное содержимое и сохранить. Аудит не запускает сборку и не вносит изменений в Bridge.

В этой рабочей копии не найдено локальных `AGENTS.md` под репозиторием Bridge. Повторить поиск инструкций при реализации, если структура/checkout изменились.

## Что уже есть и что из этого подходит

### Общий `HardwareBridge`

- `Compilers/HybridCPU_Compiler/HardwareBridge/SourceSnapshot/BridgeSourceSnapshotV1.cs` задаёт полезный образец bounded, явного snapshot API: только переданные in-memory source texts, ссылки и root selectors; виртуальные пути; лимиты counts/bytes; SHA-256; обнаружение дублей и traversal; cancellation. Нет filesystem probing, reflection, загрузки assemblies или поиска типов по имени. SnapshotDigest сам по себе — самосогласованность, не аутентификация.
- `CompilerFacts/CompanionBridgeProjectionV1.cs` показывает typed invocation существующего Companion и защиту от изменения входов при передаче владения. Его конкретные Companion-типы принадлежат HybridCPU/CompilerFacts и не являются универсальным контрактом HLS.
- `HWIR/` содержит множество ручных/специализированных Bridge адаптеров для HybridCPU scheduling, admission, CSR, fault и scalar golden cases. В проекте `HWIR/HardwareBridge.Hwir.csproj` эти fixtures opt-in (`EnableBridgeHwirLegacyFixtures`); код закрепляет Core checkout, SHA, SDK и чистоту дерева. Это полезный паттерн pinning, но сами fixtures нельзя выдавать за общий frontend или переносить в общий профиль.
- `CompilerFacts/` и evaluated graph/capture инструменты могут служить референсом для producer facts только после выделения ограниченного, версионированного schema и удаления привязки к частным HybridCPU семантикам.

### `HardwareBridge_intel8080`

- `Intel8080/Program.cs`, `Model.cs`, `Invoke-Intel8080Analysis.ps1` и `ProjectInventory/` анализируют конкретный 8080 проект: Roslyn inventory, символы/зависимости/opcode dispatch, а также проектную инвентаризацию. Это факты анализа/кандидатные данные, не общий HLS lowering.
- `SourceSnapshot/BridgeSourceSnapshotV1.cs` и `BridgeSidecarCodecV1.cs` дают переносимые идеи для byte identity и ограниченных sidecar форматов.
- `Intel8080/AddMlirExport/Program.cs` — фиксированный специализированный producer для `ADD sum9`: проверяет ожидаемые формулы и pinned `Ops.cs`, `Flags.cs`, `Utils.cs`, строит только сумматорную HWIR модель и MLIR, затем сериализует loader-compatible Studio publication через Core exporter/writer. Не производит RTL, не компилирует произвольный импортируемый проект, не описывает полный ADD с флагами или CPU. Его receipt при наличии draft pin — producer claim и явно не удостоверяет host execution, аутентичность или admission.
- Add exporter имеет прямой `CircuitWeave-main` project/reference и использует API `CircuitWeave.Backend`, `CircuitWeave.HWIR`, `CircuitWeave.Contracts`, `CircuitWeave.Visualization.Export`. Следовательно, Bridge уже демонстрирует техническую возможность Core-owned artifact export, но конкретная реализация tightly coupled к одному профилю/операции и локальным путям/ревизиям.
- Ветка `HardwareBridge_intel8080` специально отделяет анализ/модели/частичный вручную написанный SystemVerilog и известные ограничения; transfer audit явно исключает перенос HybridCPU Companion, CIL facts и HWIR adapters как будто они были 8080 функциональностью.

## Целевая архитектура

1. **Core producer owns meaning.** Реализовать в `CircuitWeave-main` общий bounded request/response контракт профиля (см. фазы 1–4): exact snapshot + compiler profile + selected roots + companions/external metadata → classification/diagnostics + HWIR + backend artifacts + source lineage + manifest. Core владеет Roslyn semantic model, admission, специализацией, canonical HWIR, lowering, RTL и Studio publication. Никакой общей семантики не встраивать в Studio.
2. **Bridge becomes a thin producer adapter or is not on the critical path.** Выбрать один небольшой интерфейс вызова: in-process библиотечный контракт, либо версионированный bounded JSON request/response для закреплённого executable. Не поддерживать параллельно несовместимые форматы. Если Core реализует полностью требуемый producer и запускается host напрямую, не добавлять Bridge как второй компилятор.
3. **Reusable source snapshot.** Перенести/адаптировать идеи `BridgeSourceSnapshotV1`, но schema и digest должны быть Core-owned, иметь каноническую сериализацию, нормализацию путей и семантику digest. Bridge snapshot digest не переименовывать в Core digest и не считать подписанным доказательством.
4. **Companion discovery and contract.** Golden C# companion classes (`sealed` companion types/records с CircuitWeave HW attributes) и внешние YAML/JSON настройки должны приниматься только как явные файлы в snapshot/profile. Их schema, версия, owner, bindings к выбранным символам, строгие размеры и семантика принадлежат Core. Не искать автоматически соседние файлы за пределами разрешённого captured project. Attributes не изменяют исходные Golden HSL C#; companions sidecar и исходники имеют разные роли/identity.
5. **Bridge execution boundary.** Host Studio закрепляет бинарники/runtime/dependencies по SHA и версии, копирует полный комплект в private staging, запускает только после действия пользователя, ограничивает CPU/memory/time/processes/IO/network и отменяет/очищает процессное дерево. На Linux применять cgroups; на Windows — реальное поддерживаемое ограничение (Job Objects/ограниченный token/sandbox profile по доступности), не называть отсутствие Windows эквивалента изоляцией. Вывод в уникальный пустой каталог. Bridge сам не является sandbox.
6. **Result admission.** Studio проверяет bounded response, schema/version, все относительные пути, размеры/SHA, отсутствие reparse/path escape, однозначные artifact IDs и producer receipt. Receipt связывает входной snapshot digest и точные file SHA, профиль, версии Core/Bridge/backend, выбранные roots, compiler capture (если он предусмотрен контрактом), artifact IDs/SHA и итоговый manifest digest. Receipt не является независимым hardware verification.
7. **Single publication.** Core производит manifest и содержимое, принимаемое существующим `StudioWorkspaceLoader`; Studio после успешной валидации открывает именно эту публикацию и выбирает C# Sources. Studio не реконструирует HWIR/RTL из Bridge stdout, raw argv, временных путей или непроверенных отчётов.

## Пошаговая миграция

### 7.1. Зафиксировать реальную точку сопряжения

Инвентаризировать Core API и Studio host implementation на выбранных commit+dirty tree; составить таблицу полей, владельцев и текущих consumers для snapshot, companions, compiler profile, diagnostics, HWIR, RTL, source map, manifest и receipt. Определить существующие Core serializer/writer API и избежать второго формата публикации. Проверить фактическую команду и проект Add exporter на переносимость: абсолютный `artifactsRoot`, pinned file digests, внешние references, target framework, build outputs, source staging и receipt fields. Существующий dirty код сохранить и включить в анализ; не принимать README/receipt за уже работающий host.

### 7.2. Ввести один нейтральный Bridge/Core wire contract

Если отдельный процесс остаётся нужен, создать версионированный bounded schema (`schema`, `profileId/version`, `snapshot`, `companions`, `rootSelectors`, `limits`, `result status`, `diagnostics`, artifact descriptors). Установить максимумы размеров и количества до десериализации/аллокации больших буферов, reject unknown critical versions/fields, path traversal, абсолютные пути, duplicate IDs, case-fold collisions, несогласованные hashes, truncation, timeout и смешанный stdout/stderr протокол. В запросе не передавать host executable argv как семантический API. Любое расширение требует версии контракта.

Если выбран in-process NuGet/project reference, выделить Core-owned public producer API и оставить Bridge только интеграционными адаптерами. Не допускать двух владельцев compiler/profile/HWIR schemas.

### 7.3. Подключить 8080 как первый интеграционный fixture, а не как общий backend

Заменять `AddMlirExport` поэтапно: сперва подать его существующий exact source snapshot и ADD root в нейтральный контракт; затем Core выдаёт אותו `sum9` в составе общей publication, связав `Ops.cs` → выбранный `ADD` MethodDef/span → HWIR module/ports → backend artifact. Отдельно сообщать unsupported Flags/CPU semantics. После этого добавлять другие операции только через общий HLS profile и companions, а не копируя еще один `*MlirExport` проект.

Нельзя считать переписывание 8080 Bridge универсальным frontend. Динамическая диспетчеризация, mutable state, события, `ReadOnlyMemory`, I/O, memory-mapped video, interrupt timing и полный цикл CPU требуют независимого моделирования/контрактов; неподдержанное обязано получать диагностический статус. Узкий scalar-кандидат сохраняет candidate/structural status.

### 7.4. Сократить дублирование после совместимого результата

После получения Core-owned producer contract постепенно удалить/заморозить в Intel8080 Bridge генераторы специфичных publication/MLIR, если они дублируют Core. Оставить source/project inventory или ручные RTL fixtures только если у них есть самостоятельный пользовательский сценарий и закреплённый owner. Не копировать десятки `BridgeHwir*` классов в общий профайл. До этой точки специализированный exporter сохраняется как legacy fixture и должен быть явно помечен candidate-only.

## Первые кодовые изменения по проектам

| Репозиторий | Основная работа | Не делать |
|---|---|---|
| `CircuitWeave-main` | Producer request/response API, Core-owned HLS profile and companion schema, project snapshot/Roslyn admission, root/companion binding, canonical HWIR and RTL lowering, loader-compatible bundle, source map and receipt. Точные пути определить после текущего inventory. | Не принимать Studio draft inventory за semantic compiler capture; не переносить только 8080 формулы как общий lowering. |
| `CircuitWeave-Studio-main` | Использовать существующий loader; мастер создаёт bounded snapshot, показывает profile/companions и unsupported files; запускает проверенный host; валидирует receipt/artifact pins; открывает единую публикацию и C# Sources. См. фазу 5. | Не включать Roslyn compiler/admission или HWIR semantics в UI; не запускать `dotnet run`/Bridge напрямую без host. |
| `HybridCPU Compilers/HardwareBridge` | Только нужный тонкий adapter/SDK entry point после фиксации Core контракта; reuse source snapshot validation ideas и pinning. | Не использовать HybridCPU golden/Companion/CSR adapters как generic code-to-HWIR solution. |
| `HybridCPU Compilers/HardwareBridge_intel8080` | Сохранить специализированный analyzer/ADD candidate для compatibility/fixture; затем адаптировать его к common contract или оставить только diagnostics. | Не расширять его списком специализированных экспортёров на каждый класс/операцию. |

## Практические условия готовности

- Назван один владелец версии и кода каждой схемы; Core producer не ссылается на Studio assemblies.
- Два независимых HLS проекта используют один producer invocation; добавление проекта не требует нового `HardwareBridge_<project>` и ручного изменения exporter.
- Все selected source files и companions либо admitted/consumed, либо имеют явный unsupported/excluded reason. Точный mapping не определяется одинаковыми именами, timestamp или одинаковым digest без producer lineage.
- Host запускает полную закреплённую runtime closure; подмена DLL/assembly/runtime обнаруживается до запуска. Cancel/timeout завершает child process tree и не оставляет accepted publication.
- Результат открывается существующим `StudioWorkspaceLoader` с source, HWIR и только реально произведённым RTL. Неуспех backend отображается как отсутствие RTL/diagnostic, не как success.
- Bridge/Core/Studio revision pins и грязные/неотслеживаемые изменения задокументированы в receipt/launch record там, где они входят в сборку; `HEAD` без dirty snapshot не является identity.
- Сквозные проверки минимальны и направлены на два позитивных профиля, stale/tampered input, несовместимую schema и cancellation. Главная работа — API/producer/host, а не расширение набора доказательных тестов.

## Нерешённые решения перед кодом

1. Нужен ли Bridge отдельным доставляемым executable, или Studio host запускает Core-owned producer component? Принять по текущему механизму безопасной доставки, не создавать новый транспорт без нужды.
2. Какая ревизия Core и SDK является первой pin-able baseline, учитывая dirty Core tree? Сначала повторно проверить status и определить способ закрепить рабочие изменения.
3. Где именно в Core находится поддержанный C# HLS frontend и какие current public HWIR/backend APIs можно расширить без дублирования? Ответить по актуальному коду Core, а не по Bridge README.
4. Какая платформа host первая? Linux cgroups изолируют linux worker; не заявлять Windows изоляцию автоматически. Для основного Windows UI нужен фактический Windows containment implementation.
5. Какой минимальный companion schema связывает закрытые HLS-class операции, sealed companion metadata, параметры/width, state/clock/reset и external YAML/JSON? Начать с реально поддерживаемого scalar subset.
