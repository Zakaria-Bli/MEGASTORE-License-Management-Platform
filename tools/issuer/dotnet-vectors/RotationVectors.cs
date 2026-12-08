using System.Security.Cryptography;
using System.Text.Json;
using Megastore.Licensing.Verifier;

internal static class RotationVectors
{
    internal static void Run(string dir)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir, "rotation.json")));
        var f = fixture.RootElement;
        foreach (var phase in f.GetProperty("phases").EnumerateArray())
        {
            var keys = phase.GetProperty("keys").EnumerateArray()
                .Select(name => File.ReadAllBytes(Path.Combine(dir, name.GetString() + ".der")));
            var verifier = BenchGrantVerifier.WithTrustedKeys(keys);
            var accepted = phase.GetProperty("accepted").EnumerateArray().Select(n => n.GetString()).ToHashSet();
            foreach (var grant in f.GetProperty("grants").EnumerateObject())
            {
                try
                {
                    var id = verifier.VerifyAt(grant.Value.GetProperty("token").GetString()!, "trial", "model",
                        "unit", null, f.GetProperty("time").GetInt64());
                    if (!accepted.Contains(grant.Name) || id.ToString() != grant.Value.GetProperty("id").GetString())
                        throw new InvalidDataException(grant.Name);
                }
                catch (CryptographicException) when (!accepted.Contains(grant.Name)) { }
            }
            Console.WriteLine("PASS .NET: " + phase.GetProperty("name").GetString());
        }
    }
}
