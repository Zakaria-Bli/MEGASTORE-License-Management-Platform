# HF100 bench identity check

Use a bench reader and its known TCP endpoint. Run the tool on a workstation with access to that endpoint while the reader is available for a diagnostic session. The tool requests the baseband serial over one SDK connection. The SDK also queries firmware during its handshake. No tag inventory, configuration writes or database connection are required.

## Run from the repository root

Use a JDK with Java source-file launch support (11 or newer). The Windows JRE bundled with the application is insufficient for source-file launch. Supply the path to the existing SDK and replace the example endpoint with the reader's configured host and port.

Linux, Bash or Zsh:

```bash
sdk=/home/zakki/Megastore/radar-software/RFIDReaderAPI.jar
java -cp "$sdk" tools/equipment-diagnostics/hopeland/Hf100Identity.java HOST PORT PRINTED_SERIAL
```

Windows PowerShell:

```powershell
$sdk = 'C:\path\to\radar-software\RFIDReaderAPI.jar'
java -cp "$sdk" tools/equipment-diagnostics/hopeland/Hf100Identity.java HOST PORT PRINTED_SERIAL
$LASTEXITCODE
```

Supply the printed serial as text, retaining any leading zeros. Omit it to print the observation without comparison. Brackets delimit the reported value. Control characters are escaped for display and included in the exact comparison.

| Exit | Meaning |
|---|---|
| 0 | Electronic identity read; label matches if supplied |
| 1 | Electronic identity read; supplied label differs |
| 2 | Invalid diagnostic arguments |
| 3 | Connection or SDK handshake failed |
| 4 | Serial unavailable or SDK returned an error |
| 5 | SDK exception or class linkage failure during the query |

Java launcher or compilation failures may also exit nonzero. Use the printed message to distinguish them from a label mismatch.

## Bench acceptance

Record the printed label, exact reported value and length, firmware version if known, endpoint, SDK checksum and exit status for each trial. The inspected SDK had SHA-256 `8060f99483a509d536641dff57a7dfad18862b48a5a26135ac0810b1f8b8a5b6`.

1. Run twice against unit A in separate sessions, then repeat after a normal bench power cycle. Compare all three electronic readings.
2. Repeat on a second HF100. Verify stability within each unit and distinct identities across the two units.
3. Record any difference between the label and returned value before choosing an enrollment rule. Preserve padding and leading zeros in the evidence.

Keep actual identifiers and endpoint details in commissioning records. A reproducible serial supports equipment identification; these trials do not establish immutability or cryptographic authenticity.
