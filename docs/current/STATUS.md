# Состояние Studio
Обновлено 16.12.2026 по разрешённому production-коду Studio.Integration. Текущий локальный HEAD требуется проверять перед работой. WinUI исключён из проверки по инструкции пользователя.

## Реализовано
- CSharpHlsRequestEnvelopeReader принимает packed v1/v2/v3, индивидуальные reset/enable, nested field paths, receiverDomain и returnPort.
- CSharpHlsTransitionResultReader проверяет clocked/packed candidate provenance, внутренний descriptor v1/v2/v3 и pins. Поле scheduleSha256 может отсутствовать или быть null для этих профилей.
- CompiledDesignCatalog строит immutable projection по manifest/index и pinned inventory.
- Core публикует design index и root identity для direct packed/RAM.
- В Core подключены typed return/state, nested object-state, ограниченные getters/setters и exact instance helper lowering.

## Открыто
- Полный Host route v3 и принятие stateful publication.
- RAM/scheduled request/result readers и admission. Ненулевой schedule требует специального reader.
- Общий versioned receipt с manifest/request/toolchain/policy/artifact pins.
- Штатное получение isolation receipt для explicit Prototype.
- Единое operation ownership, cancellation и cleanup оставшихся маршрутов.
- Свежий unchanged stateful C# project до принятой UIv2 публикации.
- Диагностика заявленного Yosys timeout и восстановление OpenROAD closure.

CanAdmitPublication в transition diagnostic reader остаётся false. Fresh stateful E2E и native GUI в данном этапе NotRun. Прежние GetLow/GetHigh/GetValue loader receipts относятся к сохранённым CandidateOnly/StructuralOnly входам.

Последняя зафиксированная сборка Studio.Integration прошла без ошибок. При этой актуализации документации сборки, тесты и tool runs не выполнялись.

[Общий TODO](../../../CircuitWeave-main/docs/TODO.md) · [Roadmap](../roadmap/README.md) · [История](../archive/2026-12-16/current/STATUS.md)
