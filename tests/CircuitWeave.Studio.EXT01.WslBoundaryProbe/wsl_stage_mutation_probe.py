#!/usr/bin/env python3
"""Demonstrate host mutation visibility through a read-only bwrap bind."""
from __future__ import annotations

import pathlib
import shutil
import subprocess
import sys
import tempfile
import time


def require(value: bool, message: str) -> None:
    if not value:
        raise RuntimeError(message)


def main() -> None:
    bwrap = shutil.which("bwrap")
    require(bwrap is not None and sys.platform.startswith("linux"),
            "run inside WSL/Linux with bubblewrap installed")
    with tempfile.TemporaryDirectory(prefix="cw-stage-mutation-") as temporary:
        root = pathlib.Path(temporary)
        stage = root / "stage"
        control = root / "control"
        stage.mkdir()
        control.mkdir()
        control.chmod(0o777)
        (stage / "source.sv").write_text("module before_mutation; endmodule\n")
        reader = stage / "reader.py"
        reader.write_text(
            "import pathlib, time\n"
            "control = pathlib.Path('/control')\n"
            "(control / 'ready').write_text('ready')\n"
            "deadline = time.monotonic() + 8\n"
            "while not (control / 'release').exists() and time.monotonic() < deadline:\n"
            "    time.sleep(.01)\n"
            "if not (control / 'release').exists(): raise SystemExit('host release timed out')\n"
            "print(pathlib.Path('/stage/source.sv').read_text().strip())\n"
        )
        command = [bwrap, "--unshare-all", "--unshare-user", "--die-with-parent",
                   "--uid", "65534", "--gid", "65534", "--disable-userns",
                   "--assert-userns-disabled", "--ro-bind", "/usr", "/usr",
                   "--ro-bind", "/lib", "/lib", "--ro-bind", "/lib64", "/lib64",
                   "--symlink", "/usr/bin", "/bin", "--ro-bind", str(stage), "/stage",
                   "--bind", str(control), "/control", "--proc", "/proc", "--dev", "/dev",
                   "--tmpfs", "/tmp", "--chdir", "/tmp", "--clearenv", "--setenv", "PATH",
                   "/usr/bin", "/usr/bin/python3", "/stage/reader.py"]
        process = subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        deadline = time.monotonic() + 10
        while not (control / "ready").exists() and process.poll() is None and time.monotonic() < deadline:
            time.sleep(.01)
        require((control / "ready").exists(), "sandbox did not reach the mutation barrier")
        source = stage / "source.sv"
        source.write_text("module after_host_mutation; endmodule\n")
        (control / "release").write_text("go")
        stdout, stderr = process.communicate(timeout=10)
        require(process.returncode == 0 and not stderr,
                "sandbox reader failed: " + stderr[-1000:])
        require(stdout.strip() == "module after_host_mutation; endmodule",
                "read-only bind did not expose host-side mutation as expected")
        print("guest_stage_write=denied (read-only bind)")
        print("host_stage_write=allowed")
        print("guest_read_after_host_mutation=OBSERVED")
        print("result=RO_BIND_IS_NOT_A_HOST_IMMUTABLE_SNAPSHOT")
        print("scope=WSL bubblewrap control; not the Studio broker")


if __name__ == "__main__":
    main()
