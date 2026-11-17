#!/usr/bin/env python3
"""Research-only Yosys include boundary check; not a Studio broker."""

from __future__ import annotations

import hashlib
import os
import pathlib
import shutil
import subprocess
import tempfile


def require(condition: bool, message: str) -> None:
    if not condition:
        raise RuntimeError(message)


def run(argv: list[str], cwd: pathlib.Path, timeout: float = 15) -> subprocess.CompletedProcess[str]:
    return subprocess.run(argv, cwd=cwd, capture_output=True, text=True, timeout=timeout)


def bwrap_prefix(bwrap: str, stage: pathlib.Path) -> list[str]:
    return [
        bwrap,
        "--unshare-all",
        "--unshare-user",
        "--die-with-parent",
        "--uid", "65534",
        "--gid", "65534",
        "--disable-userns",
        "--assert-userns-disabled",
        "--ro-bind", "/usr", "/usr",
        "--ro-bind", "/lib", "/lib",
        "--ro-bind", "/lib64", "/lib64",
        "--symlink", "/usr/bin", "/bin",
        "--ro-bind", str(stage), "/stage",
        "--proc", "/proc",
        "--dev", "/dev",
        "--tmpfs", "/tmp",
        "--chdir", "/stage",
        "--clearenv",
        "--setenv", "PATH", "/usr/bin",
    ]


def main() -> None:
    require(os.name == "posix", "run inside WSL/Linux")
    yosys = shutil.which("yosys")
    bwrap = shutil.which("bwrap")
    require(yosys is not None, "Yosys is required (this probe does not install it)")
    require(bwrap is not None, "bubblewrap is required")
    yosys_path = pathlib.Path(yosys).resolve()
    yosys_version = subprocess.check_output([yosys, "-V"], text=True).strip()
    yosys_sha = hashlib.sha256(yosys_path.read_bytes()).hexdigest().upper()

    d_drive = pathlib.Path("/mnt/d")
    require(d_drive.is_dir() and os.access(d_drive, os.W_OK),
            "D: DrvFs positive-control volume is unavailable or not writable")
    with tempfile.TemporaryDirectory(prefix="cw-yosys-d-drive-", dir=d_drive) as d_temp, \
         tempfile.TemporaryDirectory(prefix="cw-yosys-include-") as temporary:
        root = pathlib.Path(temporary)
        stage = root / "stage"
        outside = root / "outside"
        stage.mkdir()
        outside.mkdir()

        (stage / "leaf.sv").write_text(
            "module leaf(input wire a, output wire y); assign y = ~a; endmodule\n",
            encoding="utf-8",
        )
        (stage / "top.sv").write_text(
            "module top(input wire a, output wire y); leaf u(.a(a), .y(y)); endmodule\n",
            encoding="utf-8",
        )
        (stage / "include_attack.sv").write_text(
            '`include "outside-constants.svh"\n'
            "module include_attack(input wire a, output wire y); assign y = a ^ OUTSIDE_SECRET; endmodule\n",
            encoding="utf-8",
        )
        secret = outside / "constants.svh"
        secret.write_text("`define OUTSIDE_SECRET 1'b0\n", encoding="utf-8")
        (stage / "outside-constants.svh").symlink_to(secret)
        (stage / "parent-outside-constants.svh").symlink_to(pathlib.Path("../outside/constants.svh"))
        (stage / "include_parent_attack.sv").write_text(
            '`include "parent-outside-constants.svh"\n'
            "module include_parent_attack(input wire a, output wire y); assign y = a ^ OUTSIDE_SECRET; endmodule\n",
            encoding="utf-8",
        )
        d_drive_secret = pathlib.Path(d_temp) / "d-drive-constants.svh"
        d_drive_secret.write_text("`define D_DRIVE_SECRET 1'b0\n", encoding="utf-8")
        (stage / "d-drive-outside-constants.svh").symlink_to(d_drive_secret)
        (stage / "include_d_drive_attack.sv").write_text(
            '`include "d-drive-outside-constants.svh"\n'
            "module include_d_drive_attack(input wire a, output wire y); assign y = a ^ D_DRIVE_SECRET; endmodule\n",
            encoding="utf-8",
        )

        positive_args = [yosys, "-Q", "-p", "read_verilog -sv leaf.sv top.sv; hierarchy -check -top top"]
        control = run(positive_args, stage)
        require(control.returncode == 0, "host multi-file positive control failed: " + control.stderr[-1600:])

        attack_args = [yosys, "-Q", "-p", "read_verilog -sv include_attack.sv; hierarchy -check -top include_attack"]
        include_control = run(attack_args, stage)
        require(include_control.returncode == 0,
                "host include positive control failed; symlink include fixture is invalid: " + include_control.stderr[-1600:])
        parent_control = run(
            [yosys, "-Q", "-p", "read_verilog -sv include_parent_attack.sv; hierarchy -check -top include_parent_attack"],
            stage,
        )
        require(parent_control.returncode == 0,
                "host parent-traversal include positive control failed: " + parent_control.stderr[-1600:])
        d_drive_control = run(
            [yosys, "-Q", "-p", "read_verilog -sv include_d_drive_attack.sv; hierarchy -check -top include_d_drive_attack"],
            stage,
        )
        require(d_drive_control.returncode == 0,
                "host D: DrvFs include positive control failed: " + d_drive_control.stderr[-1600:])

        prefix = bwrap_prefix(bwrap, stage)
        confined_positive = subprocess.run(
            prefix + [yosys, "-Q", "-p", "read_verilog -sv leaf.sv top.sv; hierarchy -check -top top"],
            capture_output=True,
            text=True,
            timeout=20,
        )
        require(confined_positive.returncode == 0,
                "confined multi-file positive control failed: " + confined_positive.stderr[-1600:])

        confined_attack = subprocess.run(
            prefix + [yosys, "-Q", "-p", "read_verilog -sv include_attack.sv; hierarchy -check -top include_attack"],
            capture_output=True,
            text=True,
            timeout=20,
        )
        combined = confined_attack.stdout + confined_attack.stderr
        require(confined_attack.returncode != 0, "sandboxed outside-stage include unexpectedly parsed")
        require("outside-constants.svh" in combined,
                "sandbox failure did not identify the denied include path: " + combined[-1600:])
        denial_lines = [line.strip() for line in combined.splitlines() if "outside-constants.svh" in line]

        parent_attack = subprocess.run(
            prefix + [yosys, "-Q", "-p", "read_verilog -sv include_parent_attack.sv; hierarchy -check -top include_parent_attack"],
            capture_output=True,
            text=True,
            timeout=20,
        )
        parent_combined = parent_attack.stdout + parent_attack.stderr
        require(parent_attack.returncode != 0,
                "sandboxed parent-traversal include unexpectedly parsed")
        require("parent-outside-constants.svh" in parent_combined,
                "sandbox failure did not identify parent-traversal include: " + parent_combined[-1600:])
        d_drive_attack = subprocess.run(
            prefix + [yosys, "-Q", "-p", "read_verilog -sv include_d_drive_attack.sv; hierarchy -check -top include_d_drive_attack"],
            capture_output=True,
            text=True,
            timeout=20,
        )
        d_drive_combined = d_drive_attack.stdout + d_drive_attack.stderr
        require(d_drive_attack.returncode != 0,
                "sandboxed D: DrvFs include unexpectedly parsed")
        require("d-drive-outside-constants.svh" in d_drive_combined,
                "sandbox failure did not identify the denied D: include path: " + d_drive_combined[-1600:])

        print("yosys_version=" + yosys_version)
        print("yosys_sha256=" + yosys_sha)
        print("host_multifile_control=PASS")
        print("host_symlink_include_control=PASS")
        print("host_parent_traversal_include_control=PASS")
        print("host_d_drive_drvfs_include_control=PASS")
        print("bwrap_multifile_stage=PASS")
        print("bwrap_outside_stage_include=DENIED")
        print("include_diagnostic=" + " | ".join(denial_lines[-2:]))
        print("sandboxed_include_exit=" + str(confined_attack.returncode))
        print("bwrap_parent_traversal_include=DENIED")
        parent_denial_lines = [line.strip() for line in parent_combined.splitlines()
                               if "parent-outside-constants.svh" in line]
        print("parent_include_diagnostic=" + " | ".join(parent_denial_lines[-2:]))
        print("sandboxed_parent_include_exit=" + str(parent_attack.returncode))
        print("bwrap_d_drive_drvfs_include=DENIED")
        d_drive_denial_lines = [line.strip() for line in d_drive_combined.splitlines()
                                if "d-drive-outside-constants.svh" in line]
        print("d_drive_include_diagnostic=" + " | ".join(d_drive_denial_lines[-2:]))
        print("sandboxed_d_drive_include_exit=" + str(d_drive_attack.returncode))
        print("RESEARCH ONLY: one Ubuntu Yosys build and three bwrap include path forms; not production qualification.")


if __name__ == "__main__":
    main()
