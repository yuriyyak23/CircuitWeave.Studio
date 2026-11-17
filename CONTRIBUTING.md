# Contributing to CircuitWeave Studio

1. Read [Whitebook](docs/whitebook/README.md), [Roadmap](docs/roadmap/README.md) and [ADRs](docs/adr/README.md).
2. Keep portable projects free of Reactor/WinUI, CircuitWeave backend implementation, and Golden ISE runtime dependencies.
3. Change a versioned schema only with a migration path and positive/negative parser tests.
4. Every PR needs a test matrix for Windows WinUI compile, Linux core tests, unknown schema/path refusal, source/evidence trust and verified toolchains where relevant.
5. Never change `StudioDocumentTrust` to VerifiedEvidence based on display text, user clicks, similar node names, external process exit code, or a synthetic example.
6. Treat native tools and SVG/WebView2 content as untrusted; no arbitrary executables or scripts read from project manifest.
7. Make headless models and deterministic exporters functional before investing in complex UI visualization.

Do not merge a failing CI PR. Distinguish a compilation test from runtime WinUI launch, and from Golden↔RTL proof. Do not automatically update .NET 11 SDK or Microsoft.UI.Reactor preview dependencies without a compatibility gate.
