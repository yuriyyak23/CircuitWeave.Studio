# CI, упаковка и воспроизводимость результатов

Точный SDK pin хранится в [global.json](../../global.json). [UIv2 Windows](../../.github/workflows/ui-v2-windows.yml) строит Windows Release x64 и запускает smoke по source export, workspace и consumer. [External Tools](../../.github/workflows/external-tools-gates.yml) строит тот же UIv2 и выполняет no-EDA contract gates, включая fake-runner и bounded regression. Каждая цифра test count относится к конкретному прогону и revision.

Для среза Studio `150dc2bb6bb83fb06805f20acbbf91db1b264ba0` оба Windows workflow завершились с `failure`, в данных API по jobs отсутствуют шаги. Из этих записей причина отказа и результат compilation остаются неизвестными. [No-EDA](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/46266055694) · [UIv2 Windows](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/46266055726).

| Gate | Доказательство |
|---|---|
| Portable и Windows build / contract smoke | Revision, SDK, команда, scope, результат и опубликованные шаги workflow или локальный протокол. |
| Live host / loader | Точный request/runtime/host seed, receipts, SHA публикации и loader snapshot, позитивные и отказные прогоны. |
| Native UI | Запуск Windows x64, сценарий кликов/approval, DPI/High Contrast/UIA, cancellation/reload и итоговая сессия. |
| Release | Чистый образ, installer/ZIP, подпись, лицензии и SBOM, install/update/uninstall. Core runtime и WSL profile требуют собственной воспроизводимой процедуры. |
| Verification и physical qualification | Отдельный oracle, flow/PDK/constraints, evidence владельца и проверенные привязки к публикации. |

Большие logs/proof/evidence и полные runtime bundles часто остаются вне Git. Датированный отчёт с digest может фиксировать наблюдение и его область, при наличии доступа replay должен проверять точные bytes. Доступность исходного файла и утверждение о результате фиксируются отдельно. При отсутствии доступного пакета статус повторной проверки остаётся явно ограниченным.

[ZIP и уровень приёмки EXT15](../implementation/EXT15_Release.md) · [История проверок Studio](../current/STATUS.md#verification).
