using HomeManager.API.Data;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Services.Authorization;

/// <summary>
/// Guards against IDOR: every entity ID received from the client must belong to the
/// household the operation runs in. Each check returns true when the ID is null (nothing referenced).
/// </summary>
public static class HouseholdScope
{
    /// <summary>Error message for a referenced resource outside the caller's household. Controllers map it to 404.</summary>
    public const string NotFound = "Not found";

    private const string PhotoBucket = "item-photos";
    private const string LegacyPhotoPrefix = "items/";

    public static async Task<bool> LocationInHouseholdAsync(this ApplicationDbContext db, Guid? locationId, Guid householdId) =>
        locationId is null
        || await db.Locations.AnyAsync(l => l.Id == locationId.Value && l.HouseholdId == householdId);

    public static async Task<bool> CategoryInHouseholdAsync(this ApplicationDbContext db, Guid? categoryId, Guid householdId) =>
        categoryId is null
        || await db.Categories.AnyAsync(c => c.Id == categoryId.Value && c.HouseholdId == householdId);

    public static async Task<bool> ListInHouseholdAsync(this ApplicationDbContext db, Guid? listId, Guid householdId) =>
        listId is null
        || await db.ItemLists.AnyAsync(l => l.Id == listId.Value && l.HouseholdId == householdId);

    public static async Task<bool> IsMemberOrNullAsync(this ApplicationDbContext db, Guid? userId, Guid householdId) =>
        userId is null
        || await db.HouseholdUsers.AnyAsync(hu => hu.UserId == userId.Value && hu.HouseholdId == householdId);

    /// <summary>
    /// A photo path is accepted when it is unchanged, lives under "{householdId}/", or is a legacy
    /// "items/..." object uploaded by the caller. This stops an item from pointing at another
    /// household's photo, which the storage policy would otherwise make readable.
    /// </summary>
    public static async Task<bool> PhotoPathAllowedAsync(
        this ApplicationDbContext db, string? path, Guid householdId, Guid userId, string? currentValue = null)
    {
        if (string.IsNullOrEmpty(path) || path == currentValue)
            return true;

        if (path.Contains("..") || path.StartsWith('/') || path.Contains('\\'))
            return false;

        if (path.StartsWith($"{householdId}/", StringComparison.OrdinalIgnoreCase))
            return true;

        if (path.StartsWith(LegacyPhotoPrefix, StringComparison.Ordinal))
        {
            var owner = await db.Database
                .SqlQuery<Guid?>($"select owner as \"Value\" from storage.objects where bucket_id = {PhotoBucket} and name = {path}")
                .FirstOrDefaultAsync();
            return owner == userId;
        }

        return false;
    }
}
