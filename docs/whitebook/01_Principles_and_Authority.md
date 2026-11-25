# Семантические владельцы и архитектурные принципы

Golden ISE задаёт эталонную функцию. HB владеет захватом программного происхождения, Core — admission, HWIR, RTL и публикацией. Независимый verifier должен привязать доказательство к конкретным входам и выходам. Studio проверяет целостность опубликованных файлов и представляет доступные факты. `HwComponent.Describe` задаёт аппаратную структуру при elaboration. Reactor `Component.Render` строит дерево WinUI из состояния представления. [Домены доказательств](../architecture/FORMATS_AND_EVIDENCE.md#digest-and-status-boundaries).
