using HomeManager.API.Authentication;
using HomeManager.API.Services.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeManager.API.Controllers;

public class PantryShoppingListController : PantryControllerBase
{
    private readonly PantryShoppingService m_shopping;

    public PantryShoppingListController(PantryShoppingService shopping)
    {
        m_shopping = shopping;
    }

    [HttpGet("shopping-list")]
    [Authorize(PantryAuth.ReadPolicy)]
    public async Task<ActionResult<PantryResponse<ShoppingList>>> Get() => Ok(Envelope(await m_shopping.GetAsync(Caller)));

    [HttpPost("shopping-list")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<ShoppingItemResponse>>> Add(AddShoppingItemRequest request) =>
        WriteAsync(request, () => m_shopping.AddAsync(Caller, request), StatusCodes.Status201Created);

    [HttpPatch("shopping-list/{id:guid}")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<ShoppingItemResponse>>> Update(Guid id, UpdateShoppingItemRequest request) =>
        WriteAsync(request, () => m_shopping.UpdateAsync(Caller, id, request));

    [HttpDelete("shopping-list/{id:guid}")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult> Remove(Guid id) => WriteNoContentAsync(() => m_shopping.RemoveAsync(Caller, id));
}
