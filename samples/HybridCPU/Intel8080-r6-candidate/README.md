# Intel 8080 r6 CandidateOnly Studio bundle

This bundle projects the exact r6 `GetLow` source-bound HWIR and ToolBridge RTL into the ordinary `cwstudio.project/v1` workspace format. Its Studio-owned transaction receipt pins the copied artifacts and records the publication boundary; it is not a Core producer receipt or an admission claim.

The immutable artifact directory contains the nine captured Csc source inputs (seven authored files and two generated compile inputs), their local inventory and captured-source envelope, canonical HWIR, RTL, design-set/top projection, and run evidence. `studio.project.json` is written last as the bundle pointer. All manifest artifacts are SHA-256 and length pinned.

The normal `StudioWorkspaceLoader` opens the bundle and reports graph top `module:get_low_u16`, structural-only graph trust, nine captured source byte sets, and the exact RTL preview. The smoke also checks corrupted RTL refusal and that cancellation or input mutation before pointer commit retains the previously readable publication.

Evidence limits: qualification is `CandidateOnly`; producer admission and source revision are `NotEstablished`; Source→RTL is `Unmapped`; emitter and verifier profiles are `Proposed`. The exact-run independent RTL check reports `PASS-GETLOW-65536`. The existing Core HLS producer-receipt reader has not accepted this Studio-owned bundle receipt.

Run the standalone non-WinUI check from the Studio repository root:

```powershell
dotnet build tests/CircuitWeave.Studio.Intel8080R6Candidate.Smoke/CircuitWeave.Studio.Intel8080R6Candidate.Smoke.csproj -c Release --no-restore -v:minimal
dotnet tests/CircuitWeave.Studio.Intel8080R6Candidate.Smoke/bin/Release/net11.0/CircuitWeave.Studio.Intel8080R6Candidate.Smoke.dll 'C:\Users\Yuriy\Desktop\CircuitWeave-main' 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main'
```
