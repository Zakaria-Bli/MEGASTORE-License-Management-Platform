# Architecture

Build a modular ASP.NET Core service with EF Core and PostgreSQL. The planned React/TypeScript staff portal calls the service through an authenticated API. Each participating application integrates a license verifier and an equipment adapter. Verifiers implement the same signed license contract and use shared test vectors across runtimes.

| Boundary | Data and responsibility |
|---|---|
| Equipment and customers | Manufacturer, model, unit, supply reference, identity namespace and value, commissioning evidence and customer assignment. Enforce uniqueness on the verified namespace/value pair. |
| Product catalog | Stable application identifier, supported features and enabled status. |
| Entitlements | Commercial right linking a customer, unit and product, term, status and replacement history. |
| Issuance | Immutable grant revisions, validity dates, signing-key identifier and issuance request ID. A signer holds the private key. |
| Activation and audit | Installation reference, grant revision and last synchronization. Record actor, action, time and reason for administrative changes. |
| Application integration | Read identity through the equipment adapter, validate the grant and authorize operations on that connection. Clear authorization on disconnect. |

### Main flows

1. Staff register a supplied unit and reconcile its electronic identity during commissioning. Activation can look up an existing entitlement but cannot enroll inventory.
2. An authorized issue request creates a pending revision under a unique request ID. The issuer signs the frozen claims, persists the completed artifact and audit event, then delivers it. A retry resumes pending work or returns the stored artifact.
3. A technician imports the grant into the participating application or obtains it through an authenticated commissioning workflow. The application can validate an imported grant using its local trusted public keys. Installation identity serves support and activation history.
4. On synchronization the service returns the current entitlement status and any renewed grant. The application persists the latest accepted status and revision atomically so an interrupted update does not discard the last usable grant.

### Equipment adapter contract

An adapter obtains the identity scheme and value from the active equipment session and reports when that session ends. The application passes that identity, its registered product ID and the signed grant to the verifier. It applies the decision to operations on that session. Each new connection requires a fresh decision, even when the endpoint is reused.
