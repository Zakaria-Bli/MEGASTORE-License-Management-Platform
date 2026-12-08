using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Megastore.Licensing.Verifier;

/// <summary>Verifies one-hour bench grants against a pinned SPKI key and the connected unit.</summary>
public sealed class BenchGrantVerifier
{
    private readonly Dictionary<string, byte[]> keys = new(StringComparer.Ordinal);

    public BenchGrantVerifier(byte[] trustedSpkiDer) : this(new[] { trustedSpkiDer }) { }

    public static BenchGrantVerifier WithTrustedKeys(IEnumerable<byte[]> trustedKeys) => new(trustedKeys);

    private BenchGrantVerifier(IEnumerable<byte[]> trustedKeys)
    {
        foreach (var entry in trustedKeys)
        {
            var der = entry.ToArray();
            using var key = OpenKey(der);
            Require(key.ExportParameters(false).Curve.Oid.Value == "1.2.840.10045.3.1.7", "trusted key");
            Require(keys.TryAdd(Encode(SHA256.HashData(der)), der), "duplicate trusted key");
        }
        Require(keys.Count > 0, "empty trust set");
    }

    private static ECDsa OpenKey(byte[] publicKey)
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportSubjectPublicKeyInfo(publicKey, out int read);
            Require(read == publicKey.Length, "trusted key");
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    public Guid Verify(string token, string product, string model, string serial, string? scheme) =>
        VerifyAt(token, product, model, serial, scheme, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    internal Guid VerifyAt(string token, string product, string model, string serial, string? scheme, long now)
    {
        Require(token is { Length: <= 32768 }, "token size");
        var parts = token.Split('.');
        Require(parts.Length == 3, "compact format");
        using var header = ParseObject(Decode(parts[0]));
        var h = header.RootElement;
        Require(h.EnumerateObject().Count() == 3 && Matches(h, "typ", "megastore-license+jwt")
            && Matches(h, "alg", "ES256"), "header");

        if (!h.TryGetProperty("kid", out var kid) || kid.ValueKind != JsonValueKind.String ||
            !keys.TryGetValue(kid.GetString()!, out var publicKey))
            throw new CryptographicException("header");

        var payload = Decode(parts[1]);
        var signature = Decode(parts[2]);
        using var key = OpenKey(publicKey);
        Require(signature.Length == 64 && key.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]),
            signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation), "signature");

        using var claims = ParseObject(payload);
        var c = claims.RootElement;
        Require(Matches(c, "iss", "urn:megastore:licensing:bench"), "issuer");
        Require(Matches(c, "aud", product), "product");
        Require(Number(c, "schema") == 1 && Number(c, "revision") > 0, "version");
        var start = Number(c, "nbf");
        var end = Number(c, "exp");
        Require(Number(c, "iat") == start && start >= 0 && end > start && end - start == 3600, "term");
        Require(start <= now && now < end, "validity window");
        Id(c, "sub");
        var grantId = Id(c, "jti");
        Require(c.TryGetProperty("equipment", out var unit) && unit.ValueKind == JsonValueKind.Object &&
            Matches(unit, "equipmentModelId", model) && Matches(unit, "serialNumber", serial) &&
            unit.TryGetProperty("identityScheme", out var method) &&
            (method.ValueKind == JsonValueKind.Null || Matches(unit, "identityScheme", scheme)), "equipment");
        Require(c.TryGetProperty("features", out var features) && features.ValueKind == JsonValueKind.Array &&
            features.GetArrayLength() == 1 && features[0].ValueKind == JsonValueKind.String &&
            features[0].GetString() == "bench.verify", "features");
        return grantId;
    }

    private static JsonDocument ParseObject(byte[] bytes)
    {
        try
        {
            var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (doc.RootElement.ValueKind == JsonValueKind.Object) return doc;
            doc.Dispose();
            throw new CryptographicException("JSON object");
        }
        catch (JsonException ex) { throw new CryptographicException("JSON", ex); }
    }

    private static byte[] Decode(string value)
    {
        try
        {
            var padded = value.Replace('-', '+').Replace('_', '/').PadRight((value.Length + 3) / 4 * 4, '=');
            var bytes = Convert.FromBase64String(padded);
            Require(Encode(bytes) == value, "encoding");
            return bytes;
        }
        catch (FormatException ex) { throw new CryptographicException("encoding", ex); }
    }

    private static string Encode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool Matches(JsonElement obj, string name, string? expected) =>
        !string.IsNullOrEmpty(expected) && obj.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() == expected;

    private static long Number(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt64(out var number) ? number : throw new CryptographicException(name);

    private static Guid Id(JsonElement obj, string name)
    {
        if (obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
            Guid.TryParseExact(value.GetString(), "D", out var id) && id != Guid.Empty &&
            id.ToString("D") == value.GetString()) return id;
        throw new CryptographicException(name);
    }

    private static void Require(bool valid, string reason)
    {
        if (!valid) throw new CryptographicException(reason);
    }
}
