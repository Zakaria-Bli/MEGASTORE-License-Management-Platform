#!/usr/bin/env bash
set -euo pipefail
fixture=$(realpath "${1:?Supply the unpacked Java vectors directory from check-java.sh}")
cd "$(dirname "$0")/../.."
for file in fixture.json public.der grant.jwt; do test -s "$fixture/$file"; done
test -d "$fixture/lib" || { echo "Missing Java dependencies in fixture/lib" >&2; exit 1; }
opts=(--rm --network none --user "$(id -u):$(id -g)" -v "$fixture:/fixtures:ro")
docker run "${opts[@]}" -v "$PWD/src/sdk/java:/src:ro" -w /fixtures \
  --entrypoint sh maven:3.9-eclipse-temurin-8 -ec '
    mkdir /tmp/classes
    javac -cp "lib/*" -d /tmp/classes /src/src/main/java/com/megastore/licensing/BenchGrantVerifier.java \
      /src/src/test/java/com/megastore/licensing/BenchVectors.java
    java -cp "/tmp/classes:lib/*" com.megastore.licensing.BenchVectors
  '
docker run "${opts[@]}" -e DOTNET_CLI_HOME=/tmp -v "$PWD:/workspace" -w /workspace \
  mcr.microsoft.com/dotnet/sdk:10.0 dotnet run --project tools/issuer/dotnet-vectors -- /fixtures
echo "PASS: Java 8 and .NET accepted the same grant ID and denied all five negative cases."
