#!/usr/bin/env python3
"""Research-only cancellation probe for real slang-server indexing in bwrap."""
from __future__ import annotations

import json
import os
import pathlib
import signal
import subprocess
import sys
import tempfile
import threading
import time

SERVER = "/var/tmp/cw-slang-server-v0.3.1/slang-server"
FILE_COUNT = 12000


def frame(value):
    body = json.dumps(value, separators=(",", ":")).encode()
    return b"Content-Length: " + str(len(body)).encode() + b"\r\n\r\n" + body


def descendants(parent_pid):
    found = set()
    todo = [parent_pid]
    while todo:
        current = todo.pop()
        children_path = pathlib.Path(f"/proc/{current}/task/{current}/children")
        try:
            pids = [int(x) for x in children_path.read_text().split()]
        except (FileNotFoundError, ProcessLookupError, PermissionError):
            continue
        for pid in pids:
            if pid not in found:
                found.add(pid)
                todo.append(pid)
    return found


def proc_state(pid):
    try:
        raw = pathlib.Path(f"/proc/{pid}/stat").read_text()
        return raw[raw.rfind(")") + 2]
    except (FileNotFoundError, ProcessLookupError, PermissionError):
        return None


def proc_command(pid):
    try:
        raw = pathlib.Path(f"/proc/{pid}/cmdline").read_bytes()
        return raw.replace(b"\0", b" ").decode("utf-8", "replace")
    except (FileNotFoundError, ProcessLookupError, PermissionError):
        return ""


def main():
    if not pathlib.Path(SERVER).is_file():
        raise SystemExit(f"missing research-only slang-server binary: {SERVER}")
    if not pathlib.Path("/usr/bin/bwrap").is_file():
        raise SystemExit("bubblewrap is unavailable")

    with tempfile.TemporaryDirectory(prefix="cw-slang-cancel-") as temp:
        stage = pathlib.Path(temp) / "stage"
        stage.mkdir()
        # Sufficient bounded parsing work to catch cancellation after server
        # startup has entered workspace indexing, without importing user files.
        for i in range(FILE_COUNT):
            (stage / f"module_{i:05d}.sv").write_text(
                f"module cw_cancel_{i:05d}; logic [7:0] value; endmodule\n")
        print(f"stage_synthetic_sv_files={FILE_COUNT}")

        command = ["/usr/bin/bwrap", "--die-with-parent", "--new-session",
                   "--unshare-user", "--uid", "65534", "--gid", "65534",
                   "--cap-drop", "ALL", "--unshare-pid", "--unshare-net",
                   "--disable-userns", "--ro-bind", "/usr", "/usr",
                   "--ro-bind", "/lib", "/lib", "--ro-bind", "/lib64", "/lib64",
                   "--proc", "/proc", "--dev", "/dev", "--tmpfs", "/tmp",
                   "--ro-bind", SERVER, "/slang-server", "--ro-bind", str(stage), "/stage",
                   "--chdir", "/stage", "--clearenv", "--setenv", "PATH", "/usr/bin:/bin",
                   "--setenv", "HOME", "/tmp", "/slang-server"]
        proc = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                stderr=subprocess.PIPE, bufsize=0)
        stderr_lines = []
        stderr_condition = threading.Condition()

        def read_stderr():
            for raw in iter(proc.stderr.readline, b""):
                with stderr_condition:
                    stderr_lines.append(raw.decode("utf-8", "replace").rstrip())
                    stderr_condition.notify_all()

        def drain_stdout():
            while proc.stdout.read(65536):
                pass

        err_thread = threading.Thread(target=read_stderr, daemon=True)
        out_thread = threading.Thread(target=drain_stdout, daemon=True)
        err_thread.start()
        out_thread.start()
        initialize = {"jsonrpc": "2.0", "id": 1, "method": "initialize",
                      "params": {"processId": None, "rootUri": "file:///stage",
                                 "capabilities": {"general": {"positionEncodings": ["utf-16"]}},
                                 "workspaceFolders": None}}
        proc.stdin.write(frame(initialize))
        proc.stdin.flush()

        deadline = time.monotonic() + 20
        saw_indexing = False
        while time.monotonic() < deadline:
            with stderr_condition:
                combined = "\n".join(stderr_lines)
                indexing_line = any(line.startswith("INFO: Indexing ") and " files" in line
                                    for line in stderr_lines)
                indexing_complete = "Indexing complete:" in combined
                if ("Server started with pid:" in combined and indexing_line and
                        not indexing_complete):
                    saw_indexing = True
                    break
                stderr_condition.wait(timeout=0.05)
            if proc.poll() is not None:
                break
        if not saw_indexing:
            proc.kill()
            proc.wait(timeout=3)
            raise RuntimeError("Slang did not reach active workspace indexing before timeout; logs: " +
                               "\n".join(stderr_lines[-20:]))

        pids = descendants(proc.pid)
        active = sorted(pid for pid in pids if proc_state(pid) not in (None, "Z"))
        if not active:
            proc.kill()
            proc.wait(timeout=3)
            raise RuntimeError("no active host-visible sandbox child at cancellation barrier")
        active_commands = {pid: proc_command(pid) for pid in active}
        if not any("slang-server" in value for value in active_commands.values()):
            proc.kill()
            proc.wait(timeout=3)
            raise RuntimeError("the active indexing server was not visible in the host process tree: " +
                               repr(active_commands))
        print("server_active_workspace_indexing=OBSERVED")
        print("active_host_processes=" + json.dumps(active_commands, sort_keys=True))

        proc.send_signal(signal.SIGTERM)
        try:
            exit_code = proc.wait(timeout=5)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait(timeout=3)
            raise RuntimeError("bubblewrap ignored cancellation; required SIGKILL escalation")
        try:
            proc.stdin.close()
        except OSError:
            pass

        deadline = time.monotonic() + 3
        survivors = []
        while time.monotonic() < deadline:
            survivors = [pid for pid in pids if proc_state(pid) not in (None, "Z")]
            if not survivors:
                break
            time.sleep(0.05)
        if survivors:
            raise RuntimeError("live sandbox descendants remained after cancellation: " + repr(survivors))
        err_thread.join(timeout=1)
        out_thread.join(timeout=1)
        print(f"cancel_signal=SIGTERM bwrap_exit={exit_code}")
        print("live_descendants_after_cancel=0")
        print("scope=real slang-server indexing 12000 synthetic files, WSL/bubblewrap only; research evidence")


if __name__ == "__main__":
    main()
