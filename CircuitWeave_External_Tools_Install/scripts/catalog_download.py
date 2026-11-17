#!/usr/bin/env python3
"""Read-only official release/source downloader for CircuitWeave EDA tools.

No subprocesses, installation, execution, extraction or shell. Python >= 3.10.
The remote GitHub/PyPI/SourceForge services are queried at *run* time.
"""
from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

ROOT = Path(__file__).resolve().parent.parent
CATALOG = ROOT / "downloader-catalog.json"
VERSION = "1.0.0"
AGENT = f"CircuitWeave-ExternalTool-Downloader/{VERSION} (+offline inventory, download-only)"
EXTS = (".tar.gz", ".tar.xz", ".tgz", ".appimage", ".zip", ".7z", ".msi", ".exe", ".deb", ".rpm", ".dmg", ".pkg")
BAD_ASSETS = (".sha256", ".sha512", ".sig", ".asc", ".checksums", "checksum", "symbols", "debug", "source-code", "sources", "src.tar", "sbom")
WIN = re.compile(r"(?:^|[._-])(?:windows|win64|win32|win-x64|win_x64|win-amd64|win_amd64|mingw|msvc)(?:[._-]|$)", re.I)
LINUX = re.compile(r"(?:^|[._-])(?:linux|ubuntu|debian|manylinux|linux64|linux-x64|linux_x64|linux-amd64|linux_amd64)(?:[._-]|$)", re.I)
MAC = re.compile(r"(?:^|[._-])(?:darwin|macos|osx|mac|apple)(?:[._-]|$)", re.I)
ARM = re.compile(r"(?:^|[._-])(?:arm64|aarch64|armv7|armhf)(?:[._-]|$)", re.I)


def safe_name(s: str) -> str:
    """Do not allow remote filenames to escape a download directory."""
    s = urllib.parse.unquote(str(s)).replace("\\", "/").split("/")[-1]
    s = re.sub(r"[^A-Za-z0-9_.+()=-]", "_", s).strip(". ")
    if not s or s in {".", ".."} or len(s) > 180:
        raise ValueError("Invalid/oversized remote asset filename")
    return s


def artifact_path(directory: Path, item: dict, plan: dict) -> Path:
    """Keep each independently downloaded tool or bundle in its own directory."""
    tool_id = item["id"]
    if not isinstance(tool_id, str) or not re.fullmatch(r"[a-z0-9]+(?:-[a-z0-9]+)*", tool_id):
        raise ValueError("Invalid tool ID for output directory")
    return directory / tool_id / safe_name(plan["filename"])


def approved(url: str, provider: str) -> bool:
    u = urllib.parse.urlparse(url)
    if u.scheme != "https" or u.username or u.password or not u.hostname:
        return False
    h = u.hostname.lower()
    if provider == "github":
        return h in {"github.com", "api.github.com", "codeload.github.com"} or h.endswith(".githubusercontent.com")
    if provider == "pypi":
        return h in {"pypi.org", "files.pythonhosted.org"}
    if provider == "gitlab":
        return h == "gitlab.com" or h.endswith(".gitlab.com")
    if provider == "sourceforge":
        return h == "sourceforge.net" or h.endswith(".sourceforge.net")
    return False


class LimitedRedirect(urllib.request.HTTPRedirectHandler):
    def __init__(self, provider: str):
        self.provider = provider

    def redirect_request(self, req, fp, code, msg, headers, newurl):
        if not approved(newurl, self.provider):
            raise ValueError("Blocked download redirect to unapproved hostname")
        new_req = super().redirect_request(req, fp, code, msg, headers, newurl)
        if new_req and urllib.parse.urlparse(req.full_url).hostname != urllib.parse.urlparse(newurl).hostname:
            new_req.remove_header("Authorization")
            new_req.unredirected_hdrs.pop("Authorization", None)
        return new_req


def request(url: str, provider: str, token: str | None, accept: str = "application/json"):
    if not approved(url, provider):
        raise ValueError("Unapproved download origin")
    headers = {"User-Agent": AGENT, "Accept": accept}
    if provider == "github":
        headers["X-GitHub-Api-Version"] = "2022-11-28"
        if token and urllib.parse.urlparse(url).hostname == "api.github.com":
            headers["Authorization"] = "Bearer " + token
    opener = urllib.request.build_opener(LimitedRedirect(provider))
    return opener.open(urllib.request.Request(url, headers=headers), timeout=70)


def http_json(url: str, provider: str, token: str | None) -> dict | list:
    for attempt in range(3):
        try:
            with request(url, provider, token) as response:
                if not approved(response.geturl(), provider):
                    raise ValueError("Unapproved metadata final URL")
                data = response.read(8 * 1024 * 1024 + 1)
                if len(data) > 8 * 1024 * 1024:
                    raise ValueError("API metadata exceeds 8 MiB")
                return json.loads(data)
        except urllib.error.HTTPError as exc:
            if exc.code in {429, 500, 502, 503, 504} and attempt < 2:
                time.sleep(attempt + 1)
                continue
            if exc.code in {403, 429}:
                raise RuntimeError(f"API rate limit or permission denied ({exc.code}); set GITHUB_TOKEN") from exc
            raise
    raise RuntimeError("Metadata fetch exhausted retries")


def choose_asset(assets: list, platform: str) -> dict | None:
    """Never guess an unlabelled package is a Windows executable."""
    ranked = []
    for a in assets:
        name = str(a.get("name") or "")
        low = name.lower()
        if not any(low.endswith(s) for s in EXTS):
            continue
        if any(t in low for t in BAD_ASSETS) or MAC.search(low) or ARM.search(low):
            continue
        iswin = bool(WIN.search(low))
        islinux = bool(LINUX.search(low)) or low.endswith((".appimage", ".deb", ".rpm"))
        if platform == "windows":
            if not iswin or islinux or low.endswith((".deb", ".rpm", ".appimage")):
                continue
            preference = (24 if low.endswith(".zip") else 18 if low.endswith(".7z") else 12)
            if "portable" in low:
                preference += 15
            if "setup" in low or "installer" in low:
                preference -= 5  # downloaded, NEVER run
        else:
            if not islinux or iswin:
                continue
            preference = 17 if low.endswith((".tar.gz", ".tar.xz", ".tgz")) else 11
        if any(t in low for t in ("x64", "amd64", "x86_64", "win64")):
            preference += 10
        url = a.get("browser_download_url")
        if not isinstance(url, str) or not approved(url, "github"):
            continue
        ranked.append((preference, name, a))
    return sorted(ranked, key=lambda x: (x[0], x[1]), reverse=True)[0][2] if ranked else None


def sort_releases(releases: list, prerelease: bool) -> list:
    return sorted((r for r in releases if not r.get("draft") and (prerelease or
                  (not r.get("prerelease") and not re.search(r"(?:nightly|continuous|daily|snapshot|alpha|beta|preview)",
                      str(r.get("tag_name") or ""), re.I)))),
                  key=lambda r: (r.get("published_at") or r.get("created_at") or "", r.get("tag_name") or ""), reverse=True)


def github_source(item: dict, token: str | None) -> dict:
    repo = item["repo"]
    meta = http_json(f"https://api.github.com/repos/{repo}", "github", token)
    branch = meta["default_branch"]
    b = urllib.parse.quote(branch, safe="")
    head = http_json(f"https://api.github.com/repos/{repo}/branches/{b}", "github", token)
    sha = head["commit"]["sha"]
    if not re.fullmatch(r"[a-f0-9]{40}", sha):
        raise ValueError("Invalid GitHub branch commit SHA")
    return {"kind": "source-snapshot", "url": f"https://api.github.com/repos/{repo}/zipball/{sha}",
            "version": sha, "sha_or_tag": sha, "filename": f"{item['id']}-{sha[:12]}-source.zip",
            "provider": "github", "upstream_digest": None}


def github_release(item: dict, plat: str, token: str | None, prerelease: bool) -> dict | None:
    repo = item["repo"]
    rels = http_json(f"https://api.github.com/repos/{repo}/releases?per_page=100", "github", token)
    # Never quietly pick an older binary release when the latest has no match.
    releases = sort_releases(rels, prerelease)
    for rel in releases[:1]:
        if plat == "auto":
            asset = choose_asset(rel.get("assets") or [], "windows")
            actual_plat = "windows"
            if asset is None:
                asset = choose_asset(rel.get("assets") or [], "wsl")
                actual_plat = "wsl"
        else:
            asset = choose_asset(rel.get("assets") or [], plat)
            actual_plat = plat
        if asset:
            digest = asset.get("digest") or ""
            upstream = digest[7:].lower() if re.fullmatch(r"sha256:[a-fA-F0-9]{64}", digest) else None
            return {"kind": "binary-archive", "url": asset["browser_download_url"],
                    "version": rel.get("tag_name") or "unknown", "sha_or_tag": rel.get("tag_name"),
                    "filename": safe_name(asset["name"]), "platform": actual_plat, "provider": "github",
                    "upstream_digest": upstream, "published_at": rel.get("published_at"),
                    "release_page": rel.get("html_url")}
    return None


def pypi_release(item: dict, token: str | None, prerelease: bool, plat: str) -> dict:
    package = urllib.parse.quote(item["package"], safe="")
    data = http_json(f"https://pypi.org/pypi/{package}/json", "pypi", token)
    candidates = []
    for version, files in data.get("releases", {}).items():
        if not prerelease and re.search(r"(?:a\d+|b\d+|rc\d+|dev\d+|alpha|beta)", version, re.I):
            continue
        for f in files:
            if f.get("yanked"):
                continue
            filename = str(f.get("filename") or "")
            if not (filename.endswith((".whl", ".tar.gz", ".zip"))):
                continue
            score = 0
            if filename.endswith("-py3-none-any.whl"):
                score += 9
            elif filename.endswith(".whl"):
                if plat == "windows" and "win_amd64" in filename:
                    score += 7
                elif plat == "wsl" and ("manylinux" in filename or "linux_x86_64" in filename):
                    score += 7
                else:
                    continue  # avoid wrong-ABI wheel
            else:
                score += 3  # portable sdist but requires build
            candidates.append((f.get("upload_time_iso_8601") or "", score, version, f))
    if not candidates:
        raise RuntimeError("PyPI has no compatible wheel or source distribution")
    latest_time = max(c[0] for c in candidates)
    # choose current version by newest upload, then best compatible artifact within that release
    version = max((c for c in candidates if c[0] == latest_time), key=lambda c: c[0])[2]
    choices = [c for c in candidates if c[2] == version]
    _, _, _, f = max(choices, key=lambda c: (c[1], c[0]))
    url = f.get("url")
    if not approved(url, "pypi"):
        raise ValueError("Unapproved PyPI archive URL")
    return {"kind": "python-distribution", "url": url, "version": version,
            "sha_or_tag": version, "filename": safe_name(f["filename"]), "provider": "pypi",
            "upstream_digest": (f.get("digests") or {}).get("sha256"), "platform": plat}


def gitlab_source(item: dict, token: str | None) -> dict:
    # GitLab official API. No arbitrary host supplied by a release description.
    name = urllib.parse.quote(item["gitlab"], safe="")
    endpoint = f"https://gitlab.com/api/v4/projects/{name}"
    meta = http_json(endpoint, "gitlab", None)
    branch = urllib.parse.quote(meta["default_branch"], safe="")
    data = http_json(endpoint + f"/repository/branches/{branch}", "gitlab", None)
    sha = data["commit"]["id"]
    if not re.fullmatch(r"[a-f0-9]{40}", sha):
        raise ValueError("Invalid GitLab commit SHA")
    return {"kind": "source-snapshot", "url": endpoint + "/repository/archive.zip?sha=" + sha,
            "version": sha, "sha_or_tag": sha, "filename": f"{item['id']}-{sha[:12]}-source.zip",
            "provider": "gitlab", "upstream_digest": None}


def sourceforge_release(item: dict, plat: str) -> dict | None:
    # SourceForge's latest selection may be OS-dependent; do not claim all-platform portability.
    if plat not in {"windows", "auto"}:
        return None
    return {"kind": "vendor-latest", "url": f"https://sourceforge.net/projects/{item['sourceforge']}/files/latest/download",
            "version": "latest selected by SourceForge at download time", "filename": f"{item['id']}-sourceforge-latest.download",
            "provider": "sourceforge", "upstream_digest": None, "platform": "windows"}


def resolve(item: dict, plat: str, args, token: str | None) -> dict:
    mode = item["mode"]
    if mode == "manual":
        return {"kind": "manual", "reason": item.get("note", "Requires vendor-controlled download."),
                "url": item.get("homepage"), "version": None}
    if mode == "bundle":
        return {"kind": "bundled", "reason": item.get("note", "Use parent tool."),
                "url": item.get("homepage"), "version": None}
    if mode == "pypi":
        return pypi_release(item, token, args.prerelease, "windows" if plat == "auto" else plat)
    if mode == "gitlab":
        return gitlab_source(item, token)
    if mode == "sourceforge":
        x = sourceforge_release(item, plat)
        return x if x else {"kind": "manual", "url": item.get("homepage"),
                               "reason": "No platform-specific official binary endpoint configured."}
    if mode == "github":
        if not args.source_only:
            # 'auto': Windows native first, then Linux/WSL from SAME latest release.
            binary = github_release(item, plat, token, args.prerelease)
            if binary:
                return binary
        if args.no_source_fallback:
            return {"kind": "unavailable", "reason": "No compatible binary asset; source fallback disabled."}
        return github_source(item, token)
    if mode == "source":
        return github_source(item, token)
    raise ValueError("Unknown catalog mode: " + str(mode))


def stream_download(item: dict, plan: dict, directory: Path, args, token: str | None, used: int) -> dict:
    size_cap = int(args.max_file_mb * 1024 * 1024)
    total_cap = int(args.max_total_gb * 1024 * 1024 * 1024)
    if used >= total_cap:
        raise RuntimeError("Global download budget exhausted")
    dest = artifact_path(directory, item, plan)
    target_dir = dest.parent
    target_dir.mkdir(parents=True, exist_ok=True)
    expected = plan.get("upstream_digest")
    if expected and not re.fullmatch(r"[a-fA-F0-9]{64}", expected):
        raise ValueError("Invalid upstream SHA-256")
    # The SourceForge 'latest' endpoint has a constant local filename. Refresh
    # each time so a stale file is not presented as the newest version.
    if dest.exists() and not args.force and plan.get("kind") != "vendor-latest":
        h = file_digest(dest)
        if expected and h.lower() != expected.lower():
            raise ValueError("Existing artifact does not match upstream checksum. Use --force to replace.")
        return {"status": "already-present", "local_path": str(dest), "sha256": h,
                "bytes": dest.stat().st_size, "upstream_verified": bool(expected), "url": plan["url"]}
    temp = dest.with_name(dest.name + ".part")
    if temp.exists():
        temp.unlink()  # never accept partial files as valid
    actual = hashlib.sha256()
    count = 0
    try:
        with request(plan["url"], plan["provider"], token, accept="application/octet-stream") as response:
            final_url = response.geturl()
            if not approved(final_url, plan["provider"]):
                raise ValueError("Download redirected to an unapproved host")
            ct = (response.headers.get("Content-Type") or "").lower()
            if "text/html" in ct:
                raise RuntimeError("An HTML landing page was returned instead of an archive")
            hint = response.headers.get("Content-Length")
            if hint and hint.isdecimal() and (int(hint) > size_cap or used + int(hint) > total_cap):
                raise RuntimeError("Download exceeds configured size budget (Content-Length)")
            # Some SourceForge endpoint replies set an actual filename in Content-Disposition.
            with temp.open("xb") as output:
                while True:
                    block = response.read(256 * 1024)
                    if not block:
                        break
                    count += len(block)
                    if count > size_cap or used + count > total_cap:
                        raise RuntimeError("Download exceeds configured size budget")
                    output.write(block)
                    actual.update(block)
        computed = actual.hexdigest()
        if expected and computed.lower() != expected.lower():
            raise RuntimeError("Upstream SHA-256 mismatch; artifact rejected")
        if count == 0:
            raise RuntimeError("Empty download refused")
        temp.replace(dest)
        return {"status": "downloaded", "local_path": str(dest), "sha256": computed,
                "bytes": count, "upstream_verified": bool(expected), "url": final_url}
    finally:
        if temp.exists():
            temp.unlink()


def file_digest(path: Path) -> str:
    sha = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            sha.update(block)
    return sha.hexdigest()


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", type=Path, default=ROOT / "downloaded", help="Output root; each tool or bundle gets its own subdirectory")
    parser.add_argument("--platform", choices=["auto", "windows", "wsl", "both"], default="auto",
                        help="auto=Windows first, Linux/WSL second, source last; no install")
    parser.add_argument("--groups", nargs="+", default=["all"], help="Groups from catalog; default all")
    parser.add_argument("--ids", default="", help="Comma-separated exact tool IDs (optional)")
    parser.add_argument("--prerelease", action="store_true", help="Consider GitHub prereleases and PyPI alpha/RC")
    parser.add_argument("--source-only", action="store_true", help="Download GitHub branch commit snapshots, not binaries")
    parser.add_argument("--no-source-fallback", action="store_true", help="Do not download source when no matching binary exists")
    parser.add_argument("--max-file-mb", type=float, default=3000, help="Limit for each downloaded artifact")
    parser.add_argument("--max-total-gb", type=float, default=30, help="Cumulative downloaded budget")
    parser.add_argument("--force", action="store_true", help="Replace existing local artifact")
    parser.add_argument("--dry-run", action="store_true", help="Resolve latest URLs and versions, don't download")
    parser.add_argument("--list", action="store_true", help="List the offline catalog (no network)")
    parser.add_argument("--skip-bundled", action="store_true", help="Skip direct downloads for tools also covered by a larger bundle")
    args = parser.parse_args(argv)
    if args.max_file_mb <= 0 or args.max_total_gb <= 0:
        parser.error("Size budgets must be positive")
    if args.source_only and args.no_source_fallback:
        parser.error("--source-only and --no-source-fallback conflict")
    entries = json.loads(CATALOG.read_text(encoding="utf-8"))["tools"]
    if args.list:
        for item in entries:
            print(f"{item['id']:24} {item['group']:15} {item['mode']:12} {item.get('repo') or item.get('package') or item.get('homepage') or ''}")
        return 0
    known_groups = {x["group"] for x in entries}
    if "all" not in args.groups and not set(args.groups).issubset(known_groups):
        parser.error("Unknown groups: " + ", ".join(sorted(set(args.groups) - known_groups)))
    ids = set(filter(None, (t.strip() for t in args.ids.split(","))))
    valid_ids = {x["id"] for x in entries}
    if ids - valid_ids:
        parser.error("Unknown tool IDs: " + ", ".join(sorted(ids - valid_ids)))
    selection = [x for x in entries if (not ids or x["id"] in ids) and
                 ("all" in args.groups or x["group"] in args.groups)]
    out = args.out.expanduser().resolve()
    if not args.dry_run:
        out.mkdir(parents=True, exist_ok=True)
    token = os.environ.get("GITHUB_TOKEN") or os.environ.get("GH_TOKEN")
    report: dict = {"schema": "circuitweave.external-download-report/v1", "generated_at_utc": dt.datetime.now(dt.timezone.utc).isoformat(),
                    "host_platform": sys.platform, "requested_platform": args.platform, "prerelease": args.prerelease,
                    "qualification": "NOT RUN: download does not install or execute EDA tools", "tools": []}
    used = 0
    failure_count = 0
    platforms = ["windows", "wsl"] if args.platform == "both" else [args.platform]
    print(f"Selected {len(selection)} projects; platforms={','.join(platforms)}; pre-release={args.prerelease}; dry-run={args.dry_run}")
    for i, item in enumerate(selection, 1):
        print(f"[{i}/{len(selection)}] {item['id']} ({item['group']})", flush=True)
        if args.skip_bundled and item.get("included_in"):
            report["tools"].append({"id": item["id"], "status": "skipped-bundled", "included_in": item["included_in"]})
            continue
        for plat in platforms:
            rec = {"id": item["id"], "group": item["group"], "priority": item["priority"],
                   "platform": plat, "mode": item["mode"], "homepage": item.get("homepage") or (
                       f"https://github.com/{item['repo']}" if item.get("repo") else None),
                   "included_in": item.get("included_in"), "note": item.get("note")}
            try:
                p = resolve(item, plat, args, token)
                rec.update({k: v for k, v in p.items() if k not in {"provider"}})
                if p["kind"] in {"manual", "bundled", "unavailable"}:
                    rec["status"] = p["kind"]
                    print("   ", rec["status"], rec.get("reason", ""))
                elif args.dry_run:
                    rec["status"] = "resolved-only"
                    rec["planned_path"] = str(artifact_path(out, item, p))
                    print("    ", p["kind"], p["version"], p["url"], "->", rec["planned_path"])
                else:
                    info = stream_download(item, p, out, args, token, used)
                    rec.update(info)
                    used += info["bytes"] if info["status"] == "downloaded" else 0
                    print("    ", info["status"], info.get("sha256", "")[:16], info.get("bytes"), info.get("local_path"))
            except (urllib.error.URLError, OSError, KeyError, ValueError, RuntimeError, TypeError) as exc:
                rec["status"] = "error"
                rec["error"] = f"{type(exc).__name__}: {exc}"
                failure_count += 1
                print(f"    ERROR [{item['id']} / {plat}]: {rec['error']}", file=sys.stderr, flush=True)
            report["tools"].append(rec)
        report_path = out / ("download-plan.json" if args.dry_run else "download-report.json")
        if not args.dry_run:
            temp = report_path.with_suffix(".json.tmp")
            temp.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
            temp.replace(report_path)
    print("\nSummary:", len(report["tools"]), "records; errors:", failure_count,
          "; downloaded bytes:", used, "; report:", report_path)
    return 1 if failure_count else 0


if __name__ == "__main__":
    sys.exit(main())
