# Secondary providers — не устанавливаются автоматически

> Записи ниже описывают локальную доступность и варианты установки. Для подключения в UIv2 сверяйтесь с [матрицей providers](../../docs/architecture/PROVIDERS.md).

**Почему:** не все компоненты доступны как проверяемые кроссплатформенные бинарники. Их API/Windows packaging, лицензирование и пригодность должны пройти самостоятельную PoC. Это не «отсутствующие зависимости» базовых пяти рабочих направлений.

| Инструмент | Использование | Рекомендуемый способ |
|---|---|---|
| [WaveCrux](https://wavecrux.app/download) | waveform UI + bus decode | Официальный **ручной** Windows installer/portable ZIP; проверять подпись/хеш полученного файла. Репозиторий GitHub не публикует exe assets в последнем release, поэтому installer не выдумывает URL |
| [ROHD Schematic Viewer](https://intel.github.io/rohd-schematic-viewer/) | interactive Yosys JSON | Hosted web/VS Code, либо Flutter build из pinned source при явном запросе |
| [ROHD Wave Viewer](https://intel.github.io/rohd-wave-viewer/) | VCD/FST/GHW UI | VS Code/hosted web/Flutter; не .NET WinUI component |
| [wellen](https://github.com/ekiwi/wellen) | native waveform reader | Rust source pinned; для WinUI требуется отдельный C ABI/FFI implementation, которого этот installer не создаёт |
| [Graphviz](https://graphviz.org/download/) | DOT layout | Linux: `sudo apt install graphviz`; Windows: `winget install Graphviz.Graphviz` (проверь актуальный ID); их версии и хэши не фиксированы данным пакетом |
| [netlistsvg](https://www.npmjs.com/package/netlistsvg) | Yosys JSON → SVG | Node: `npm install --prefix <user-owned-dir> netlistsvg@1.0.2`; transitive dependencies отдельно lock и аудит SVG безопасности |
| [ELK.js](https://github.com/kieler/elkjs) | graph layout | Add pinned npm in audited offline WebView2 asset build, не runtime CDN |
| [DigitalJS](https://github.com/tilk/digitaljs) | logic diagram simulation | Отдельный JS PoC, не authority CircuitWeave |
| [OpenROAD](https://github.com/The-OpenROAD-Project/OpenROAD), [OpenSTA](https://github.com/The-OpenROAD-Project/OpenSTA), [KLayout](https://www.klayout.org/) | ASIC/PPA/layout | Использовать официальные target flows/дистрибутивы, с exact PDK/constraints; отдельный provider rollout |
| [OpenLane](https://github.com/efabless/openlane2) | RTL→GDS | Контейнер/PDK в изолированной среде; не запускать автоматически из Studio |
| [SharpHDL](https://gitlab.com/SharpHDL/SharpHDL), [SME](https://github.com/kenkendk/sme), [Quokka](https://www.nuget.org/packages/Quokka.FPGA/) | альтернативные C# HW frontends | Внешний HDL candidate export + independent verification, не native HWIR ingestion |
| [GHDL/NVC/UVVM/OSVVM](https://github.com/ghdl/ghdl) | VHDL pipelines | GHDL включён в некоторые архитектуры OSS CAD; остальные по отдельному pin |
| [Kactus2](https://github.com/kactus2/kactus2dev), [RgGen](https://github.com/rggen/rggen), [OpenTitan](https://github.com/lowRISC/opentitan) | IP-XACT, CSR, primitives | Отдельные source/vendor providers с licence/SBOM gate |

**Лицензии:** предоставление ссылок или Git checkout не разрешает автоматическое перепаковывание/перераспространение с CircuitWeave-Studio. Сохранить LICENSE, NOTICE и SBOM до shipping.
