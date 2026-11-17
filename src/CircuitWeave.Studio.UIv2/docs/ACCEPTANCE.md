# Definition of Done and verification evidence

| Test | This PR evidence | Must be completed on Windows before declaring UI ready |
|---|---|---|
| New standalone WinExe project | Source added | dotnet restore/build Release x64 |
| Native MenuBar, TabView | Reactor factories wired | Keyboard/mouse screenshot and UIA |
| Stage dashboard | Eight tiles and routing present | 1366x768 / 1440x900 / DPI |
| Load valid publication | Existing StudioWorkspaceLoader reused | Real manifest and negative SHA/cancel cases |
| Stale project | Session retained on failure | Watcher/race, stale project selector |
| Safety | No registry/runner; conservative statuses | Security negative tests and review |
| Graph | Bounded published node table | Full graph visualization not yet implemented |
| Waveforms | Exact bounded transition rows | Canvas, indexed reading, signal controls missing |
| RTL | Bounded read-only preview | Full code editor/selection/accessibility missing |
| ToolCenter | Descriptive catalog only | Approved handoff intentionally NOT RUN |
| UIA/Narrator | Not run | Windows GUI manual test required |
| Full E2E verified hardware | Not claimed | Independent producer + evidence gate required |

A passing .NET smoke test does not assert any native WinUI rendering behavior.
Neither a green build nor an accepted SHA proves hardware correctness.

