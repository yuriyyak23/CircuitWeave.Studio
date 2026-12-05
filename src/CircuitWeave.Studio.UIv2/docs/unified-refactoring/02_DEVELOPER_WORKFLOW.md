# 02 — Короткий цикл разработки и импорт (U2–U3)

[Core U2/U3](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md) · [существующий импорт](../../../../docs/roadmap/general-csharp-hls-import/README.md) · [UXV2-IMPORT](../strategy/migration/PLAN_UXV2-IMPORT.md) · [01](01_MODES_AND_CONTRACTS.md).

## U2-PROJECT: входы и намерение

Единая точка Project Overview / Project menu / command palette, с существующим picker и Settings. Различить Open publication, Open recent, Explore labeled demo, Build from C#. Первые три не запускают tools. Сценарий Build:

1. Выбрать .sln/.csproj и project root, конфигурацию, TFM и при необходимости target profile. Показать фактические supported choices Core/HB; .sln outline не заменяет evaluated graph.
2. Выбрать exact method/component root, включая overload/assembly identity по фактическому capture; до его получения это лишь draft selection. Выбрать внешнее аппаратное намерение и semantic profile, отдельно режим строгости и optional checks. Не требовать обязательных атрибутов в Golden.
3. Подготовить безопасный capture preview: фактические пути, restore/build/evaluation scope, tool capability, generator execution и ограничения. Получить явное согласие на execution; не запускать по одному выбору файла.
4. HB/Core restore/evaluation/capture; зафиксировать actual TFM/defines/references/compile inputs, generated output или наблюдавшийся zero-output. MSBuild evaluation не равен Csc; при отсутствующих данных — diagnostics, не достраивать в UI. Показать root/node, reason, владелец, действие (retry restore, select supported root, configure host, view report).
5. Передать immutable request с mode/effective echo через существующие hosts; просмотр approval по реальному action digest. Получить manifest/receipt и реальные stage outputs, включая HWIR-only.

Повторная компиляция после правки: сохранять draft отдельно; источник отображается как captured immutable snapshot, разрешённое редактирование только внешней рабочей копии/intent с явным действием. Не изменять Golden или опубликованные bytes; watcher маркирует Stale, не запускает сборку автоматически. Предложить Rebuild с прежними безопасными выборами, проверить changed inputs и сформировать новый snapshot. Recent не доверенная cache identity.

## U3-PUBLISH: ordinary loader

Использовать [CSharpHlsBuildCoordinator](../../Import/CSharpHlsBuildCoordinator.cs), [CSharpHlsPublicationHandoff](../../Import/CSharpHlsPublicationHandoff.cs), [ReadOnlyProjectGateway](../../Services/ReadOnlyProjectGateway.cs), [ProjectLoadGate](../../Services/ProjectLoadGate.cs) и existing ToolProviders. Новый route должен сохранять one-use approvals, exact bytes and request/source/producer binding; не воспроизводить внутренние шаги host в UI.

Успех Build — только после ordinary loader commit принятой публикации. При отказе/отмене/corrupt bundle/late stale result предыдущее рабочее пространство остаётся; после commit поздняя отмена не удаляет опубликованные данные. При HWIR-only отображать доступные данные и причину RTL NotRun/Refused; не объявлять полный U3. Exact Design Set/top для перехода S05→S08. Stage view открыт независимо от отсутствующих optional proofs. Список поддержанных/отвергнутых roots только от Core.

### UI-STATE-03 — commit boundary

Open stages the admitted session, binding projection and next document revision before publishing one AcceptedWorkspaceState. The exact current ticket, old identity and linked cancellation are checked at commit; refusal/cancel retains the preceding data. The accepted path is derived from the session. Ancillary UI/Recent failures after commit are reported separately and cannot return a failed handoff that would discard the accepted publication. Root selection uses the same commit model with unchanged publication identity/revision.

### UI-STATE-04 — preparation vs delivery

All main open routes (manual, startup, recent, sample, reload, solution, source/HWIR export and receipt-bound C# HLS handoff) send a typed WorkspaceLoadRequest to the existing loader gateway through WorkspaceLoadCoordinator. Preparation validates the route and receipt pair, delegates admission and bindings, returns a staged result; no accepted state or tool is mutated. UI classifies supersession/cancellation at delivery and commits with AcceptedWorkspaceState.TryAccept. Reload preserves local input hints and tab restoration; a refused or cancelled candidate never replaces the accepted data. Comparison remains an independent pin/admission context.

## Первый сквозной проход

- M0-P: свежий реальный 8080 snapshot/request (Core U2-HB1/HB2/CW1), не synthetic fixture и не старый retained capture. GetLow/GetHigh/GetValue — выбрать фактически поддержанный exact root. GetParity и stateful операции не разрешать по имени или режиму.
- U3-CW1/CW2: validated HWIR → actual native RTL в безопасном окружении; если runtime отсутствует, HWIR-only полезен, RTL NotRun.
- U3-ST1: existing non-WinUI consumer loader принимает тот же run; U3-ST2: реальный native Windows project-button, видимый результат и warnings, точный top.
- M8-P — публикация; M6-P — optional independent verification. M0-Q/M6-Q/M8-Q отдельно. Не требовать полной квалификации для просмотра валидного P.

## Приёмка

Три отдельных результата: capture/request, producer outputs, accepted loader/native UI. Negative: invalid picker path/TFM/root, stale assets, generator missing/NotRun, user refusal capture/generator/producer, unavailable safe host, tampered/mixed artifacts, unsupported schema, wrong top, cancel before/after commit, rapid re-open/rebuild, old callback. No-project/sample/recent открываются без process launch. Зафиксировать real run identities, фактические команды/exit, screenshot/native QA и длительности; при отсутствии upstream реализовать только совместимый UI/read-only slice и записать Blocked, не fake build.
