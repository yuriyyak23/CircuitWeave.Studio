# External-tools setup

Use the [provider matrix](PROVIDERS.md) to choose the operation you need. Tool Center distinguishes installation inventory, a matching local profile, and approval for a specific action. Opening a publication leaves all three under operator control.

## Generate or select the local profile

From a Studio checkout on Windows:

```powershell
# Plan installation. Add -Install to explicitly download and extract.
.\CircuitWeave_External_Tools_Install\scripts\Install-Windows.ps1 -Profile core

# Inspect local installation receipts. -Probe separately opts into tool probes.
.\CircuitWeave_External_Tools_Install\scripts\Verify-Windows.ps1

# Generate executable hashes and the supported runtime inventories.
.\eng\external-tools\New-ExternalToolProfile.ps1

# Exercise profile-generation fixtures without running EDA tools.
.\eng\external-tools\Test-ExternalToolProfile.ps1
```

To generate the profile at the conventional location, specify it explicitly:

```powershell
.\eng\external-tools\New-ExternalToolProfile.ps1 -OutputPath "<LOCALAPPDATA>\CircuitWeaveStudio\external-tools.local.json"
```

The [example profile](../../config/external-tools.example.json) shows the JSON shape. Local profiles contain machine-specific paths and pins and are ignored by Git. Regenerate the affected runtime pins after an install or upgrade. For nonstandard layouts, use the scripts' destination or ExTool-root options and select the resulting profile explicitly.

## What UIv2 loads

The absolute `--external-tools-profile` argument overrides the saved selection. Without either, Studio checks the conventional LocalAppData path, then the checkout-local `config/external-tools.local.json` hint. The passive Tool Center loader leaves a missing profile absent and shows setup diagnostics when required inputs cannot be read. Its nextpnr inventory display defers the large embedded-Python rehash until action validation. See [profile and publication startup](FILE_PUBLICATION_AND_LAUNCH.md#selection-and-startup).

The installation report enumerates expected tools and paths. The optional downloader report describes discovered files and distinguishes an absent, unreadable or empty report. Neither report supplies executable pins. Tool Center parses the independent bounded local profile, validates its shape and compares the executable or typed runtime identity for supported inspection and action paths. Changed pins, missing files and unsupported actions fail within their applicable gates.

| Profile inputs | Purpose |
|---|---|
| Executable path, expected version and SHA-256 | Select a specific approved-provider executable. Archive hashes belong to installation inventory. |
| Typed Windows runtime identity | Bind each provider's staged files. Examples include Graphviz's DLL and plugin inventory, GTKWave's direct DLLs, and Icarus's bounded helper tree. |
| Typed WSL tool/runtime and collateral identity | Bind each physical experiment's local runtime, selected tool and required target files. |
| Separate C# HLS producer, SDK and generator route locks | Pin the Core capture and producer route, runtime closure, trusted public key and host-budget configuration. These are machine-local inputs used by the C# HLS wizard. |

Provider actions use fixed code-owned commands and time/output ceilings, check the current artifact and runtime, and require explicit scoped approval. Current Icarus capabilities include the approved native syntax check and a separate sample WSL simulation experiment. Native Yosys and Slang source execution remain gated off. Consult the [provider matrix](PROVIDERS.md) for the exact action scope and the [C# project route](FILE_PUBLICATION_AND_LAUNCH.md#c-project-to-core-publication) for the SDK evaluation and generator approvals.

The fixture smoke validates PE inventory and refusal paths, including incomplete or malformed runtime sets and preservation of the previous profile on rejected regeneration. Tool isolation, exact run results and publisher authenticity require evidence from their own boundaries. See [run evidence and retention](FORMATS_AND_EVIDENCE.md#run-evidence-and-retention).
