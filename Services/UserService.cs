using System.Linq.Expressions;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Subscriptions;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services;

/// <summary>Manages the users of the signed-in company. The tenant filter scopes every query.</summary>
public sealed class UserService(AppDbContext db, ICurrentUser currentUser, PlanLimitService limits)
{
    private static readonly Expression<Func<User, UserDto>> ToDto = u => new UserDto(
        u.Id, u.FullName, u.Email, u.IsActive, u.RoleId, u.Role.Name, u.LastLoginAt, u.CreatedAt);

    public Task<List<UserDto>> ListAsync(CancellationToken ct) =>
        db.Users.AsNoTracking().OrderBy(u => u.FullName).Select(ToDto).ToListAsync(ct);

    public async Task<UserDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("User not found.");

    public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        await EnsureRoleExistsAsync(request.RoleId, ct);
        await limits.EnsureCanAddAsync(LimitedResource.Users, ct);

        var email = AuthService.NormalizeEmail(request.Email);
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("A user with this email already exists.");

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            PasswordHash = AuthService.HashPassword(request.Password),
            RoleId = request.RoleId,
        };
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException("A user with this email already exists.");
        }

        return await GetAsync(user.Id, ct);
    }

    public async Task<UserDto> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct)
    {
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id, ct)
                   ?? throw new NotFoundException("User not found.");

        if (user.Id == currentUser.UserId && !request.IsActive)
            throw new BusinessRuleException("You cannot deactivate your own account.");

        if (!user.IsActive && request.IsActive)
            await limits.EnsureCanAddAsync(LimitedResource.Users, ct);

        if (request.RoleId != user.RoleId)
            await EnsureRoleExistsAsync(request.RoleId, ct);

        // Never leave the company without an active Owner.
        var losesOwner = user.Role.IsSystem && user.IsActive && (!request.IsActive || request.RoleId != user.RoleId);
        if (losesOwner && !await db.Users.AnyAsync(u => u.Id != user.Id && u.IsActive && u.Role.IsSystem, ct))
            throw new BusinessRuleException("The company must keep at least one active Owner.");

        user.FullName = request.FullName.Trim();
        user.RoleId = request.RoleId;
        user.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);

        return await GetAsync(user.Id, ct);
    }

    private async Task EnsureRoleExistsAsync(Guid roleId, CancellationToken ct)
    {
        // The tenant filter means a role from another company counts as "not found".
        if (!await db.Roles.AnyAsync(r => r.Id == roleId, ct))
            throw new BusinessRuleException("Role not found.");
    }
}
