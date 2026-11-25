# Дальнейшая интеграция с CircuitWeave и CircuitWeave-Studio

> Эти правила относятся к installer package. Применяемая UIv2 политика описана в [матрице providers](../../docs/architecture/PROVIDERS.md), а границы квалификации — в [текущем статусе](../../docs/current/STATUS.md).

Эти скрипты являются **локальным dev bootstrap**, не runtime updater, не package manager внутри приложения, не расширением доверия к tool output.

- `CircuitWeave.ToolBridge` разрешает и ограничивает внешние процессы. `CircuitWeave.Verification` остаётся единственным владельцем принятия проверяемых доказательств. `CircuitWeave.IP` проводит functional/temporal/licence/target compatibility.
- `CircuitWeave-Studio` читает immutable snapshots, отображает outputs, предоставляет явное действие пользователя для launch. Источники WaveCrux/ROHD/wellen не разрешают автоматически включать сеть или ослаблять WebView2 CSP.
- `fusesoc`/`edalize`: Python `run` может порождать дочерние EDA-процессы. **Не разрешать выполнение загруженных файлов workspace только потому, что Python venv установлен.** Нужен отдельный sandbox с policy на child-process tree, mounts, network и resource budgets.
- Hardware evidence: `yosys --version`, успешный `sby`/`eqy` или существование формального отчёта НЕ означают, что исходный C# эквивалентен RTL. Сопоставление source → HWIR → RTL — отдельное независимое доказательство.
- Waveforms: `wellen`/WaveCrux хороши как reader/viewer, а не как verification authority. Строгие X/Z, aliases, timescales, ordering и truncated/corrupt tests необходимы до production integration.
- Конкретные пути из `installation-report.json` можно передать в manual provider setup. **Не** импортировать весь отчёт напрямую как авторизованный manifest исполнения.
- `circt-firtool` — отдельная inventory declaration для соседнего executable locked CIRCT package. Пакетный archive SHA не равен executable SHA и не создаёт approval; Studio profile generator повторно проверяет exact executable/runtime bytes, а запуск требует своего host route и явного разрешения.

Roadmap: [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave/blob/main/docs/roadmap/09_External_Tool_Adoption_2026-11-10.md), [Studio](https://github.com/yuriyyak23/CircuitWeave-Studio/blob/main/docs/roadmap/External_Tools_Adoption_2026-11-10.md).
