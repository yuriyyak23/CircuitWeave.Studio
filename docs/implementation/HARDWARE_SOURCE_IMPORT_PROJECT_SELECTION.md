# Hardware source import: project and file selection

The import dialog uses one workspace to choose an input, approve read roots, inspect a passive list of projects and C# files, and prepare a draft export. Choose a solution or project, choose a read root containing it, and select **Analyze projects** to approve the displayed roots. The export folder is selected separately; it is not a read root. Discovery does not run MSBuild, restore, build tasks, analyzers, generators or the compiler.

Discovery reports problems together below the file list. If a reference lies outside the approved roots, choose a common parent read root or explicitly add the appropriate directory and analyze again. Only approve folders you intend Studio to read. Project and file checkboxes select root types from those source files. Dependency analysis may add types and files from unchecked sources; review the resulting draft plan before exporting.

The inventory is advisory: it is not an evaluated project graph and does not fully model conditions, imports, linked or generated sources, or `Compile Include`/`Remove`. The existing bounded source scan still processes the complete discovered graph before building a plan; deselecting a project does not suppress its errors or restrict the scan. Scope problems and unsupported constructs can therefore block the draft. Export remains unqualified and does not run compiler admission or generate HWIR/RTL.

Read roots and output destinations require fixed local directories. The existing filesystem threat model does not guarantee protection against hardlinks or hostile concurrent filesystem changes. UI, regression tests and real HybridCPU discovery require validation on the target Windows/.NET environment.
