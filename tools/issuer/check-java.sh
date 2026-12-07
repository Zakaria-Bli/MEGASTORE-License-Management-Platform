#!/usr/bin/env bash
set -euo pipefail
existing=${1:?Usage: bash tools/issuer/check-java.sh EXISTING_GRANT_UUID [--with-hf100]}
if (( $# > 2 )) || { (( $# == 2 )) && [[ $2 != --with-hf100 ]]; }; then
  echo "Usage: bash tools/issuer/check-java.sh EXISTING_GRANT_UUID [--with-hf100]" >&2
  exit 2
fi
cfg="${XDG_CONFIG_HOME:-$HOME/.config}/megastore-licensing"
set -a
source "$cfg/registry.env"
set +a
export MLMP_BENCH_KEY_FILE="$cfg/bench-issuer.pem"
pair=$(docker compose -f compose.registry.yaml -f compose.issuer.yaml exec -T db psql \
  -XqAt -F '|' -v ON_ERROR_STOP=1 -v grant="$existing" -U postgres -d licensing <<'SQL'
SELECT e."UnitId", e."ProductId" FROM bench_entitlements e JOIN bench_grants g
ON g."EntitlementId" = e."Id" WHERE g."Id" = :'grant'::uuid;
SQL
)
[[ -n "$pair" ]] || { echo "Existing grant not found." >&2; exit 1; }
IFS='|' read -r unit product <<< "$pair"
docker run --rm --user "$(id -u):$(id -g)" --entrypoint mvn \
  -v "$PWD/src/sdk/java:/work" -w /work maven:3.9-eclipse-temurin-8 \
  -Duser.home=/tmp -Dmaven.repo.local=/tmp/m2 -B clean package
trial=$(mktemp -d "$cfg/java-vectors.XXXXXXXX")
python3 tools/issuer/check.py "$cfg/bench-public.pem" "$unit" "$product" --export "$trial/grant.jwt"
PYTHONPATH=tools/issuer python3 - "$cfg/bench-public.pem" "$trial" "$unit" "$product" <<'PY'
import json
import sys
from pathlib import Path
from cryptography.hazmat.primitives import serialization
from check import request, signed_claims

pem, directory, unit_id, product = sys.argv[1:]
out = Path(directory)
key = serialization.load_pem_public_key(Path(pem).read_bytes())
claims = signed_claims((out / "grant.jwt").read_text().strip(), key)
unit = request("units/" + unit_id)
fixture = dict(product=product, model=unit["equipmentModelId"], serial=unit["serialNumber"],
               scheme=unit["identityScheme"], issuedAt=claims["iat"], grantId=claims["jti"])
(out / "fixture.json").write_text(json.dumps(fixture), encoding="utf-8")
(out / "public.der").write_bytes(key.public_bytes(serialization.Encoding.DER,
                                                  serialization.PublicFormat.SubjectPublicKeyInfo))
PY
cp src/sdk/java/target/bench-license-verifier-0.1.0.jar "$trial/verifier.jar"
cp -R src/sdk/java/target/lib "$trial/lib"
cp -R src/sdk/java/target/test-classes "$trial/vectors"
cp tools/issuer/run-vectors.cmd "$trial/"
docker run --rm --network none --user "$(id -u):$(id -g)" \
  -v "$trial:/fixtures:ro" -w /fixtures eclipse-temurin:8-jre \
  java -cp 'verifier.jar:lib/*:vectors' com.megastore.licensing.BenchVectors --live
if [[ ${2:-} == --with-hf100 ]]; then
  [[ "$product" == "bench-app" ]] || { echo "HF100 trial requires the bench-app product." >&2; exit 1; }
  sdk=${RFID_SDK_JAR:-"$PWD/../radar-software/RFIDReaderAPI.jar"}
  [[ -f "$sdk" ]] || { echo "Set RFID_SDK_JAR to the reader SDK path." >&2; exit 1; }
  mkdir "$trial/live"
  docker run --rm --network none --user "$(id -u):$(id -g)" --entrypoint javac \
    -v "$PWD/tools/equipment-diagnostics/hopeland:/src:ro" \
    -v "$sdk:/sdk/RFIDReaderAPI.jar:ro" -v "$trial:/trial" maven:3.9-eclipse-temurin-8 \
    -cp '/trial/verifier.jar:/trial/lib/*:/sdk/RFIDReaderAPI.jar' -d /trial/live \
    /src/Hf100Identity.java /src/Hf100LiveCheck.java
  cp tools/issuer/run-hf100.cmd "$trial/"
fi
umask 077
python3 -c 'import shutil,sys; shutil.make_archive(sys.argv[1], "zip", sys.argv[1])' "$trial"
echo "Windows test bundle: $trial.zip"
