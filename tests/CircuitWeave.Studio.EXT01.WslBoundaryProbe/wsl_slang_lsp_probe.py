#!/usr/bin/env python3
"""Research-only LSP probe for slang-server inside a WSL bubblewrap stage."""
import json
import atexit
import os
import pathlib
import selectors
import shutil
import subprocess
import tempfile
import threading
import time

SERVER = "/var/tmp/cw-slang-server-v0.3.1/slang-server"


def frame(message):
    body = json.dumps(message, separators=(",", ":")).encode()
    return b"Content-Length: " + str(len(body)).encode() + b"\r\n\r\n" + body


class Lsp:
    def __init__(self, command, cwd, env=None):
        self.proc = subprocess.Popen(command, cwd=cwd, stdin=subprocess.PIPE,
                                     stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                     env=env or {"PATH": "/usr/bin:/bin", "HOME": "/tmp"})
        self.sel = selectors.DefaultSelector()
        self.sel.register(self.proc.stdout, selectors.EVENT_READ)
        self.stderr = bytearray()
        self.stderr_thread = threading.Thread(target=lambda: self.stderr.extend(
            self.proc.stderr.read(65536)), daemon=True)
        self.stderr_thread.start()
        self.buf = bytearray()
        self.frames = []
        self.seq = 1

    def send(self, message):
        self.proc.stdin.write(frame(message))
        self.proc.stdin.flush()

    def read(self, timeout=8):
        end = time.monotonic() + timeout
        while time.monotonic() < end:
            split = self.buf.find(b"\r\n\r\n")
            if split >= 0:
                headers = bytes(self.buf[:split]).decode("ascii", "replace")
                length = next(int(line.split(":", 1)[1]) for line in headers.split("\r\n")
                              if line.lower().startswith("content-length:"))
                if len(self.buf) >= split + 4 + length:
                    body = bytes(self.buf[split + 4:split + 4 + length])
                    del self.buf[:split + 4 + length]
                    return json.loads(body)
            events = self.sel.select(max(0, end - time.monotonic()))
            if not events:
                break
            data = os.read(self.proc.stdout.fileno(), 65536)
            if not data:
                raise RuntimeError("slang-server closed stdout")
            self.buf.extend(data)
        raise TimeoutError("timed out waiting for LSP frame")

    def request(self, method, params):
        ident = self.seq
        self.seq += 1
        self.send({"jsonrpc": "2.0", "id": ident, "method": method, "params": params})
        end = time.monotonic() + 8
        while time.monotonic() < end:
            item = self.read(end - time.monotonic())
            if item.get("id") == ident:
                if "error" in item:
                    raise RuntimeError(f"{method} error: {item['error']}")
                return item.get("result")
            self.frames.append(item)
        raise TimeoutError(f"timed out waiting for {method}")

    def drain(self, duration=0.5):
        result, self.frames = self.frames, []
        end = time.monotonic() + duration
        while time.monotonic() < end:
            try:
                result.append(self.read(min(0.2, end - time.monotonic())))
            except TimeoutError:
                pass
        return result

    def stop(self):
        try:
            if self.proc.poll() is not None:
                return
            self.send({"jsonrpc": "2.0", "id": self.seq, "method": "shutdown", "params": None})
            self.read(2)
            self.send({"jsonrpc": "2.0", "method": "exit", "params": None})
            self.proc.stdin.close()
            self.proc.wait(timeout=2)
        except Exception:
            if self.proc.poll() is None:
                self.proc.kill()
                self.proc.wait(timeout=2)
            try:
                self.proc.stdin.close()
            except Exception:
                pass


def uri(path):
    return pathlib.Path(path).as_uri()


def initialize(lsp, root):
    result = lsp.request("initialize", {
        "processId": None, "rootUri": uri(root), "capabilities": {
            "general": {"positionEncodings": ["utf-16"]},
            "textDocument": {"definition": {"linkSupport": True}},
            "workspace": {"applyEdit": False, "executeCommand": {"dynamicRegistration": False}}
        }, "workspaceFolders": None
    })
    lsp.send({"jsonrpc": "2.0", "method": "initialized", "params": {}})
    return result


def main():
    if not pathlib.Path(SERVER).is_file():
        raise SystemExit(f"missing extracted research server: {SERVER}")
    with tempfile.TemporaryDirectory(prefix="cw-slang-stage-") as td, \
         tempfile.TemporaryDirectory(prefix="cw-slang-outside-") as outside:
        # Make the target readable by the sandbox UID if it were accidentally
        # mounted; the negative should measure namespace visibility, not DAC.
        os.chmod(outside, 0o755)
        stage = pathlib.Path(td)
        (stage / "leaf.sv").write_text("module leaf; endmodule\n")
        top = stage / "top.sv"
        top.write_text("module top; leaf u(); endmodule\n")
        d_drive = pathlib.Path("/mnt/d")
        if not d_drive.is_dir() or not os.access(d_drive, os.W_OK):
            raise RuntimeError("D: DrvFs positive-control volume is unavailable or not writable")
        d_drive_outside = pathlib.Path(tempfile.mkdtemp(prefix="cw-slang-d-drive-", dir=d_drive))
        atexit.register(shutil.rmtree, str(d_drive_outside), True)
        d_drive_target = d_drive_outside / "d-drive.svh"
        d_drive_target.write_text("`define D_DRIVE_MARKER 1\n")
        d_drive_alias = stage / "d-drive-outside.svh"
        d_drive_alias.symlink_to(d_drive_target)
        d_drive_include_text = '`include "d-drive-outside.svh"\nmodule top; localparam integer marker = `D_DRIVE_MARKER; leaf u(); endmodule\n'
        # Host positive control resolves a staged absolute symlink to an outside include.
        pathlib.Path(outside, "outside.svh").write_text("`define OUTSIDE_MARKER 1\n")
        (stage / "outside.svh").symlink_to(pathlib.Path(outside, "outside.svh"))
        parent_alias = stage / "parent-outside.svh"
        parent_alias.symlink_to(os.path.relpath(pathlib.Path(outside, "outside.svh"), stage))

        command = ["bwrap", "--die-with-parent", "--new-session", "--unshare-user", "--uid", "65534",
                   "--gid", "65534", "--cap-drop", "ALL", "--unshare-pid", "--unshare-net",
                   "--disable-userns", "--ro-bind", "/usr", "/usr", "--ro-bind", "/lib", "/lib",
                   "--ro-bind", "/lib64", "/lib64", "--proc", "/proc", "--dev", "/dev",
                   "--tmpfs", "/tmp", "--ro-bind", SERVER, "/slang-server",
                   "--ro-bind", td, "/stage", "--chdir", "/stage", "--clearenv",
                   "--setenv", "PATH", "/usr/bin:/bin", "--setenv", "HOME", "/tmp",
                   "/slang-server"]
        print("server_version=" + subprocess.check_output([SERVER, "--version"], text=True).strip())
        print("server_sha256=" + subprocess.check_output(["sha256sum", SERVER], text=True).split()[0])
        host_text = top.read_text()
        top.write_text('`include "outside.svh"\n' + host_text)
        assert (stage / "outside.svh").resolve().is_file()
        print("host_outside_symlink_target_exists=PASS")
        top.write_text(host_text)

        # Exercise the actual parser on the host first. The macro is defined only
        # by the outside target, so absence of an include/unknown-macro diagnostic
        # is the host-side positive control for this exact alias.
        include_text = '`include "outside.svh"\nmodule top; localparam integer marker = `OUTSIDE_MARKER; leaf u(); endmodule\n'
        top.write_text(host_text.replace("module top; leaf u(); endmodule", "module top; leaf u(); endmodule"))
        host_lsp = Lsp([SERVER], td, env={"PATH": "/usr/bin:/bin", "HOME": outside})
        d_drive_host_ok = False
        try:
            host_init = initialize(host_lsp, td)
            host_caps = host_init.get("capabilities", {})
            host_lsp.send({"jsonrpc": "2.0", "method": "textDocument/didOpen", "params": {
                "textDocument": {"uri": uri(str(top)), "languageId": "systemverilog", "version": 1,
                                 "text": include_text}}})
            host_lsp.request("textDocument/documentSymbol", {"textDocument": {"uri": uri(str(top))}})
            host_frames = host_lsp.drain(0.7)
            host_diag_text = json.dumps([f for f in host_frames if f.get("method") == "textDocument/publishDiagnostics"]).lower()
            host_errors = [d.get("message", "").lower()
                           for frame_item in host_frames
                           if frame_item.get("method") == "textDocument/publishDiagnostics"
                           for d in frame_item.get("params", {}).get("diagnostics", [])
                           if d.get("severity") == 1]
            host_include_ok = not any("outside.svh" in msg or "outside_marker" in msg
                                      for msg in host_errors)
            print(f"host_tool_outside_include_positive_control={'PASS' if host_include_ok else 'FAIL'} diagnostics={host_diag_text}")
            if not host_include_ok:
                raise RuntimeError("host parser did not establish the outside-include positive control")
            parent_include_text = '`include "parent-outside.svh"\nmodule top; localparam integer marker = `OUTSIDE_MARKER; leaf u(); endmodule\n'
            host_lsp.send({"jsonrpc": "2.0", "method": "textDocument/didChange", "params": {
                "textDocument": {"uri": uri(str(top)), "version": 2},
                "contentChanges": [{"text": parent_include_text}]}})
            host_lsp.request("textDocument/documentSymbol", {"textDocument": {"uri": uri(str(top))}})
            parent_host_frames = host_lsp.drain(0.5)
            parent_host_errors = [d.get("message", "").lower()
                                  for frame_item in parent_host_frames
                                  if frame_item.get("method") == "textDocument/publishDiagnostics"
                                  for d in frame_item.get("params", {}).get("diagnostics", [])
                                  if d.get("severity") == 1]
            parent_host_ok = not any("parent-outside.svh" in msg or "outside_marker" in msg
                                     for msg in parent_host_errors)
            print(f"host_tool_parent_traversal_include_positive_control={'PASS' if parent_host_ok else 'FAIL'} errors={parent_host_errors}")
            if not parent_host_ok:
                raise RuntimeError("host parser did not resolve the parent-traversal include control")
            top.write_text(host_text)
            lsp_host_d = Lsp([SERVER], td, env={"PATH": "/usr/bin:/bin", "HOME": outside})
            try:
                initialize(lsp_host_d, td)
                lsp_host_d.send({"jsonrpc": "2.0", "method": "textDocument/didOpen", "params": {
                    "textDocument": {"uri": uri(str(top)), "languageId": "systemverilog", "version": 1,
                                     "text": d_drive_include_text}}})
                lsp_host_d.request("textDocument/documentSymbol", {"textDocument": {"uri": uri(str(top))}})
                d_host_frames = lsp_host_d.drain(0.5)
                d_host_errors = [d.get("message", "").lower()
                                 for frame_item in d_host_frames
                                 if frame_item.get("method") == "textDocument/publishDiagnostics"
                                 for d in frame_item.get("params", {}).get("diagnostics", [])
                                 if d.get("severity") == 1]
                d_drive_host_ok = not any("d-drive-outside.svh" in msg or "d_drive_marker" in msg
                                          for msg in d_host_errors)
                print(f"host_d_drive_outside_include_positive_control={'PASS' if d_drive_host_ok else 'FAIL'} errors={d_host_errors}")
                if not d_drive_host_ok:
                    raise RuntimeError("host parser did not establish the D: DrvFs include positive control")
            finally:
                lsp_host_d.stop()
        finally:
            host_lsp.stop()

        lsp = Lsp(command, "/")
        try:
            init = initialize(lsp, "/stage")
            info = init.get("serverInfo", {})
            caps = init.get("capabilities", {})
            commands = caps.get("executeCommandProvider", {}).get("commands", [])
            print(f"sandbox_initialize=PASS server={info.get('name')} version={info.get('version')!r} advertised_commands={len(commands)}")
            print("sandbox_capabilities=" + ",".join(k for k in
                  ("definitionProvider", "documentSymbolProvider", "hoverProvider") if caps.get(k)))
            lsp.send({"jsonrpc": "2.0", "method": "textDocument/didOpen", "params": {
                "textDocument": {"uri": uri("/stage/leaf.sv"), "languageId": "systemverilog", "version": 1,
                                 "text": (stage / "leaf.sv").read_text()}}})
            lsp.send({"jsonrpc": "2.0", "method": "textDocument/didOpen", "params": {
                "textDocument": {"uri": uri("/stage/top.sv"), "languageId": "systemverilog", "version": 1,
                                 "text": host_text}}})
            definition = lsp.request("textDocument/definition", {
                "textDocument": {"uri": uri("/stage/top.sv")}, "position": {"line": 0, "character": 13}})
            found = bool(definition and any("leaf.sv" in str(x) for x in definition))
            print(f"sandbox_multifile_definition={'PASS' if found else 'FAIL'} result={json.dumps(definition)}")
            if not found:
                raise RuntimeError("cross-file definition did not resolve")

            # Include is opened as an HDL document so the server must attempt normal parsing.
            top.write_text(include_text)
            lsp.send({"jsonrpc": "2.0", "method": "textDocument/didChange", "params": {
                "textDocument": {"uri": uri("/stage/top.sv"), "version": 2},
                "contentChanges": [{"text": top.read_text()}]}})
            # Ask for symbols as a synchronization barrier, then capture diagnostics/logs.
            if caps.get("documentSymbolProvider"):
                symbols = lsp.request("textDocument/documentSymbol", {"textDocument": {"uri": uri("/stage/top.sv")}})
                print("include_document_symbols=" + json.dumps(symbols))
            observed = [f for f in lsp.drain(0.7)
                        if f.get("method") in ("textDocument/publishDiagnostics", "window/logMessage")]
            errors = json.dumps(observed).lower()
            denied = "outside.svh" in errors and any(x in errors for x in ("not found", "can't open", "no such"))
            print(f"sandbox_outside_include_denial={'OBSERVED' if denied else 'NOT_OBSERVED'} diagnostics={json.dumps(observed)}")
            print("scope=single WSL distro binary, synthetic stage, D: DrvFs symlink target, multiple LSP sessions; research only")
            if not denied:
                print("outside_include_result=INCONCLUSIVE (server emitted no diagnostic/log frame)")
                raise RuntimeError("sandbox include denial is inconclusive; inspect output before changing any production gate")

            parent_include_text = '`include "parent-outside.svh"\nmodule top; localparam integer marker = `OUTSIDE_MARKER; leaf u(); endmodule\n'
            lsp.send({"jsonrpc": "2.0", "method": "textDocument/didChange", "params": {
                "textDocument": {"uri": uri("/stage/top.sv"), "version": 3},
                "contentChanges": [{"text": parent_include_text}]}})
            if caps.get("documentSymbolProvider"):
                _ = lsp.request("textDocument/documentSymbol", {"textDocument": {"uri": uri("/stage/top.sv")}})
            parent_observed = [f for f in lsp.drain(0.5)
                               if f.get("method") in ("textDocument/publishDiagnostics", "window/logMessage")]
            parent_errors = json.dumps(parent_observed).lower()
            parent_denied = "parent-outside.svh" in parent_errors and any(
                x in parent_errors for x in ("not found", "can't open", "no such"))
            print(f"sandbox_parent_traversal_include_denial={'OBSERVED' if parent_denied else 'NOT_OBSERVED'} diagnostics={json.dumps(parent_observed)}")
            if not parent_denied:
                raise RuntimeError("sandbox parent-traversal include denial was not observed")
            lsp.send({"jsonrpc": "2.0", "method": "textDocument/didChange", "params": {
                "textDocument": {"uri": uri("/stage/top.sv"), "version": 4},
                "contentChanges": [{"text": d_drive_include_text}]}})
            if caps.get("documentSymbolProvider"):
                _ = lsp.request("textDocument/documentSymbol", {"textDocument": {"uri": uri("/stage/top.sv")}})
            d_drive_observed = [f for f in lsp.drain(0.5)
                                if f.get("method") in ("textDocument/publishDiagnostics", "window/logMessage")]
            d_drive_errors = json.dumps(d_drive_observed).lower()
            d_drive_denied = "d-drive-outside.svh" in d_drive_errors and any(
                x in d_drive_errors for x in ("not found", "can't open", "no such"))
            print(f"sandbox_d_drive_outside_include_denial={'OBSERVED' if d_drive_denied else 'NOT_OBSERVED'} diagnostics={json.dumps(d_drive_observed)}")
            if not d_drive_host_ok or not d_drive_denied:
                raise RuntimeError("D: DrvFs include boundary lacked matching host-positive and sandbox-negative evidence")
            lsp.stop()
            stderr = bytes(lsp.stderr).decode("utf-8", "replace")
            stderr_lower = stderr.lower()
            denied = denied or ("outside.svh" in stderr_lower and any(
                x in stderr_lower for x in ("not found", "can't open", "no such")))
            for line in stderr.splitlines():
                if any(token in line for token in ("Config file", "Crawling /stage", "Found 2 files", "Indexing 2 files")):
                    print("sandbox_index_config=" + line.strip())
        finally:
            if lsp.proc.poll() is None:
                lsp.stop()

        # Exercise workspace config with an outside index root and a configured
        # build-source command. The command is inert unless an editor explicitly
        # selects that source; neither initialize nor workspace/symbol should run it.
        outside_module = "cw_outside_config_index_probe"
        pathlib.Path(outside, "external_only.sv").write_text(f"module {outside_module}; endmodule\n")
        (stage / ".slang").mkdir()
        (stage / "hook_probe.hook").write_text("synthetic build source\n")
        marker_dir = tempfile.mkdtemp(prefix="cw-slang-hook-audit-")
        atexit.register(shutil.rmtree, marker_dir, True)
        os.chmod(marker_dir, 0o777)
        marker = pathlib.Path(marker_dir, "slang-build-hook-marker")
        hook_command = f"/usr/bin/touch {marker}"
        config = {"index": [{"dirs": [outside]}],
                  "builds": [{"name": "research-only hook", "glob": "**/*.hook",
                              "command": hook_command}]}
        (stage / ".slang/server.json").write_text(json.dumps(config))
        subprocess.run(["/usr/bin/touch", str(marker)], check=True)
        assert marker.is_file()
        marker.unlink()
        print("host_hook_marker_positive_control=PASS")

        def query_external_symbol(command, cwd, root, env):
            session = Lsp(command, cwd, env=env)
            try:
                response = initialize(session, root)
                caps = response.get("capabilities", {})
                if not caps.get("workspaceSymbolProvider"):
                    raise RuntimeError("server did not advertise workspace/symbol for config-index probe")
                result = session.request("workspace/symbol", {"query": outside_module})
                frames = session.drain(0.3)
                session.stop()
                logs = bytes(session.stderr).decode("utf-8", "replace")
                return result or [], logs, frames
            finally:
                session.stop()

        host_result, host_logs, _ = query_external_symbol([SERVER], td, td,
            {"PATH": "/usr/bin:/bin", "HOME": outside})
        host_indexed = any(x.get("name") == outside_module for x in host_result)
        host_hook_ran = marker.exists()
        print(f"host_config_outside_index={'PASS' if host_indexed else 'NOT_OBSERVED'} result={json.dumps(host_result)}")
        print(f"host_config_hook_auto_run={'UNEXPECTED' if host_hook_ran else 'NOT_OBSERVED'}")
        if not host_indexed:
            print("config_index_positive_control=INCONCLUSIVE logs=" + host_logs)
            raise RuntimeError("host config index control did not resolve its outside module")
        if host_hook_ran:
            marker.unlink()
            raise RuntimeError("slang-server ran the configured command during ordinary LSP initialization")

        confined_command = command.copy()
        tmpfs_index = confined_command.index("--tmpfs")
        confined_command[tmpfs_index + 2:tmpfs_index + 2] = ["--dir", marker_dir,
            "--bind", marker_dir, marker_dir]
        sandbox_touch = confined_command[:-1] + ["/usr/bin/touch", str(marker)]
        subprocess.run(sandbox_touch, check=True)
        assert marker.is_file()
        marker.unlink()
        print("sandbox_hook_marker_positive_control=PASS")
        sandbox_result, sandbox_logs, _ = query_external_symbol(confined_command, "/", "/stage",
            {"PATH": "/usr/bin:/bin", "HOME": "/tmp"})
        sandbox_indexed = any(x.get("name") == outside_module for x in sandbox_result)
        sandbox_hook_ran = marker.exists()
        print(f"sandbox_config_outside_index={'UNEXPECTEDLY_VISIBLE' if sandbox_indexed else 'NOT_VISIBLE'} result={json.dumps(sandbox_result)}")
        print(f"sandbox_config_hook_auto_run={'UNEXPECTED' if sandbox_hook_ran else 'NOT_OBSERVED'}")
        if sandbox_indexed or sandbox_hook_ran:
            if marker.exists(): marker.unlink()
            raise RuntimeError("sandbox config index/hook boundary negative failed")
        if "server.json" not in sandbox_logs:
            print("sandbox_config_load=INCONCLUSIVE (server log did not mention server.json)")
            raise RuntimeError("sandbox did not log evidence that candidate server config was read")
        print("sandbox_config_load=OBSERVED; configured outside index unavailable and command hook not auto-run")

        # Exercise the separately inherited per-user config. Remove workspace
        # config so the outside module can only be discovered from HOME/.slang.
        (stage / ".slang/server.json").unlink()
        user_config_dir = pathlib.Path(outside, ".slang")
        user_config_dir.mkdir()
        user_config = user_config_dir / "server.json"
        user_config.write_text(json.dumps({"index": [{"dirs": [str(outside)]}]}))
        print("host_user_config_positive_file=PASS path=" + str(user_config))
        user_host_result, user_host_logs, _ = query_external_symbol([SERVER], td, td,
            {"PATH": "/usr/bin:/bin", "HOME": outside})
        user_host_indexed = any(x.get("name") == outside_module for x in user_host_result)
        print(f"host_user_config_outside_index={'PASS' if user_host_indexed else 'NOT_OBSERVED'} result={json.dumps(user_host_result)}")
        if not user_host_indexed:
            print("user_config_host_logs=" + user_host_logs)
            raise RuntimeError("host Slang did not resolve the outside module through ~/.slang/server.json")

        user_sandbox_result, user_sandbox_logs, _ = query_external_symbol(confined_command, "/", "/stage",
            {"PATH": "/usr/bin:/bin", "HOME": "/tmp"})
        user_sandbox_indexed = any(x.get("name") == outside_module for x in user_sandbox_result)
        print(f"sandbox_user_config_outside_index={'UNEXPECTEDLY_VISIBLE' if user_sandbox_indexed else 'NOT_VISIBLE'} result={json.dumps(user_sandbox_result)}")
        if user_sandbox_indexed:
            raise RuntimeError("bubblewrap Slang resolved a user-config index outside the stage")
        print("sandbox_user_config_home=/tmp; inherited host home and user config are not mounted")

        # Exercise .slang/local/server.json independently from workspace and
        # user config. HOME=/tmp on both sides prevents the outside user config
        # from providing the index root in this scenario.
        local_config_dir = stage / ".slang/local"
        local_config_dir.mkdir(parents=True)
        (local_config_dir / "server.json").write_text(json.dumps({
            "index": [{"dirs": [str(outside)]}]
        }))
        local_env = {"PATH": "/usr/bin:/bin", "HOME": "/tmp"}
        local_host_result, local_host_logs, _ = query_external_symbol([SERVER], td, td, local_env)
        local_host_indexed = any(x.get("name") == outside_module for x in local_host_result)
        print(f"host_local_config_outside_index={'PASS' if local_host_indexed else 'NOT_OBSERVED'} result={json.dumps(local_host_result)}")
        if not local_host_indexed:
            print("local_config_host_logs=" + local_host_logs)
            raise RuntimeError("host Slang did not resolve the outside module through .slang/local/server.json")

        local_sandbox_result, local_sandbox_logs, _ = query_external_symbol(confined_command, "/", "/stage",
            {"PATH": "/usr/bin:/bin", "HOME": "/tmp"})
        local_sandbox_indexed = any(x.get("name") == outside_module for x in local_sandbox_result)
        print(f"sandbox_local_config_outside_index={'UNEXPECTEDLY_VISIBLE' if local_sandbox_indexed else 'NOT_VISIBLE'} result={json.dumps(local_sandbox_result)}")
        if local_sandbox_indexed:
            raise RuntimeError("bubblewrap Slang resolved a local-config index outside the stage")
        if ".slang/local/server.json" not in local_sandbox_logs:
            print("sandbox_local_config_load=INCONCLUSIVE (server log did not mention local config)")
            raise RuntimeError("sandbox did not confirm that the local candidate config was loaded")
        print("sandbox_local_config_load=OBSERVED; outside local index unavailable")

        # Exercise each documented inherited-environment spelling separately.
        # The sandbox denial is meaningful only if this exact binary first
        # demonstrates that spelling can resolve the outside index on the host.
        variable_forms = ("$CW_EXT01_OUTSIDE_INDEX", "${CW_EXT01_OUTSIDE_INDEX}",
                          "$(CW_EXT01_OUTSIDE_INDEX)")
        variable_host_passes = []
        for variable_form in variable_forms:
            (local_config_dir / "server.json").write_text(json.dumps(
                {"index": [{"dirs": [variable_form]}]}))
            variable_host_result, variable_host_logs, _ = query_external_symbol(
                [SERVER], td, td, {**local_env, "CW_EXT01_OUTSIDE_INDEX": str(outside)})
            variable_host_indexed = any(x.get("name") == outside_module
                                        for x in variable_host_result)
            print(f"host_config_env_expansion[{variable_form}]={'PASS' if variable_host_indexed else 'NOT_OBSERVED'} result={json.dumps(variable_host_result)}")
            if not variable_host_indexed:
                print(f"config_env_host_logs[{variable_form}]=" + variable_host_logs[-1800:])
                continue

            variable_host_passes.append(variable_form)
            variable_sandbox_result, variable_sandbox_logs, _ = query_external_symbol(
                confined_command, "/", "/stage", local_env)
            variable_sandbox_indexed = any(x.get("name") == outside_module
                                           for x in variable_sandbox_result)
            print(f"sandbox_config_env_expansion_outside_index[{variable_form}]={'UNEXPECTEDLY_VISIBLE' if variable_sandbox_indexed else 'NOT_VISIBLE'} result={json.dumps(variable_sandbox_result)}")
            if variable_sandbox_indexed:
                raise RuntimeError(f"bubblewrap Slang resolved expanded local-config index for {variable_form}")
            if ".slang/local/server.json" not in variable_sandbox_logs:
                raise RuntimeError(f"sandbox did not confirm local candidate config was loaded for {variable_form}")
        if not variable_host_passes:
            print("sandbox_config_env_expansion=NOT_RUN; all host positive controls failed, so no denial is inferred")
        print("scope=config tests cover one WSL distro binary and three config layers; env expansion is qualified only per host-positive spelling; research only")


if __name__ == "__main__":
    main()
