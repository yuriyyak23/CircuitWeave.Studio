#!/usr/bin/env python3
"""Research-only WSL/bubblewrap boundary probe; this is not a Studio broker."""

from __future__ import annotations

import json
import fcntl
import os
import pathlib
import shutil
import socket
import subprocess
import sys
import tempfile
import time


def require(condition: bool, message: str) -> None:
    if not condition:
        raise RuntimeError(message)


def main() -> None:
    bubblewrap = shutil.which("bwrap")
    require(bubblewrap is not None, "bubblewrap (bwrap) is required")
    require(sys.platform.startswith("linux"), "run this probe inside WSL/Linux")
    windows_cmd = shutil.which("cmd.exe")
    wsl_interop = os.environ.get("WSL_INTEROP")
    require(windows_cmd is not None and os.path.isfile(windows_cmd),
            "host WSL Windows command positive control is unavailable")
    require(wsl_interop is not None and os.path.exists(wsl_interop),
            "host WSL interop socket positive control is unavailable")
    host_cmd = subprocess.run([windows_cmd, "/c", "exit", "0"],
                              capture_output=True, text=True, timeout=8)
    require(host_cmd.returncode == 0, "host WSL Windows command launch positive control failed")

    with tempfile.TemporaryDirectory(prefix="cw-wsl-bwrap-boundary-") as temporary:
        root = pathlib.Path(temporary)
        stage = root / "stage"
        outside = root / "outside"
        output = root / "output"
        stage.mkdir()
        outside.mkdir()
        output.mkdir()
        output.chmod(0o777)
        (stage / "allowed.txt").write_text("stage-only\n", encoding="utf-8")
        outside_file = outside / "forbidden.txt"
        outside_file.write_text("outside-stage\n", encoding="utf-8")
        (stage / "outside-link").symlink_to(outside_file)
        (stage / "parent-link").symlink_to("../../outside/forbidden.txt")
        config_file = outside / "tool-config.json"
        config_file.write_text('{"marker":"host-config"}\n', encoding="utf-8")
        inherited_secret = "outside-open-fd-" + os.urandom(12).hex()
        inherited_file = outside / "inherited-open-fd.txt"
        inherited_file.write_text(inherited_secret, encoding="utf-8")
        raw_inherited_fd = os.open(inherited_file, os.O_RDONLY)
        try:
            inherited_fd = fcntl.fcntl(raw_inherited_fd, fcntl.F_DUPFD, 128)
        finally:
            os.close(raw_inherited_fd)
        inherited_child = f"""import os
try:
    value = open('/proc/self/fd/{inherited_fd}', encoding='utf-8').read()
    print(value)
except OSError as error:
    print(type(error).__name__ + ':' + str(error.errno))
"""
        inherited_host = subprocess.run([sys.executable, "-c", inherited_child],
                                        capture_output=True, text=True, timeout=3,
                                        pass_fds=(inherited_fd,))
        require(inherited_host.returncode == 0 and inherited_host.stdout.strip() == inherited_secret,
                "host inherited-file-descriptor positive control failed")

        listener = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        listener.bind(("127.0.0.1", 0))
        listener.listen(2)
        address = listener.getsockname()
        listener.settimeout(2)

        # Positive control proves the same process can use the host loopback.
        with socket.create_connection(address, timeout=1) as client:
            accepted, _ = listener.accept()
            with accepted:
                client.sendall(b"P")
                require(accepted.recv(1) == b"P", "host loopback positive control failed")

        child = f"""import json, os, socket
import shutil, subprocess
result = {{
    "uid": os.getuid(),
    "cap_eff": next(line.split()[1] for line in open('/proc/self/status') if line.startswith('CapEff:')),
    "stage_read": open('/stage/allowed.txt').read().strip(),
    "mnt_c_visible": os.path.exists('/mnt/c'),
    "etc_passwd_visible": os.path.exists('/etc/passwd'),
    "outside_visible": os.path.exists({str(outside_file)!r}),
    "symlink_alias_visible": os.path.exists('/stage/outside-link'),
    "parent_alias_visible": os.path.exists('/stage/parent-link'),
    "config_env_visible": os.getenv('CW_PROBE_CONFIG_PATH') is not None,
    "user_config_visible": os.path.exists('/root/.config'),
    "wsl_interop_env_visible": os.getenv('WSL_INTEROP') is not None,
    "wsl_interop_socket_visible": os.path.exists({wsl_interop!r}),
    "wsl_interop_binfmt_visible": os.path.exists('/proc/sys/fs/binfmt_misc/WSLInterop'),
    "wsl_init_visible": os.path.exists('/init'),
    "wsl_mount_visible": os.path.exists('/mnt/wsl'),
    "wsl_run_visible": os.path.exists('/run/WSL'),
    "windows_cmd_path_visible": os.path.exists({windows_cmd!r}),
    "windows_cmd_on_path": shutil.which('cmd.exe') is not None,
}}
try:
    value = open('/proc/self/fd/{inherited_fd}', encoding='utf-8').read()
    result['inherited_fd'] = 'readable' if value == {inherited_secret!r} else 'different-content'
except OSError as error:
    result['inherited_fd'] = type(error).__name__ + ':' + str(error.errno)
try:
    launched = subprocess.run([{windows_cmd!r}, '/c', 'exit', '0'],
                              capture_output=True, text=True, timeout=3)
    result['windows_cmd_launch'] = 'exit:' + str(launched.returncode)
except OSError as error:
    result['windows_cmd_launch'] = type(error).__name__ + ':' + str(error.errno)
except subprocess.TimeoutExpired:
    result['windows_cmd_launch'] = 'TimeoutExpired'
try:
    open('/stage/allowed.txt', 'w').write('tampered')
    result['stage_write'] = 'allowed'
except OSError as error:
    result['stage_write'] = type(error).__name__
for key, path in [('symlink_alias_read', '/stage/outside-link'),
                  ('parent_alias_read', '/stage/parent-link')]:
    try:
        open(path).read()
        result[key] = 'read'
    except OSError as error:
        result[key] = type(error).__name__
try:
    connection = socket.create_connection(('127.0.0.1', {address[1]}), timeout=1)
    connection.sendall(b'x')
    result['network'] = 'connected'
    connection.close()
except OSError as error:
    result['network'] = type(error).__name__ + ':' + str(error.errno)
print(json.dumps(result, sort_keys=True))
"""
        command = [
            bubblewrap,
            "--unshare-all",
            "--unshare-user",
            "--die-with-parent",
            "--uid",
            "65534",
            "--gid",
            "65534",
            "--disable-userns",
            "--assert-userns-disabled",
            "--ro-bind",
            "/usr",
            "/usr",
            "--ro-bind",
            "/lib",
            "/lib",
            "--ro-bind",
            "/lib64",
            "/lib64",
            "--symlink",
            "/usr/bin",
            "/bin",
            "--ro-bind",
            str(stage),
            "/stage",
            "--proc",
            "/proc",
            "--dev",
            "/dev",
            "--tmpfs",
            "/tmp",
            "--chdir",
            "/tmp",
            "--clearenv",
            "--setenv",
            "PATH",
            "/usr/bin",
            sys.executable,
            "-c",
            child,
        ]

        # A host-positive daemonization control, followed by the same double-
        # fork/setsid/SIGHUP-ignoring grandchild inside a PID namespace.
        started = output / "grandchild-started"
        marker = output / "late-marker"
        daemon = """import os, signal, sys, time
pid = os.fork()
if pid == 0:
    os.setsid()
    grandchild = os.fork()
    if grandchild > 0:
        os._exit(0)
    signal.signal(signal.SIGHUP, signal.SIG_IGN)
    for fd in (0, 1, 2):
        try: os.close(fd)
        except OSError: pass
    open(sys.argv[1], 'w').write('started')
    time.sleep(float(sys.argv[3]))
    open(sys.argv[2], 'w').write('daemon-survived')
    os._exit(0)
os.waitpid(pid, 0)
deadline = time.monotonic() + 3
while not os.path.exists(sys.argv[1]) and time.monotonic() < deadline:
    time.sleep(0.01)
if not os.path.exists(sys.argv[1]):
    raise SystemExit('grandchild did not start')
print('double-fork-grandchild-started', flush=True)
"""
        positive = subprocess.run([sys.executable, "-c", daemon,
                                   str(started), str(marker), "1.25"],
                                  capture_output=True, text=True, timeout=3)
        require(positive.returncode == 0 and positive.stdout.strip() == "double-fork-grandchild-started",
                "host daemonization positive control failed: " + positive.stderr[-500:])
        time.sleep(1.5)
        require(started.is_file() and marker.read_text(encoding="utf-8") == "daemon-survived",
                "host double-fork grandchild did not write its delayed marker")
        started.unlink()
        marker.unlink()

        tree_child = daemon.replace("sys.argv[1]", "'/result/grandchild-started'") \
            .replace("sys.argv[2]", "'/result/late-marker'") \
            .replace("sys.argv[3]", "'1.25'")
        tree_command = command[:-1] + [tree_child]
        proc_mount = tree_command.index("--proc")
        tree_command[proc_mount:proc_mount] = ["--bind", str(output), "/result"]
        tree_result = subprocess.run(tree_command, capture_output=True, text=True, timeout=12)
        require(tree_result.returncode == 0, "bubblewrap descendant probe failed: " + tree_result.stderr[-1000:])
        require(tree_result.stdout.strip() == "double-fork-grandchild-started",
                "double-fork descendant start control was not observed")
        require(started.is_file(), "sandbox grandchild did not write its start marker")
        time.sleep(1.5)
        require(not marker.exists(), "double-fork sandbox grandchild wrote after namespace exit")
        started.unlink()

        probe_environment = os.environ.copy()
        probe_environment["CW_PROBE_CONFIG_PATH"] = str(config_file)
        require(pathlib.Path(probe_environment["CW_PROBE_CONFIG_PATH"]).read_text(encoding="utf-8").startswith('{'),
                "configuration visibility positive control failed")
        closed_fds_result = subprocess.run(command, capture_output=True, text=True, timeout=12,
                                           env=probe_environment)
        require(closed_fds_result.returncode == 0,
                "bubblewrap default-close-fds control failed: " + closed_fds_result.stderr[-1000:])
        closed_fds_observed = json.loads(closed_fds_result.stdout)
        require(closed_fds_observed["inherited_fd"] != "readable",
                "default close-fds control unexpectedly retained an outside descriptor")

        try:
            result = subprocess.run(command, capture_output=True, text=True, timeout=12,
                                    env=probe_environment, pass_fds=(inherited_fd,))
        finally:
            os.close(inherited_fd)
        require(result.returncode == 0, "bubblewrap failed: " + result.stderr[-1000:])
        require(not result.stderr, "unexpected bubblewrap stderr: " + result.stderr[-1000:])
        observed = json.loads(result.stdout)

        require(observed["uid"] == 65534, "sandbox uid was not dropped")
        require(observed["cap_eff"] == "0000000000000000", "sandbox retained effective capabilities")
        require(observed["stage_read"] == "stage-only", "stage positive read control failed")
        require(observed["stage_write"] != "allowed", "read-only stage accepted a write")
        require(not observed["mnt_c_visible"], "Windows C: mount remained visible")
        require(not observed["etc_passwd_visible"], "unbound host /etc remained visible")
        require(not observed["outside_visible"], "file outside stage remained visible")
        require(not observed["symlink_alias_visible"] and observed["symlink_alias_read"] != "read",
                "absolute symlink alias escaped the selected stage")
        require(not observed["parent_alias_visible"] and observed["parent_alias_read"] != "read",
                "parent traversal alias escaped the selected stage")
        require(not observed["config_env_visible"], "host tool configuration path leaked through the environment")
        require(not observed["user_config_visible"], "host user configuration directory remained visible")
        require(not observed["wsl_interop_env_visible"], "WSL_INTEROP environment leaked into sandbox")
        require(not observed["wsl_interop_socket_visible"], "host WSL interop socket remained visible")
        require(not observed["wsl_interop_binfmt_visible"], "WSL interop binfmt registration remained visible")
        require(not observed["wsl_init_visible"], "WSL init binary remained visible")
        require(not observed["wsl_mount_visible"] and not observed["wsl_run_visible"],
                "WSL mount/runtime integration directory remained visible")
        require(not observed["windows_cmd_path_visible"] and not observed["windows_cmd_on_path"],
                "Windows cmd.exe remained visible through mount or PATH")
        require(observed["windows_cmd_launch"].startswith("FileNotFoundError:2"),
                "sandbox unexpectedly launched Windows cmd.exe: " + observed["windows_cmd_launch"])
        require(observed["inherited_fd"] == "readable",
                "explicit descriptor-pass-through positive control did not reproduce")
        require(observed["network"] != "connected", "isolated process connected to host loopback")

        try:
            accepted, _ = listener.accept()
        except TimeoutError:
            pass
        else:
            accepted.close()
            raise RuntimeError("isolated process reached the host loopback listener")
        finally:
            listener.close()

        print("outer_loopback=PASS")
        print("host_wsl_windows_interop=PASS")
        print("host_inherited_open_fd_read=PASS")
        print("sandbox_default_close_fds=DENIED")
        print("sandbox_explicit_passed_fd=EXPOSED (caller must not pass unapproved descriptors)")
        print("host_double_fork_grandchild_write=PASS")
        print("sandbox_double_fork_grandchild_after_exit=DENIED")
        print("sandbox=" + json.dumps(observed, sort_keys=True))
        print("outside_aliases_and_host_config=DENIED")
        print("sandbox_wsl_interop=DENIED")
        print("outer_loopback_from_namespace=DENIED")
        print("RESEARCH ONLY: these WSL/bubblewrap cases are not tool or production-broker qualification.")


if __name__ == "__main__":
    main()
