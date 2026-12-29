# Studio UIv2 lifecycle current recheck · 2026-12-16

Studio reference `f15dce22471e79fb0408439d752353adfdc7f87e`, dirty worktree preserved; SDK `11.0.101`.

- `dotnet build tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -c Release -m:1 -nr:false --no-restore -p:RunAnalyzers=false` — exit 0. Build had 0 errors and 20 nullable warnings.
- `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -c Release --no-build -- --accepted-workspace-state` — exit 0, UI-STATE-03 passed 53 checks.
- The same command with `--workspace-load-coordinator` — exit 0, UI-STATE-04 passed 55 checks.

The exercised coordinator/state contracts retain the last accepted session, documents, bindings, revision and freshness after candidate refusal or cancellation, and verify state changes only after preparation/acceptance. The `--csharp-hls-publication-handoff` smoke also passed accepted/refused/cancelled, including late-cancellation behavior after acceptance (exit 0; 88 B / SHA-256 `1E7156D6FAB34C7E02743343FFF45CA071FD2F09D05A81957EC5F651D16A118D`). This is managed state/lifecycle evidence; delegates and test publications do not establish a successful stateful HLS publication through the full production host. The full packed-v3 production-host route remains open.

Raw logs are in `%TEMP%/studio-lifecycle-current-20261216/`: build 20,377 B / SHA-256 `052249435E33891EEC503067215CF5639740C0E6034CDD9E8A092D869E893E5A`; UI-STATE-03 38 B / `E6BC9FAF64A41EDF58815EAB67A0540D8E7464A72099A8A93D2C0E5B0481758B`; UI-STATE-04 38 B / `4AD7F203F6975C91E945AEECBF02385A2908D3E37BDE2BAEC3AAF66AD4344D2F`. These local diagnostic logs are not custody artifacts.