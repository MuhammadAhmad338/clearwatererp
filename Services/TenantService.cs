using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services;

/// <summary>Settings for the signed-in user's own company.</summary>
public sealed class TenantService(AppDbContext db, ICurrentUser currentUser)
{
    public async Task<TenantDto> GetAsync(CancellationToken ct) => ToDto(await LoadAsync(ct));

    public async Task<TenantDto> UpdateAsync(UpdateTenantRequest request, CancellationToken ct)
    {
        var tenant = await LoadAsync(ct);
        tenant.Name = request.Name.Trim();
        await db.SaveChangesAsync(ct);
        return ToDto(tenant);
    }

    // Tenant isn't tenant-owned (it IS the tenant), so scope it by the signed-in tenant id here.
    private async Task<Tenant> LoadAsync(CancellationToken ct)
    {
        var tenantId = currentUser.TenantId ?? throw new UnauthorizedException("Not signed in.");
        return await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct)
               ?? throw new NotFoundException("Company not found.");
    }

    private static TenantDto ToDto(Tenant t) => new(t.Id, t.Name, t.Plan.ToString(), t.IsActive, t.CreatedAt);
}
