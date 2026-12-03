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
- Studio non-WinUI readers поддерживают publication evidence v3 и atomic receipt v5. Receipt и manifest связывают request, producer identity и опубликованные artifact pins. RTL mapping остаётся `Unmapped`, пока независимый versioned contract не подтвердит source → HWIR → RTL. RTL имеет статус `CandidateOnly`; самостоятельная RTL-проверка и target qualification оцениваются отдельно.
- Для текущего GetLow(UInt16) candidate Core отдельно проверил functional RTL equivalence против точных captured `Utils.cs` bytes: Icarus 12.0 прошёл 65,536/65,536 значений, width mutant обнаружен на `0x0080` ([receipt](../../../../CircuitWeave-main/artifacts/csharp-hls/route-candidate-live-replay-20261203/independent-rtl-verification-receipt.v1.json), SHA-256 `adfba40d8836b2a249eee883e4fd0947536b27ed8773fd03345043b226037d4d`). Это отдельное functional evidence для pinned RTL. Producer-time atomic `verificationStatus=NotRun`; Source→RTL остаётся `Unmapped`, target qualification/signoff — `NotEstablished`.
- Non-WinUI consumer перепроверяет `Partial` Source→HWIR по canonical HWIR bytes и captured source inventory/text, включая полный поддержанный простой parameter signature и containment span в declaration. Zero-argument и two-argument positive reader fixtures passed; second-parameter mismatch, duplicate JSON properties, coordinated unknown-member rebinding, tampered spans и endpoint inventory свыше 100,000 отвергаются. 100,000 — консервативная граница Studio reader. Обычный loader smoke прошёл на сохранённой GetHigh(ushort) v13 publication; отсутствие, unsupported signature или неоднозначность требует `Unmapped`.
- Последний установочный кандидат — side-by-side `TempEnv/CSharpHlsGeneratorRoute-attach-lineage-hardening-current-2026-12-03`, Core image `f5f424f4fb60ccdce5be570444bc6bbe24ea6b2dedf44e4073b65c8a1087983e`, route lock `a394e5e9090d049bcc4c4e2764b79783032e0fef40dcbb80accbc645077f279d` (7,405 files / 997,917,293 bytes). Его route-profile (`c5a96d591721f3f1416852d9244a9d5697aedb2275fd8228f684e61edb46de30`) и host-pins (`6441868079486e614b4c17c10df4c523628c23e9beeb82331b38b8abe06bf36b`) лежат в `artifacts/csharp-hls-route-attach-lineage-hardening-current-20261203`; non-WinUI runtime/profile/host-profile gates прошли. Кандидат не активирован: выбранный attach-hardened профиль пока остаётся на Core image `3aab218fc97cb709f3a02602fd398c2ee1f571376acbcb75a2f44fc2e9d46bf`. Package CLI attachment вернул `CWHLS0000`; Studio loader/response negative controls прошли с Windows Core response. Full route→producer replay с новым кандидатом прошёл на сохранённом точном capture; свежий HardwareBridge capture остаётся `NotRun`. Полные receipt pins зафиксированы в текущем Studio status и Core handoff. Провайдер кандидата не активирован. M0 всё ещё блокирован `CWHLS3001` до versioned HardwareBridge import/SDK-closure/effects contract approval. Runtime provenance/redistribution, signing custody, WSL/cgroup provisioning and ephemeral attestation остаются отдельными boundary/prerequisites.
- **Retained exact-input replay refresh:** Smoke Release build and complete non-WinUI suite passed (312 assertions; two symlink-negative checks skipped for host privilege). A fresh full route replay was opened by the ordinary Studio loader and retained exact attached capture/final request bytes plus `generator-route-input-evidence.v1.json` in `CircuitWeave-main/artifacts/csharp-hls/route-attach-lineage-replay-20261203/`. Captured raw SHA `fb8da335…7bd171d`, attached capture `2b5ff541…fd2d43ca`, final request `563a1fdf…f9762cbc`, route receipt `13605e92…e9892d2b`, manifest `0ed5a60c…3b6521b1`; all retained lengths/SHA and receipt cross-bindings passed. Raw analyzer capture without observation refused `CWHLS1017` / exit 2. Route observation remains `StructuralOnly / NotEstablished`; candidate remains inactive, RTL `CandidateOnly`, source→RTL `Unmapped`, producer-time verification `NotRun`, target qualification `NotEstablished`. This is a new request/publication; earlier independent RTL proof does not transfer. No new HardwareBridge capture; M0 remains blocked.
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
