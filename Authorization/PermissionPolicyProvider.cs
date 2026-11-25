using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ClearwaterERP.Api.Authorization;

/// <summary>
/// Builds an authorization policy on demand for every "perm:xyz" policy name,
/// so permissions don't each need registering in Program.cs.
/// A policy passes when the user's JWT carries a matching "permission" claim.
/// </summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public const string PolicyPrefix = "perm:";

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(PolicyPrefix, StringComparison.Ordinal))
            return await base.GetPolicyAsync(policyName);

        var permission = policyName[PolicyPrefix.Length..];
        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(Permissions.ClaimType, permission)
            .Build();
    }
}
