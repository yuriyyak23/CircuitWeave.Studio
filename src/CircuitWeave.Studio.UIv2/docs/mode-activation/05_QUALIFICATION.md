# 05 — F4: Qualification — независимая аппаратная приёмка

[F1](02_SHARED_MODE_PIPELINE.md) · [Engineering](04_ENGINEERING.md) · V2-QUAL-01 / S07/S08, Core U8 / M0-Q/M6-Q/M8-Q / V0–V7 / CW-INT-15/16.

**Entry:** approved Q transport, exact input/provenance/tool/host closure, independently approved verification and signing authority for specific scope; relevant semantic profile and target supported. Independent narrow Q may proceed without complete DSE or full E if all applicable Q prerequisites are met. P/E success cannot promote to Q.

## F4.1 — Trust boundary (independent owners + deployment + Integration)

Core resolves requested/effective Q and retains strict required-input/semantic/integrity/isolation/provenance gates. HB supplies accepted capture facts, applicable generator evidence and source/project/SDK/tool identity. Deployment owner provides clean-host provenance, approved runtime isolation, signature/key custody, trust roots, revocation/expiry policy and exact tool pins. Independent verification authority (not UI, not producer self-report) admits exact scope and evidence against approved pins. Qualification policy/result and separate decision are distinct; policy v1 CandidateOnly not overwritten by UI.

Define accepted independent receipt schema/version/identity/authority/algorithm, subject (root, variant, execution model, target, semantic contract, exact canonical HWIR/RTL and applicable mapping digest domains), verification method and coverage/assumptions, tool identities, run id, time and result. Use existing Core P02/P06, source→RTL signed v3 mapping where applicable; no locally invented trust registry or unsigned bypass. Approve anti-replay, key rotation/revocation, missing authority handling and independently validate against exact bytes. If proof obligation requires a missing stage, Q refuses; no downgrade.

## F4.2 — Evidence and target projections (Studio Integration/Evidence + target owners)

Reuse EvidenceReportReader, EvidenceMatrixProjector, EvidenceDisplayModel and Verification/Physical pages. Show evidence per applicable V0–V7 obligation (method, domain, assumptions, coverage, counterexample, scope, signature/authority state), stage status and immutable subject. Distinguish producer CandidateOnly, independent decision, NotRun/Refused/Failed/Timeout/NotEstablished, Unmapped and stale. Never infer proof from source-map, lint/build/sim success, schema validation, physical report or no counterexample under insufficient depth/vacuity. Show why obligation is not applicable only from approved scope contract.

FPGA CW-INT-15: exact device/board/constraints, real synthesis, place-and-route, STA and applicable board tests; retain tool/version/target/constraint and artifact hashes, independent scope acceptance. ASIC CW-INT-16: exact PDK/libraries/corners/constraints, synthesis, P&R, STA and applicable DRC/LVS/signoff; separate target owners and evidence. FPGA receipt cannot satisfy ASIC or vice versa; changed device/PDK/clock/RTL invalidates applicable scope, not immutable historical evidence. No generic badge for untested targets.

UI requires explicit Q target/scope and approved launch; previews independent obligations and blockers, no forced Q signing UI in producer. Existing ToolProviders manage actual approved executions with cancellation/drain and security. No implicit external tool execution on open/view. Read-only inspection of candidate allowed under applicable policy, clearly separate from Q admission.

## F4.3 — Acceptance matrix

Positive: actual explicit Q same-run binding plus independently verified signed applicable V0–V7 receipts for one narrow supported subject; proof/verification result accepted by authorized owner and UI exact scope. If advertising FPGA/ASIC qualification, require corresponding real target evidence; separate capability and native acceptance for each. Record applicable exclusions and reviewer. A source↔RTL proof alone does not qualify physical target.

Negative: missing/expired/revoked/unknown authority, wrong signature/algorithm, wrong subject/run/variant/target/domain, mutated bytes, missing proof chain, timeout/vacuity/insufficient coverage, changed clock/target/PDK, producer self-claim, report-only, unsupported schema, replay of stale receipt, Q failure with no P/E fallback. Fail closed; preserve last-good immutable workspace, mark current stale when appropriate. Native F5 tests show exact independent status, reason and scope and no qualification by toggling preference.

**Go:** approved Q route, exact independent acceptance for advertised scope, target gates where advertised, native and clean-host evidence. **No-go:** self-issued receipt, fake verifier, inaccessible evidence without authorized independent reviewer, unsupported target or missing chain. **Rollback:** revoke affected Q capability/authority per approved policy, refuse new launches, re-evaluate displayed trust on current authority/subject, retain historical receipts read-only with explicit stale/revoked status; never rewrite them.

## F4.4 — Q lane: независимая работа до authority

Start Evidence/ and VerificationWorkspacePage, PhysicalWorkspacePage and target-specific read-only projections; Q owns these files, P/E submit projection requests instead of editing them. Project authoritative receipt data already admitted by Integration; if no approved authority, show NotEstablished/Blocked and precise missing evidence. Prepare explicit obligation matrix (required vs owner-declared not-applicable vs unknown); label bounded proof domain, producer/independent disposition, target and provenance. Tests use synthetic signatures only in test assemblies, never a production trust root or approved receipt. CONTRACT owns actual validation/trust integration and providers; SHELL owns action wiring. No second verifier or key store.

Deliver Q-ui (read-only evidence, wrong-scope/authority and missing-data tests) → Q-contract integration (approved exact scope) → Q acceptance evidence → F5-Q; FPGA and ASIC follow separate scoped target PRs under Q ownership. Q-ui and adversarial tests do not wait for P/E; real Q execution/acceptance does depend on required scope, approved transport, independent reviewers and target gates. Do not request private keys, run hardware, or claim signoff via GitHub-only environment. Use existing authorized CI/receipts only, otherwise NotRun + handoff.
