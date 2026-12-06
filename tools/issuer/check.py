"""Exercise the local bench issuer using a separately trusted public key."""
import argparse
import base64
import hashlib
import json
import os
import time
import uuid
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import Request, urlopen

from cryptography.exceptions import InvalidSignature
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec, utils


def encode(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode()


def decode(text):
    raw = base64.b64decode(text + "=" * (-len(text) % 4), altchars=b"-_", validate=True)
    if encode(raw) != text:
        raise ValueError("Invalid base64url encoding")
    return raw


def signed_claims(token, key):
    header, payload, sig = token.split(".")
    public_der = key.public_bytes(serialization.Encoding.DER,
                                  serialization.PublicFormat.SubjectPublicKeyInfo)
    expected_header = {"alg": "ES256", "typ": "megastore-license+jwt",
                       "kid": encode(hashlib.sha256(public_der).digest())}
    if json.loads(decode(header)) != expected_header or not isinstance(key.curve, ec.SECP256R1):
        raise ValueError("Unexpected signing profile")
    raw = decode(sig)
    if len(raw) != 64:
        raise ValueError("Invalid signature length")
    r, s = int.from_bytes(raw[:32], "big"), int.from_bytes(raw[32:], "big")
    key.verify(utils.encode_dss_signature(r, s), f"{header}.{payload}".encode(),
               ec.ECDSA(hashes.SHA256()))
    return json.loads(decode(payload))


def request(path, body=None, expected=(200,)):
    req = Request("http://127.0.0.1:5080/registry/" + path,
                  headers={"X-Registry-Key": os.environ["MLMP_STAFF_KEY"],
                           "Content-Type": "application/json"},
                  data=None if body is None else json.dumps(body).encode())
    try:
        with urlopen(req, timeout=15) as response:
            status, data = response.status, response.read()
    except HTTPError as exc:
        status, data = exc.code, exc.read()
    if status not in expected:
        raise ValueError(f"{path}: HTTP {status}, expected {expected}: {data[:180]!r}")
    return json.loads(data) if data else None


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("public_key", type=Path)
    parser.add_argument("unit_id", type=uuid.UUID)
    parser.add_argument("product_id")
    args = parser.parse_args()
    key = serialization.load_pem_public_key(args.public_key.read_bytes())
    unit = request(f"units/{args.unit_id}")
    request("products/" + args.product_id)
    entitlement = request("bench/entitlements", {"unitId": unit["id"], "productId": args.product_id})
    body = {"requestId": str(uuid.uuid4()), "entitlementId": entitlement["id"]}
    grant = request("bench/grants", body, (201,))
    retry = request("bench/grants", body)
    if retry != grant:
        raise ValueError("Retry changed the grant")
    claims = signed_claims(grant["token"], key)
    expected = {"iss": "urn:megastore:licensing:bench", "aud": args.product_id,
                "sub": entitlement["id"], "jti": grant["id"], "schema": 1,
                "revision": grant["revision"], "features": ["bench.verify"],
                "equipment": {k: unit[k] for k in ("equipmentModelId", "serialNumber", "identityScheme")}}
    if any(claims[k] != value for k, value in expected.items()):
        raise ValueError("Signed claims differ from registry or grant")
    if not (claims["iat"] == grant["issuedAt"] == claims["nbf"] <= time.time() < claims["exp"]
            and claims["exp"] - claims["iat"] == 3600):
        raise ValueError("Invalid bench validity period")
    header, _, sig = grant["token"].split(".")
    changed = encode(json.dumps(dict(claims, aud="modified-product")).encode())
    try:
        signed_claims(f"{header}.{changed}.{sig}", key)
    except InvalidSignature:
        pass
    else:
        raise ValueError("Modified payload accepted")
    print(f"Passed: grant {grant['id']}, revision {grant['revision']}, signature, claims, replay and tamper check.")


if __name__ == "__main__":
    main()
