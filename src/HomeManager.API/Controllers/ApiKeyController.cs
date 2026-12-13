using HomeManager.API.Models;
using HomeManager.API.Models.DTOs;
using HomeManager.API.Models.DTOs.Requests;
using HomeManager.API.Services.ApiKeys;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeManager.API.Controllers;

[Route("api/households/{householdId:guid}/api-keys")]
[Authorize]
public class ApiKeyController : ApiControllerBase
{
    private readonly IApiKeyService m_apiKeyService;

    public ApiKeyController(IApiKeyService apiKeyService)
    {
        m_apiKeyService = apiKeyService;
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<CreatedApiKeyResponse>>> Create(Guid householdId, CreateApiKeyRequest request)
    {
        var response = await m_apiKeyService.CreateAsync(householdId, request, GetUserId());
        return response.Success ? StatusCode(StatusCodes.Status201Created, response) : FromError(response);
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<List<ApiKeyResponse>>>> List(Guid householdId)
    {
        var response = await m_apiKeyService.ListAsync(householdId, GetUserId());
        return response.Success ? Ok(response) : FromError(response);
    }

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult> Revoke(Guid householdId, Guid id)
    {
        var response = await m_apiKeyService.RevokeAsync(householdId, id, GetUserId());
        return response.Success ? NoContent() : FromError(response);
    }
}
