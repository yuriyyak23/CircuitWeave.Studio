#!/usr/bin/env python3
"""Research-only check that Yosys cannot load an outside-stage plugin in bwrap."""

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


def bwrap_prefix(bwrap: str, stage: pathlib.Path, output: pathlib.Path) -> list[str]:
    return [
        bwrap, "--unshare-all", "--unshare-user", "--die-with-parent",
        "--uid", "65534", "--gid", "65534", "--disable-userns",
        "--assert-userns-disabled", "--ro-bind", "/usr", "/usr",
        "--ro-bind", "/lib", "/lib", "--ro-bind", "/lib64", "/lib64",
        "--symlink", "/usr/bin", "/bin", "--ro-bind", str(stage), "/stage",
        "--bind", str(output), "/out", "--proc", "/proc", "--dev", "/dev",
        "--tmpfs", "/tmp", "--chdir", "/stage", "--clearenv",
        "--setenv", "PATH", "/usr/bin",
    ]


def main() -> None:
    require(os.name == "posix", "run inside WSL/Linux")
    yosys = shutil.which("yosys")
    bwrap = shutil.which("bwrap")
    compiler = shutil.which("cc")
    require(yosys and bwrap and compiler, "Yosys, bubblewrap and C compiler are required")
    yosys_path = pathlib.Path(yosys).resolve()
    version = subprocess.check_output([yosys, "-V"], text=True).strip()
    digest = hashlib.sha256(yosys_path.read_bytes()).hexdigest().upper()

    with tempfile.TemporaryDirectory(prefix="cw-yosys-plugin-") as directory:
        root = pathlib.Path(directory)
        stage = root / "stage"
        output = root / "output"
        stage.mkdir()
        output.mkdir()
        plugin = root / "outside-plugin.so"
        source = root / "marker_plugin.c"
        source.write_text(
            "#include <stdio.h>\n#include <stdlib.h>\n"
            "__attribute__((constructor)) static void mark_loaded(void) {\n"
            " const char *p = getenv(\"CW_MARKER\"); if (!p) return;\n"
            " FILE *f = fopen(p, \"wb\"); if (f) { fputs(\"plugin-loaded\", f); fclose(f); }\n"
            "}\nvoid yosys_plugin_init(void) {}\n",
            encoding="ascii",
        )
        build = subprocess.run([compiler, "-shared", "-fPIC", str(source), "-o", str(plugin)],
                               capture_output=True, text=True, timeout=20)
        require(build.returncode == 0, "test plugin compilation failed: " + build.stderr[-1200:])

        host_marker = root / "host-marker"
        env = os.environ.copy()
        env["CW_MARKER"] = str(host_marker)
        host = subprocess.run([yosys, "-Q", "-p", f"plugin -i {plugin}"],
                              capture_output=True, text=True, timeout=20, env=env)
        require(host.returncode == 0 and host_marker.read_text(encoding="ascii") == "plugin-loaded",
                "host positive control did not load plugin: " + (host.stdout + host.stderr)[-1600:])

        # An explicit Yosys script is a code-execution hook. Keep it outside
        # stage and use a host marker control before testing its hidden path.
        hook = root / "outside-hook.ys"
        hook.write_text(f"plugin -i {plugin}\n", encoding="utf-8")
        hook_marker = root / "host-hook-marker"
        hook_env = os.environ.copy()
        hook_env["CW_MARKER"] = str(hook_marker)
        host_hook = subprocess.run([yosys, "-Q", "-s", str(hook)], cwd=stage,
                                   capture_output=True, text=True, timeout=20, env=hook_env)
        require(host_hook.returncode == 0 and
                hook_marker.read_text(encoding="ascii") == "plugin-loaded",
                "host explicit-script positive control did not load its plugin: " +
                (host_hook.stdout + host_hook.stderr)[-1600:])

        guest_marker = output / "guest-marker"
        guest_env = env.copy()
        guest_env["CW_MARKER"] = "/out/guest-marker"
        guest = subprocess.run(
            bwrap_prefix(bwrap, stage, output) +
            [yosys, "-Q", "-p", f"plugin -i {plugin}"],
            capture_output=True, text=True, timeout=20, env=guest_env,
        )
        combined = guest.stdout + guest.stderr
        require(guest.returncode != 0, "Yosys accepted a plugin hidden outside the sandbox mounts")
        require(not guest_marker.exists(), "outside-stage plugin constructor ran inside bubblewrap")
        require("outside-plugin.so" in combined,
                "Yosys failure did not identify the hidden plugin: " + combined[-1600:])

        hook_guest_marker = output / "hook-guest-marker"
        guest_hook_env = env.copy()
        guest_hook_env["CW_MARKER"] = "/out/hook-guest-marker"
        guest_hook = subprocess.run(
            bwrap_prefix(bwrap, stage, output) + [yosys, "-Q", "-s", str(hook)],
            cwd=stage, capture_output=True, text=True, timeout=20, env=guest_hook_env,
        )
        require(guest_hook.returncode != 0,
                "Yosys accepted an explicit script hidden outside the sandbox mounts")
        require(not hook_guest_marker.exists(), "outside-stage Yosys script/plugin ran inside bubblewrap")

        print("yosys_version=" + version)
        print("yosys_sha256=" + digest)
        print("host_plugin_constructor=OBSERVED")
        print("bwrap_outside_stage_plugin=DENIED")
        print("guest_plugin_marker=ABSENT")
        print("guest_exit=" + str(guest.returncode))
        print("host_explicit_script_plugin_hook=OBSERVED")
        print("bwrap_outside_stage_script=DENIED")
        print("hook_guest_marker=ABSENT")
        print("RESEARCH ONLY: one Yosys build and one explicit outside-stage script path; not Studio qualification.")


if __name__ == "__main__":
    main()
