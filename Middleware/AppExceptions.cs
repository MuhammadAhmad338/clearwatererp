namespace ClearwaterERP.Api.Middleware;

/// <summary>
/// Throw these from services. GlobalExceptionHandler turns them into
/// RFC 7807 problem responses with the matching HTTP status code.
/// </summary>
/// <param name="code">Optional machine-readable reason (sent as "code") so the frontend can react, e.g. show an upgrade prompt.</param>
public abstract class AppException(string message, int statusCode, string? code = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string? Code { get; } = code;
}

public sealed class NotFoundException(string message) : AppException(message, StatusCodes.Status404NotFound);

public sealed class ConflictException(string message) : AppException(message, StatusCodes.Status409Conflict);

/// <summary>The request is well-formed but breaks a business rule (e.g. deleting a role that still has users).</summary>
public sealed class BusinessRuleException(string message) : AppException(message, StatusCodes.Status400BadRequest);

public sealed class UnauthorizedException(string message) : AppException(message, StatusCodes.Status401Unauthorized);

/// <summary>Not allowed for a reason the frontend should explain, identified by <c>code</c>.</summary>
public sealed class ForbiddenException(string message, string code) : AppException(message, StatusCodes.Status403Forbidden, code);

/// <summary>The "code" values the frontend can switch on.</summary>
public static class ErrorCodes
{
    public const string PlanLimitReached = "plan_limit_reached";
    /// <summary>The module isn't part of the company's plan.</summary>
    public const string PlanFeatureUnavailable = "plan_feature_unavailable";
    public const string SubscriptionExpired = "subscription_expired";
    public const string PasswordChangeRequired = "password_change_required";
    public const string RegistrationDisabled = "registration_disabled";
}
