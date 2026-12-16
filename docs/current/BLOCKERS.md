# Открытые границы Studio
Обновлено 16.12.2026. Общие ID и приоритеты ведутся в [TODO Core / HardwareBridge / Studio](../../../CircuitWeave-main/docs/TODO.md).

| ID | Граница принятия |
|---|---|
| CW-AUD-51 | v3 request/result readers существуют. Требуется штатный Host route и согласование полного descriptor |
| CW-AUD-40/41/42 | Полные RAM/scheduled request/result/admission routes, retained schedule byte pins |
| F06 | Versioned publication receipt с точными manifest/request/toolchain/policy/artifact pins |
| RF6-F03 | Получение и проверка isolation receipt. CWHLS2010 сохраняется при отсутствии |
| F11 | Catalog acceptance direct packed/RAM с опубликованными root IDs и artifact pins |
| F12 | Operation ownership, cancellation, cleanup, декомпозиция StudioRoot |
| CW-AUD-32/33 | Свежая единая stateful цепочка до принятой UIv2 публикации |
| CW-AUD-52 | Source path локализован: UIv2 `StudioRoot.RunPhysicalYosysAsync` вызывает production `YosysWslStructuralRun`; его `DefaultWallBudget` равен 20 s. В `external-tools.local.json` также есть `executionLimits.yosys=20000`, но это отдельный generic provider ceiling, не параметр WSL runner. S08 описывает historical 400,000-stage XOR run, но указанный exact JSON receipt отсутствует в текущем дереве. Текущий Yosys WSL runtime audit: config map 26/300 exact, lock 27/304 exact, sandbox `bwrap` missing; свежий actual run не подтверждён и не запускается до восстановления approved pins. Требуется receipt с operation/input SHA, revision, effective runtime config/pins и exit/result. См. [CW-AUD-52 recheck](CW-AUD-52-YOSYS-TIMEOUT-RECHECK-2026-12-16.md). |
| S08 | Pinned OpenROAD closure и physical flow synthetic ALU8080 |
| S06–S07 | Simulation/waveform и независимая functional/temporal verification по точной design identity |

Предыдущие ошибки packaging, конкретные test counts и номера PR сохраняются как исторические сведения. Их текущая воспроизводимость этим документом не установлена.

[STATUS](STATUS.md) · [План](../roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md)
