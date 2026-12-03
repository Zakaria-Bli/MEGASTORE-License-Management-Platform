# Pilot requirements and acceptance

| ID | Requirement | Acceptance evidence |
|---|---|---|
| R01 | Record manufacturer, model, unit, supply reference and customer assignment. Keep printed and electronically observed identifiers separately. | An operator traces a licensed unit to a supply record. A duplicate electronic identity in the same identity namespace triggers review. |
| R02 | Restrict enrollment and issuance to authorized staff. | An installation requesting an unknown serial cannot create a supplied-unit record or grant. A read-only support user cannot issue a license. |
| R03 | Issue a versioned grant for one unit and product. | Repeating an issuance request with the same request ID returns the original result. A different application rejects the grant. |
| R04 | Authorize each live equipment session before performing licensed operations or consuming equipment events. | With units A and B connected and only A licensed, the application accepts licensed operations and events only for A. Replacing A with B at the same endpoint triggers a fresh check. |
| R05 | Verify signed grants locally under the deployment's offline policy. | Restarting offline works within the validity window. Changing the payload, signing key or product identifier causes rejection. |
| R06 | Renew, revoke and transfer authorizations with an audit trail. | After replacement, the new unit can activate, the old grant cannot renew, and the old installation stops using it once informed or once the grant expires. |
| R07 | Support technicians during rejection and outages. | Diagnostics distinguish unreachable equipment, unavailable equipment identity, unauthorized unit, expired grant, invalid signature and unavailable licensing service. |
| R08 | Record activations and administrative changes. | An administrator can reconstruct who issued, renewed, revoked or replaced a grant and when. Retries do not inflate activation counts. |

Physical acceptance records should include equipment model, firmware, adapter version, physical label, observed electronic identity, connection type and observed outcome. Capture data from both units before selecting the production identity scheme.
