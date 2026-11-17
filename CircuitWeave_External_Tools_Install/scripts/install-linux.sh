#!/usr/bin/env bash
# CircuitWeave EDA bootstrap; explicit --execute is required for download/build.
# Example: ./scripts/install-linux.sh all --execute
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROFILE="${1:-core}"
if [[ "$#" -gt 0 ]]; then shift; fi
python3 "$HERE/install.py" --profile "$PROFILE" "$@"
