# 04 — F3: Engineering — frozen execution, replay и сравнение

[F1](02_SHARED_MODE_PIPELINE.md) · [Prototype](03_PROTOTYPE.md) · V2-ENG-01 / DSE-01 / S02/S04/S07, Core U7/M10–M12/S8.

**Entry:** independently approved E contract, paired runtime and scoped immutable input/tool lock. Reuse accepted common pipeline and applicable P work; P success alone does not enable E. DSE can remain blocked while narrow E replay is accepted.

## F3.1 — Lock before execution (Core/HB owner + Integration)

Core/HB own lock format, actual inputs and replay semantics; Studio must not synthesize a trusted lock from filenames or UI values. Lock exact sources/references/generator facts, project/node/TFM/config/semantic profile, request/root/intent/target/constraints, compiler and actual tool identities/runtime support, host/isolation and bounded replay scope. Record deterministic seeds, options, environment facts as contract requires. Freeze after actual capture, before execution; no post-hoc lock. Bind E session/result/publication/receipt to lock digest and declared domain using F1 acyclic contract.

UI draft presents what will be locked, missing facts, scope and change diff against previous immutable lock; user approves exact lock/command. Editing input creates new draft/run, never mutates lock. Replay only explicit user action on validated immutable lock with current approved host/capability. Validate read-at-use input bytes and tools, refuse changed/missing pins or unsupported scope; no silent recapture or P fallback. Distinguish partial scope replay from complete reproducibility.

## F3.2 — Replay and comparison UI (Studio Integration + UIv2)

Reuse existing comparison projections and ComparisonWorkspacePage, source/binding lock comparison and evidence readers. Display lock id, baseline and replay run ids, source/tool/constraint diffs, actual comparable output digests and stage statuses, exact scope and differing/non-deterministic outputs. Compare only compatible semantic contract, target, units, tool/cost model and measurement scope. No automatic equivalence or Q from identical bytes; differing run IDs/timestamps may be excluded only via owner-defined comparison domain, never silently normalized. Unknown metric is unknown, not zero.

If Core supplies M11 cache: explicit cache identity/limits and hit/miss reason, verify payload/lock/producer and scope, cold vs warm output parity by agreed digest domain. Missing/corrupt cache refuses or triggers explicit approved rebuild per contract, not hidden fallback. UI projection cache is not reproducibility evidence. Test resource/eviction bounds and stale cache invalidation.

## F3.3 — DSE sub-slice (optional separate capability)

Only after Core supplies legal design intent, actual schedule alternatives and metrics. Reuse current Optimization/Comparison/Physical views. Variant draft changes legal constraints/objectives/resources/target, creates new immutable request and independent approval. No local scheduler or optimizer. Actual dependency graph, operation placement, occupancy, ports/banks, pipeline, latency/II/throughput and infeasibility reasons displayed only if supplied. Area/timing/power and resource metrics distinguish measured vs estimated with units, target, method, cost model, uncertainty. Compare Pareto points only on comparable scope; UI sorting is not Core feasibility. Cancel/drain each variant and preserve earlier accepted baseline; partial sweep does not claim optimality.

## F3.4 — Acceptance and activation

- Positive actual E run then replay in independently approved clean environment (scope may be narrower than full build); compare exact lock, requested/effective E, artifacts and scope-specific digest outcomes; record output differences honestly. Demonstrate rebuild of changed source/constraint creates different lock/run and prior remains immutable.
- Negative wrong hash/version/target/profile/seed, missing reference or generator fact, stale/tampered lock, changed tool, unsupported cache, wrong replay scope, P/E/Q mismatch, no downgrade, cancel/late result. No launch on preflight refusal; no publication on unbound result. For DSE claim, at least two genuine Core variants with comparable metrics/schedule identities plus infeasible and incomparable cases.
- F5 native Engineering actions: run/replay/compare, lock and stage presentation, close/cancel, persistence and restart; mode selection changes do not mutate accepted result.

**Go:** actual approved E lock+run+replay, exact scoped evidence and native acceptance. DSE/cache optional until explicitly accepted as capabilities. **No-go:** reader fixture, saved preference, lock created after run, fake replay or incomplete required inputs. **Rollback:** withdraw E capability and disable new replay/DSE; preserve P/LegacyStrict and historical read-only E artifacts without promotion.

## F3.5 — E lane: независимая разработка replay/compare

Start immediately with read-only lock summary/diff projection over existing admitted evidence; ComparisonWorkspacePage, Comparison/, Source/SourceSnapshotComparison and Bindings/BindingLockComparisonProjection have E ownership (P/SHELL request changes via owner); OptimizationWorkspacePage and its projections E-owned. If lock contract absent, create only test-local model/fixtures or UI-neutral projection over already accepted facts; show NotEstablished and disabled action, no fake lock, no new production format. A separate E-draft PR may introduce typed action request projection after agreed common seam; SHELL wires actions, CONTRACT validates and runs. Test wrong lock version/hash, missing actual facts, incomparable domain/units/profile, high cardinality and bounded cancellation, measurement provenance. Avoid shared project/entrypoint edits; ask BASE to register standalone test files.

Deliver E-ui → E-contract-integration → E-replay evidence → F5-E. E-ui and optional DSE read-only projections do not wait for P, Q or producer approval. E integration requires exact approved lock and common seam; actual run/replay owner receipts remain NotRun without host. DSE/cache independent additional PRs and capability gates; no requirement to finish DSE for first E.
