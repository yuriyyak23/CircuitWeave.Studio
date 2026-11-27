# Фаза 1. Профиль HLS и companion-контракт

## Фактическая база и граница

Core уже имеет intent-атрибуты в `src/CircuitWeave.Contracts/HardwareAttributes.cs`, семантические типы в `HardwareSemantics.cs` и manifest/binding модели в `src/CircuitWeave.Bindings`. Это не готовый общий профиль и не интеграция companion-классов: атрибуты объявлены, но текущий bounded frontend проверяет контракт из `HardwareBindingEntry`, а не обнаруживает произвольные атрибуты в исходной сборке или companions. Не считать наличие класса sealed, `HwModule`, manifest или binding достаточным условием допуска.

Архитектурное правило Core (`docs/architecture/README.md`, Imported C# HSL source immutability) запрещает менять импортируемые Golden/model файлы, добавлять в них атрибуты и partial declarations. Поэтому sealed-компаньоны принадлежат CircuitWeave и компилируются/публикуются как отдельный слой метаданных. Companion описывает ссылку на исходный аппаратный символ, а не копию/замену его реализации. Атрибуты CircuitWeave могут декорировать companion; нельзя требовать, чтобы исходный класс модели уже содержал эти атрибуты.

## Что переиспользовать и что требуется реализовать

Переиспользовать существующие значения, не вводя второй семантический словарь:

- `HwModuleAttribute`, `HwImportMethodAttribute`, `HwCombinationalAttribute`, `HwClockedAttribute` задают номинацию и вид намерения.
- `HwWidthAttribute`, `HwRegisterAttribute`, `HwMemoryAttribute`, `HwLatencyAttribute`, `HwPipelineAttribute`, `HwClockDomainAttribute`, `HwResetAttribute`, `HwStateBindingAttribute`, `HwParameterAttribute`, `HwUseIpAttribute`, `HwIgnoreAttribute` описывают части контракта.
- `HwBitVectorType`, `HwPortContract`, `HwTimingContract`, `HwResetContract`, `HwMemoryContract`, `HwHardwareContract`, `HwSourceOrigin` задают типизированные данные для lowering/HWIR.
- `HardwareBindingSource`, `HardwareBindingEntry`, `HardwareSourceRequest`, `HwToolchainIdentity` и manifest/lock codec дают близкие существующие модели точной привязки и профиля.

Нужно добавить именно общий resolver/codec, который разбирает CircuitWeave-owned companion, связывает его с Roslyn symbol модели и переводит его в существующий binding/contract формат. Сейчас такого завершённого пути не обнаружено. `HardwareManifestCodec` сериализует manifest, но не является загрузчиком sealed companion-классов и не должен подменяться ad hoc reflection по пользовательской сборке. Schema для JSON уже не означает наличие companion schema; поддержку YAML/TOML кодом не подтверждать до появления конкретного codec.

## Предлагаемый sealed companion

Ввести типизированную неизменяемую запись вроде `sealed class <Model>HardwareCompanions` в CircuitWeave-owned проекте и отдельные sealed declarations на корень/символ. Схему считать версионируемым контрактом, не фиксируя преждевременно конкретный синтаксис атрибутов:

- `CompanionSchemaVersion`, `ProfileId` и версия языка/семантики профиля.
- Идентичность входа: repository/provider + commit (если применимо), нормализованный относительный path, assembly/project identity, SHA-256 точных source bytes и digest полного compiler-input snapshot. Hash файла отдельно от hash compiler closure.
- Селектор: полное metadata name типа, member kind/name, generic arity, canonical parameter/return types, explicit overload selector и при необходимости source span как проверяемый locator, но не как единственный identity.
- Hardware contract: module/semantic ID; порты с направлениями, шириной, signedness; combinational или clocked kind; overflow; latency/II; clock/reset polarity/value; state/enable; memory depth, ширина, число и поведение портов; IP semantic ID и точная версия провайдера, где применимо.
- Composition: список точных child companion references и параметры экземпляров; роли файлов/символов: root, owned-body dependency, metadata-only, excluded с явной причиной.
- Provenance/diagnostics: генератор и версия, исходные параметры генерации, неизменённый пользовательский intent; конфликты не разрешать порядком файлов или last-wins.

Compiler symbol identity и source identity должны быть сверены после компиляции. Companion не является доказательством, что намерение соответствует поведению; расхождение между атрибутом, manifest, символом и body приводит к отказу или `NeedsContract`, никогда к угадыванию. Для полного решения набор companions должен адресовать все автоматически найденные корни либо явно исключать их с причиной; отсутствие companion у обнаруженного hardware-like корня не превращать в silent skip.

## MVP профиля и дальнейшее расширение

Первый профиль — версионированный `hwp-scalar-v1`, совместимый с фактическим контрактом `BoundedRoslynHardwareFrontend`: чистая комбинаторная функция без clock/reset; scalar `bool`, signed/unsigned 8/16/32/64-bit integer; явный wrap overflow, нулевая latency и II=1; ограниченное множество straight-line expression/operation и owned method calls. Операции допускаются только если `RoslynHardwareBodyInspector`, `BoundedScalarOperationLowerer` и `FailClosedHardwareIrValidator` принимают их; нельзя объявлять полный список по одной декларации профиля — Core должен его зафиксировать по коду и диагностическим кодам.

Не включать в MVP классовое состояние, implicit FSM, память, arbitrary loops, recursion, reflection/dynamic dispatch, unsafe, внешние эффекты, floating point, неограниченный массив/коллекцию, async/threading. Следующие отдельные profile versions могут добавлять фиксированные структуры/массивы и bounded control flow, потом clocked state/enable/reset, и только затем RAM/latency/IP. Для каждого расширения дать однозначную семантику и отдельный lowering path, не перегружая `hwp-scalar-v1`.

## Реализация и быстрый результат

1. Зафиксировать profile schema и C# typed companion API в Core Contracts; metadata остается вне исходного model проекта. Начать с одного JSON/manifest codec только при необходимости для транспорта; не строить сразу несколько форматов.
2. Добавить `CompanionResolver`, который принимает pinned capture + companion bytes, проверяет размер/encoding/schema, canonical digest, точные symbols, уникальность селекторов и конфликты; выдает существующие typed bindings и классификацию каждого корня.
3. Генерировать sealed companion C# из стабильной канонической модели только как отдельный выходной файл; генерация должна быть детерминированной и round-trip с codec. В MVP допустима ручная CircuitWeave-owned companion declaration для разрешения ambiguity, но входным C# не требуется ручная модификация.
4. Сохранить отдельные provenance домены: source bytes, compiler inputs, companion bytes, resolved contract и производные HWIR. Изменение любого из них инвалидирует downstream resolution.

## Минимальные условия приёмки

- Два проекта могут иметь одинаковые short type/member names без пересечения; разрешаются namespace, assembly/project, overload, generic arity и canonical signature.
- Partial class/struct составляется Roslyn compilation, а symbol привязывается к полному составному capture, а не только одному файлу.
- Missing, duplicate, stale SHA, неподдержанная schema/profile, конфликт атрибутов/companion/binding, неизвестный metadata field при strict schema и неоднозначный selector дают точный отказ с source location/diagnostic.
- `HwIgnore` требует явной причины и остается видимым в inventory; он не скрывает весь файл или связанные зависимости неявно.
- Один companion declaration может ссылаться на несколько корней только явно; ни имена, ни совпадающие hashes/timestamps не создают межсимвольную связь.
- Плановая реализация не маркирует намерение как `Verified`: admission кода, HWIR validation, RTL generation и независимая hardware verification остаются разными слоями.
