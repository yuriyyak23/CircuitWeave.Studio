# CircuitWeave Studio UIv2

WinUI 3 / Microsoft.UI.Reactor workbench for inspecting immutable CircuitWeave publications. Open a `studio.project.json` through the native picker or pass its exact path with `--project`. StudioWorkspaceLoader validates the publication before the workbench switches its accepted revision.

The workbench includes Project Overview, read-only stage views, exact artifact tabs and passive profile inspection. Explicit pinned actions are available for Graphviz layout, Verible RTL lint/format preview, Icarus compile-only checks and GTKWave handoff, each through its existing one-use host gate. These actions do not establish verification or equivalence. OpenROAD/OpenSTA/nextpnr physical design remains report-only; independent evidence remains separate from artifact inspection.

Visual Studio uses the tracked `CircuitWeave.Studio.UIv2` launch profile for a blank workspace. Select `HybridCPU Studio examples` to open the tracked sample; its absolute path is expanded from `$(ProjectDir)`, including checkout paths with spaces. For producer publications, use the root `Run-CircuitWeave-Studio.cmd --project "<absolute path>"` launcher.

The [Whole Intel 8080 CPU demonstration](../../samples/Actual8080/README.md) records the current SDK CandidateOnly CPU export and external SKY130 RTL/routed artifact. The archived OpenROAD run is external, not an admitted Stage 8 report; the newest opener needs its exact reviewed workspace bundle, which is not present in the checked-in tree. Earlier CPU snapshots retain their own source and RTL identities.

See the [documentation index](docs/README.md) for architecture, roadmap, current status and Windows acceptance.
