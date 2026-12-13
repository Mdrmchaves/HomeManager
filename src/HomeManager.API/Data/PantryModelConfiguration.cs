using System.Text.Json;
using HomeManager.API.Models.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace HomeManager.API.Data;

/// <summary>
/// Relationships, indexes and constraints of the <c>pantry</c> schema. Everything is deleted with the household;
/// the application never deletes products, lots, movements or purchases on their own. NoAction is not an option inside
/// the schema: PostgreSQL would check it halfway through the household cascade and refuse the delete.
/// </summary>
internal static class PantryModelConfiguration
{
    /// <summary>Stores enums as the same camelCase text used in the JSON contract.</summary>
    private sealed class CamelCaseConverter<T>() : ValueConverter<T, string>(
        value => JsonNamingPolicy.CamelCase.ConvertName(value.ToString()),
        text => Enum.Parse<T>(text, true))
        where T : struct, Enum;

    public static void ConfigurePantryEnums(this ModelConfigurationBuilder configuration)
    {
        Map<ContentUnit>();
        Map<QuantityUnit>();
        Map<MovementType>();
        Map<ChangeSource>();
        Map<ShoppingItemStatus>();

        void Map<T>() where T : struct, Enum =>
            configuration.Properties<T>().HaveConversion<CamelCaseConverter<T>>().HaveMaxLength(20);
    }

    public static void ConfigurePantry(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(b =>
        {
            b.HasOne(p => p.Household).WithMany().HasForeignKey(p => p.HouseholdId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(p => p.DefaultLocation).WithMany().HasForeignKey(p => p.DefaultLocationId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(p => new { p.HouseholdId, p.NormalizedName }).IsUnique();
            b.ToTable(t => t.HasCheckConstraint("ck_products_minimum",
                "(min_quantity is null) = (min_unit is null) and (min_quantity is null or min_quantity > 0)"));
        });

        modelBuilder.Entity<StockLot>(b =>
        {
            b.HasOne(l => l.Household).WithMany().HasForeignKey(l => l.HouseholdId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(l => l.Purchase).WithMany().HasForeignKey(l => l.PurchaseId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(l => l.Location).WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.SetNull);
            b.ToTable(t =>
            {
                t.HasCheckConstraint("ck_stock_lots_quantity", "quantity >= 0");
                t.HasCheckConstraint("ck_stock_lots_package_content", "package_content is null or package_content > 0");
            });
        });

        modelBuilder.Entity<StockMovement>(b =>
        {
            b.HasOne(m => m.Household).WithMany().HasForeignKey(m => m.HouseholdId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(m => m.Lot).WithMany().HasForeignKey(m => m.LotId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(m => m.ApiKey).WithMany().HasForeignKey(m => m.ApiKeyId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(m => m.OperationId);
            // An operation can be undone only once.
            b.HasIndex(m => new { m.RevertsOperationId, m.LotId }).IsUnique();
            b.ToTable(t =>
            {
                t.HasCheckConstraint("ck_stock_movements_delta", "packages_delta <> 0");
                t.HasCheckConstraint("ck_stock_movements_revert", "(type = 'revert') = (reverts_operation_id is not null)");
            });
        });

        modelBuilder.Entity<Purchase>(b =>
        {
            b.HasOne(p => p.Household).WithMany().HasForeignKey(p => p.HouseholdId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(p => p.User).WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(p => p.ApiKey).WithMany().HasForeignKey(p => p.ApiKeyId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(p => p.OperationId).IsUnique();
            b.HasIndex(p => new { p.HouseholdId, p.PurchasedOn });
            b.HasIndex(p => new { p.HouseholdId, p.ReceiptKey }).IsUnique().HasFilter("voided_at is null");
        });

        modelBuilder.Entity<PurchaseLine>(b =>
        {
            b.HasOne(l => l.Purchase).WithMany(p => p.Lines).HasForeignKey(l => l.PurchaseId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(l => l.Lot).WithMany().HasForeignKey(l => l.LotId).OnDelete(DeleteBehavior.Cascade);
            b.ToTable(t =>
            {
                t.HasCheckConstraint("ck_purchase_lines_quantity", "quantity > 0");
                t.HasCheckConstraint("ck_purchase_lines_stock",
                    "(product_id is null) = (lot_id is null) and (product_id is not null or description is not null)");
            });
        });

        modelBuilder.Entity<ShoppingListItem>(b =>
        {
            b.HasOne(i => i.Household).WithMany().HasForeignKey(i => i.HouseholdId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(i => i.Product).WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(i => i.ClosedByPurchase).WithMany().HasForeignKey(i => i.ClosedByPurchaseId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(i => new { i.HouseholdId, i.ProductId }).IsUnique().HasFilter("status = 'open'");
            b.ToTable(t =>
            {
                t.HasCheckConstraint("ck_shopping_list_items_target", "(product_id is null) <> (text is null)");
                t.HasCheckConstraint("ck_shopping_list_items_requested",
                    "(requested_quantity is null) = (requested_unit is null) and (requested_quantity is null or requested_quantity > 0)");
            });
        });

        modelBuilder.Entity<IdempotencyRecord>(b =>
        {
            b.HasOne(r => r.Household).WithMany().HasForeignKey(r => r.HouseholdId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(r => new { r.HouseholdId, r.IdempotencyKey }).IsUnique();
            b.HasIndex(r => new { r.HouseholdId, r.DuplicateHash, r.CreatedAt });
        });
    }
}
