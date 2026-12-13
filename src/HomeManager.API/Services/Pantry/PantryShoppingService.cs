using HomeManager.API.Data;
using HomeManager.API.Models.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Services.Pantry;

public class PantryShoppingService
{
    private readonly ApplicationDbContext m_context;
    private readonly PantryReader m_reader;
    private readonly PantryProductService m_products;
    private readonly TimeProvider m_timeProvider;

    public PantryShoppingService(
        ApplicationDbContext context, PantryReader reader, PantryProductService products, TimeProvider timeProvider)
    {
        m_context = context;
        m_reader = reader;
        m_products = products;
        m_timeProvider = timeProvider;
    }

    private DateTime Now => m_timeProvider.GetUtcNow().UtcDateTime;

    public async Task<ShoppingList> GetAsync(PantryCaller caller)
    {
        var items = await m_context.ShoppingListItems.AsNoTracking()
            .Include(i => i.Product)
            .Where(i => i.HouseholdId == caller.HouseholdId && i.Status == ShoppingItemStatus.Open)
            .OrderBy(i => i.CreatedAt)
            .ThenBy(i => i.Id)
            .ToListAsync();
        var products = await m_reader.SummariesAsync(caller.HouseholdId);

        var toMinimum = products.ToDictionary(p => p.Id, p => p.ToMinimum);
        var listed = items.Select(i => i.ProductId).ToHashSet();
        return new ShoppingList(
            items.Select(i => ToResponse(i, i.ProductId is { } id ? toMinimum.GetValueOrDefault(id) : null)).ToList(),
            products.Where(p => p.ToMinimum is not null && !listed.Contains(p.Id)).ToList());
    }

    public async Task<ShoppingItemResponse> AddAsync(PantryCaller caller, AddShoppingItemRequest request)
    {
        var text = PantryRules.OptionalText(request.Text, "text", 200);
        if (request.ProductId is null == text is null)
            throw PantryException.Validation("Send exactly one of productId and text");

        var now = Now;
        var item = new ShoppingListItem
        {
            Id = Guid.NewGuid(),
            HouseholdId = caller.HouseholdId,
            ProductId = request.ProductId,
            Product = request.ProductId is { } productId ? await m_products.FindAsync(caller, productId) : null,
            Text = text,
            Note = PantryRules.OptionalText(request.Note, "note", 500),
            Status = ShoppingItemStatus.Open,
            Source = caller.Source,
            CreatedAt = now,
            UpdatedAt = now,
        };
        SetRequested(item, request.RequestedQuantity, request.RequestedUnit);
        await CheckNotOnListAsync(item);

        m_context.ShoppingListItems.Add(item);
        await m_context.SaveChangesAsync();
        return await ToResponseAsync(item);
    }

    public async Task<ShoppingItemResponse> UpdateAsync(PantryCaller caller, Guid id, UpdateShoppingItemRequest request)
    {
        var item = await FindAsync(caller, id);

        if (request.RequestedQuantity.IsSet != request.RequestedUnit.IsSet)
            throw PantryException.Validation("requestedQuantity and requestedUnit go together");
        if (request.RequestedQuantity.IsSet)
            SetRequested(item, request.RequestedQuantity.Value, request.RequestedUnit.Value);
        if (request.Note.IsSet)
            item.Note = PantryRules.OptionalText(request.Note.Value, "note", 500);
        if (request.Status.IsSet && request.Status.Value != item.Status)
        {
            if (request.Status.Value == ShoppingItemStatus.Open)
                await CheckNotOnListAsync(item);
            SetStatus(item, request.Status.Value);
        }

        item.UpdatedAt = Now;
        await m_context.SaveChangesAsync();
        return await ToResponseAsync(item);
    }

    public async Task RemoveAsync(PantryCaller caller, Guid id)
    {
        var item = await FindAsync(caller, id);
        SetStatus(item, ShoppingItemStatus.Removed);
        item.UpdatedAt = Now;
        await m_context.SaveChangesAsync();
    }

    /// <summary>A status chosen by hand is no longer tied to the purchase that closed the item.</summary>
    private static void SetStatus(ShoppingListItem item, ShoppingItemStatus status)
    {
        item.Status = status;
        item.ClosedByPurchaseId = null;
    }

    private static void SetRequested(ShoppingListItem item, decimal? quantity, QuantityUnit? unit) =>
        (item.RequestedQuantity, item.RequestedUnit) = PantryRules.QuantityPair(
            quantity, unit, item.Product?.ContentUnit, "requestedQuantity", "requestedUnit");

    private async Task CheckNotOnListAsync(ShoppingListItem item)
    {
        var open = await m_context.ShoppingListItems.AsNoTracking()
            .Where(i => i.HouseholdId == item.HouseholdId && i.Status == ShoppingItemStatus.Open)
            .ToListAsync();
        var existing = open.FirstOrDefault(i => item.Text is null
            ? i.ProductId == item.ProductId
            : i.Text is not null && PantryRules.NormalizeName(i.Text) == PantryRules.NormalizeName(item.Text));
        if (existing is not null)
            throw PantryException.Conflict(PantryErrorCodes.AlreadyOnList, "This is already on the shopping list", existing.Id);
    }

    /// <summary>Tracked item with its product; items of a deleted product count as not found.</summary>
    private async Task<ShoppingListItem> FindAsync(PantryCaller caller, Guid id) =>
        await m_context.ShoppingListItems.Include(i => i.Product).FirstOrDefaultAsync(
            i => i.Id == id && i.HouseholdId == caller.HouseholdId && (i.Product == null || i.Product.DeletedAt == null))
        ?? throw PantryException.NotFound("Shopping list item");

    private async Task<ShoppingItemResponse> ToResponseAsync(ShoppingListItem item) =>
        ToResponse(item, item.ProductId is { } id ? (await m_reader.SummaryAsync(item.HouseholdId, id)).ToMinimum : null);

    private static ShoppingItemResponse ToResponse(ShoppingListItem item, ToMinimum? toMinimum) => new(
        item.Id, item.ProductId, item.Product?.Name ?? item.Text!,
        item.RequestedQuantity is { } quantity ? PantryRules.Shown(quantity) : null, item.RequestedUnit,
        toMinimum, item.Product?.ContentUnit, item.Note, item.Status, item.Source, item.CreatedAt);
}
