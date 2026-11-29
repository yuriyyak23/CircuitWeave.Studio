# Масштабирование графов, source и waveform

Текущий loader ограничивает размер публикации и артефактов. Источники и RTL отображаются через bounded windows/preview, waveform readers применяют ограниченные выборки. Нагрузка standalone decoder и нагрузка UI с текущими controls — самостоятельные измерения. [Лимиты публикации](../architecture/FILE_PUBLICATION_AND_LAUNCH.md#admission-and-session-lifetime) · [Лимиты VCD](09_Waveforms_and_Time.md).

Для больших inputs следует измерять время admission, первую интерактивную отрисовку, поиск/навигацию, обновление viewport, отмену и peak memory. Benchmark должен фиксировать artifact SHA и размер, число узлов/сигналов/событий, host и revision UI. EXT11 фиксирует отдельный bounded regression scope. [EXT11](../implementation/EXT11_Performance.md).

Развитие включает агрегирование иерархии, lazy expansion, paging/виртуализацию, cache по artifact identity и cancellable background decode. Раскладка и кэш состояния представления сохраняют детерминированные ID и не меняют исходные артефакты. Выбор renderer и численных бюджетов опирается на измерения с реальными входами.
