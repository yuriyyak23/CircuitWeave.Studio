# Критерии закрытия UIv2

[Текущая очередь и приоритеты](README.md) · [Соответствие исходным требованиям](09_TRACEABILITY.md)

| Область | Условие закрытия |
|---|---|
| V2-CI / V2-AUD | Пинованные production inputs и воспроизводимая сборка. QA привязана к точной ревизии, входам и платформе. |
| V2-STATE / V2-LIFE / V2-NATIVE | Принятый workspace сохраняется при отказе, отмене и устаревшем результате. Подтвердить ownership и остановку активных операций в native UIv2. |
| V2-MODE / V2-COMPAT / V2-PUBLISH | Core публикует атомарный result с mode/session/policy, manifest и artifacts. Studio проверяет pins и отсутствие downgrade. |
| V2-X-CAPTURE / V2-PROJECT / V2-NATIVE-P | Свежий Actual8080 ADC через утверждённый capture и доверенную closure до подтверждённого UIv2 open. |
| V2-S01–08 / V2-UX | Подтвердить восемь стадий и navigation на одной accepted design identity. Долгие операции имеют отмену, preview и независимое evidence маркируются по области проверки. |
| V2-DSE / V2-ENG / V2-QUAL | Проверить exact resume v2 и сравнение структурных вариантов. Отдельно подтвердить Engineering lock/replay и независимую Qualification. |

## Required acceptance matrix (original A0–A8)

| Gate | Positive evidence | Negative / refusal evidence |
|---|---|---|
| A0 build | Exact SDK restore/build, full mandatory suites and release selftest | Missing SDK/deps NotRun/Blocked; failed suite remains fail |
| A1 policy | Old strict + actual paired P/E/Q by claimed mode, atomic publication binding | Unknown/mismatch/version/tamper, no downgrade, attempted promotion |
| A2 project | Fresh actual capture, exact root/config/TFM and inputs | Missing assets/generator, wrong root, refusal/approval cancel |
| A3 handoff | Real same-run HWIR/RTL ordinary loader commit; prior retained data | Mixed/wrong top, cancel before/after, stale, HWIR-only partial |
| A4 stages | Genuine artifact and typed projection per supported stage | Missing/unknown, wrong scope, stale identity, ambiguous mapping |
| A5 tools | Real approved action + isolation/cleanup/exit/log | Zero implicit process, hostile path, timeout, quota, child, failed cleanup |
| A6 native | Actual Windows UIA, keyboard, resize, DPI, screenshots and native project-button | Rapid reload, focus, cancellation/shutdown/stale result, unsupported tool |
| A7 Engineering | Frozen replay/actual comparable variants, cache parity and measurements | Corrupt/stale lock/cache, noncomparable units/target/scope |
| A8 Qualification | Exact independently accepted authority/scope, FPGA/ASIC distinct receipts | Wrong scope/domain/signature, vacuity/timeout, report-only/no signoff |

Use exact existing test commands [01](01_STABILIZATION.md); inspect current NativeE2E usage and owner host commands before execution. No environment = NotRun with precise reason and reproducible owner instruction. Static review, build, pure/fake, real loader consumer, native UI, actual producer, actual OS isolation and independent target evidence separate. Negative cases cannot be deleted to obtain green.

## V2-ACCEPT-01 / Definition of Done

Per PR recheck all three master SHAs and open PR/issues; record actual base/head/dirty if accessible, packages and original IDs, scope and dependency owner, architecture rationale, changed files, positive+negative tests, exact commands/logs/artifact hashes, observed CI status, native screenshots/benchmarks when run, unresolved Blocked/NotRun and retry condition, rollback. Update [09](09_TRACEABILITY.md), relevant v1/strategy and current STATUS/BLOCKERS without erasing history. Separate status dimensions: Planned/InProgress/Implemented/Reviewed/Tested; gate NotRun/Blocked/Passed/Failed; Accepted only for exact reviewed scope with all applicable evidence. Refused/Unsupported/Unmapped/NotEstablished/Stale distinct. Mark dependencies accepted only on actual owner contract and paired evidence, not plan approval. Re-evaluate changed revision and affected evidence, never transfer PASS automatically.

Final closure: all v1 requirements mapped; AUD-01–07 resolved by tests/receipts or owner-approved scoped dispositions (remaining Blocked remains open, not full closure); all 22 UI-ID acceptance gates fulfilled for agreed scope, no undocumented unsupported promises. Preserve applicable legacy regressions; stable WinUI default until D-008 native decision. Review/merge only by authorized owner. Rollback disable unbound route, revert specific PR, keep immutable accepted artifacts and existing schema. No branch protection changes, no force push, no direct master edits. This docs PR itself establishes no implementation/test PASS.
