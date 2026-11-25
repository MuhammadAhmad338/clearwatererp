using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services;

public sealed class AuthService(AppDbContext db, TokenService tokens, ICurrentUser currentUser)
{
    private const string InvalidCredentials = "Invalid email or password.";

    // Checked against when the email doesn't exist, so a login attempt takes the same time
    // whether or not the account exists (this stops people probing for valid emails).
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword("timing-equalizer");

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
    public static string HashPassword(string password) => BCrypt.Net.BCrypt.HashPassword(password);

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("An account with this email already exists.");

        var tenant = new Tenant { Name = request.CompanyName.Trim() };
        var ownerRole = new Role
        {
            TenantId = tenant.Id,
            Name = "Owner",
            Description = "Full access to everything. Cannot be edited or deleted.",
            IsSystem = true,
        };
        var user = new User
        {
            TenantId = tenant.Id,
            FullName = request.FullName.Trim(),
            Email = email,
            PasswordHash = HashPassword(request.Password),
            Role = ownerRole,
            LastLoginAt = DateTime.UtcNow,
        };

        db.AddRange(tenant, ownerRole, user);
        db.AddRange(TenantDefaults.InventoryFor(tenant.Id));
        try
        {
            await db.SaveChangesAsync(ct); // one SaveChanges = one transaction: all rows or none
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException("An account with this email already exists.");
        }

        return BuildResponse(user, ownerRole, tenant);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);

        // Nobody is signed in yet, so look across all tenants on purpose.
        var user = await db.Users.IgnoreQueryFilters()
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user is null)
        {
            BCrypt.Net.BCrypt.Verify(request.Password, DummyHash);
            throw new UnauthorizedException(InvalidCredentials);
        }

        if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            throw new UnauthorizedException(InvalidCredentials);

        var tenant = await db.Tenants.FirstAsync(t => t.Id == user.TenantId, ct);
        if (!user.IsActive || !tenant.IsActive)
            throw new UnauthorizedException("This account has been deactivated.");

        user.LastLoginAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return BuildResponse(user, user.Role, tenant);
    }

    public async Task<MeResponse> GetMeAsync(CancellationToken ct)
    {
        var (user, tenant) = await LoadCurrentAsync(ct);
        return BuildMe(user, user.Role, tenant);
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
    {
        var (user, _) = await LoadCurrentAsync(ct);
        if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
            throw new BusinessRuleException("Current password is incorrect.");

        user.PasswordHash = HashPassword(request.NewPassword);
        await db.SaveChangesAsync(ct);
    }

    private async Task<(User User, Tenant Tenant)> LoadCurrentAsync(CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new UnauthorizedException("Not signed in.");
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new UnauthorizedException("Not signed in.");
        var tenant = await db.Tenants.FirstAsync(t => t.Id == user.TenantId, ct);
        return (user, tenant);
    }

    private AuthResponse BuildResponse(User user, Role role, Tenant tenant)
    {
        var (token, expiresAt) = tokens.CreateToken(user);
        return new AuthResponse(token, expiresAt, BuildMe(user, role, tenant));
    }

    private static MeResponse BuildMe(User user, Role role, Tenant tenant) => new(
        user.Id,
        user.FullName,
        user.Email,
        tenant.Id,
        tenant.Name,
        tenant.Plan.ToString(),
        role.Name,
        RolePermissions.Effective(role.IsSystem, role.Permissions));
}
