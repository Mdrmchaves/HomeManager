using HomeManager.API.Data;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Services.Pantry;

public class PantryLookupService
{
    private const string PantryCategoryType = "despensa";

    private readonly ApplicationDbContext m_context;

    public PantryLookupService(ApplicationDbContext context)
    {
        m_context = context;
    }

    public async Task<PantryLookups> GetAsync(PantryCaller caller) => new(
        await m_context.Categories
            .Where(c => c.HouseholdId == caller.HouseholdId && c.Type == PantryCategoryType)
            .OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.Id, c.Name))
            .ToListAsync(),
        await m_context.Locations
            .Where(l => l.HouseholdId == caller.HouseholdId)
            .OrderBy(l => l.Name)
            .Select(l => new LookupItem(l.Id, l.Name))
            .ToListAsync());
}
