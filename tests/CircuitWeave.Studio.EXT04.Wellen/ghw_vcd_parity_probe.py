#!/usr/bin/env python3
"""Research-only real GHDL GHW/VCD read parity through the pinned wellen IPC bridge."""

from __future__ import annotations

import hashlib
import json
import pathlib
import shutil
import struct
import subprocess
import sys
import tempfile


VHDL = """library ieee;
use ieee.std_logic_1164.all;

entity tb is end entity;
architecture sim of tb is
  signal clk       : std_logic := '0';
  signal clk_alias : std_logic := '0';
  signal bus_value : std_logic_vector(3 downto 0) := \"X0Z1\";
begin
  clk_alias <= clk;
  process
  begin
    wait for 10 ns;
    clk <= '1'; bus_value <= \"1010\";
    wait for 5 ns;
    clk <= '0'; bus_value <= \"ZZZZ\";
    wait for 10 ns;
    clk <= '1'; bus_value <= \"0001\";
    wait;
  end process;
end architecture;
"""
SIGNALS = ["tb.clk", "tb.clk_alias", "tb.bus_value"]
REQUEST_ID = "0123456789abcdef0123456789abcdef"
END_TICK = 30_000_000  # 30 ns at the explicit GHDL 1 fs waveform timebase.


def require(condition: bool, message: str) -> None:
    if not condition:
        raise RuntimeError(message)


def run(argv: list[str], cwd: pathlib.Path) -> None:
    result = subprocess.run(argv, cwd=cwd, capture_output=True, text=True, timeout=30)
    if result.returncode:
        raise RuntimeError(f"command failed ({result.returncode}): {argv!r}\n{result.stdout}\n{result.stderr}")


def query(bridge: str, path: pathlib.Path, signal_ids: list[str] | None = None,
          maximum_transitions: int = 64, digest: str | None = None) -> dict:
    actual_digest = hashlib.sha256(path.read_bytes()).hexdigest()
    request = {
        "protocol_version": 1,
        "request_id": REQUEST_ID,
        "path": str(path.resolve()),
        "waveform_sha256": digest or actual_digest,
        "signal_ids": signal_ids or SIGNALS,
        "start_tick": 0,
        "end_tick": END_TICK,
        "maximum_transitions": maximum_transitions,
    }
    payload = json.dumps(request, separators=(",", ":")).encode("utf-8")
    result = subprocess.run([bridge], input=struct.pack("<I", len(payload)) + payload,
                            capture_output=True, timeout=30)
    require(result.returncode == 0,
            f"bridge exited {result.returncode}: {result.stderr.decode(errors='replace')}")
    require(len(result.stdout) >= 4, f"bridge returned no response: {result.stderr.decode(errors='replace')}")
    frame_size = struct.unpack("<I", result.stdout[:4])[0]
    require(frame_size <= 1_048_576 and len(result.stdout) == frame_size + 4,
            "bridge response frame is truncated or oversized")
    return json.loads(result.stdout[4:])


def main() -> None:
    require(len(sys.argv) <= 2, "usage: ghw_vcd_parity_probe.py [explicit-wellen-bridge-path]")
    bridge = str(pathlib.Path(sys.argv[1]).resolve()) if len(sys.argv) == 2 else \
        "/root/cw-ext04-fst-target/release/cwstudio-ext04-wellen-bridge"
    require(pathlib.Path(bridge).is_file(), f"pinned wellen bridge not found: {bridge}")
    ghdl = shutil.which("ghdl")
    require(ghdl is not None, "install ghdl in the WSL distro first")
    with tempfile.TemporaryDirectory(prefix="cw-ext04-ghw-vcd-") as raw:
        root = pathlib.Path(raw)
        (root / "tb.vhd").write_text(VHDL, encoding="ascii")
        run([ghdl, "-a", "--std=08", "tb.vhd"], root)
        run([ghdl, "-e", "--std=08", "tb"], root)
        run([ghdl, "-r", "--std=08", "tb", "--stop-time=30ns", "--wave=trace.ghw"], root)
        run([ghdl, "-r", "--std=08", "tb", "--stop-time=30ns", "--vcd=trace.vcd"], root)

        ghw = query(bridge, root / "trace.ghw")
        vcd = query(bridge, root / "trace.vcd")
        require(ghw["status"] == "ok" and vcd["status"] == "ok",
                f"reader refused GHW/VCD: {ghw.get('error')} / {vcd.get('error')}")
        require(ghw["reader_version"] == "wellen/0.25.6" and vcd["reader_version"] == "wellen/0.25.6",
                "unexpected waveform reader identity")
        require(ghw["timebase"] == vcd["timebase"] == {"factor": 1, "unit": "FemtoSeconds"},
                "GHW/VCD explicit timescale mismatch")
        require(ghw["transitions"] == vcd["transitions"], "GHW/VCD transitions differ")
        require(len(ghw["transitions"]) == 12, "unexpected transition count")
        require(any(t["value"] == "X0Z1" for t in ghw["transitions"]) and
                any(t["value"] == "ZZZZ" for t in ghw["transitions"]),
                "four-state values were not preserved")
        print("PASS real GHDL GHW/VCD same-design bounded parity: 12 transitions, 1 fs, X/Z preserved")
        print("GHW_SHA256=" + hashlib.sha256((root / "trace.ghw").read_bytes()).hexdigest())
        print("VCD_SHA256=" + hashlib.sha256((root / "trace.vcd").read_bytes()).hexdigest())

        stale = query(bridge, root / "trace.ghw", digest="0" * 64)
        require(stale["status"] == "error" and "SHA-256" in (stale.get("error") or ""),
                "stale GHW digest was not refused")
        print("PASS stale GHW digest refused")
        unknown = query(bridge, root / "trace.ghw", signal_ids=["tb.not_a_signal"])
        require(unknown["status"] == "error" and "Unknown exact signal" in (unknown.get("error") or ""),
                "unknown GHW signal was not refused")
        print("PASS unknown exact signal refused")
        budget = query(bridge, root / "trace.ghw", maximum_transitions=11)
        require(budget["status"] == "error" and "budget" in (budget.get("error") or "").lower(),
                "transition budget overflow was not refused")
        print("PASS GHW transition budget overflow refused")
        print("RESEARCH ONLY: same producer design and same wellen implementation; not independent cross-tool fidelity or RTL verification.")


if __name__ == "__main__":
    main()
