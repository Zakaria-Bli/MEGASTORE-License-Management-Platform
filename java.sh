# Source this file and run commands from the licensing repository root.
java() {
  local sdk
  sdk=${RFID_SDK_JAR:-"$PWD/../radar-software/RFIDReaderAPI.jar"}
  if [ ! -r "$sdk" ] || [ ! -f "$sdk" ]; then
    echo "Set RFID_SDK_JAR to the absolute path of RFIDReaderAPI.jar." >&2
    return 2
  fi

  docker run --rm \
    --user "$(id -u):$(id -g)" \
    --mount "type=bind,src=$PWD,dst=/workspace,readonly" \
    --mount "type=bind,src=$sdk,dst=/sdk/RFIDReaderAPI.jar,readonly" \
    --workdir /workspace \
    eclipse-temurin:21-jdk \
    java "$@"
}
