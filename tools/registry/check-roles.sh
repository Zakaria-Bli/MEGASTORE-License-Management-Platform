#!/usr/bin/env bash
set -euo pipefail
: "${MLMP_STAFF_KEY:?}" "${MLMP_INVENTORY_KEY:?}" "${MLMP_LICENSING_KEY:?}"
base=http://127.0.0.1:5080/registry
response=$(mktemp)
trap 'rm -f "$response"' EXIT
request() {
  local expected=$1 key=$2 route=$3 code
  shift 3
  code=$(curl -sS -o "$response" -w '%{http_code}' -H "X-Registry-Key: $key" \
    -H 'Content-Type: application/json' "$base/$route" "$@")
  [[ $code == "$expected" ]] || { echo "$route returned $code, expected $expected" >&2; exit 1; }
}
field() { python3 -c 'import json,sys; print(json.load(sys.stdin)[sys.argv[1]])' "$1" < "$response"; }
inv=$MLMP_INVENTORY_KEY
lic=$MLMP_LICENSING_KEY
id=role-$(openssl rand -hex 8)
entry="{\"id\":\"$id\",\"name\":\"Role check\"}"
for route in equipment-models products; do request 201 "$MLMP_STAFF_KEY" "$route" -d "$entry"; done
request 200 "$inv" access
[[ $(field role) == inventory ]]
request 200 "$lic" access
[[ $(field role) == licensing ]]
request 200 "$inv" equipment-models
request 200 "$lic" products
payload="{\"equipmentModelId\":\"$id\",\"serialNumber\":\"$id\",\"supplyReference\":\"test\"}"
request 403 "$lic" units -d "$payload"
request 201 "$inv" units -d "$payload"
unit=$(field id)
for key in "$inv" "$lic"; do request 200 "$key" "units?serialNumber=$id"; done
pair="{\"unitId\":\"$unit\",\"productId\":\"$id\"}"
request 403 "$inv" bench/entitlements -d "$pair"
request 200 "$lic" bench/entitlements -d "$pair"
ent=$(field id)
grant="{\"entitlementId\":\"$ent\",\"requestId\":\"$(python3 -c 'import uuid; print(uuid.uuid4())')\"}"
request 403 "$inv" bench/grants -d "$grant"
request 201 "$lic" bench/grants -d "$grant"
[[ $(field revision) == 1 ]]
request 403 "$lic" "bench/entitlements/$ent/revoke" -d '{"reason":"role check"}'
echo 'PASS: inventory enrolled the unit, licensing issued its grant, and cross-role writes were denied.'
