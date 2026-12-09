using System.Net;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

/// <summary>Every report route: Owner, Investor and SuperAdmin allowed; Staff 403; anonymous 401.</summary>
public class ReportsAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // Later tasks append their route here.
    public static TheoryData<string> Urls =>
    [
        "/api/admin/reports/options",
        "/api/admin/reports/top-inquired?range=7",
        "/api/admin/reports/demand-vs-stock?range=7",
        "/api/admin/reports/inquiry-volume?range=7",
        "/api/admin/reports/open-inquiries",
    ];

    [Theory]
    [MemberData(nameof(Urls))]
    public async Task Owner_investor_and_superadmin_can_read_but_staff_and_anonymous_cannot(string url)
    {
        foreach (var role in new[] { Roles.Owner, Roles.Investor, Roles.SuperAdmin })
            Assert.Equal(HttpStatusCode.OK, (await (await factory.ClientAsync(role)).GetAsync(url)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Staff)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
    }
}
