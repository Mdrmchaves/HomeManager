using HomeManager.API.Authentication;
using HomeManager.API.Services.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeManager.API.Controllers;

public class PantryLookupController : PantryControllerBase
{
    private readonly PantryLookupService m_lookups;

    public PantryLookupController(PantryLookupService lookups)
    {
        m_lookups = lookups;
    }

    [HttpGet("lookups")]
    [Authorize(PantryAuth.ReadPolicy)]
    public async Task<ActionResult<PantryResponse<PantryLookups>>> Get() => Ok(Envelope(await m_lookups.GetAsync(Caller)));
}
