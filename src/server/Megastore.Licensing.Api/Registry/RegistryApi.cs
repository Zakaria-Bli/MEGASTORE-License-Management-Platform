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

internal sealed record RegistryRoles(params string[] Allowed);

public static class RegistryApi
{
    public static void MapLocalRegistry(this WebApplication app, string staffKey)
    {
        var keys = new Dictionary<string, byte[]>();
        foreach (var role in new[] { "operator", "support", "inventory", "licensing" })
        {
            var key = role == "operator" ? staffKey : app.Configuration[$"Registry:{role}Key"];
            if (string.IsNullOrEmpty(key)) continue;
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
            if (string.IsNullOrWhiteSpace(key) || key.Length < 32 ||
                keys.Values.Any(existing => CryptographicOperations.FixedTimeEquals(existing, hash)))
                throw new InvalidOperationException($"Configure a distinct development {role} key of at least 32 characters.");
            keys.Add(role, hash);
        }
        var registry = app.MapGroup("/registry");
        registry.AddEndpointFilter(async (context, next) =>
        {
            var token = context.HttpContext.Request.Headers["X-Registry-Key"];
            if (token.Count != 1) return Results.Unauthorized();
            var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(token.ToString()));
            var role = keys.FirstOrDefault(pair => CryptographicOperations.FixedTimeEquals(pair.Value, supplied)).Key;
            if (role is null) return Results.Unauthorized();
            var roles = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<RegistryRoles>();
            if (role != "operator" && roles?.Allowed.Contains(role) != true)
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            context.HttpContext.Items["registryRole"] = role;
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
            await db.Products.AsNoTracking().OrderBy(x => x.Name).ThenBy(x => x.Id).ToListAsync(ct))
            .WithMetadata(new RegistryRoles("licensing"));
        registry.MapGet("/products/{id}", async (string id, RegistryStore db, CancellationToken ct) =>
            Lookup(await db.Products.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)));
        registry.MapGet("/equipment-models", async (RegistryStore db, CancellationToken ct) =>
            await db.EquipmentModels.AsNoTracking().OrderBy(x => x.Name).ThenBy(x => x.Id).ToListAsync(ct))
            .WithMetadata(new RegistryRoles("inventory"));
        registry.MapGet("/access", (HttpContext context) => Results.Ok(new { role = context.Items["registryRole"] }))
            .WithMetadata(new RegistryRoles("support", "inventory", "licensing"));
        registry.MapGet("/units", FindUnits).WithMetadata(new RegistryRoles("support", "inventory", "licensing"));
        registry.MapPost("/units", Enroll).WithMetadata(new RegistryRoles("inventory"));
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
