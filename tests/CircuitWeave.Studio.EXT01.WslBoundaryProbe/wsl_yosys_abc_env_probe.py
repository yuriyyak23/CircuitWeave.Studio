#!/usr/bin/env python3
"""Research-only check that bwrap clears Yosys' ABC executable override."""

from __future__ import annotations

import hashlib
import os
import pathlib
import shlex
import shutil
import subprocess
import tempfile


def require(condition: bool, message: str) -> None:
    if not condition:
        raise RuntimeError(message)


def main() -> None:
    require(os.name == "posix", "run inside WSL/Linux")
    yosys = shutil.which("yosys")
    bwrap = shutil.which("bwrap")
    require(yosys is not None, "Yosys is required (this probe does not install it)")
    require(bwrap is not None, "bubblewrap is required")
    yosys_path = pathlib.Path(yosys).resolve()
    version = subprocess.check_output([yosys, "-V"], text=True).strip()
    digest = hashlib.sha256(yosys_path.read_bytes()).hexdigest().upper()

    with tempfile.TemporaryDirectory(prefix="cw-yosys-abc-env-") as temporary:
        root = pathlib.Path(temporary)
        stage = root / "stage"
        outside = root / "outside"
        scratch = root / "scratch"
        stage.mkdir()
        outside.mkdir()
        scratch.mkdir()
        scratch.chmod(0o1777)
        (stage / "top.sv").write_text(
            "module top(input wire a, b, output wire y); assign y = a ^ b; endmodule\n",
            encoding="utf-8",
        )

        marker = outside / "abc-override-ran"
        stub = outside / "abc-stub"
        stub.write_text(
            "#!/bin/sh\nprintf invoked > " + shlex.quote(str(marker)) + "\nexit 0\n",
            encoding="utf-8",
        )
        stub.chmod(0o755)
        require(not marker.exists(), "marker unexpectedly exists before the positive control")

        command = [yosys, "-Q", "-p", "read_verilog -sv top.sv; hierarchy -top top; synth -top top"]
        host_environment = os.environ.copy()
        host_environment["ABC"] = str(stub)
        control = subprocess.run(command, cwd=stage, env=host_environment,
                                 capture_output=True, text=True, timeout=30)
        if not marker.exists():
            print("yosys_version=" + version)
            print("yosys_sha256=" + digest)
            print("ABC_override=NOT_OBSERVED_IN_THIS_DISTRO_BUILD; host control exit=" + str(control.returncode))
            print("bwrap_check=SKIPPED because no positive control validated the ABC override")
            print("RESEARCH ONLY: no environment-hook conclusion is supported by this binary.")
            return
        marker.unlink()

        confined = [
            bwrap,
            "--unshare-all", "--unshare-user", "--die-with-parent",
            "--uid", "65534", "--gid", "65534",
            "--disable-userns", "--assert-userns-disabled",
            "--ro-bind", "/usr", "/usr",
            "--ro-bind", "/lib", "/lib",
            "--ro-bind", "/lib64", "/lib64",
            "--symlink", "/usr/bin", "/bin",
            "--ro-bind", str(stage), "/stage",
            "--bind", str(scratch), "/tmp",
            "--proc", "/proc", "--dev", "/dev",
            "--chdir", "/stage",
            "--clearenv", "--setenv", "PATH", "/usr/bin",
            yosys, "-Q", "-p",
            "read_verilog -sv top.sv; hierarchy -top top; synth -top top",
        ]
        isolated = subprocess.run(confined, env=host_environment,
                                  capture_output=True, text=True, timeout=40)
        require(isolated.returncode == 0,
                "sandboxed synthesis failed after ABC override was cleared: " + isolated.stderr[-2000:])
        require(not marker.exists(), "host ABC override executed inside bubblewrap")
        require("ABC RESULTS" in isolated.stdout,
                "the packaged ABC path did not complete the synthesis positive control")

        print("yosys_version=" + version)
        print("yosys_sha256=" + digest)
        print("host_ABC_override_marker=PASS (yosys exit " + str(control.returncode) + ")")
        print("bwrap_synthesis_using_packaged_ABC=PASS")
        print("bwrap_host_ABC_override_marker=ABSENT")
        print("RESEARCH ONLY: one WSL Yosys build and ABC environment override; not Studio qualification.")


if __name__ == "__main__":
    main()
