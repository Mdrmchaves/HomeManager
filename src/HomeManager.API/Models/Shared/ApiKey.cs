using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HomeManager.API.Models.Shared;

/// <summary>Credential of an agent, bound to one household. Only the SHA-256 of the key is stored.</summary>
[Table("api_keys", Schema = "shared")]
public class ApiKey
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("household_id")]
    public Guid HouseholdId { get; set; }

    /// <summary>Shown as the author of the changes made with the key.</summary>
    [Column("name")]
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    /// <summary>First characters of the key, to tell keys apart in the list.</summary>
    [Column("prefix")]
    [Required]
    [MaxLength(20)]
    public string Prefix { get; set; } = string.Empty;

    /// <summary>Lowercase hex SHA-256 of the full key.</summary>
    [Column("key_hash")]
    [Required]
    [MaxLength(64)]
    public string KeyHash { get; set; } = string.Empty;

    [Column("scopes")]
    public string[] Scopes { get; set; } = [];

    [Column("created_by")]
    public Guid? CreatedBy { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    [Column("expires_at")]
    public DateTime? ExpiresAt { get; set; }

    [Column("last_used_at")]
    public DateTime? LastUsedAt { get; set; }

    [Column("revoked_at")]
    public DateTime? RevokedAt { get; set; }

    // Navigation
    public Household Household { get; set; } = null!;
    public User? CreatedByUser { get; set; }
}
