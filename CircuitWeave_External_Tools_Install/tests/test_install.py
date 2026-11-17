"""Offline tests for installer safety and plan behavior. They do not test upstream tools."""
import importlib.util
import io
import json
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest.mock import patch
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("bootstrap", ROOT / "scripts" / "install.py")
mod = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(mod)
DL_SPEC = importlib.util.spec_from_file_location("catalog_download", ROOT / "scripts" / "catalog_download.py")
dl = importlib.util.module_from_spec(DL_SPEC)
DL_SPEC.loader.exec_module(dl)

class InstallerOfflineTests(unittest.TestCase):
    def test_merged_catalog_covers_all_provider_modes_and_no_duplicate_install_ids(self):
        catalog = json.loads((ROOT / "downloader-catalog.json").read_text(encoding="utf-8"))
        self.assertEqual({"github", "gitlab", "pypi", "source", "sourceforge", "bundle", "manual"},
                         {tool["mode"] for tool in catalog["tools"]})
        selected = [tool["id"] for tool in mod.unique_catalog_tools(catalog["tools"])]
        self.assertEqual(len(selected), len(set(selected)))
        self.assertNotIn("bender", selected)
        self.assertNotIn("pulp-axi", selected)
        self.assertNotIn("pulp-common-cells", selected)
        self.assertNotIn("wavecrux", selected)
        self.assertNotIn("wellen", selected)
        self.assertNotIn("rohd-schematic", selected)
        self.assertNotIn("rohd-wave", selected)
        for duplicate in ("slang", "surfer", "gtkwave"):
            entry = next(tool for tool in catalog["tools"] if tool["id"] == duplicate)
            self.assertEqual("oss-cad-suite", entry["included_in"])

    def test_installer_catalog_matches_downloader_checkout_when_available(self):
        source_path = ROOT.parent / "CircuitWeave_External_Tools_Downloader" / "catalog.json"
        if not source_path.is_file():
            self.skipTest("sibling downloader checkout is not present; local catalog checks run separately")
        source_catalog = json.loads(source_path.read_text(encoding="utf-8"))
        installer_catalog = json.loads((ROOT / "downloader-catalog.json").read_text(encoding="utf-8"))
        self.assertEqual([x["id"] for x in source_catalog["tools"]],
                         [x["id"] for x in installer_catalog["tools"]])

    def test_catalog_source_handlers_are_offline_and_use_install_layout(self):
        args = type("Args", (), {"prerelease": False, "source_only": False,
                                  "no_source_fallback": False})()
        with patch.object(dl, "http_json", side_effect=[{"default_branch": "main"},
                            {"commit": {"sha": "a" * 40}}]):
            plan = dl.resolve({"id": "test-src", "mode": "source", "repo": "org/repo"}, "windows", args, None)
        self.assertEqual("source-snapshot", plan["kind"])
        self.assertTrue(dl.artifact_path(Path("base/downloads"), {"id": "test-src"}, plan).as_posix().startswith("base/downloads/test-src/"))
        for mode in ("manual", "bundle"):
            plan = dl.resolve({"id": "test", "mode": mode}, "windows", args, None)
            self.assertEqual("manual" if mode == "manual" else "bundled", plan["kind"])

        with patch.object(dl, "github_release", return_value={"kind": "binary-archive", "filename": "tool-win64.zip", "version": "v1"}):
            self.assertEqual("binary-archive", dl.resolve({"id": "gh", "mode": "github", "repo": "org/tool"}, "windows", args, None)["kind"])
        with patch.object(dl, "http_json", return_value={"releases": {"1.2": [{
                "filename": "demo-1.2-py3-none-any.whl", "url": "https://files.pythonhosted.org/packages/demo.whl",
                "upload_time_iso_8601": "2026-01-01T00:00:00Z", "digests": {"sha256": "b" * 64}}]}}):
            plan = dl.resolve({"id": "pypi-demo", "mode": "pypi", "package": "demo"}, "windows", args, None)
            self.assertEqual("python-distribution", plan["kind"])
            self.assertEqual("demo-1.2-py3-none-any.whl", plan["filename"])
        with patch.object(dl, "http_json", side_effect=[{"default_branch": "main"}, {"commit": {"id": "c" * 40}}]):
            plan = dl.resolve({"id": "gl", "mode": "gitlab", "gitlab": "group/project"}, "windows", args, None)
            self.assertEqual("source-snapshot", plan["kind"])
        plan = dl.resolve({"id": "sf", "mode": "sourceforge", "sourceforge": "project"}, "windows", args, None)
        self.assertEqual("vendor-latest", plan["kind"])
        for item, plan in (({"id": "pypi-demo"}, {"filename": "demo.whl"}),
                           ({"id": "sf"}, {"filename": "sf.download"})):
            self.assertEqual(f"downloads/{item['id']}/{plan['filename']}",
                             dl.artifact_path(Path("downloads"), item, plan).as_posix())

    def test_github_source_archive_redirect_host_is_approved(self):
        self.assertTrue(dl.approved("https://codeload.github.com/org/repo/legacy.zip/abc", "github"))
        self.assertFalse(dl.approved("https://untrusted.example/repo.zip", "github"))

    def test_plan_all_keeps_download_catalog_offline_and_side_effect_free(self):
        with tempfile.TemporaryDirectory() as d:
            destination = Path(d) / "not-created"
            cp = subprocess.run([sys.executable, str(ROOT / "scripts" / "install.py"),
                                 "--profile", "all", "--dest", str(destination)],
                                capture_output=True, text=True, timeout=15)
            self.assertEqual(cp.returncode, 0, cp.stderr)
            self.assertFalse(destination.exists())
            self.assertIn("Additional downloader catalog (offline plan)", cp.stdout)
            self.assertIn(str(destination / "downloads" / "gdsfactory"), cp.stdout)

    def test_catalog_profile_plans_without_core_install_steps(self):
        with tempfile.TemporaryDirectory() as d:
            cp = subprocess.run([sys.executable, str(ROOT / "scripts" / "install.py"),
                                 "--profile", "catalog", "--dest", str(Path(d) / "unused")],
                                capture_output=True, text=True, timeout=15)
            self.assertEqual(cp.returncode, 0, cp.stderr)
            self.assertIn("Additional downloader catalog (offline plan)", cp.stdout)
            self.assertNotIn("[PLAN] oss-cad-suite", cp.stdout)

    def test_lock_has_critical_binaries_and_digests(self):
        for name in mod.CORE:
            spec = mod.LOCK["archives"][name]
            self.assertTrue(spec["version"])
            for asset in spec["assets"].values():
                self.assertEqual(len(asset["sha256"]), 64)
                int(asset["sha256"], 16)
                self.assertTrue(asset["url"].startswith("https://github.com/"))

    def test_locked_circt_observes_firtool_as_separate_inventory_entry(self):
        locked = mod.LOCK["archives"]["circt"]
        asset = locked["assets"]["windows-x64"]
        with tempfile.TemporaryDirectory() as d:
            package = Path(d) / "packages" / "circt-firtool-1.163.0"
            binary_dir = package / "firtool-1.163.0" / "bin"
            binary_dir.mkdir(parents=True)
            circt_opt = binary_dir / "circt-opt.exe"
            firtool = binary_dir / "firtool.exe"
            circt_opt.write_bytes(b"independent circt-opt observation")
            firtool.write_bytes(b"independent firtool observation")
            archive = Path(d) / "cache" / "circt.zip"
            archive.parent.mkdir()
            archive.write_bytes(b"locked archive fixture")
            circt_entry = {
                "version": locked["version"],
                "sha256": asset["sha256"],
                "archive": str(archive),
                "path": str(package),
                "executable": str(circt_opt),
            }
            observed = mod.observe_circt_firtool(circt_entry)
            self.assertIsNotNone(observed)
            self.assertEqual(observed["version"], "firtool-1.163.0")
            self.assertEqual(observed["packageId"], "circt")
            self.assertEqual(observed["executable"], str(firtool.resolve()))
            self.assertEqual(observed["executableSha256"], mod.sha256(firtool))
            self.assertNotEqual(observed["executableSha256"], observed["sha256"])

            report = {"entries": {"circt": circt_entry}}
            mod.sync_circt_firtool_observation(report)
            self.assertEqual(report["entries"]["circt-firtool"], observed)
            firtool.write_bytes(b"changed firtool observation")
            mod.sync_circt_firtool_observation(report)
            self.assertEqual(report["entries"]["circt-firtool"]["executableSha256"], mod.sha256(firtool))
            self.assertNotEqual(report["entries"]["circt-firtool"]["executableSha256"], observed["executableSha256"])

            firtool.unlink()
            mod.sync_circt_firtool_observation(report)
            self.assertNotIn("circt-firtool", report["entries"])
            firtool.write_bytes(b"untrusted fixture")
            wrong_release = dict(circt_entry, version="other-release")
            self.assertIsNone(mod.observe_circt_firtool(wrong_release))
            wrong_archive = dict(circt_entry, sha256="0" * 64)
            self.assertIsNone(mod.observe_circt_firtool(wrong_archive))
            self.assertIsNone(mod.observe_circt_firtool(dict(circt_entry, version=[])))
            self.assertIsNone(mod.observe_circt_firtool({"version": "malformed"}))

    def test_locked_oss_cad_observes_iverilog_as_separate_inventory_entry(self):
        locked = mod.LOCK["archives"]["oss-cad-suite"]
        asset = locked["assets"]["windows-x64"]
        with tempfile.TemporaryDirectory() as d:
            package = Path(d) / "packages" / f"oss-cad-suite-{locked['version']}"
            binary_dir = package / "oss-cad-suite" / "bin"
            binary_dir.mkdir(parents=True)
            yosys = binary_dir / "yosys.exe"
            iverilog = binary_dir / "iverilog.exe"
            yosys.write_bytes(b"locked Yosys executable fixture")
            iverilog.write_bytes(b"independent Icarus inventory fixture")
            archive = Path(d) / "cache" / "oss-cad-suite.tgz"
            archive.parent.mkdir()
            archive.write_bytes(b"locked archive fixture")
            package_entry = {
                "version": locked["version"], "sha256": asset["sha256"],
                "archive": str(archive), "path": str(package),
                "executable": str(yosys),
            }
            observed = mod.observe_iverilog(package_entry)
            self.assertIsNotNone(observed)
            self.assertEqual(observed["version"], locked["version"])
            self.assertEqual(observed["packageId"], "oss-cad-suite")
            self.assertEqual(observed["executable"], str(iverilog.resolve()))
            self.assertEqual(observed["executableSha256"], mod.sha256(iverilog))
            self.assertNotEqual(observed["executableSha256"], observed["sha256"])

            report = {"entries": {"oss-cad-suite": package_entry}}
            mod.sync_iverilog_observation(report)
            self.assertEqual(report["entries"]["iverilog"], observed)
            iverilog.write_bytes(b"changed Icarus observation")
            mod.sync_iverilog_observation(report)
            self.assertEqual(report["entries"]["iverilog"]["executableSha256"], mod.sha256(iverilog))

            wrong_release = dict(package_entry, version="other-release")
            self.assertIsNone(mod.observe_iverilog(wrong_release))
            wrong_archive = dict(package_entry, sha256="0" * 64)
            self.assertIsNone(mod.observe_iverilog(wrong_archive))
            wrong_executable = dict(package_entry, executable=str(iverilog))
            self.assertIsNone(mod.observe_iverilog(wrong_executable))
            iverilog.unlink()
            mod.sync_iverilog_observation(report)
            self.assertNotIn("iverilog", report["entries"])

    def test_locked_oss_cad_observes_verilator_core_as_untrusted_inventory(self):
        locked = mod.LOCK["archives"]["oss-cad-suite"]
        asset = locked["assets"]["windows-x64"]
        with tempfile.TemporaryDirectory() as d:
            package = Path(d) / "packages" / f"oss-cad-suite-{locked['version']}"
            binary_dir = package / "oss-cad-suite" / "bin"
            binary_dir.mkdir(parents=True)
            yosys = binary_dir / "yosys.exe"
            verilator = binary_dir / "verilator_bin.exe"
            yosys.write_bytes(b"locked Yosys executable fixture")
            verilator.write_bytes(b"inert Verilator inventory fixture")
            archive = Path(d) / "cache" / "oss-cad-suite.tgz"
            archive.parent.mkdir()
            archive.write_bytes(b"locked archive fixture")
            package_entry = {
                "version": locked["version"], "sha256": asset["sha256"],
                "archive": str(archive), "path": str(package),
                "executable": str(yosys),
            }
            observed = mod.observe_verilator(package_entry)
            self.assertIsNotNone(observed)
            self.assertEqual(observed["version"], locked["version"])
            self.assertEqual(observed["packageId"], "oss-cad-suite")
            self.assertEqual(observed["executable"], str(verilator.resolve()))
            self.assertEqual(observed["executableSha256"], mod.sha256(verilator))
            self.assertEqual(observed["sha256"], asset["sha256"])
            self.assertNotEqual(observed["executableSha256"], observed["sha256"])

            report = {"entries": {"oss-cad-suite": package_entry}}
            mod.sync_verilator_observation(report)
            self.assertEqual(report["entries"]["verilator"], observed)
            self.assertIsNone(mod.observe_verilator(dict(package_entry, version="wrong-release")))
            self.assertIsNone(mod.observe_verilator(dict(package_entry, sha256="0" * 64)))
            wrong_yosys = dict(package_entry, executable=str(verilator))
            self.assertIsNone(mod.observe_verilator(wrong_yosys))
            verilator.unlink()
            mod.sync_verilator_observation(report)
            self.assertNotIn("verilator", report["entries"])

    def test_locked_oss_cad_observes_formal_tools_as_untrusted_inventory(self):
        locked = mod.LOCK["archives"]["oss-cad-suite"]
        asset = locked["assets"]["windows-x64"]
        with tempfile.TemporaryDirectory() as d:
            package = Path(d) / "packages" / f"oss-cad-suite-{locked['version']}"
            binary_dir = package / "oss-cad-suite" / "bin"
            binary_dir.mkdir(parents=True)
            yosys = binary_dir / "yosys.exe"
            yosys.write_bytes(b"locked suite anchor fixture")
            files = {tool_id: binary_dir / f"{tool_id}.exe" for tool_id in ("sby", "eqy", "mcy")}
            for tool_id, path in files.items():
                path.write_bytes(("inert " + tool_id + " inventory fixture").encode())
            package_entry = {
                "version": locked["version"], "sha256": asset["sha256"],
                "archive": str(Path(d) / "cache" / "oss-cad-suite.tgz"),
                "path": str(package), "executable": str(yosys),
            }
            report = {"entries": {"oss-cad-suite": package_entry}}
            mod.sync_formal_tool_observations(report)
            for tool_id, path in files.items():
                observed = report["entries"][tool_id]
                self.assertEqual(observed["kind"], "binary-archive")
                self.assertEqual(observed["status"], "extracted")
                self.assertEqual(observed["version"], locked["version"])
                self.assertEqual(observed["packageId"], "oss-cad-suite")
                self.assertEqual(observed["executable"], str(path.resolve()))
                self.assertEqual(observed["sha256"], asset["sha256"])
                self.assertEqual(observed["executableSha256"], mod.sha256(path))
            self.assertIsNone(mod.observe_oss_cad_sibling(package_entry, "yosys.exe"))
            wrong_anchor = dict(package_entry, executable=str(files["sby"]))
            self.assertIsNone(mod.observe_oss_cad_sibling(wrong_anchor, "eqy.exe"))
            sby = files["sby"]
            sby.write_bytes(b"x" * 33)
            with patch.object(mod, "MAX_DERIVED_EXECUTABLE_BYTES", 32):
                self.assertIsNone(mod.observe_oss_cad_sibling(package_entry, "sby.exe"))
            sby.write_bytes(b"inert sby inventory fixture")
            eqy = files["eqy"]
            eqy.unlink()
            eqy.mkdir()
            self.assertIsNone(mod.observe_oss_cad_sibling(package_entry, "eqy.exe"))
            eqy.rmdir()
            eqy.write_bytes(b"inert eqy inventory fixture")
            yosys_backup = binary_dir / "yosys.fixture.exe"
            yosys.replace(yosys_backup)
            yosys.mkdir()
            self.assertIsNone(mod.observe_oss_cad_sibling(package_entry, "mcy.exe"))
            yosys.rmdir()
            yosys_backup.replace(yosys)
            symlink = binary_dir / "mcy.exe.link"
            try:
                symlink.symlink_to(files["sby"])
            except (OSError, NotImplementedError):
                print("SKIP: formal inventory symlink negative control unavailable on this host")
                symlink.unlink(missing_ok=True)
            else:
                files["mcy"].unlink()
                symlink.rename(files["mcy"])
                try:
                    self.assertIsNone(mod.observe_oss_cad_sibling(package_entry, "mcy.exe"))
                finally:
                    files["mcy"].unlink()
                    files["mcy"].write_bytes(b"inert mcy inventory fixture")
            stale_report = {"entries": {"oss-cad-suite": dict(package_entry, sha256="0" * 64),
                "sby": {"status": "stale"}, "eqy": {"status": "stale"}, "mcy": {"status": "stale"}}}
            mod.sync_formal_tool_observations(stale_report)
            self.assertFalse({"sby", "eqy", "mcy"} & stale_report["entries"].keys())

    def test_locked_circt_install_report_adds_and_refreshes_firtool_observation(self):
        with tempfile.TemporaryDirectory() as d:
            dest = Path(d)
            archive = dest / "cache" / "circt-firtool-1.163.0-windows-x64.zip"

            def fake_download(_url, target, _digest):
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(b"locked CIRCT archive fixture")

            def fake_extract(_archive, target):
                binaries = target / "firtool-1.163.0" / "bin"
                binaries.mkdir(parents=True)
                (binaries / "circt-opt.exe").write_bytes(b"circt-opt fixture")
                (binaries / "firtool.exe").write_bytes(b"firtool fixture")

            report = {"schema": "circuitweave.install-report/v1", "entries": {}}
            with patch.object(mod, "CORE", ("circt",)), \
                    patch.object(mod, "download", side_effect=fake_download), \
                    patch.object(mod, "secure_extract", side_effect=fake_extract):
                mod.archives(dest, report, "windows-x64", execute=True)
                firtool = report["entries"]["circt-firtool"]
                self.assertEqual(firtool["kind"], "binary-archive")
                self.assertEqual(firtool["status"], "extracted")
                self.assertEqual(firtool["version"], mod.LOCK["archives"]["circt"]["version"])
                self.assertEqual(firtool["packageId"], "circt")
                self.assertEqual(firtool["sha256"], mod.LOCK["archives"]["circt"]["assets"]["windows-x64"]["sha256"])
                self.assertEqual(Path(firtool["executable"]).name, "firtool.exe")
                self.assertEqual(firtool["executableSha256"], mod.sha256(Path(firtool["executable"])))

                Path(firtool["executable"]).write_bytes(b"changed extracted sibling")
                mod.archives(dest, report, "windows-x64", execute=True)
                self.assertEqual(report["entries"]["circt-firtool"]["executableSha256"],
                                 mod.sha256(Path(firtool["executable"])))
                Path(firtool["executable"]).unlink()
                mod.archives(dest, report, "windows-x64", execute=True)
                self.assertNotIn("circt-firtool", report["entries"])

    @unittest.skipUnless(mod.host().startswith("windows-"), "Windows-only local inventory refresh command")
    def test_refresh_inventory_updates_only_the_local_report_without_installing_or_running_tools(self):
        locked = mod.LOCK["archives"]["circt"]
        locked_oss = mod.LOCK["archives"]["oss-cad-suite"]
        with tempfile.TemporaryDirectory() as d:
            dest = Path(d)
            binary_dir = dest / "packages" / "circt-firtool-1.163.0" / "firtool-1.163.0" / "bin"
            binary_dir.mkdir(parents=True)
            circt_opt = binary_dir / "circt-opt.exe"
            firtool = binary_dir / "firtool.exe"
            circt_opt.write_bytes(b"inert circt-opt inventory fixture")
            firtool.write_bytes(b"inert firtool inventory fixture")
            oss_package = dest / "packages" / f"oss-cad-suite-{locked_oss['version']}"
            oss_bin = oss_package / "oss-cad-suite" / "bin"
            oss_bin.mkdir(parents=True)
            yosys = oss_bin / "yosys.exe"
            iverilog = oss_bin / "iverilog.exe"
            verilator = oss_bin / "verilator_bin.exe"
            formal_tools = {tool_id: oss_bin / f"{tool_id}.exe" for tool_id in ("sby", "eqy", "mcy")}
            yosys.write_bytes(b"inert yosys inventory fixture")
            iverilog.write_bytes(b"inert iverilog inventory fixture")
            verilator.write_bytes(b"inert Verilator inventory fixture")
            for tool_id, path in formal_tools.items():
                path.write_bytes(("inert " + tool_id + " inventory fixture").encode())
            report = {"schema": "circuitweave.install-report/v1", "entries": {
                "circt": {"kind": "binary-archive", "status": "extracted",
                    "version": locked["version"], "sha256": locked["assets"]["windows-x64"]["sha256"],
                    "archive": str(dest / "cache" / "circt.zip"),
                    "path": str(dest / "packages" / "circt-firtool-1.163.0"),
                    "executable": str(circt_opt), "executableSha256": mod.sha256(circt_opt)},
                "oss-cad-suite": {"kind": "binary-archive", "status": "extracted",
                    "version": locked_oss["version"], "sha256": locked_oss["assets"]["windows-x64"]["sha256"],
                    "archive": str(dest / "cache" / "oss-cad-suite.tgz"), "path": str(oss_package),
                    "executable": str(yosys), "executableSha256": mod.sha256(yosys)},
                "unrelated": {"status": "preserve-me"}}}
            mod.save_report(dest, report)
            before_circt = circt_opt.read_bytes()
            before_firtool = firtool.read_bytes()
            with patch("sys.stdout", new=io.StringIO()):
                status = mod.main(["--refresh-inventory", "--dest", str(dest)])
            refreshed = mod.load_report(dest)
            self.assertEqual(status, 0)
            self.assertEqual(refreshed["entries"]["unrelated"], report["entries"]["unrelated"])
            self.assertEqual(refreshed["entries"]["circt"], report["entries"]["circt"])
            self.assertEqual(refreshed["entries"]["circt-firtool"]["executableSha256"], mod.sha256(firtool))
            self.assertEqual(refreshed["entries"]["oss-cad-suite"], report["entries"]["oss-cad-suite"])
            self.assertEqual(refreshed["entries"]["iverilog"]["executableSha256"], mod.sha256(iverilog))
            self.assertEqual(refreshed["entries"]["verilator"]["executableSha256"], mod.sha256(verilator))
            for tool_id, path in formal_tools.items():
                self.assertEqual(refreshed["entries"][tool_id]["executableSha256"], mod.sha256(path))
            self.assertEqual(circt_opt.read_bytes(), before_circt)
            self.assertEqual(firtool.read_bytes(), before_firtool)
            self.assertEqual(yosys.read_bytes(), b"inert yosys inventory fixture")
            self.assertEqual(iverilog.read_bytes(), b"inert iverilog inventory fixture")
            self.assertEqual(verilator.read_bytes(), b"inert Verilator inventory fixture")
            for tool_id, path in formal_tools.items():
                self.assertEqual(path.read_bytes(), ("inert " + tool_id + " inventory fixture").encode())

    @unittest.skipUnless(mod.host().startswith("windows-"), "Windows-only local inventory refresh command")
    def test_refresh_inventory_refuses_install_flags_and_missing_report(self):
        with tempfile.TemporaryDirectory() as d:
            root = Path(d) / "must-not-be-created"
            with patch("sys.stderr", new=io.StringIO()):
                with self.assertRaises(SystemExit) as conflict:
                    mod.main(["--refresh-inventory", "--execute", "--dest", str(root)])
            self.assertEqual(conflict.exception.code, 2)
            self.assertFalse(root.exists())

            root.mkdir()
            with patch("sys.stderr", new=io.StringIO()):
                with self.assertRaises(SystemExit) as missing_report:
                    mod.main(["--refresh-inventory", "--dest", str(root)])
            self.assertEqual(missing_report.exception.code, 2)
            self.assertFalse(mod.report_file(root).exists())

            mod.save_report(root, {"schema": "circuitweave.install-report/v1", "entries": {}})
            report_path = mod.report_file(root)
            valid_bytes = report_path.read_bytes()
            with patch.object(mod, "host", return_value="windows-arm64"), \
                    patch("sys.stderr", new=io.StringIO()):
                with self.assertRaises(SystemExit) as wrong_arch:
                    mod.main(["--refresh-inventory", "--dest", str(root)])
            self.assertEqual(wrong_arch.exception.code, 2)
            self.assertEqual(report_path.read_bytes(), valid_bytes)

            for invalid in (b'{"schema":"wrong","entries":{}}',
                            b'{"schema":"circuitweave.install-report/v1","entries":[]}'):
                report_path.write_bytes(invalid)
                before = report_path.read_bytes()
                with self.assertRaises(ValueError):
                    mod.main(["--refresh-inventory", "--dest", str(root)])
                self.assertEqual(report_path.read_bytes(), before)

    def test_plan_does_not_create_install_files(self):
        with tempfile.TemporaryDirectory() as d:
            home = Path(d) / "uncreated"
            cp = subprocess.run([sys.executable, str(ROOT / "scripts" / "install.py"),
                  "--profile", "all", "--dest", str(home)], capture_output=True, text=True)
            self.assertEqual(cp.returncode, 0, cp.stderr)
            self.assertFalse(home.exists())
            self.assertIn("SOURCE ONLY", cp.stdout)

    def test_zip_rejects_traversal(self):
        with tempfile.TemporaryDirectory() as d:
            z = Path(d) / "attack.zip"
            with zipfile.ZipFile(z, "w") as out:
                out.writestr("../escape.txt", "attack")
            with self.assertRaises(ValueError):
                mod.secure_extract(z, Path(d) / "dest")
            self.assertFalse((Path(d) / "escape.txt").exists())

    def test_tar_rejects_traversal(self):
        with tempfile.TemporaryDirectory() as d:
            tar = Path(d) / "attack.tar.gz"
            data = b"bad"
            with tarfile.open(tar, "w:gz") as t:
                i = tarfile.TarInfo("../escape.txt")
                i.size = len(data)
                t.addfile(i, io.BytesIO(data))
            with self.assertRaises((tarfile.TarError, OSError, ValueError)):
                mod.secure_extract(tar, Path(d) / "dest")
            self.assertFalse((Path(d) / "escape.txt").exists())

    def test_verify_without_receipts_fails(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertEqual(mod.verify(Path(d), "linux-x64"), 2)

    def test_git_commits_are_full_sha(self):
        for source in mod.LOCK["gitSources"].values():
            self.assertEqual(len(source["commit"]), 40)
            int(source["commit"], 16)

    def test_python_eda_report_declares_venv_path_runtime_and_observed_hash(self):
        with tempfile.TemporaryDirectory() as d:
            dest = Path(d)
            executable = dest / "python" / "eda-venv" / "Scripts" / "python.exe"
            executable.parent.mkdir(parents=True)
            executable.write_bytes(b"inert mocked runtime")
            run_results = [
                subprocess.CompletedProcess([str(executable), "--version"], 0, "Python 3.12.4\n", ""),
                subprocess.CompletedProcess([str(executable), "-m", "pip", "freeze"], 0, "demo==1.0\n", ""),
            ]
            report = {"entries": {}}
            with patch.object(mod, "run_checked") as run_checked, patch.object(mod.subprocess, "run", side_effect=run_results):
                mod.python_packages(dest, report, execute=True)
            entry = report["entries"]["python-eda"]
            self.assertEqual(entry["status"], "installed-dev-only")
            self.assertEqual(entry["path"], str((dest / "python" / "eda-venv").resolve()))
            self.assertEqual(entry["executable"], str(executable.resolve()))
            self.assertEqual(entry["python"], entry["executable"])  # legacy field retained for existing receipts
            self.assertEqual(entry["version"], "Python 3.12.4")
            self.assertEqual(entry["executableSha256"], mod.sha256(executable))
            self.assertTrue(Path(entry["freeze"]).is_file())
            run_checked.assert_called_once()

if __name__ == '__main__':
    unittest.main()
