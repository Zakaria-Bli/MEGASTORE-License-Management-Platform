# ADR 001 · Central issuer and local hardware integration

Status · Proposed

Participating applications run at customer sites and may use different runtimes and equipment interfaces. Place inventory, entitlements and signing in an ASP.NET Core modular monolith backed by PostgreSQL. Keep the equipment session in the application that uses it. Define interoperability through the signed contract and shared fixtures.

This allows central commercial administration while a disconnected installation can still make local decisions. Each supported runtime needs a verifier and each hardware family needs an identity adapter. Revisit deployment boundaries if signing requires separate operational ownership or isolation.
