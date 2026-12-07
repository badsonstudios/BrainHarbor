#!/usr/bin/env bash
# Open the local BrainHarbor traffic dashboard (WI-587) at http://localhost:5086.
# Reads App Insights with your own `az login`; if it says the login expired:
#   az login --tenant d093e636-36b2-4ef1-81f2-bbea026bf10b
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
if ! az account get-access-token --tenant d093e636-36b2-4ef1-81f2-bbea026bf10b --query expiresOn -o tsv >/dev/null 2>&1; then
  echo "Azure login missing or expired. Run: az login --tenant d093e636-36b2-4ef1-81f2-bbea026bf10b" >&2
  exit 1
fi
exec dotnet run --project "$ROOT/tools/BrainHarbor.Traffic" --launch-profile http
