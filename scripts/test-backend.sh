#!/usr/bin/env bash
# Same as test-backend.ps1, for Linux/macOS/CI. Needs the .NET 10 SDK and a running Docker.
#
#   ./scripts/test-backend.sh                  # everything
#   ./scripts/test-backend.sh RecoveryTests    # one area
#   REPEAT=2 ./scripts/test-backend.sh         # run twice to catch tests that depend on leftovers
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
solution="$root/WattWindowBackend/WattWindowBackend.slnx"
filter="${1:-}"

docker info >/dev/null 2>&1 || { echo "Docker is not running; the end-to-end tests need it." >&2; exit 1; }

dotnet build "$solution" -nologo

args=(test "$solution" --no-build -nologo --logger trx --results-directory "$root/WattWindowBackend/TestResults")
[ -n "$filter" ] && args+=(--filter "FullyQualifiedName~$filter")

for i in $(seq 1 "${REPEAT:-1}"); do
  echo "== Test run $i of ${REPEAT:-1}"
  dotnet "${args[@]}"
done

# Testcontainers removes its containers when the test process ends; anything left is a cleanup bug.
sleep 15
left="$(docker ps -aq --filter label=org.testcontainers=true)"
[ -z "$left" ] || { echo "Test containers left behind: $left" >&2; exit 1; }

echo "All tests passed; no test containers left behind."
