using MedicalDepot.Api.Common;
using MedicalDepot.Domain.Common;

namespace MedicalDepot.Api.Tests;

public class SluggerTests
{
    [Theory]
    [InlineData("Paracetamol 500mg (Tablet)", "paracetamol-500mg-tablet")]
    [InlineData("  Hello   World ", "hello-world")]
    [InlineData("BP Monitor - Digital", "bp-monitor-digital")]
    [InlineData("%%%", "")]
    public void From_produces_url_safe_slugs(string input, string expected) =>
        Assert.Equal(expected, Slugger.From(input));

    [Fact]
    public void Unique_uses_the_plain_slug_when_free_and_numbers_it_otherwise()
    {
        var taken = new HashSet<string> { "aspirin", "aspirin-2" };

        Assert.Equal("ibuprofen", Slugger.Unique("Ibuprofen", taken));
        Assert.Equal("aspirin-3", Slugger.Unique("Aspirin", taken));
    }

    [Fact]
    public void Unique_falls_back_to_product_when_the_text_has_no_letters_or_digits() =>
        Assert.Equal("product-2", Slugger.Unique("%%%", new HashSet<string> { "product" }));
}
