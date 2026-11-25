using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService auth) : ControllerBase
{
    /// <summary>Self sign-up (starts a free trial). Returns 403 registration_disabled unless Registration:Enabled is true.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct) =>
        Ok(await auth.RegisterAsync(request, ct));

    /// <summary>Sign in. Copy accessToken into Swagger's Authorize button.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) =>
        Ok(await auth.LoginAsync(request, ct));

    /// <summary>The signed-in user, their company and their effective permissions.</summary>
    [HttpGet("me")]
    [Authorize]
    [AllowRestrictedAccess]
    public async Task<ActionResult<MeResponse>> Me(CancellationToken ct) =>
        Ok(await auth.GetMeAsync(ct));

    [HttpPost("change-password")]
    [Authorize]
    [AllowRestrictedAccess]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await auth.ChangePasswordAsync(request, ct);
        return NoContent();
    }
}
