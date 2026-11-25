using System.Security.Claims;

namespace ClearwaterERP.Api.Services;

/// <summary>Who is making the current request, read from the JWT.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    Guid? TenantId { get; }
}

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public const string TenantIdClaim = "tenant_id";
    public const string UserIdClaim = "sub";

    public Guid? UserId => ReadGuid(UserIdClaim);
    public Guid? TenantId => ReadGuid(TenantIdClaim);

    private Guid? ReadGuid(string claimType)
    {
        var value = accessor.HttpContext?.User.FindFirstValue(claimType);
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
