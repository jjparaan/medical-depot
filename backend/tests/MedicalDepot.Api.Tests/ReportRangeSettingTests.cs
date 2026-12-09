using System.Net;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Tests;

/// <summary>The report_range_days setting: seeded, validated as a list and stored in canonical form.</summary>
public class ReportRangeSettingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Message = "Enter 1 to 6 whole numbers of days from 1 to 3,650, separated by commas.";

    [Fact]
    public async Task The_setting_is_seeded_with_its_default_and_remarks()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);

        var row = await SettingsApi.GetAsync(superAdmin, SettingNames.ReportRangeDays);

        Assert.Equal("7,30,90", row.Value);
        Assert.Equal("Day ranges offered on the Reports page, separated by commas. All time is always offered.", row.Remarks);
    }

    [Fact]
    public async Task A_list_is_stored_sorted_without_duplicates_or_spaces()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);

        await using var _ = await SettingsApi.OverrideAsync(superAdmin, SettingNames.ReportRangeDays, "90, 7,30,30");

        Assert.Equal("7,30,90", (await SettingsApi.GetAsync(superAdmin, SettingNames.ReportRangeDays)).Value);
    }

    [Theory]
    [InlineData("7,abc")]
    [InlineData("0,7")]
    [InlineData("3651")]
    [InlineData("1,2,3,4,5,6,7")]
    public async Task A_bad_list_is_a_400_with_the_message_and_saves_nothing(string value)
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var current = await SettingsApi.GetAsync(superAdmin, SettingNames.ReportRangeDays);

        var response = await SettingsApi.PutAsync(superAdmin, SettingsApi.Item(current.Id, value, current.Remarks));

        var errors = await SettingsApi.ErrorsAsync(response);
        Assert.Equal([Message], errors["items[0].value"]);
        Assert.Equal(current.Value, (await SettingsApi.GetAsync(superAdmin, SettingNames.ReportRangeDays)).Value);
    }
}
