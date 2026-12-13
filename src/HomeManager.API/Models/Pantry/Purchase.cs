using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using HomeManager.API.Models.Shared;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Models.Pantry;

[Table("purchases", Schema = "pantry")]
public class Purchase
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("household_id")]
    public Guid HouseholdId { get; set; }

    /// <summary>Kept here too because a purchase with no stock lines has no movements.</summary>
    [Column("operation_id")]
    public Guid OperationId { get; set; }

    [Column("purchased_on")]
    public DateOnly PurchasedOn { get; set; }

    [Column("store_name")]
    [MaxLength(200)]
    public string? StoreName { get; set; }

    [Column("total_amount")]
    [Precision(14, 2)]
    public decimal? TotalAmount { get; set; }

    [Column("currency")]
    [Required]
    [MaxLength(10)]
    public string Currency { get; set; } = string.Empty;

    /// <summary>Unique per household among purchases that are not voided.</summary>
    [Column("receipt_key")]
    [MaxLength(100)]
    public string? ReceiptKey { get; set; }

    [Column("source")]
    public ChangeSource Source { get; set; }

    [Column("user_id")]
    public Guid? UserId { get; set; }

    [Column("api_key_id")]
    public Guid? ApiKeyId { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    [Column("voided_at")]
    public DateTime? VoidedAt { get; set; }

    [Column("void_operation_id")]
    public Guid? VoidOperationId { get; set; }

    // Navigation
    public Household Household { get; set; } = null!;
    public User? User { get; set; }
    public ApiKey? ApiKey { get; set; }
    public ICollection<PurchaseLine> Lines { get; set; } = new List<PurchaseLine>();
}
