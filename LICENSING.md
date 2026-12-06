# License contract and lifecycle

An entitlement represents the customer's commercial right. A signed grant carries a time-bounded authorization that the application can verify offline. This supports a perpetual sale with periodically refreshed offline authorization if MEGASTORE approves that policy.

### Proposed v1 wire contract

Use compact JWS with a JWT claims payload. The protected header contains `typ=megastore-license+jwt`, `alg=ES256` and a trusted key identifier in `kid`. All client implementations enforce the same profile.

| Claim | Meaning |
|---|---|
| iss, aud | Exact configured MEGASTORE issuer and a single registered product ID |
| sub, jti | Entitlement ID and unique immutable grant ID |
| iat, nbf, exp | Required UTC NumericDate values in seconds. Accept during the interval from nbf inclusive to exp exclusive. |
| schema, revision | Contract version and monotonically increasing entitlement revision |
| equipment | equipmentModelId, exact serialNumber and nullable identityScheme from the enrolled unit |
| features | Array of granted product capabilities. An absent capability grants no permission. |

Validate the protected header, signature, required claims, issuer, product, supported schema, validity interval and connected equipment identity before authorizing a session. Reject ambiguous or malformed claims. Treat identifiers as strings and preserve leading zeros. Define normalization from verified SDK output and share vectors across implementations.

### Lifecycle rules

- **Issue and activate.** Staff confirm supply provenance and an active entitlement. A successful installation activation records the installation reference and grant revision.
- **Renew.** Issue a higher revision for the same entitlement and retain the prior issuance record. The client records the highest accepted revision.
- **Revoke.** Record the time, actor and reason. Deny further issuance and deliver the revoked status at synchronization. Persist the decision locally. An isolated client can continue until its current grant expires.
- **Replace.** Record the old and replacement units and the transfer reason in one transaction, retire the old entitlement and authorize the replacement. An offline old grant retains its remaining validity period.
- **Expire or lose connection.** Stop new licensed operations on the affected session, retain diagnostic access and recheck identity and validity before resuming.

For bench tests use short-lived grants to exercise renewal and expiry. Product and support owners must choose the production offline interval, renewal lead time, clock tolerance and service process for permanently disconnected sites. Those choices determine the promised outage window and revocation delay.
