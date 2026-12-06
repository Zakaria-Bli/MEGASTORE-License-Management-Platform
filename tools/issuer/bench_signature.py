import base64
import hashlib
import json

from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec, utils


def parse_object(data):
    def unique(pairs):
        result = {}
        for name, value in pairs:
            if name in result:
                raise ValueError("Duplicate claim or header")
            result[name] = value
        return result
    obj = json.loads(data, object_pairs_hook=unique)
    if not isinstance(obj, dict):
        raise ValueError("Expected JSON object")
    return obj


def encode(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode()


def decode(text):
    raw = base64.b64decode(text + "=" * (-len(text) % 4), altchars=b"-_", validate=True)
    if encode(raw) != text:
        raise ValueError("Invalid base64url encoding")
    return raw


def signed_claims(token, key, *, token_type="megastore-license+jwt"):
    header, payload, sig = token.split(".")
    public_der = key.public_bytes(serialization.Encoding.DER,
                                  serialization.PublicFormat.SubjectPublicKeyInfo)
    expected_header = {"alg": "ES256", "typ": token_type,
                       "kid": encode(hashlib.sha256(public_der).digest())}
    if parse_object(decode(header)) != expected_header or not isinstance(key, ec.EllipticCurvePublicKey) or not isinstance(key.curve, ec.SECP256R1):
        raise ValueError("Unexpected signing profile")
    raw = decode(sig)
    if len(raw) != 64:
        raise ValueError("Invalid signature length")
    r, s = int.from_bytes(raw[:32], "big"), int.from_bytes(raw[32:], "big")
    key.verify(utils.encode_dss_signature(r, s), f"{header}.{payload}".encode(),
               ec.ECDSA(hashes.SHA256()))
    return parse_object(decode(payload))
