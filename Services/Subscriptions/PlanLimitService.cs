using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Subscriptions;

public enum LimitedResource { Users, Warehouses, Products }

/// <summary>
/// Checks the signed-in company's plan before something that counts towards a limit is
/// created or reactivated. Only active rows count, so deactivating one frees a slot.
/// After a downgrade, rows over the limit keep working; the company just can't add more.
/// </summary>
public sealed class PlanLimitService(AppDbContext db, ICurrentUser currentUser)
{
    public async Task EnsureCanAddAsync(LimitedResource resource, CancellationToken ct)
    {
        var tenant = await LoadTenantAsync(ct);
        var limit = LimitOf(PlanCatalog.For(tenant.Plan), resource);
        if (limit is null) return;

        var used = await CountAsync(resource, ct);
        if (used >= limit)
            throw new ForbiddenException(
                $"Your {tenant.Plan} plan allows {limit} active {Label(resource)}. Upgrade your plan to add more.",
                ErrorCodes.PlanLimitReached);
    }

    public async Task<SubscriptionDto> GetSubscriptionAsync(CancellationToken ct)
    {
        var tenant = await LoadTenantAsync(ct);
        var limits = PlanCatalog.For(tenant.Plan);
        var usage = new List<UsageDto>();
        foreach (var resource in Enum.GetValues<LimitedResource>())
            usage.Add(new UsageDto(resource.ToString(), await CountAsync(resource, ct), LimitOf(limits, resource)));

        var status = Subscription.StatusOf(tenant.IsActive, tenant.PaidUntil);
        return new SubscriptionDto(
            tenant.Plan.ToString(),
            tenant.PaidUntil,
            status.ToString(),
            Subscription.DaysLeft(tenant.PaidUntil),
            status != SubscriptionStatus.Active,
            usage,
            PlanCatalog.FeaturesOf(tenant.Plan));
    }

    private async Task<Tenant> LoadTenantAsync(CancellationToken ct)
    {
        var tenantId = currentUser.TenantId ?? throw new UnauthorizedException("Not signed in.");
        return await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct)
               ?? throw new NotFoundException("Company not found.");
    }

    // The tenant query filter scopes these counts to the signed-in company.
    private Task<int> CountAsync(LimitedResource resource, CancellationToken ct) => resource switch
    {
        LimitedResource.Users => db.Users.CountAsync(u => u.IsActive, ct),
        LimitedResource.Warehouses => db.Warehouses.CountAsync(w => w.IsActive, ct),
        LimitedResource.Products => db.Products.CountAsync(p => p.IsActive, ct),
        _ => throw new ArgumentOutOfRangeException(nameof(resource)),
    };

    private static int? LimitOf(PlanLimits limits, LimitedResource resource) => resource switch
    {
        LimitedResource.Users => limits.MaxUsers,
        LimitedResource.Warehouses => limits.MaxWarehouses,
        LimitedResource.Products => limits.MaxProducts,
        _ => throw new ArgumentOutOfRangeException(nameof(resource)),
    };

    private static string Label(LimitedResource resource) => resource switch
    {
        LimitedResource.Users => "users",
        LimitedResource.Warehouses => "warehouses",
        _ => "products",
    };
}
