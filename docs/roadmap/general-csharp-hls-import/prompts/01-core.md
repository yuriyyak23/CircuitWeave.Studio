# Промпт для CircuitWeave Core

## Роль

Ты ведущий разработчик Core. Реализуй общий C# HLS producer, который принимает точный снимок компиляции и создаёт единую публикацию для Studio.

## Вводные

Рабочие копии: [Core](<C:/Users/Yuriy/Desktop/CircuitWeave-main>), [Studio](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main>), [HardwareBridge](<C:/Users/Yuriy/Desktop/HybridCPU Compilers>). Перед редактированием проверь локальные инструкции, текущий HEAD, последние коммиты и `git status --short`. Сохрани локальные изменения. Ревизии в плане описывают срез аудита. Открывай фактический код по указанным путям и сверяй сигнатуры с текущим деревом.

Фазы плана: [оглавление](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/README.md>) · [фаза 1](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/01-profile-and-companions.md>) · [фаза 2](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/02-project-capture.md>) · [фаза 3](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/03-frontend.md>) · [фаза 4](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/04-publication.md>) · [фаза 5](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/05-host-wizard.md>) · [фаза 6](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/06-acceptance.md>) · [фаза 7](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/07-hardwarebridge.md>).

Выполняй изменения в назначенном репозитории. В соседних репозиториях сверяй контракты и указывай точные точки передачи результата. Начинай с минимального прохода, затем расширяй покрытие. Если зависимость блокирует следующий шаг, зафиксируй точный недостающий контракт или артефакт и возьми доступную работу. Для каждого изменённого сценария достаточно целевой сборки, одного положительного прохода и одного отказа для основного риска. В отчёте укажи ревизии, файлы, команды, результат и следующий блокер.

Основные фазы 1–4 и поставки A, C, D фазы 6. Studio владеет мастером и приёмом публикации, HardwareBridge при необходимости передаёт входные данные.

Точки входа:

- [HardwareAttributes.cs](<C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Contracts/HardwareAttributes.cs>) и [CircuitWeave.Bindings](<C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Bindings>) для метаданных и resolver.
- [BoundedRoslynHardwareFrontend.cs](<C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs>) и [Bridge capture readers](<C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Bridge>) для захваченных входов и семантического анализа.
- [CircuitWeave.Cli](<C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Cli>), в частности `CandidateCliWorkflow.cs`, `InventoryEvidenceValidator.cs` и `ProductionPipelineCommand.cs`.
- [HWIR](<C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.HWIR>), [CIRCT backend](<C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Backend.Circt>) и [Studio publication](<C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Visualization.Publishing>).
- [Ограничение на изменение Golden исходников](<C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/architecture/README.md>) и [StudioWorkspaceLoader.cs](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs>).

## Задачи

1. В Core CLI реализуй версионированный запрос с profile ID, конфигурацией, snapshot и root selector. Начни с `ExplicitFilesOnly` и закреплённых metadata references. Переиспользуй проверку capture и точный Roslyn context. Затем добавь поддержанный путь SDK-style проекта, позже изолированную MSBuild оценку с TFM, defines, refs и generated inputs.
2. Установи правила `hwp-scalar-v1` и привязку аппаратного намерения к полному overload ID, assembly, span и SHA. Используй отдельные CircuitWeave-owned `sealed` companion-классы с атрибутами. Предусмотри детерминированный JSON и при согласованной схеме YAML, явные конфликты и `NeedsContract` без изменения Golden исходников.
3. Проведи один комбинаторный root с helper из второго файла через точный resolver, owned closure, admission, lowering и fail-closed HWIR validator. Публикуй диагностику с точным location и классификацию файлов. Дальше добавь discovery всех корней, отчёт по каждому и повторный проход на втором проекте. Для независимых корней используй отдельный scalar design на корень с общим индексом. Иерархия и clock/reset/state требуют поддержанного профиля.
4. Подай валидированный канонический HWIR в `CirctScalarCandidateEmitter` с закреплённым `firtool` и поддержанным Linux host. Через `StudioSnapshotPublisher` выпусти один manifest со снимком C#, HWIR preview и candidate RTL. Свяжи снимок, companions, root и output ID/SHA в bounded receipt. Различай canonical HWIR digest и SHA preview. Для отсутствующего или неоднозначного соответствия публикуй `Unmapped`. Оставь candidate и независимую проверку раздельными.
5. Передай Studio команду запуска, схему запроса/receipt, exit outcomes, требования к runtime и результат, который штатный loader открывает на этапах 1/3/5. Проверь один сквозной проход и отказ при несовпадении SHA. После этого расширяй число корней и покрытие языка.
