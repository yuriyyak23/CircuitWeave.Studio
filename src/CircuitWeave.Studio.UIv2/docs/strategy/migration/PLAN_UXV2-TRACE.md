# UXV2-TRACE · Traceability Explorer UX06 и F12 — план переноса и закрытия UX-фазы

**Lineage-axis status propagation · 2026-11-24:** Source-artifact and RTL axes now preserve `Ambiguous` and `NotAvailable` from their source-map row; only a usable row with no exact producer binding is `Unmapped`. The summary displays all three counts independently. Synthetic ambiguous/stale negatives and UIv2 smoke passed **1,097 checks**; live dispatch-v7 traceability passed **1,105**, retaining 8,679 map→graph rows, 240 graph-only rows and no RTL endpoint. Release x64 build: **0 errors / 64 warnings**. Native UIA/accessibility remains `NotRun`.

**Separate lineage-axis counts · 2026-11-24:** Traceability now summarizes SourceMap→unique graph correspondence separately from captured-source artifact and RTL endpoint relations. On current dispatch v7, the live smoke passed **1,105 checks** (8,679 map→HWIR rows, 240 graph-only `Unmapped`, 0 ambiguous/unavailable, 0 RTL endpoint rows); source-byte and RTL links remain `Unmapped` because the producer contract does not bind those artifact endpoints. UIv2 Release x64 build passed **0 errors / 64 warnings**. No native UIA/accessibility pass is implied by these contract checks.

**Source-span-free RTL candidate follow-up · 2026-11-24:** The live smoke is now publication-generic. Core manifest `hybridcpu-golden-multiplyword-raw` SHA-256 `60000E8B3E3D4CE9AE3BB96196F8F973EBB45DB21143F6DE52E321D942A0BE78` has 11 exact SourceMap→HWIR rows, 3 graph-only nodes, no RTL endpoints, and no positive source-line spans. ConsumerE2E passed **17/17**; live traceability passed **1,076** and asserted F12 refusal when line spans are absent. The dispatch v6 replay also passed **1,076**, with 8,679 exact rows, 240 graph-only rows and four F12 targets. Candidate RTL publication does not establish a Source/HWIR↔RTL relation or execution evidence. Native RTL/Physical pages were opened; keyboard focus attribution is partial, while Narrator, High Contrast and DPI remain `NotRun`.

**Live Core publication replay · 2026-11-24:** Core's regenerated `hybridcpu-working-scalar-dispatch` publication (manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6B3FDB2A6342DB1`) carries 8,679 explicit SourceMap rows for a partial snapshot; its 240 graph-only nodes remain `Unmapped`, and it has zero RTL endpoint fields. Repeated source spans across distinct explicit graph-node IDs are valid one-to-many rows, not ambiguity by themselves. Core's optional `hwirNodeId` is the local ID suffix; Studio now verifies it against the exact `graphNodeId` and F12 resolves representative real rows. The previous `locationCounts == 1` rule made all mapped rows ambiguous; that rule is removed while duplicate node IDs and contradictory node origins remain blocked. The projection cap is now 16,384, so this publication's 8,919 total rows are searchable without truncation. UIv2 contract smoke passed 1,069 checks, the real publication mode passed 1,076 total checks, ConsumerE2E passed 17/17, and Release x64 build passed 0 errors / 65 warnings. The producer bridge provenance remains `candidateUnqualified`; no compilation, RTL, physical or independent evidence status was promoted. Native UI acceptance remains `NotRun`.

**Приоритет:** P0. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Producer source map и Roslyn provenance — authority вне UI.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Traceability/ExactSourceTarget.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Traceability/ExactSourceTarget.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Views/HwirWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/HwirWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Views/SourceWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-TRACE-T01.** Создать общий read-only Traceability Workspace на producer-published map с SHA/size/unique graph/project identity.
- [ ] **UXV2-TRACE-T02.** Перенести relation table Source/HWIR/RTL/Physical с точными statuses ExactPublished/Ambiguous/Unmapped/NotAvailable и explanatory reasons.
- [ ] **UXV2-TRACE-T03.** Добавить filter/group/pagination, coverage-unknown denominator и контекстный Inspector с digest/commit/path/span.
- [ ] **UXV2-TRACE-T04.** Сделать comparison двух captured source map sets только при точном scope с bounded Added/Removed и без inferred links.
- [ ] **UXV2-TRACE-T05.** Связать F12 definition с unique source-map artifact SHA, единственным node row, positive line и accepted revision; иначе disabled.
- [ ] **UXV2-TRACE-T06.** Использовать настоящее typed cross-stage navigation only if both endpoint digests published and matched, никогда displayName join.
- [ ] **UXV2-TRACE-T07.** Проверить duplicate source location, wrong source SHA, stale graph, 1:N, mismatched commit, unresolved physical, accessibility.

## 4. План поставки отдельными PR

1. **Inventory + contracts:** проверить реально подключённые old handlers и текущий UIv2 API; составить матрицу «есть / partial / blocked», зафиксировать producer owner. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 5. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

## Implementation ledger · Draft UXV2-TRACE F12 slice (18.11.2026)

Branch `feat/uiv2-s07-trace-strict-f12` from `master` `9eb44128`; **not merged / CI NotRun until observed**.
See [implementation ledger](PLAN_UXV2-TRACE.md).

- **T01/T02/T03 Partial:** `TraceabilityProjector` uses accepted SourceMap/default graph inspected SHA+size, one unique graph-node origin row, explicit ExactPublished/Unmapped/Ambiguous/NotAvailable and 24-row paging; repeated source spans may map to distinct graph nodes, without an invented proof denominator.
- **T04 Partial:** pinned UI-only same-project projection diff (bounded; no equivalence or RTL inference).
- **T05 Partial:** WinUI F12 and disabled Edit menu via `StudioRoot` → `ExactSourceTargets`, refuses duplicate, wrong SHA, stale/no source line. Exact definition reveals captured published location in trace view only.
- **T06 Blocked:** typed Source→RTL/physical navigation and read-only source editor cursor transfer need upstream endpoint contracts.
- **T07 Partial/NotRun:** 2 negative TEST-ONLY smoke assertions added; Windows GUI/UIA/DPI and real publisher QA still NotRun.

## TRACE-01 · Filter by correspondence status

The existing Traceability Explorer combines node/path/symbol search with an
Exact published, Ambiguous, Unmapped or Not available status filter. Changing
a filter returns to the first page. Selection uses the current projected row
instance; an ordinal reused by a new snapshot cannot select its details.
An external definition selection must pass the active filter to show details.
The exact F12 gate and producer-owned RTL correspondence dependency still apply.
Smoke covers one-to-many source-span fanout, duplicate graph IDs and selection
scope. Windows build, smoke and native focus acceptance require executed CI or
native evidence.

## TRACE-02 · Indexed trace projection

Traceability indexes graph IDs once per projection and classifies at most
16,384 rows. Duplicate graph-node IDs are detected across the full bounded
source map, including rows outside the visible cap; repeated source locations
with distinct explicit graph-node IDs remain distinct mappings. Graph-only
duplicate IDs appear as `Ambiguous` with the cross-probe refusal reason. A
real 8,679-row Core map is fully projected with 8,679 exact rows and 240
graph-only unmapped nodes. Native GUI performance and producer-owned typed
Source→RTL/physical correspondence remain open.
# Producer provenance replay · 2026-11-24

Current Core v7 dispatch publication was replayed through `StudioWorkspaceLoader` ConsumerE2E (20/20). Its bridge provenance is `candidateUnqualified`; the publication has no RTL artifact, and the partial SourceMap has no RTL endpoints. The sidecar's `hwirSha256` is not the manifest HWIR artifact SHA and has no declared artifact ID/digest-domain binding. Keep the relation `Unmapped`; do not infer corruption or claim equivalence. Exact identities and command are recorded in [the replay note](../../../../../docs/implementation/CORE_BRIDGE_PROVENANCE_V7_2026-11-24.md).

## Exact RTL relation status correction · 2026-11-24

`studio.source-map/v1` has no exact RTL artifact ID/SHA, revision, endpoint or lineage fields. A non-empty `rtlSignal` is now shown only as a candidate name hint while the relation status stays `Unmapped`; ambiguous Source→HWIR rows suppress even that hint. UIv2 smoke passes 1,072 checks for hint-only, absent and ambiguous cases. This is a fail-closed consumer correction, not a Core publication change or evidence upgrade. Release/native UI verification remains pending.

**Verification update · 2026-11-24:** after the exact RTL relation correction, UIv2 smoke passed **1,072 checks** and isolated Release x64 build passed **0 errors / 64 warnings**. Native UI rendering remains `NotRun`; the live source-map still has no exact RTL binding contract.

## Source artifact relation projection · 2026-11-24

Traceability separates the manifest-pinned SourceMap→graph row from a captured-source artifact relation. The latter now remains `Unmapped` because SourceMap v1 exposes no captured-source artifact ID/SHA or digest-domain binding; the opaque `SourceIdentityDigest` is explicitly labeled opaque in the Inspector. RTL remains `Unmapped` until exact artifact IDs/SHA, revision, endpoints and lineage are published. UIv2 smoke passed 1,072 checks for source/RTL status behavior; native rendering remains `NotRun`.

**Verification closeout · 2026-11-24:** final UIv2 smoke passed **1,072 checks** and isolated Release x64 build passed **0 errors / 64 warnings** after the source-artifact status/label correction. Native Traceability rendering/accessibility and current producer schema upgrade remain `NotRun`.

**Live Source artifact status verification · 2026-11-24:** UIv2 `--traceability-publication` against dispatch v7 passed **1,080 checks** through the real loader. Results: 8,679 SourceMap→graph published rows, 240 graph-only unmapped rows, 0 ambiguous, 4 positive-span F12 locations; captured-source artifact links remain `Unmapped` and no RTL endpoint rows exist. Native UI rendering and EDA remain `NotRun`.

## HWIR endpoint hint consistency · 2026-11-25

Traceability now checks an optional `hwirNodeId` against the unique published `graphNodeId` using the same stripped-prefix rule as exact source navigation. A contradictory endpoint hint produces `Unmapped` and blocks exact selection instead of leaving the table `ExactPublished` while F12 refuses. Missing optional hints still rely only on the exact graph-node endpoint; captured-source bytes and RTL remain independent axes. UIv2 smoke **1,113** and dispatch-v7 ConsumerE2E **21/21** passed. Live projection through `StudioWorkspaceLoader`: 8,679 exact SourceMap→graph rows, 240 graph-only unmapped, 0 ambiguous; current map's 8,518 present hints all match, 161 hints absent. This tightens consumer consistency and does not create source-byte or RTL lineage. Native UI presentation remains `NotRun`; no EDA ran. See [source-admission implementation note](../../../../../docs/implementation/SOURCE_ADMISSION_CORE_DISPATCH_2026-11-24.md#traceability-rejects-conflicting-hwir-endpoint-hints--2026-11-25).

## Bridge ↔ manifest HWIR digest check · 2026-11-24

Object Inspector now cross-checks the `hwirSha256` reported by bounded Bridge provenance against the unique exact manifest-bound HWIR artifact. The projection rejects stale snapshots, missing/duplicate artifacts, and inconsistent artifact ID/SHA/length; outcomes distinguish `DigestMatch` and `DigestMismatch` from `Unmapped`/`Ambiguous`/`InvalidArtifact`/`NotPublished`. This is byte identity only and does not create Source↔HWIR lineage or compiler admission. On dispatch v7 it shows `DigestMismatch`; Source↔RTL remains `Unmapped`, and Stage 8 remains `NotAssessed`. UIv2 smoke passed **1,078 checks**, ConsumerE2E passed **21/21** including the exact real publication comparison, and Release x64 incremental build passed **0 warnings / 0 errors**. The app is open on the publication; visual verification of this new row and native accessibility/system-mode acceptance remain `NotRun`.

**Core Bridge V4 candidate boundary · 2026-11-24:** Studio `--reject-publication` refused the fresh Core candidate receipt (SHA-256 `87CF53AECD160939CC81E6C14A62C324EDCC7C5F876EF8CFCD60357E09215716`) 3/3 with no session or projections. Although synthetic V4 importer checks pass, the receipt declares execution/provenance not established, admission not admitted and integration incomplete; no production Csc response is imported. Keep Source↔HWIR↔RTL mapping `Unmapped` until Core publishes an admitted, versioned manifest-bound export with exact artifact IDs/SHA, source spans/symbol, MethodDef, PE/PDB, diagnostics, revision and lineage. Raw argv/capture/receipt parsing is not a Studio path.

**Pinned Csc slice boundary recheck · 2026-11-24:** Core's `circuitweave.pinned-golden-core-csc-integration-slice/v1` (SHA-256 `EDD793BE20964A4F5A0937849971AA25E7FB8129B0C28B5E99C7224419893D06`) remains `CandidateOnly`/`INCOMPLETE`, is not referenced by dispatch-v7's Studio manifest, and supplies only aggregate Csc inventory plus one PE/PDB/MethodDef join. Selected source span, diagnostics and publication-bound endpoint lineage are absent. Loader refused the standalone sidecar **3/3** with no session. Do not build the Inspector from this DTO; exact Core bounded export and loader admission are still required.

**Native assist-reservation traceability replay · 2026-11-24:** Opened manifest SHA-256 `1EE5A059D1476F9DB23798044F31E88726A1A5CADB33AD321ADB3A5E464AE44C` in isolated Release x64 UIv2 (apphost SHA-256 `EC74D9E02F5E76E7F61A9B0AD87F36E7927E60B1DD8D1BEF6BBC00F42B1E8E56`). Native Verification → Traceability displayed SourceMap SHA `2fd589daf165a75b0116f90118f1ce0f4f4dd1da6e9ddad16fa38019c1c9ac20`, **482 ExactPublished** SourceMap→HWIR rows, **0 ambiguous**, 635 total rows with denominator `Unknown`; source artifact links **482 Unmapped** and RTL endpoints **482 Unmapped**. A visible row named the exact missing producer fields (RTL artifact/SHA, revision, endpoints and lineage). Native publication view and UIA tree: `Pass`; no name-based relation, source edit, proof or EDA launch occurred. Keyboard/focus traversal, Narrator, High Contrast and DPI remain `NotRun`.

**Live projector regression · 2026-11-24:** `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -c Release --no-restore -- --traceability-publication <assist-reservation manifest>` passed. The actual `StudioWorkspaceLoader` + `TraceabilityProjector` result was 482 map rows / 635 projected rows: 482 `ExactPublished`, 153 graph-only `Unmapped`, 0 ambiguous, 0 unavailable, 4 F12 rows, source artifact links `Unmapped`, and 0 RTL endpoint rows. Full UIv2 pure contract smoke passed **1,110 checks**. The native page agrees with the live projector; this does not establish a producer source-byte mapping, RTL endpoint or semantic/hardware proof.
