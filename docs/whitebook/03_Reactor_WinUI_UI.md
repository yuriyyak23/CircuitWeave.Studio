# Декларативный UI Reactor и Windows App SDK

Точка входа — `CircuitWeave.Studio.UIv2.Program` → `ReactorApp.Run<Application.StudioRoot>` → `WorkspaceRouter`. Desktop-проект использует Reactor `0.1.0-preview.18`, Windows App SDK `2.7.0`, target `net11.0-windows10.0.22621.0`, unpackaged `win-x64` и self-contained Windows App SDK. [Команды сборки и запуска](../../README.md#build-and-launch).

UIv2 отображает Overview и восемь предметных областей. Дополнительно доступны сравнение, диагностика и Tool Center. Модель представления поддерживает тему, плотность, уменьшение анимации и клавиатурные действия.

- **Sources.** Раздельный просмотр solution и symbol outline, поиск, регулируемая ширина панели, нативные вкладки документов, ограниченное окно строк, поиск текста и переход к строке. Состояние документов сохраняется при переключении стадии. Свойства и зависимости берутся из допущенных данных. [Реализация](../../src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs).
- **SystemVerilog.** Просмотр принятого HDL, фильтрация outline, переключение отображения длинных путей в комментариях и явная подготовка кандидата top для Stage 8. [Реализация](../../src/CircuitWeave.Studio.UIv2/Views/RtlWorkspacePage.cs).
- **Physical Design.** ASIC и FPGA имеют отдельные действия и результаты. Для выполняемых экспериментов окно показывает операцию, ID выбранного артефакта и top. Индикатор неопределённый, поскольку стадии инструментов не предоставляют достоверный процент. Отмена доступна при наличии callbacks для всех текущих операций, а окно закрывается при прекращении активного состояния. [Реализация](../../src/CircuitWeave.Studio.UIv2/Physical/PhysicalProgressDialog.cs).

Видимый путь в исходном коде и pure contract smoke подтверждают разные уровни готовности. Resize, DPI, клавиатуру, UIA/Narrator, High Contrast и жизненный цикл модальных окон проверяют в нативном запуске. [Область приёмки](18_Release_and_Test.md).
