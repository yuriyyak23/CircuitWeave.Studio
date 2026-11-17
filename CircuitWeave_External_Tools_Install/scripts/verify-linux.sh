#!/usr/bin/env bash
# Checks recorded tool paths and archive digests; --probe executes installed --version.
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
python3 "$HERE/install.py" --verify "$@"
