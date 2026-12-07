using MedicalDepot.Infrastructure.Identity;
using MedicalDepot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Infrastructure.Seeding;

public static class DatabaseInitializer
{
    /// <summary>
    /// Runs once at startup, before the first request: applies pending migrations when <c>Database:MigrateOnStartup</c> is
    /// true, seeds the roles and first accounts (and loads the permission cache), inserts missing built-in settings (and loads
    /// the settings cache), and fills an empty catalogue with demo data when <c>Seed:DemoData</c> is true. Each step runs in its
    /// own scope.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, IConfiguration configuration)
    {
        if (configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            using var scope = services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        }

        using (var scope = services.CreateScope())
        {
            await IdentitySeeder.SeedAsync(scope.ServiceProvider, configuration);
        }

        using (var scope = services.CreateScope())
        {
            await SystemSettingsSeeder.SeedAsync(scope.ServiceProvider, configuration);
        }

        if (configuration.GetValue<bool>("Seed:DemoData"))
        {
            using var scope = services.CreateScope();
            await DemoDataSeeder.SeedAsync(
                scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                scope.ServiceProvider.GetRequiredService<TimeProvider>());
        }
    }
}
