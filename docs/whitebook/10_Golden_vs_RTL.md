# Golden ISE и RTL: наблюдения и независимая проверка

UIv2 показывает сравнение допущенных снимков и ограниченных статических candidate retire observations. Оно помогает найти различия по доступным идентичностям и полям событий. Текущий reader сохраняет происхождение, контекст и временную информацию, присутствующие в принятом входе. [Контракт retire JSONL](../architecture/FORMATS_AND_EVIDENCE.md#compatibility-matrix).

Для независимой проверки Golden↔RTL нужны независимый oracle, точные inputs/outputs, toolchain identity, область и способ сопоставления. Combinational, cycle и retire modes требуют собственной семантики. Cycle/SMT ordering, допустимое stuttering, register/memory effects и fault behavior следует определять в общем контракте, затем извлекать из него первый достоверный mismatch и coverage. Статус при отсутствии такого прогона остаётся `NotRun`.

Источник независимого результата — выдавший его verifier. Кандидатные сравнения, демонстрационная трасса и совпадение видимых наблюдений не дают общего заключения об эквивалентности. [Verification Explorer](12_Verification_Explorer.md).
