\set ON_ERROR_STOP on
BEGIN;
CREATE TABLE IF NOT EXISTS bench_entitlements (
    "Id" uuid PRIMARY KEY,
    "UnitId" uuid NOT NULL REFERENCES units ("Id"),
    "ProductId" text NOT NULL REFERENCES products ("Id"),
    "Active" boolean NOT NULL,
    UNIQUE ("UnitId", "ProductId")
);
CREATE TABLE IF NOT EXISTS bench_grants (
    "RequestId" uuid PRIMARY KEY,
    "Id" uuid NOT NULL UNIQUE,
    "EntitlementId" uuid NOT NULL REFERENCES bench_entitlements ("Id"),
    "Revision" integer NOT NULL CHECK ("Revision" > 0),
    "IssuedAt" bigint NOT NULL,
    "Token" text NOT NULL,
    UNIQUE ("EntitlementId", "Revision")
);
CREATE TABLE IF NOT EXISTS bench_revocations (
    "EntitlementId" uuid PRIMARY KEY REFERENCES bench_entitlements ("Id"),
    "RevokedAt" timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "Reason" text NOT NULL
);
CREATE TABLE IF NOT EXISTS bench_replacements (
    "SourceId" uuid PRIMARY KEY REFERENCES bench_entitlements ("Id"),
    "SuccessorId" uuid NOT NULL UNIQUE REFERENCES bench_entitlements ("Id"),
    "TransferredAt" timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CHECK ("SourceId" <> "SuccessorId")
);
COMMIT;
