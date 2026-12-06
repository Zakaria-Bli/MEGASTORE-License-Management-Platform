using Megastore.Licensing.Api.Registry;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Megastore.Licensing.Api.Issuer;

public sealed record AuthorizeBenchUnit(Guid UnitId, string ProductId);
public sealed record IssueBenchGrant(Guid EntitlementId, Guid RequestId);

public static class BenchIssuerApi
{
    public static void MapBenchIssuer(this RouteGroupBuilder registry, string keyPath)
    {
        registry.MapPost("/bench/entitlements", Authorize);
        registry.MapPost("/bench/grants", (IssueBenchGrant input, RegistryStore db, CancellationToken ct) =>
            Issue(input, db, keyPath, ct));
    }

    private static async Task<IResult> Authorize(AuthorizeBenchUnit input, RegistryStore db, CancellationToken ct)
    {
        if (input.UnitId == Guid.Empty || string.IsNullOrWhiteSpace(input.ProductId))
            return Results.BadRequest("Supply a registered unit ID and product ID.");
        var id = Guid.NewGuid();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO bench_entitlements ("Id","UnitId","ProductId","Active")
                VALUES ({id},{input.UnitId},{input.ProductId},TRUE)
                ON CONFLICT ("UnitId","ProductId") DO NOTHING
                """, ct);
        }
        catch (PostgresException ex) when (ex.SqlState == "23503")
        {
            return Results.BadRequest("Unknown unit or product.");
        }
        var row = await db.Entitlements.AsNoTracking().SingleAsync(
            e => e.UnitId == input.UnitId && e.ProductId == input.ProductId, ct);
        return Results.Ok(row);
    }

    private static async Task<IResult> Issue(IssueBenchGrant input, RegistryStore db, string keyPath, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.EntitlementId == Guid.Empty)
            return Results.BadRequest("Supply a request ID and entitlement ID.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var rows = await db.Entitlements.FromSqlInterpolated($"""
            SELECT * FROM bench_entitlements WHERE "Id" = {input.EntitlementId} FOR UPDATE
            """).AsNoTracking().ToListAsync(ct);
        var entitlement = rows.SingleOrDefault();
        if (entitlement is null) return Results.NotFound();
        if (!entitlement.Active) return Results.Conflict("Entitlement is inactive.");
        var prior = await db.Grants.AsNoTracking().SingleOrDefaultAsync(g => g.RequestId == input.RequestId, ct);
        if (prior != null)
            return prior.EntitlementId == entitlement.Id ? Results.Ok(prior) : Results.Conflict("Request ID already used.");

        var revision = 1 + (await db.Grants.Where(g => g.EntitlementId == entitlement.Id)
            .MaxAsync(g => (int?)g.Revision, ct) ?? 0);
        var unit = await db.Units.AsNoTracking().SingleAsync(u => u.Id == entitlement.UnitId, ct);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var grantId = Guid.NewGuid();
        string token;
        try { token = BenchIssuer.Sign(keyPath, entitlement, unit, grantId, revision, now); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Security.Cryptography.CryptographicException or ArgumentException)
        {
            return Results.Problem("Bench signing key unavailable or invalid.", statusCode: 503);
        }
        var grant = new BenchGrant(input.RequestId, grantId, entitlement.Id, revision, now, token);
        db.Grants.Add(grant);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            return Results.Conflict("Issuance request conflicts with an existing grant.");
        }
        await tx.CommitAsync(ct);
        return Results.Json(grant, statusCode: 201);
    }
}
