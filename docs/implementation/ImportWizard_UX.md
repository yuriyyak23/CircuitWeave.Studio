# Import Wizard UX implementation notes

> История и дизайн wizard. Действующие границы открытия описаны в [контракте допуска](../architecture/FILE_PUBLICATION_AND_LAUNCH.md), а статус нативной приёмки — в [STATUS](../current/STATUS.md#verification).

## Picker and operation reentrancy (2026-11-14)

`ImportWizardWindow` now prevents repeated owner-bound folder/file picker
requests while a dialog is open. Both picker flows expose the busy state,
clear it in `finally`, and report cancellation while preserving the previous
folder or file list. Picker access/COM failures surface in the status line.
Scan, analyze, and template creation use an instance-level operation gate so
rapid repeated clicks cannot cancel and replace the in-flight operation
before the next render disables the buttons. The footer Cancel action is
available only during those cancellable operations, not while a native picker
is open.

Verification: `dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 --artifacts-path "<TEMP>\cw-importwizard-ux-20261114" --nologo -v minimal` passed with **0 warnings and 0 errors**. No dedicated ImportWizard event-handler test project exists. GUI and native picker click-through were **not run**.

## Remaining UI debt

- [ ] Interactively verify file/folder picker selection, cancellation preserving the current value, repeated-open prevention, permission-denial feedback, keyboard/focus behavior, and accessible names on Windows.
- [ ] Interactively verify template open/save busy states, picker cancellation preserving the prior template, read cancellation, save status, disabled Back/editor/actions, and keyboard/accessibility behavior on Windows.

## Template preview operation guard (2026-11-14)

`TemplatePreviewPanel` now shares an instance-level operation gate across its
initial read, template picker/read, and save action. Open/save/back/editor
controls are disabled while work is active, while the instance gate also
rejects rapid repeat clicks before the next render. Cancelling the native
picker leaves the current path and edited snapshot intact. Reads can be
cancelled explicitly and are also cancelled when the view unmounts or the
source path changes. A save has no cancel control once writing starts; it
finishes the selected write, and a closed view receives no later state update.
Errors and operation progress are surfaced through the status text.

Verification: active WinUI Release `win-x64` build passed with **0 warnings
and 0 errors**. There is no dedicated event-handler test project. Native
picker, cancellation, and repeated-click click-through remain unverified; the
single permitted updated-UI inspection did not open this panel.
