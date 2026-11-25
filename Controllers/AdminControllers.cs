using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>Sign-in for the software owner (not a company user).</summary>
[ApiController]
[Route("api/admin/auth")]
[Tags("Platform admin")]
public class AdminAuthController(PlatformAdminService admin) : ControllerBase
{
    /// <summary>Returns a platform admin token. It only works on /api/admin endpoints.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AdminAuthResponse>> Login(AdminLoginRequest request, CancellationToken ct) =>
        Ok(await admin.LoginAsync(request, ct));
}

/// <summary>Companies and their subscriptions. Platform admin token required.</summary>
[ApiController]
[Route("api/admin/tenants")]
[Tags("Platform admin")]
[Authorize(Policy = AccessClaims.PlatformAdminPolicy)]
public class AdminTenantsController(PlatformAdminService admin) : ControllerBase
{
    /// <summary>All companies, soonest paid-until first. Filter by status (Active, Expired, Deactivated) or expiringWithinDays.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminTenantDto>>> List([FromQuery] AdminTenantQuery query, CancellationToken ct) =>
        Ok(await admin.ListTenantsAsync(query, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AdminTenantDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await admin.GetTenantAsync(id, ct));

    /// <summary>Create a company and its owner login. The response holds the temporary password, shown only once.</summary>
    [HttpPost]
    public async Task<ActionResult<CreatedTenantResponse>> Create(CreateTenantRequest request, CancellationToken ct)
    {
        var created = await admin.CreateTenantAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Tenant.Id }, created);
    }

    /// <summary>Renew (move paidUntil forward), change plan, or edit notes.</summary>
    [HttpPut("{id:guid}/subscription")]
    public async Task<ActionResult<AdminTenantDto>> UpdateSubscription(Guid id, UpdateSubscriptionRequest request, CancellationToken ct) =>
        Ok(await admin.UpdateSubscriptionAsync(id, request, ct));

    /// <summary>Switch the company off: nobody in it can sign in, and existing tokens stop working at once.</summary>
    [HttpPost("{id:guid}/deactivate")]
    public async Task<ActionResult<AdminTenantDto>> Deactivate(Guid id, CancellationToken ct) =>
        Ok(await admin.SetActiveAsync(id, false, ct));

    [HttpPost("{id:guid}/activate")]
    public async Task<ActionResult<AdminTenantDto>> Activate(Guid id, CancellationToken ct) =>
        Ok(await admin.SetActiveAsync(id, true, ct));

    [HttpGet("{id:guid}/users")]
    public async Task<ActionResult<List<AdminUserDto>>> Users(Guid id, CancellationToken ct) =>
        Ok(await admin.ListUsersAsync(id, ct));

    /// <summary>Set a temporary password (generated if empty). The user must change it on next sign-in.</summary>
    [HttpPost("{id:guid}/users/{userId:guid}/reset-password")]
    public async Task<ActionResult<TemporaryPasswordResponse>> ResetPassword(Guid id, Guid userId, ResetPasswordRequest request, CancellationToken ct) =>
        Ok(await admin.ResetPasswordAsync(id, userId, request, ct));
}

/// <summary>Settings the sign-in page needs before anyone is logged in.</summary>
[ApiController]
[Route("api/public")]
[Tags("Public")]
public class PublicController(
    Microsoft.Extensions.Options.IOptions<Services.Subscriptions.RegistrationOptions> registration,
    Microsoft.Extensions.Options.IOptions<PlatformOptions> platform) : ControllerBase
{
    /// <summary>registrationEnabled: show or hide the sign-up page. support*: how customers contact you.</summary>
    [HttpGet("config")]
    [AllowAnonymous]
    public ActionResult<PublicConfigDto> Config() =>
        Ok(new PublicConfigDto(registration.Value.Enabled, platform.Value.SupportWhatsApp, platform.Value.SupportEmail));
}
