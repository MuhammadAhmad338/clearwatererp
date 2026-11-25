using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services;

public sealed class RoleService(AppDbContext db)
{
    public async Task<List<RoleDto>> ListAsync(CancellationToken ct)
    {
        var rows = await db.Roles.AsNoTracking()
            .OrderByDescending(r => r.IsSystem).ThenBy(r => r.Name)
            .Select(r => new { Role = r, UserCount = r.Users.Count })
            .ToListAsync(ct);

        return rows.Select(x => ToDto(x.Role, x.UserCount)).ToList();
    }

    public async Task<RoleDto> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await db.Roles.AsNoTracking()
                      .Where(r => r.Id == id)
                      .Select(r => new { Role = r, UserCount = r.Users.Count })
                      .FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException("Role not found.");

        return ToDto(row.Role, row.UserCount);
    }

    public async Task<RoleDto> CreateAsync(SaveRoleRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        await EnsureNameFreeAsync(name, exceptId: null, ct);

        var role = new Role
        {
            Name = name,
            Description = request.Description?.Trim(),
            Permissions = request.Permissions.Distinct().ToList(),
        };
        db.Roles.Add(role);
        await SaveAsync(ct);

        return ToDto(role, 0);
    }

    public async Task<RoleDto> UpdateAsync(Guid id, SaveRoleRequest request, CancellationToken ct)
    {
        var role = await FindEditableAsync(id, ct);
        var name = request.Name.Trim();
        await EnsureNameFreeAsync(name, exceptId: id, ct);

        role.Name = name;
        role.Description = request.Description?.Trim();
        role.Permissions = request.Permissions.Distinct().ToList();
        await SaveAsync(ct);

        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var role = await FindEditableAsync(id, ct);
        if (await db.Users.AnyAsync(u => u.RoleId == id, ct))
            throw new BusinessRuleException("This role is assigned to users. Move them to another role first.");

        db.Roles.Remove(role);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Role> FindEditableAsync(Guid id, CancellationToken ct)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == id, ct)
                   ?? throw new NotFoundException("Role not found.");
        if (role.IsSystem)
            throw new BusinessRuleException("The Owner role cannot be changed or deleted.");
        return role;
    }

    private async Task EnsureNameFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var lower = name.ToLower();
        if (await db.Roles.AnyAsync(r => r.Name.ToLower() == lower && r.Id != exceptId, ct))
            throw new ConflictException($"A role named '{name}' already exists.");
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException("A role with this name already exists.");
        }
    }

    private static RoleDto ToDto(Role role, int userCount) => new(
        role.Id,
        role.Name,
        role.Description,
        role.IsSystem,
        RolePermissions.Effective(role.IsSystem, role.Permissions),
        userCount);
}
