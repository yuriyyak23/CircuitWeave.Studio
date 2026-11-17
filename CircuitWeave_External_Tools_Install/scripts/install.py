#!/usr/bin/env python3
"""CircuitWeave external tools bootstrap. Explicit --execute required, no shell, no auto-PATH changes.

Installs SHA-256 pinned archives, pinned Git source snapshots, and an isolated
*development* Python venv. A Git checkout is NOT a compiled tool / verified IP.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import platform
import shutil
import stat
import subprocess
import sys
import tarfile
import tempfile
import urllib.request
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
LOCK = json.loads((ROOT / "toolchain-lock.json").read_text(encoding="utf-8"))
PROFILES = ("core", "ip", "viewers", "catalog", "all")
CORE = ("oss-cad-suite", "slang-server", "circt", "verible")
MAX_DERIVED_EXECUTABLE_BYTES = 512 * 1024 * 1024


def host() -> str:
    system = platform.system().lower()
    arch = platform.machine().lower()
    cpu = "arm64" if arch in ("arm64", "aarch64") else "x64" if arch in ("amd64", "x86_64") else arch
    if system not in ("windows", "linux"):
        raise RuntimeError("Only Windows and Linux are supported; use external providers manually on macOS")
    return f"{system}-{cpu}"


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for part in iter(lambda: f.read(1024 * 1024), b""):
            h.update(part)
    return h.hexdigest()


def observe_circt_firtool(circt_entry: dict) -> dict | None:
    """Record the locked package's separate sibling executable as untrusted inventory metadata."""
    if not isinstance(circt_entry, dict):
        return None
    try:
        locked = LOCK["archives"]["circt"]
        locked_asset = locked["assets"]["windows-x64"]
        version = circt_entry.get("version")
        archive_sha256 = circt_entry.get("sha256")
        archive = circt_entry.get("archive")
        package_path = circt_entry.get("path")
        if not all(isinstance(x, str) for x in (version, archive_sha256, archive, package_path)) or \
                version != locked["version"] or archive_sha256.lower() != locked_asset["sha256"].lower():
            return None
        circt_opt = Path(circt_entry["executable"])
        package_root = Path(circt_entry["path"]).resolve(strict=True)
        if circt_opt.name.lower() != "circt-opt.exe" or not circt_opt.resolve(strict=True).is_relative_to(package_root):
            return None
        sibling = circt_opt.parent / "firtool.exe"
        info = sibling.lstat()
        if sibling.is_symlink() or not stat.S_ISREG(info.st_mode) or info.st_size <= 0 or info.st_size > 512 * 1024 * 1024:
            return None
        resolved = sibling.resolve(strict=True)
        if not resolved.is_relative_to(package_root):
            return None
    except (KeyError, OSError, TypeError, ValueError):
        return None
    return {
        "kind": "binary-archive",
        "status": "extracted",
        "version": locked["version"],
        "packageId": "circt",
        "sha256": archive_sha256,  # Locked package archive digest, not executable identity.
        "archive": archive,
        "path": package_path,
        "executable": str(resolved),
        "executableSha256": sha256(resolved),  # Observed inventory only; Studio profile generation rehashes independently.
    }


def sync_circt_firtool_observation(report: dict) -> None:
    circt_entry = report.get("entries", {}).get("circt")
    observed = observe_circt_firtool(circt_entry) if isinstance(circt_entry, dict) else None
    if observed is None:
        report.get("entries", {}).pop("circt-firtool", None)
    else:
        report["entries"]["circt-firtool"] = observed


def observe_iverilog(oss_cad_entry: dict) -> dict | None:
    """Record the locked OSS CAD Suite's separate Icarus compiler binary as untrusted inventory metadata."""
    if not isinstance(oss_cad_entry, dict):
        return None
    try:
        locked = LOCK["archives"]["oss-cad-suite"]
        locked_asset = locked["assets"]["windows-x64"]
        version = oss_cad_entry.get("version")
        archive_sha256 = oss_cad_entry.get("sha256")
        archive = oss_cad_entry.get("archive")
        package_path = oss_cad_entry.get("path")
        if not all(isinstance(x, str) for x in (version, archive_sha256, archive, package_path)) or \
                version != locked["version"] or archive_sha256.lower() != locked_asset["sha256"].lower():
            return None
        package_root = Path(package_path).resolve(strict=True)
        yosys = Path(oss_cad_entry["executable"])
        expected_yosys = package_root / "oss-cad-suite" / "bin" / "yosys.exe"
        if yosys.name.lower() != "yosys.exe" or yosys.resolve(strict=True) != expected_yosys.resolve(strict=True):
            return None
        if any(path.is_symlink() for path in (package_root / "oss-cad-suite", expected_yosys.parent, expected_yosys)):
            return None
        sibling = expected_yosys.parent / "iverilog.exe"
        info = sibling.lstat()
        if sibling.is_symlink() or not stat.S_ISREG(info.st_mode) or info.st_size <= 0 or info.st_size > 512 * 1024 * 1024:
            return None
        resolved = sibling.resolve(strict=True)
        if resolved != sibling.absolute() or not resolved.is_relative_to(package_root):
            return None
    except (KeyError, OSError, TypeError, ValueError):
        return None
    return {
        "kind": "binary-archive",
        "status": "extracted",
        "version": locked["version"],
        "packageId": "oss-cad-suite",
        "sha256": archive_sha256,  # Locked package archive digest, not executable identity.
        "archive": archive,
        "path": package_path,
        "executable": str(resolved),
        "executableSha256": sha256(resolved),  # Observed inventory only; Studio must pin runtime separately.
    }


def sync_iverilog_observation(report: dict) -> None:
    oss_cad_entry = report.get("entries", {}).get("oss-cad-suite")
    observed = observe_iverilog(oss_cad_entry) if isinstance(oss_cad_entry, dict) else None
    if observed is None:
        report.get("entries", {}).pop("iverilog", None)
    else:
        report["entries"]["iverilog"] = observed


def observe_oss_cad_sibling(oss_cad_entry: dict, executable_name: str) -> dict | None:
    """Record one exact locked-suite sibling as untrusted inventory metadata only."""
    if executable_name.lower() not in {"verilator_bin.exe", "sby.exe", "eqy.exe", "mcy.exe"}:
        return None
    if not isinstance(oss_cad_entry, dict):
        return None
    try:
        locked = LOCK["archives"]["oss-cad-suite"]
        locked_asset = locked["assets"]["windows-x64"]
        version = oss_cad_entry.get("version")
        archive_sha256 = oss_cad_entry.get("sha256")
        archive = oss_cad_entry.get("archive")
        package_path = oss_cad_entry.get("path")
        if not all(isinstance(x, str) for x in (version, archive_sha256, archive, package_path)) or \
                version != locked["version"] or archive_sha256.lower() != locked_asset["sha256"].lower():
            return None
        package_root = Path(package_path).resolve(strict=True)
        yosys = Path(oss_cad_entry["executable"])
        expected_yosys = package_root / "oss-cad-suite" / "bin" / "yosys.exe"
        if yosys.name.lower() != "yosys.exe" or yosys.resolve(strict=True) != expected_yosys.resolve(strict=True):
            return None
        bin_dir = expected_yosys.parent
        sibling = bin_dir / executable_name
        if any(path.is_symlink() for path in (package_root / "oss-cad-suite", bin_dir, expected_yosys, sibling)):
            return None
        yosys_info = expected_yosys.lstat()
        if not stat.S_ISREG(yosys_info.st_mode) or yosys_info.st_size <= 0 or \
                yosys_info.st_size > MAX_DERIVED_EXECUTABLE_BYTES:
            return None
        info = sibling.lstat()
        if not stat.S_ISREG(info.st_mode) or info.st_size <= 0 or info.st_size > MAX_DERIVED_EXECUTABLE_BYTES:
            return None
        resolved = sibling.resolve(strict=True)
        if resolved != sibling.absolute() or not resolved.is_relative_to(package_root):
            return None
    except (KeyError, OSError, TypeError, ValueError):
        return None
    return {
        "kind": "binary-archive",
        "status": "extracted",
        "version": locked["version"],
        "packageId": "oss-cad-suite",
        "sha256": archive_sha256,
        "archive": archive,
        "path": package_path,
        "executable": str(resolved),
        "executableSha256": sha256(resolved),  # Inventory observation only; never an executable pin.
    }


def observe_verilator(oss_cad_entry: dict) -> dict | None:
    """Record the locked OSS CAD Suite Verilator core as untrusted inventory only."""
    return observe_oss_cad_sibling(oss_cad_entry, "verilator_bin.exe")


def sync_verilator_observation(report: dict) -> None:
    oss_cad_entry = report.get("entries", {}).get("oss-cad-suite")
    observed = observe_verilator(oss_cad_entry) if isinstance(oss_cad_entry, dict) else None
    if observed is None:
        report.get("entries", {}).pop("verilator", None)
    else:
        report["entries"]["verilator"] = observed


def sync_formal_tool_observations(report: dict) -> None:
    """Record existing SBY/EQY/MCY suite binaries as inventory, never launch pins."""
    oss_cad_entry = report.get("entries", {}).get("oss-cad-suite")
    tools = {"sby": "sby.exe", "eqy": "eqy.exe", "mcy": "mcy.exe"}
    for tool_id, executable_name in tools.items():
        observed = observe_oss_cad_sibling(oss_cad_entry, executable_name) \
            if isinstance(oss_cad_entry, dict) else None
        if observed is None:
            report.get("entries", {}).pop(tool_id, None)
        else:
            report["entries"][tool_id] = observed


def download(url: str, destination: Path, expected_hash: str) -> None:
    if not url.startswith("https://github.com/"):
        raise ValueError("Only verified GitHub release origins are supported")
    if destination.exists() and sha256(destination).lower() == expected_hash.lower():
        print(f"[cache verified] {destination.name}")
        return
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=destination.parent, delete=False) as tmp:
        tmp_path = Path(tmp.name)
        try:
            req = urllib.request.Request(url, headers={"User-Agent": "CircuitWeave-External-Tools-Bootstrap/1"})
            with urllib.request.urlopen(req, timeout=80) as response:
                # urllib follows HTTPS redirects; digest is verified after full download.
                for block in iter(lambda: response.read(1024 * 1024), b""):
                    tmp.write(block)
        except Exception:
            tmp_path.unlink(missing_ok=True)
            raise
    # Windows can refuse to rename an open NamedTemporaryFile: close before digest/rename.
    try:
        if sha256(tmp_path).lower() != expected_hash.lower():
            raise ValueError("SHA256 mismatch: " + destination.name)
        tmp_path.replace(destination)
    finally:
        tmp_path.unlink(missing_ok=True)


def secure_extract(archive: Path, destination: Path) -> None:
    destination.mkdir(parents=True, exist_ok=False)
    try:
        if archive.suffix.lower() == ".zip":
            with zipfile.ZipFile(archive) as z:
                for info in z.infolist():
                    name = info.filename.replace("\\", "/")
                    candidate = (destination / name).resolve()
                    if not candidate.is_relative_to(destination.resolve()) or name.startswith("/"):
                        raise ValueError("Unsafe archive member path: " + name)
                    if stat.S_ISLNK(info.external_attr >> 16):
                        raise ValueError("ZIP symlink forbidden: " + name)
                z.extractall(destination)
        else:
            if not hasattr(tarfile, "data_filter"):
                raise RuntimeError("Python >=3.12 with tarfile.data_filter is required for secure extraction")
            with tarfile.open(archive, "r:gz") as t:
                # data_filter rejects absolute/traversal paths and links escaping the root.
                t.extractall(destination, filter="data")
    except Exception:
        shutil.rmtree(destination, ignore_errors=True)
        raise


def find_executable(root: Path, patterns: tuple[str, ...]) -> str | None:
    """Find a shallow executable without descending into linked/huge vendor trees."""
    wanted = set(patterns)
    for candidate_root in (root / 'oss-cad-suite' / 'bin', root / 'bin'):
        for name in wanted:
            candidate = candidate_root / name
            if candidate.is_file():
                return str(candidate.resolve())
    root_depth = len(root.parts)
    for current, dirs, files in os.walk(root, topdown=True, followlinks=False):
        current_path = Path(current)
        depth = len(current_path.parts) - root_depth
        dirs[:] = [d for d in dirs if depth < 6 and not (current_path / d).is_symlink()]
        for name in wanted:
            if name in files:
                candidate = current_path / name
                if candidate.is_file():
                    return str(candidate.resolve())
    return None


def report_file(dest: Path) -> Path:
    return dest / "installation-report.json"


def unique_catalog_tools(items: list[dict]) -> list[dict]:
    """Drop catalog rows already supplied by pinned packages or source repos."""
    known_ids = set(LOCK["archives"]) | set(LOCK["python"]) | set(LOCK["gitSources"])
    known_repos = {str(item.get("url", "")).removesuffix(".git").lower()
                   for item in LOCK["gitSources"].values()}
    result = []
    for item in items:
        if item.get("included_in") or item["id"] in known_ids:
            continue
        repo_url = None
        if item.get("repo"):
            repo_url = "https://github.com/" + item["repo"]
        elif item.get("gitlab"):
            repo_url = "https://gitlab.com/" + item["gitlab"]
        if repo_url and repo_url.removesuffix(".git").lower() in known_repos:
            continue
        result.append(item)
    return result


def load_report(dest: Path) -> dict:
    p = report_file(dest)
    return json.loads(p.read_text(encoding="utf-8")) if p.is_file() else {"schema": "circuitweave.install-report/v1", "entries": {}}


def save_report(dest: Path, report: dict) -> None:
    dest.mkdir(parents=True, exist_ok=True)
    p = report_file(dest)
    with tempfile.NamedTemporaryFile("w", dir=dest, encoding="utf-8", delete=False) as tmp:
        tmp_path = Path(tmp.name)
        json.dump(report, tmp, ensure_ascii=False, sort_keys=True, indent=2)
        tmp.write("\n")
    tmp_path.replace(p)


def archives(dest: Path, report: dict, target: str, execute: bool) -> None:
    for name in CORE:
        entry = LOCK["archives"][name]
        asset = entry["assets"].get(target)
        if not asset:
            print(f"[SKIP incompatible] {name} has no verified asset for {target}; use Linux x64/WSL if needed")
            continue
        version = entry["version"].replace("/", "_")
        folder = dest / "packages" / f"{name}-{version}"
        suffix = ".zip" if asset["url"].endswith(".zip") else ".tgz"
        cache = dest / "cache" / f"{name}-{version}-{target}{suffix}"
        print(f"[{'INSTALL' if execute else 'PLAN'}] {name} {version} [{target}], SHA256 {asset['sha256'][:16]}…")
        if not execute:
            continue
        if folder.exists():
            existing = report["entries"].get(name)
            if not existing or existing.get("sha256") != asset["sha256"]:
                raise FileExistsError("Refuse to overwrite existing unverified install: " + str(folder))
            print("[already installed]", name)
            if name == "circt":
                sync_circt_firtool_observation(report)
                save_report(dest, report)
            elif name == "oss-cad-suite":
                sync_iverilog_observation(report)
                sync_verilator_observation(report)
                sync_formal_tool_observations(report)
                save_report(dest, report)
            continue
        download(asset["url"], cache, asset["sha256"])
        folder.parent.mkdir(parents=True, exist_ok=True)
        secure_extract(cache, folder)
        bins = {
            "oss-cad-suite": ("yosys.exe", "yosys"),
            "slang-server": ("slang-server.exe", "slang-server"),
            "circt": ("circt-opt.exe", "circt-opt"),
            "verible": ("verible-verilog-lint.exe", "verible-verilog-lint"),
        }
        exe = find_executable(folder, bins[name])
        if not exe:
            # Remain on disk for audit, but do not mark installed/ready.
            raise RuntimeError(f"Archive unpacked but executable not found for {name}: {folder}")
        report["entries"][name] = {"kind": "binary-archive", "status": "extracted", "version": version,
                                   "sha256": asset["sha256"], "archive": str(cache), "path": str(folder),
                                   "executable": exe, "executableSha256": sha256(Path(exe))}
        if name == "circt":
            sync_circt_firtool_observation(report)
        elif name == "oss-cad-suite":
            sync_iverilog_observation(report)
            sync_verilator_observation(report)
            sync_formal_tool_observations(report)
        save_report(dest, report)


def run_checked(cmd: list[str], *, cwd: Path | None = None, timeout: int = 600) -> None:
    print("+", " ".join(cmd))
    subprocess.run(cmd, cwd=cwd, check=True, timeout=timeout, shell=False)


def python_packages(dest: Path, report: dict, execute: bool) -> None:
    packages = [f"{name}=={version}" for name, version in LOCK["python"].items()]
    venv = dest / "python" / "eda-venv"
    py = venv / ("Scripts/python.exe" if os.name == "nt" else "bin/python")
    print(f"[{'INSTALL' if execute else 'PLAN'}] isolated Python env {venv}: {', '.join(packages)}")
    if not execute:
        return
    if not py.exists():
        import venv as venv_mod
        venv_mod.EnvBuilder(with_pip=True).create(venv)
    # Development/bootstrap lane only: transitive wheels are NOT hash-pinned.
    run_checked([str(py), "-m", "pip", "install", "--disable-pip-version-check", "--no-input", *packages], timeout=1200)
    version_result = subprocess.run([str(py), "--version"], check=True, capture_output=True,
                                    text=True, timeout=10)
    version = (version_result.stdout or version_result.stderr).strip()
    if not version.startswith("Python ") or len(version) > 128 or any(ord(char) < 0x20 for char in version):
        raise RuntimeError("The isolated Python runtime returned an invalid version string")
    freeze = subprocess.run([str(py), "-m", "pip", "freeze", "--all"], check=True, capture_output=True, text=True, timeout=30).stdout
    (dest / "python" / "resolved-packages.txt").write_text(freeze, encoding="utf-8")
    report["entries"]["python-eda"] = {"kind": "venv", "status": "installed-dev-only", "version": version,
                                          "path": str(venv.resolve()), "executable": str(py.resolve()),
                                          "executableSha256": sha256(py), "python": str(py.resolve()),
                                          "directRequirements": packages, "freeze": str((dest / "python" / "resolved-packages.txt").resolve())}
    save_report(dest, report)


def git_sources(dest: Path, report: dict, group: str, execute: bool) -> None:
    for name, item in LOCK["gitSources"].items():
        if item["group"] != group:
            continue
        checkout = dest / "sources" / name
        print(f"[{'CHECKOUT' if execute else 'PLAN'}] {name} @ {item['commit'][:12]} [SOURCE ONLY] -> {checkout}")
        if not execute:
            continue
        if shutil.which("git") is None:
            raise RuntimeError("Git executable required to checkout pinned sources")
        if checkout.exists():
            try:
                actual = subprocess.check_output(["git", "-C", str(checkout), "rev-parse", "HEAD"], text=True, timeout=15).strip()
            except Exception as exc:
                raise RuntimeError(f"Existing source is not a verified git repository: {checkout}") from exc
            if actual != item["commit"]:
                raise RuntimeError(f"Existing checkout has wrong commit for {name}: {actual}")
        else:
            checkout.parent.mkdir(parents=True, exist_ok=True)
            run_checked(["git", "init", "-q", str(checkout)], timeout=40)
            run_checked(["git", "-C", str(checkout), "remote", "add", "origin", item["url"]], timeout=20)
            run_checked(["git", "-C", str(checkout), "fetch", "--no-tags", "--depth", "1", "origin", item["commit"]], timeout=300)
            run_checked(["git", "-C", str(checkout), "checkout", "--detach", "-q", "FETCH_HEAD"], timeout=90)
            actual = subprocess.check_output(["git", "-C", str(checkout), "rev-parse", "HEAD"], text=True, timeout=20).strip()
            if actual != item["commit"]:
                raise RuntimeError("Wrong pinned commit after fetch: " + name)
        report["entries"][name] = {"kind": "git-source", "status": "source-only", "commit": item["commit"],
                                    "path": str(checkout), "role": item["role"]}
        save_report(dest, report)


def source_build(dest: Path, report: dict, group: str, execute: bool) -> None:
    if group == "ip":
        if not shutil.which("cargo"):
            raise RuntimeError("Optional --build-source requires Rust cargo for Bender. Install rustup manually.")
        bender = LOCK["gitSources"]["bender"]
        print("[BUILD] Bender CLI from exact pinned commit (cargo build may run third-party build scripts)")
        if execute:
            # Cargo lock is pinned to the checked-out source; install to a user-owned prefix.
            run_checked(["cargo", "install", "--path", str(dest / "sources" / "bender"),
                         "--locked", "--root", str(dest / "binaries" / "bender")], timeout=1800)
            binary = dest / "binaries" / "bender" / "bin" / ("bender.exe" if os.name == "nt" else "bender")
            if not binary.is_file():
                raise RuntimeError("Bender cargo install did not produce expected binary")
            report["entries"]["bender-built"] = {"status": "built", "kind": "binary", "path": str(binary), "commit": bender["commit"]}
            save_report(dest, report)
    elif group == "viewers":
        if not shutil.which("flutter"):
            raise RuntimeError("Optional --build-source requires Flutter SDK and OS-specific desktop build prerequisites")
        for name in ("rohd-schematic-viewer", "rohd-wave-viewer", "wavecrux"):
            src = dest / "sources" / name
            target = "windows" if os.name == "nt" else "linux"
            if not (src / "pubspec.yaml").exists() or not (src / target).exists():
                print(f"[BLOCKED] {name} has no prepared Flutter {target} target in pinned source; not building")
                continue
            print(f"[BUILD] Flutter {target} from pinned {name} (potential native code)")
            if not execute:
                continue
            if name == "wavecrux":
                run_checked(["git", "-C", str(src), "submodule", "update", "--init", "--recursive"], timeout=900)
                native = src / "native" / "wellen_ffi"
                if not native.exists() or not shutil.which("cargo"):
                    raise RuntimeError("WaveCrux requires Rust and pinned wellen_ffi source")
                run_checked(["cargo", "build", "--release"], cwd=native, timeout=1800)
            run_checked(["flutter", "pub", "get"], cwd=src, timeout=900)
            if name == "wavecrux":
                if not shutil.which("dart"):
                    raise RuntimeError("WaveCrux requires Dart in Flutter SDK")
                run_checked(["dart", "run", "build_runner", "build", "--delete-conflicting-outputs"], cwd=src, timeout=900)
            run_checked(["flutter", "build", target, "--release"], cwd=src, timeout=1800)
            report["entries"][name + "-build"] = {"kind": "local-flutter-build", "status": "built-unqualified", "source": str(src),
                                                       "output": str(src / "build" / target), "commit": LOCK["gitSources"][name]["commit"]}
            save_report(dest, report)


def verify(dest: Path, target: str, probe: bool = False) -> int:
    report = load_report(dest)
    print(f"Toolchain target: {target}; report: {report_file(dest)}")
    if not report["entries"]:
        print("No installation receipts. Plan/install first.")
        return 2
    problems = []
    for name, entry in report["entries"].items():
        path = entry.get("executable") or entry.get("python") or entry.get("path")
        if not path or not Path(path).exists():
            print("[MISSING]", name, path)
            problems.append(name)
            continue
        print(f"[{entry['status']}] {name}: {path}")
        if entry.get("kind") == "git-source":
            if not shutil.which("git"):
                problems.append(name)
                continue
            actual = subprocess.check_output(["git", "-C", path, "rev-parse", "HEAD"], text=True, timeout=15).strip()
            if actual != entry["commit"]:
                print("[MISMATCH]", name, actual)
                problems.append(name)
        if entry.get("kind") == "binary-archive" and entry.get("archive"):
            archive = Path(entry["archive"])
            if not archive.is_file() or sha256(archive).lower() != entry["sha256"].lower():
                print("[MISMATCH] original verified archive", name)
                problems.append(name)
        if probe and entry.get("executable"):
            try:
                r = subprocess.run([entry["executable"], "--version"], capture_output=True, text=True, timeout=10, check=False)
                print("  --version rc=", r.returncode, "text=", (r.stdout + r.stderr).strip()[:240])
            except (OSError, subprocess.TimeoutExpired) as ex:
                print("  [probe failed]", ex)
                problems.append(name + ":probe")
    if problems:
        print("Issues:", ", ".join(problems))
    print("Source-only and built-unqualified never imply Studio integration or verified RTL.")
    return 1 if problems else 0


def main(args: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--profile", choices=PROFILES, default="core", help="Core binaries, IP toolchain, viewers sources, extra catalog, all")
    parser.add_argument("--execute", action="store_true", help="Explicit opt-in to network/download/build actions; otherwise plan only")
    parser.add_argument("--dest", type=Path, default=Path.home() / "CircuitWeaveExternalTools")
    parser.add_argument("--verify", action="store_true", help="Verify existing install receipts and hashes")
    parser.add_argument("--refresh-inventory", action="store_true",
                        help="Refresh local derived sibling inventory declarations; does not launch or install tools")
    parser.add_argument("--probe", action="store_true", help="During verification, run installed binaries with --version")
    parser.add_argument("--build-source", action="store_true", help="Opt-in to build Bender/Flutter from pinned source; may run third-party build scripts")
    parser.add_argument("--list", action="store_true", help="Print tool mapping and required statuses")
    parser.add_argument("--catalog", action="store_true", help="Include unique tools from downloader-catalog.json")
    a = parser.parse_args(args)
    destination = a.dest.expanduser().resolve()
    if sys.version_info < (3, 12):
        parser.error("Python 3.12+ is required for secure archive extraction")
    h = host()
    if a.refresh_inventory:
        if a.execute or a.verify or a.probe or a.build_source or a.catalog or a.list:
            parser.error("--refresh-inventory is a read-local-inventory operation and cannot be combined with install/verify/catalog actions")
        if h != "windows-x64":
            parser.error("--refresh-inventory for locked CIRCT/OSS CAD Suite siblings is supported only on Windows x64")
        if not report_file(destination).is_file():
            parser.error("--refresh-inventory requires an existing installation-report.json")
        report = load_report(destination)
        if not isinstance(report, dict) or report.get("schema") != "circuitweave.install-report/v1" or \
                not isinstance(report.get("entries"), dict):
            raise ValueError("Blocked: --refresh-inventory requires a valid installation-report/v1 object with an entries map")
        sync_circt_firtool_observation(report)
        sync_iverilog_observation(report)
        sync_verilator_observation(report)
        sync_formal_tool_observations(report)
        save_report(destination, report)
        for tool_id in ("circt-firtool", "iverilog", "verilator", "sby", "eqy", "mcy"):
            observation = report.get("entries", {}).get(tool_id)
            if observation is None:
                print(f"No locked {tool_id} sibling was observed; stale derived entry removed if present.")
            else:
                print(f"Refreshed untrusted {tool_id} inventory declaration:", observation["executableSha256"])
        print("No executable launched; installation files were not changed.")
        return 0
    if a.list:
        catalog = json.loads((ROOT / "downloader-catalog.json").read_text(encoding="utf-8"))
        print(json.dumps({"host": h, "core": list(CORE), "python": LOCK["python"], "sources": LOCK["gitSources"], "optional": LOCK["manualOrOptional"], "catalog": catalog["tools"]}, indent=2))
        return 0
    if a.verify:
        return verify(destination, h, probe=a.probe)
    report = load_report(destination)
    catalog_status = 0
    if a.execute:
        destination.mkdir(parents=True, exist_ok=True)
        save_report(destination, report)
    print("CircuitWeave EDA bootstrap |", h, "|", a.profile, "|", "EXECUTE" if a.execute else "PLAN ONLY")
    if a.profile in ("core", "all"):
        archives(destination, report, h, a.execute)
    if a.profile in ("ip", "all"):
        python_packages(destination, report, a.execute)
        git_sources(destination, report, "ip", a.execute)
        if a.build_source:
            source_build(destination, report, "ip", a.execute)
    if a.profile in ("viewers", "all"):
        git_sources(destination, report, "viewers", a.execute)
        if a.build_source:
            source_build(destination, report, "viewers", a.execute)
    if a.catalog or a.profile in ("catalog", "all"):
        # Keep the downloader's provider-specific resolution while placing its
        # per-tool files and report under the install destination.
        from catalog_download import main as catalog_main
        catalog = json.loads((ROOT / "downloader-catalog.json").read_text(encoding="utf-8"))
        unique_tools = unique_catalog_tools(catalog["tools"])
        catalog_ids = [item["id"] for item in unique_tools]
        if a.execute:
            catalog_args = ["--out", str(destination / "downloads"), "--platform",
                            "windows" if h.startswith("windows-") else "wsl", "--ids", ",".join(catalog_ids)]
            catalog_status = catalog_main(catalog_args)
            if catalog_status:
                print("Catalog downloader reported failures; see downloads/download-report.json")
            report["entries"]["downloader-catalog"] = {
                "kind": "download-catalog",
                "status": "downloaded-with-errors" if catalog_status else "downloaded",
                "path": str((destination / "downloads").resolve()),
                "report": str((destination / "downloads" / "download-report.json").resolve()),
                "catalog": str((ROOT / "downloader-catalog.json").resolve()),
            }
        else:
            print("Additional downloader catalog (offline plan):")
            for item in unique_tools:
                print(f"[PLAN] {item['id']} ({item['mode']}) -> {destination / 'downloads' / item['id']}")
    if a.execute:
        save_report(destination, report)
        print("Saved:", report_file(destination))
    print("IMPORTANT: viewer source checkout is NOT a ready-installed viewer or .NET FFI; verify status and build separately.")
    return int(bool(catalog_status))


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (RuntimeError, ValueError, OSError, subprocess.CalledProcessError, subprocess.TimeoutExpired, tarfile.TarError, zipfile.BadZipFile) as error:
        print("[BLOCKED]", error, file=sys.stderr)
        sys.exit(1)
