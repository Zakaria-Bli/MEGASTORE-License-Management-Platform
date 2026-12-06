"""Validate one bench grant and perform one live HF100 identity check."""
import argparse
import hashlib
import os
import sqlite3
import subprocess
import sys
import time
from contextlib import closing
from pathlib import Path
from uuid import UUID

from cryptography.exceptions import InvalidSignature, UnsupportedAlgorithm
from cryptography.hazmat.primitives import serialization
from bench_signature import signed_claims

ROOT = Path(__file__).resolve().parents[2]


def state_path():
    root = Path(os.environ.get("XDG_STATE_HOME") or Path.home() / ".local/state")
    return root / "megastore-licensing" / "bench-revisions.sqlite3"


def revocations(db):
    db.execute("""CREATE TABLE IF NOT EXISTS revoked (
        issuer TEXT, product TEXT, entitlement TEXT, PRIMARY KEY (issuer,product,entitlement))""")


def save_revocation(state, token, key, product, entitlement):
    claims = signed_claims(token, key, token_type="megastore-revocation+jwt")
    expected = {"iss": "urn:megastore:licensing:bench", "aud": product, "sub": entitlement,
                "schema": 1, "status": "revoked"}
    if claims != expected or type(claims["schema"]) is not int:
        raise ValueError("Unexpected revocation claims")
    state.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    with closing(sqlite3.connect(state)) as db, db:
        db.execute("BEGIN IMMEDIATE")
        revocations(db)
        db.execute("INSERT OR IGNORE INTO revoked VALUES (?, ?, ?)",
                   (claims["iss"], product, str(UUID(entitlement))))


def remember_revision(state, claims, token, check_time):
    state.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    scope = (claims["iss"], claims["aud"], str(UUID(claims["sub"])))
    revision = claims["revision"]
    digest = hashlib.sha256(token.encode("ascii")).hexdigest()
    with closing(sqlite3.connect(state)) as db, db:
        db.execute("BEGIN IMMEDIATE")
        revocations(db)
        if db.execute("SELECT 1 FROM revoked WHERE issuer=? AND product=? AND entitlement=?", scope).fetchone():
            raise ValueError("Entitlement revoked")
        db.execute("""CREATE TABLE IF NOT EXISTS accepted (
            issuer TEXT, product TEXT, entitlement TEXT, revision INTEGER NOT NULL,
            digest TEXT NOT NULL, PRIMARY KEY (issuer, product, entitlement))""")
        row = db.execute("""SELECT revision, digest FROM accepted
            WHERE issuer=? AND product=? AND entitlement=?""", scope).fetchone()
        if row and revision < row[0]:
            raise ValueError(f"Older revision {revision}; highest accepted revision is {row[0]}")
        if row and revision == row[0] and digest != row[1]:
            raise ValueError("Conflicting grant at an already accepted revision")
        check_time()
        if row is None or revision > row[0]:
            db.execute("INSERT OR REPLACE INTO accepted VALUES (?, ?, ?, ?, ?)",
                       (*scope, revision, digest))


def authorize(token, key, product, host, port, probe, clock=time.time, *, state):
    claims = signed_claims(token, key)
    if (claims.get("iss") != "urn:megastore:licensing:bench" or claims.get("aud") != product
            or claims.get("features") != ["bench.verify"]):
        raise ValueError("Wrong issuer, product or bench capability")
    for name in ("iat", "nbf", "exp", "schema", "revision"):
        if type(claims.get(name)) is not int:
            raise ValueError(f"Invalid {name}")
    if claims["schema"] != 1 or claims["revision"] < 1:
        raise ValueError("Unsupported schema or revision")
    for name in ("sub", "jti"):
        if not isinstance(claims.get(name), str) or UUID(claims[name]).int == 0:
            raise ValueError(f"Invalid {name}")
    if claims["iat"] != claims["nbf"] or claims["exp"] - claims["iat"] != 3600:
        raise ValueError("Invalid bench validity period")
    def check_time():
        if not claims["nbf"] <= clock() < claims["exp"]:
            raise ValueError("Grant is outside its validity window")
    check_time()
    eq = claims.get("equipment")
    if (not isinstance(eq, dict) or eq.get("equipmentModelId") != "hopeland-hf100"
            or "identityScheme" not in eq or eq["identityScheme"] not in (None, "hopeland.hf100.baseband-serial")
            or not isinstance(eq.get("serialNumber"), str) or not eq["serialNumber"].strip()
            or len(eq["serialNumber"]) > 256 or not eq["serialNumber"].isprintable()):
        raise ValueError("Unsupported equipment or identity scheme")
    # The diagnostic compares the SDK result with this signed serial on the live connection.
    result = probe(host, port, eq["serialNumber"])
    if result == 1:
        raise ValueError("Connected serial differs or diagnostic launch failed")
    if result != 0:
        raise ValueError(f"Equipment check failed (exit {result})")
    remember_revision(state, claims, token, check_time)
    return claims["jti"]


def read_device(host, port, expected):
    return subprocess.run(["bash", "-c",
        'source ./java.sh && java -cp /sdk/RFIDReaderAPI.jar '
        'tools/equipment-diagnostics/hopeland/Hf100Identity.java "$@"',
        "hf100", host, port, expected], cwd=ROOT, timeout=90).returncode


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("grant", type=Path)
    parser.add_argument("public_key", type=Path)
    parser.add_argument("product")
    parser.add_argument("host")
    parser.add_argument("port")
    args = parser.parse_args()
    try:
        key = serialization.load_pem_public_key(args.public_key.read_bytes())
        token = args.grant.read_text(encoding="ascii").strip()
        state = state_path()
        grant_id = authorize(token, key, args.product, args.host, args.port, read_device, state=state)
    except (OSError, ValueError, sqlite3.Error, OverflowError, InvalidSignature,
            UnsupportedAlgorithm, subprocess.TimeoutExpired) as error:
        print(f"DENIED: {str(error) or type(error).__name__}", file=sys.stderr)
        return 1
    print(f"PASS: offline grant {grant_id} authorized the connected unit for this check.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
