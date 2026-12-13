using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Models.Pantry;

/// <summary>What was bought, as it was recorded. Later corrections to the lot do not change it.</summary>
[Table("purchase_lines", Schema = "pantry")]
public class PurchaseLine
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("purchase_id")]
    public Guid PurchaseId { get; set; }

    [Column("position")]
    public int Position { get; set; }

    /// <summary>Product and lot are both null when the line did not enter stock.</summary>
    [Column("product_id")]
    public Guid? ProductId { get; set; }

    [Column("lot_id")]
    public Guid? LotId { get; set; }

    /// <summary>Original text of the receipt.</summary>
    [Column("description")]
    [MaxLength(300)]
    public string? Description { get; set; }

    [Column("quantity")]
    [Precision(14, 3)]
    public decimal Quantity { get; set; }

    [Column("package_type")]
    [MaxLength(50)]
    public string? PackageType { get; set; }

    [Column("package_content")]
    [Precision(14, 3)]
    public decimal? PackageContent { get; set; }

    [Column("brand")]
    [MaxLength(100)]
    public string? Brand { get; set; }

    [Column("unit_price")]
    [Precision(14, 4)]
    public decimal? UnitPrice { get; set; }

    [Column("total_price")]
    [Precision(14, 2)]
    public decimal? TotalPrice { get; set; }

    // Navigation
    public Purchase Purchase { get; set; } = null!;
    public Product? Product { get; set; }
    public StockLot? Lot { get; set; }
}
