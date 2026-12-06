"""Synchronize the permanent bench revocation decision for one signed grant."""
import argparse
from pathlib import Path
from uuid import UUID
from cryptography.hazmat.primitives import serialization
from bench_signature import signed_claims
from check import request
from offline_hf100 import save_revocation, state_path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("grant", type=Path)
    parser.add_argument("public_key", type=Path)
    args = parser.parse_args()
    key = serialization.load_pem_public_key(args.public_key.read_bytes())
    grant = signed_claims(args.grant.read_text(encoding="ascii").strip(), key)
    if grant["iss"] != "urn:megastore:licensing:bench":
        raise ValueError("Unexpected issuer")
    entitlement = str(UUID(grant["sub"]))
    reply = request(f"bench/entitlements/{entitlement}/revocation", expected=(200, 204))
    if reply is None:
        print("No revocation receipt available. Existing local decisions retained.")
        return
    save_revocation(state_path(), reply["receipt"], key, grant["aud"], entitlement)
    print("Synchronized signed revocation for", entitlement)


if __name__ == "__main__":
    main()
