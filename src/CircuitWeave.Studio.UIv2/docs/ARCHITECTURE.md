# Architecture — UIv2

CircuitWeave (producer / contracts / evidence authority) → immutable Studio publication
→ existing StudioWorkspaceLoader → validated StudioWorkspaceSession → UIv2 presentation.

UIv2 does not own C# admission, compiler passes, RTL emission, ToolBridge registry,
verification quality or external EDA processes.

## Boundaries

- Program: launch only, optional exact --project path, no implicit process execution.
- Application/StudioRoot: UI state, cancellation and accepted-session ownership.
- Services/ReadOnlyProjectGateway: delegates **all** manifest/file validation to the
  existing Integration loader. Do not implement a second JSON parser here.
- Navigation: stage taxonomy and UI-only tab state; no execution authority.
- Shell: native menu, document tabs and conventional IDE panes.
- Pages: overview and route dispatch.
- Views: bounded, no-data-aware projections of accepted immutable snapshot data.
- Panels: Explorer, Inspector, Output; never publish or mutate hardware artifacts.
- Integrations: descriptive external tool routes. Future handoff must reuse approved
  existing ToolBridge host and one-use consent, never create a parallel registry.
- State: precise snapshot/document/object identities.
- Safety: all display statuses are non-authoritative.
- DesignSystem/Accessibility: Windows theme and keyboard/UIA acceptance work.

## Dataflow

Open publication → strict file picker / argument validation → load gate →
existing StudioWorkspaceLoader.OpenAsync → fully accepted immutable session →
new document revision → bounded view projections.

Refused/cancelled loads leave the prior admitted session visible; no data from
two revisions may be merged. A future opt-in watcher may mark a capture stale. Reload remains explicit.

## Architectural rules

- No side effects from Reactors Render; no project-specific executable commands.
- UI preferences never participate in content identity, qualification or proof.
- Display status is separate from execution result and independently admitted evidence.
- Do not infer missing source ↔ HWIR ↔ RTL links from matching names.
- Native GUI and external viewer handoff must be explicitly user-initiated.
- Preserve existing application until UIv2 has independent Windows GUI acceptance.

