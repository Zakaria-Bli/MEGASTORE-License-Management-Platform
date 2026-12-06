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
product="replacement-$(python3 -c 'import uuid; print(uuid.uuid4())')"
trial=$(mktemp -d "$cfg/replacement.XXXXXXXX")
python3 tools/issuer/replacement_trial.py "$unit" "$product" "$cfg/bench-public.pem" "$trial"
python3 tools/issuer/sync_revocation.py "$trial/source.jwt" "$cfg/bench-public.pem"
trap 'bench start api' EXIT
bench stop api
# Simulate only the retired unit's identity read. The replacement check below uses hardware.
PYTHONPATH=tools/issuer python3 - "$trial/source.jwt" "$cfg/bench-public.pem" "$product" <<'PY'
import sys
from pathlib import Path
from cryptography.hazmat.primitives import serialization
from offline_hf100 import authorize, state_path
token = Path(sys.argv[1]).read_text()
key = serialization.load_pem_public_key(Path(sys.argv[2]).read_bytes())
try:
    authorize(token, key, sys.argv[3], "simulated", "0",
              lambda host, port, sn: 0 if sn.startswith("SYNTHETIC-") else 1, state=state_path())
except ValueError as exc:
    if str(exc) != "Entitlement revoked":
        raise
else:
    raise SystemExit("FAIL: retired entitlement authorized after synchronization")
print("PASS: synchronized source grant denied offline (simulated retiring unit).")
PY
python3 tools/issuer/offline_hf100.py "$trial/replacement.jwt" "$cfg/bench-public.pem" "$product" "$host" "$port"
echo "PASS: equipment replacement completed; physical replacement authorized offline."
