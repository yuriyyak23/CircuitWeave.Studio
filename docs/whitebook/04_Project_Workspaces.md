# Проекты, snapshots и артефакты

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.\n\n**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)\n\n## Назначение и семантика

Студийный проект состоит из manifest `cwstudio.project/v1`, относительных ссылок на внешние файлы и optional default hardware graph artifact. Нельзя включать в manifest исполняемый код, команды shell, абсолютные пути или учётные данные. Файлы могут ссылаться на `hwir/v0.1`, `hwbindings/v0.2`, SV, VCD/FST, DOT/SVG и evidence. Файловая система не считается доверенной только потому, что проект был открыт.

## API и реализация

WorkspaceArtifactLocator нормализует путь и ограничивает его локальным workspace; symlink/junction traversal остаётся отдельным будущим hardening. Хэши исходников/RTL/lock должны проверяться до предъявления Verified. Загруженный legacy artifact может быть показан как StructuralOnly без claims об эквивалентности.

## Граница ответственности / Gate

Приёмка: roundtrip manifest, unknown schema refusal, duplicate artifact ID refusal, traversal refusal, oversized-file refusal, cancellation and safe recovery.
