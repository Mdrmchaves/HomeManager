using HomeManager.API.Authentication;
using HomeManager.API.Services.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeManager.API.Controllers;

public class PantryPurchaseController : PantryControllerBase
{
    private readonly PantryPurchaseService m_purchases;

    public PantryPurchaseController(PantryPurchaseService purchases)
    {
        m_purchases = purchases;
    }

    [HttpPost("purchases")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<PurchaseDetail>>> Register(RegisterPurchaseRequest request) =>
        WriteOnceAsync(request, request with { Force = false }, request.Force,
            () => m_purchases.RegisterAsync(Caller, request), StatusCodes.Status201Created);

    [HttpGet("purchases")]
    [Authorize(PantryAuth.ReadPolicy)]
    public async Task<ActionResult<PantryResponse<PagedResult<PurchaseDetail>>>> List(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? productId, [FromQuery] string? store,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Ok(Envelope(await m_purchases.ListAsync(Caller, from, to, productId, store, page, pageSize)));

    [HttpGet("purchases/{id:guid}")]
    [Authorize(PantryAuth.ReadPolicy)]
    public async Task<ActionResult<PantryResponse<PurchaseDetail>>> Get(Guid id) =>
        Ok(Envelope(await m_purchases.GetAsync(Caller, id)));
}
