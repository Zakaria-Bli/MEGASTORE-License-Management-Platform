#!/usr/bin/env bash
set -euo pipefail
host=${1:?Supply READER_HOST READER_PORT EXISTING_GRANT_UUID}
port=${2:?Supply reader port}
existing=${3:?Supply an existing grant ID for the bench unit}
cfg="${XDG_CONFIG_HOME:-$HOME/.config}/megastore-licensing"
set -a
source "$cfg/registry.env"
set +a
export MLMP_BENCH_KEY_FILE="$cfg/bench-issuer.pem"
bench() { docker compose -f compose.registry.yaml -f compose.issuer.yaml "$@"; }
bench exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d licensing < deploy/issuer/001-bench-issuer.sql
bench restart api
for ((i=0; i<90; i++)); do
  if curl -fsS --max-time 2 http://127.0.0.1:5080/health >/dev/null 2>&1; then break; fi
  sleep 1
done
curl -fsS --max-time 2 http://127.0.0.1:5080/health >/dev/null || { bench logs --tail 25 api; exit 1; }
unit=$(bench exec -T db psql -XqAt -v ON_ERROR_STOP=1 -v grant="$existing" -U postgres -d licensing <<'SQL'
SELECT e."UnitId" FROM bench_entitlements e JOIN bench_grants g ON g."EntitlementId"=e."Id"
WHERE g."Id"=:'grant'::uuid;
SQL
)
[[ -n "$unit" ]] || { echo "Existing grant not found"; exit 1; }
product="revocation-$(python3 -c 'import uuid; print(uuid.uuid4())')"
trial=$(mktemp -d "$cfg/revocation.XXXXXXXX")
base=http://127.0.0.1:5080/registry
headers=(-H "X-Registry-Key: $MLMP_STAFF_KEY" -H 'Content-Type: application/json')
curl -fsS "${headers[@]}" "$base/products" -d "{\"id\":\"$product\",\"name\":\"Revocation trial\"}" >/dev/null
python3 tools/issuer/check.py "$cfg/bench-public.pem" "$unit" "$product" --export "$trial/grant.jwt"
ent=$(curl -fsS "${headers[@]}" "$base/bench/entitlements" -d "{\"unitId\":\"$unit\",\"productId\":\"$product\"}" |
  python3 -c 'import sys,json; print(json.load(sys.stdin)["id"])')
verify() { python3 tools/issuer/offline_hf100.py "$trial/grant.jwt" "$cfg/bench-public.pem" "$product" "$host" "$port"; }
curl -fsS "${headers[@]}" "$base/bench/entitlements/$ent/revoke" -d '{"reason":"Offline bench acceptance"}'
request=$(python3 -c 'import uuid; print(uuid.uuid4())')
status=$(curl -sS -o "$trial/denial.json" -w '%{http_code}' "${headers[@]}" "$base/bench/grants" \
  -d "{\"entitlementId\":\"$ent\",\"requestId\":\"$request\"}")
[[ "$status" == 409 ]] && grep -Fq 'Entitlement is inactive' "$trial/denial.json" || { echo "Expected inactive entitlement denial"; exit 1; }
verify
python3 tools/issuer/sync_revocation.py "$trial/grant.jwt" "$cfg/bench-public.pem"
trap 'bench start api' EXIT
bench stop api
if output=$(verify 2>&1); then echo "FAIL: revoked grant accepted"; exit 1; fi
echo "$output"
grep -Fqx 'DENIED: Entitlement revoked' <<< "$output"
echo "PASS: synchronization persisted revocation; the offline verifier denied the unexpired grant after restart."
