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

    /// <summary>Runs a write through <see cref="PantryWriter"/>: one transaction, with idempotency.</summary>
    protected Task<ActionResult<PantryResponse<T>>> WriteAsync<T>(
        object? body, Func<Task<T>> action, int statusCode = StatusCodes.Status200OK) =>
        WriteOnceAsync(body, null, false, action, statusCode);

    /// <summary>Same, also refusing a request identical to a recent one unless it is forced.</summary>
    protected async Task<ActionResult<PantryResponse<T>>> WriteOnceAsync<T>(
        object? body, object? withoutForce, bool force, Func<Task<T>> action, int statusCode = StatusCodes.Status200OK) =>
        await ExecuteAsync(body, withoutForce, force, async () => Envelope(await action()), statusCode);

    protected Task<ActionResult> WriteNoContentAsync(Func<Task> action) =>
        ExecuteAsync(null, null, false, async () =>
        {
            await action();
            return null;
        }, StatusCodes.Status204NoContent);

    private async Task<ActionResult> ExecuteAsync(
        object? body, object? withoutForce, bool force, Func<Task<object?>> action, int statusCode)
    {
        var write = new PantryWrite(
            $"{Request.Method} {Request.Path.Value!.ToLowerInvariant()}",
            Request.Headers[PantryApi.IdempotencyKeyHeader], body, withoutForce, force, statusCode);
        var result = await HttpContext.RequestServices.GetRequiredService<PantryWriter>()
            .ExecuteAsync(Caller, write, action);

        if (result.Replayed)
            Response.Headers[PantryApi.IdempotencyReplayedHeader] = "true";
        return result.Body is null
            ? StatusCode(result.StatusCode)
            : new ContentResult { StatusCode = result.StatusCode, Content = result.Body, ContentType = "application/json; charset=utf-8" };
    }

    private ObjectResult ToResult(PantryException ex) =>
        StatusCode(ex.StatusCode,
            new PantryError(false, ex.Code, ex.Message, ex.ExistingId, Clock.GetUtcNow().UtcDateTime));
}
