# Issue a test license for an enrolled unit

The bench issuer issues one-hour ES256 grants under `urn:megastore:licensing:bench` for the single capability `bench.verify`. Its routes share the development registry staff check. The bench entitlement is explicit staff approval to exercise a unit and product pair. It confers no production rights. Keep bench keys separate from future production trust roots.

## Start the issuer

From the repository root, use the same shell environment and Compose project as the registry. These steps preserve the existing volume. The issuer SQL adds two tables. Running it again leaves existing grants in place.

```bash
cfg="${XDG_CONFIG_HOME:-$HOME/.config}/megastore-licensing"
set -a
source "$cfg/registry.env"
set +a
export MLMP_UID="$(id -u)" MLMP_GID="$(id -g)"
export MLMP_BENCH_KEY_FILE="$cfg/bench-issuer.pem"
if [ ! -e "$MLMP_BENCH_KEY_FILE" ]; then
  (umask 077; openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$MLMP_BENCH_KEY_FILE")
fi
openssl pkey -in "$MLMP_BENCH_KEY_FILE" -pubout -out "$cfg/bench-public.pem"
bench() { docker compose -f compose.registry.yaml -f compose.issuer.yaml "$@"; }
bench up -d --wait db &&
  bench exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d licensing < deploy/issuer/001-bench-issuer.sql &&
  bench up -d --force-recreate --no-deps api
bench logs -f api
```

When the API is listening, stop following logs with Ctrl+C. The private key stays outside the repository and is mounted read-only. Keep it across restarts to retain the same verification key.

## Run the checkpoint

Use an existing registered product ID or create a bench product once. For a 409, retrieve the existing product and confirm its identity.

```bash
base=http://127.0.0.1:5080/registry
curl -i -H "X-Registry-Key: $MLMP_STAFF_KEY" -H 'Content-Type: application/json' \
  "$base/products" -d '{"id":"bench-app","name":"Bench application"}'
```

Recover the unit UUID if needed, using the model and serial already enrolled on your bench. The following read-only lookup avoids creating another unit.

```bash
bench exec -T db psql -U postgres -d licensing -c 'SELECT "Id", "EquipmentModelId", "SerialNumber" FROM units ORDER BY "RegisteredAt" DESC;'
```

Run the independent check with Python 3 and the Python `cryptography` package installed (on Debian or Ubuntu the package is `python3-cryptography`). Replace UNIT_UUID with the value returned by enrollment.

```bash
python3 tools/issuer/check.py "$cfg/bench-public.pem" UNIT_UUID bench-app
```

Each run authorizes the pair or retrieves its existing entitlement. It creates one new grant and retries with the same request ID. The verifier uses the public key from the workstation, checks the signed equipment and product claims, and tests an altered payload. Short test grants and repeated runs are expected to remain in the bench database.

## HTTP contract

| POST route under /registry | JSON fields | Result |
|---|---|---|
| /bench/entitlements | unitId, productId | 200 with entitlement ID and active state for that pair |
| /bench/grants | entitlementId, requestId (UUID) | 201 with grant ID, signed token and revision; 200 with the identical stored grant on retry |

Inactive entitlements and request IDs reused for another entitlement return 409. Unknown entitlements return 404. A signing failure returns 503 and rolls the issuance transaction back. Concurrent requests for the same entitlement serialize through a PostgreSQL row lock. The successful grant row records the request, entitlement, revision and frozen signed artifact. Later staff identity and lifecycle work will add named operator attribution.

## Issue from the staff portal

With the issuer overlay running, open http://127.0.0.1:5080/staff/ and unlock the inventory.
Find the exact serial and check the model and unit ID on the matching row. Select the registered
software product and click **Issue one-hour bench grant**. This authorizes that unit and product
pair and issues a grant using the configured bench key. An inactive entitlement stays inactive.

Use **Download grant.jwt** on that row. Downloading again returns the same signed bytes.
Clicking **Issue one-hour bench grant** again after success creates a new revision. If a response
was interrupted, retry in the same browser tab with the same unit and product to recover the
pending request, including after refreshing and unlocking. Use the downloaded file with a
verifier configured for the same product and issuer public key.

## Compare Java 8 and .NET decisions

Use the unpacked directory from a trusted local run of `tools/issuer/check-java.sh`.
From the repository root run `bash tools/issuer/check-parity.sh /path/to/java-vectors.directory`.
Both runners use the saved issuer public key, signed grant and expected identity. They
check the grant ID at issuance and deny an altered signature, a time one second before
issuance, the exact expiry instant, a different product and a different serial number.
Historical fixtures work because these checks use the signed issuance time as their
reference. The script starts Docker toolchains and requires no running issuer or reader.

In a .NET 10 application, reference the Megastore.Licensing.Verifier project.
Construct BenchGrantVerifier with the independently trusted issuer public key in SPKI DER
format. Call Verify with the compact grant, configured product ID, connected equipment
model and serial, and the adapter's identity scheme. Verify uses the current UTC time
and returns the authenticated grant ID. A verification failure must block the licensed
operation. This stateless check covers the bench grant itself. Revision tracking and
synchronized revocation require separate client state.
