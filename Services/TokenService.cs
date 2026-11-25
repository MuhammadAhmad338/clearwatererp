using System.Security.Claims;
using System.Text;
using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClearwaterERP.Api.Services;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "";
    public string Audience { get; set; } = "";

    /// <summary>HMAC signing key, at least 32 characters. Keep it out of appsettings.json in production (use env vars / a secret store).</summary>
    public string Key { get; set; } = "";

    public int ExpiryMinutes { get; set; } = 480;

    public SymmetricSecurityKey SigningKey => new(Encoding.UTF8.GetBytes(Key));
}

/// <summary>
/// Issues access tokens. The token only identifies the user and tenant; permissions are
/// loaded fresh from the database on every request (see JwtEvents), so role changes and
/// deactivations take effect immediately.
/// </summary>
public sealed class TokenService(IOptions<JwtOptions> options)
{
    private readonly JsonWebTokenHandler _handler = new();

    public (string Token, DateTime ExpiresAt) CreateToken(User user) => Create(
    [
        new Claim(CurrentUser.UserIdClaim, user.Id.ToString()),
        new Claim(CurrentUser.TenantIdClaim, user.TenantId.ToString()),
        new Claim("email", user.Email),
        new Claim("name", user.FullName),
    ]);

    /// <summary>A platform admin token has no tenant, so every tenant-owned query returns nothing for it.</summary>
    public (string Token, DateTime ExpiresAt) CreateAdminToken(PlatformAdmin admin) => Create(
    [
        new Claim(CurrentUser.UserIdClaim, admin.Id.ToString()),
        new Claim(AccessClaims.TokenType, AccessClaims.PlatformAdminTokenType),
        new Claim("email", admin.Email),
        new Claim("name", admin.FullName),
    ]);

    private (string Token, DateTime ExpiresAt) Create(Claim[] claims)
    {
        var jwt = options.Value;
        var expiresAt = DateTime.UtcNow.AddMinutes(jwt.ExpiryMinutes);

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Expires = expiresAt,
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(jwt.SigningKey, SecurityAlgorithms.HmacSha256),
        });

        return (token, expiresAt);
    }
}
