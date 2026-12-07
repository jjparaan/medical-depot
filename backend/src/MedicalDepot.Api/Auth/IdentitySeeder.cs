using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Identity;

namespace MedicalDepot.Api.Auth;

public static class IdentitySeeder
{
    /// <summary>
    /// Ensures the roles exist, creates the first Owner and SuperAdmin accounts when configured (each skipped when the
    /// username already exists), and loads the permission cache. It never touches the stored role grants: the
    /// <c>AddRolePermissions</c> migration inserts the defaults once, and a role the SuperAdmin has emptied stays empty.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));
        }

        var users = services.GetRequiredService<UserManager<AppUser>>();
        await SeedAccountAsync(users, configuration["Seed:OwnerUsername"], configuration["Seed:OwnerPassword"], "Owner", Roles.Owner);
        await SeedAccountAsync(users, configuration["Seed:SuperAdminUsername"], configuration["Seed:SuperAdminPassword"], "Super Admin", Roles.SuperAdmin);

        await services.GetRequiredService<PermissionCache>().RefreshAsync(services.GetRequiredService<AppDbContext>());
    }

    private static async Task SeedAccountAsync(UserManager<AppUser> users, string? username, string? password, string fullName, string role)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)) return;
        if (await users.FindByNameAsync(username.Trim()) is not null) return;

        var account = new AppUser { UserName = username.Trim(), FullName = fullName };
        var result = await users.CreateAsync(account, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Could not create the seed {role.ToLowerInvariant()}: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(account, role);
    }
}
