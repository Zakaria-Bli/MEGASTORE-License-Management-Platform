using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Megastore.Licensing.Api.Registry;

namespace Megastore.Licensing.Api.Issuer;

public sealed record BenchEntitlement(Guid Id, Guid UnitId, string ProductId, bool Active);
public sealed record BenchGrant(Guid RequestId, Guid Id, Guid EntitlementId, int Revision,
    long IssuedAt, string Token);

public static class BenchIssuer
{
    public static string Sign(string keyFile, BenchEntitlement entitlement, Unit unit,
        Guid grantId, int revision, long now)
        => SignPayload(keyFile, "megastore-license+jwt", new {
            iss = "urn:megastore:licensing:bench", aud = entitlement.ProductId,
            sub = entitlement.Id, jti = grantId, iat = now, nbf = now, exp = now + 3600,
            schema = 1, revision, equipment = new { unit.EquipmentModelId, unit.SerialNumber, unit.IdentityScheme },
            features = new[] { "bench.verify" }
        });

    public static string RevocationReceipt(string keyFile, BenchEntitlement entitlement) =>
        SignPayload(keyFile, "megastore-revocation+jwt", new {
            iss = "urn:megastore:licensing:bench", sub = entitlement.Id,
            aud = entitlement.ProductId, status = "revoked", schema = 1
        });

    private static string SignPayload<T>(string keyFile, string type, T payload)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(keyFile));
        if (key.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7")
            throw new CryptographicException("The bench issuer requires a P-256 key.");
        var kid = WebEncoders.Base64UrlEncode(SHA256.HashData(key.ExportSubjectPublicKeyInfo()));
        var header = Encode(new { typ = type, alg = "ES256", kid });
        var input = header + "." + Encode(payload);
        var signature = key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return input + "." + WebEncoders.Base64UrlEncode(signature);
    }

    private static string Encode<T>(T value) => WebEncoders.Base64UrlEncode(
        JsonSerializer.SerializeToUtf8Bytes(value, JsonSerializerOptions.Web));
}
