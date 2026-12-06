using Microsoft.EntityFrameworkCore;
using Megastore.Licensing.Api.Issuer;

namespace Megastore.Licensing.Api.Registry;

public sealed record Customer(string Id, string Name);
public sealed record Product(string Id, string Name);
public sealed record EquipmentModel(string Id, string Name);
public sealed record Unit(Guid Id, string EquipmentModelId, string SerialNumber,
    string SupplyReference, string? IdentityScheme, DateTimeOffset RegisteredAt);

public sealed class RegistryStore(DbContextOptions<RegistryStore> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<BenchEntitlement> Entitlements => Set<BenchEntitlement>();
    public DbSet<BenchGrant> Grants => Set<BenchGrant>();
    public DbSet<EquipmentModel> EquipmentModels => Set<EquipmentModel>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Customer>().ToTable("customers");
        model.Entity<Product>().ToTable("products");
        model.Entity<BenchEntitlement>().ToTable("bench_entitlements");
        model.Entity<BenchGrant>().ToTable("bench_grants").HasKey(g => g.RequestId);
        var units = model.Entity<Unit>();
        units.ToTable("units");
        model.Entity<EquipmentModel>().ToTable("equipment_models");
        units.HasIndex(u => new { u.EquipmentModelId, u.SerialNumber }).IsUnique()
            .HasDatabaseName("unique_model_serial");
        units.HasOne<EquipmentModel>().WithMany().HasForeignKey(u => u.EquipmentModelId);
    }
}
