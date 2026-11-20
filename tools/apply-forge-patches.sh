#!/usr/bin/env bash
# Applies our Forge patches (patches/forge-*.patch) to vendor/forge, in order.
# Safe to re-run: patches that are already applied are skipped.
set -euo pipefail
cd "$(dirname "$0")/.."

for p in patches/forge-*.patch; do
  if git -C vendor/forge apply --reverse --check "../../$p" 2>/dev/null; then
    echo "already applied: $p"
  else
    git -C vendor/forge apply "../../$p"
    echo "applied:         $p"
  fi
done
