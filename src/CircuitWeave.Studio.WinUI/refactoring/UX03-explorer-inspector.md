# UX03 — Hierarchical Explorer, виртуализированные списки и Context Inspector

> **Состояние:** план / задачи не выполнены. **Приоритет:** P0. **Тип поставки:** отдельный небольший PR. **Владение:** исключительно `src/CircuitWeave.Studio.WinUI/**`. 
> **Независимость:** пакет можно реализовывать отдельно при сохранении текущих public contracts. Если иной UX-пакет отсутствует, использовать существующий UI как fallback.

## Цель и результат
Разделить гигантский Explorer на типизированные деревья и сделать единый контекстный Inspector.

## Привязка к коду (`master` на дату аудита)
- `Components/WorkbenchSidePanels.cs (421 строка; inline state и множество ForEach)`
- `Components/WorkbenchNavigation.cs`
- `Components/WorkbenchContent.cs`

## Выявленные проблемы, закрываемые фазой
- Source Inventory, Graph Nodes и Artifacts смешаны в громоздких ComboBox.
- Explorer и Inspector не используют все свободное пространство.
- Длинные идентификаторы и файлы трудно просматривать.

## Независимый пул UX-задач
- [ ] **UX-037** — Построить иерархическое TreeView для модулей/instances, без вычисления семантики из названий.
- [ ] **UX-038** — Поддержать раскрываемые ветки с сохранением состояния на тот же snapshot.
- [ ] **UX-039** — Добавить поиск по иерархии с подсветкой подтверждённых совпадений.
- [ ] **UX-040** — Ввести фильтры Module/Operation/Register/Port/Memory/State/Unknown.
- [ ] **UX-041** — Показывать подтверждённое число дочерних объектов рядом с ветками.
- [ ] **UX-042** — Отображать отдельные иконки графовых типов, сохранять текстовый тип.
- [ ] **UX-043** — Добавить context menu: Open, Copy ID, Relations, Reveal in Source только при наличии mapping.
- [ ] **UX-044** — Поддержать Reveal Selected: раскрывать предков и прокручивать выбранный объект.
- [ ] **UX-045** — Добавить Go to Parent/TopModule с проверкой существования узла.
- [ ] **UX-046** — Запоминать недавние selections в UI-state, маркировать snapshot identity.
- [ ] **UX-047** — Добавить Favorites без записи в публикации.
- [ ] **UX-048** — Переключать плотность строки: Name/Kind/ID, сохранять полный ID в tooltip/copy.
- [ ] **UX-049** — Загружать дочерние элементы TreeView лениво, с bounded UI work.
- [ ] **UX-050** — Разделить Design hierarchy и Source inventory на независимые explorer modes.
- [ ] **UX-051** — Выделить Captured/Generated Sources и provenance в отдельные разделы.
- [ ] **UX-052** — Сделать Artifact Browser с фильтрами, размерами, SHA, status и preview.
- [ ] **UX-053** — Выбирать Inspector layout по реально известному типу selected object.
- [ ] **UX-054** — Добавить Inspector sections Properties, Connections, Source, Evidence.
- [ ] **UX-055** — Группировать свойства по Identity, Type, Ports, Metadata, Provenance.
- [ ] **UX-056** — Добавить Copy ID/SHA/Symbol с точным исходным значением.
- [ ] **UX-057** — Для путей показывать краткий вид с copy full и возможностью раскрытия.
- [ ] **UX-058** — Создать read-only JSON properties viewer с ограничением объёма.
- [ ] **UX-059** — Скрывать недоступные поля либо явно помечать их отсутствие; не генерировать fake data.
- [ ] **UX-060** — Закреплять Inspector на конкретном объекте (snapshot-aware), если пользователь выбрал Pin.
- [ ] **UX-061** — Показывать сравнение свойств двух явно выбранных объектов как UI-only diff.
- [ ] **UX-062** — Обеспечить переход к связанному узлу только при существующем validated mapping.
- [ ] **UX-063** — Показывать snapshot revision, artifact/source identity и provenance context.
- [ ] **UX-064** — Различать imported property, UI derived display и Unknown.
- [ ] **UX-065** — Включить режим diff-only в сравнении Inspector.
- [ ] **UX-066** — Отображать incomplete/ambiguous/unmapped mappings явно, без догадок.

## Технические задачи реализации
- [ ] Декомпозировать WorkbenchSidePanels.cs в Explorer/Inspector/SourceTree/ArtifactTree с immutable props.
- [ ] Новые UI-only индексы строить только по принятому StudioWorkspaceSession, а не перечитывать filesystem из Render.
- [ ] Ввод данных из пользовательских фильтров не должен становиться путём открытия файла.
- [ ] Для больших плоских наборов использовать ListView/ItemsRepeater с ограниченной областью scroll; для дерева — bounded lazy expansion.
- [ ] Selection reconciliation обязан сохранять поведение WorkbenchNavigation по SnapshotRevision.

## Приёмка и регрессии
- [ ] Отображение source inventories с тысячами элементов без создания всех дочерних controls.
- [ ] При Project switch pinned/selected объект старого проекта не виден в новом.
- [ ] Все действия по mapping отключены или объяснены, если exact identity отсутствует.
- [ ] Keyboard expand/collapse и screen reader label подтверждены на Windows.
- [ ] `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` на подходящем Windows/.NET 11 host; результат записать в PR.
- [ ] Проверить navigation/load-gate smoke там, где пакет затрагивает их, и выполнить UI keyboard/DPI/manual smoke; не считать непроведённый GUI тест пройденным.
- [ ] PR diff содержит исходные изменения **только внутри WinUI**; опубликованные файлы/другие проекты/схемы/EDA tools не изменены.

## Инварианты и запреты
- WinUI 3 + Microsoft.UI.Reactor сохраняются, новые элементы используют Reactors components или локальные WinUI adapters.
- `StudioWorkspaceSession` и immutable published artifacts — только чтение; не писать в HDL/HWIR/RTL/VCD/evidence.
- Не выполнять tool/IO в `Render()`, не обходить approval, provider registry, sandbox или текущие source-execution blocks.
- `NotRun`, `Unqualified`, `StructuralOnly`, `Blocked`, `Stale` не объявляются `Verified`.
- Rollback — удаление/отключение локального WinUI feature без необходимости отката других проектов.

## Выходные артефакты PR
Изменённый UI + проверенные screenshots/видео с реальными и пустыми данными + результаты smoke/build + текст о границах реализации. Этот Markdown — спецификация будущего пакета, не утверждение о выполнении.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Дополнение к существующим UX-ID, без перенумерации. UI-only scope; при отсутствии producer/Contracts или разрешённого native API оставить `Blocked (outside UI scope)` и реализовать безопасный read-only fallback.

- [ ] Отделять Published observation, UI-derived display и Unavailable в свойствах; выводить SHA, snapshot, scope и единицы для доступных данных.
- [ ] Connections показывают структурные edges отдельно от verified-by-mapping cross-probe relations; отсутствие связи не считать функциональным отсутствием.
- [ ] Из количественного свойства открывать raw observation только при существующем API, а при его отсутствии — честный disabled Explain.
- [ ] **Отрицательная приёмка:** одинаковые имена при чужом digest, stale snapshot и недоступный exact relation не дают ложный cross-probe/Verified; зафиксировать `UI implemented`, `Windows QA`, `upstream Blocked`, `NotRun` раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
