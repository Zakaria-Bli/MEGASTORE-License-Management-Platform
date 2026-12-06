"""Online setup and assertions for the single-reader replacement bench trial."""
import argparse
from pathlib import Path
from uuid import UUID, uuid4

from cryptography.hazmat.primitives import serialization
from bench_signature import signed_claims
from check import request


def require(value, message):
    if not value:
        raise ValueError(message)


def issue(entitlement, expected=(201,)):
    return request("bench/grants", {"requestId": str(uuid4()), "entitlementId": entitlement}, expected)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("unit_id", type=UUID)
    parser.add_argument("product")
    parser.add_argument("public_key", type=Path)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    key = serialization.load_pem_public_key(args.public_key.read_bytes())
    target = request(f"units/{args.unit_id}")
    request("products", {"id": args.product, "name": "Replacement bench trial"}, (201,))
    old = request("units", {
        "equipmentModelId": target["equipmentModelId"], "serialNumber": "SYNTHETIC-" + str(uuid4()),
        "supplyReference": "SYNTHETIC-REPLACEMENT-TRIAL", "identityScheme": target["identityScheme"]
    }, (201,))
    source = request("bench/entitlements", {"unitId": old["id"], "productId": args.product})["id"]
    path = f"bench/entitlements/{source}/replace"
    reason = "Bench equipment replacement"
    transfer = {"replacementUnitId": target["id"], "reason": reason}

    request(path, dict(transfer, replacementUnitId=str(uuid4())), (400,))
    original = issue(source)
    old_claims = signed_claims(original["token"], key)
    require(old_claims["equipment"]["serialNumber"] == old["serialNumber"], "Unexpected source grant")
    print("PASS: failed transfer rolled back; source could still issue a signed grant.")

    result = request(path, transfer, (201,))
    require(request(path, transfer) == result, "Retry changed transfer")
    successor = result["successorId"]
    require(result["sourceId"] == source and successor != source, "Invalid transfer linkage")
    denial = issue(source, (409,))
    require(denial == "Entitlement is inactive.", "Unexpected source denial")
    # Issue directly against the returned entitlement so a separate authorization
    # request cannot hide a missing or inactive successor.
    replacement = issue(successor)
    claims = signed_claims(replacement["token"], key)
    require(claims["sub"] == successor and claims["aud"] == args.product
            and claims["equipment"] == {k: target[k] for k in
                ("equipmentModelId", "serialNumber", "identityScheme")}, "Unexpected replacement binding")
    for name, grant in [("source", original), ("replacement", replacement)]:
        (args.directory / (name + ".jwt")).write_text(grant["token"], encoding="ascii")
    print("PASS: transfer replayed, retired source cannot renew, successor grant matches the registered replacement.")


if __name__ == "__main__":
    main()
