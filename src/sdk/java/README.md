# Java 8 bench grant verifier

From the repository root, start the configured bench issuer and database and run
`bash tools/issuer/check-java.sh EXISTING_GRANT_UUID`. This issues a fresh one-hour
grant for the same unit and product. Maven builds the SDK inside a Java 8 Docker
image. A second Java 8 container runs the fixture checks with networking disabled.

Extract the printed ZIP on Windows. In Command Prompt, from the extracted directory,
run `run-vectors.cmd "C:\path\to\application\jre\bin\java.exe"`. The fixture tests
use issuance time and the expiry boundary so they can be repeated later. Add
`--live` as the second argument to also check the current time during the grant term.

A consuming application constructs BenchGrantVerifier with its independently pinned
issuer public key (DER SubjectPublicKeyInfo), then calls verify with the compact
grant, configured product, model and identity read by its equipment adapter.
The fixture's metadata and public key are test inputs. This checkpoint exercises
signature and claim verification only. Live connection handling, persistent revision
and revocation checks belong in the application's authorization path.
