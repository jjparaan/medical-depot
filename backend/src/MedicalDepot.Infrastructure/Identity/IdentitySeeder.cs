using MedicalDepot.Domain.Auth;
using MedicalDepot.Infrastructure.Caching;
using MedicalDepot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MedicalDepot.Infrastructure.Identity;

public static class IdentitySeeder
{
    /// <summary>
    /// Ensures the roles exist, creates the first Owner and SuperAdmin accounts when configured (each skipped when the
    /// username already exists), and loads the permission cache. It never touches the stored role grants: the
    /// <c>AddRolePermissions</c> migration inserts the defaults once, and a role the SuperAdmin has emptied stays empty.
    /// An existing account is never promoted: a SuperAdmin username that is taken by someone else is logged as an error
    /// and startup carries on.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("MedicalDepot.Infrastructure.Identity.IdentitySeeder");
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.BuiltIn)
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));
        }

        var users = services.GetRequiredService<UserManager<AppUser>>();
        var ownerName = configuration["Seed:OwnerUsername"];
        var superAdminName = configuration["Seed:SuperAdminUsername"];
        await SeedAccountAsync(users, ownerName, configuration["Seed:OwnerPassword"], "Owner", Roles.Owner, logger);

        if (!string.IsNullOrWhiteSpace(superAdminName) && !string.IsNullOrWhiteSpace(ownerName)
            && string.Equals(superAdminName.Trim(), ownerName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            // Creating it would find the owner account and skip, so the owner would silently stay an Owner.
            logger.LogError(
                "Seed:SuperAdminUsername '{Username}' is the same as Seed:OwnerUsername, so no SuperAdmin was created and the existing account was not promoted. Choose a different Seed:SuperAdminUsername.",
                superAdminName.Trim());
        }
        else
        {
            await SeedAccountAsync(users, superAdminName, configuration["Seed:SuperAdminPassword"], "Super Admin", Roles.SuperAdmin, logger);
        }

        if ((await users.GetUsersInRoleAsync(Roles.SuperAdmin)).Count == 0)
            logger.LogError(
                "No user holds the SuperAdmin role, so System Config and Roles cannot be opened by anyone. Set Seed:SuperAdminUsername and Seed:SuperAdminPassword (a username that is not already in use) and restart.");

        await services.GetRequiredService<PermissionCache>().RefreshAsync(services.GetRequiredService<AppDbContext>());
    }

    private static async Task SeedAccountAsync(
        UserManager<AppUser> users, string? username, string? password, string fullName, string role, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)) return;

        var existing = await users.FindByNameAsync(username.Trim());
        if (existing is not null)
        {
            // Never promote or otherwise change an existing account: only report that the seed could not do its job.
            if (role == Roles.SuperAdmin && !await users.IsInRoleAsync(existing, Roles.SuperAdmin))
                logger.LogError(
                    "The account '{Username}' named by Seed:SuperAdminUsername already exists but is not a SuperAdmin, so it was not promoted and no SuperAdmin was seeded. Choose an unused Seed:SuperAdminUsername.",
                    username.Trim());
            return;
        }

        var account = new AppUser { UserName = username.Trim(), FullName = fullName };
        var result = await users.CreateAsync(account, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Could not create the seed {role.ToLowerInvariant()}: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        var added = await users.AddToRoleAsync(account, role);
        if (!added.Succeeded)
            throw new InvalidOperationException(
                $"Could not give the seed {role.ToLowerInvariant()} its role: " + string.Join("; ", added.Errors.Select(e => e.Description)));
    }
}
