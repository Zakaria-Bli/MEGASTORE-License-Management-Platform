# Delivery milestones

| Phase | Deliverable | Exit evidence |
|---|---|---|
| 0 | Product and architecture baseline | Product and engineering review the scope, trust assumptions, pilot criteria and open decisions below. |
| 1 | Repository bootstrap | Documented local startup, build and CI for the .NET solution. |
| 2 | Read-only equipment diagnostic — succeeded (single-unit pilot) | Repeated independent reads of the available unit returned the same 16-character identity and matched its printed label exactly. The project owner accepted this result for the pilot. Power-cycle persistence is unconfirmed. Compare identities across units when a second unit becomes available. |
| 3 | Registries | Staff enroll the unit using equipmentModelId, serialNumber and supplyReference. The optional identityScheme records the read method. Duplicate model/serial pairs are rejected. |
| 4 | Issuer | Produce a signed fixture. Verify required claims, entitlement status, signing failures and idempotent retry. |
| 5 | Offline lifecycle | Demonstrate issue, import, outage, restart, expiry, renewal, revocation and replacement with short test windows. |
| 6 | First client verifier | Verify issuer fixtures on the participating application's supported runtime, including altered, expired and wrong-product grants. |
| 7 | Application integration pilot | Run the multi-unit and same-endpoint replacement scenarios on the application's deployment platform. Capture operator-visible results. |
| 8 | Staff portal — passed in development | Inventory staff enrolled equipment, licensing staff issued a grant, and support staff looked up a unit by serial number. API checks confirmed that requests outside the assigned permissions were denied. The pilot application accepted a portal-issued grant and read tags on the enrolled unit. |
| 9 | Additional client SDK — passed for stateless verification | Java 8 and .NET 10 accepted the same signed grant ID at issuance. Both rejected an altered signature, use before issuance, use at expiry, a different product and a different equipment serial. |
| 10 | Production readiness | Registry restore passed in isolation. All eight tables were readable and the restored signed grant and linked equipment matched the saved fixture. Java 8 and .NET passed the isolated signing-key overlap and retirement rehearsal. The [disconnected-site recovery rehearsal](docs/operations/disconnected-site-recovery.md) passed on one Windows installation with the issuer offline. The updated application authorized the unit and read a tag before and after restart. The project owner [accepted the single-unit pilot](docs/acceptance/single-unit-pilot.md) on 2026-12-08. Multi-unit acceptance and production rollout remain open. |

### Decisions and dependencies

| Owner | Decision or evidence | Needed by |
|---|---|---|
| Integration engineer and equipment supplier | Identify which identity the equipment exposes and establish its persistence, uniqueness and any equipment authentication capabilities. | Equipment enrollment design freeze |
| Application maintainer | Locate source, confirm build process and identify the connection and event-processing entry points. | Application integration |
| Product and support | Select offline validity, renewal and replacement terms and decide how to handle sites that never synchronize. | Customer rollout |
| Operations | Choose production identity provider, signing-key custody, backup ownership and audit retention. | Production deployment |
