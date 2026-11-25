using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services;
using ClearwaterERP.Api.Services.Subscriptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>The signed-in user's own company.</summary>
[ApiController]
[Route("api/tenant")]
public class TenantController(TenantService tenants, PlanLimitService limits) : ControllerBase
{
    [HttpGet]
    [Authorize]
    public async Task<ActionResult<TenantDto>> Get(CancellationToken ct) =>
        Ok(await tenants.GetAsync(ct));

    /// <summary>Plan, paid-until date, status and usage against the plan's limits. Works even when expired.</summary>
    [HttpGet("subscription")]
    [Authorize]
    [AllowRestrictedAccess]
    public async Task<ActionResult<SubscriptionDto>> Subscription(CancellationToken ct) =>
        Ok(await limits.GetSubscriptionAsync(ct));

    [HttpPut]
    [HasPermission(Permissions.TenantManage)]
    public async Task<ActionResult<TenantDto>> Update(UpdateTenantRequest request, CancellationToken ct) =>
        Ok(await tenants.UpdateAsync(request, ct));
}
