# VCD/FST и временное поведение

`VcdCatalogReader` читает объявления. `VcdTimelineReader` извлекает timestamps и scalar/vector transitions с 0/1/X/Z и ограничивает preview 100 000 переходов. `VcdIndexedReader` поддерживает страницы/диапазоны и sparse checkpoints, принимает файлы меньше 1 GiB, ограничен 20 млн событий, 100 000 сигналов и 4 096 событий на страницу. Эти лимиты относятся к API reader. Общий loader ограничивает файл публикации 32 MiB, а UI использует дополнительные ограниченные preview/range paths. Наличие индекса не подтверждает производительность на предельном входе.

Внешняя передача VCD в GTKWave требует отдельной one-use approval. FST остаётся ролью артефакта без встроенного декодера. Retire JSONL описывает сохранённые наблюдения, а temporal comparison требует явной общей временной и семантической базы. [Совместимость](../architecture/FORMATS_AND_EVIDENCE.md) · [GTKWave](../architecture/PROVIDERS.md).
