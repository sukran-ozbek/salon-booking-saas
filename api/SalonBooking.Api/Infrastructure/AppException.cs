namespace SalonBooking.Api.Infrastructure;

/// <summary>An expected error that should reach the client as a clear message, such as "that time was just taken".</summary>
public class AppException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;

    public static AppException NotFound(string what) => new(StatusCodes.Status404NotFound, "not_found", $"{what} was not found.");
    public static AppException Conflict(string code, string message) => new(StatusCodes.Status409Conflict, code, message);
    public static AppException BadRequest(string code, string message) => new(StatusCodes.Status400BadRequest, code, message);
}
