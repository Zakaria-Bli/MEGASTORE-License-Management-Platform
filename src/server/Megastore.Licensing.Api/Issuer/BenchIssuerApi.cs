using Megastore.Licensing.Api.Registry;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Megastore.Licensing.Api.Issuer;

public sealed record AuthorizeBenchUnit(Guid UnitId, string ProductId);
public sealed record IssueBenchGrant(Guid EntitlementId, Guid RequestId);
public sealed record RevokeBenchEntitlement(string Reason);

public static class BenchIssuerApi
{
    public static void MapBenchIssuer(this RouteGroupBuilder registry, string keyPath)
    {
        registry.MapPost("/bench/entitlements", Authorize).WithMetadata(new RegistryRoles("licensing"));
        registry.MapPost("/bench/entitlements/{id:guid}/revoke", Revoke);
        registry.MapPost("/bench/entitlements/{id:guid}/replace", BenchReplacement.Replace);
        registry.MapGet("/bench/entitlements/{id:guid}/revocation",
            (Guid id, RegistryStore db, CancellationToken ct) => Receipt(id, db, keyPath, ct));
        registry.MapPost("/bench/grants", (IssueBenchGrant input, RegistryStore db, CancellationToken ct) =>
            Issue(input, db, keyPath, ct)).WithMetadata(new RegistryRoles("licensing"));
    }

    private static async Task<IResult> Revoke(Guid id, RevokeBenchEntitlement input, RegistryStore db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 256)
            return Results.BadRequest("Supply a reason of up to 256 characters.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE bench_entitlements SET "Active" = FALSE WHERE "Id" = {id}
            """, ct);
        if (count == 0) return Results.NotFound();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO bench_revocations ("EntitlementId","Reason") VALUES ({id},{input.Reason})
            ON CONFLICT ("EntitlementId") DO NOTHING
            """, ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Receipt(Guid id, RegistryStore db, string keyPath, CancellationToken ct)
    {
        var entitlement = await db.Entitlements.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct);
        if (entitlement is null) return Results.NotFound();
        var revoked = await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM bench_revocations WHERE "EntitlementId" = {id}) AS "Value"
            """).SingleAsync(ct);
        if (!revoked) return Results.NoContent();
        try { return Results.Ok(new { receipt = BenchIssuer.RevocationReceipt(keyPath, entitlement) }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Security.Cryptography.CryptographicException or ArgumentException)
        { return Results.Problem("Bench signing key unavailable or invalid.", statusCode: 503); }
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
