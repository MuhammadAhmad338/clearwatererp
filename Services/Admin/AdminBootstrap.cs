using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Admin;

/// <summary>
/// "PlatformAdmin" settings. On startup, if Email and Password are set and no admin with that
/// email exists, one is created. An existing admin's password is never overwritten.
/// In production set them via env vars (PlatformAdmin__Email, PlatformAdmin__Password) for the
/// first run, then remove them.
/// </summary>
public sealed class PlatformAdminBootstrapOptions
{
    public const string Section = "PlatformAdmin";
    public string? Email { get; set; }
    public string? Password { get; set; }
    public string FullName { get; set; } = "Platform Admin";
}

/// <summary>Contact details shown to customers ("Platform" in appsettings).</summary>
public sealed class PlatformOptions
{
    public const string Section = "Platform";
    public string? SupportWhatsApp { get; set; }
    public string? SupportEmail { get; set; }
}

public static class AdminBootstrap
{
    public static async Task EnsureAdminAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<IConfiguration>()
            .GetSection(PlatformAdminBootstrapOptions.Section).Get<PlatformAdminBootstrapOptions>();
        if (string.IsNullOrWhiteSpace(options?.Email) || string.IsNullOrEmpty(options.Password)) return;

        if (options.Password.Length < 12)
            throw new InvalidOperationException("PlatformAdmin:Password must be at least 12 characters.");

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var email = AuthService.NormalizeEmail(options.Email);
        if (await db.PlatformAdmins.AnyAsync(a => a.Email == email)) return;

        db.PlatformAdmins.Add(new PlatformAdmin
        {
            FullName = options.FullName.Trim(),
            Email = email,
            PasswordHash = AuthService.HashPassword(options.Password),
        });
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<ILogger<PlatformAdmin>>()
            .LogInformation("Created platform admin {Email}.", email);
    }
}
