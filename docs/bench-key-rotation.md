# Rehearse bench grant signing-key rotation

Run the following with the dependency directory from a trusted Java vectors bundle:

```bash
bash tools/operations/rehearse-rotation.sh /path/to/java-vectors.directory/lib
```

The rehearsal generates disposable P-256 keys in memory and tests the same signed grants
on both runtimes at a fixed time inside their validity windows. It models three client
configurations. The old key alone accepts the old grant. During overlap both keys are
trusted, and both grants pass. After retirement only the new grant passes. Every stage
rejects a third issuer and a signature carrying another key's identifier.

For a planned rotation, distribute the new public key alongside the old pin through a
trusted application update before switching the issuer to the new signing key. Allow
previously issued grants to expire, then deploy the new-only trust set. A disconnected
installation enforces retirement when its trust configuration is updated. Applications
can construct a verifier with Java's withTrustedKeys or .NET's WithTrustedKeys and the
trusted SPKI DER byte arrays. Existing single-key callers keep their pinned-key behavior.

This exercises bench grant verification. Rollout to installed applications, revocation
receipt verification, and recovery of long-disconnected sites require separate checks.
