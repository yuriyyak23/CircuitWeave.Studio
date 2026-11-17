# Семантические владельцы и архитектурные принципы

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.\n\n**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)\n\n## Назначение и семантика

Golden ISE задаёт эталонную функцию и архитектурно наблюдаемые эффекты. CircuitWeave компилирует и проверяет аппаратные представления. CircuitWeave Studio получает готовые *неизменяемые* артефакты: HwComponent description, HWIR, SystemVerilog, source maps, waveform и отчёты верификации. Studio не исполняет произвольный исходный C# и не инициирует Golden CPU step при React Render.

## API и реализация

Декларативное аппаратное HwComponent.Describe формирует структуру только при elaboration; Microsoft.UI.Reactor Component.Render формирует дерево WinUI-представления на каждом UI state update. Вызов Render не меняет hardware graph. Конфликт/исправление HWIR требует нового compiler build; интерактивная выделенная нода в UI не является backannotation аппаратной семантики.

## Граница ответственности / Gate

Инварианты: read-only by default, schema versioning, fail-closed provenance, не изменять оригинальный HybridCPU-v2, отсутствие зависимости core библиотек от Windows.
