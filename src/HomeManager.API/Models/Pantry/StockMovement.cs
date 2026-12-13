using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using HomeManager.API.Models.Shared;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Models.Pantry;

/// <summary>Append-only ledger line. All movements of one request share the OperationId.</summary>
[Table("stock_movements", Schema = "pantry")]
public class StockMovement
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("household_id")]
    public Guid HouseholdId { get; set; }

    [Column("operation_id")]
    public Guid OperationId { get; set; }

    /// <summary>Set on revert movements: the operation they undo.</summary>
    [Column("reverts_operation_id")]
    public Guid? RevertsOperationId { get; set; }

    [Column("lot_id")]
    public Guid LotId { get; set; }

    [Column("type")]
    public MovementType Type { get; set; }

    [Column("packages_delta")]
    [Precision(24, 12)]
    public decimal PackagesDelta { get; set; }

    [Column("reason")]
    [MaxLength(500)]
    public string? Reason { get; set; }

    [Column("source")]
    public ChangeSource Source { get; set; }

    [Column("user_id")]
    public Guid? UserId { get; set; }

    [Column("api_key_id")]
    public Guid? ApiKeyId { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    // Navigation
    public Household Household { get; set; } = null!;
    public StockLot Lot { get; set; } = null!;
    public User? User { get; set; }
    public ApiKey? ApiKey { get; set; }
}
