using HomeManager.API.Authentication;
using HomeManager.API.Services.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeManager.API.Controllers;

public class PantryProductController : PantryControllerBase
{
    private readonly PantryProductService m_products;

    public PantryProductController(PantryProductService products)
    {
        m_products = products;
    }

    [HttpGet("products")]
    [Authorize(PantryAuth.ReadPolicy)]
    public async Task<ActionResult<PantryResponse<IReadOnlyList<ProductSummary>>>> List(
        [FromQuery] Guid? categoryId, [FromQuery] Guid? locationId, [FromQuery] StockLevel? level) =>
        Ok(Envelope(await m_products.ListAsync(Caller, categoryId, locationId, level)));

    // A read: POST only because the queries do not fit a URL.
    [HttpPost("products/search")]
    [Authorize(PantryAuth.ReadPolicy)]
    public async Task<ActionResult<PantryResponse<IReadOnlyList<ProductSearchResult>>>> Search(SearchProductsRequest request) =>
        Ok(Envelope(await m_products.SearchAsync(Caller, request)));

    [HttpGet("products/{id:guid}")]
    [Authorize(PantryAuth.ReadPolicy)]
    public async Task<ActionResult<PantryResponse<ProductDetail>>> Get(Guid id) =>
        Ok(Envelope(await m_products.GetAsync(Caller, id)));

    [HttpPost("products")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<ProductSummary>>> Create(CreateProductRequest request) =>
        WriteAsync(request, () => m_products.CreateAsync(Caller, request), StatusCodes.Status201Created);

    [HttpPatch("products/{id:guid}")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<ProductSummary>>> Update(Guid id, UpdateProductRequest request) =>
        WriteAsync(request, () => m_products.UpdateAsync(Caller, id, request));

    [HttpDelete("products/{id:guid}")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult> Delete(Guid id) => WriteNoContentAsync(() => m_products.DeleteAsync(Caller, id));

    [HttpPost("products/{id:guid}/restore")]
    [Authorize(PantryAuth.WritePolicy)]
    public Task<ActionResult<PantryResponse<ProductSummary>>> Restore(Guid id) =>
        WriteAsync(null, () => m_products.RestoreAsync(Caller, id));
}
