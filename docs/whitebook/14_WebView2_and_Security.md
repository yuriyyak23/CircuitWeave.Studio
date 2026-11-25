# WebView2, SVG/HTML и границы доверия

> Ниже сохранён проект WebView2. Актуальный UIv2 использует нативное представление. Включение адаптера требует [отдельных ограничений](../architecture/SECURITY_AND_UI.md#required-before-webview2-enablement).

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

WebView2 необходим для HTML/SVG viewers и потенциального DigitalJS. В production использовать строго известный virtual-host mapping для bundled static assets, запрет произвольной навигации на интернет-адреса, content security policy, ограниченное postMessage JSON API с проверкой origin/type/size. Нельзя внедрять сырой SVG как неэкранированный HTML из внешнего netlist.

## Встраивание и реализация

WinUI-приложение — не sandbox: результат CIRCT, сторонний SVG и project files трактуются как недоверенные. SVG-парсер и WebView2 требуют hardening против script, external resource references, oversized files, XSS, zip bombs, symlink traversals, DOS, path hijack. Файлы открывать только из approved isolated workspace; время и память ограничить.

## Ограничения и приёмка

Первый skeleton WebView2-контрол не запускает, потому что безопасности и адаптера ещё нет; в Roadmap заданы отдельные security acceptance tests.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)
