# Source-to-HWIR-to-RTL навигация

UIv2 читает `cwstudio.sourcemap/v1` и отличает привязку SourceMap→graph, исходный документ, HWIR membership и RTL endpoint. F12 использует exact origin при доступном current snapshot и проверенном span. Одинаковое имя или текст digest недостаточны для artifact/transform binding.

Для общего C# HLS поддерживаемый design index v3 и manifest-bound RTL location map связывают выбранный root с единственной принятой записью captured-source по relative path, исходным SHA и span, canonical HWIR node/output и точным кандидатом RTL location. Навигация использует идентичность исходника текущей публикации. Для отсутствующих связей отображается `Unmapped`, для неоднозначных — `Ambiguous`. `ExactLocationCandidate` определяет точку навигации, а эквивалентность определяется отдельным evidence.

Локальный draft может показать syntax outline и локальные строки. Его идентичность ограничена локальным документом/ревизией. Отдельный переход к HWIR или RTL возможен после приёма связующей публикации. [Домены SHA и правила цепочки](../architecture/FORMATS_AND_EVIDENCE.md#digest-and-status-boundaries).
