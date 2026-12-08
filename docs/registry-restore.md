# Rehearse a registry restore

With the existing Compose registry database running, use a saved Java vectors directory
whose grant is present in that database. Run the following from the repository root.

```bash
bash tools/operations/rehearse-restore.sh /path/to/java-vectors.directory
```

The script takes a consistent PostgreSQL custom-format backup while the registry remains online.
It prints the path to a private directory containing the archive and its SHA-256 checksum.
The archive contains registry records and signed grant tokens. Keep it under restricted access.

The restore runs in a fresh container using the source database image and a new volume.
The check queries all eight registry and issuer tables and compares one restored grant,
including its exact signed token, with the independent fixture. It also checks the linked
product, model, serial number and identity scheme. The temporary container and its volume
are removed on exit. The completed archive remains available even if verification fails.

Keep the final PASS line, checksum and printed table counts as rehearsal evidence.
Issuer keys, staff credentials and PostgreSQL cluster roles require separate recovery procedures.
