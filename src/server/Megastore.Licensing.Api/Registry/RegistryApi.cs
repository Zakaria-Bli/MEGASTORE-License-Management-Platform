using Microsoft.EntityFrameworkCore;
using Megastore.Licensing.Api.Issuer;
using Npgsql;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Megastore.Licensing.Api.Registry;

public sealed record CatalogEntry(string Id, string Name);
public sealed record Enrollment(string EquipmentModelId, string SerialNumber,
    string SupplyReference, string? IdentityScheme = null);

public static class RegistryApi
{
    private sealed class SupportLookup { }

    public static void MapLocalRegistry(this WebApplication app, string staffKey)
    {
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(staffKey));
        var supportKey = app.Configuration["Registry:SupportKey"];
        if (!string.IsNullOrEmpty(supportKey) &&
            (string.IsNullOrWhiteSpace(supportKey) || supportKey.Length < 32 || supportKey == staffKey))
            throw new InvalidOperationException("Configure a distinct development support key of at least 32 characters.");
        var supportHash = string.IsNullOrEmpty(supportKey) ? null : SHA256.HashData(Encoding.UTF8.GetBytes(supportKey));
        var registry = app.MapGroup("/registry");
        registry.AddEndpointFilter(async (context, next) =>
        {
            var token = context.HttpContext.Request.Headers["X-Registry-Key"];
            if (token.Count != 1) return Results.Unauthorized();
            var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(token.ToString()));
            var isOperator = CryptographicOperations.FixedTimeEquals(expected, supplied);
            if (!isOperator)
            {
                if (supportHash is null || !CryptographicOperations.FixedTimeEquals(supportHash, supplied))
                    return Results.Unauthorized();
                if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<SupportLookup>() is null)
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
            }
            context.HttpContext.Items["registryRole"] = isOperator ? "operator" : "support";
            return await next(context);
        });

        if (app.Configuration["BenchIssuer:KeyFile"] is { Length: > 0 } keyPath)
            registry.MapBenchIssuer(keyPath);

        registry.MapPost("/customers", (CatalogEntry input, RegistryStore db, CancellationToken ct) =>
            AddEntry(input, db, new Customer(input.Id, input.Name), "customers", ct));
        registry.MapPost("/products", (CatalogEntry input, RegistryStore db, CancellationToken ct) =>
            AddEntry(input, db, new Product(input.Id, input.Name), "products", ct));
        registry.MapGet("/customers/{id}", async (string id, RegistryStore db, CancellationToken ct) =>
            Lookup(await db.Customers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)));
        registry.MapGet("/products", async (RegistryStore db, CancellationToken ct) =>
            await db.Products.AsNoTracking().OrderBy(x => x.Name).ThenBy(x => x.Id).ToListAsync(ct));
        registry.MapGet("/products/{id}", async (string id, RegistryStore db, CancellationToken ct) =>
            Lookup(await db.Products.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)));
        registry.MapGet("/equipment-models", async (RegistryStore db, CancellationToken ct) =>
            await db.EquipmentModels.AsNoTracking().OrderBy(x => x.Name).ThenBy(x => x.Id).ToListAsync(ct));
        registry.MapGet("/access", (HttpContext context) => Results.Ok(new { role = context.Items["registryRole"] }))
            .WithMetadata(new SupportLookup());
        registry.MapGet("/units", FindUnits).WithMetadata(new SupportLookup());
        registry.MapPost("/units", Enroll);
        registry.MapPost("/equipment-models", (CatalogEntry input, RegistryStore db, CancellationToken ct) =>
            AddEntry(input, db, new EquipmentModel(input.Id, input.Name), "equipment-models", ct));
        registry.MapGet("/equipment-models/{id}", async (string id, RegistryStore db, CancellationToken ct) =>
            Lookup(await db.EquipmentModels.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)));
        registry.MapGet("/units/{id:guid}", async (Guid id, RegistryStore db, CancellationToken ct) =>
            Lookup(await db.Units.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)));
    }

    private static async Task<IResult> FindUnits(string serialNumber, RegistryStore db, CancellationToken ct)
    {
        if (!TextValue(serialNumber))
            return Results.BadRequest("Supply a nonblank serial number of up to 256 characters.");
        return Results.Ok(await db.Units.AsNoTracking().Where(x => x.SerialNumber == serialNumber)
            .OrderBy(x => x.EquipmentModelId).ToListAsync(ct));
    }

    private static IResult Lookup<T>(T? item) where T : class =>
        item is null ? Results.NotFound() : Results.Ok(item);

    private static bool TextValue(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && !value.Any(char.IsControl);
    private static bool Key(string? value) =>
        value != null && Regex.IsMatch(value, @"\A[a-z0-9][a-z0-9._-]{0,79}\z");

    private static async Task<IResult> AddEntry<T>(CatalogEntry input, RegistryStore db, T entity,
        string collection, CancellationToken ct) where T : class
    {
        if (!Key(input.Id) || !TextValue(input.Name))
            return Results.BadRequest("Use a lowercase catalog key and a nonblank name.");
        db.Add(entity);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            return Results.Conflict("This catalog key is already registered.");
        }
        return Results.Created($"/registry/{collection}/{input.Id}", entity);
    }

    private static async Task<IResult> Enroll(Enrollment input, RegistryStore db, CancellationToken ct)
    {
        if (!Key(input.EquipmentModelId) || !TextValue(input.SerialNumber) || !TextValue(input.SupplyReference))
            return Results.BadRequest("Supply equipmentModelId, serialNumber and supplyReference.");
        if (input.IdentityScheme is not null && !Key(input.IdentityScheme))
            return Results.BadRequest("If supplied, identityScheme must be a lowercase key.");

        var unit = new Unit(Guid.NewGuid(), input.EquipmentModelId, input.SerialNumber,
            input.SupplyReference, input.IdentityScheme, DateTimeOffset.UtcNow);
        db.Units.Add(unit);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: "23505", ConstraintName: "unique_model_serial" })
        {
            return Results.Conflict("This serial number is already enrolled for this equipment model.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23503" })
        {
            return Results.BadRequest("Register the equipment model before enrolling a unit.");
        }
        return Results.Created($"/registry/units/{unit.Id}", unit);
    }
}
