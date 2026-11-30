using System.Security.Claims;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Services;
using ClearwaterERP.Api.Services.Subscriptions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Authorization;

public static class JwtEvents
{
    /// <summary>
    /// Runs after a token's signature and expiry check out. Re-reads the account from the
    /// database, so deactivation, role changes, renewals and password changes apply immediately.
    /// </summary>
    public static async Task OnTokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal!;
        var identity = (ClaimsIdentity)principal.Identity!;
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var ct = context.HttpContext.RequestAborted;

        if (!Guid.TryParse(principal.FindFirstValue(CurrentUser.UserIdClaim), out var userId))
        {
            context.Fail("Token is missing the user.");
            return;
        }

        if (principal.FindFirstValue(AccessClaims.TokenType) == AccessClaims.PlatformAdminTokenType)
        {
            if (principal.HasClaim(c => c.Type == CurrentUser.TenantIdClaim) ||
                !await db.PlatformAdmins.AnyAsync(a => a.Id == userId && a.IsActive, ct))
            {
                context.Fail("Platform admin is inactive.");
                return;
            }
            identity.AddClaim(new Claim(AccessClaims.PlatformAdmin, "true"));
            return;
        }

        if (!Guid.TryParse(principal.FindFirstValue(CurrentUser.TenantIdClaim), out var tenantId))
        {
            context.Fail("Token is missing the tenant.");
            return;
        }

        // The tenant filter can't apply yet (the request has no user until this event finishes),
        // so filter by user and tenant explicitly.
        var account = await db.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(u => u.Id == userId && u.TenantId == tenantId && u.IsActive)
            .Join(db.Tenants.Where(t => t.IsActive), u => u.TenantId, t => t.Id,
                (u, t) => new { u.Role.IsSystem, u.Role.Permissions, u.MustChangePassword, t.PaidUntil, t.Plan })
            .FirstOrDefaultAsync(ct);

        if (account is null)
        {
            context.Fail("User or company is inactive.");
            return;
        }

        foreach (var permission in RolePermissions.Effective(account.IsSystem, account.Permissions))
            identity.AddClaim(new Claim(Permissions.ClaimType, permission));

        // AccessGateMiddleware reads these.
        identity.AddClaim(new Claim(AccessClaims.Plan, account.Plan.ToString()));
        if (account.MustChangePassword)
            identity.AddClaim(new Claim(AccessClaims.MustChangePassword, "true"));
        if (account.PaidUntil < Subscription.Today)
            identity.AddClaim(new Claim(AccessClaims.SubscriptionExpired, "true"));
    }
}

public static class RolePermissions
{
    /// <summary>System (Owner) roles always get every permission.</summary>
    public static IReadOnlyList<string> Effective(bool isSystem, IReadOnlyList<string> stored) =>
        isSystem ? Permissions.All : stored.Where(Permissions.All.Contains).ToList();
}
