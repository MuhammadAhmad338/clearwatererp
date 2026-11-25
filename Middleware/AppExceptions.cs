namespace ClearwaterERP.Api.Middleware;

/// <summary>
/// Throw these from services. GlobalExceptionHandler turns them into
/// RFC 7807 problem responses with the matching HTTP status code.
/// </summary>
public abstract class AppException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public sealed class NotFoundException(string message) : AppException(message, StatusCodes.Status404NotFound);

public sealed class ConflictException(string message) : AppException(message, StatusCodes.Status409Conflict);

/// <summary>The request is well-formed but breaks a business rule (e.g. deleting a role that still has users).</summary>
public sealed class BusinessRuleException(string message) : AppException(message, StatusCodes.Status400BadRequest);

public sealed class UnauthorizedException(string message) : AppException(message, StatusCodes.Status401Unauthorized);
