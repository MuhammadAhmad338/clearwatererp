using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>The signed-in user's own company.</summary>
[ApiController]
[Route("api/tenant")]
public class TenantController(TenantService tenants) : ControllerBase
{
    [HttpGet]
    [Authorize]
    public async Task<ActionResult<TenantDto>> Get(CancellationToken ct) =>
        Ok(await tenants.GetAsync(ct));

    [HttpPut]
    [HasPermission(Permissions.TenantManage)]
    public async Task<ActionResult<TenantDto>> Update(UpdateTenantRequest request, CancellationToken ct) =>
        Ok(await tenants.UpdateAsync(request, ct));
}
