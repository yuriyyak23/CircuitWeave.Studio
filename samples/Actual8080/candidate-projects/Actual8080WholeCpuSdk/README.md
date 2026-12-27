# Retained historical Whole CPU SDK workspace

This is the byte-identical manifest and its 11 referenced artifacts from the SDK export `whole8080-20261224-2259/sdk02/workspace`. Manifest SHA-256: `773ed80c4dcb4818d3fb3d9802a66dc725078da8644b4f32e880d695e338075a`. Request SHA-256: `f5949a656696fb7e88f0ae2b0b9aa40d5cf906b8a13ad55fd1dc38ca2b9e48ea`; semantic snapshot: `7237918599c9fd334bb06e841010fd23009dcab6d666091224757b78e3945fe0`.

Open this retained snapshot by selecting its [studio.project.json](studio.project.json) in the normal Studio publication picker. It is not the current default opener target. See the [current Whole CPU guide](../../README.md) for the latest reviewed export and archive.

Coverage is `ExplicitFilesOnly`, with one selected compilation entry, `ClockedCpuExecute.Tick`, and canonical top `actual8080_clocked_execute`. This SDK snapshot is separate from the historical MSBuild Host captures. The source inventory includes available symbols for the full source closure; it does not prove that every managed method has a hardware implementation. Source-to-HWIR and Source-to-RTL mapping are `Unmapped` because the producer supplies no such mapping. No name-based links are inferred.

The design is `CandidateOnly`, structural only, with no established trusted producer provenance. Optimization execution, simulation, independent semantic verification, physical qualification, Local admission and applied-run publication remain `NotRun`. Yosys synthesis recorded in the original SDK export is separate structural evidence; it is not an independent CPU equivalence verdict or a manifest-member physical report.

Historical method-only snapshots are retained separately. The default opener now selects a newer reviewed whole-CPU workspace, not this snapshot.
