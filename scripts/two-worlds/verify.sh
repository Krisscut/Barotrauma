#!/usr/bin/env bash
# MODIFIED: "two worlds" fork. Validation script for task branches.
#
# Usage:
#   scripts/two-worlds/verify.sh [--base <ref>] [--scope <file>] [--no-tests] [--no-dlc]
#
#   --base <ref>    Branch/commit the task started from (default: two-worlds/main).
#   --scope <file>  File with one glob per line (bash globstar syntax, relative to repo root).
#                   Every file changed since --base must match one of them.
#   --no-tests      Skip the test suite (it is slow: it rebuilds client and server).
#   --no-dlc        Skip building the DLC projects.
#
# Exit code is non-zero if any step fails. A summary is printed at the end.
set -uo pipefail
shopt -s globstar extglob

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
BASE="two-worlds/main"
SCOPE=""
RUN_TESTS=1
RUN_DLC=1
while [[ $# -gt 0 ]]; do
  case "$1" in
    --base) BASE="$2"; shift 2 ;;
    --scope) SCOPE="$2"; shift 2 ;;
    --no-tests) RUN_TESTS=0; shift ;;
    --no-dlc) RUN_DLC=0; shift ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done

LOG_DIR="$ROOT/.two-worlds-logs"
mkdir -p "$LOG_DIR"
declare -a RESULTS=()
FAILED=0

step() { # name, command...
  local name="$1"; shift
  local log="$LOG_DIR/${name// /_}.log"
  echo "==> $name"
  if "$@" >"$log" 2>&1; then
    RESULTS+=("OK    $name")
  else
    RESULTS+=("FAIL  $name   (log: $log)")
    FAILED=1
    grep -E ' error [A-Z]+[0-9]+' "$log" | sort -u | head -20
  fi
}

build() { # csproj path relative to repo root
  # VERIFY_MAXCPU limits MSBuild parallelism (and memory) when several builds share the machine
  dotnet build "$ROOT/$1" -c Release /p:Platform=x64 -nologo -clp:ErrorsOnly ${VERIFY_MAXCPU:+-m:$VERIFY_MAXCPU}
}

# 1. Scope check
if [[ -n "$SCOPE" ]]; then
  scope_check() {
    local bad=0
    mapfile -t globs < <(grep -vE '^\s*(#|$)' "$SCOPE")
    while IFS= read -r f; do
      local ok=0
      for g in "${globs[@]}"; do
        # shellcheck disable=SC2053
        if [[ "$f" == $g ]]; then ok=1; break; fi
      done
      if [[ $ok -eq 0 ]]; then echo "Out of scope: $f"; bad=1; fi
    done < <(git -C "$ROOT" diff --name-only "$BASE"...HEAD; git -C "$ROOT" diff --name-only; git -C "$ROOT" ls-files --others --exclude-standard)
    return $bad
  }
  step "scope check" scope_check
  [[ $FAILED -eq 1 ]] && cat "$LOG_DIR/scope_check.log"
fi

# 2. Builds
step "build server" build "Barotrauma/BarotraumaServer/LinuxServer.csproj"
step "build client" build "Barotrauma/BarotraumaClient/LinuxClient.csproj"
if [[ $RUN_DLC -eq 1 ]]; then
  step "build dlc server" build "DLC/Home & Harbor/ServerSource/DLCLinuxServer.csproj"
  step "build dlc client" build "DLC/Home & Harbor/ClientSource/DLCLinuxClient.csproj"
fi

# 3. Tests
if [[ $RUN_TESTS -eq 1 ]]; then
  # TestLidgren needs the game content (Content/ContentPackages/Vanilla.xml), which comes from Steam
  # and is not in the repository: it fails on the unmodified game too, so it is excluded.
  step "tests" dotnet test "$ROOT/Barotrauma/BarotraumaTest/LinuxTest.csproj" -c Release /p:Platform=x64 -nologo \
    --filter "FullyQualifiedName!~ClientServerTests.TestLidgren"
fi

echo
echo "---- Summary ----"
printf '%s\n' "${RESULTS[@]}"
exit $FAILED
