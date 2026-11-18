# Единая очередь открытых работ Studio — 18.11.2026

Рабочий срез Studio `495800d` с локальными изменениями UIv2. Задачи объединяют UIv2, producer и External Tools; детали и критерии находятся в связанных планах. Здесь перечислены подтверждённые кодом или незавершённой приёмкой направления, а не утверждение об их выполнении. Порядок внутри уровня зависит от доступности безопасного владельца и данных.

## P0 — работоспособность, доверие и навигация

1. **QA:** получить CI restore/build/smoke с доступными шагами и логами проверяемой ревизии; провести native focus, keyboard, UIA/Narrator, High Contrast, DPI 100/125/150/200%, окна 1366×768 и 1440×900 и проверку отсутствия неявных EDA child processes. Локальные Windows build и smoke прошли, но не заменяют CI или native acceptance. Указанный пользователем run `44325647503` и утверждение, что он последний, независимо не подтверждены: страница при проверке вернула 404. [QA](PLAN_UXV2-QA.md).
2. **Settings:** текущий код сохраняет черновик по Finish и возвращает сохранённую тему при уходе с вкладки. Согласовать требуемое поведение смены вкладок, расширить проверку сохранения после перезапуска на остальные настройки и сценарии, проверить native picker/ACL и локализовать тела S01–S08. Требование автосохранения при переключении пока не установлено; существующее поведение само по себе не признано дефектом. [Settings](PLAN_UXV2-SETTINGS-SETUP.md).
3. **Docs / Shell:** проверить переключение и закрытие вкладок, drag-and-drop, Ctrl+Tab, split и восстановление фокуса на native UI; проверить изоляцию точных artifact tabs при смене revision. `NewSnapshot` сбрасывает вкладки и увеличивает ревизию, поэтому нельзя считать автоматическое восстановление прежних artifact tabs действующим контрактом или переносить их без повторного admission. [Docs](PLAN_UXV2-DOCS.md).
4. **Base:** native resize Explorer/Inspector/Output, минимальные размеры, восстановление layout, доступность команд и инженерного содержимого на 1366×768 и 1440×900. [Base](PLAN_UXV2-BASE.md).
5. **Compare:** независимое открытие A/B и Unmapped inventory имеются; Added/Removed/Changed/Ambiguous и парная навигация требуют admitted typed cross-snapshot correspondence. Trace имеет отдельный ограниченный UI diff, который не доказывает семантическое сопоставление. [Compare](PLAN_UXV2-COMPARE.md).
6. **Trace:** exact F12 и отказ при неоднозначности существуют; source→RTL, перенос точной позиции в editor и навигация между публикациями требуют проверенных producer-owned relations и native acceptance. [Trace](PLAN_UXV2-TRACE.md).
7. **CPU retire:** таблица, упорядочивание и trace-local sequence доступны; Golden↔RTL alignment, first mismatch, привязка к VCD clock/timebase и typed SMT/lane probes заблокированы до producer scope и схемы. 4×8 не выводится из context ID. [CPU Retire](PLAN_UXV2-CPU-RETIRE.md).
8. **Producer compatibility и runtime:** расширить проверку producer publications текущим Studio loader, absent/stale/malformed и сохранения принятой сессии при отказе. Сверить profile/runtime по фактическим файлам, версии, DLL, clean/missing/stale pins и отказ доступа; декларация установки или скачивания не разрешает запуск. [Очередь инструментов](../../../../../docs/roadmap/External_Tools_Integration_Queue.md).

## P1 — инженерные области и tool workflows

9. **Welcome:** native first-run с реальной admitted HybridCPU publication; опциональное обнаружение устаревания и явная повторная загрузка без автоматического запуска producer. [Welcome](PLAN_UXV2-WELCOME.md).
10. **Sources:** nested types, точная source reachability и producer Roslyn identities для межстадийной навигации. Открыты простой C# Solution Explorer для добавленных решений и проектов и версионированный JSON конфигурации всех модулей и частей проекта. [S01](PLAN_S01-SOURCES.md).
11. **Bindings:** типизированные зависимости SystemRDL/PeakRDL/FuseSoC, exact producer resolver decisions и qualification evidence. [S02](PLAN_S02-BINDINGS.md).
12. **HWIR:** native измерения около 10k узлов, zoom/pan/focus/cancellation и semantic cross-probe только по проверенным producer identities. [S03](PLAN_S03-HWIR.md).
13. **Optimization:** атомарный producer journal с точными артефактами и его отдельный Integration admission с отрицательными fixtures; затем timeline выполненных шагов, длительности и before/after. Отдельный MLIR preview и planner waves не создают историю исполнения. [S04](PLAN_S04-OPTIMIZATION.md).
14. **RTL:** native large-file editor/highlighting; навигация по диагностике и source/HWIR требует producer artifact SHA, spans и однозначных relations. [S05](PLAN_S05-RTL.md).
15. **Simulation:** native performance/cancellation для больших VCD, навигации и файлового экспорта; ограниченные CSV/SVG в локальном рабочем дереве доступны через clipboard и Save Picker, но native acceptance NotRun. GTKWave handoff требует существующий approved host, one-use consent, pinned runtime и lifecycle; FST/Surfer gated. [S06](PLAN_S06-SIMULATION.md).
16. **Verification:** independently admitted witness, assumptions, exact formal scope и точная навигация first mismatch; Evidence Matrix и доступные diagnostics не доказывают equivalence. [S07](PLAN_S07-VERIFICATION.md).
17. **Tools:** passive profile и страницы runtime pins существуют; проверить native чтение и сохранение профиля, runtime closure, approval bridge, consent, cancellation и допустимые viewer workflows. Graphviz bounded render и GTKWave lifecycle требуют проверенной установки и разрешения. Yosys/Slang source execution остаётся Blocked отдельными isolation gates; не создавать второй registry. [Tools](PLAN_UXV2-TOOLS.md).
18. **Analytics:** native измерения и типизированные временные, cross-snapshot и scoped diagnostic/source/physical данные при наличии доверенных контрактов. Счётчики HWIR node kinds и ширин VCD — UI-derived, не physical metrics. [Analytics](PLAN_UXV2-ANALYTICS.md).
19. **Producer bundles / большие публикации:** измерить admission, staging, re-hash и память на представительных данных; продолжать formal reports, IP/CSR и bounded schematic по очереди инструментов.

## P2 — расширение и выпуск

20. **Physical:** typed timing paths и producer scope до гистограмм и signoff. [S08](PLAN_S08-PHYSICAL.md).
21. **Import / Review:** native picker, ACL/reparse, конкурентные коллизии, orphan handling и приватный экспорт. [Import](PLAN_UXV2-IMPORT.md), [Review](PLAN_UXV2-REVIEW.md).
22. **Packaging/release:** CI проверяемой ревизии, provenance/signature, runtime closure, SBOM/licences, clean install и ARM64. [Release](../../../../../docs/implementation/EXT15_Release.md).

Контракты, receipts, hashes, локальный smoke и screenshots сами по себе не доказывают equivalence или release qualification. Независимая isolation evidence matrix выполняется по своему отдельному плану.

## Локальная сверка 18.11.2026

Windows x64, SDK 11.0.100: UIv2 Debug build прошёл с 77 предупреждениями; UIv2 smoke — 829 проверок. Native acceptance остаётся NotRun. Профиль GTKWave объявляет версию 4.0.0-prealpha; версия запуском не проверялась. EXE primary и final совпали с pin, все 330 объявленных runtime файлов каждой копии совпали с SHA профиля; это не проверка aggregate identity, loader closure или разрешения. Профиль ссылается на primary, отдельная final сравнивалась независимо с теми же pins. Graphviz отсутствует в профиле, `dot.exe` не найден в двух копиях. Installation report описывает извлечение OSS CAD Suite, а не отдельную установку этих инструментов. Проверки отказа ACL, фактической версии и запусков NotRun.

18.11.2026: в native UI выбран локальный профиль, Finish сохранил ProfilePath в UI preferences; после перезапуска Tool Center показал тот же профиль и 10 pins. Через loader и в UI открыта producer publication stage-aware fault winner v4; EXT08 probe прошёл с 8 отрицательными сценариями и optional fallback. Это ограниченный StructuralOnly snapshot, formal NotRun. Пассивный inspector отдельно подтвердил SHA и x64 PE 10 EXE; фактические версии, runtime closure и approval не проверены. Остальная native и CI приёмка не выполнена.
