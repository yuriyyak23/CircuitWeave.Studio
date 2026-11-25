# Contributing to CircuitWeave Studio

1. Start with [current status](docs/current/STATUS.md), then read [Whitebook](docs/whitebook/README.md), [Roadmap](docs/roadmap/README.md) and [ADRs](docs/adr/README.md).
2. Keep portable projects free of Reactor/WinUI, CircuitWeave backend implementation, and Golden ISE runtime dependencies.
3. Change a versioned schema only with a migration path and positive/negative parser tests.
4. Every PR needs a test matrix for Windows WinUI compile, Linux core tests, unknown schema/path refusal, source/evidence trust and verified toolchains where relevant.
5. Never change `StudioDocumentTrust` to VerifiedEvidence based on display text, user clicks, similar node names, external process exit code, or a synthetic example.
6. Treat native tools and SVG/WebView2 content as untrusted; no arbitrary executables or scripts read from project manifest.
7. Make headless models and deterministic exporters functional before investing in complex UI visualization.

Do not merge a failing CI PR. Distinguish a compilation test from runtime WinUI launch, and from Golden↔RTL proof. Do not automatically update .NET 11 SDK or Microsoft.UI.Reactor preview dependencies without a compatibility gate.

## Publication and documentation changes

Use [the loader contract](docs/architecture/FILE_PUBLICATION_AND_LAUNCH.md), [compatibility matrix](docs/architecture/FORMATS_AND_EVIDENCE.md) and [provider policy](docs/architecture/PROVIDERS.md) as the current documentation. Confirm a claim against the exact schema, source path and effective UI entry point. Keep the current status, affected contract, owner tasks and document registry aligned.

Agents and contributors must use the normal manifest admission path. A raw capture, refusal receipt or loose sidecar cannot open a workspace or authorize a tool. Preserve the distinctions among demo data, candidate artifacts, reported status and independent verification. Record exact revisions, profile identity, commands, exit codes and test scope. Mark unrun scenarios explicitly and keep dirty local receipts separate from tracked evidence. Keep this repository's changes local. Record producer requirements as owner tasks and leave Core, HB and Golden changes to those owners.
