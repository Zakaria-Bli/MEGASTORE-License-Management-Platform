#!/usr/bin/env bash
set -euo pipefail
: "${MLMP_STAFF_KEY:?Load the development registry environment first}"
base=http://127.0.0.1:5080/registry
tmp=$(mktemp)
trap 'rm -f "$tmp"' EXIT
request() {
  local expected=$1 method=$2 path=$3 status
  shift 3
  status=$(curl -sS -o "$tmp" -w '%{http_code}' -X "$method" "$base/$path" "$@")
  if [[ $status != "$expected" ]]; then
    echo "$method $path returned $status (expected $expected)" >&2
    cat "$tmp" >&2
    exit 1
  fi
}
key=(-H "X-Registry-Key: $MLMP_STAFF_KEY")
json=(-H 'Content-Type: application/json')
id=$(openssl rand -hex 8)
request 401 GET "customers/$id"
request 201 POST customers "${key[@]}" "${json[@]}" -d "{\"id\":\"$id\",\"name\":\"Bench customer\"}"
request 201 POST products "${key[@]}" "${json[@]}" -d "{\"id\":\"$id\",\"name\":\"Bench product\"}"
request 201 POST equipment-models "${key[@]}" "${json[@]}" -d "{\"id\":\"$id\",\"name\":\"Bench model\"}"
payload="{\"equipmentModelId\":\"$id\",\"serialNumber\":\"00$id\",\"supplyReference\":\"TEST-$id\"}"
enroll() { request "$1" POST units "${key[@]}" "${json[@]}" -d "$2"; }
enroll 201 "$payload"
unit=$(python3 -c 'import json,sys;print(json.load(sys.stdin)["id"])' < "$tmp")
request 401 GET equipment-models
request 401 GET "units?serialNumber=00$id"
request 200 GET equipment-models "${key[@]}"
python3 -c 'import json,sys; assert any(m["id"]==sys.argv[1] for m in json.load(sys.stdin))' "$id" < "$tmp"
request 200 GET "units?serialNumber=00$id" "${key[@]}"
python3 -c 'import json,sys; assert [u["id"] for u in json.load(sys.stdin)]==[sys.argv[1]]' "$unit" < "$tmp"
request 200 GET "units?serialNumber=missing-$id" "${key[@]}"
python3 -c 'import json,sys; assert json.load(sys.stdin)==[]' < "$tmp"
request 200 GET "units/$unit" "${key[@]}"
python3 -c 'import json,sys; r=json.load(sys.stdin); assert r["identityScheme"] is None and all(r[k]==v for k,v in json.loads(sys.argv[1]).items())' "$payload" < "$tmp"
for scheme in null '"demo.serial"' '"other.serial"'; do
  enroll 409 "${payload%\}},\"identityScheme\":$scheme}"
done
enroll 400 "${payload%\}},\"identityScheme\":\"invalid scheme\"}"
second=${payload/00$id/01$id}
enroll 201 "${second%\}},\"identityScheme\":\"demo.serial\"}"
python3 -c 'import json,sys; assert json.load(sys.stdin)["identityScheme"]=="demo.serial"' < "$tmp"
third=${payload/00$id/02$id}
enroll 201 "${third%\}},\"identityScheme\":null}"
echo "Passed: minimal enrollment, optional scheme, exact readback and duplicate rejection."
