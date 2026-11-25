# External tool security gates

> Текущие регистрации и операции перечислены в [матрице providers](../PROVIDERS.md). Ниже приведены требования к расширениям, форматы или порядок внедрения. Результаты version probes и лабораторных границ имеют ограниченную область.

- A native action requires an explicit user gesture, a trusted local profile with pinned executable and applicable runtime identity, fixed arguments, bounded input/output and time, and cancellation. Project files, download metadata and installation reports do not authorize execution.
- Slang and Yosys source execution remain **Blocked**. AppContainer, LPAC, WSL, MXC, hashes and version probes alone are not a production isolation boundary. The independent [isolation evidence roadmap](../../roadmap/external-tools-isolation-evidence/README.md) defines the snapshot, aliases, configuration, network, descendants, race, cancellation and cleanup controls required on the actual pinned tools.
- Web content requires an independently reviewed offline origin and CSP, navigation and message restrictions, and sanitized SVG. Do not relax the global WebView2 policy or add networking for an integration.
- A future WaveCrux transport or wellen process needs a separate security design covering authentication, hostile input, resource limits, cancellation and packaging. No port or process is authorized by opening a project.
- Raw tool status, exit code, report or digest cannot establish formal verification or hardware equivalence. Record tool and dependency versions, licensing and distribution requirements for releases.

Use the existing registry, approval bridge and bounded readers; do not create a parallel execution authority. See [security and UI](../SECURITY_AND_UI.md).
