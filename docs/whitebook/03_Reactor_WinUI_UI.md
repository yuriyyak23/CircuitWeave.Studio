# Декларативный UI Reactor и Windows App SDK

Действующая точка входа — `CircuitWeave.Studio.UIv2.Program` → `ReactorApp.Run<Application.StudioRoot>` → `WorkspaceRouter`. Desktop-проект использует Reactor `0.1.0-preview.18`, Windows App SDK `2.7.0`, target `net11.0-windows10.0.22621.0`, unpackaged `win-x64` и self-contained Windows App SDK. [Команды сборки и запуска](../../README.md#build-and-launch).

UIv2 отображает Overview и восемь предметных областей. Дополнительно доступны сравнение, диагностика и Tool Center. Состояние представления поддерживает тему, плотность, уменьшение анимации и клавиатурные действия. Для нативной приёмки нужны проверки resize, DPI, UIA/Narrator и High Contrast. [Границы функций и приёмки](../current/STATUS.md).
