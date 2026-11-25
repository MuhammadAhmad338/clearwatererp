using System.Security.Claims;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Authorization;

public static class JwtEvents
{
    /// <summary>
    /// Runs after a token's signature and expiry check out. Confirms that the user and the
    /// company are still active, then adds the user's current permissions as claims.
    /// </summary>
    public static async Task OnTokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal!;
        if (!Guid.TryParse(principal.FindFirstValue(CurrentUser.UserIdClaim), out var userId) ||
            !Guid.TryParse(principal.FindFirstValue(CurrentUser.TenantIdClaim), out var tenantId))
        {
            context.Fail("Token is missing user or tenant.");
            return;
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();

        // The tenant filter can't apply yet (the request has no user until this event finishes),
        // so filter by user and tenant explicitly.
        var account = await db.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(u => u.Id == userId && u.TenantId == tenantId && u.IsActive)
            .Where(u => db.Tenants.Any(t => t.Id == u.TenantId && t.IsActive))
            .Select(u => new { u.Role.IsSystem, u.Role.Permissions })
            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

        if (account is null)
        {
            context.Fail("User or company is inactive.");
            return;
        }

        var identity = (ClaimsIdentity)principal.Identity!;
        foreach (var permission in RolePermissions.Effective(account.IsSystem, account.Permissions))
            identity.AddClaim(new Claim(Permissions.ClaimType, permission));
    }
}

public static class RolePermissions
{
    /// <summary>System (Owner) roles always get every permission.</summary>
    public static IReadOnlyList<string> Effective(bool isSystem, IReadOnlyList<string> stored) =>
        isSystem ? Permissions.All : stored.Where(Permissions.All.Contains).ToList();
}
