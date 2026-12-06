using Megastore.Licensing.Api.Registry;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Megastore.Licensing.Api.Issuer;

public sealed record ReplaceBenchUnit(Guid ReplacementUnitId, string Reason);

public static class BenchReplacement
{
    public static async Task<IResult> Replace(Guid id, ReplaceBenchUnit input, RegistryStore db, CancellationToken ct)
    {
        if (input.ReplacementUnitId == Guid.Empty || string.IsNullOrWhiteSpace(input.Reason)
            || input.Reason.Length > 256)
            return Results.BadRequest("Supply a replacement unit ID and a reason of up to 256 characters.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var rows = await db.Entitlements.FromSqlInterpolated($"""
            SELECT * FROM bench_entitlements WHERE "Id" = {id} FOR UPDATE
            """).AsNoTracking().ToListAsync(ct);
        var source = rows.SingleOrDefault();
        if (source is null) return Results.NotFound();
        if (source.UnitId == input.ReplacementUnitId) return Results.BadRequest("Choose a different unit.");

        if (!source.Active)
        {
            var replay = await db.Database.SqlQuery<Guid>($"""
                SELECT e."Id" AS "Value" FROM bench_replacements r
                JOIN bench_entitlements e ON e."Id" = r."SuccessorId"
                JOIN bench_revocations v ON v."EntitlementId" = r."SourceId"
                WHERE r."SourceId" = {id} AND e."UnitId" = {input.ReplacementUnitId}
                  AND v."Reason" = {input.Reason}
                """).ToListAsync(ct);
            return replay.Count == 1
                ? Results.Ok(new { sourceId = id, successorId = replay[0] })
                : Results.Conflict("Source entitlement has already been retired.");
        }

        var successor = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE bench_entitlements SET "Active" = FALSE WHERE "Id" = {id}
            """, ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO bench_entitlements ("Id","UnitId","ProductId","Active")
                VALUES ({successor},{input.ReplacementUnitId},{source.ProductId},TRUE)
                """, ct);
        }
        catch (PostgresException ex) when (ex.SqlState == "23503")
        { return Results.BadRequest("Replacement unit is not registered."); }
        catch (PostgresException ex) when (ex.SqlState == "23505")
        { return Results.Conflict("Replacement unit already has an entitlement for this product."); }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO bench_revocations ("EntitlementId","Reason") VALUES ({id},{input.Reason})
            """, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO bench_replacements ("SourceId","SuccessorId") VALUES ({id},{successor})
            """, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new { sourceId = id, successorId = successor }, statusCode: 201);
    }
}
