using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Tests;

/// <summary>The two expiry settings: their ranges are enforced by the shared normaliser.</summary>
public class ExpirySettingsTests
{
    [Theory]
    [InlineData("expiry_alert_days", "0", false)]
    [InlineData("expiry_alert_days", "1", true)]
    [InlineData("expiry_alert_days", "730", true)]
    [InlineData("expiry_alert_days", "731", false)]
    [InlineData("expiry_alert_days", "abc", false)]
    [InlineData("dashboard_expiry_list_size", "0", false)]
    [InlineData("dashboard_expiry_list_size", "100", true)]
    [InlineData("dashboard_expiry_list_size", "101", false)]
    public void Values_outside_the_range_are_rejected(string name, string value, bool valid)
    {
        var definition = SettingDefinitions.Find(name)!;

        Assert.Equal(valid, definition.TryNormalize(value, out _, out var error));
        Assert.Equal(valid, error is null);
    }
}
