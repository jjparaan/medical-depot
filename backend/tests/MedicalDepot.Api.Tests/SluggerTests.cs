using MedicalDepot.Api.Common;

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
}
