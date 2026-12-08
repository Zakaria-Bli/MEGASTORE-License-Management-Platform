# Register an equipment unit locally

Register each equipment model once. Enroll stock with its model ID, serial number and supply reference. The optional identity scheme describes how the adapter read the serial. Customer and product catalogs remain independent.

## Start the development environment

Stop the standalone API if it occupies port 5080. From the repository root, run these commands in Bash or Zsh. The first block creates a private environment file on first use. Keep it across restarts because the database volume retains its original password.

```bash
envfile="${XDG_CONFIG_HOME:-$HOME/.config}/megastore-licensing/registry.env"
mkdir -p "$(dirname "$envfile")"
if [ ! -e "$envfile" ]; then
  (umask 077
   printf 'MLMP_DB_PASSWORD=%s\nMLMP_STAFF_KEY=%s\n' \
     "$(openssl rand -hex 32)" "$(openssl rand -hex 32)" > "$envfile")
fi
set -a
source "$envfile"
set +a
export MLMP_UID="$(id -u)" MLMP_GID="$(id -g)"
docker compose -f compose.registry.yaml up -d
docker compose -f compose.registry.yaml logs -f api
```

Once the API reports that it is listening, press Ctrl+C to leave the log viewer. Run the smoke check in the same shell. Each invocation creates new synthetic records in the local database.

```bash
bash tools/registry/smoke.sh
```

The local API requires a development credential on every registry endpoint. It enables the registry only in the Development environment with a configured database. Use this shared development credential for a single operator at the bench. Production access requires staff identities, authorization and attribution of administrative actions.

## Staff inventory portal

Open `http://127.0.0.1:5080/staff` in the local development environment.
Enter the value of `MLMP_STAFF_KEY` from your registry environment file.
The page holds this key in memory until you lock or reload the portal.

Use **Find equipment** to look up an exact serial across registered models.
To enroll a unit, select an existing model and enter its serial and supply
reference. Identity scheme is optional. The registry enforces model and serial
uniqueness. Select **Find unit** after enrollment to read back the saved unit.
Use **Lock portal** when finished.

## Register the pilot

Use a stable catalog key for each equipment model. If the key exists, GET its record before reusing it. Enter the observed serial exactly, preserving case and leading zeros.

```bash
base=http://127.0.0.1:5080/registry
headers=(-H "X-Registry-Key: $MLMP_STAFF_KEY" -H 'Content-Type: application/json')
curl -i "${headers[@]}" "$base/equipment-models" -d '{"id":"example-model","name":"Example model"}'
curl -i "${headers[@]}" "$base/units" -d '{
  "equipmentModelId":"example-model",
  "serialNumber":"001234",
  "supplyReference":"REPLACE_WITH_RECEIVING_REFERENCE"
}'
```

Supply `identityScheme` as an optional lowercase key, for example `"identityScheme":"example.baseband-serial"`. Omission and JSON null both store null. Duplicate enrollment returns 409 for the same model and serial regardless of scheme. An unknown model returns 400. A successful enrollment returns 201 with a Location header for readback.

## Reset an earlier development database

PostgreSQL runs `deploy/registry/001-registry.sql` when it initializes an empty data directory. Restarting the stack reuses its existing database. For a clean reset, load the same environment file and use the same Compose project name as the original startup.

Inspect the project's containers and volume first:

```bash
docker compose -f compose.registry.yaml ps -a
docker compose -f compose.registry.yaml volumes
```

If you need any existing registry records, export them before resetting. With the database running, this command must exit successfully before proceeding:

```bash
backup=$(mktemp /tmp/mlmp-registry-before-reset.XXXXXX)
docker compose -f compose.registry.yaml exec -T db pg_dump -U postgres -d licensing -Fc > "$backup"
```

The following reset deletes the registry database volume and its contents. The environment file stays on the host.

```bash
docker compose -f compose.registry.yaml down --volumes
docker compose -f compose.registry.yaml up -d
docker compose -f compose.registry.yaml logs -f api
```

After the API starts, leave the log viewer with Ctrl+C, then run `bash tools/registry/smoke.sh`. For routine shutdown, use `down` without the volume flag.

## Read-only support access

The operator key retains inventory and issuance access. A separate optional support key
allows staff to find supplied units by exact serial number. The API checks access on
every request. The support key grants access to GET /registry/access and GET /registry/units.
Other routes reject the support key.

From the repository root, load the existing bench settings and enable support access once:

```bash
cfg="${XDG_CONFIG_HOME:-$HOME/.config}/megastore-licensing"
envfile="$cfg/registry.env"
if ! grep -q '^MLMP_SUPPORT_KEY=' "$envfile"; then
  printf '\nMLMP_SUPPORT_KEY=%s\n' "$(openssl rand -hex 32)" >> "$envfile"
fi
set -a
source "$envfile"
set +a
export MLMP_UID="$(id -u)" MLMP_GID="$(id -g)"
export MLMP_BENCH_KEY_FILE="$cfg/bench-issuer.pem"
docker compose -f compose.registry.yaml -f compose.issuer.yaml up -d --force-recreate --no-deps api
```

After the API starts, run `bash tools/registry/check-support.sh` with the issuer overlay
enabled. Open the staff portal with the support key and look up an enrolled serial.
The result should show equipment details. Enrollment and issuance controls should be hidden.
Lock the portal and unlock with the operator key to see those controls again.

## Inventory and licensing access

Inventory staff can search for a unit, list equipment models and enroll units. Licensing
staff can search for a unit, list products, authorize an entitlement and issue a grant.
The development operator retains full access, including catalog maintenance, replacement
and revocation. Each configured role requires a different key.

Run the following from the repository root in the same shell as the support setup:

```bash
for name in MLMP_INVENTORY_KEY MLMP_LICENSING_KEY; do
  if ! grep -q "^${name}=" "$envfile"; then
    printf '\n%s=%s\n' "$name" "$(openssl rand -hex 32)" >> "$envfile"
  fi
done
set -a
source "$envfile"
set +a
docker compose -f compose.registry.yaml -f compose.issuer.yaml up -d --force-recreate --no-deps api
```

Once the API is listening, run `bash tools/registry/check-roles.sh`. This creates a
synthetic model, product, unit, entitlement and grant. Then unlock the portal with
each key and search for a registered serial. Inventory should see enrollment.
Licensing should see issuance on the matching row. Support should see lookup alone.
