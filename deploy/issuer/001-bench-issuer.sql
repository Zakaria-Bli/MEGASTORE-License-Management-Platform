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
COMMIT;
