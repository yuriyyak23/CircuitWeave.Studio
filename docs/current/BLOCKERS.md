# Open owner tasks

See [current status](STATUS.md) for verified results and [the import roadmap](../roadmap/general-csharp-hls-import/README.md) for planned acceptance.

| Priority and owner | Remaining gate |
|---|---|
| P0 · HardwareBridge / Core | Approve the versioned SDK/import closure and evaluated edge effects, bind approved pins in Core and repeat universal 8080 capture. Preserve capture or refusal receipt and per-node analyzer evidence. |
| P0 · Core / Studio | Build and pin the producer image from the current Core snapshot. Compose and install a side-by-side candidate, validate route and host profiles, and replay through the ordinary loader. Record machine-local installation, clean-host deployment, WSL/cgroup and signing prerequisites separately. |
| P0 · Studio | Qualify the project-button flow for the exact eligible capture/profile, including failure and cancellation preserving the prior session. The retained non-WinUI loader replay covers the loader boundary. |
| P1 · Core / Studio | Bind source, canonical HWIR and emitted RTL to the actual publication. Use exact endpoint evidence for scoped mappings and preserve `Unmapped` for ambiguous or absent matches. |
| P1 · Core | Resolve state, memory, effects and timing through the applicable ADRs before expanding 8080 lowering. |
| P1 · Core / Studio | Qualify Stage 8 ingestion with a pinned design set, target, constraints, tools and independent verification. Exercise cancellation, isolation and cleanup on the intended host. Retained sample runs remain `CompletedUnqualified`. |
| P1 · Studio | Recheck exact-revision managed CI, consumer/security tests and native acceptance as separate gates with recorded inputs and results. |

Historical owner notes are in the pre-cleanup Git snapshot (`git show fa9c8aa:docs/current/BLOCKERS.md`).
