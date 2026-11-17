# Декларативный UI Reactor и Windows App SDK

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.\n\n**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)\n\n## Назначение и семантика

Используется Microsoft.UI.Reactor 0.1.0-preview.16 и стандартный ReactorApp.Run<StudioRoot>. Реальный WinUI UI строится из Component.Render, VStack/HStack, TextBlock, Button и UseState. Приложение рассчитано на net11.0-windows10.0.22621.0; SDK RC2 временно совпадает с Golden окружением, обновление SDK/WinAppSDK/Reactor должно проходить отдельный gate. Reactor — preview без стабильного API contract.

## API и реализация

Планируемые панели: Project Explorer, HWIR Graph, RTL Schematic, Waveforms, Golden-vs-RTL, Verification, Diagnostics, IP Registry, Source Map, Settings. Navigation state и selected node записываются в сериализуемую presentation model; UI thread получает готовые snapshots. Тяжёлое чтение данных и генерация изображений выполняются вне UI thread; дерево графа не пересоздаётся из компилятора при каждом Render.

## Граница ответственности / Gate

Первая поставка — минимальное реально созданное WinUI окно с переключением вкладок и честными заглушками недоступных панелей. Визуальные компоненты должны получать typed props, а не создавать/изменять аппаратную модель.
