# CircuitWeave / CircuitWeave-Studio — External EDA installers

> Каталог отвечает за локальную установку. Актуальные операции UIv2 и условия их допуска описаны в [матрице providers](../docs/architecture/PROVIDERS.md). Архив, executable pin, version probe и разрешение на обработку HDL имеют разные области действия.

**Состояние каталога: 11 ноября 2026 года.** Это независимый пакет сценариев для локальной разработки и PoC. Скрипты не вносят изменений в репозитории, не регистрируют providers внутри Studio и **не доказывают корректность HDL/RTL**.

## Быстрый запуск

**Windows 11 / PowerShell (x64):** установите Python 3.12+; затем из распакованной папки:

```powershell
# Просмотр плана БЕЗ скачивания и установки
.\scripts\Install-Windows.ps1 -Profile all

# P0/P1: OSS CAD Suite + slang-server + CIRCT + Verible (скачать, проверить SHA-256, распаковать)
.\scripts\Install-Windows.ps1 -Profile core -Install

# P1: изолированный Python FuseSoC/Edalize/PeakRDL + pinned PULP/Bender sources
.\scripts\Install-Windows.ps1 -Profile ip -Install

# Исходники viewers/парсера (это пока НЕ работающие программы)
.\scripts\Install-Windows.ps1 -Profile viewers -Install

# Проверить установленные файлы и источник получения
.\scripts\Verify-Windows.ps1
.\scripts\Verify-Windows.ps1 -Probe
```

**Linux / WSL2 (x64 либо ARM64 по наличию бинарника):**

```bash
python3 --version     # 3.12+
./scripts/install-linux.sh all
./scripts/install-linux.sh core --execute
./scripts/install-linux.sh ip --execute
./scripts/install-linux.sh viewers --execute
./scripts/verify-linux.sh --probe
```

**Полная установка одним вызовом:** Windows `-Profile all -Install`, Linux `all --execute`. Она включает **все бинарные и Python-инструменты данного пакета плюс закреплённые исходники**, но ROHD/wellen/WaveCrux останутся `source-only` до подтверждённой сборки/интеграции. Нельзя объявлять статус «всё готово» по одному завершившемуся bootstrap. Для opt-in сборки Bender/Flutter: Windows `-BuildSource -Install`, Linux `--build-source --execute` (Rust/Flutter и системные build prerequisites должны быть установлены отдельно).

Профиль `all` также объединяет уникальные записи из `downloader-catalog.json`. Известные компоненты больших комплектов (например, Yosys/Verilator/Icarus из OSS CAD Suite), pinned Python-пакеты и pinned Git sources пропускаются во втором каталоге, чтобы не скачивать их повторно. Дополнительные загрузки сохраняются в `downloads/<tool-id>/`, рядом с `download-report.json`; проверенные установочные архивы и распакованные пакеты остаются в `cache/` и `packages/`, закреплённые Git исходники — в `sources/`. GitHub, GitLab, PyPI, SourceForge, source snapshots, bundles и manual-only записи обрабатываются согласно полю `mode` каталога. Записи `manual` и `bundle` описываются в отчёте как неподлежащие отдельной загрузке. По умолчанию `all` только печатает офлайн-план; сетевой запрос и сохранение файлов требуют `-Install` / `--execute`. Только расширенный каталог запускается профилем `catalog` (`-Profile catalog -Install` в Windows, `catalog --execute` в Linux); `--catalog` добавляет его к выбранному профилю.

**Рекомендуемая Windows-модель:** WinUI Studio работает на Windows, а тяжёлые EDA workflows по возможности выполняются в WSL2 Linux. Это отдельные installation roots, **Windows EXE не следует запускать из WSL как доказательный инструмент без явной конфигурации**. OSS CAD Suite сам рекомендует WSL. См. [официальную инструкцию](https://github.com/YosysHQ/oss-cad-suite-build#installation).

## Установка по пяти направлениям roadmap

| Направление | Чем обеспечивается | Что реально автоматизировано |
|---|---|---|
| slang + slang-server | Slang (OSS CAD Suite), slang-server v0.3.1 | Verified SHA-256 binary archives; LSP-подключение в Studio отдельно |
| Yosys + ROHD Schematic | Yosys (OSS CAD Suite), ROHD Schematic Viewer | Yosys установлен; Flutter source pinned, Web/VS Code viewer пока отдельно |
| wellen + WaveCrux / ROHD Wave Viewer | wellen Rust, WaveCrux Flutter/Rust, ROHD Wave Flutter | Git source snapshots; сборка условная и потребует Flutter/Rust; **C# FFI не установлен** |
| SBY + EQY + MCY + Evidence Explorer | все три входят в OSS CAD Suite | CLI из архива; Studio report readers не интегрируются установщиком |
| FuseSoC/Edalize + PeakRDL + PULP IP | venv + pinned Python direct requirements; PULP Git commits | Venv package install (developer only) + Git source snapshots; IP qualification отдельно |

**Дополнительно**: CIRCT, Verible, Verilator, Icarus, nextpnr, SMT solvers, Surfer/GTKWave из OSS CAD Suite (зависит от бинарной платформы), Bender Git source snapshot; optional Cargo build. Отдельные Graphviz/netlistsvg, WaveCrux installer, FPGA vendor suites, KLayout/OpenROAD и прочие secondary providers перечислены в [каталоге](docs/OPTIONAL_TOOLS.md) и **не маскируются под автоматически установленные**.

## Безопасность и воспроизводимость

1. **По умолчанию только план**. Download, Git checkout, Python dependency install и Rust/Flutter build выполняются только после `-Install` / `--execute`.
2. Бинарные GitHub Releases закреплены конкретными тегами **и SHA-256, проверенными через GitHub Release API** на дату каталога. Скачивание/распаковка заблокированы при несовпадении хеша. Не происходит auto-update до `latest`.
3. Python tools устанавливаются **в отдельное venv**, с закреплёнными *прямыми* версиями. Их транзитивные зависимости пока не hash-locked: вывод `resolved-packages.txt` фиксирует реально установленное окружение, но **это не production supply-chain lock**. Перед CI/release следует создать wheelhouse + fully hashed lock.
4. PULP/ROHD/WaveCrux/wellen/Bender клонируются на конкретные Git commit, не на перемещающуюся ветку. **Наличие checkout не равно бинарной установке**; в отчёте `source-only`.
5. Нет запуска shell-команд, прочитанных из проектов, профилей Studio или external tool manifests. Скрипт вызывается пользователем, а не CircuitWeave `ToolBridge` или WinUI.
6. Обработка ZIP/TAR использует защиту от path traversal; для TAR нужен Python 3.12+ (`tarfile.data_filter`). Рабочие инструменты требуют самостоятельного review лицензий, ABI и target pin.
7. Установка по умолчанию без admin-прав и без изменения системного PATH. В checked-out Studio на Windows это соседняя папка `..\CircuitWeave ExTool\installation-report.json`; явный `-Destination` остаётся доступен. На Linux укажите `--dest` явно.

## После установки

- Запустить `Verify-*` и проверить `installation-report.json` с реальными путями к executable, Python venv и pinned source. `sha256` для `binary-archive` относится к архиву; `executableSha256` — наблюдаемый digest распакованного файла, только inventory metadata. Для CIRCT locked Windows package report может содержать отдельную запись `circt-firtool` для строго соседнего `firtool.exe`; её `packageId` ссылается на CIRCT, archive digest остаётся digest всего пакета, а executable SHA считается отдельно. Эта запись не является разрешением запуска. Профиль Studio повторно проверяет PE и независимо хеширует `firtool.exe` вместе с прямыми DLL, сохраняя отдельные `circt` и `circt-firtool` identities. Для `python-eda` отчёт показывает venv path, runtime version и digest интерпретатора; это не pin и не разрешение запуска в Studio.
- **Обновить derived inventory** без переустановки можно локальной командой `python .\CircuitWeave_External_Tools_Install\scripts\install.py --refresh-inventory --dest "<USERPROFILE>\Desktop\CircuitWeave ExTool"` (для отдельной `final` копии добавьте `\final` к `--dest`). Она сверяет CIRCT и OSS CAD Suite release/archive с lock, наблюдает sibling `firtool.exe`, `iverilog.exe`, `verilator_bin.exe`, `sby.exe`, `eqy.exe` и `mcy.exe`, атомарно изменяет только `installation-report.json` и не запускает инструменты. Derived executable SHA — только inventory; package version не является CLI version и не создаёт pin, capability или разрешение запуска. Совпадение с запакованным suite недостаточно для проверки runtime DLL или CLI версии.
- **Вручную** зарегистрировать необходимый конкретный бинарник/версию/digest в существующих `CircuitWeave.ToolBridge` / `Studio.ApprovedToolRegistry`; отчёт bootstrap не является approval.
- Выполнить отдельные функциональные probes: простой SV parse, netlist `write_json`, small formal SAT/UNSAT, waveform 4-state тест, RTL simulation и негативные случаи.
- Если нужно встроенное отображение Flutter/внешние WCP/TCP, выполнить threat model, CSP review и UI-approval workflow до использования; установка Flutter-проекта не делает viewer безопасным для WinUI.

## Содержимое

- `toolchain-lock.json` — зафиксированные GitHub Release URL/SHA256, Python direct versions, pinned Git commits.
- `downloader-catalog.json` — динамические и дополнительные источники; `scripts/catalog_download.py` — адаптированный обработчик этих источников с отдельными каталогами по ID.
- `scripts/install.py` — общее ядро установки, dry-run, проверки, профили.
- `scripts/Install-Windows.ps1`, `scripts/Verify-Windows.ps1` — PowerShell wrappers.
- `scripts/install-linux.sh`, `scripts/verify-linux.sh` — Bash wrappers.
- `tests/test_install.py` — offline unit tests без сети.
- `docs/OPTIONAL_TOOLS.md`, `docs/INTEGRATION_BOUNDARIES.md` — неавтоматизированные extras и архитектурная политика.

Upstream: [OSS CAD Suite](https://github.com/YosysHQ/oss-cad-suite-build), [slang-server](https://github.com/hudson-trading/slang-server), [ROHD Schematic](https://github.com/intel/rohd-schematic-viewer), [ROHD Wave](https://github.com/intel/rohd-wave-viewer), [WaveCrux](https://github.com/Ferrite-Engineering/wavecrux), [wellen](https://github.com/ekiwi/wellen), [PeakRDL](https://pypi.org/project/peakrdl/).
