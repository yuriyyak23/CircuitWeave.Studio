#!/usr/bin/env python3
"""Verify ALU8080 manifests and artifacts against exact Git HEAD blob bytes."""

from __future__ import annotations

import argparse
import hashlib
import json
import subprocess
import sys
from pathlib import Path, PurePosixPath
from typing import Any

SAMPLE = PurePosixPath("samples/ALU8080")
PROJECT_NAME = "studio.project.json"
EXPERIMENT_NAME = "experiment-manifest.json"


class IntegrityError(Exception):
    pass


def _git_blob(repository: Path, relative_path: PurePosixPath) -> bytes:
    if relative_path.is_absolute() or ".." in relative_path.parts or "\\" in str(relative_path):
        raise IntegrityError(f"unsafe tracked path: {relative_path}")
    completed = subprocess.run(
        ["git", "cat-file", "blob", f"HEAD:{relative_path.as_posix()}"],
        cwd=repository,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        check=False,
    )
    if completed.returncode != 0:
        detail = completed.stderr.decode("utf-8", errors="replace").strip()
        raise IntegrityError(f"Git HEAD blob unavailable for {relative_path}: {detail}")
    return completed.stdout


def _check_exact_bytes(label: str, worktree: bytes, git_bytes: bytes) -> None:
    if worktree != git_bytes:
        raise IntegrityError(f"working-tree bytes differ from raw Git blob: {label}")


def _check_pin(label: str, data: bytes, pin: dict[str, Any]) -> None:
    expected_length = pin.get("byteLength", pin.get("bytes"))
    expected_sha = pin.get("sha256")
    if not isinstance(expected_length, int) or expected_length != len(data):
        raise IntegrityError(f"byte length mismatch for {label}: expected {expected_length}, observed {len(data)}")
    if not isinstance(expected_sha, str) or expected_sha.lower() != hashlib.sha256(data).hexdigest():
        raise IntegrityError(f"SHA-256 mismatch for {label}")


def _repo_root(start: Path) -> Path:
    completed = subprocess.run(
        ["git", "rev-parse", "--show-toplevel"],
        cwd=start,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        check=False,
    )
    if completed.returncode != 0:
        detail = completed.stderr.decode("utf-8", errors="replace").strip()
        raise IntegrityError(f"cannot resolve Git repository root: {detail}")
    return Path(completed.stdout.decode("utf-8", errors="strict").strip()).resolve()


def verify(repository: Path) -> tuple[str, int]:
    project_path = SAMPLE / PROJECT_NAME
    experiment_path = SAMPLE / EXPERIMENT_NAME
    project_worktree = (repository / project_path).read_bytes()
    project_git = _git_blob(repository, project_path)
    _check_exact_bytes(project_path.as_posix(), project_worktree, project_git)
    project = json.loads(project_git.decode("utf-8"))

    outer = [artifact for artifact in project.get("artifacts", [])
             if artifact.get("relativePath") == EXPERIMENT_NAME]
    if len(outer) != 1:
        raise IntegrityError("project must declare exactly one outer experiment-manifest pin")
    experiment_worktree = (repository / experiment_path).read_bytes()
    experiment_git = _git_blob(repository, experiment_path)
    _check_exact_bytes(experiment_path.as_posix(), experiment_worktree, experiment_git)
    _check_pin(experiment_path.as_posix(), experiment_git, outer[0])
    experiment = json.loads(experiment_git.decode("utf-8"))

    artifacts = experiment.get("artifacts")
    if not isinstance(artifacts, list) or len(artifacts) != 12:
        raise IntegrityError(f"expected 12 experiment artifacts, observed {len(artifacts) if isinstance(artifacts, list) else 'invalid'}")
    paths: set[str] = set()
    for artifact in artifacts:
        relative = artifact.get("path")
        if not isinstance(relative, str) or relative in paths:
            raise IntegrityError(f"missing or duplicate experiment artifact path: {relative!r}")
        paths.add(relative)
        suffix = PurePosixPath(relative)
        if suffix.is_absolute() or ".." in suffix.parts or "\\" in relative:
            raise IntegrityError(f"unsafe experiment artifact path: {relative}")
        git_path = SAMPLE / suffix
        git_bytes = _git_blob(repository, git_path)
        local_path = repository.joinpath(*git_path.parts)
        worktree_bytes = local_path.read_bytes()
        _check_exact_bytes(git_path.as_posix(), worktree_bytes, git_bytes)
        _check_pin(git_path.as_posix(), git_bytes, artifact)

    return hashlib.sha256(experiment_git).hexdigest(), len(artifacts) + 2


def self_test() -> None:
    raw = b"authoritative-git-bytes"
    _check_exact_bytes("self-test/positive", raw, raw)
    try:
        _check_exact_bytes("self-test/mutation", raw[:-1] + b"!", raw)
    except IntegrityError:
        pass
    else:
        raise IntegrityError("raw-Git byte mutation was not refused")


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--self-test", action="store_true", help="exercise raw-byte positive and mutation refusal")
    args = parser.parse_args()
    try:
        if args.self_test:
            self_test()
            print("ALU-GIT-INTEGRITY-SELF-TEST-PASS; rawByteMutationRefused=True")
            return 0
        repository = _repo_root(Path(__file__).resolve().parent)
        digest, checked = verify(repository)
        print(f"ALU-GIT-INTEGRITY-PASS; gitRef=HEAD; checkedFiles={checked}; experimentManifestSha256={digest}")
        return 0
    except (IntegrityError, OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"ALU-GIT-INTEGRITY-REFUSED: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
