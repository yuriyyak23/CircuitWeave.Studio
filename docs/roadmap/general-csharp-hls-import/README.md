# Общий импорт C# HLS в CircuitWeave Studio

Studio позволяет выбрать C# solution или project, конфигурацию и профиль HLS, запустить общий producer и открыть одну публикацию с captured sources, диагностикой, canonical HWIR и candidate RTL. Неподдержанные корни должны оставаться видимыми с точной диагностикой. Golden C# служит входом компиляции; аппаратное намерение задаётся отдельно через companions и профиль.

## Владение

| Репозиторий | Ответственность |
|---|---|
| `C:\Users\Yuriy\Desktop\CircuitWeave-main` | Capture и compiler snapshot, общий CLI producer, bounded Roslyn frontend, HWIR/RTL candidate, manifest и receipt. |
| `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main` | Wizard, запуск host, чтение контракта, открытие атомарной публикации штатным loader. |
| `C:\Users\Yuriy\Desktop\HybridCPU Compilers` | Capture/inventory adapter, если существующий контракт совместим. Изменять при конкретном разрыве общего интерфейса. |

## Текущее состояние

- Core producer поддерживает ограниченный набор C# конструкций. Точная матрица принятия и отказов принадлежит [контракту Core](../../../../CircuitWeave-main/docs/csharp-hls-producer.md) и [отчёту о пробелах](../../../../CircuitWeave-main/docs/implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md). Не считать отдельные тестовые fixtures доказательством общего покрытия C#.
- Analyzer-bearing compilation node допускается к запросу при наличии captured generated-source bytes либо подписанного zero-output observation. Иначе Core отказывает с `CWHLS1017`. Наблюдение с нулём выходов сохраняет `StructuralOnly / NotEstablished`.
- Studio non-WinUI readers поддерживают publication evidence v3 и atomic receipt v4. Receipt и manifest связывают request, producer identity и опубликованные artifact pins. RTL mapping остаётся `Unmapped`, пока независимый versioned contract не подтвердит source → HWIR → RTL. RTL имеет статус `CandidateOnly`; самостоятельная RTL-проверка и target qualification оцениваются отдельно.
- Non-WinUI consumer перепроверяет `Partial` Source→HWIR по canonical HWIR bytes и captured source inventory/text, включая полный поддержанный простой parameter signature и containment span в declaration. Zero-argument и two-argument positive reader fixtures passed; second-parameter mismatch, duplicate JSON properties, coordinated unknown-member rebinding, tampered spans и endpoint inventory свыше 100,000 отвергаются. 100,000 — консервативная граница Studio reader. Обычный loader smoke прошёл на сохранённой GetHigh(ushort) v13 publication; отсутствие, unsupported signature или неоднозначность требует `Unmapped`.
- Актуальный v13 runtime (`TempEnv/CSharpHlsGeneratorRoute-m6map-v13-2026-12-02`) содержит Core/capture/Studio runtime, route profile v3 и host profile v4. Non-WinUI runtime, route-profile, outer host-profile и обычный loader gates прошли; host gate использовал request SHA `33813e77049bbb754aae38b5ced9ef15cbb0cde8bb2afab406cba8b36c242af9`, проверил Core image lock, WSL runtime и 118-file firtool closure, и отказал mutation controls ([v2 recheck](../../artifacts/csharp-hls-m6map-2026-12-02/nonwinui-runtime-profile-recheck-v2.json)). Active sample profiles всё ещё указывают на прежний локальный маршрут v9; они не переключены. Runtime provenance/redistribution, signing custody и reproducible distribution остаются `NotEstablished`; WSL/cgroup provisioning и ephemeral attestation — отдельные host prerequisites.
- Последний live HardwareBridge capture отказал с `CWHLS3001` до оценки проекта: текущий `Directory.Build.props` не совпадает с разрешённым Core pin. Владелец HardwareBridge должен согласовать controlled capture lane либо versioned import/build-effects contract. Затем Core связывает точные input bytes/effects и повторяет capture.

## План работ

Фазовые документы описывают acceptance criteria и остаются планом. Предложенный roadmap M0–M14 помогает упорядочить задачи, но сам по себе не утверждает архитектурные изменения.

| Фаза | Результат |
|---|---|
| [01. Профиль и companions](01-profile-and-companions.md) | Явное аппаратное намерение и проверяемые параметры. |
| [02. Снимок проекта](02-project-capture.md) | Точные compiler inputs, project graph, references и generator lineage. |
| [03. Frontend](03-frontend.md) | Поиск корней, bounded lowering и точные отказы для неподдержанных конструкций. |
| [04. Публикация](04-publication.md) | Одна атомарная публикация sources, inventory, HWIR, RTL candidate, manifest и receipt. |
| [05. Wizard и host](05-host-wizard.md) | Явный запуск producer и открытие результата штатным loader. |
| [06. Acceptance](06-acceptance.md) | Инкрементальные проверки и критерии завершения. |
| [07. HardwareBridge](07-hardwarebridge.md) | Совместимый capture boundary без подмены входов или скрытых build effects. |

## Критерии публикации

Публикация считается пригодной к передаче только если единый manifest и bounded receipt связывают request SHA, producer identity, captured sources и inventory, canonical HWIR digest, реально созданный RTL candidate и все artifact digests. Canonical HWIR digest нельзя подменять SHA preview. Отсутствующие или неоднозначные lineage links остаются `Unmapped`. Успех producer не означает независимую проверку RTL или пригодность target.

Для M2–M4 и M10–M14 сначала проверять действующие ADR. Предлагать новый IR, timing, memory, scheduling, cache или архитектурную миграцию через ADR с invariants, совместимостью, отказами и критериями проверки.

`CircuitWeave.Studio.WinUI` исключён из inspection, changes, build, tests и launch. Использовать non-WinUI ToolProviders, Integration readers и Smoke gates.
