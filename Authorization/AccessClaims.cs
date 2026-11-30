namespace ClearwaterERP.Api.Authorization;

/// <summary>
/// Claim names used for access control. Only <see cref="TokenType"/> is inside the signed token;
/// the others are added by JwtEvents after checking the database on each request.
/// </summary>
public static class AccessClaims
{
    public const string TokenType = "token_type";
    public const string PlatformAdminTokenType = "platform_admin";

    /// <summary>Added only after the platform admin is confirmed active in the database.</summary>
    public const string PlatformAdmin = "platform_admin";
    public const string MustChangePassword = "must_change_password";
    public const string SubscriptionExpired = "subscription_expired";
    /// <summary>The company's current plan (Starter / Plus / Pro), read from the database on every request.</summary>
    public const string Plan = "plan";

    public const string PlatformAdminPolicy = "PlatformAdmin";
}
