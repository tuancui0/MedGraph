using MedGraph.Infrastructure.Persistence;
using MedGraph.Modules.Identity.Domain;
using MedGraph.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MedGraph.Infrastructure.Seeding;

/// <summary>Applies migrations and idempotent reference data. Run by the one-shot migrate step.</summary>
public partial class DatabaseInitializer(
    MedGraphDbContext db,
    RoleManager<Role> roles,
    UserManager<User> users,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger)
{
    public async Task RunAsync(CancellationToken ct)
    {
        await db.Database.MigrateAsync(ct);
        await SeedRolesAsync();
        await SeedReferenceDataAsync(ct);
        await SeedAdministratorAsync();
        await RestrictApplicationRoleAsync(ct);
    }

    partial void AddReferenceSeeders(List<Func<CancellationToken, Task>> seeders);

    private async Task SeedReferenceDataAsync(CancellationToken ct)
    {
        var seeders = new List<Func<CancellationToken, Task>>();
        AddReferenceSeeders(seeders);
        foreach (var seed in seeders) await seed(ct);
    }

    private async Task SeedRolesAsync()
    {
        foreach (var name in Roles.All)
        {
            if (!await roles.RoleExistsAsync(name)) Check(await roles.CreateAsync(new Role(name)));
        }
    }

    private async Task SeedAdministratorAsync()
    {
        var email = configuration["Seed:AdminEmail"];
        var password = configuration["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return;
        if ((await users.GetUsersInRoleAsync(Roles.Admin)).Count > 0) return;

        if (await users.FindByEmailAsync(email) is not null)
        {
            // Never take over an account somebody else may have registered.
            logger.LogWarning("The bootstrap administrator was not created because the email is already registered.");
            return;
        }

        var admin = new User { Email = email, UserName = email, DisplayName = "Administrator" };
        Check(await users.CreateAsync(admin, password));
        Check(await users.AddToRoleAsync(admin, Roles.Admin));
        logger.LogInformation("Created the bootstrap administrator.");
    }

    /// <summary>
    /// Grants the runtime database role read and write access while keeping the audit log append-only.
    /// </summary>
    private async Task RestrictApplicationRoleAsync(CancellationToken ct)
    {
        var role = configuration["Database:ApplicationRole"];
        if (string.IsNullOrWhiteSpace(role)) return;
        if (!role.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            throw new InvalidOperationException("Database:ApplicationRole may contain only letters, digits and underscores.");
        }

        // The role name is validated above; PostgreSQL does not accept identifiers as parameters.
        var sql = $"""
            GRANT USAGE ON SCHEMA public TO "{role}";
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO "{role}";
            REVOKE UPDATE, DELETE, TRUNCATE ON audit_logs FROM "{role}";
            REVOKE INSERT, UPDATE, DELETE ON "__EFMigrationsHistory" FROM "{role}";
            """;
        await db.Database.ExecuteSqlRawAsync(sql, ct);
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Seeding failed: " + string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}
