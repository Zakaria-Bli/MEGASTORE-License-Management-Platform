# ADR 003 · Time-bounded signed offline grants

Status · Proposed, production durations pending

Customer sites may lose external connectivity. Issue application- and equipment-bound ES256 grants with an explicit expiry. Bundle trusted verification keys with the client and keep the signing key under issuer control. Support manual delivery and periodic online refresh.

The offline interval sets both the maximum expected service interruption the customer can tolerate between refreshes and the potential delay before revocation takes effect, subject to the trustworthiness of client time. Remaining validity at the start of an outage determines actual continuity. Review this choice if a contract requires indefinite disconnected operation or immediate revocation.
