# 01 — F0: восстановление проверяемой базы

[Baseline](00_BASELINE.md) · [F1](02_SHARED_MODE_PIPELINE.md) · Registry: V2-CI-01/02/03, V2-AUD-01, V2-COMPAT-02, V2-ACCEPT-01. Priority P0 for mode-critical gates; release packaging separate.

**Entry:** fresh pinned heads and actual failing jobs. **Exit:** applicable clean checkout/build/managed contract suites and paired consumer baseline green; remaining unrelated failures explicitly scoped, never waived silently.

## F0.1 — byte-bound contract corpus (Studio QA + Integration + Core/HB owners)

- Inspect .gitattributes and exact fixture copy rules in Studio ToolProviders.Smoke and UIv2.Smoke, including generated output directories. Log length/SHA of repository blob, checkout and copied fixture; include filename and failing expected/actual hash. Verify LF/CRLF hypothesis using actual CI evidence. Apply exact path patterns preserving wire bytes (e.g. -text after owner agreement) consistently across repositories; never normalize bytes before integrity verification.
- Single maintained corpus or explicitly mirrored hash-pinned fixtures with controlled update protocol. Cover P/E/Q positive pairs; old strict; unknown version; duplicate/unknown fields; invalid enum including numeric/whitespace; mismatched session/run/snapshot/producer/profile/mode; attempted admission promotion; reason/check/stage constraints. Both session/result at 65535/65536/65537 bytes; depth 8, 256-char trimmed strings, 128 rows; test limits and overflow. Core/HB/Studio must agree on accept/refuse and stable refusal category; differences documented and resolved, not masked.
- Inspect existing CSharpHlsRunPolicySmoke and shared UI compatibility tests before adding cases. Keep non-GUI test path. Add targeted Windows + Linux clean checkout bytes/reader jobs; require exact paired repo/SDK identities.

**Acceptance:** actual bytes identical to pins, not semantically equivalent JSON; positive and negative/mutation matrices pass across approved readers. No runtime policy writer enabled by this step.

## F0.2 — Core publication and paired CI (Core owner; Studio Integration consumer)

Capture failed demo manifest, build-state, artifact SHA/length and exact failed assertion as bounded CI artifacts. Determine whether producer or smoke expectation violates agreed candidateOnly/blocked contract; preserve both meanings where valid, never mark blocked complete. Repair upstream only via authorized Core PR. Confirm canonical artifact schemas, ordinary consumer tests, no synthetic-only substitution for real F2. Verify repository name CircuitWeave.Studio and approved immutable consumer ref; least-privilege checkout and explicit authorized interop matrix; optional disabled gate is NotRun, not PASS. Restore P15 pins only after semantic review of stale source and test; investigate zero-job failures separately.

**Acceptance:** actual synthetic publisher→ordinary loader regression passes and records exact pair; failure paths retained. No claim about real 8080.

## F0.3 — managed and native foundations (Studio QA, host owners)

Run existing solution/Release x64 pinned SDK restore/build, accepted state, load coordinator, physical/instrument/owned/viewer lifecycle, run-policy, pure, export, reload, security, integration, consumer, EXT11 and EXT15 selftest. Run standalone CandidatePublicationBoundary.Smoke with actual existing sample control and malformed handoff. Inspect commands in [.github workflows](../../../../.github/workflows/) and [v2 stabilization](../unified-refactoring-v2/01_STABILIZATION.md); use actual checked-in commands, not invented CLI flags. Native harness compile != execution. Follow F5 for actual native gate.

Reconcile actual EXT15 package failure on createdump.exe with exact allowlist/SDK optional payload policy; do not allow arbitrary executable or strip security checks. Actual clean package install/uninstall and signatures remain separate release gates. Unrelated packaging work may run in parallel; it blocks distributable release, not all F2 research on approved host.

## F0.4 — admission decisions and evidence hygiene (architecture + Core/HB/QA)

Record ADR-0023 P-01–06 decision owners, accepted exact revisions/fixtures or explicit Blocked/retry. No approvals inferred from docs. Retain sanitized raw receipts, manifest, stage output and logs in accessible bounded artifacts with SHA/length, retention, private-source handling; report unavailable evidence separately. Recheck exact current HB dependencies and branch governance requirements; no protection changes by Studio PR. Maintain current STATUS/BLOCKERS and existing traceability rows.

**Stop:** applicable failing baseline, unreviewed wire changes or stale fixture identity prohibits affected route activation. Independent UI drafts, diagnostics and negative tests may progress with feature disabled. Rollback is revert individual PR while preserving immutable prior artifacts.

## Параллельный пакет BASE: конкретные deliverables

BASE начинает независимо от F1–F5: (a) отдельный PR exact fixture bytes + regression; (b) отдельный PR release payload с отдельными approval gates; (c) paired CI proposal/consumer checks; (d) inventory текущих команд. Не владеть runtime Integration reader/host и UIv2 state: дефекты передать CONTRACT/SHELL. Для fixture content changes сначала согласовать CONTRACT и pinned Core/HB; изменения shared smoke entrypoint/csproj/workflow только у BASE после review соответствующего владельца. Тестовые сценарии в новых отдельных файлах — параллельно; регистрацию агрегирует один владелец. Артефакты CI не должны содержать приватные source bytes, credentials, signing keys; доступные sanitized receipts + controlled raw evidence custody.

DoD для BASE engineering slice: список команд из actual workflows, до/после evidence, hash and length diagnostics, negative failures retained, affected job run on exact head or NotRun, no runtime admission change. F0.2/F0.4 external requests не блокируют BASE(a/b/d), P/E/Q view work и QA fixtures. F0.3 release candidate packaging не условие merge независимых read-only slices. Только GitHub connector, существующий authorized CI; без локальной среды не запускать команды, не пытаться заменить их shell/EDA/browser, не добавлять workflow ради обхода ограничения; NotRun + точная команда для владельца.
