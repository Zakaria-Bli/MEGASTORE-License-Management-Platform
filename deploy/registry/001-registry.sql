BEGIN;
CREATE TABLE customers ("Id" text PRIMARY KEY, "Name" text NOT NULL);
CREATE TABLE products ("Id" text PRIMARY KEY, "Name" text NOT NULL);
CREATE TABLE equipment_models ("Id" text PRIMARY KEY, "Name" text NOT NULL);
CREATE TABLE units (
  "Id" uuid PRIMARY KEY,
  "EquipmentModelId" text NOT NULL REFERENCES equipment_models ("Id"),
  "SerialNumber" text COLLATE "C" NOT NULL,
  "SupplyReference" text NOT NULL,
  "IdentityScheme" text,
  "RegisteredAt" timestamptz NOT NULL,
  CONSTRAINT unique_model_serial UNIQUE ("EquipmentModelId", "SerialNumber")
);
COMMIT;
