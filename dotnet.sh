dotnet() {
  docker run --rm -it \
    --user "$(id -u):$(id -g)" \
    -e DOTNET_CLI_HOME=/tmp \
    -v "$PWD:/workspace" \
    -w /workspace \
    -p 127.0.0.1:5080:5080 \
    mcr.microsoft.com/dotnet/sdk:10.0 \
    dotnet "$@"
}
