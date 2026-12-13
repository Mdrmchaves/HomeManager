using HomeManager.API.Data;
using HomeManager.API.Models.Pantry;
using HomeManager.API.Services.Authorization;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Services.Pantry;

/// <summary>What the movements of one request share: who, when, why and the operation id.</summary>
public sealed record PantryOperation(Guid Id, PantryCaller Caller, MovementType Type, string? Reason, DateTime At)
{
    public Guid? RevertsOperationId { get; init; }
}

/// <summary>The only place that changes a lot's quantity, always together with the movement that explains it.</summary>
public class PantryLedger
{
    private readonly ApplicationDbContext m_context;
    private readonly PantryReader m_reader;
    private readonly TimeProvider m_timeProvider;

    public PantryLedger(ApplicationDbContext context, PantryReader reader, TimeProvider timeProvider)
    {
        m_context = context;
        m_reader = reader;
        m_timeProvider = timeProvider;
    }

    public PantryOperation Begin(PantryCaller caller, MovementType type, string? reason = null) =>
        new(Guid.NewGuid(), caller, type, PantryRules.OptionalText(reason, "reason", 500),
            m_timeProvider.GetUtcNow().UtcDateTime);

    public void Move(PantryOperation operation, StockLot lot, decimal packagesDelta)
    {
        lot.Quantity += packagesDelta;
        m_context.StockMovements.Add(new StockMovement
        {
            Id = Guid.NewGuid(),
            HouseholdId = operation.Caller.HouseholdId,
            OperationId = operation.Id,
            RevertsOperationId = operation.RevertsOperationId,
            LotId = lot.Id,
            Type = operation.Type,
            PackagesDelta = packagesDelta,
            Reason = operation.Reason,
            Source = operation.Caller.Source,
            UserId = operation.Caller.UserId,
            ApiKeyId = operation.Caller.ApiKeyId,
            CreatedAt = operation.At,
        });
    }

    public async Task<StockLot> AddLotAsync(
        PantryOperation operation, Product product, PackageDetails package, DateOnly enteredOn, bool force, Guid? purchaseId = null)
    {
        var quantity = PantryRules.Quantity(package.Quantity, "package.quantity");
        if (!await m_context.LocationInHouseholdAsync(package.LocationId, operation.Caller.HouseholdId))
            throw PantryException.NotFound("Location");

        var lot = new StockLot
        {
            Id = Guid.NewGuid(),
            HouseholdId = operation.Caller.HouseholdId,
            ProductId = product.Id,
            PurchaseId = purchaseId,
            PackageType = PantryRules.OptionalText(package.PackageType, "packageType", 50),
            PackageContent = PantryRules.PackageContent(package.PackageContent, package.PackageContentUnit, product.ContentUnit),
            Brand = PantryRules.OptionalText(package.Brand, "brand", 100),
            Barcode = PantryRules.OptionalText(package.Barcode, "barcode", 50),
            ExpiresOn = package.ExpiresOn,
            LocationId = package.LocationId ?? product.DefaultLocationId,
            EnteredOn = enteredOn,
            CreatedAt = operation.At,
        };
        if (lot.ExpiresOn < m_reader.Today && !force)
            throw PantryException.Conflict(PantryErrorCodes.ExpiredOnEntry,
                $"'{product.Name}' expired on {lot.ExpiresOn:yyyy-MM-dd}. Send force: true to add it anyway");

        m_context.StockLots.Add(lot);
        Move(operation, lot, quantity);
        return lot;
    }
}
