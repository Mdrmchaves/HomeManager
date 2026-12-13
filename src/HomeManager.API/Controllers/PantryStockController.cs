using HomeManager.API.Authentication;
using HomeManager.API.Services.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeManager.API.Controllers;

public class PantryStockController : PantryControllerBase
{
    private readonly PantryStockService m_stock;

    public PantryStockController(PantryStockService stock)
    {
        m_stock = stock;
    }

    [HttpPost("stock/add")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<StockOperationResponse>>> Add(AddStockRequest request) =>
        WriteOnceAsync(request, request with { Force = false }, request.Force,
            () => m_stock.AddAsync(Caller, request), StatusCodes.Status201Created);

    [HttpPost("stock/consume")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<StockOperationResponse>>> Consume(RemoveStockRequest request) =>
        Remove(MovementType.Consume, request);

    [HttpPost("stock/discard")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<StockOperationResponse>>> Discard(RemoveStockRequest request) =>
        Remove(MovementType.Discard, request);

    [HttpPatch("lots/{id:guid}")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<UpdateLotResponse>>> UpdateLot(Guid id, UpdateLotRequest request) =>
        WriteAsync(request, () => m_stock.UpdateLotAsync(Caller, id, request));

    [HttpPost("operations/{operationId:guid}/revert")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<RevertResponse>>> Revert(Guid operationId) =>
        WriteAsync(null, () => m_stock.RevertAsync(Caller, operationId));

    [HttpGet("alerts")]
    [Authorize(PantryAuth.ReadPolicy)]
    public async Task<ActionResult<PantryResponse<PantryAlerts>>> Alerts(
        [FromQuery] int expiringWithinDays = PantryRules.DefaultExpiringDays) =>
        Ok(Envelope(await m_stock.AlertsAsync(Caller, expiringWithinDays)));

    private Task<ActionResult<PantryResponse<StockOperationResponse>>> Remove(MovementType type, RemoveStockRequest request) =>
        WriteOnceAsync(request, request with { Force = false }, request.Force,
            () => m_stock.RemoveAsync(Caller, type, request));
}
