# Single-unit licensing pilot sign-off

**Decision requested:** Accept the demonstrated licensing and offline recovery behavior for the single unit identified below. **Owner decision:** Pending. Customer rollout and multi-unit acceptance are separate decisions.

## Tested configuration

| Item | Operator-reported evidence |
|---|---|
| Equipment | Hopeland Sharp 100, model HF100. Printed and electronically observed serial `1000HF0124100083` matched on repeated reads. |
| Connection | Ethernet/TCP, pilot endpoint `192.168.1.116:9090`. Firmware read returned `V1.22`. |
| Application | Windows gateway with bundled Java 8u202. The diagnostic read the baseband serial. An independent adapter version was not recorded. |
| Grant | ASP.NET bench issuer, signed one-hour grant. Ordinary portal issuance used product `bench-app`. The recovery rehearsal used an isolated trial product and disposable keys. |

## Confirmed results

| Check | Observed outcome |
|---|---|
| Portal to equipment | Staff issued a grant for the enrolled unit. The matching gateway authorized at startup and read a tag. Development API checks enforced inventory, licensing and read-only support permissions. |
| Offline lifecycle | A renewed revision survived verifier restart, and the older revision was denied. A synchronized revocation persisted across restart and blocked an unexpired grant. |
| Runtime parity | Java 8 and .NET 10 accepted the same signed grant ID and denied an altered signature, use before issuance, use at expiry, a wrong product and a wrong serial. |
| Registry recovery | An isolated database restore produced eight readable tables. The signed grant and linked equipment record matched the independently saved fixture. |
| Signing-key transition | Both verifiers accepted the old and new keys during overlap and rejected the retired key afterward. |
| Disconnected Windows recovery, 2026-12-08 | With the issuer offline, the old gateway rejected the new grant. The updated gateway authorized the connected unit at startup and read a tag. After restart under the same Windows account, it again authorized and read a tag. The operator confirmed the expected result. |

## Outstanding evidence

- **Two physical readers (R04).** Connect two units of the same model, license only one, and record which operations and tag events the application accepts for each.
- **Replacement at the same endpoint (R04).** Substitute the second reader at the original endpoint and verify the application checks the new serial before accepting inventory. Record both physical labels, observed serials and operator-visible outcomes.
- **Identity persistence.** Repeat the serial read after a reader power cycle. Record the adapter version when available. A cable reconnect and an application restart exercise different conditions.
- **Production readiness.** Keep the rollout decisions in the roadmap open, including staff identity and audit attribution, key custody and offline operating terms. A serial match on one reader establishes the observed binding for this pilot. Resistance to serial impersonation remains unverified.

## Owner decision

Record the owner, date, decision (accepted, accepted with conditions, or deferred) and any conditions here after review. The decision applies to the tested single-unit configuration and leaves the outstanding checks above open.
