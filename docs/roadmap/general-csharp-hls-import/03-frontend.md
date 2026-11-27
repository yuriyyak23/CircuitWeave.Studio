# Фаза 3. Общий Core frontend и обработка выбранного проекта

## Текущее состояние кода

В CircuitWeave на HEAD `8022bce4a6cfe89dda807630070c73094d893958` основной повторно используемый API — `IHardwareFrontend.Extract(HardwareSourceRequest, HardwareBindingEntry, CancellationToken)` в `CircuitWeave.Frontend.Abstractions/HardwareFrontend.cs`. Результат уже дает `HardwareAdmissionReport`, optional `HwDesign` и `HwSourceOrigin` maps. `PinnedRoslynCandidateInputs` в `BoundedRoslynHardwareFrontend.cs` принимает immutable compiler/source inputs; `RoslynHardwareSymbolResolver` разрешает точный symbol; `RoslynOwnedBodyClosureAnalyzer` ограничивает owned call closure (текущий предел 16 методов); `RoslynHardwareBodyInspector` проверяет Roslyn `IOperation`; `BoundedScalarOperationLowerer` строит candidate HWIR; `FailClosedHardwareIrValidator` проверяет его перед возвратом.

Это хороший scalar vertical slice, но не generic solution importer. `BoundedRoslynHardwareFrontend` требует `hwp-scalar-v1`, language version `15.0`, точные pinned inputs/toolchain/request/binding selectors; один `Extract` получает один binding, выбирает exact root, учитывает конкретный source/assembly identity и возвращает один combinational module. Он не открывает project path, не выполняет MSBuild, не читает companions и не вызывает HardwareBridge. Связка всех проектов/roots, классификация каждого выбранного файла и сборка единого многомодульного design — orchestration работы Core, которой этот класс сам по себе не дает.

`RoslynHardwareFrontend` в `RoslynAdmission.cs` также проверяет ограниченный scalar candidate и не равен универсальному frontend. Binding lock/resolution поддерживают ограниченную multi-binding manifest форму, но это само по себе не означает, что compiler/frontend/elaborator покрывают любой набор символов. Заметка в `docs/current/STATUS.md` — двухсостоянийный combinational acyclic hierarchy и один rising-edge synchronous state в HWIR semantic validator — описывает границу валидатора/IR, а не обещание, что текущий C# lowerer уже может выводить любое такое состояние или inferred RAM.

## Переиспользовать без дублирования

- Сбор/фиксацию проекта передавать в frontend как захваченные byte inputs и compiler profile из Core; не давать Roslyn resolver повторно читать меняющиеся файлы по путям.
- Использовать `HardwareSourceRequest` для точных source paths, owned-body references, metadata-only references, root selectors, toolchain и input digest; расширить его версионированным проектным snapshot или новым типом, если списки не могут представить идентичность порядка/ролей/полных inputs.
- На каждый root использовать существующий `IHardwareFrontend`/`HardwareBindingEntry`; сделать верхнеуровневый Core project coordinator, который агрегирует outcomes и передаёт отдельные дизайны для независимых корней либо собирает явно заданную композицию в совместимом профиле. Не превращать один `Extract` в неявный перебор имен.
- Сохранять `RoslynHardwareSymbolResolver`, `RoslynOwnedBodyClosureAnalyzer`, `RoslynHardwareBodyInspector`, `BoundedScalarOperationLowerer`, HWIR contracts и `FailClosedHardwareIrValidator`. Расширения добавлять профильно, с отдельными lowering policies, а не ослаблением существующих отказов.
- Переносить source map и diagnostics в общем результате с полным path/symbol/line/column и категорией: admitted, rejected, needs-contract, dependency-only, excluded-by-explicit-rule, non-hardware-source. Для каждой выбранной единицы должен быть один определенный итог.

## Порядок реализации с быстрым применимым срезом

### 3.1. Project coordinator поверх scalar frontend

После фаз 1–2 принять одну pinned compilation и разрешенные companion bindings. Найти все explicit roots; не номинировать hardware только по имени класса или факту `sealed`. Для каждого root выбрать ровно один binding, создать exact `HardwareSourceRequest`, вызвать существующий scalar frontend и собрать diagnostics и maps. В поставке A валидировать один `HwDesign` для выбранного корня. В поставке C валидировать один scalar дизайн на каждый независимый корень и передать набор публикационному слою. `BoundedHwirSemanticValidator` для `hwp-scalar-v1` требует один модуль, поэтому одной общей публикации для независимых корней нужен индекс дизайнов из фазы 4. При явно заданной композиции проверять module IDs и instance edges в профиле иерархии.

Этот первый срез не расширяет язык. Он быстро превращает один ручной `Ops.ADD sum9` механизм в общий маршрут для нескольких допустимых scalar методов/классов без специального кода для конкретного проекта. На примере 8080 он обязан честно показать, что чистые scalar функции могут быть кандидатами, а stateful CPU/Memory/event code остается `Unsupported` или `NeedsContract`.

### 3.2. Связанные scalar методы и данные

Поддерживать ссылки на owned methods в пределах захваченного проекта и closure; проверять все declarations/partial parts, overload signature, helper-method roots, recursion/cycles, доступность типов и точное разрешение references. При появлении настоящей composition lowering-модели добавлять маленькие `record struct`/struct values и instance edges. Не автоматически раскрывать произвольный class constructor/field в hardware state: это отдельный профиль.

### 3.3. Ограниченный control flow

Добавлять условные ветви, bounded loops и массивы только при точном статическом boundedness, конечном HWIR lowering и определенном поведении переполнения/индекса. Обеспечить лимиты на число roots, syntax/operation count, closure size, elaborated nodes, recursion/depth и время. Не заменять отсутствующий bound эвристикой. Профиль и compiler inputs участвуют в digest.

### 3.4. Stateful HLS

Отдельный profile version описывает clock domain, edge, reset polarity/value, enable/hold, next-state, latency/II, handshake/stall и взаимодействие экземпляров. Для перехода к нему применять существующие `HwClockedAttribute`, `HwRegisterAttribute`, `HwResetAttribute`, `HwStateBindingAttribute`, `HwTimingContract` и semantic contracts, но сначала уточнить их совместимость: текущий generic frontend не извлекает stateful C# автоматически. Не считать attribute достаточным доказательством переходной функции. Память, arbitration, pipeline и IP идут еще более поздними срезами с явным contract и backend support.

## Общие отказы и классификация

Сохранять compiler diagnostics независимо от HLS diagnostics. Compile errors означают, что Roslyn semantic binding для проекта не завершен; не продолжать в режиме «latest parse» и не выдавать частичную генерацию как полное покрытие. На уровне root отказывать при ambiguous/missing binding, stale source/compiler digest, unsupported profile construct, non-source-owned body, external side effect, dynamic dispatch/reflection, recursion, unsupported type/operator, unknown call target, resource limit, duplicate symbol/module identity или invalid HWIR. Продолжать независимую обработку других roots можно только если manifest называет publication partial; UI и producer результат должны показывать каждый пропуск.

Важная оговорка: `DependencyOnly` — файл участвует в compiler binding/closure, но не является отдельным hardware root; он не должен теряться из source inventory. `Excluded` применим только к явному companion rule с причиной. Несвязанные файлы проекта тоже считаются в inventory и получают понятный статус. Один admitted root не означает admitted всего проекта.

## Минимальная приёмка реализации

- Два проекта одного профиля без изменения Golden source проходят одним generic Core coordinator; проекты не требуют отдельных bridge/compiler class.
- Несколько разных explicit roots получают независимый binding/result, но публикуются как отдельные дизайны в одной публикации с индексом корней, точными source maps и module IDs.
- Ошибка одного root локализована и не маскируется; результат проекта показывает partial/blocked status и полный список остатков.
- Изменение любого source, companion, compiler/profile input или selector инвалидирует digest и требует пересчета; stale/missing/ambiguous references дают отказ.
- Для partial types и overload resolver опирается на полную compiler symbol identity; одинаковые короткие имена и совпадение файловых hashes не создают связь.
- На `8080-emulator-net-master` report явно отделяет пригодные pure scalar candidates от классов с I/O, events, arrays, mutable state и framework dependencies; никакого обещания «весь emulator стал RTL» из успешного кандидата.
- `Candidate/Admitted` означает только результат frontend и HWIR semantic validator. Это не RTL acceptance и не `Verified`; RTL emitter, независимая проверка и publication lineage — следующие владельческие стадии.
