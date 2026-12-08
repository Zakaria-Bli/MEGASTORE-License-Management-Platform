#!/usr/bin/env bash
set -euo pipefail
lib=$(realpath "${1:?Supply the lib directory from a trusted unpacked Java vectors bundle}")
test -d "$lib"
cd "$(dirname "$0")/../.."
umask 077
trial=$(mktemp -d)
trap 'rm -rf "$trial"' EXIT
python3 tools/operations/rotation-fixture.py "$trial"
opts=(--rm --network none --user "$(id -u):$(id -g)" -v "$trial:/trial:ro")
docker run "${opts[@]}" -v "$lib:/libjars:ro" -v "$PWD:/src:ro" -w /trial \
  --entrypoint sh maven:3.9-eclipse-temurin-8 -ec '
    mkdir /tmp/classes
    javac -cp "/libjars/*" -d /tmp/classes /src/src/sdk/java/src/main/java/com/megastore/licensing/BenchGrantVerifier.java \
      /src/tools/operations/RotationVectors.java
    java -cp "/tmp/classes:/libjars/*" com.megastore.licensing.RotationVectors
  '
docker run "${opts[@]}" -e DOTNET_CLI_HOME=/tmp -v "$PWD:/workspace" -w /workspace \
  mcr.microsoft.com/dotnet/sdk:10.0 dotnet run --project tools/issuer/dotnet-vectors -- --rotation /trial
echo "PASS: Java 8 and .NET enforced signing-key overlap and retirement."
