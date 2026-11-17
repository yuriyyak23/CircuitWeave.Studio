# Studio and CircuitWeave file transport

The producer publishes a root `studio.project.json` with content-addressed snapshots. Studio reads the declared artifacts, checks the applicable path, schema, size and digest constraints, and projects accepted data for inspection. See [publication and launch](FILE_PUBLICATION_AND_LAUNCH.md) and [formats and evidence](FORMATS_AND_EVIDENCE.md).

Supported artifact kinds cover HWIR, source maps, candidate RTL, VCD, retire traces, and versioned producer receipts. In `cwstudio.retire-trace/v1`, candidate headers declare `sourceKind=golden|rtl` and `disposition=candidateUnqualified`. Events carry numeric 64-bit PC and instruction values, context and sequence.

Studio can read an adjacent `studio-build-state.json` with schema `cwstudio.build-state/v1` and status `candidateOnly`. This sidecar is diagnostic because the project manifest does not declare its digest. A matching trace or a producer-reported success remains candidate information. See the [producer compatibility contract](../implementation/EXT08_ProducerBundleProbe.md).
