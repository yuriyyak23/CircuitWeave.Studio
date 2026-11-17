# S05 Bindings Manifest Inspector — read-only, structural only

This portable net11.0/C# 15 library reads **only structured JSON artifacts** of a
cwstudio.project/v1 workspace, with explicit hardwareBindings kind for the manifest.
A lock can be attached as toolchainLock or explicitly selected as hardwareBindings.
It does **not** load an assembly, evaluate CLR attributes, run Roslyn, C# or providers,
or invoke any shell/tool named in source/trace/project metadata.

Producer contract pinned for this adapter:
CircuitWeave commit 4119439cbab0836d0452a81becd530c663b81887,
schemas/bindings.v0.2.schema.json, HardwareManifestCodec.cs,
HardwareBindingLockCodec.cs and samples/HybridCPU/bindings.v0.2.json.
Actual lock codec version is **hwbindings.lock/v0.1**. The producer
bindings.lock.example.json uses an unsupported v0.2 name and is *not*
a valid lock emitted by the codec; this inspector refuses it explicitly.
No new producer fields are invented.

Surface:
- Each exact source symbol includes declared repository, commit, path,
  optional assembly, declaring type, member kind, parameter types, return type
  and generic arity. Same-named overloads remain distinct.
- Authoring hardware intent (module, semantic ID, timing), implementation
  kind/provider metadata, policy target/ladder and declared status are shown.
- Runtime-extracted **Attribute Intent** and independent **resolver owner**
  cannot be shown: these fields do not exist in this producer manifest.
  The explicit not-available labels are intentional.
- Lock shows source symbol/semantic contract/implementation digest, target
  digest and source closure digest. Workspace reads separately expose
  ManifestContentSha256 / LockContentSha256 for the *exact bytes read*,
  including optional UTF-8 BOM, and whether each SHA-256 was checked against
  a declared project-artifact digest. The in-memory JSON-string API exposes
  SHA-256 over its UTF-8 encoded strings, not an on-disk byte attestation.
  Exact manifest canonicalization is replayed before comparing its
  independent canonical ManifestDigest to the producer lock manifestDigest.
  Lock source closure/semantic contract/target digests cannot be independently
  re-derived from the authoring file, and matching them is not admission.
- No lock or partial lock => DEGRADED with missing/orphan diagnostics.
  A lock with no manifest assembly/sourceDigest/symbolDigest pins =>
  DEGRADED / **Uncheckable**, never ManifestMatched, even if its arbitrary
  sourceSymbolDigest looks well formed. Stale manifest/toolchain/status/
  implementation/declared symbol digest => DEGRADED with STALE diagnostics.
  Invalid/unknown schema, duplicate binding IDs, duplicate evidence IDs,
  conflicting source owners/pins, malformed digests, links/traversal and
  oversized artifacts => explicit refusal. The artifact reader accepts a
  producer-compatible optional UTF-8 BOM (after verifying the exact raw-byte
  SHA-256), while malformed UTF-8 is refused.
- Distinct binding IDs may legitimately nominate one identical source symbol;
  only inconsistent declared ownership/pins for the same exact selector are
  rejected. The project reader checks symlinks/junctions in workspace
  ancestors as well as artifact path components.
- "verified" is a producer-authoring status accepted by v0.2; it is **never**
  StudioDocumentTrust.VerifiedEvidence. Acceptance is NOT ATTESTED,
  qualification is UNQUALIFIED, verification is NOT RUN.

API:
- BindingsManifestInspector.ParseManifest(json), ParseLock(json), Inspect(json, lockJson)
- await new BindingsWorkspaceReader().OpenAsync(absoluteWorkspace, project,
  bindingArtifactId: optional, lockArtifactId: optional, cancellationToken: token)
- await new EdalizeConfigInspection().LoadAsync(absoluteConfigPath, token); this is a
  bounded raw preview for `*.eda.yml` / `*.eda.yaml`, with content SHA and stale
  recheck only. It does not parse YAML, resolve dependencies, invoke a tool,
  download packages, or execute hooks.
- await new PeakRdlDumpInspection().LoadAsync(absoluteDumpPath, token); reads a bounded
  local PeakRDL `-F` text dump without invoking PeakRDL. Null, empty and whitespace-only
  paths are refused at the public API boundary before filesystem access.

Scope: UI shell/DI wiring deferred to I01; handle-based/race-safe workspace reads
deferred to S02/I06. The filesystem path checks here prohibit traversal,
reparse points and out-of-workspace references but cannot defend against a
malicious concurrent path swap. Independent source closure resolution and
evidence authority belong upstream (CW-STUDIO-01/02/05); none is implemented
or claimed here. WinUI/Reactor dependencies deliberately absent.

Test:
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -c Release
The pinned producer manifest fixture is real and intentionally lacks
source-resolution digests. To exercise lock comparison, tests add clearly
synthetic assembly/source/symbol pins to a copied fixture; the lock is
synthetic shape-only and is **not** independently admitted, qualified, or
verified. The original unpinned fixture is asserted UNCHECKABLE when paired
with any well-formed synthetic lock.
