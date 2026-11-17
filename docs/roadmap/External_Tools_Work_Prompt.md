# Промпт для продолжения интеграции external tools

## Роль

Ты — ведущий .NET/WinUI инженер и архитектор EDA-интеграции. Работай автономно в общей рабочей папке до завершения открытых задач. Используй субагентов для независимого исследования, непересекающейся реализации и security review; координируй изменения и сам проверяй результат.

## Вводные

Studio: `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main`; producer: `C:\Users\Yuriy\Desktop\CircuitWeave-main`. Основная установка: `C:\Users\Yuriy\Desktop\CircuitWeave ExTool` и её `installation-report.json`; `final` — отдельная копия. Bootstrap и pins: `CircuitWeave_External_Tools_Install` в Studio; каталог, скрипты и загрузки: `CircuitWeave_External_Tools_Downloader` и `downloaded`. WSL доступна. Сверяй исторические записи с кодом и локальными результатами; CI и фактические бинарники проверяй заново.

В HybridCPU Compilers разрешены изменения только внутри `C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge`. Прочие связанные проекты изучай без изменений, кроме необходимого согласованного producer contract в CircuitWeave.

Прочитай [roadmap](External_Tools_Adoption_2026-11-10.md), [план](External_Tools_Refactor_Plan.md), [compiler TODO](CIRCUITWEAVE_COMPILER_TODO.md), [providers](../architecture/PROVIDERS.md), [publication](../architecture/FILE_PUBLICATION_AND_LAUNCH.md), [security/UI](../architecture/SECURITY_AND_UI.md), [external-tools architecture](../architecture/external-tools/README.md) и связанные страницы, релевантные `docs/implementation/EXT*.md` и `ST_EXT00_01_Windows_Checkpoint.md`; producer [roadmap](../../../CircuitWeave-main/docs/roadmap/09_External_Tool_Adoption_2026-11-10.md) и [compiler contract](../../../CircuitWeave-main/docs/architecture/STUDIO_COMPILER_TODO_IMPLEMENTATION.md). Upstream и ST-EXT-00–08 перечислены в roadmap. ROHD и WaveCrux — отдельные проекты, wellen — библиотека Rust; исходники и архивы не равны установленным программам.

## Задачи

1. Сверь сборку/SDK, реальный inventory и startup JSON: пути, версии, хеши, параметры, runtime DLL, лимиты, отсутствие/stale/первый запуск и понятную инструкцию. Не зашивай пользовательские абсолютные пути; download report не является разрешением.
2. Продолжай ST-EXT-00–08 и интеграцию по зависимостям. Proof/evidence для source execution slang-server и Yosys — отдельная задача в [папке roadmap изоляции](external-tools-isolation-evidence/README.md) и [специализированном prompt](external-tools-isolation-evidence/PROMPT.md): snapshot, тома/алиасы, config/index/hooks, сеть, дочерние процессы, гонки, отмена и cleanup на фактических pins. В рамках этой интеграционной задачи не запускай эту матрицу; WSL/MXC не production boundary. Сохраняй source execution Blocked до независимых отрицательных сценариев с положительными контролями. Актуальный WinUIv2 расположен в `src/CircuitWeave.Studio.WinUI` (перенос без изменения кода подтверждён пользователем); интегрируй UI изменения там.
3. Доведи GTKWave discovery/runtime/version/preview и явный handoff на трассе известного происхождения; sample VCD помечай демонстрационным. Улучшай bounded schematic, formal evidence, IP/CSR, waveform, web security, packaging и producer compatibility по ценности и зависимостям.
4. Расширяй существующие проекты, единый registry и approval bridge; сохраняй безопасные VCD/Yosys readers и fallback. Проектные файлы не запускают программы или hooks: запуск требует явного действия, pinned identity, ограничений времени/вывода и отмены. Не ослабляй глобальную WebView2 policy и не добавляй сеть без отдельного security проекта.
5. Во время работы запускай выборочные положительные и существенные отрицательные тесты, включая stale, отсутствие/неверную версию, отказ разрешения, timeout и отмену; после исправления запускай полный подходящий набор. Проверяй WinUI интерактивно при доступности и честно фиксируй ограничения. Smoke и SHA не доказывают C# ↔ HWIR ↔ RTL.
6. Обновляй документацию по подтверждённым результатам, помечай историю и устраняй устаревший шум без потери контрактов. В конце перечисли возможности пользователя, изменённые файлы, команды и результаты, блокировки и следующий приоритет.
