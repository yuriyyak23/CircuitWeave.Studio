# CI, версии SDK и упаковка

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

Два CI контура: ubuntu-latest собирает Cross-platform Core и smoke tests DTO, DOT, VCD, import, project/path policy. windows-latest собирает WinUI 3 / Reactor с pinned .NET 11 SDK RC2; runtime UI screenshot и packaging validation — отдельный последующий stage. Окружение Studio не должно переписывать SDK pin Golden ISE. Windows App SDK версия следует проверенному Reactor preview dependency closure.

## Встраивание и реализация

Перед release: version lock всех NuGet/SDK и native providers, reproducibility manifest, code-signing policy, MSIX/unpackaged install smoke, WinUI runtime bootstrap, accessibility, high DPI, dark/light theme, offscreen rendering test, update rollback. CI PASS compile не равен GUI запуску или аппаратной верификации.

## Ограничения и приёмка

Режим demo в первом PR — допускается, если явно маркирован и протестирован как NOT VERIFIED.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)

Windows CI builds the Core solution with default AnyCPU, then restores/builds the WinUI project specifically with Platform=x64. Passing a platform property to the entire plain .slnx without a matching solution configuration is intentionally avoided.

WinUI runtime packaging baseline: explicit `Microsoft.WindowsAppSDK` version `2.2.0` with `WindowsAppSDKSelfContained=true` and `RuntimeIdentifier=win-x64`; avoids a framework-dependent `Microsoft.WindowsAppSDK.Runtime` missing-package error. This must be confirmed by Windows CI.
