using System.Globalization;
using MedicalDepot.Domain.Settings;
using MedicalDepot.Infrastructure.Caching;
using MedicalDepot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedicalDepot.Infrastructure.Seeding;

public static class SystemSettingsSeeder
{
    /// <summary>
    /// Inserts any built-in setting that is missing (never overwrites an existing value) and loads the in-memory cache.
    /// Runs after migrations in every environment.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var clock = services.GetRequiredService<TimeProvider>();
        var cache = services.GetRequiredService<SystemSettingsCache>();

        var existing = (await db.SystemSettings.AsNoTracking().Select(s => s.NormalizedName).ToListAsync()).ToHashSet();
        var now = clock.GetUtcNow();
        var missing = SettingDefinitions.All
            .Where(d => !existing.Contains(SystemSetting.Normalize(d.Name)))
            .Select(d => new SystemSetting
            {
                Name = d.Name,
                NormalizedName = SystemSetting.Normalize(d.Name),
                Value = InitialValue(d, configuration),
                Remarks = d.Remarks,
                ModifiedOn = now,
            })
            .ToList();

        if (missing.Count > 0)
        {
            db.SystemSettings.AddRange(missing);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Another instance seeded the same rows at the same moment; theirs win and the cache load below picks them up.
            }
        }

        await cache.RefreshAsync(db);
    }

    /// <summary>
    /// The per-visitor inquiry limit used to come from configuration, so that key still supplies the first value
    /// (clamped to the allowed range); once the row exists the database value wins.
    /// </summary>
    private static string InitialValue(SettingDefinition definition, IConfiguration configuration)
    {
        if (definition.Name == SettingNames.InquiryMaxPerMinutePerVisitor
            && int.TryParse(configuration["RateLimiting:InquiriesPerMinute"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var configured))
            return Math.Clamp(configured, (int)definition.Min, (int)definition.Max).ToString(CultureInfo.InvariantCulture);
        return definition.DefaultValue;
    }
}
