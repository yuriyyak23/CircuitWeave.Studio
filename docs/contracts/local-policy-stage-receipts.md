# Local policy refusals and stage receipts

Status Proposed. Owners are Core policy, Host, Studio Integration, and the respective stage producers. The existing applied-run/v2 draft 1 six documents and refusal-v1/v3 wire remain unchanged. No reader or writer is activated by this proposal.

## Refusal mapping

Preserve original schema, reason code, requested selection and raw pins. The existing Studio refusal-v1/v3 reader remains responsible for those legacy envelopes and their canonical checks. Core preflight `circuitweave.csharp-hls-policy-preflight-refusal/v1` carries CWHLS2010 with no applied mode/profile and authority None. A future typed Studio projection should retain the four exact Core reasons without converting one into another.

| Core reason | Proposed Studio interpretation |
|---|---|
| InvalidPolicyRequest | Invalid requested selection |
| UnsupportedPolicyRequirements | Unsupported requirements version |
| PolicyProviderUnavailable | Requested provider or profile unavailable |
| AppliedRunAuthorityUnavailable | Applied-run authority unavailable |

Unknown schema, code, reason, malformed fields or inconsistent identity refuse as unrecognized input. `ReaderRejected` from the existing applied-run/v2 adapter only means document/context validation failed. It cannot safely be assigned one of the four policy reasons. Expiry, lease revocation, duplicate claim and consumer rejection remain separate adapter outcomes. Preserve LegacyStrict and explicit refusal-v1/v3 routes. StrictIndependent is unavailable on the Local resolver. Prototype plus StrictIndependent is classified InvalidPolicyRequest by current Core before provider resolution. Standard and ExtendedLocal retain the current required checks and observation semantics.

## Independent attempt join

A separate versioned receipt envelope and reader require agreement before implementation. Host supplies an independent expected context for invocation, attempt, request, snapshot, selected root, producer image and source inventory, artifact lengths and SHA-256, policy identity and live authority scope. The receipt bytes and independent pins are carried separately. The reader owns bounded copies, validates schema and exact hashes, verifies every producer identity and attempt field against that context, then joins selected root and artifact identities to the admitted session. Unknown or missing inputs refuse the receipt. Duplicate receipts and conflicting attempt, root, producer or artifact pins refuse. The Host retains its original lease and deadline through delivery and admission. No receipt grants publication authority or independent verification by itself. Bounds and exact schema identifiers must be agreed by the producer and consumer before activation.

For ST03, the Core pass producer should supply immutable canonical pre/post HWIR and canonical pass journal bytes, their lengths and SHA-256, schema, ordered records, module/specialization, tool/config and producer pins, invocation, attempt and snapshot. Studio needs a chosen canonical HWIR validation method and independent Host expectations. This responds to `studio-pass-journal-publication-20261225-01` v1. The existing journal validates design identities but has no attempt identity. CandidateOnly remains the highest result without separate verification.

For ST05 and ST06, the simulation producer and independent verifier owners must propose immutable receipts bound to the same attempt and exact RTL SHA, ROM, stimulus and trace identities, tool/config identities and result. The verifier must identify its independently supplied inputs and decision. Host supplies separately pinned expectations. Studio cannot infer verification from a simulator trace or a matching RTL digest.

For ST07, the physical producer and target owner must provide receipt format and immutable pins for the same attempt, RTL lineage, target, constraints, tools, reports and actual outcome. Qualification and physical signoff require their own accepted authority and evidence.

## Acceptance and rollout

Owners agree schemas, sources of independent pins, byte/count limits, reader behavior and downgrade/refusal semantics. Studio reader is implemented first and remains inactive until Host can supply the separate expected context. Producer integration and deployment pins follow. Same-attempt runtime acceptance requires a real Host attempt and actual producer receipts. Existing historic Local publication outcomes retain their original scope.
