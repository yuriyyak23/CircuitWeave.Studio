# UX18 — визуальный и accessibility regression checklist

Заполнить для КАЖДОГО будущего UX PR. Разделять PASS / FAIL / NotRun, указывать host/SHA/OS build/SDK/Reactor/GPU/theme/DPI/text scale/snapshot revision. Не объявлять success без наблюдения. Fixtures и screenshots сами по себе не hardware proof.

## Trust / data admission

- [ ] NoProject: явно нет публикации и процессора; ничего не изображается как hardware.
- [ ] Loaded: только реально валидированная публикация, без повышения StructuralOnly до Verified.
- [ ] Stale: предупреждение, предыдущий accepted snapshot сохранён, источник не обновлён молча.
- [ ] Blocked: source execution и physical GUI handoff запрещены, action не меняет snapshot.
- [ ] Unqualified/NotRun: raw tool PASS/CompletedUnqualified без issuer/proof не даёт Verified.
- [ ] Exact relation: правильный artifact SHA, producer source map, revision и endpoint scope.
- [ ] Name-only matching, чужой SHA, stale scope: нет ложного source/HWIR/RTL cross-probe.
- [ ] Different physical corner/PDK/Liberty/SDC, missing units or provenance: нет фальшивой PPA аналитики.
- [ ] Empty, missing, partial, corrupt, truncated, unsupported artifacts: fail closed, text status.

## Windows GUI / lifecycle

- [ ] Все актуальные 14 views: 11 исходных Architecture, HWIR Graph, Source Map, SystemVerilog, Waveforms, Retire Traces, CPU Inspector, Verification, IP Providers, Diagnostics, Settings; плюс Traceability, Physical, Engineering Analytics.
- [ ] Keyboard Tab/Shift+Tab/Ctrl+Tab/Escape/arrows; focus trace, restore after close, accessible selection.
- [ ] Narrator/Inspect.exe/Accessibility Insights, High Contrast and text alternative to colors/icons.
- [ ] Native file picker: denied, cancel, return, repeated-open; no writes on cancel.
- [ ] User Refresh vs Watcher, project switch, Cancel, panel unmount, window close; no stale callback.
- [ ] Opening tabs does not call external tools or override pins/consent/sandbox.
- [ ] Bounded viewports, stable keys, actual virtualization, 0/10/100/884/10k/100k tiers; no unbounded outer ScrollView around ListView.
- [ ] Actual input/filter/scroll/tab/zoom-to-paint p50/p95, native XAML realized/recycled elements, RSS, managed and unmanaged heap after repeat teardown.

## Visual baselines

- [ ] Light/Dark/System/HighContrast × 100/125/150/200 DPI captures, plus Windows text scaling and narrow/large window.
- [ ] Exact environment fingerprint incl. base/head SHA, Reactor/WinAppSDK, OS build, GPU/driver, typography, DPI, theme and snapshot.
- [ ] Explicit human-approved PNG, privacy review and pixel diff of comparable environment only.
- [ ] Separate screenshot pixel pass from engineering semantic/status and evidence-navigation pass.
- [ ] Release build, semantic smoke, external Workbench smoke and Windows GUI all have individual observed statuses.

## Trial / fallback / rollback

- [ ] Debug/opt-in trial has no new data authority or network telemetry.
- [ ] Production fallback Workbench and immutable publications remain intact.
- [ ] Revert only WinUI code; no migration or writes to published HDL/HWIR/RTL/evidence.
- [ ] PR lists every UX-ID with implemented/partial/blocked and real test evidence vs NotRun.

## UX18 post-merge screenshot/UIA gates

- [ ] Нативная UX02 NavigationView или command palette активирует вкладку; UIA проверяет **активный** документ, не наличие кнопки.
- [ ] Ручное утверждение baseline, SHA-256 фактически сохранённой PNG, executable SHA-256, Windows build, GPU driver, темы, DPI/text scale и точного scenario совпадают; любое пропущенное поле означает NotComparable.
- [ ] Для пяти trust states и 4 темы × 4 DPI создать 80-cell report; CapturedUnreviewed не равно PASS, missing = NotRun.
- [ ] Результаты native picker/Narrator/p95-to-paint/realized XAML фиксировать отдельно; никаких synthetic passes.
