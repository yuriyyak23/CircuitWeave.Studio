# External capability view

**Назначение:** Host-session adapters используют единый `ApprovedToolRegistry` и `ApprovedToolBridge`; executable actions требуют явного разрешения. Read-only package/runtime observations не добавляются в registry как команды.

Безопасные readers остаются владельцами фактического чтения, а bounded adapters — запуска. Здесь нет автоматической установки/запуска инструментов, снятия CSP или доверия внешним строкам PASS. Source-only ROHD/WaveCrux и заблокированные source-execution пути не получают фиктивных launch adapters.

## Python EDA development inventory

`PythonRuntimeSnapshot.CaptureVenvAsync` inventories one explicitly selected,
self-contained venv; `PythonPackageInventory` reads only bounded `.dist-info/METADATA`.
`PythonEdaPackageInspector` compares the untrusted `python-eda` declaration's exact
direct version requirements and interpreter SHA with that captured tree. Its states
include NotDeclared, NotDeveloperOnly, DeclarationMismatch, DeclaredPackagesMissing,
DeclaredPackageVersionMismatch, and DeclaredPackagesMatchObserved. The last state
means only that captured metadata matches requirements in that untrusted declaration;
it is not an independently qualified package pin. Snapshot freshness is rechecked
around the read. This is a read-only observation API: it does not register the
interpreter or grant launch capability, import Python modules, resolve dependencies,
or run FuseSoC, Edalize or PeakRDL.

## GTKWave shared host handoff

`ExternalToolHostSession` registers GTKWave's fixed `--version` action and a
closed `--open-token <64 uppercase hex>` action only when both the executable
pin and recursive runtime map are configured. The session owns a bounded,
expiring, one-use opaque-token map to immutable digest-bound previews.
`GtkWaveApprovedHandoff.OpenAsync(hostSession, preview, ...)` uses that same
registry/bridge for version and open; only the GTKWave process runner resolves
the opaque token to a preview and stages its bytes. `ApprovedCapabilityPanelSession`
blocks GTKWave's generic route. The older overload without a host session is a
compatibility path and creates a private session; modern host/UI integrations
should pass the accepted shared session.
