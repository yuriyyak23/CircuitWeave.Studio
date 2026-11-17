# S07 · Verification & Evidence — стратегия

**Цель.** Отделить две разные задачи: посмотреть существующие
producer/test reports и принять/не принять независимо проверенное
доказательство в точном scope. Приложение не имеет собственной
authority for Verified и не маскирует NotRun красивым зелёным UI.

## Evidence ladder

Candidate stages (schematic / behavioral intent):
source (Golden ISE) → HWIR admitted semantic model → candidate RTL →
independent scalar/differential/oracle comparisons → bounded formal
where supported → exact evidence gate & acceptance.

Порядок в реальном CircuitWeave задаёт его независимый verification
owner, а не UI кнопка. Ступень может быть NotRun/Blocked независимо
от наличия соседних артефактов. User-defined PASS строка и exit 0
не становятся независимым доказательством.

## Данные

Published verification report artifacts, producer receipts, source/IR/RTL
digests, toolchain/lock/target, scope of claim, golden reference identity,
differential traces, first mismatch, formal assumptions/coverage,
independent verifier attestation where actually available.
Отсутствие любого критического поля — соответствующая Unqualified
или NoData, а не "success".

## Экран — Evidence Matrix

Центр: таблица с колонками Claim/Property, Scope, Method,
Producer report, Independent evidence, Status, Fail reason,
Relevant artifacts. Слева фильтр Golden-vs-RTL / formal /
coverage / equivalence / bounded checks, справа detail inspector
assumptions, tool identity, constraints, counterexample and
exact source/RTL/trace links.

При выборе неуспешного claim: first mismatch panel с тремя
согласованными областями Source or RTL (where exact), Expected/Actual
retire values, waveform cursor at published observation.
Если waveform relation не опубликована, только текстовый факт
несоответствия и disabled jump. Для формального провала —
обнаруженная counterexample/cycle без имитации реального инструмента.

## Действия

Inspect report, filter by status/claim, compare independent evidence
scopes, open linked exact artifact, copy sanitized diagnostics.
Экспортирует локальную UI summary, но не выдаёт сертификат.
SBY/EQY/MCY — report readers; будущие actual runs —
только явный approved producer/ToolBridge в другом security PR.
Tool Center "installed" or test report presence gives no authority.

## Trust and negative acceptance

- Unknown source/RTL/toolchain digest → no qualified relation.
- Wrong/missing Golden oracle, stale lock, absent assumptions,
  incomplete proof coverage, truncated stdout, untrusted receipt,
  stage passed but independent gate absent → Unqualified/Blocked.
- Bounded formal result cannot be renamed "unbounded equivalence".
- Same property name with other target/clock/corner → different claim.
- Manifest SHA validates bytes, not hardware semantics.
- Candidate first mismatch is diagnostic, not verification.

## Phases

**S07-A** report matrix and reason codes;
**S07-B** bounded formal/differential scoped viewers;
**S07-C** independent verifier evidence admission display;
**S07-D** first mismatch cross-navigation;
**S07-E** adversarial QA and Windows accessibility.

DoD: every reported PASS has a discoverable verifier,
scope and digests, and every unsupported or missing prerequisite
explains the block. No "Verified" can be produced by UIv2
alone. Core P06/P07/P08 + Studio P7/P8 are authoritative dependencies.
