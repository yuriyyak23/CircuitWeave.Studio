# Разделение работ UIv2, Core и HardwareBridge

Core владеет producer capabilities, расписанием, публикацией и policy. HardwareBridge владеет capture и retention authority. Studio владеет consumer readers, host lifecycle, UI и каталогом. Совместные точки проверки — версии контрактов, runtime pins, отказ при stale inputs и согласованный evidence.

[Действующие приоритеты](README.md) · [Критерии](08_EXECUTION_AND_ACCEPTANCE.md) · [Текущий handoff](STUDIO_CORE_HB_HANDOFF_20261218.md)
