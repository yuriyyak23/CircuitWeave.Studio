> **CURRENT STATUS (2026-12-30).** Current Studio status is governed by RepairPlan handoffs and CWFunctionalGapPlan. Studio Integration `0376e142a9f7635104bd4014ded0eb942082192e` remains CandidateOnly pending Host custody and approved same-attempt inputs. Historical hashes and statuses do not establish current WriterReady, Integrated, runtime or qualification.`n`n# Внешние источники и лицензии

- [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave) публикует HWIR, Bindings Manifest, RTL и результаты проверок.
- [HybridCPU-v2 CloseToHSL](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL) — зафиксированный исходный семантический ориентир. Для конкретной публикации сверяйте её manifest и evidence.
- [Профили и реестр внешних инструментов](../architecture/external-tools/README.md) описывают происхождение поставок, проверку установленных файлов и условия запуска.
- [Контракт публикации и запуска](../architecture/FILE_PUBLICATION_AND_LAUNCH.md) определяет границы доверия к проектам, манифестам и результатам внешних инструментов.

Studio распространяется по [GPL-3.0](../../LICENSE). Требования к NOTICE, лицензиям зависимостей, SBOM и квалификации поставки описаны в [EXT15](../implementation/EXT15_Release.md). Действующий SDK pin хранится в [global.json](../../global.json).
