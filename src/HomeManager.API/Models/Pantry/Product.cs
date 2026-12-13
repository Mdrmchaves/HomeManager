using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using HomeManager.API.Models.Inventory;
using HomeManager.API.Models.Shared;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Models.Pantry;

[Table("products", Schema = "pantry")]
public class Product
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("household_id")]
    public Guid HouseholdId { get; set; }

    [Column("name")]
    [Required]
    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Trimmed, lowercase name. Unique per household, deleted products included.</summary>
    [Column("normalized_name")]
    [Required]
    [MaxLength(200)]
    public string NormalizedName { get; set; } = string.Empty;

    [Column("content_unit")]
    public ContentUnit ContentUnit { get; set; }

    /// <summary>In MinUnit, which is either Package or the product's own unit.</summary>
    [Column("min_quantity")]
    [Precision(14, 3)]
    public decimal? MinQuantity { get; set; }

    [Column("min_unit")]
    public QuantityUnit? MinUnit { get; set; }

    [Column("category_id")]
    public Guid? CategoryId { get; set; }

    [Column("default_location_id")]
    public Guid? DefaultLocationId { get; set; }

    [Column("notes")]
    [MaxLength(500)]
    public string? Notes { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; }

    [Column("deleted_at")]
    public DateTime? DeletedAt { get; set; }

    // Navigation
    public Household Household { get; set; } = null!;
    public Category? Category { get; set; }
    public Location? DefaultLocation { get; set; }
}
