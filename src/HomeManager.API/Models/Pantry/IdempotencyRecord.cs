using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HomeManager.API.Models.Shared;

namespace HomeManager.API.Models.Pantry;

/// <summary>A successful write, kept to replay its response and to spot suspicious repetitions.</summary>
[Table("idempotency_records", Schema = "pantry")]
public class IdempotencyRecord
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("household_id")]
    public Guid HouseholdId { get; set; }

    /// <summary>Null for a JWT request without the header, recorded only for the repetition check.</summary>
    [Column("idempotency_key")]
    [MaxLength(200)]
    public string? IdempotencyKey { get; set; }

    [Column("request_hash")]
    [Required]
    [MaxLength(64)]
    public string RequestHash { get; set; } = string.Empty;

    /// <summary>Request hash without the force flag. Null on endpoints without the repetition check.</summary>
    [Column("duplicate_hash")]
    [MaxLength(64)]
    public string? DuplicateHash { get; set; }

    [Column("status_code")]
    public int StatusCode { get; set; }

    /// <summary>Exact JSON returned; null for 204.</summary>
    [Column("response_body")]
    public string? ResponseBody { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    // Navigation
    public Household Household { get; set; } = null!;
}
