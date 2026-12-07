using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Application.Tests.Domain;

public class SettingDefinitionTests
{
    private static readonly SettingDefinition Whole = new("whole", "10", SettingKind.Integer, 1, 999, "");
    private static readonly SettingDefinition Money = new("money", "100", SettingKind.Decimal, 1, 1_000_000_000, "");

    [Theory]
    [InlineData("1", "1")]
    [InlineData("999", "999")]
    [InlineData("010", "10")]
    [InlineData("+7", "7")]
    public void A_whole_number_in_range_is_accepted_in_canonical_form(string value, string canonical)
    {
        Assert.True(Whole.TryNormalize(value, out var stored, out var error));
        Assert.Equal(canonical, stored);
        Assert.Null(error);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1000")]
    [InlineData("-5")]
    [InlineData("2.5")]
    [InlineData("1,000")]
    [InlineData("ten")]
    [InlineData("")]
    public void Anything_else_is_rejected_with_the_range_message(string value)
    {
        Assert.False(Whole.TryNormalize(value, out _, out var error));
        Assert.Equal("Enter a whole number from 1 to 999.", error);
    }

    [Theory]
    [InlineData("2500.50", "2500.50")]
    [InlineData("1", "1")]
    [InlineData("1000000000", "1000000000")]
    public void A_decimal_in_range_is_accepted(string value, string canonical)
    {
        Assert.True(Money.TryNormalize(value, out var stored, out _));
        Assert.Equal(canonical, stored);
    }

    [Theory]
    [InlineData("0.99")]
    [InlineData("1000000000.01")]
    [InlineData("1e3")]
    public void A_decimal_out_of_range_or_in_another_notation_is_rejected(string value)
    {
        Assert.False(Money.TryNormalize(value, out _, out var error));
        Assert.Equal("Enter a number from 1 to 1,000,000,000.", error);
    }

    [Fact]
    public void Every_built_in_default_satisfies_its_own_range()
    {
        Assert.All(SettingDefinitions.All, d => Assert.True(d.TryNormalize(d.DefaultValue, out var canonical, out _) && canonical == d.DefaultValue, d.Name));
    }

    [Fact]
    public void Built_ins_are_found_ignoring_case_and_names_are_unique()
    {
        Assert.Same(SettingDefinitions.All[0], SettingDefinitions.Find(SettingDefinitions.All[0].Name.ToUpperInvariant()));
        Assert.Null(SettingDefinitions.Find("not_a_setting"));
        Assert.Equal(SettingDefinitions.All.Count, SettingDefinitions.All.Select(d => SystemSetting.Normalize(d.Name)).Distinct().Count());
    }
}
