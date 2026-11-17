# Safety and evidence invariants (non-negotiable)

1. No additional compiler, process runner, tool registry or verification authority in UIv2.
2. Readonly sessions only via existing StudioWorkspaceLoader; no arbitrary .NET assembly loading.
3. The displayed tabs/tiles are UI-only commands and must never automatically start EDA.
4. Refused/cancelled/stale loading retains the last validated session and its revision identity.
5. Do not treat a manifest, installation report, receipt, exit code, screenshot or hash as proof.
6. Never promote candidate, StructuralOnly, Unqualified, Blocked, NotRun or Stale to Verified.
7. Do not synthesize C#↔HWIR↔RTL cross-probe based on matching names.
8. Byte-identical publication is not independent evidence or temporal qualification.
9. Keep hard limits/bounded loaders, CSP, native viewer approval, pinned hashes,
   runtime DLL checks and sandbox security **inside existing owners**.
10. Any future external tool request must be a separately approved, revision-bound
    operation delegated to the existing trusted host. UIv2 cannot grant launch permission.
11. New local preferences must be UI-only, sanitized and never reused as evidence.
12. Do not modify the existing CircuitWeave.Studio.WinUI and producer to complete UIv2 scaffold.

## Initial UIv2 restrictions

No tool execution implementation exists. ToolCenter is informational only.
No filesystem watcher, full waveform renderer, formal/physical claims or
automatic compilation have been added.

