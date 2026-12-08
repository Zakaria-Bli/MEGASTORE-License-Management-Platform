# Recover a disconnected installation after signing-key retirement

Use this procedure when a site missed the trust update and its installed application still trusts the retired issuer. The endpoint may remain disconnected from the licensing service throughout recovery. It needs local access to the equipment. Perform issuance at a connected operator workstation.

## Identify the installed configuration

1. Record the application version, actual launch path, operating-system account, configured product, observed equipment serial, local UTC time and exact denial. Compare the clock against a trusted time source. Capture the installed package identifier and public-key fingerprint from the release record.
2. For the Windows pilot, use Command Prompt in the directory containing the active `run-licensed.cmd` and `gateway-licensed.jar`. Run `certutil -hashfile gateway-licensed.jar SHA256`. Match the digest to the trusted release inventory. The pilot reads one public key from the JAR and reads `grant.jwt` beside the launcher. A loose public key beside the grant has no effect.
3. If the active package is unknown, transfer a copy of its JAR to the support workstation for read-only inspection. Run the following with Bash, unzip and OpenSSL. Compare the resulting product and key ID with independently trusted release information. The key ID is base64url-encoded SHA-256 of the DER public key.

```bash
set -o pipefail
unzip -p gateway-licensed.jar product.txt
unzip -p gateway-licensed.jar bench-public.der |
  openssl dgst -sha256 -binary | openssl base64 -A | tr '+/' '-_' | tr -d '='
printf '\n'
```

If the current pin already matches the issuer, investigate the reported denial before replacing the application. Check the grant validity window, product, live identity, revision and revocation status. If the connected equipment identity cannot be obtained, restore the equipment connection first.

## Prepare the recovery package

1. At the connected workstation, look up the exact supplied unit and product. Confirm the entitlement is active. For a revoked entitlement, stop and route the case to licensing. Equipment replacement requires the replacement workflow.
2. Obtain an approved client release containing the current public key. For the single-pin pilot use the standard product build with the new pin. After retirement, distribute the new-only configuration. Establish the expected package SHA-256 digest through an authenticated channel independent of the transfer media.
3. Issue a fresh grant for the same entitlement. Record the grant ID, revision and expiry in UTC. The bench grant lasts one hour. Schedule the transfer accordingly. If the site cannot receive it in time, arrange another issuance window.
4. Transfer the approved application package and signed grant offline. Keep signing keys and staff credentials at the connected workstation. Include any applicable signed revocation receipts for other affected entitlements. The pilot receipt importer uses the packaged pin. Obtain a current-key receipt from the issuer for a revoked entitlement if its old-key receipt can no longer be verified.

## Install and verify at the site

1. Stop the application. Verify the transferred package digest against the independently obtained value before running anything. Extract it into a new directory. Keep the existing device configuration, application data and operating-system account. Preserve the licensing state across the update. The Windows pilot stores revision and revocation records under `%LOCALAPPDATA%\MEGASTORE\Licensing\bench`.
2. For the Windows pilot, place the fresh grant at `grant.jwt` beside the new launcher. From that directory, import applicable receipts before starting operations, then launch with the existing application's path. Substitute the actual paths at the site.

```cmd
import-revocation.cmd "C:\path\to\existing-app" "C:\transfer\receipt.jwt"
```

Run the import command only when a receipt applies. Check that it succeeds before continuing.

```cmd
run-licensed.cmd "C:\path\to\existing-app"
```

3. With licensing-service connectivity still unavailable, confirm authorization at startup and perform one licensed operation on the enrolled unit. Restart under the same account and repeat. Verify that the site's usual shortcut or service now launches the validated package.
4. Record the installation identifier, product, equipment identity, previous and new release digests and key IDs, grant ID and revision, UTC times, startup result, observed operation and restart result. Keep tokens and secrets out of the support record.

## If recovery fails

| Observation | Operator action |
|---|---|
| Package digest differs or its source cannot be authenticated | Stop installation and obtain a verified package. |
| Header or signature denied | Recheck the active launch path and trusted pin. Have licensing verify the exact downloaded artifact and issuer. |
| Grant outside validity window | Check actual UTC time and arrange a fresh grant when necessary. |
| Product or equipment denied | Compare installed product, enrolled model and live serial with the requested entitlement. |
| Older or conflicting revision | Preserve local state and reconcile the issuer history with the highest accepted revision. Escalate a restored issuer with stale history. |
| Revoked or unreadable local state | Keep licensed operations blocked and escalate to licensing or support. Preserve evidence for recovery. |

If the new software fails, keep the installation out of licensed service until a trusted build with the current pin is available. Reinstalling a retired pin or clearing local revision and revocation records would undo the controls this procedure preserves.
