# Source-to-HWIR-to-RTL навигация

`cwstudio.sourcemap/v1` уже читается. UI отличает точную привязку SourceMap→graph, связь с исходным документом, HWIR membership и RTL endpoint. F12 использует точный origin при доступной публикации и валидном span. Уникальное имя или одинаковый текст digest не заменяют artifact/transform binding. При недостающей связи корректно показывать `Unmapped`, при нескольких кандидатах — `Ambiguous`. [Домены SHA и правила цепочки](../architecture/FORMATS_AND_EVIDENCE.md#digest-and-status-boundaries).
