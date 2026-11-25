using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Subscriptions;

public sealed record NewCompany(
    string CompanyName,
    string OwnerFullName,
    string OwnerEmail,
    string Password,
    SubscriptionPlan Plan,
    DateOnly PaidUntil,
    bool MustChangePassword,
    string? AdminNotes = null);

/// <summary>Self sign-up settings ("Registration" in appsettings). Off by default: companies are created by the platform admin.</summary>
public sealed class RegistrationOptions
{
    public const string Section = "Registration";
    public bool Enabled { get; set; }
    public int TrialDays { get; set; } = 14;
    public SubscriptionPlan TrialPlan { get; set; } = SubscriptionPlan.Starter;
}

public static class CompanyProvisioning
{
    /// <summary>
    /// Creates a company with its Owner role, owner user, MAIN warehouse and default units,
    /// in one SaveChanges (all rows or none). Used by self sign-up and by the platform admin.
    /// </summary>
    public static async Task<(Tenant Tenant, Role OwnerRole, User Owner)> CreateAsync(
        AppDbContext db, NewCompany company, CancellationToken ct)
    {
        var email = AuthService.NormalizeEmail(company.OwnerEmail);
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("An account with this email already exists.");

        var tenant = new Tenant
        {
            Name = company.CompanyName.Trim(),
            Plan = company.Plan,
            PaidUntil = company.PaidUntil,
            AdminNotes = string.IsNullOrWhiteSpace(company.AdminNotes) ? null : company.AdminNotes.Trim(),
        };
        var ownerRole = new Role
        {
            TenantId = tenant.Id,
            Name = "Owner",
            Description = "Full access to everything. Cannot be edited or deleted.",
            IsSystem = true,
        };
        var owner = new User
        {
            TenantId = tenant.Id,
            FullName = company.OwnerFullName.Trim(),
            Email = email,
            PasswordHash = AuthService.HashPassword(company.Password),
            Role = ownerRole,
            MustChangePassword = company.MustChangePassword,
        };

        db.AddRange(tenant, ownerRole, owner);
        db.AddRange(TenantDefaults.InventoryFor(tenant.Id));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException("An account with this email already exists.");
        }

        return (tenant, ownerRole, owner);
    }
}
