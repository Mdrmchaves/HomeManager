using System.Security.Claims;
using HomeManager.API.Models;
using Microsoft.AspNetCore.Mvc;

namespace HomeManager.API.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>
    /// Maps a failed service response to its HTTP result: Forbidden -> 403 (no body), NotFound -> 404 and
    /// Validation -> 400 (both with the response body), Conflict -> 409. Responses without a code (None, e.g. generic
    /// catch blocks) use <paramref name="fallback"/>, so each endpoint keeps the status it always returned.
    /// </summary>
    protected ActionResult FromError<T>(ApiResponse<T> response, ApiErrorCode fallback = ApiErrorCode.Validation)
    {
        var code = response.ErrorCode == ApiErrorCode.None ? fallback : response.ErrorCode;
        return code switch
        {
            ApiErrorCode.Forbidden => Forbid(),
            ApiErrorCode.NotFound => NotFound(response),
            ApiErrorCode.Conflict => Conflict(response),
            _ => BadRequest(response),
        };
    }

    protected Guid GetUserId()
    {
        var userIdClaim =
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(userIdClaim))
            throw new UnauthorizedAccessException("User ID not found in token");

        return Guid.Parse(userIdClaim);
    }
}
