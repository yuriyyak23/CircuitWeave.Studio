# Графы, идентификаторы, иерархия

`cwstudio.graph/v1` определяет snapshot/top, уникальные узлы и рёбра с валидными endpoints. Model читает отдельный graph JSON. Публикация UIv2 требует default HWIR и получает граф из его структурной проекции. Export строит детерминированный DOT и встроенный layout. Явное действие Graphviz рендерит ограниченный DOT в sanitized SVG. Большие графы требуют подтверждённых замеров, а раскладка не меняет происхождение узлов. [Контракт графа](../architecture/FORMATS_AND_EVIDENCE.md#compatibility-matrix).
