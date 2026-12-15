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
| CW-AUD-52 | Заявленный 20-секундный Yosys timeout требует привязки к actual operation/configuration и локализации причины |
| S08 | Pinned OpenROAD closure и physical flow synthetic ALU8080 |
| S06–S07 | Simulation/waveform и независимая functional/temporal verification по точной design identity |

Предыдущие ошибки packaging, конкретные test counts и номера PR сохраняются как исторические сведения. Их текущая воспроизводимость этим документом не установлена.

[STATUS](STATUS.md) · [План](../roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md)
