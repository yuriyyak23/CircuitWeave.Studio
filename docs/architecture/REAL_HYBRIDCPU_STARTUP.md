# Publish a HybridCPU word operation and open it in Studio

These launchers target bounded Golden and working-tree scalar operations. For supported SDK projects, use the [C# project to Core publication route](FILE_PUBLICATION_AND_LAUNCH.md#c-project-to-core-publication).

On Windows, use the repository's pinned .NET SDK, Git, and trusted local CircuitWeave and HybridCPU checkouts. Run the launchers from the Studio repository root. Replace the example directories with your checkout and output paths.

## Pinned Golden AddWord

```cmd
Run-HybridCpu-AddWord.cmd "<Core checkout>" "<Golden ISE checkout>" "<publication output directory>"
```

The launcher uses the local Golden blob `HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs` at `6946ccab9d888f7dae0a4d8e18480f436138acd9`. The checked Golden blob has SHA-256 `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe`. The producer independently checks the Git blob and source hash. Core owns the operation and selects its SDK from its working directory. The launcher invokes the equivalent of:

```cmd
dotnet run --project "src\CircuitWeave.Cli\CircuitWeave.Cli.csproj" --configuration Release -- studio publish-addword --golden-source "<absolute captured Golden file>" --manifest "<Core checkout>\samples\HybridCPU\bindings.v0.2.json" --output "<absolute workspace>"
```

The [pinned CLI entry point](https://github.com/yuriyyak23/CircuitWeave/blob/66ffa4af96c3a8dbb1fb65f8cb8b31b1c3acae2c/src/CircuitWeave.Cli/Program.cs) publishes bounded candidate HWIR for the AddWord path. The launcher opens UIv2 only after producer success and the presence of `studio.project.json`. Missing checkout, Git object, SDK, CLI or producer refusal stops the launch. The pinned operation's documented scope is source-derived candidate HWIR. RTL and independent verification are `NotRun`.

## Captured working source

The working launchers use the producer and the HybridCPU ISE working checkout. The capture and project metadata describe the selected inputs. Git HEAD identifies the base revision, and the producer checks captured bytes before publication.

| Launcher | Published subset |
|---|---|
| `Run-HybridCpu-Working-AddWord.cmd` | AddWord |
| `Run-HybridCpu-Working-MultiplyWord.cmd` | MultiplyWord and SignExtendWord |
| `Run-HybridCpu-Working-WordDispatch.cmd` | Default ADDW, SUBW and MULW branches of Compute. The optional bounded dispatcher profiles extend that subset explicitly. Outside the selected scope the producer reports `supported=false`. |

```cmd
Run-HybridCpu-Working-AddWord.cmd "<Core checkout>" "<working ISE checkout>" "<publication output directory>" --publish-only
Run-CircuitWeave-Studio.cmd "<publication output directory>\studio.project.json"
```

Pass `--publish-only` to produce files without opening Studio. If publication fails, the launcher leaves Studio closed. A HardwareBridge diagnostic sidecar is source metadata and cannot serve as the Studio manifest. The graph represents the published HWIR subset. Source inventory, dependency observations, and separately published RTL, waveforms, or run receipts retain their producer qualification. See [publication and launch](FILE_PUBLICATION_AND_LAUNCH.md) and [artifact formats](FORMATS_AND_EVIDENCE.md).

## Source inventory and optional candidate run

The working producer validates the captured project and source identities, dependency index, and observed MSBuild imports. Where the publication includes selected generator outputs, Studio checks the published text hashes and distinguishes generated partial declarations from disk sources. The HardwareBridge HWIR source-index checks cover identity, declarations, and member consistency. These results describe the published inputs and the recorded capture scope. Freshness, evaluated project closure, generator observations and processor coverage each require their own scope and identities.

For a producer command that accepts `--candidate-run`, supply the absolute output directory from the separate Windows candidate run. For MultiplyWord, the producer smoke script is `tests/CircuitWeave.P14.Cli/WindowsGoldenRtlSmoke.ps1` with `-Operation MultiplyWord`. Use the same source inputs for the run and publication. The producer matches the receipt's MLIR and payload digests before it imports RTL and VCD and records unattested `candidateRunProvenance`. See the [producer compatibility notes](../implementation/EXT08_ProducerBundleProbe.md) and [run evidence and retention](FORMATS_AND_EVIDENCE.md#run-evidence-and-retention) for externally retained candidate payloads.
