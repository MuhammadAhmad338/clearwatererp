using ClearwaterERP.Api.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Middleware;

/// <summary>
/// Marks an endpoint that stays usable while the user must change their password or the
/// subscription has expired (e.g. change-password, "who am I", subscription status).
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class AllowRestrictedAccessAttribute : Attribute;

/// <summary>
/// Runs after authentication and authorization and applies two account-wide restrictions:
/// 1. Password change pending: only endpoints marked [AllowRestrictedAccess] work (403).
/// 2. Subscription expired: read-only. GETs work; writes return 402 Payment Required.
/// </summary>
public sealed class AccessGateMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problemDetails)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true ||
            context.GetEndpoint()?.Metadata.GetMetadata<AllowRestrictedAccessAttribute>() is not null)
        {
            await next(context);
            return;
        }

        if (user.HasClaim(AccessClaims.MustChangePassword, "true"))
        {
            await RejectAsync(context, problemDetails, StatusCodes.Status403Forbidden,
                "Please change your password before continuing.", ErrorCodes.PasswordChangeRequired);
            return;
        }

        if (user.HasClaim(AccessClaims.SubscriptionExpired, "true") && !IsReadOnly(context.Request.Method))
        {
            await RejectAsync(context, problemDetails, StatusCodes.Status402PaymentRequired,
                "Your subscription has expired. Your data is safe and can still be viewed; contact us to renew.",
                ErrorCodes.SubscriptionExpired);
            return;
        }

        await next(context);
    }

    private static bool IsReadOnly(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

    private static async Task RejectAsync(HttpContext context, IProblemDetailsService problemDetails, int status, string title, string code)
    {
        context.Response.StatusCode = status;
        var problem = new ProblemDetails { Status = status, Title = title };
        problem.Extensions["code"] = code;
        await problemDetails.WriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
    }
}
