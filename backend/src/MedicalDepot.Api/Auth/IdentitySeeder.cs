using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Identity;

namespace MedicalDepot.Api.Auth;

public static class IdentitySeeder
{
    /// <summary>Ensures the three roles exist and, when configured, creates the first Owner account.</summary>
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));
        }

        var username = configuration["Seed:OwnerUsername"];
        var password = configuration["Seed:OwnerPassword"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)) return;

        var users = services.GetRequiredService<UserManager<AppUser>>();
        if (await users.FindByNameAsync(username.Trim()) is not null) return;

        var owner = new AppUser { UserName = username.Trim(), FullName = "Owner" };
        var result = await users.CreateAsync(owner, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                "Could not create the seed owner: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(owner, Roles.Owner);
    }
}
