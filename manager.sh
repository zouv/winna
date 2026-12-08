#!/usr/bin/env bash
if [ -z "${BASH_VERSION:-}" ]; then exec bash "$0" "$@"; fi
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$ROOT"

help() {
  printf '%s\n' \
    '  setup       Restore .NET dependencies and download libmpv (requires 7-Zip)' \
    '  doctor      Check .NET, PowerShell, and libmpv availability' \
    '  dev         Build Debug and start Winna' \
    '  run         Start the existing Debug build' \
    '  build       Build the solution in Debug configuration' \
    '  test        Run all unit tests' \
    '  verify      Run Release tests, build, and strict documentation checks' \
    '  package     Publish a self-contained x64 release zip' \
    '  clean       Remove build and packaging output' \
    '  check-docs  Check AI collaboration documentation' \
    '  help        Show this command list'
}

ACTION="${1:-help}"
shift || true
case "$ACTION" in
  help|-h|--help) help ;;
  check-docs) bash "$ROOT/check-docs.sh" "$@" ;;
  setup|doctor|dev|run|build|test|verify|package|clean)
    SCRIPT="$(cygpath -w "$ROOT/scripts/winna.ps1")"
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$SCRIPT" -Action "$ACTION"
    ;;
  *) printf 'Unknown command: %s\n' "$ACTION" >&2; help; exit 2 ;;
esac
