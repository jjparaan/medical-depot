using MedicalDepot.Application.Inquiries;

namespace MedicalDepot.Application.Tests.Common;

public class ContactKeyTests
{
    [Theory]
    [InlineData("0917 123 4567", "09171234567")]
    [InlineData("0917-123-4567", "09171234567")]
    [InlineData("+63 917 123 4567", "09171234567")]
    [InlineData("63917 123 4567", "09171234567")]
    [InlineData("(02) 8123 4567", "0281234567")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("call me", "")]
    public void Phone_numbers_are_compared_by_their_digits_with_the_country_prefix_folded(string? raw, string expected) =>
        Assert.Equal(expected, ContactKey.Phone(raw));

    [Theory]
    [InlineData("  Maria@Example.COM ", "maria@example.com")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Emails_are_compared_trimmed_and_case_insensitively(string? raw, string expected) =>
        Assert.Equal(expected, ContactKey.Email(raw));
}
