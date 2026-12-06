# MEGASTORE License Management Platform

Phase 0 design baseline · 3 December 2026 · Proposed for engineering and product review

MEGASTORE issues application-specific licenses for equipment it supplies. Each participating application uses the same license contract and obtains equipment identity through its own integration.

## Run the API locally

From the repository root in Bash or Zsh, with Docker running and port 5080 available, load the wrapper and build the solution. The wrapper mounts the current directory and runs the .NET 10 SDK inside a container.

```bash
source ./dotnet.sh
dotnet build Megastore.Licensing.slnx
dotnet run --project src/server/Megastore.Licensing.Api \
  --no-launch-profile -- --urls http://0.0.0.0:5080
```

In another terminal, check the published loopback port.

```bash
curl -i http://127.0.0.1:5080/health
```

Expect HTTP 200 and the body `Healthy`. Stop the API with Ctrl+C before running another wrapper command, since each invocation reserves port 5080.

For the PostgreSQL-backed development registry, use the [registry walkthrough](docs/registry-development.md).

## Continuous integration

To issue and verify a local test license for an enrolled unit, follow the [bench issuance walkthrough](docs/bench-issuance.md).

GitHub Actions builds the solution in Release configuration on pushes to `main` and pull requests targeting `main`. The job uses the .NET 10 SDK container directly. See the [build workflow](.github/workflows/build.yml).

## Platform documents

| Document | Review question |
|---|---|
| [Product](PRODUCT.md) | Who uses the pilot and what constitutes success? |
| [Requirements](REQUIREMENTS.md) | Which observable behaviors must pass? |
| [Architecture](ARCHITECTURE.md) | Who owns each record and where does enforcement run? |
| [Licensing](LICENSING.md) | What does a signed grant contain and when is it usable? |
| [Security](SECURITY.md) | What protection does the pilot provide? |
| [Roadmap](ROADMAP.md) | What evidence is required at each milestone? |
| [Architecture decisions](docs/adr/README.md) | Which assumptions would cause us to revisit the design? |
