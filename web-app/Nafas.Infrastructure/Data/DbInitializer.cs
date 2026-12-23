using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nafas.Domain.Constants;
using Nafas.Infrastructure.Identity;

namespace Nafas.Infrastructure.Data;

/// <summary>
/// Creates the schema (EnsureCreated works for SQLite, PostgreSQL and SQL Server on a fresh database),
/// adds columns introduced later to existing databases (SchemaUpgrader, nullable only),
/// the three roles, and optionally an admin account from configuration (Seed:Admin:*).
/// </summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Nafas.Seed");
        var config = sp.GetRequiredService<IConfiguration>();

        var db = sp.GetRequiredService<NafasDbContext>();
        await db.Database.EnsureCreatedAsync(ct);
        await SchemaUpgrader.UpgradeAsync(db, log, ct);   // additive columns for databases created before the upgrade

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in AppRoles.All)
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));
        }

        var email = config["Seed:Admin:Email"];
        var password = config["Seed:Admin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            log.LogInformation("No Seed:Admin configured; skipping admin seeding.");
            return;
        }

        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        if (await users.FindByEmailAsync(email) is not null) return;

        var admin = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = config["Seed:Admin:DisplayName"] ?? "Admin"
        };
        var result = await users.CreateAsync(admin, password);
        if (!result.Succeeded)
        {
            log.LogError("Admin seeding failed: {Errors}", string.Join("; ", result.Errors.Select(e => e.Description)));
            return;
        }
        await users.AddToRoleAsync(admin, AppRoles.Admin);
        log.LogWarning("Seeded admin account {Email}. Change this password before any real use.", email);
    }
}
