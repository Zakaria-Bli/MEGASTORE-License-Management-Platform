"""Offline policy tests with ephemeral keys, an injected clock and a simulated reader."""
import hashlib
import json
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import Mock
from uuid import uuid4
from cryptography.exceptions import InvalidSignature
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec, utils
from bench_signature import encode
from offline_hf100 import authorize, save_revocation


class OfflineTest(unittest.TestCase):
    def setUp(self):
        self.temp = TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.state = Path(self.temp.name) / "state.db"
        self.key = ec.generate_private_key(ec.SECP256R1())
        self.public = self.key.public_key()
        der = self.public.public_bytes(serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo)
        self.header = encode(json.dumps({"alg": "ES256", "typ": "megastore-license+jwt",
                                         "kid": encode(hashlib.sha256(der).digest())}).encode())
        self.claims = dict(iss="urn:megastore:licensing:bench", aud="bench-app", features=["bench.verify"],
                           iat=1000, nbf=1000, exp=4600, schema=1, revision=1,
                           sub=str(uuid4()), jti=str(uuid4()), equipment=dict(
                               equipmentModelId="hopeland-hf100", serialNumber="00123", identityScheme=None))
        self.probe = Mock(side_effect=lambda host, port, serial: 0 if serial == "00123" else 1)

    def sign(self, header=None, claims=None):
        data = (header or self.header) + "." + encode(json.dumps(self.claims if claims is None else claims).encode())
        r, s = utils.decode_dss_signature(self.key.sign(data.encode(), ec.ECDSA(hashes.SHA256())))
        return data + "." + encode(r.to_bytes(32, "big") + s.to_bytes(32, "big"))

    def check(self, token=None, clock=lambda: 1000):
        return authorize(token or self.sign(), self.public, "bench-app", "reader", "9000", self.probe,
                         clock, state=self.state)

    def test_renewal_across_processes(self):
        self.state.with_suffix(".pem").write_bytes(self.public.public_bytes(
            serialization.Encoding.PEM, serialization.PublicFormat.SubjectPublicKeyInfo))
        old = self.sign()
        self.claims.update(revision=2, jti=str(uuid4()))
        renewed = self.sign()
        # Each subprocess opens the same state store. Only the live equipment probe and clock are simulated.
        runner = """
import sys
from pathlib import Path
from offline_hf100 import authorize, serialization
state = Path(sys.argv[1])
key = serialization.load_pem_public_key(state.with_suffix('.pem').read_bytes())
try:
    authorize(sys.stdin.read(), key, 'bench-app', 'reader', '9000',
              lambda host, port, serial: 0 if serial == '00123' else 1, lambda: 1050, state=state)
except ValueError as error:
    sys.exit(str(error))
"""
        for token, expected in [(old, 0), (renewed, 0), (renewed, 0), (old, 1)]:
            result = subprocess.run([sys.executable, "-c", runner, str(self.state)], input=token,
                                    text=True, capture_output=True, cwd=Path(__file__).resolve().parent)
            self.assertEqual(result.returncode, expected, result.stderr)
            if expected:
                self.assertIn("Older revision 1; highest accepted revision is 2", result.stderr)

    def test_failed_renewal_preserves_prior(self):
        old = self.sign()
        self.check(old)
        self.claims.update(revision=2, jti=str(uuid4()))
        self.claims["equipment"]["serialNumber"] = "different"
        with self.assertRaisesRegex(ValueError, "serial differs"):
            self.check()
        self.check(old)

    def test_equal_revision_conflict(self):
        self.check()
        self.claims["jti"] = str(uuid4())
        with self.assertRaisesRegex(ValueError, "Conflicting grant"):
            self.check()

    def test_match(self):
        self.assertEqual(self.check(), self.claims["jti"])
        self.probe.assert_called_once_with("reader", "9000", "00123")

    def test_revocation_scope_and_replay(self):
        from bench_signature import decode
        header = json.loads(decode(self.header))
        header["typ"] = "megastore-revocation+jwt"
        claims = {k: self.claims[k] for k in ("iss", "aud", "sub", "schema")}
        claims["status"] = "revoked"
        receipt = self.sign(encode(json.dumps(header).encode()), claims)
        args = (self.public, "bench-app", self.claims["sub"])
        with self.assertRaises(ValueError):
            save_revocation(self.state, self.sign(), *args)
        with self.assertRaises(ValueError):
            save_revocation(self.state, receipt, self.public, "different", self.claims["sub"])
        self.check()
        for _ in range(2):
            save_revocation(self.state, receipt, *args)
        self.claims.update(revision=2, jti=str(uuid4()))
        with self.assertRaisesRegex(ValueError, "Entitlement revoked"):
            self.check()
        self.claims["sub"] = str(uuid4())
        self.check()

    def test_mismatch(self):
        self.claims["equipment"]["serialNumber"] = "123"
        with self.assertRaisesRegex(ValueError, "serial differs"):
            self.check()

    def test_expiry_boundary(self):
        with self.assertRaisesRegex(ValueError, "validity window"):
            self.check(clock=lambda: 4600)
        self.probe.assert_not_called()

    def test_expires_during_probe(self):
        with self.assertRaisesRegex(ValueError, "validity window"):
            self.check(clock=iter([4599, 4600]).__next__)
        self.probe.assert_called_once()

    def test_wrong_product(self):
        self.claims["aud"] = "another-app"
        with self.assertRaises(ValueError):
            self.check()
        self.probe.assert_not_called()

    def test_tampering(self):
        header, _, sig = self.sign().split(".")
        with self.assertRaises(InvalidSignature):
            self.check(header + "." + encode(b'{}') + "." + sig)
        self.probe.assert_not_called()

    def test_disconnected(self):
        self.probe.side_effect = None
        self.probe.return_value = 3
        with self.assertRaisesRegex(ValueError, "Equipment check failed"):
            self.check()
