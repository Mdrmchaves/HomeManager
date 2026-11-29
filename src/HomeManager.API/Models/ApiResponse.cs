using System.Text.Json.Serialization;

namespace HomeManager.API.Models;

/// <summary>Internal classification of a failed <see cref="ApiResponse{T}"/>. Never serialized.</summary>
public enum ApiErrorCode
{
    None,
    NotFound,
    Forbidden,
    Validation,
    Conflict,
}

public class ApiResponse<T>
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public T? Data { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Used by controllers to pick the HTTP status. Not part of the JSON contract.</summary>
    [JsonIgnore]
    public ApiErrorCode ErrorCode { get; set; } = ApiErrorCode.None;

    public static ApiResponse<T> SuccessResponse(T data, string message = "Success")
    {
        return new ApiResponse<T>
        {
            Success = true,
            Message = message,
            Data = data,
        };
    }

    public static ApiResponse<T> ErrorResponse(string message)
    {
        return new ApiResponse<T>
        {
            Success = false,
            Message = message,
            Data = default,
        };
    }

    public static ApiResponse<T> ErrorResponse(ApiErrorCode code, string message)
    {
        var response = ErrorResponse(message);
        response.ErrorCode = code;
        return response;
    }
}
