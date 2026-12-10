# Actual8080 GetLow fresh CandidateOnly project

Run: 20261210T221615475Z-5692af86d0554ea5a906c0834368103f. This immutable project includes the exact fresh SDK/Csc captures, source snapshot and inventory, handoff/request/Roslyn result, CandidateOnly graph, current Core lowerer MLIR, ToolBridge-emitted RTL and independent verification receipt.

Selected top: module:get_low_u16. RTL is 263 B / SHA-256 04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e. The verifier passed all 65,536 UInt16 inputs and rejects the width mutation. Canonical HWIR is NotRun:Refused(HWI0301); source revision is NotEstablished; Source-to-RTL is Unmapped; loader trust is StructuralOnly. ToolBridge profile is Proposed; both receipts are CandidateOnly. This is not a qualified producer publication.

The standard UIv2 StudioWorkspaceLoader consumes the pinned project manifest. This folder does not change root current/evidence pointers or the existing candidate index.