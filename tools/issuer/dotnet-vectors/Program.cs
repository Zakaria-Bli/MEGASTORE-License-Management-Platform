using System.Security.Cryptography;
using System.Text.Json;
using Megastore.Licensing.Verifier;

if (args is ["--rotation", var rotationDir])
{
    RotationVectors.Run(rotationDir);
    return;
}

var dir = args.Single();
using var fixture = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir, "fixture.json")));
var f = fixture.RootElement;
string Text(string name) => f.GetProperty(name).GetString()!;
var token = File.ReadAllText(Path.Combine(dir, "grant.jwt")).Trim();
var verifier = new BenchGrantVerifier(File.ReadAllBytes(Path.Combine(dir, "public.der")));
var start = f.GetProperty("issuedAt").GetInt64();
var product = Text("product");
var serial = Text("serial");
Guid Check(string jwt, string app, string sn, long now) =>
    verifier.VerifyAt(jwt, app, Text("model"), sn, f.GetProperty("scheme").GetString(), now);

if (Check(token, product, serial, start).ToString() != Text("grantId"))
    throw new InvalidDataException("Unexpected grant ID");
Console.WriteLine("PASS: .NET accepted the fixture at issuance");
var signature = token.LastIndexOf('.') + 1;
var altered = token[..signature] + (token[signature] == 'A' ? 'B' : 'A') + token[(signature + 1)..];
Denied("signature", () => Check(altered, product, serial, start));
Denied("validity window", () => Check(token, product, serial, start - 1));
Denied("validity window", () => Check(token, product, serial, start + 3600));
Denied("product", () => Check(token, product + "-other", serial, start));
Denied("equipment", () => Check(token, product, serial + "-other", start));

static void Denied(string reason, Func<Guid> verify)
{
    try { verify(); }
    catch (CryptographicException ex) when (ex.Message == reason)
    {
        Console.WriteLine("PASS: .NET denied " + reason);
        return;
    }
    throw new InvalidDataException("Unexpected acceptance: " + reason);
}
