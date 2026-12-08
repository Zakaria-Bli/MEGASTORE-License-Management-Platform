"""Compare a restored grant and its joined registry rows to the independent fixture."""
import json
import sys
from pathlib import Path

fixture = Path(sys.argv[1])
expected = json.loads((fixture / "fixture.json").read_text(encoding="utf-8"))
expected["token"] = (fixture / "grant.jwt").read_text(encoding="ascii").strip()
row = sys.stdin.read().strip()
if not row:
    sys.exit("The fixture grant was absent from the restored registry.")
restored = json.loads(row)
for field in ("grantId", "issuedAt", "token", "product", "model", "serial", "scheme"):
    if restored[field] != expected[field]:
        sys.exit(f"Restored grant mismatch in {field}.")
