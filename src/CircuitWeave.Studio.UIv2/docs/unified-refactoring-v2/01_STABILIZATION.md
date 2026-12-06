# 01 — Стабилизация CI и завершение архитектурного аудита (R0)

## V2-CI-01 — восстановление целостности HybridCPU sample (AUD-01, P0, Studio/sample owner)

1. Извлечь raw Git blobs, manifest expected SHA/length, .gitattributes и checkout byte counts на Windows/Linux. Проверить историю публикации и origin/receipt (включая retained копии только как кандидаты). Сравнить SHA-256 исходных и реконструированных CRLF bytes с уже существующим manifest; совпадение длины недостаточно.
2. Если найдены точные trusted bytes, восстановить **те же** bytes и исключить непреднамеренную нормализацию для конкретных immutable payload paths через обоснованную политику checkout. Не изменять Golden, signed/retained публикацию или её digest. Если origin не подтверждён — Blocked; отдельная штатная republish новой candidate identity от владельца, с полным receipt и независимыми проверками применимой области, не изменение старого манифеста. Не копировать TempEnv вслепую.
3. Positive: clean checkout обоих OS, все roles/hash/length, ordinary loader, source display и repository sample consumer pass. Negative: one-byte mutation, same-size mutation, wrong length, normalization, missing/wrong role/mixed publication refused. Ни одна integrity check не ослаблена.
4. Evidence: commit/blob SHA, byte counts/digests, original manifest/receipt, commands/logs, CI exact HEAD. Rollback single repair commit, сохранение old publication. Owner decision required if new sample publication.

## V2-CI-02 — release packaging (AUD-02, P0, release owner)

[EXT15 implementation](../../../../docs/implementation/EXT15_Release.md), [project](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj), [CI error](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47587713099/job/145886566905). Исследовать git history, удаление/перемещение, package entrypoints и release docs. Восстановить reviewed actual implementation или согласовать ссылку на существующий эквивалент; проверить packaging contract, layout, hash/index, path traversal/symlink, tamper, unexpected entry, rollback и отсутствие обхода integrity. Не создавать пустой ReleasePackage.cs или исключать EXT15. Если source не recoverable — реализовать полное поведение по исходному EXT15 контракту отдельным PR с review release owner. Positive: build and actual package/selftest; negative: corrupt/missing inputs and hostile paths rejected; preserve existing negative cases. Separate installed release/clean host QA remains V2-NATIVE-01/V2-QUAL-01 where applicable.

## V2-CI-03 — полная регрессия и gates

Depends CI-01/02 for final PASS; independent test execution may run earlier. Сохранить все существующие mandatory checks и isolated tests. Запускать независимые suites отдельно для диагностического охвата, если одни блокируют другие; если меняется workflow, показать что итоговый required gate fails при любой обязательной ошибке, не использовать continue-on-error для искусственного PASS. Сверять actual HEAD and SDK pins.

Точные команды текущих workflow (Windows .NET 11, WinAppSDK, x64, clean checkout):
```powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --accepted-workspace-state
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --workspace-load-coordinator
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --physical-operation-state
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --tool-operation-state
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --owned-operation-state
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --run-policy-compatibility
dotnet run --project tests/CircuitWeave.Studio.WaveformViewers.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.SourceExport.Tests -c Release
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.WorkspaceSecurity.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT11.Performance -c Release -- --test
dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release -- selftest
```
Каждая команда exit 0 и positive/negative assertions, оба existing workflows success на exact SHA; no skipped mandatory steps. При ошибке фиксировать конкретный gate/owner, не выдавать зелёную сборку за полный CI. Stable Studio regressions per original acceptance, not removed.

## V2-AUD-01 — полный инвентарь (AUD-03)

Сверить v1 [00](../unified-refactoring/00_ARCHITECTURE.md): code tree, project references, resolved SDK/WinAppSDK/Reactor, dependency ownership, load paths, all commands/pickers/view actions, stage catalog/router, documents, state, ToolProviders/integration, caches and disposal. Для каждого action: initiating command → exact identity/approval → coordinator → existing gateway/provider → delivery/failure/cleanup → test; отметить stale/cancel, read-only vs execution, missing coverage. Снять baseline static and actual CI; local dirty/host unavailable as NotRun. Разделить Studio defects, cross-repo dependencies, historical evidence and Q-only gates. Не переписывать StudioRoot ради LOC; удалять только доказанно мёртвые пути с regressions. Acceptance: reviewed inventory with file/line/commit links, complete actions matrix incl. zero launches for open/recent/sample/stage, risk owner and closure ID; update original checklist by actual observations, live traceability [09](09_TRACEABILITY.md). V2-ACCEPT-01 owns continuing receipts, not duplicated backlog.

## Уточнение после внешнего аудита и #126/#127 (2026-12-06)

[Проверенные доказательства и A-04–09](10_EXTERNAL_AUDIT_REVIEW.md#2-updated-ci-facts-do-not-transfer-pass-across-revisions). CI-01 byte recovery merged, Windows pure smoke Passed; clean Linux checkout, wrong-role/mixed sample and full regression still open. CI-02 implementation merged and #127 EXT15 selftest Passed, but real UIv2 candidate pack refuses its managed entry assembly. Restore actual packaging: inspect retained/reproduced PE/CLR metadata, allow only exact approved managed entry assembly when justified (no extension-only exception), negative native executable renamed .dll, unexpected managed executable, wrong identity, malformed PE/CLR and forged manifest. Real candidate package/verify + security selftest mandatory. CI-03 diagnose Studio integration `capture report stays unqualified` on current master and prior reload `valid snapshot replaces prior one after rejections`; preserve classification/negative cases, record exact fixture identities and actual errors. Run all mandatory suites independently for diagnosis without green aggregate on failure. External Core/HB CI defects A-03/06/07/08/09 tracked as dependencies in §1 of audit review; not blanket blockers of independent generic Studio tasks.

Final recheck: [current master external contract job](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47591690061/job/145899312552) completed successfully incl EXT15 selftest; candidate package failure remains. No aggregate PASS.

Managed entry follow-up: exact UIv2 entry assembly now mandatory with bounded PE/CLR metadata and method entry identity checks, native apphost and other executable refusals retained, compiled fixture and forged archive/installed mutations added. See [receipt](09_TRACEABILITY.md#v2-ci-02-managed-entry-correction-receipt-2026-12-06). Require actual publish/pack/verify and selftest on exact changed head; no inferred PASS from this implementation.
