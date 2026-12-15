import hashlib
import json
import pathlib
import re
import sys

YOSYS_LOCK = "58f8164fd2df472bf7407a838a0edf0eded88cfe51cfc9c3e0e9435a2a30e4e3"
OPENROAD_LOCK = "7d2face7158f70c352d9c69b4828a072d806edba6ae92e6c0938809d794d938b"
OPENROAD_IDENTITY = "3e470fdfcefd4a55c7ca7c03dc4461e53c927ad1d52cfba0ed9035531d7da4d3"
RTL_SHA256 = "27e8525b81d98d2c0d1c957714485936537ab7695963cd0081b031012d65caa3"
SDC_SHA256 = "7b0b8b4c13848122c43da8d14fb4e9a2924d923f1f1c84fcb81ad7acefa05ed4"
TOP = "synthetic_selected_carry_alu"
TECH_LOCK = "acb9c8d6a45f7e2c1fe40741df68c0a87478c9855950ec3341e1cef4160be5b8"


def digest(data):
    return hashlib.sha256(data).hexdigest()


def read_pin(path, length, sha256):
    data = path.read_bytes()
    if len(data) != length or digest(data) != sha256.lower():
        raise ValueError(f"pin mismatch: {path}")
    return data


def read_lock(path, expected, *, canonical_lf=False):
    data = path.read_bytes()
    if canonical_lf:
        data = data.replace(b"\r\n", b"\n")
    if digest(data) != expected:
        raise ValueError(f"lock digest mismatch: {path}")
    return json.loads(data)


def stage_files(entries, source, dest):
    seen = set()
    for entry in entries:
        rel = pathlib.PurePosixPath(entry["path"])
        if rel.is_absolute() or ".." in rel.parts or rel in seen:
            raise ValueError(f"invalid or duplicate runtime path: {rel}")
        seen.add(rel)
        data = read_pin(source.joinpath(rel), entry["length"], entry["sha256"])
        target = dest.joinpath(rel)
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
        target.chmod(0o555 if data.startswith(b"\x7fELF") else 0o444)
    return len(seen)


def stage_inputs(physical, sdc, stage):
    alu = physical.parent.parent
    asic = alu.parent / "HybridCPU/physical-experiment/asic"
    geometry = json.loads((physical / "geometry-manifest.json").read_bytes())
    experiment = json.loads((alu / "experiment-manifest.json").read_bytes())
    if (geometry["top"], experiment["top"]) != (TOP, TOP):
        raise ValueError("ALU top pin mismatch")
    rtl_path = alu / "artifacts/candidate.sv"
    rtl_pin, = [a for a in experiment["artifacts"] if a["path"] == "artifacts/candidate.sv"]
    if rtl_pin["sha256"] != RTL_SHA256 or geometry["rtlSha256"] != RTL_SHA256:
        raise ValueError("ALU RTL manifests disagree with the fixed pin")
    rtl = read_pin(rtl_path, rtl_pin["bytes"], RTL_SHA256)
    if not re.search(rb"(?m)^module\s+" + TOP.encode() + rb"\s*\(", rtl):
        raise ValueError("RTL lacks the pinned ALU top")
    if geometry["constraintsSha256"] != SDC_SHA256:
        raise ValueError("ALU SDC manifest disagrees with the fixed pin")

    tech = read_lock(asic / "sky130hd/lock.json", TECH_LOCK, canonical_lf=True)
    by_name = {pathlib.PurePosixPath(p["path"]).name: p for p in tech["files"]}
    inputs = {
        "candidate.sv": rtl,
        "sample-virtual-clock.sdc": read_pin(sdc, 444, SDC_SHA256),
    }
    for key, local_name, locked_name in (
        ("liberty", "sky130_fd_sc_hd__tt_025C_1v80.lib", "sky130_fd_sc_hd__tt_025C_1v80.lib"),
        ("techLef", "tech.lef", "sky130_fd_sc_hd.tlef"),
        ("mergedLef", "cells.lef", "sky130_fd_sc_hd_merged.lef"),
        ("license", "LICENSE.txt", "LICENSE.txt"),
    ):
        pin = by_name[locked_name]
        claimed = geometry["collateral"][key]
        if (claimed["expectedLength"], claimed["expectedSha256"]) != (pin["length"], pin["sha256"].lower()):
            raise ValueError(f"geometry and technology locks disagree: {key}")
        inputs[locked_name] = read_pin(physical / local_name, pin["length"], pin["sha256"])
    if stage is not None:
        target = stage / "input"
        target.mkdir()
        for name, data in inputs.items():
            dest = target / name
            dest.write_bytes(data)
            dest.chmod(0o444)
    for name, data in inputs.items():
        print(f"Verified {digest(data)} {len(data)} {name}", flush=True)


def main():
    mode, physical, sdc, stage, yosys, openroad, openroad_lock = sys.argv[1:]
    physical, sdc = pathlib.Path(physical), pathlib.Path(sdc)
    stage = None if mode == "verify" else pathlib.Path(stage)
    stage_inputs(physical, sdc, stage)
    if stage is None:
        return
    hybrid = physical.parent.parent.parent / "HybridCPU"
    lock = read_lock(hybrid / "yosys-wsl-runtime.lock.json", YOSYS_LOCK, canonical_lf=True)
    print(f"Verified and staged {stage_files(lock, pathlib.Path(yosys), stage / 'runtime/yosys')} Yosys files", flush=True)
    if mode == "yosys":
        return
    lock = read_lock(pathlib.Path(openroad_lock), OPENROAD_LOCK)
    records = lock["files"]
    identity = "".join(f"{r['path']}\t{r['length']}\t{r['sha256']}\n" for r in records).encode()
    if len(records) != 369 or lock["identitySha256"].lower() != OPENROAD_IDENTITY or digest(identity) != OPENROAD_IDENTITY:
        raise ValueError("OpenROAD aggregate pin mismatch")
    print(f"Verified and staged {stage_files(records, pathlib.Path(openroad), stage / 'runtime/openroad')} OpenROAD files", flush=True)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError) as error:
        sys.exit(f"ALU preflight refused: {error}")
