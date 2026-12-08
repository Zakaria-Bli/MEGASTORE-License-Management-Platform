"""Generate public-only bench rotation vectors. Private keys live only in this process."""
import base64
import hashlib
import json
import sys
import uuid
from pathlib import Path

from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec, utils

out = Path(sys.argv[1])
start = 1700000000
keys = {}
kids = {}
for name in ("old", "new", "other"):
    key = ec.generate_private_key(ec.SECP256R1())
    der = key.public_key().public_bytes(serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo)
    keys[name] = key
    kids[name] = base64.urlsafe_b64encode(hashlib.sha256(der).digest()).rstrip(b"=").decode()
    (out / (name + ".der")).write_bytes(der)

def encode(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=")

def segment(obj):
    return encode(json.dumps(obj, separators=(",", ":")).encode())

entitlement = str(uuid.uuid4())
grants = {}
for revision, (name, signer, advertised) in enumerate([
    ("old", "old", "old"), ("new", "new", "new"), ("other", "other", "other"),
    ("mismatch", "other", "new")
], start=1):
    grant_id = str(uuid.uuid4())
    header = dict(typ="megastore-license+jwt", alg="ES256", kid=kids[advertised])
    claims = dict(iss="urn:megastore:licensing:bench", aud="trial", sub=entitlement, jti=grant_id,
                  iat=start, nbf=start, exp=start + 3600, schema=1, revision=revision,
                  equipment=dict(equipmentModelId="model", serialNumber="unit", identityScheme=None),
                  features=["bench.verify"])
    body = segment(header) + b"." + segment(claims)
    r, s = utils.decode_dss_signature(keys[signer].sign(body, ec.ECDSA(hashes.SHA256())))
    jwt = body + b"." + encode(r.to_bytes(32, "big") + s.to_bytes(32, "big"))
    grants[name] = dict(token=jwt.decode(), id=grant_id)

phases = [
    dict(name="before", keys=["old"], accepted=["old"]),
    dict(name="overlap", keys=["old", "new"], accepted=["old", "new"]),
    dict(name="retired", keys=["new"], accepted=["new"]),
]
(out / "rotation.json").write_text(json.dumps(dict(time=start, grants=grants, phases=phases)))
