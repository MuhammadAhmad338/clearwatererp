using System.Linq.Expressions;
using System.Security.Cryptography;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Subscriptions;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Admin;

/// <summary>
/// The software owner's tools: sign in, create companies, renew or change plans, switch
/// companies off and reset passwords. Works across tenants on purpose, so every query on
/// tenant-owned data uses IgnoreQueryFilters with an explicit TenantId condition.
/// Never touches a company's business data.
/// </summary>
public sealed class PlatformAdminService(AppDbContext db, TokenService tokens)
{
    private const string InvalidCredentials = "Invalid email or password.";
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword("timing-equalizer");

    public async Task<AdminAuthResponse> LoginAsync(AdminLoginRequest request, CancellationToken ct)
    {
        var email = AuthService.NormalizeEmail(request.Email);
        var admin = await db.PlatformAdmins.FirstOrDefaultAsync(a => a.Email == email, ct);
        if (admin is null)
        {
            BCrypt.Net.BCrypt.Verify(request.Password, DummyHash);
            throw new UnauthorizedException(InvalidCredentials);
        }
        if (!BCrypt.Net.BCrypt.Verify(request.Password, admin.PasswordHash) || !admin.IsActive)
            throw new UnauthorizedException(InvalidCredentials);

        admin.LastLoginAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var (token, expiresAt) = tokens.CreateAdminToken(admin);
        return new AdminAuthResponse(token, expiresAt, new AdminDto(admin.Id, admin.FullName, admin.Email));
    }

    public async Task<PagedResult<AdminTenantDto>> ListTenantsAsync(AdminTenantQuery query, CancellationToken ct)
    {
        var today = Subscription.Today;
        var tenants = db.Tenants.AsNoTracking();

        if (Search.Pattern(query.Search) is { } pattern)
            tenants = tenants.Where(t =>
                EF.Functions.ILike(t.Name, pattern, Search.Escape) ||
                db.Users.IgnoreQueryFilters().Any(u => u.TenantId == t.Id && EF.Functions.ILike(u.Email, pattern, Search.Escape)));

        tenants = query.Status switch
        {
            SubscriptionStatus.Deactivated => tenants.Where(t => !t.IsActive),
            SubscriptionStatus.Expired => tenants.Where(t => t.IsActive && t.PaidUntil < today),
            SubscriptionStatus.Active => tenants.Where(t => t.IsActive && t.PaidUntil >= today),
            _ => tenants,
        };

        if (query.ExpiringWithinDays is { } days)
            tenants = tenants.Where(t => t.PaidUntil >= today && t.PaidUntil <= today.AddDays(days));

        var total = await tenants.CountAsync(ct);
        var rows = await tenants
            .OrderBy(t => t.PaidUntil).ThenBy(t => t.Name)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(Row)
            .ToListAsync(ct);

        return new PagedResult<AdminTenantDto>(rows.Select(ToDto).ToList(), query.Page, query.PageSize, total);
    }

    public async Task<AdminTenantDto> GetTenantAsync(Guid id, CancellationToken ct) =>
        ToDto(await db.Tenants.AsNoTracking().Where(t => t.Id == id).Select(Row).FirstOrDefaultAsync(ct)
              ?? throw new NotFoundException("Company not found."));

    public async Task<CreatedTenantResponse> CreateTenantAsync(CreateTenantRequest request, CancellationToken ct)
    {
        var password = string.IsNullOrEmpty(request.TemporaryPassword) ? GeneratePassword() : request.TemporaryPassword;
        var (tenant, _, owner) = await CompanyProvisioning.CreateAsync(db, new NewCompany(
            request.CompanyName, request.OwnerFullName, request.OwnerEmail, password,
            request.Plan, request.PaidUntil, MustChangePassword: true, request.AdminNotes), ct);

        return new CreatedTenantResponse(await GetTenantAsync(tenant.Id, ct), owner.Email, password);
    }

    public async Task<AdminTenantDto> UpdateSubscriptionAsync(Guid id, UpdateSubscriptionRequest request, CancellationToken ct)
    {
        var tenant = await FindAsync(id, ct);
        tenant.Plan = request.Plan;
        tenant.PaidUntil = request.PaidUntil;
        tenant.AdminNotes = string.IsNullOrWhiteSpace(request.AdminNotes) ? null : request.AdminNotes.Trim();
        await db.SaveChangesAsync(ct);
        return await GetTenantAsync(id, ct);
    }

    public async Task<AdminTenantDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct)
    {
        var tenant = await FindAsync(id, ct);
        tenant.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        return await GetTenantAsync(id, ct);
    }

    public async Task<List<AdminUserDto>> ListUsersAsync(Guid tenantId, CancellationToken ct)
    {
        await FindAsync(tenantId, ct);
        return await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.TenantId == tenantId)
            .OrderByDescending(u => u.Role.IsSystem).ThenBy(u => u.FullName)
            .Select(u => new AdminUserDto(u.Id, u.FullName, u.Email, u.Role.Name, u.IsActive, u.MustChangePassword, u.LastLoginAt))
            .ToListAsync(ct);
    }

    /// <summary>For "I forgot my password" messages: sets a temporary password the user must change.</summary>
    public async Task<TemporaryPasswordResponse> ResetPasswordAsync(Guid tenantId, Guid userId, ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await db.Users.IgnoreQueryFilters()
                       .FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId, ct)
                   ?? throw new NotFoundException("User not found.");

        var password = string.IsNullOrEmpty(request.TemporaryPassword) ? GeneratePassword() : request.TemporaryPassword;
        user.PasswordHash = AuthService.HashPassword(password);
        user.MustChangePassword = true;
        await db.SaveChangesAsync(ct);
        return new TemporaryPasswordResponse(user.Email, password);
    }

    private async Task<Tenant> FindAsync(Guid id, CancellationToken ct) =>
        await db.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct)
        ?? throw new NotFoundException("Company not found.");

    // Projects in SQL; status and days-left are worked out afterwards from IsActive and PaidUntil.
    private sealed class TenantRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = "";
        public SubscriptionPlan Plan { get; init; }
        public DateOnly PaidUntil { get; init; }
        public bool IsActive { get; init; }
        public string? OwnerName { get; init; }
        public string? OwnerEmail { get; init; }
        public int ActiveUsers { get; init; }
        public string? AdminNotes { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    private Expression<Func<Tenant, TenantRow>> Row => t => new TenantRow
    {
        Id = t.Id,
        Name = t.Name,
        Plan = t.Plan,
        PaidUntil = t.PaidUntil,
        IsActive = t.IsActive,
        // The first Owner created is the company's main contact.
        OwnerName = db.Users.IgnoreQueryFilters().Where(u => u.TenantId == t.Id && u.Role.IsSystem)
            .OrderBy(u => u.CreatedAt).Select(u => u.FullName).FirstOrDefault(),
        OwnerEmail = db.Users.IgnoreQueryFilters().Where(u => u.TenantId == t.Id && u.Role.IsSystem)
            .OrderBy(u => u.CreatedAt).Select(u => u.Email).FirstOrDefault(),
        ActiveUsers = db.Users.IgnoreQueryFilters().Count(u => u.TenantId == t.Id && u.IsActive),
        AdminNotes = t.AdminNotes,
        CreatedAt = t.CreatedAt,
    };

    private static AdminTenantDto ToDto(TenantRow r) => new(
        r.Id, r.Name, r.Plan.ToString(), r.PaidUntil,
        Subscription.StatusOf(r.IsActive, r.PaidUntil).ToString(), Subscription.DaysLeft(r.PaidUntil),
        r.IsActive, r.OwnerName, r.OwnerEmail, r.ActiveUsers, r.AdminNotes, r.CreatedAt);

    /// <summary>12 characters, easy to read out (no 0/O, 1/l/I), always with a letter and a digit.</summary>
    private static string GeneratePassword()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
        while (true)
        {
            var password = RandomNumberGenerator.GetString(alphabet, 12);
            if (password.Any(char.IsLetter) && password.Any(char.IsDigit)) return password;
        }
    }
}
