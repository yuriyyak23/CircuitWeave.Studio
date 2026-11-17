# Publish a HybridCPU word operation and open it in Studio

On Windows, use the repository's pinned .NET SDK, Git, and trusted local CircuitWeave and HybridCPU checkouts. Run the launchers from the Studio repository root. Replace the example directories with your checkout and output paths.

## Pinned Golden AddWord

```cmd
Run-HybridCpu-AddWord.cmd "D:\source\CircuitWeave" "D:\source\HybridCPU-v2" "D:\out\cwstudio-addword"
```

The launcher reads the Golden source blob at commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` from the local Git checkout. The producer command `studio publish-addword` publishes candidate HWIR for `AddWord` and `SignExtendWord`. The launcher opens Studio after successful publication.

## Captured working source

The working launchers use the producer and the HybridCPU ISE working checkout. The capture and project metadata describe the selected inputs. Git HEAD identifies the base revision, and the producer checks captured bytes before publication.

| Launcher | Published subset |
|---|---|
| `Run-HybridCpu-Working-AddWord.cmd` | AddWord |
| `Run-HybridCpu-Working-MultiplyWord.cmd` | MultiplyWord and SignExtendWord |
| `Run-HybridCpu-Working-WordDispatch.cmd` | ADDW, SUBW and MULW branches of Compute. Other opcodes have `supported=false`. |

```cmd
Run-HybridCpu-Working-AddWord.cmd "D:\source\CircuitWeave" "D:\source\HybridCPU ISE" "D:\out\cwstudio-working-addword" --publish-only
Run-CircuitWeave-Studio.cmd "D:\out\cwstudio-working-addword\studio.project.json"
```

Pass `--publish-only` to produce files without opening Studio. If publication fails, the launcher leaves Studio closed. A HardwareBridge diagnostic sidecar is source metadata and cannot serve as the Studio manifest. The graph represents the published HWIR subset. Source inventory, dependency observations, and separately published RTL, waveforms, or run receipts retain their producer qualification. See [publication and launch](FILE_PUBLICATION_AND_LAUNCH.md) and [artifact formats](FORMATS_AND_EVIDENCE.md).

## Source inventory and optional candidate run

The working producer validates the captured project and source identities, dependency index, and observed MSBuild imports. Where the publication includes selected generator outputs, Studio checks the published text hashes and distinguishes generated partial declarations from disk sources. The HardwareBridge HWIR source-index checks cover identity, declarations, and member consistency. These results describe the published inputs. They do not establish current source freshness, full MSBuild evaluation, generator closure, or processor elaboration.

For a producer command that accepts `--candidate-run`, supply the absolute output directory from the separate Windows candidate run. For MultiplyWord, the producer smoke script is `tests/CircuitWeave.P14.Cli/WindowsGoldenRtlSmoke.ps1` with `-Operation MultiplyWord`. Use the same source inputs for the run and publication. The producer matches the receipt's MLIR and payload digests before it imports RTL and VCD and records unattested `candidateRunProvenance`. See the [producer compatibility notes](../implementation/EXT08_ProducerBundleProbe.md).
