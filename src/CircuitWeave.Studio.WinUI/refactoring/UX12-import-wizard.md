# UX12 — Import Wizard, C# intake, template preview и прозрачные ограничения

> **Статус:** план, ни один пункт не отмечен выполненным. **Приоритет:** P1. **Форма реализации:** собственный независимый PR. **Кодовая граница:** только `src/CircuitWeave.Studio.WinUI/**`.
> Другие UX-пакеты могут улучшить внешний вид, но отсутствие любого из них не должно блокировать изолированный PR этой фазы: сохранить существующие представления как fallback.

## Цель
Сделать пятишаговый мастер импорта понятным и безопасным, не выдавая синтаксический обзор C# за hardware compilation.

## Кодовые точки
- `Components/ImportWizard/ImportWizardWindow.cs`
- `Components/ImportWizard/ImportModels.cs`
- `Components/ImportWizard/TemplatePreviewPanel.cs`
- `StudioFilePicker.cs`

## Выявленные проблемы
- Шаги мастера представлены длинной строкой статуса.
- Списки файлов/типов и warnings не структурированы.
- В текущем шаблоне есть специализированная 8080-терминология, которую нельзя выдавать за универсальное преобразование.

## Независимый пул задач фазы
- [ ] **UX-208** — Добавить вертикальный/компактный Stepper вместо длинной строки через ›.
- [ ] **UX-209** — Представить выбор файлов как table/list с checkbox-колонкой.
- [ ] **UX-210** — Сделать отдельный фильтр failed reads и предупреждений.
- [ ] **UX-211** — Добавить summary найденных типов и классов синтаксических проблем.
- [ ] **UX-212** — Показать read-only C# preview выбранного типа.
- [ ] **UX-213** — Маркировать ручную hardware review и недопустимые автоматические выводы.
- [ ] **UX-214** — Сделать структурированный список source warnings.
- [ ] **UX-215** — Добавить preview создаваемого JSON template.
- [ ] **UX-216** — Выводить перечень planned output artifacts до записи.
- [ ] **UX-217** — Показывать отдельно written/skipped/failed результаты.
- [ ] **UX-218** — Сохранять выбор при возврате на предыдущие шаги.
- [ ] **UX-219** — Явно обозначать template-only generation и отсутствие RTL/evidence.
- [ ] **UX-220** — Улучшить picker busy, cancellation, focus и accessible names.
- [ ] **UX-221** — Сделать итоговый экран с Open Template/Show Folder после фактической записи.
- [ ] **UX-222** — Убрать вводящее в заблуждение общее 8080-оформление wizard без изменения generated format и существующих explicit 8080 fixtures.

## План реализации
- [ ] Сохранить _pickerOpen/_operationRunning и текущие owner-bound picker guards.
- [ ] Изменить только UI composition/strings, не SourceAnalyzer semantics, hardware-template schema, алгоритм записи или ограничения fixed-drive.
- [ ] Различить global import workflow и существующий 8080 template example как named sample.
- [ ] Отдельно отобразить отмену native picker (предыдущее значение сохраняется), отмену чтения и commit completed write.

## Definition of Done
- [ ] Повторные клики не запускают два pickers/операции; Cancel не уничтожает предыдущий выбор.
- [ ] Wizard не создает SV/HWIR/Verified status сам собой.
- [ ] Форма не меняет формат существующих .cwtemplate.json.
- [ ] Нативный Windows picker вручную проверен с клавиатурой, отказом и cancellation.
- [ ] На Windows выполнена сборка `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64`; логи приложены к PR.
- [ ] Проверены current/empty/stale/corrupt публикации и UI-only навигация; результаты GUI/manual tests указаны честно.
- [ ] Изменения PR остаются в WinUI, внешние проекты, producer, Contracts, ToolProviders и форматы не тронуты.

## Неизменяемые границы
- Обязательны WinUI 3, Microsoft.UI.Reactor и read-only опубликованные данные.
- Запрещено запускать процессы в `Render()` или обходить signed/approval/sandbox limits.
- Никакого повышения `NotRun`, `Blocked`, `Unqualified`, `StructuralOnly` до `Verified`.
- UI projections могут фильтровать/сравнивать отображение, но не создавать аппаратные факты и не мутировать evidence.
- Feature можно откатить локально до старой панели без изменений остальных проектов.

## Уточнение аудита — Import Wizard является отдельной user-approved записью

В `ImportWizardWindow.cs` текущий `ImportArtifactWriter.WriteNewFileAsync` уже создаёт **новые** шаблоны и отчёты после явного выбора destination. Это **допустимое исключение** из read-only **публикаций**. Сохранять collision-safe `AvailablePath`, отсутствие перезаписи, fixed-drive/reparse guards, cancellation semantics и запрет любых write side effects при простом просмотре.

- [ ] Показать Preview exact target filenames и «new files only» перед подтверждением Create.
- [ ] Не создавать ни одного файла при Cancel/Back/Preview до явного подтверждения шага записи.
- [ ] Не путать `CircuitWeave.Template.v1` с `studio.project.json` или принятой HDL-компиляцией.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Это дополнение не меняет UX-ID, public API или scope; при отсутствующем upstream/independent authority показывать `Blocked (outside UI scope)` либо `Unmapped`, не реализовывать parser/runner в WinUI.

- [ ] Объяснять стадии source inventory → proposed template → admitted HWIR → emitted RTL → independently qualified result; текущий Wizard заканчивается на template-only.
- [ ] На подтверждении показывать source identity, selected files и human approval, не выводить proof/equivalence из синтаксической проверки C#.
- [ ] Open compiled result активен только при отдельной существующей опубликованной Studio manifest; `.cwtemplate.json` не является hardware snapshot.
- [ ] **Отрицательная приёмка:** чужие digests, missing source/relationship, различные corners и необоснованный `PASS` не создают cross-layer proof; фактические Windows QA, compiler/build, NotRun и upstream blockers описать раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
