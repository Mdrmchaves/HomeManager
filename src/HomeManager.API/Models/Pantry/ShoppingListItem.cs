using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using HomeManager.API.Models.Shared;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Models.Pantry;

[Table("shopping_list_items", Schema = "pantry")]
public class ShoppingListItem
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("household_id")]
    public Guid HouseholdId { get; set; }

    /// <summary>Exactly one of ProductId and Text is set.</summary>
    [Column("product_id")]
    public Guid? ProductId { get; set; }

    [Column("text")]
    [MaxLength(200)]
    public string? Text { get; set; }

    [Column("requested_quantity")]
    [Precision(14, 3)]
    public decimal? RequestedQuantity { get; set; }

    [Column("requested_unit")]
    public QuantityUnit? RequestedUnit { get; set; }

    [Column("note")]
    [MaxLength(500)]
    public string? Note { get; set; }

    [Column("status")]
    public ShoppingItemStatus Status { get; set; }

    /// <summary>Purchase that marked the item as bought; voiding it reopens the item.</summary>
    [Column("closed_by_purchase_id")]
    public Guid? ClosedByPurchaseId { get; set; }

    [Column("source")]
    public ChangeSource Source { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; }

    // Navigation
    public Household Household { get; set; } = null!;
    public Product? Product { get; set; }
    public Purchase? ClosedByPurchase { get; set; }
}
