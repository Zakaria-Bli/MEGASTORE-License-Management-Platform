#!/usr/bin/env bash
# Run from the repository root with the bench issuer running.
set -euo pipefail
host=${1:?Usage: bash tools/issuer/check-renewal.sh READER_HOST READER_PORT EXISTING_GRANT_UUID}
port=${2:?Supply the reader port}
existing=${3:?Supply an existing grant UUID for the enrolled unit and product}
cfg="${XDG_CONFIG_HOME:-$HOME/.config}/megastore-licensing"
set -a
source "$cfg/registry.env"
set +a
export MLMP_BENCH_KEY_FILE="$cfg/bench-issuer.pem"
bench() { docker compose -f compose.registry.yaml -f compose.issuer.yaml "$@"; }
pair=$(bench exec -T db psql -XqAt -F '|' -v ON_ERROR_STOP=1 -v grant="$existing" -U postgres -d licensing <<'SQL'
SELECT e."UnitId", e."ProductId" FROM bench_entitlements e JOIN bench_grants g
ON g."EntitlementId" = e."Id" WHERE g."Id" = :'grant'::uuid;
SQL
)
[[ -n "$pair" ]] || { echo "Existing grant not found." >&2; exit 1; }
IFS='|' read -r unit product <<< "$pair"
trial=$(mktemp -d "$cfg/renewal.XXXXXXXX")
for file in original renewed; do
  python3 tools/issuer/check.py "$cfg/bench-public.pem" "$unit" "$product" --export "$trial/$file.jwt"
done
echo "Saved trial grants in $trial"
verify() {
  python3 tools/issuer/offline_hf100.py "$trial/$1.jwt" "$cfg/bench-public.pem" "$product" "$host" "$port"
}
trap 'bench start api' EXIT
bench stop api
verify original
verify renewed
verify renewed
if output=$(verify original 2>&1); then
  echo "FAIL: previous grant accepted after renewal" >&2
  exit 1
fi
echo "$output"
grep -Fq 'DENIED: Older revision' <<< "$output"
echo "PASS: renewal survived verifier restart and the still-valid previous revision was rejected."
