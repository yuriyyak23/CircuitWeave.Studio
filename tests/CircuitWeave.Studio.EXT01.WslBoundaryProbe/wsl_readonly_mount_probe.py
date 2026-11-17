#!/usr/bin/env python3
"""Probe whether a live WSL read-only mount blocks both guest and Windows writers.

Research fixture only. Run as WSL root with bubblewrap and Windows interop
available. It stages synthetic bytes in a disposable WSL ext4 directory, never
launches an EDA executable, and removes the directory/mount on exit.
"""
from __future__ import annotations

import base64
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time


def require(condition: bool, message: str) -> None:
    if not condition:
        raise RuntimeError(message)


def run(command: list[str], **kwargs: object) -> subprocess.CompletedProcess[str]:
    return subprocess.run(command, text=True, encoding="utf-8", errors="replace",
                          capture_output=True, check=False, **kwargs)


def powershell_write(path: str, contents: str) -> subprocess.CompletedProcess[str]:
    script = (
        "$ErrorActionPreference='Stop'; try { "
        f"Set-Content -LiteralPath '{path.replace(chr(39), chr(39) * 2)}' "
        f"-Value '{contents}' -NoNewline -ErrorAction Stop; exit 17 "
        "} catch { exit 0 }"
    )
    encoded = base64.b64encode(script.encode("utf-16le")).decode("ascii")
    return run(["powershell.exe", "-NoProfile", "-NonInteractive", "-EncodedCommand", encoded])


def unc_path(path: Path) -> str:
    distro = os.environ.get("WSL_DISTRO_NAME", "")
    require(bool(distro), "WSL_DISTRO_NAME is missing")
    return "\\\\wsl.localhost\\" + distro + "\\" + str(path).lstrip("/").replace("/", "\\")


def main() -> None:
    require(os.name == "posix" and os.geteuid() == 0, "run as root inside WSL")
    bwrap = shutil.which("bwrap")
    require(bwrap is not None, "bubblewrap is required")
    require(shutil.which("powershell.exe") is not None, "Windows PowerShell interop is required")

    temporary = Path(tempfile.mkdtemp(prefix="cw-wsl-ro-mount-", dir="/var/tmp"))
    temporary.chmod(0o755)
    stage = temporary / "stage"
    control = temporary / "control"
    stage.mkdir(mode=0o755)
    control.mkdir(mode=0o777)
    control.chmod(0o777)
    source = stage / "source.sv"
    expected = "module before_mutation; endmodule\n"
    source.write_text(expected, encoding="ascii")
    source.chmod(0o644)
    reader = stage / "reader.py"
    reader.write_text(
        "import pathlib, time\n"
        "p = pathlib.Path('/stage/source.sv')\n"
        "control = pathlib.Path('/control')\n"
        "print('BEFORE=' + p.read_text().strip(), flush=True)\n"
        "try:\n"
        "    p.write_text('guest-write\\\\n')\n"
        "    print('GUEST_WRITE=UNEXPECTED_SUCCESS', flush=True)\n"
        "except OSError:\n"
        "    print('GUEST_WRITE=BLOCKED', flush=True)\n"
        "(control / 'ready').write_text('ready')\n"
        "deadline = time.monotonic() + 12\n"
        "while not (control / 'release').exists() and time.monotonic() < deadline:\n"
        "    time.sleep(.01)\n"
        "if not (control / 'release').exists(): raise SystemExit('host release timed out')\n"
        "print('AFTER=' + p.read_text().strip(), flush=True)\n",
        encoding="ascii",
    )
    mount_held = False
    process: subprocess.Popen[str] | None = None
    try:
        # A self-bind makes the stage's single visible path read-only while the
        # owning WSL process keeps this mount alive.
        result = run(["mount", "--bind", str(stage), str(stage)])
        require(result.returncode == 0, "bind mount failed: " + result.stderr[-800:])
        mount_held = True
        result = run(["mount", "-o", "remount,bind,ro", str(stage)])
        require(result.returncode == 0, "read-only remount failed: " + result.stderr[-800:])
        result = run(["findmnt", "-no", "OPTIONS", str(stage)])
        require(result.returncode == 0 and "ro" in result.stdout.split(","),
                "stage mount is not read-only: " + result.stdout.strip())

        # Positive control: confirm Windows interop can write to a normal file
        # in this same temporary tree before asserting the protected path denies it.
        positive = temporary / "host-positive.txt"
        positive.write_text("before\n", encoding="ascii")
        positive.chmod(0o666)
        host_positive = powershell_write(unc_path(positive), "host-positive")
        require(host_positive.returncode == 17 and positive.read_text(encoding="utf-8-sig").strip() == "host-positive",
                "Windows host writer positive control failed (rc=" + str(host_positive.returncode) + "): " +
                host_positive.stdout[-400:] + host_positive.stderr[-800:])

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
        require((control / "ready").exists(), "sandbox did not reach the host-write barrier")

        host_write = powershell_write(unc_path(source), "host-write-attempt")
        require(host_write.returncode == 0, "Windows host was not denied stage write (rc=" +
                str(host_write.returncode) + "): " + host_write.stderr[-800:])
        require(source.read_text(encoding="ascii") == expected,
                "Windows host write changed the read-only stage")
        (control / "release").write_text("go", encoding="ascii")
        stdout, stderr = process.communicate(timeout=10)
        require(process.returncode == 0 and not stderr,
                "bubblewrap reader failed: " + stderr[-800:])
        require("GUEST_WRITE=BLOCKED" in stdout and "GUEST_WRITE=UNEXPECTED_SUCCESS" not in stdout,
                "guest write was not denied")
        require("AFTER=" + expected.strip() in stdout,
                "sandbox did not read the original bytes after concurrent host write")

        print("host_writer_positive_control=PASS")
        print("host_write_via_wsl_unc=BLOCKED")
        print("bubblewrap_guest_write=BLOCKED")
        print("guest_read_after_host_attempt=UNCHANGED")
        print("result=PASS (synthetic WSL feasibility probe only)")
    finally:
        if process is not None and process.poll() is None:
            process.kill()
            process.wait(timeout=5)
        if mount_held:
            run(["umount", str(stage)])
        shutil.rmtree(temporary, ignore_errors=False)


if __name__ == "__main__":
    main()
