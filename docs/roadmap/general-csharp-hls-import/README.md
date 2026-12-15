# Production C# HLS import
Актуализировано 16.12.2026.
1. HardwareBridge закрепляет compiler inputs, snapshot и request-bound run.
2. Core разрешает exact source symbol и hardware intent, строит typed BIR, HWIR и RTL.
3. Publication закрепляет artifact bytes и design index.
4. Studio проверяет request/result, manifest, inventory и admission, затем обновляет workspace.

Packed v1/v2/v3 читаются request/result readers. V3 задаёт NonNullSelectedPaths и optional returnPort. Внешний provenance остаётся packed-transition-candidate/v1. Ненулевой schedule требует schedule-aware reader.

Полный import/admission RAM/scheduled, общий publication receipt и explicit Prototype receipt activation остаются открытыми. CanAdmitPublication диагностического transition reader равен false.

[Действующий план](../STUDIO_CORE_REFACTORING_ROADMAP.md) · [TODO](../../../../CircuitWeave-main/docs/TODO.md) · [STATUS](../../current/STATUS.md)
