# Studio publication and launch

CircuitWeave publishes a `cwstudio.project/v1` manifest and snapshot artifacts. Studio opens an explicitly selected local manifest, checks declared sizes and SHA-256 values, and imports the default HWIR graph. Source maps, RTL, VCD and producer receipts are optional bounded data; a digest establishes byte consistency, not authentication or hardware correctness. A rejected or stale publication must not replace the last accepted workspace. Producer publishes the manifest last; file changes trigger revalidation, not a compiler or tool launch.

The active Windows UI project is `src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj`, included in `CircuitWeave.Studio.slnx`. From the repository root on Windows x64, with the SDK specified in `global.json` installed:

```powershell
dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
```

Select a `studio.project.json` in the UI. A build alone does not establish interactive launch or accessibility. The `eng/run-winui.ps1` and `eng/run-winui.cmd` launchers target the active UI and accept an optional project manifest. The build gate uses the same project through `CircuitWeave.Studio.WinUI.slnx`.

For operator-selected setup or isolated profile checks, Studio also accepts `--external-tools-profile <absolute-local-path>` at startup; it can be combined with `--project <studio.project.json>`. The explicit profile path must be canonical, local, and have an existing directory tree with no reparse components. If the profile file is absent, Studio may create only its empty setup scaffold in that existing directory. It never creates missing parent directories, and an override never grants tool execution approval. Invalid startup syntax shows usage and skips profile loading, so malformed arguments do not scaffold the default profile. The profile override does not isolate other per-user preferences or AppContainer recovery state. The launch helpers accept `-ExternalToolsProfile` in PowerShell or the second CMD argument; for profile-only CMD use an empty first argument.

Opening or refreshing a project never authorizes commands, scripts, hooks or a viewer. GTKWave handoff is a separate explicit action tied to a known VCD, trusted runtime and approval. A sample VCD is demonstrative. Source inventory and captured source excerpts describe producer-published bytes; source paths are not opened to establish freshness. Unindexed build-state and receipt claims are diagnostic and unqualified. `StructuralOnly` and `Formal NotRun` do not imply C#–HWIR–RTL or Golden equivalence.

The workspace reader is not a sandbox for an adversarial concurrent writer. Path containment, link checks and bounded reads do not by themselves prove protection against every race. See [security and UI](SECURITY_AND_UI.md), [providers](PROVIDERS.md), and the [current adoption roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md).
