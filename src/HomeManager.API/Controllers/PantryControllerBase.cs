using HomeManager.API.Authentication;
using HomeManager.API.Services.Pantry;
using HomeManager.Contracts.Pantry;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HomeManager.API.Controllers;

/// <summary>
/// Common to all pantry endpoints: accepts a JWT or an API key, resolves the caller before the action runs and
/// turns <see cref="PantryException"/> into the contract's error body. Each action names its scope policy.
/// </summary>
[Route("api/pantry")]
[Authorize(AuthenticationSchemes = PantryAuth.Scheme)]
public abstract class PantryControllerBase : ApiControllerBase, IAsyncActionFilter
{
    [FromQuery(Name = "householdId")]
    public Guid? HouseholdId { get; set; }

    protected PantryCaller Caller { get; private set; } = null!;

    private TimeProvider Clock => HttpContext.RequestServices.GetRequiredService<TimeProvider>();

    [NonAction]
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        try
        {
            Caller = await HttpContext.RequestServices.GetRequiredService<PantryCallerResolver>()
                .ResolveAsync(User, HouseholdId);
        }
        catch (PantryException ex)
        {
            context.Result = ToResult(ex);
            return;
        }

        var executed = await next();
        if (executed.Exception is PantryException error)
        {
            executed.Result = ToResult(error);
            executed.ExceptionHandled = true;
        }
    }

    protected PantryResponse<T> Envelope<T>(T data) => new(true, "Success", data, Clock.GetUtcNow().UtcDateTime);

    private ObjectResult ToResult(PantryException ex) =>
        StatusCode(ex.StatusCode,
            new PantryError(false, ex.Code, ex.Message, ex.ExistingId, Clock.GetUtcNow().UtcDateTime));
}
