#!/usr/bin/env bash
set -euo pipefail
umask 077
fixture=$(realpath "${1:?Supply an unpacked Java vectors directory for a grant in this registry}")
test -s "$fixture/grant.jwt"
grant_id=$(python3 -c 'import json,sys,uuid; print(uuid.UUID(json.load(open(sys.argv[1]))["grantId"]))' "$fixture/fixture.json")
cd "$(dirname "$0")/../.."
cfg="${XDG_CONFIG_HOME:-$HOME/.config}/megastore-licensing"
set -a
source "$cfg/registry.env"
set +a
compose=(docker compose -f compose.registry.yaml)
source_id=$("${compose[@]}" ps -q db)
[[ -n "$source_id" ]] || { echo "Start the existing registry database first." >&2; exit 1; }
image=$(docker inspect -f '{{.Image}}' "$source_id")
mkdir -p "$cfg/backups"
run=$(mktemp -d "$cfg/backups/restore.XXXXXXXX")
archive="$run/registry.dump"
target=
cleanup() {
  if [[ -n "$target" ]]; then docker rm -fv "$target" >/dev/null; fi
  rm -f "$archive.partial"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

docker exec "$source_id" pg_dump -U postgres -d licensing --format=custom > "$archive.partial"
mv "$archive.partial" "$archive"
(cd "$run" && sha256sum registry.dump > SHA256SUMS && sha256sum -c SHA256SUMS)
echo "Backup: $archive"

# New anonymous volume, local sockets only, no published ports or Compose network.
target=$(docker run -d --network none -e POSTGRES_HOST_AUTH_METHOD=trust "$image")
ready=false
for ((i=0; i<60; i++)); do
  if docker exec "$target" pg_isready -qh 127.0.0.1 -U postgres; then ready=true; break; fi
  sleep 1
done
[[ $ready == true ]] || { echo "Restore database did not start." >&2; exit 1; }
docker exec "$target" createdb -U postgres -T template0 rehearsal
docker exec -i "$target" pg_restore -U postgres -d rehearsal --single-transaction --exit-on-error < "$archive"
sql=(docker exec -i "$target" psql -XqAt -U postgres -d rehearsal -v ON_ERROR_STOP=1)
"${sql[@]}" <<'SQL'
SELECT 'customers ' || count(*) FROM customers UNION ALL
SELECT 'products ' || count(*) FROM products UNION ALL
SELECT 'equipment_models ' || count(*) FROM equipment_models UNION ALL
SELECT 'units ' || count(*) FROM units UNION ALL
SELECT 'bench_entitlements ' || count(*) FROM bench_entitlements UNION ALL
SELECT 'bench_grants ' || count(*) FROM bench_grants UNION ALL
SELECT 'bench_revocations ' || count(*) FROM bench_revocations UNION ALL
SELECT 'bench_replacements ' || count(*) FROM bench_replacements;
SQL
"${sql[@]}" -v id="$grant_id" <<'SQL' | python3 tools/operations/check-restored-grant.py "$fixture"
SELECT json_build_object('token',g."Token",'grantId',g."Id",'issuedAt',g."IssuedAt",
    'product',p."Id",'serial',u."SerialNumber",'model',m."Id",'scheme',u."IdentityScheme")
FROM bench_grants g JOIN bench_entitlements e ON e."Id" = g."EntitlementId"
JOIN units u ON u."Id" = e."UnitId" JOIN equipment_models m ON m."Id" = u."EquipmentModelId"
JOIN products p ON p."Id" = e."ProductId" WHERE g."Id" = :'id'::uuid;
SQL
echo "PASS: isolated registry restore matched the saved grant and equipment record."
