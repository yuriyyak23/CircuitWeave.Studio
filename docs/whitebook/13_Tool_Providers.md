# Внешние визуализаторы и Provider SPI

Текущие операции и их точные условия описаны в [матрице providers](../architecture/PROVIDERS.md). Поддерживаются встроенный layout, явный pinned Graphviz, Verible lint/format preview, Icarus compile-only и отдельная передача VCD в GTKWave. Slang и native Yosys закрыты для source actions. UIv2 Stage 8 имеет отдельные WSL эксперименты Yosys и boardless nextpnr. Их результаты остаются unqualified. Состав установленных инструментов сам по себе не предоставляет действие или независимую проверку.
