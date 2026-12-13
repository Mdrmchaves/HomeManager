using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Services.Pantry;

/// <summary>
/// A pantry rule refused the request. Rolls back the write in progress; the controller turns it into a
/// <see cref="PantryError"/>.
/// </summary>
public sealed class PantryException(int statusCode, string code, string message, Guid? existingId = null)
    : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
    public Guid? ExistingId { get; } = existingId;

    public static PantryException Validation(string message) =>
        new(StatusCodes.Status400BadRequest, PantryErrorCodes.Validation, message);

    public static PantryException IncompatibleUnit(string message) =>
        new(StatusCodes.Status400BadRequest, PantryErrorCodes.IncompatibleUnit, message);

    public static PantryException NotFound(string what) =>
        new(StatusCodes.Status404NotFound, PantryErrorCodes.NotFound, $"{what} not found");

    public static PantryException Conflict(string code, string message, Guid? existingId = null) =>
        new(StatusCodes.Status409Conflict, code, message, existingId);
}
