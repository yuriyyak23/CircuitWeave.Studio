# Отдельная задача: proof/evidence изоляции pinned EDA

> Целевая квалификация disposable guest остаётся отдельной задачей. В текущем UIv2 существуют ограниченные явные WSL эксперименты Yosys и boardless nextpnr. Native Slang/Yosys source policy закрыта. Исторические прогоны ниже действуют только для своих pins, inputs и host. [Матрица providers](../../architecture/PROVIDERS.md#stage-8-wsl-experiments) · [Acceptance](../../current/BLOCKERS.md).

Это самостоятельный security/evidence трек, отделённый от повседневной интеграции
external tools. Не смешивай его с добавлением viewer, reader, registry или UI
возможностей. Ты — инженер безопасности Windows и EDA. Работай по [roadmap](README.md),
начиная с актуального кода и [checkpoint](../../implementation/ST_EXT_Current_Checkpoint_2026-11-14.md),
а не с исторических заявлений. Цель — воспроизводимые evidence и независимый
review границы выполнения многофайловых входов на фактических pinned
slang-server и Yosys, а не только демонстрация запуска.

1. Сначала проверь актуальные SDK/build, installation report и профиль; заново
   сверяй executable/runtime pins и фактические версии slang-server и Yosys.
   Download report не является установкой или разрешением запуска. Зафиксируй
   threat model и подготовь disposable boundary с отключённой сетью,
   без writable host shares и с ограниченным broker. Не считай WSL, MXC или
   существующие AppContainer/LPAC исследования production boundary. Не включай
   системные компоненты и не меняй окружение без необходимой авторизации.
2. На каждом фактическом pinned инструменте исследуй snapshot intake, тома и
   aliases/reparse/device/UNC/ADS, config/index/hooks/environment/search paths,
   сеть (включая ingress/egress/DNS и наследуемые каналы), дочерние процессы и
   ресурсы, гонки, отмену по фазам, сбои и cleanup/recovery по матрице roadmap.
   Для каждого
   негативного сценария используй релевантный положительный контроль и фактически
   закреплённые инструменты. Сохраняй точные pins и версии, команды, наблюдения,
   артефакты, ограничения и пропуски; не подменяй отказ отсутствием fixture.
   Для каждого matrix case создай отдельную запись: tool/action ID, точные
   executable/runtime SHA-256 и версии, boundary/config identity, fixture ID/hash,
   рабочий positive control, ожидаемый negative отказ, фактический канал
   наблюдения, фазу отмены/гонки/сбоя, наблюдавшиеся процессы, состояние ресурсов
   до/после, cleanup только принадлежащих запуску ресурсов, сохранность внешнего
   sentinel, команду и ограничения. Если контроль не сработал или отказ нельзя
   наблюдать, результат `INCONCLUSIVE / NOT RUN`, а не PASS. Закрытие требует
   независимого повторения применимых строк отдельно на slang-server и Yosys с
   теми же pinned bytes.
3. Поручи независимому reviewer воспроизвести существенные негативные сценарии,
   проверить threat model, изменение состояний и границы доверия. Исправь
   обнаруженные проблемы и повтори подходящие полные наборы.
4. До выполнения всех критериев оставь source execution **Blocked**. Не ослабляй
   registry, approval bridge, лимиты или WebView policy; проектные файлы не
   запускают программы и hooks. Существующие VCD/Yosys readers и fallback сохраняй.
5. Обнови roadmap и implementation notes только подтверждёнными результатами;
   отдельно отметь недоступные проверки и следующий конкретный шаг. Hash или
   запуск viewer не подтверждают эквивалентность C#, HWIR, RTL или formal proof.

Ограничения рабочей области: не изменяй `src/CircuitWeave.Studio.WinUI`, пока
она модернизируется, кроме крайней необходимости с документированной причиной;
UI/UX долги фиксируй в TODO для интеграции в новую версию. В HybridCPU Compilers
разрешены изменения только в `Compilers/HybridCPU_Compiler/HardwareBridge/`.
