using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using HomeManager.API.Models.Inventory;
using HomeManager.API.Models.Shared;

namespace HomeManager.API.Models.Pantry;

/// <summary>Identical packages that entered together.</summary>
[Table("stock_lots", Schema = "pantry")]
public class StockLot
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("household_id")]
    public Guid HouseholdId { get; set; }

    [Column("product_id")]
    public Guid ProductId { get; set; }

    [Column("purchase_id")]
    public Guid? PurchaseId { get; set; }

    /// <summary>Packages left. Cache of the sum of the lot's movements; only PantryLedger changes it.</summary>
    [Column("quantity")]
    [Precision(24, 12)]
    public decimal Quantity { get; set; }

    [Column("package_type")]
    [MaxLength(50)]
    public string? PackageType { get; set; }

    /// <summary>Content of one package, in the product's unit. Null when unknown.</summary>
    [Column("package_content")]
    [Precision(14, 3)]
    public decimal? PackageContent { get; set; }

    [Column("brand")]
    [MaxLength(100)]
    public string? Brand { get; set; }

    [Column("barcode")]
    [MaxLength(50)]
    public string? Barcode { get; set; }

    [Column("expires_on")]
    public DateOnly? ExpiresOn { get; set; }

    [Column("location_id")]
    public Guid? LocationId { get; set; }

    [Column("entered_on")]
    public DateOnly EnteredOn { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    // Navigation
    public Household Household { get; set; } = null!;
    public Product Product { get; set; } = null!;
    public Purchase? Purchase { get; set; }
    public Location? Location { get; set; }
}
