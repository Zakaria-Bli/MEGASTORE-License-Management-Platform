# Security and trust boundaries

MEGASTORE controls the equipment registry and issuer. Customer installations control their computer, clock and local files. For a serial-based identity scheme, the serial is an identifier reported by the equipment. A successful signature check authenticates MEGASTORE's grant. A copied serial or modified application binary can defeat a serial-only check on a customer-controlled computer.

| Exposure | Pilot control and remaining limitation |
|---|---|
| A compatible unit is enrolled as supplied | Require a supply reference and staff authorization. Log reconciliation of the label and electronic identity. |
| A license is edited or copied | Verify its signature and compare the bound identity and product on each equipment connection. A second unit reporting the same serial remains a limitation. |
| A signed grant is interpreted under the wrong key or profile | Pin allowed algorithms, issuer, product, token type and trusted public keys. Treat kid only as a lookup in that set. Reject unknown keys and versions. |
| Offline revocation or local rollback | Bound offline validity, remember received revocations and check for clock rollback. A hostile administrator can restore local state. Agree on that residual risk before launch. |
| Signing-key compromise | Limit signing access to the issuer service, use a managed non-exportable production key, audit use and rehearse rotation. Distribute replacement trust material before issuing with a new key. Disconnected installations need an explicit recovery path. |
| Unlicensed device events enter an authorized stream | Associate authorization with the equipment session and discard events received before authorization or after disconnection. Exercise reconnect and concurrent-session cases. |

For each equipment family, establish whether its identifier is factory-assigned, how servicing affects it, and whether the equipment can prove possession of a per-device key. If available, enroll the public key against the supply record and add a distinct authentication scheme with a fresh challenge on connection.

Relevant standards include [RFC 7518, JSON Web Algorithms](https://www.rfc-editor.org/rfc/rfc7518) and [RFC 8725, JWT Best Current Practices](https://www.rfc-editor.org/rfc/rfc8725).
