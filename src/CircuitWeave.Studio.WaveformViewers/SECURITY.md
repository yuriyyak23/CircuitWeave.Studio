# S12 — Surfer/GTKWave file-level adapter

Standalone net11.0/C#15 portable package. WinUI uses its read-only candidate
preview and an explicitly approved GTKWave handoff through ToolProviders; see
the Windows checkpoint in `docs/implementation/EXT03_Viewers.md` for scope.
A trusted host must inject approved, digest-pinned profiles and UI-specific user consent.
Project/trace metadata must never supply process commands. PreviewAsync has no side effects.
OpenAfterUserActionAsync can be called only from an explicit GUI action or controlled test.

No PATH lookup, shell, script wrappers, binaries downloads, injected extra flags or autostart.
The only allowed argv is one absolute VCD/FST path, or an uncompressed GHW path for GTKWave. Both files and tool are checked
for canonical local paths and symlink/junction components; native executable SHA-256
is pinned by the host. The native process runner observes exit for at most 750 ms;
a running viewer is left open. Errors are bounded and nonzero exits fail.

VCD checks a bounded header prefix. FST checks a limited signature for native
FST_BL_HDR and gzip-wrapped FST_BL_ZWRAPPER files, including a bounded
uncompressed size header. It does NOT parse/validate FST or inflate gzip; a
crafted signature can still be invalid or unsafe for a native viewer.
An optional caller-provided waveform SHA-256 is integrity of bytes, not hardware
correctness. Independently of that option, S12 now hashes the observed VCD/FST
bytes in both preflights and compares them to guard against an equal-size
replacement while consent UI is open. A real hash must be shown in the consent
preview; this adds up to two full streaming reads of a waveform (<= 8 GiB)
and can take time. Cancellation must remain available in the host UI.
Windows tools must have a PE MZ signature, Linux tools ELF, and macOS tools
Mach-O/FAT, before trusted profile digest checking.
The project does not claim verified RTL, Golden equivalence or independent evidence.

Remaining security limitations: a concurrent attacker may replace a path between the
file check and native process start; pinned executable identity does not attest
DLL/shared-library dependencies. Production needs host-controlled immutable binaries,
restricted filesystem permissions and S17 secure provider bridge. S02/I04 should
supply handle-based immutable snapshot access and UI wiring after independent merges.
The standalone adapter smoke uses FakeProcessRunner. Separate Windows integration
checks launched the installed GTKWave with temporary copies of real wrapped and
native-header FST examples; see `docs/implementation/EXT03_Viewers.md`. This
does not qualify FST decoding, plugin trust, large-file performance or waveform
fidelity.

Run: dotnet run --project tests/CircuitWeave.Studio.WaveformViewers.Smoke -c Release
