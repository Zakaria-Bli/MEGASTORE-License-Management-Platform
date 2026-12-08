#!/usr/bin/env bash
set -euo pipefail
: "${MLMP_SUPPORT_KEY:?Load the support key from registry.env}"
: "${MLMP_STAFF_KEY:?Load the operator key from registry.env}"
base=http://127.0.0.1:5080/registry
body=$(mktemp)
trap 'rm -f "$body"' EXIT
check() {
  local expected=$1 path=$2 actual
  shift 2
  actual=$(curl -sS -o "$body" -w '%{http_code}' "$base/$path" "$@")
  [[ $actual == "$expected" ]] || { echo "$path returned $actual, expected $expected" >&2; exit 1; }
}
support=(-H "X-Registry-Key: $MLMP_SUPPORT_KEY")
json=(-H 'Content-Type: application/json')
check 401 access
check 401 access -H 'X-Registry-Key: invalid'
check 200 access -H "X-Registry-Key: $MLMP_STAFF_KEY"
python3 -c 'import json,sys; assert json.load(sys.stdin)["role"] == "operator"' < "$body"
check 200 access "${support[@]}"
python3 -c 'import json,sys; assert json.load(sys.stdin)["role"] == "support"' < "$body"
check 200 'units?serialNumber=support-probe' "${support[@]}"
check 403 units "${support[@]}" "${json[@]}" -d '{}'
check 403 bench/entitlements "${support[@]}" "${json[@]}" -d '{}'
check 403 bench/grants "${support[@]}" "${json[@]}" -d '{}'
echo 'PASS: support can look up equipment and is denied enrollment, authorization and issuance.'
