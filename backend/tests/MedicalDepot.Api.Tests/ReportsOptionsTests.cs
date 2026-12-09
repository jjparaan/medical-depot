using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Settings;
using MedicalDepot.Infrastructure.Caching;
using MedicalDepot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Api.Tests;

public class ReportsOptionsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/reports/options";

    [Fact]
    public async Task The_defaults_are_7_30_90_and_30_is_selected()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var options = await ReportsSupport.GetAsync<ReportOptions>(owner, Url);

        Assert.Equal([7, 30, 90], options.RangeDays);
        Assert.Equal(30, options.DefaultDays);
    }

    [Fact]
    public async Task Editing_the_setting_changes_the_choices_and_the_default()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var owner = await factory.ClientAsync(Roles.Owner);

        await using var _ = await SettingsApi.OverrideAsync(superAdmin, SettingNames.ReportRangeDays, "180, 14,60");
        var options = await ReportsSupport.GetAsync<ReportOptions>(owner, Url);

        Assert.Equal([14, 60, 180], options.RangeDays);
        Assert.Equal(14, options.DefaultDays); // |14-30| = 16 is closest
    }

    [Fact]
    public async Task An_unreadable_stored_value_falls_back_to_the_default_list()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        await SetStoredValueAsync("7,abc");
        try
        {
            var options = await ReportsSupport.GetAsync<ReportOptions>(owner, Url);

            Assert.Equal([7, 30, 90], options.RangeDays);
            Assert.Equal(30, options.DefaultDays);
        }
        finally
        {
            await SetStoredValueAsync("7,30,90");
        }
    }

    /// <summary>Writes the raw value (bypassing validation) and reloads the settings cache.</summary>
    private async Task SetStoredValueAsync(string value)
    {
        await factory.WithDbAsync(db => db.SystemSettings
            .Where(s => s.NormalizedName == "REPORT_RANGE_DAYS")
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Value, value)));
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SystemSettingsCache>()
            .RefreshAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
