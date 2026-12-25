# Указания для агентов Studio

Не создавай и не храни артефакты, временные окружения, результаты сборок, evidence или скопированные проекты непосредственно в корне `C:\Users\Yuriy\Desktop`. Используй `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv`, а для материалов Actual8080 — `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080`. Существующие репозитории на Desktop остаются на своих местах.

`CircuitWeave.Studio.WinUI` полностью исключён из чтения, правок, сборки, тестирования и запуска без явного изменения указания Юрием.

## RepairPlan handoff · Studio

Для работ по [промпту Studio](/C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/roadmap/Prompts/RepairPlan-Studio.md) это направление владеет UIv2, Integration, ToolProviders и необходимыми публичными компонентами Studio. Записывай передачи в [журнал Studio](/C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/roadmap/RepairPlan/handoff-studio.md). Читай [журнал Core/HB](/C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/roadmap/RepairPlan/handoff-core-hb.md) для согласования контрактов. Записи в Core ограничены своим журналом, согласованным разделом RepairPlan и очередью запросов на проверки.

- Общий источник — [индекс RepairPlan](/C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/roadmap/RepairPlan/README.md). [Открытые пункты Core/HB](/C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/roadmap/RepaiePlanErrorsTask/README.md) уточняют внешние входы и владельцев.
- В начале этапа прочитай оба handoff-журнала. Прежде чем менять межпроектный контракт, запиши в журнал своего направления ID, версию, владельца, занятые файлы, HEAD и существенные локальные изменения, схему, лимиты, pins/флаги, прямой вызов и недостающий вход. Ответ другой стороны сопоставляй по ID и версии.
- Статусы передачи: `Proposed` → `ReaderReady` → `WriterReady` → `Integrated`. `Blocked` указывает конкретный вход и владельца. Подключай reader до активации writer. Для `Integrated` укажи проверенный комплект ревизий, конфигурацию и границы проверки. При отсутствии входа сохраняй штатный отказ или согласованный предыдущий режим.
- Независимую работу делегируй субагентам с явным владением файлами. После этапа поручай актуализацию согласованного раздела RepairPlan. Перед крупной правкой общей документации сверяй владельца в обоих журналах.
- В рамках этих промптов тесты не создавай, не изменяй и не запускай, в том числе через субагентов. Запросы передавай только в [TEST_TODO.md](/C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/TEST_TODO.md).


## Локальный архив currentSave

Снимок прежнего содержимого TempEnv, artifacts, Legacy и samples хранится в C:\Users\Yuriy\Desktop\CircuitWeave-main\CWLEGACY\currentSave. Внутри сохранена структура <имя репозитория>\<каталог>\<относительный путь>. Материалы, вынесенные до создания снимка, находятся в соседнем архиве repairplan-cleanup-20261224-223856.

Если нужен файл или каталог из currentSave, сначала скопируй его в соответствующую локальную папку TempEnv, artifacts, Legacy или samples исходного репозитория, сохранив относительный путь. Затем используй локальную копию. Сборки, скрипты и проекты должны ссылаться на локальный путь. Перед заменой существующего файла проверь, что не потеряются текущие изменения. Ограничения на доступ к CircuitWeave.Studio.WinUI сохраняются.
